using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.MongoDB
{
    internal class MongoBus : IDisposable
    {
        private const string DefaultDatabaseName = "skidbladnir_messaging";
        private const string EventCollectionName = "messaging_events";
        private const string CommandCollectionName = "messaging_commands";
        private const string RequestCollectionName = "messaging_requests";
        private const string ResponseCollectionName = "messaging_responses";
        private const string EventKind = "event";
        private const string MarkerKind = "marker";
        private const int EventCollectionMaxSize = 16 * 1024 * 1024;
        private static readonly TimeSpan CommandPollInterval = TimeSpan.FromMilliseconds(100);
        private static readonly TimeSpan EventAwaitTime = TimeSpan.FromMilliseconds(500);

        private static readonly FindOptions EventFindOptions = new()
        {
            CursorType = CursorType.TailableAwait,
            MaxAwaitTime = EventAwaitTime
        };

        private static readonly IndexKeysDefinition<CommandDocument> CommandIndexKeys =
            Builders<CommandDocument>.IndexKeys
                .Ascending(command => command.VirtualHost)
                .Ascending(command => command.MessageType)
                .Ascending(command => command.Id);

        private static readonly IndexKeysDefinition<RequestDocument> RequestIndexKeys =
            Builders<RequestDocument>.IndexKeys
                .Ascending(request => request.VirtualHost)
                .Ascending(request => request.MessageType)
                .Ascending(request => request.Id);

        private readonly ILogger<MongoBus> _logger;
        private readonly MongoDbBusModuleConfiguration _configuration;
        private readonly MongoClient _client;
        private readonly IMongoDatabase _database;
        private readonly IMongoCollection<EventDocument> _events;
        private readonly IMongoCollection<CommandDocument> _commands;
        private readonly IMongoCollection<RequestDocument> _requests;
        private readonly IMongoCollection<ResponseDocument> _responses;
        private readonly SemaphoreSlim _setupLock = new(1, 1);
        private readonly object _subscriptionLock = new();
        private readonly List<EventSubscription> _subscriptions = new();
        private readonly List<Task> _eventWorkers = new();
        private bool _eventCollectionReady;
        private bool _commandIndexReady;
        private bool _requestIndexReady;
        private bool _responseIndexReady;
        private bool _disposed;

        public MongoBus(ILogger<MongoBus> logger, MongoDbBusModuleConfiguration configuration)
        {
            if (configuration.RequestPollInterval <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(configuration),
                    "RequestPollInterval must be positive.");
            if (configuration.RequestReplyTtl <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(configuration),
                    "RequestReplyTtl must be positive.");
            if (configuration.RequestDocumentTtl <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(configuration),
                    "RequestDocumentTtl must be positive.");

            _logger = logger;
            _configuration = configuration;
            var url = MongoUrl.Create(configuration.ConnectionString);
            var databaseName = string.IsNullOrEmpty(url.DatabaseName) ? DefaultDatabaseName : url.DatabaseName;
            _client = new MongoClient(url);
            _database = _client.GetDatabase(databaseName);
            _events = _database.GetCollection<EventDocument>(EventCollectionName);
            _commands = _database.GetCollection<CommandDocument>(CommandCollectionName);
            _requests = _database.GetCollection<RequestDocument>(RequestCollectionName);
            _responses = _database.GetCollection<ResponseDocument>(ResponseCollectionName);
        }

        public async Task PublishAsync(Type messageType, object message)
        {
            var payload = JsonSerializer.Serialize(message);
            var document = new EventDocument
            {
                Kind = EventKind,
                VirtualHost = _configuration.VirtualHost,
                MessageType = GetMessageTypeName(messageType),
                Payload = payload
            };
            await EnsureEventCollectionAsync(CancellationToken.None);
            await _events.InsertOneAsync(document, new InsertOneOptions(), CancellationToken.None);
        }

        public Task SendAsync(Type messageType, object message, string virtualHost)
        {
            var payload = JsonSerializer.Serialize(message);
            return SendRawAsync(messageType, payload, virtualHost);
        }

        public async Task SendRawAsync(Type messageType, string message, string virtualHost)
        {
            var command = new CommandDocument
            {
                VirtualHost = GetQueueVirtualHost(virtualHost),
                MessageType = GetMessageTypeName(messageType),
                Payload = message
            };
            await _commands.InsertOneAsync(command, new InsertOneOptions(), CancellationToken.None);
        }

        public async Task<TResponse> SendRequestAsync<TRequest, TResponse>(TRequest request, string virtualHost,
            CancellationToken cancellationToken = default)
            where TRequest : class
        {
            ArgumentNullException.ThrowIfNull(request);
            cancellationToken.ThrowIfCancellationRequested();

            var requestType = typeof(TRequest).Name;
            using var activity = MessagingDiagnostics.StartRequestSendActivity("mongodb", requestType);
            MessagingDiagnostics.RecordRequestSent("mongodb", requestType);

            var requestId = Guid.NewGuid().ToString("N");
            var now = DateTime.UtcNow;
            var requestDocument = new RequestDocument
            {
                VirtualHost = GetQueueVirtualHost(virtualHost),
                MessageType = GetMessageTypeName(typeof(TRequest)),
                RequestId = requestId,
                Payload = JsonSerializer.Serialize(request),
                CreatedAtUtc = now,
                ExpiresAtUtc = AddSafely(now, _configuration.RequestDocumentTtl)
            };
            try
            {
                await EnsureRequestInfrastructureAsync(cancellationToken).ConfigureAwait(false);
                await _requests.InsertOneAsync(requestDocument, new InsertOneOptions(), cancellationToken)
                    .ConfigureAwait(false);

                while (true)
                {
                    var response = await _responses
                        .Find(Builders<ResponseDocument>.Filter.Eq(document => document.Id, requestId))
                        .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
                    if (response != null)
                    {
                        await _responses.DeleteOneAsync(
                            Builders<ResponseDocument>.Filter.Eq(document => document.Id, requestId),
                            CancellationToken.None).ConfigureAwait(false);
                        if (response.IsError)
                        {
                            throw new RequestFailedException(requestId, response.ErrorType,
                                response.ErrorMessage ?? "Request handler failed");
                        }

                        var result = JsonSerializer.Deserialize<TResponse>(response.Payload);
                        MessagingDiagnostics.RecordRequestCompleted("mongodb", requestType);
                        activity?.SetStatus(ActivityStatusCode.Ok);
                        return result;
                    }

                    await Task.Delay(_configuration.RequestPollInterval, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                MessagingDiagnostics.RecordRequestCancelled("mongodb", requestType);
                activity?.SetStatus(ActivityStatusCode.Error, "Cancelled");
                await TryDeletePendingRequestAsync(requestId).ConfigureAwait(false);
                throw;
            }
            catch (MongoException e) when (cancellationToken.IsCancellationRequested)
            {
                MessagingDiagnostics.RecordRequestCancelled("mongodb", requestType);
                activity?.SetStatus(ActivityStatusCode.Error, "Cancelled");
                await TryDeletePendingRequestAsync(requestId).ConfigureAwait(false);
                throw new OperationCanceledException(
                    $"Request `{typeof(TRequest).Name}` was cancelled.", e, cancellationToken);
            }
            catch (Exception exception)
            {
                MessagingDiagnostics.RecordRequestFailed("mongodb", requestType);
                activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
                throw;
            }
        }

        public async Task Subscribe(IMongoConsumer consumer, CancellationToken cancellationToken = default)
        {
            var messageType = GetMessageTypeName(consumer.GetMessageType());
            var subscription = new EventSubscription(consumer, messageType, Guid.NewGuid().ToString("N"));
            await EnsureEventCollectionAsync(cancellationToken);

            var marker = new EventDocument
            {
                Kind = MarkerKind,
                VirtualHost = _configuration.VirtualHost,
                MessageType = messageType,
                SubscriptionId = subscription.Id
            };
            await _events.InsertOneAsync(marker, new InsertOneOptions(), cancellationToken);

            var worker = ProcessEvents(subscription, cancellationToken);
            lock (_subscriptionLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                _subscriptions.Add(subscription);
                _eventWorkers.Add(worker);
            }
        }

        public async Task ProcessCommands(IEnumerable<IMongoConsumer> consumers, CancellationToken stoppingToken)
        {
            var consumersByMessage = consumers.ToLookup(consumer => consumer.GetMessageType());
            if (consumersByMessage.Count == 0)
                return;

            await Task.WhenAll(consumersByMessage.Select(group => ProcessQueue(group, stoppingToken)));
        }

        public void ValidateRequestConsumers(IEnumerable<IMongoRequestConsumer> consumers)
        {
            var duplicate = consumers
                .GroupBy(consumer => consumer.GetRequestType())
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicate != null)
                throw new InvalidOperationException(
                    $"Only one request handler is allowed per request type. Duplicate handlers for `{duplicate.Key.FullName}`.");
        }

        public async Task ProcessRequests(IEnumerable<IMongoRequestConsumer> consumers,
            CancellationToken stoppingToken)
        {
            var consumersByMessage = consumers.ToLookup(consumer => consumer.GetRequestType());
            if (consumersByMessage.Count == 0)
                return;

            await Task.WhenAll(consumersByMessage.Select(group => ProcessRequestQueue(group, stoppingToken)));
        }

        public async Task CloseConnectionAsync()
        {
            List<Task> workers;
            lock (_subscriptionLock)
            {
                _subscriptions.Clear();
                workers = _eventWorkers.ToList();
                _eventWorkers.Clear();
            }

            try
            {
                await Task.WhenAll(workers);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "MongoDB event subscription stopped with an error");
            }
        }

        public void Dispose()
        {
            lock (_subscriptionLock)
            {
                _disposed = true;
                _subscriptions.Clear();
                _eventWorkers.Clear();
            }

            _client.Dispose();
            _setupLock.Dispose();
        }

        private async Task ProcessQueue(IGrouping<Type, IMongoConsumer> consumers, CancellationToken stoppingToken)
        {
            var virtualHost = _configuration.VirtualHost;
            var messageType = GetMessageTypeName(consumers.Key);
            var filter = Builders<CommandDocument>.Filter.Eq(command => command.VirtualHost, virtualHost) &
                         Builders<CommandDocument>.Filter.Eq(command => command.MessageType, messageType);
            var findOptions = new FindOneAndDeleteOptions<CommandDocument>
            {
                Sort = Builders<CommandDocument>.Sort.Ascending(command => command.Id)
            };

            while (!stoppingToken.IsCancellationRequested)
            {
                var processedMessages = 0;
                try
                {
                    await EnsureCommandIndexAsync(stoppingToken);
                    while (!stoppingToken.IsCancellationRequested)
                    {
                        var command = await _commands.FindOneAndDeleteAsync(filter, findOptions, stoppingToken);
                        if (command == null)
                            break;

                        await Task.WhenAll(consumers.Select(consumer =>
                            consumer.Consume(command.Payload, false, stoppingToken)));
                        processedMessages++;
                    }

                    if (processedMessages > 0)
                        _logger.LogInformation("Processed {ProcessedMessages} commands in queue {Queue}",
                            processedMessages, $"{virtualHost}:{messageType}");
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception) when (exception is MongoException or TimeoutException)
                {
                    _logger.LogWarning(exception,
                        "MongoDB command polling failed for {VirtualHost}/{MessageType}. Retrying",
                        virtualHost, messageType);
                }

                try
                {
                    await Task.Delay(CommandPollInterval, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        private async Task ProcessRequestQueue(IGrouping<Type, IMongoRequestConsumer> consumers,
            CancellationToken stoppingToken)
        {
            var consumer = consumers.Single();
            var virtualHost = _configuration.VirtualHost;
            var messageType = GetMessageTypeName(consumers.Key);
            var filter = Builders<RequestDocument>.Filter.Eq(request => request.VirtualHost, virtualHost) &
                         Builders<RequestDocument>.Filter.Eq(request => request.MessageType, messageType);
            var findOptions = new FindOneAndDeleteOptions<RequestDocument>
            {
                Sort = Builders<RequestDocument>.Sort.Ascending(request => request.Id)
            };

            while (!stoppingToken.IsCancellationRequested)
            {
                var processedMessages = 0;
                try
                {
                    await EnsureRequestInfrastructureAsync(stoppingToken);
                    while (!stoppingToken.IsCancellationRequested)
                    {
                        var request = await _requests.FindOneAndDeleteAsync(filter, findOptions, stoppingToken)
                            .ConfigureAwait(false);
                        if (request == null)
                            break;

                        await HandleRequestAsync(consumer, request, stoppingToken).ConfigureAwait(false);
                        processedMessages++;
                    }

                    if (processedMessages > 0)
                        _logger.LogInformation("Processed {ProcessedMessages} requests in queue {Queue}",
                            processedMessages, $"{virtualHost}:{messageType}");
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception) when (exception is MongoException or TimeoutException)
                {
                    _logger.LogWarning(exception,
                        "MongoDB request polling failed for {VirtualHost}/{MessageType}. Retrying",
                        virtualHost, messageType);
                }

                try
                {
                    await Task.Delay(_configuration.RequestPollInterval, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        private async Task HandleRequestAsync(IMongoRequestConsumer consumer, RequestDocument request,
            CancellationToken stoppingToken)
        {
            using var activity = MessagingDiagnostics.StartRequestHandleActivity("mongodb", request.MessageType);
            try
            {
                var responsePayload = await consumer.HandleAsync(request.Payload, stoppingToken)
                    .ConfigureAwait(false);
                MessagingDiagnostics.RecordRequestHandled("mongodb", request.MessageType, "success");
                activity?.SetStatus(ActivityStatusCode.Ok);
                await InsertResponseAsync(new ResponseDocument
                {
                    Id = request.RequestId,
                    Payload = responsePayload,
                    ExpiresAtUtc = AddSafely(DateTime.UtcNow, _configuration.RequestReplyTtl)
                }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                MessagingDiagnostics.RecordRequestHandled("mongodb", request.MessageType, "cancelled");
                activity?.SetStatus(ActivityStatusCode.Error, "Cancelled");
                try
                {
                    await _requests.InsertOneAsync(CloneRequestForRetry(request), new InsertOneOptions(),
                        CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception,
                        "Failed to requeue cancelled request {RequestId}", request.RequestId);
                }
            }
            catch (Exception exception)
            {
                MessagingDiagnostics.RecordRequestHandled("mongodb", request.MessageType, "error");
                activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
                await InsertResponseAsync(new ResponseDocument
                {
                    Id = request.RequestId,
                    ErrorType = exception.GetType().FullName,
                    ErrorMessage = exception.Message,
                    ExpiresAtUtc = AddSafely(DateTime.UtcNow, _configuration.RequestReplyTtl)
                }).ConfigureAwait(false);
            }
        }

        private static RequestDocument CloneRequestForRetry(RequestDocument request) => new()
        {
            VirtualHost = request.VirtualHost,
            MessageType = request.MessageType,
            RequestId = request.RequestId,
            Payload = request.Payload,
            CreatedAtUtc = request.CreatedAtUtc,
            ExpiresAtUtc = request.ExpiresAtUtc
        };

        private async Task InsertResponseAsync(ResponseDocument response)
        {
            try
            {
                await _responses.InsertOneAsync(response, new InsertOneOptions(), CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (MongoWriteException exception) when
                (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                // The first response for a request wins.
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Failed to store response for request {RequestId}", response.Id);
            }
        }

        private async Task TryDeletePendingRequestAsync(string requestId)
        {
            try
            {
                using var cleanupToken = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await _requests.DeleteOneAsync(
                    Builders<RequestDocument>.Filter.Eq(request => request.RequestId, requestId),
                    cleanupToken.Token).ConfigureAwait(false);
                await _responses.DeleteOneAsync(
                    Builders<ResponseDocument>.Filter.Eq(response => response.Id, requestId),
                    cleanupToken.Token).ConfigureAwait(false);
            }
            catch
            {
                // Request and response documents also expire through TTL indexes.
            }
        }

        private async Task ProcessEvents(EventSubscription subscription, CancellationToken cancellationToken)
        {
            var virtualHost = _configuration.VirtualHost;
            var eventFilter = Builders<EventDocument>.Filter.Eq(document => document.Kind, EventKind) &
                              Builders<EventDocument>.Filter.Eq(document => document.VirtualHost, virtualHost) &
                              Builders<EventDocument>.Filter.Eq(document => document.MessageType,
                                  subscription.MessageType);
            var markerFilter = Builders<EventDocument>.Filter.Eq(document => document.Kind, MarkerKind) &
                               Builders<EventDocument>.Filter.Eq(document => document.SubscriptionId,
                                   subscription.Id);
            var filter = eventFilter | markerFilter;
            var processedEvents = new HashSet<ObjectId>();

            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    // Re-reading from the marker on reconnect is safe because processed event ids are
                    // remembered, and the marker always precedes events published for this subscription.
                    subscription.SeenMarker = false;
                    using var cursor = await _events.Find(filter, EventFindOptions)
                        .ToCursorAsync(cancellationToken);
                    while (!cancellationToken.IsCancellationRequested &&
                           await cursor.MoveNextAsync(cancellationToken))
                    {
                        foreach (var document in cursor.Current)
                        {
                            if (document.Kind == MarkerKind)
                            {
                                if (document.SubscriptionId == subscription.Id)
                                    subscription.SeenMarker = true;
                                continue;
                            }

                            if (!subscription.SeenMarker || !processedEvents.Add(document.Id))
                                continue;

                            try
                            {
                                await subscription.Consumer.Consume(document.Payload, true, cancellationToken);
                            }
                            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                            {
                                return;
                            }
                            catch (Exception)
                            {
                                // Event consumer already logged the error. Event failures are not retried.
                            }
                        }
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception) when (exception is MongoException or TimeoutException)
                {
                    _logger.LogWarning(exception,
                        "MongoDB event subscription failed for {VirtualHost}/{MessageType}. Retrying",
                        virtualHost, subscription.MessageType);
                }

                try
                {
                    await Task.Delay(CommandPollInterval, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        private async Task EnsureEventCollectionAsync(CancellationToken cancellationToken)
        {
            if (_eventCollectionReady)
                return;

            await _setupLock.WaitAsync(cancellationToken);
            try
            {
                if (_eventCollectionReady)
                    return;

                try
                {
                    await _database.CreateCollectionAsync(EventCollectionName, new CreateCollectionOptions
                    {
                        Capped = true,
                        MaxSize = EventCollectionMaxSize
                    }, cancellationToken);
                }
                catch (MongoCommandException exception) when (exception.Code == 48)
                {
                    // Collection already exists.
                }

                _eventCollectionReady = true;
            }
            finally
            {
                _setupLock.Release();
            }
        }

        private async Task EnsureCommandIndexAsync(CancellationToken cancellationToken)
        {
            if (_commandIndexReady)
                return;

            await _setupLock.WaitAsync(cancellationToken);
            try
            {
                if (_commandIndexReady)
                    return;

                await _commands.Indexes.CreateOneAsync(new CreateIndexModel<CommandDocument>(CommandIndexKeys),
                    cancellationToken: cancellationToken);
                _commandIndexReady = true;
            }
            finally
            {
                _setupLock.Release();
            }
        }

        private async Task EnsureRequestInfrastructureAsync(CancellationToken cancellationToken)
        {
            if (_requestIndexReady && _responseIndexReady)
                return;

            await _setupLock.WaitAsync(cancellationToken);
            try
            {
                if (!_requestIndexReady)
                {
                    await _requests.Indexes.CreateOneAsync(new CreateIndexModel<RequestDocument>(RequestIndexKeys),
                        cancellationToken: cancellationToken);
                    _requestIndexReady = true;
                }

                if (!_responseIndexReady)
                {
                    await _requests.Indexes.CreateOneAsync(new CreateIndexModel<RequestDocument>(
                            Builders<RequestDocument>.IndexKeys.Ascending(request => request.ExpiresAtUtc),
                            new CreateIndexOptions { ExpireAfter = TimeSpan.Zero, Sparse = true }),
                        cancellationToken: cancellationToken);
                    await _responses.Indexes.CreateOneAsync(new CreateIndexModel<ResponseDocument>(
                            Builders<ResponseDocument>.IndexKeys.Ascending(response => response.ExpiresAtUtc),
                            new CreateIndexOptions { ExpireAfter = TimeSpan.Zero, Sparse = true }),
                        cancellationToken: cancellationToken);
                    _responseIndexReady = true;
                }
            }
            finally
            {
                _setupLock.Release();
            }
        }

        private string GetMessageTypeName(Type messageType)
        {
            return _configuration.UseFullTypeNameRouting ? messageType.FullName : messageType.Name;
        }

        private string GetQueueVirtualHost(string virtualHost)
        {
            return string.IsNullOrEmpty(virtualHost) ? _configuration.VirtualHost : virtualHost;
        }

        private static DateTime AddSafely(DateTime time, TimeSpan lifetime)
        {
            return time.AddTicks(Math.Min(lifetime.Ticks, DateTime.MaxValue.Ticks - time.Ticks));
        }

        private sealed class EventSubscription
        {
            public EventSubscription(IMongoConsumer consumer, string messageType, string id)
            {
                Consumer = consumer;
                MessageType = messageType;
                Id = id;
            }

            public IMongoConsumer Consumer { get; }

            public string MessageType { get; }

            public string Id { get; }

            public bool SeenMarker { get; set; }
        }

        [BsonIgnoreExtraElements]
        private sealed class EventDocument
        {
            [BsonId]
            public ObjectId Id { get; set; }

            public string Kind { get; set; }

            public string VirtualHost { get; set; }

            public string MessageType { get; set; }

            [BsonIgnoreIfNull]
            public string Payload { get; set; }

            [BsonIgnoreIfNull]
            public string SubscriptionId { get; set; }
        }

        [BsonIgnoreExtraElements]
        private sealed class CommandDocument
        {
            [BsonId]
            public ObjectId Id { get; set; }

            public string VirtualHost { get; set; }

            public string MessageType { get; set; }

            public string Payload { get; set; }
        }

        [BsonIgnoreExtraElements]
        private sealed class RequestDocument
        {
            [BsonId]
            public ObjectId Id { get; set; }

            public string VirtualHost { get; set; }

            public string MessageType { get; set; }

            public string RequestId { get; set; }

            public string Payload { get; set; }

            public DateTime CreatedAtUtc { get; set; }

            public DateTime ExpiresAtUtc { get; set; }
        }

        [BsonIgnoreExtraElements]
        private sealed class ResponseDocument
        {
            [BsonId]
            public string Id { get; set; }

            [BsonIgnoreIfNull]
            public string Payload { get; set; }

            [BsonIgnoreIfNull]
            public string ErrorType { get; set; }

            [BsonIgnoreIfNull]
            public string ErrorMessage { get; set; }

            public DateTime ExpiresAtUtc { get; set; }

            [BsonIgnore]
            public bool IsError => !string.IsNullOrEmpty(ErrorType) || ErrorMessage != null;
        }
    }
}
