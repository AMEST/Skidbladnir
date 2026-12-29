using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Skidbladnir.Messaging.Redis
{
    internal class RedisBus : IDisposable
    {
        private const string EventKeyTemplate = "messaging:{0}:event:{1}";
        private const string CommandQueueTemplate = "messaging:{0}:command:{1}.queue";

        private readonly ILogger<RedisBus> _logger;
        private readonly RedisBusModuleConfiguration _configuration;
        private readonly Lock _connectionLock = new();
        private ConnectionMultiplexer _connection;
        private bool _disposed;

        public RedisBus(ILogger<RedisBus> logger,
            RedisBusModuleConfiguration configuration
        )
        {
            _logger = logger;
            _configuration = configuration;
        }

        public Task PublishAsync(Type messageType, object message)
        {
            var pubsubChannelName = string.Format(EventKeyTemplate, _configuration.VirtualHost, messageType.Name);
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

        public Task Subscribe(IRedisConsumer consumer, CancellationToken cancellationToken = default)
        {
            var eventChannelName = string.Format(EventKeyTemplate, _configuration.VirtualHost, consumer
                .GetMessageType()
                .Name);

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
                string.Format(CommandQueueTemplate, _configuration.VirtualHost, consumers.Key.Name);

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

        private ConnectionMultiplexer GetConnection()
        {
            lock (_connectionLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return _connection ??= ConnectionMultiplexer.Connect(_configuration.ConnectionString);
            }
        }

        private string GetCommandQueueName(Type messageType, string virtualHost)
        {
            var queueVirtualHost = string.IsNullOrEmpty(virtualHost) ? _configuration.VirtualHost : virtualHost;
            return string.Format(CommandQueueTemplate, queueVirtualHost, messageType.Name);
        }

        private async Task PushCommand(string queue, RedisValue message)
        {
            var db = GetConnection().GetDatabase();
            await db.ListRightPushAsync(new RedisKey(queue), message);
        }
    }
}
