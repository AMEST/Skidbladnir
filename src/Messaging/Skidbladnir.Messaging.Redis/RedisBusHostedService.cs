using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;

namespace Skidbladnir.Messaging.Redis
{
    internal sealed class RedisBusHostedService : BackgroundService
    {
        private readonly RedisBus _bus;
        private readonly IEnumerable<IRedisConsumer> _consumers;
        private readonly SemaphoreSlim _lifecycle = new(1, 1);
        private bool _started;

        public RedisBusHostedService(RedisBus bus, IEnumerable<IRedisConsumer> consumers)
        {
            _bus = bus;
            _consumers = consumers;
        }

        public override async Task StartAsync(CancellationToken cancellationToken)
        {
            await _lifecycle.WaitAsync(cancellationToken);
            try
            {
                if (_started)
                    return;

                foreach (var consumer in _consumers)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await _bus.Subscribe(consumer).WaitAsync(cancellationToken);
                }

                cancellationToken.ThrowIfCancellationRequested();
                await base.StartAsync(cancellationToken);
                _started = true;
            }
            catch
            {
                await _bus.CloseConnectionAsync();
                throw;
            }
            finally
            {
                _lifecycle.Release();
            }
        }

        protected override Task ExecuteAsync(CancellationToken stoppingToken)
        {
            return _bus.ProcessCommands(_consumers, stoppingToken);
        }

        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            try
            {
                await StopBusAsync().WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The caller can stop waiting while the worker and connection finish shutting down.
            }
        }

        private async Task StopBusAsync()
        {
            await _lifecycle.WaitAsync();
            try
            {
                if (!_started)
                    return;

                await base.StopAsync(CancellationToken.None);
                _started = false;
                await _bus.CloseConnectionAsync();
            }
            finally
            {
                _lifecycle.Release();
            }
        }
    }
}
