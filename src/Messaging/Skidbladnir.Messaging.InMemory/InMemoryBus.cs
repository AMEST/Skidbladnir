using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Skidbladnir.Messaging.InMemory
{
    internal class InMemoryBus : IDisposable
    {
        private const string EventKeyTemplate = "messaging:{0}:event:{1}";
        private const string CommandQueueTemplate = "messaging:{0}:command:{1}.queue";

        private readonly ILogger<InMemoryBus> _logger;
        private readonly InMemoryBusModuleConfiguration _configuration;
        private readonly object _subscriptionLock = new();
        private readonly List<EventSubscription> _subscriptions = new();
        private readonly List<Task> _eventWorkers = new();
        private readonly ConcurrentDictionary<string, Channel<string>> _commandQueues =
            new(StringComparer.Ordinal);
        private bool _disposed;

        public InMemoryBus(ILogger<InMemoryBus> logger, InMemoryBusModuleConfiguration configuration)
        {
            _logger = logger;
            _configuration = configuration;
        }

        public Task PublishAsync(Type messageType, object message)
        {
            var payload = JsonSerializer.Serialize(message);
            var eventKey = GetEventKey(_configuration.VirtualHost, messageType.Name);

            List<EventSubscription> targets;
            lock (_subscriptionLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                targets = _subscriptions
                    .Where(subscription => subscription.EventKey == eventKey)
                    .ToList();
            }

            foreach (var target in targets)
                target.Queue.Writer.TryWrite(payload);

            return Task.CompletedTask;
        }

        public Task SendAsync(Type messageType, object message, string virtualHost)
        {
            var payload = JsonSerializer.Serialize(message);
            return SendRawAsync(messageType, payload, virtualHost);
        }

        public Task SendRawAsync(Type messageType, string message, string virtualHost)
        {
            var queueName = GetCommandQueueName(messageType, virtualHost);
            var queue = GetOrCreateQueue(queueName);
            return queue.Writer.WriteAsync(message).AsTask();
        }

        public Task Subscribe(IInMemoryConsumer consumer, CancellationToken cancellationToken = default)
        {
            var messageType = consumer.GetMessageType();
            var eventKey = GetEventKey(_configuration.VirtualHost, messageType.Name);
            var subscription = new EventSubscription(consumer, eventKey, Channel.CreateUnbounded<string>());

            var worker = ProcessEvents(subscription, cancellationToken);
            lock (_subscriptionLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                _subscriptions.Add(subscription);
                _eventWorkers.Add(worker);
            }

            return Task.CompletedTask;
        }

        public async Task ProcessCommands(IEnumerable<IInMemoryConsumer> consumers, CancellationToken stoppingToken)
        {
            var consumersByMessage = consumers.ToLookup(consumer => consumer.GetMessageType());
            if (consumersByMessage.Count == 0)
                return;

            try
            {
                await Task.WhenAll(consumersByMessage.Select(group => ProcessQueue(group, stoppingToken)));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }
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
                _logger.LogWarning(exception, "In-memory event subscription stopped with an error");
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
        }

        private async Task ProcessEvents(EventSubscription subscription, CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested &&
                       await subscription.Queue.Reader.WaitToReadAsync(cancellationToken))
                {
                    while (!cancellationToken.IsCancellationRequested &&
                           subscription.Queue.Reader.TryRead(out var message))
                    {
                        try
                        {
                            await subscription.Consumer.Consume(message, true, cancellationToken);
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
            }
        }

        private async Task ProcessQueue(IGrouping<Type, IInMemoryConsumer> consumers, CancellationToken stoppingToken)
        {
            var queueName = GetCommandQueueName(consumers.Key, _configuration.VirtualHost);
            var queue = GetOrCreateQueue(queueName);
            var processedMessages = 0;

            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    while (!stoppingToken.IsCancellationRequested && queue.Reader.TryRead(out var command))
                    {
                        await Task.WhenAll(consumers.Select(consumer =>
                            consumer.Consume(command, false, stoppingToken)));
                        processedMessages++;
                    }

                    if (stoppingToken.IsCancellationRequested)
                        break;

                    await queue.Reader.WaitToReadAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }

            if (processedMessages > 0)
                _logger.LogInformation("Processed {ProcessedMessages} commands in queue {Queue}",
                    processedMessages, queueName);
        }

        private Channel<string> GetOrCreateQueue(string queueName)
        {
            return _commandQueues.GetOrAdd(queueName, _ => Channel.CreateUnbounded<string>());
        }

        private string GetCommandQueueName(Type messageType, string virtualHost)
        {
            var queueVirtualHost = string.IsNullOrEmpty(virtualHost) ? _configuration.VirtualHost : virtualHost;
            return string.Format(CommandQueueTemplate, queueVirtualHost, messageType.Name);
        }

        private static string GetEventKey(string virtualHost, string messageTypeName)
        {
            return string.Format(EventKeyTemplate, virtualHost, messageTypeName);
        }

        private sealed class EventSubscription
        {
            public EventSubscription(IInMemoryConsumer consumer, string eventKey, Channel<string> queue)
            {
                Consumer = consumer;
                EventKey = eventKey;
                Queue = queue;
            }

            public IInMemoryConsumer Consumer { get; }

            public string EventKey { get; }

            public Channel<string> Queue { get; }
        }
    }
}
