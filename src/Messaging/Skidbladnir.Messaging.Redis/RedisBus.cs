using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Skidbladnir.Messaging.Abstractions;
using StackExchange.Redis;

namespace Skidbladnir.Messaging.Redis
{
    internal class RedisBus : IDisposable
    {
        private const string EventKeyTemplate = "messaging:{0}:event:{1}";
        private const string CommandQueueTemplate = "messaging:{0}:command:{1}.queue";
        private const string RequestQueueTemplate = "messaging:{0}:request:{1}.queue";
        private const string ReplyKeyTemplate = "messaging:{0}:reply:{1}";

        private readonly ILogger<RedisBus> _logger;
        private readonly RedisBusModuleConfiguration _configuration;
        private readonly Lock _connectionLock = new();
        private ConnectionMultiplexer _connection;
        private bool _disposed;

        public RedisBus(ILogger<RedisBus> logger,
            RedisBusModuleConfiguration configuration
        )
        {
            if (configuration.RequestPollInterval <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(configuration),
                    "RequestPollInterval must be positive.");
            if (configuration.RequestReplyTtl <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(configuration),
                    "RequestReplyTtl must be positive.");

            _logger = logger;
            _configuration = configuration;
        }

        public Task PublishAsync(Type messageType, object message)
        {
            var pubsubChannelName = string.Format(EventKeyTemplate, _configuration.VirtualHost,
                GetMessageTypeName(messageType));
            var redisChannel = new RedisChannel(pubsubChannelName, RedisChannel.PatternMode.Literal);
            var subscriber = GetConnection().GetSubscriber();
            return subscriber.PublishAsync(redisChannel, new RedisValue(JsonSerializer.Serialize(message)),
                CommandFlags.FireAndForget);
        }

        public Task SendAsync(Type messageType, object message, string virtualHost)
        {
            var queue = GetCommandQueueName(messageType, virtualHost);
            return PushCommand(queue, new RedisValue(JsonSerializer.Serialize(message)));
        }

        public Task SendRawAsync(Type messageType, RedisValue message, string virtualHost)
        {
            var queue = GetCommandQueueName(messageType, virtualHost);
            return PushCommand(queue, message);
        }

        public async Task<TResponse> SendRequestAsync<TRequest, TResponse>(TRequest request, string virtualHost,
            CancellationToken cancellationToken = default)
            where TRequest : class
        {
            ArgumentNullException.ThrowIfNull(request);
            cancellationToken.ThrowIfCancellationRequested();

            var requestType = typeof(TRequest).Name;
            using var activity = MessagingDiagnostics.StartRequestSendActivity("redis", requestType);
            MessagingDiagnostics.RecordRequestSent("redis", requestType);

            var requestId = Guid.NewGuid().ToString("N");
            var replyKey = string.Format(ReplyKeyTemplate, _configuration.VirtualHost, requestId);
            var envelope = new RequestEnvelope
            {
                RequestId = requestId,
                RequestType = GetMessageTypeName(typeof(TRequest)),
                ReplyTo = replyKey,
                Payload = JsonSerializer.Serialize(request)
            };
            var requestQueue = GetRequestQueueName(typeof(TRequest), virtualHost);
            var envelopeJson = JsonSerializer.Serialize(envelope);

            try
            {
                await PushRequestAsync(requestQueue, envelopeJson, cancellationToken).ConfigureAwait(false);

                var db = GetConnection().GetDatabase();
                while (true)
                {
                    var value = await db.StringGetAsync(new RedisKey(replyKey)).ConfigureAwait(false);
                    if (!value.IsNullOrEmpty)
                    {
                        await db.KeyDeleteAsync(new RedisKey(replyKey)).ConfigureAwait(false);
                        var response = JsonSerializer.Deserialize<ResponseEnvelope>(value.ToString());
                        if (response == null)
                            throw new InvalidOperationException("Empty response envelope received");
                        if (response.IsError)
                        {
                            throw new RequestFailedException(requestId, response.ErrorType,
                                response.ErrorMessage ?? "Request handler failed");
                        }

                        var result = JsonSerializer.Deserialize<TResponse>(response.Payload);
                        MessagingDiagnostics.RecordRequestCompleted("redis", requestType);
                        activity?.SetStatus(ActivityStatusCode.Ok);
                        return result;
                    }

                    await Task.Delay(_configuration.RequestPollInterval, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                MessagingDiagnostics.RecordRequestCancelled("redis", requestType);
                activity?.SetStatus(ActivityStatusCode.Error, "Cancelled");
                await TryDeleteReplyKeyAsync(replyKey).ConfigureAwait(false);
                await TryRemovePendingRequestAsync(requestQueue, envelopeJson).ConfigureAwait(false);
                throw;
            }
            catch (Exception exception)
            {
                MessagingDiagnostics.RecordRequestFailed("redis", requestType);
                activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
                throw;
            }
        }

        public Task Subscribe(IRedisConsumer consumer, CancellationToken cancellationToken = default)
        {
            var eventChannelName = string.Format(EventKeyTemplate, _configuration.VirtualHost,
                GetMessageTypeName(consumer.GetMessageType()));

            var eventChannel = new RedisChannel(eventChannelName, RedisChannel.PatternMode.Literal);

            var subscriber = GetConnection().GetSubscriber();
            return subscriber.SubscribeAsync(eventChannel,
                (channel, value) => consumer.Consume(channel, value, cancellationToken));
        }

        public async Task ProcessCommands(IEnumerable<IRedisConsumer> consumers, CancellationToken stoppingToken)
        {
            var consumersByMessage = consumers.ToLookup(consumer => consumer.GetMessageType());
            if (consumersByMessage.Count == 0)
                return;

            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.WhenAll(consumersByMessage.Select(group => ProcessQueue(group, stoppingToken)));
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }

        public void ValidateRequestConsumers(IEnumerable<IRedisRequestConsumer> consumers)
        {
            var duplicate = consumers
                .GroupBy(consumer => consumer.GetRequestType())
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicate != null)
                throw new InvalidOperationException(
                    $"Only one request handler is allowed per request type. Duplicate handlers for `{duplicate.Key.FullName}`.");
        }

        public async Task ProcessRequests(IEnumerable<IRedisRequestConsumer> consumers,
            CancellationToken stoppingToken)
        {
            var consumersByMessage = consumers.ToLookup(consumer => consumer.GetRequestType());
            if (consumersByMessage.Count == 0)
                return;

            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    await Task.WhenAll(consumersByMessage.Select(group => ProcessRequestQueue(group, stoppingToken)))
                        .ConfigureAwait(false);
                    await Task.Delay(_configuration.RequestPollInterval, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }
        }

        public async Task CloseConnectionAsync()
        {
            ConnectionMultiplexer connection;
            lock (_connectionLock)
            {
                connection = _connection;
                _connection = null;
            }

            if (connection == null)
                return;

            using (connection)
                await connection.CloseAsync();
        }

        public void Dispose()
        {
            lock (_connectionLock)
            {
                _disposed = true;
                _connection?.Dispose();
                _connection = null;
            }
        }

        private async Task ProcessQueue(IGrouping<Type, IRedisConsumer> consumers, CancellationToken stoppingToken)
        {
            var commandQueue =
                string.Format(CommandQueueTemplate, _configuration.VirtualHost,
                    GetMessageTypeName(consumers.Key));

            var commandQueueKey = new RedisKey(commandQueue);
            var channelName = new RedisChannel(commandQueue, RedisChannel.PatternMode.Literal);

            var processedMessages = 0;
            try
            {
                var db = GetConnection().GetDatabase();
                while (!stoppingToken.IsCancellationRequested)
                {
                    var command = await db.ListLeftPopAsync(commandQueueKey);
                    if (command.IsNullOrEmpty)
                        break;

                    await Task.WhenAll(consumers.Select(consumer =>
                        consumer.Consume(channelName, command, stoppingToken)));
                    processedMessages++;
                }
            }
            catch (Exception exception) when (exception is RedisConnectionException or RedisTimeoutException)
            {
                _logger.LogWarning(exception, "Redis command polling failed for {CommandQueue}. Retrying", commandQueue);
            }

            if (processedMessages > 0)
                _logger.LogInformation("Processed {ProcessedMessages} commands in queue {Queue}", processedMessages,
                commandQueue);
        }

        private async Task ProcessRequestQueue(IGrouping<Type, IRedisRequestConsumer> consumers,
            CancellationToken stoppingToken)
        {
            var consumer = consumers.Single();
            var requestQueue = GetRequestQueueName(consumers.Key, _configuration.VirtualHost);
            var requestQueueKey = new RedisKey(requestQueue);

            while (!stoppingToken.IsCancellationRequested)
            {
                RedisValue request;
                try
                {
                    var db = GetConnection().GetDatabase();
                    request = await db.ListLeftPopAsync(requestQueueKey).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is RedisConnectionException or RedisTimeoutException)
                {
                    _logger.LogWarning(exception,
                        "Redis request polling failed for {RequestQueue}. Retrying", requestQueue);
                    return;
                }

                if (request.IsNullOrEmpty)
                    return;

                RequestEnvelope envelope;
                try
                {
                    envelope = JsonSerializer.Deserialize<RequestEnvelope>(request.ToString());
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "Failed to deserialize request for {RequestType}",
                        consumers.Key);
                    continue;
                }

                if (envelope == null)
                    continue;

                var requestType = GetMessageTypeName(consumers.Key);
                using var activity = MessagingDiagnostics.StartRequestHandleActivity("redis", requestType);
                try
                {
                    var responsePayload = await consumer.HandleAsync(envelope.Payload, stoppingToken)
                        .ConfigureAwait(false);
                    MessagingDiagnostics.RecordRequestHandled("redis", requestType, "success");
                    activity?.SetStatus(ActivityStatusCode.Ok);
                    await PushResponseAsync(envelope.ReplyTo, new ResponseEnvelope
                    {
                        RequestId = envelope.RequestId,
                        Payload = responsePayload
                    }).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    MessagingDiagnostics.RecordRequestHandled("redis", requestType, "cancelled");
                    activity?.SetStatus(ActivityStatusCode.Error, "Cancelled");
                    try
                    {
                        await PushRequestAsync(requestQueue, request.ToString(), CancellationToken.None)
                            .ConfigureAwait(false);
                    }
                    catch (Exception exception)
                    {
                        _logger.LogWarning(exception,
                            "Failed to requeue cancelled request for {RequestType}", consumers.Key);
                    }

                    return;
                }
                catch (Exception exception)
                {
                    MessagingDiagnostics.RecordRequestHandled("redis", requestType, "error");
                    activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
                    await PushResponseAsync(envelope.ReplyTo, new ResponseEnvelope
                    {
                        RequestId = envelope.RequestId,
                        ErrorType = exception.GetType().FullName,
                        ErrorMessage = exception.Message
                    }).ConfigureAwait(false);
                }
            }
        }

        private async Task PushRequestAsync(string queue, string envelope, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var db = GetConnection().GetDatabase();
            await db.ListRightPushAsync(new RedisKey(queue), new RedisValue(envelope)).ConfigureAwait(false);
        }

        private async Task PushResponseAsync(string replyKey, ResponseEnvelope response)
        {
            if (string.IsNullOrWhiteSpace(replyKey))
                return;
            try
            {
                var db = GetConnection().GetDatabase();
                await db.StringSetAsync(new RedisKey(replyKey), new RedisValue(JsonSerializer.Serialize(response)),
                    _configuration.RequestReplyTtl, When.NotExists).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is RedisConnectionException or RedisTimeoutException)
            {
                _logger.LogWarning(exception, "Failed to publish response for request {RequestId}",
                    response.RequestId);
            }
        }

        private async Task TryDeleteReplyKeyAsync(string replyKey)
        {
            try
            {
                var db = GetConnection().GetDatabase();
                await db.KeyDeleteAsync(new RedisKey(replyKey)).ConfigureAwait(false);
            }
            catch
            {
                // The reply key also has a TTL.
            }
        }

        private async Task TryRemovePendingRequestAsync(string requestQueue, string envelope)
        {
            try
            {
                var db = GetConnection().GetDatabase();
                await db.ListRemoveAsync(new RedisKey(requestQueue), new RedisValue(envelope), 1)
                    .ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception,
                    "Failed to remove cancelled request from {RequestQueue}", requestQueue);
            }
        }

        private ConnectionMultiplexer GetConnection()
        {
            lock (_connectionLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return _connection ??= ConnectionMultiplexer.Connect(_configuration.ConnectionString);
            }
        }

        private string GetMessageTypeName(Type messageType)
        {
            return _configuration.UseFullTypeNameRouting ? messageType.FullName : messageType.Name;
        }

        private string GetCommandQueueName(Type messageType, string virtualHost)
        {
            var queueVirtualHost = string.IsNullOrEmpty(virtualHost) ? _configuration.VirtualHost : virtualHost;
            return string.Format(CommandQueueTemplate, queueVirtualHost, GetMessageTypeName(messageType));
        }

        private string GetRequestQueueName(Type requestType, string virtualHost)
        {
            var queueVirtualHost = string.IsNullOrEmpty(virtualHost) ? _configuration.VirtualHost : virtualHost;
            return string.Format(RequestQueueTemplate, queueVirtualHost, GetMessageTypeName(requestType));
        }

        private async Task PushCommand(string queue, RedisValue message)
        {
            var db = GetConnection().GetDatabase();
            await db.ListRightPushAsync(new RedisKey(queue), message);
        }
    }
}
