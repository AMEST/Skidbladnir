using System;
using System.Threading;
using System.Threading.Tasks;
using Cronos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Skidbladnir.Modules
{
    public abstract class ScheduledModule : RunnableModule
    {
        private readonly object _sync = new();
        private CancellationTokenSource _scheduleCancellationTokenSource;
        private Task _executingTask;

        /// <summary>
        /// Cron rule for running scheduled module
        /// </summary>
        public abstract string CronExpression { get; }

        /// <summary>
        /// Method that is run based on Cron expression
        /// </summary>
        public abstract Task ExecuteAsync(IServiceProvider provider, CancellationToken cancellationToken = default);

        /// <inheritdoc />
        public override Task StartAsync(IServiceProvider provider, CancellationToken cancellationToken = default)
        {
            var fields = CronExpression?.Split((char[])null, StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();
            var cronExpression = fields.Length == 6
                ? Cronos.CronExpression.Parse(CronExpression, CronFormat.IncludeSeconds)
                : Cronos.CronExpression.Parse(CronExpression);
            lock (_sync)
            {
                if (_executingTask != null && !_executingTask.IsCompleted)
                    throw new InvalidOperationException(
                        $"Scheduled module {GetType().Name} is already running");

                _scheduleCancellationTokenSource?.Dispose();
                _scheduleCancellationTokenSource = new CancellationTokenSource();
                var token = _scheduleCancellationTokenSource.Token;
                _executingTask = Task.Run(() => RunAsync(provider, cronExpression, token), token);
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public override async Task StopAsync(CancellationToken cancellationToken = default)
        {
            Task task;
            CancellationTokenSource cts;
            lock (_sync)
            {
                task = _executingTask;
                cts = _scheduleCancellationTokenSource;
                _executingTask = null;
                _scheduleCancellationTokenSource = null;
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

        private async Task RunAsync(IServiceProvider provider, CronExpression cronExpression, CancellationToken token)
        {
            var logger = provider?.GetService<ILoggerFactory>()?.CreateLogger(GetType()) ?? NullLogger.Instance;
            try
            {
                while (!token.IsCancellationRequested)
                {
                    var nextOccurrence = cronExpression.GetNextOccurrence(DateTime.UtcNow);
                    if (nextOccurrence == null)
                    {
                        logger.LogInformation("Scheduled module {Module} has no next occurrence and will stop",
                            GetType());
                        break;
                    }

                    var delay = nextOccurrence.Value - DateTime.UtcNow;
                    if (delay > TimeSpan.Zero)
                        await Task.Delay(delay, token).ConfigureAwait(false);

                    try
                    {
                        await ExecuteAsync(provider, token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception e)
                    {
                        logger.LogError(e, "Error executing scheduled module {Module}", GetType());
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
        }
    }
}
