using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace Skidbladnir.Messaging.MongoDB
{
    internal class MongoBus : IDisposable
    {
        private const string DefaultDatabaseName = "skidbladnir_messaging";
        private const string EventCollectionName = "messaging_events";
        private const string CommandCollectionName = "messaging_commands";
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

        private readonly ILogger<MongoBus> _logger;
        private readonly MongoDbBusModuleConfiguration _configuration;
        private readonly MongoClient _client;
        private readonly IMongoDatabase _database;
        private readonly IMongoCollection<EventDocument> _events;
        private readonly IMongoCollection<CommandDocument> _commands;
        private readonly SemaphoreSlim _setupLock = new(1, 1);
        private readonly object _subscriptionLock = new();
        private readonly List<EventSubscription> _subscriptions = new();
        private readonly List<Task> _eventWorkers = new();
        private bool _eventCollectionReady;
        private bool _commandIndexReady;
        private bool _disposed;

        public MongoBus(ILogger<MongoBus> logger, MongoDbBusModuleConfiguration configuration)
        {
            _logger = logger;
            _configuration = configuration;
            var url = MongoUrl.Create(configuration.ConnectionString);
            var databaseName = string.IsNullOrEmpty(url.DatabaseName) ? DefaultDatabaseName : url.DatabaseName;
            _client = new MongoClient(url);
            _database = _client.GetDatabase(databaseName);
            _events = _database.GetCollection<EventDocument>(EventCollectionName);
            _commands = _database.GetCollection<CommandDocument>(CommandCollectionName);
        }

        public async Task PublishAsync(Type messageType, object message)
        {
            var payload = JsonSerializer.Serialize(message);
            var document = new EventDocument
            {
                Kind = EventKind,
                VirtualHost = _configuration.VirtualHost,
                MessageType = messageType.Name,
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
                MessageType = messageType.Name,
                Payload = message
            };
            await _commands.InsertOneAsync(command, new InsertOneOptions(), CancellationToken.None);
        }

        public async Task Subscribe(IMongoConsumer consumer, CancellationToken cancellationToken = default)
        {
            var messageType = consumer.GetMessageType();
            var subscription = new EventSubscription(consumer, messageType.Name, Guid.NewGuid().ToString("N"));
            await EnsureEventCollectionAsync(cancellationToken);

            var marker = new EventDocument
            {
                Kind = MarkerKind,
                VirtualHost = _configuration.VirtualHost,
                MessageType = messageType.Name,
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
            var messageType = consumers.Key.Name;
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

        private string GetQueueVirtualHost(string virtualHost)
        {
            return string.IsNullOrEmpty(virtualHost) ? _configuration.VirtualHost : virtualHost;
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
    }
}
