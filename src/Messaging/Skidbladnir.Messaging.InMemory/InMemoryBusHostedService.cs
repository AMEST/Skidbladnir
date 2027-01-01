using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;

namespace Skidbladnir.Messaging.InMemory
{
    internal sealed class InMemoryBusHostedService : BackgroundService
    {
        private readonly InMemoryBus _bus;
        private readonly IEnumerable<IInMemoryConsumer> _consumers;
        private readonly IEnumerable<IInMemoryRequestConsumer> _requestConsumers;
        private readonly SemaphoreSlim _lifecycle = new(1, 1);
        private CancellationTokenSource _subscriptionCancellation;
        private bool _started;

        public InMemoryBusHostedService(InMemoryBus bus, IEnumerable<IInMemoryConsumer> consumers,
            IEnumerable<IInMemoryRequestConsumer> requestConsumers)
        {
            _bus = bus;
            _consumers = consumers;
            _requestConsumers = requestConsumers;
        }

        public override async Task StartAsync(CancellationToken cancellationToken)
        {
            await _lifecycle.WaitAsync(cancellationToken);
            try
            {
                if (_started)
                    return;

                _bus.ValidateRequestConsumers(_requestConsumers);
                _subscriptionCancellation = new CancellationTokenSource();
                var subscriptionToken = _subscriptionCancellation.Token;
                foreach (var consumer in _consumers)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await _bus.Subscribe(consumer, subscriptionToken).WaitAsync(cancellationToken);
                }

                cancellationToken.ThrowIfCancellationRequested();
                await base.StartAsync(cancellationToken);
                _started = true;
            }
            catch
            {
                _subscriptionCancellation?.Cancel();
                await _bus.CloseConnectionAsync();
                _subscriptionCancellation?.Dispose();
                _subscriptionCancellation = null;
                throw;
            }
            finally
            {
                _lifecycle.Release();
            }
        }

        protected override Task ExecuteAsync(CancellationToken stoppingToken)
        {
            return Task.WhenAll(
                _bus.ProcessCommands(_consumers, stoppingToken),
                _bus.ProcessRequests(_requestConsumers, stoppingToken));
        }

        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            try
            {
                await StopBusAsync().WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The caller can stop waiting while the worker finishes shutting down.
            }
        }

        private async Task StopBusAsync()
        {
            await _lifecycle.WaitAsync();
            try
            {
                if (!_started)
                    return;

                _subscriptionCancellation?.Cancel();
                await base.StopAsync(CancellationToken.None);
                _started = false;
                _subscriptionCancellation?.Dispose();
                _subscriptionCancellation = null;
                await _bus.CloseConnectionAsync();
            }
            finally
            {
                _lifecycle.Release();
            }
        }
    }
}
