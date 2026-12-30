using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Skidbladnir.Modules
{
    public abstract class BackgroundModule : RunnableModule
    {
        private readonly object _sync = new();
        private Task _executingTask;
        private CancellationTokenSource _stoppingTokenSource;

        /// <summary>
        /// The method that starts and continues in the background
        /// </summary>
        public abstract Task ExecuteAsync(IServiceProvider provider, CancellationToken cancellationToken = default);

        public override Task StartAsync(IServiceProvider provider, CancellationToken cancellationToken = default)
        {
            lock (_sync)
            {
                if (_executingTask != null && !_executingTask.IsCompleted)
                    throw new InvalidOperationException($"Background module {GetType().Name} is already running");

                _stoppingTokenSource?.Dispose();
                _stoppingTokenSource = new CancellationTokenSource();
                var token = _stoppingTokenSource.Token;
                _executingTask = RunAsync(provider, token);
                return _executingTask.IsCompleted ? _executingTask : Task.CompletedTask;
            }
        }

        public override async Task StopAsync(CancellationToken cancellationToken = default)
        {
            Task task;
            CancellationTokenSource cts;
            lock (_sync)
            {
                task = _executingTask;
                cts = _stoppingTokenSource;
                _executingTask = null;
                _stoppingTokenSource = null;
            }

            if (cts == null)
                return;

            try
            {
                cts.Cancel();
                if (task != null)
                    await Task.WhenAny(task, Task.Delay(Timeout.Infinite, cancellationToken)).ConfigureAwait(false);
            }
            finally
            {
                cts.Dispose();
            }
        }

        private async Task RunAsync(IServiceProvider provider, CancellationToken cancellationToken)
        {
            try
            {
                await ExecuteAsync(provider, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception e)
            {
                var logger = provider?.GetService<ILoggerFactory>()?.CreateLogger(GetType()) ?? NullLogger.Instance;
                logger.LogError(e, "Background module {Module} failed", GetType());
            }
        }
    }
}
