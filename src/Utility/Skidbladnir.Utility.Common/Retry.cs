using System;
using System.Threading;
using System.Threading.Tasks;

namespace Skidbladnir.Utility.Common
{
    public static class Retry
    {
        public static async Task<T> Do<T>(Func<Task<T>> action, int retryCount = 3, TimeSpan delay = default,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(action);
            if (retryCount < 0)
                throw new ArgumentOutOfRangeException(nameof(retryCount), retryCount, "Retry count cannot be negative");

            var attempts = retryCount + 1;
            for (var attempt = 1; ; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return await action().ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch when (attempt < attempts)
                {
                    // Retry any failure until the configured attempt count is exhausted.
                }

                if (delay > TimeSpan.Zero)
                    await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
        }

        public static async Task Do(Func<Task> action, int retryCount = 3, TimeSpan delay = default,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(action);
            await Do<object>(async () =>
            {
                await action().ConfigureAwait(false);
                return null;
            }, retryCount, delay, cancellationToken).ConfigureAwait(false);
        }
    }
}
