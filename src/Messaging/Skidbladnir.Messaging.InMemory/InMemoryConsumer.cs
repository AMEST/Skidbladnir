using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.InMemory
{
    internal class InMemoryConsumer<TMessage, TConsumer> : IInMemoryConsumer<TMessage>
        where TMessage : class, new()
        where TConsumer : class, IMessageConsumer<TMessage>
    {
        private readonly TConsumer _consumer;
        private readonly ILogger<InMemoryConsumer<TMessage, TConsumer>> _logger;
        private readonly InMemoryBusModuleConfiguration _configuration;
        private readonly InMemoryBus _bus;

        public InMemoryConsumer(TConsumer consumer, ILogger<InMemoryConsumer<TMessage, TConsumer>> logger,
            InMemoryBusModuleConfiguration configuration,
            InMemoryBus bus)
        {
            _consumer = consumer;
            _logger = logger;
            _configuration = configuration;
            _bus = bus;
        }

        public async Task Consume(string message, bool isEvent, CancellationToken cancellationToken = default)
        {
            try
            {
                var payload = JsonSerializer.Deserialize<TMessage>(message);
                await _consumer.ConsumeAsync(payload, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                if (!isEvent)
                    await _bus.SendRawAsync(typeof(TMessage), message, _configuration.VirtualHost);
            }
            catch (Exception e)
            {
                if (isEvent)
                {
                    _logger.LogError(e, "Error occurred while consume message");
                    throw;
                }
                _logger.LogError(e, "Error occurred while consume command. Retry send command");
                await _bus.SendRawAsync(typeof(TMessage), message, _configuration.VirtualHost);
            }
        }
    }
}
