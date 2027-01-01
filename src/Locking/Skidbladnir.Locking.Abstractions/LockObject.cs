using System;
using System.Threading;
using System.Threading.Tasks;

namespace Skidbladnir.Locking.Abstractions
{
    /// <summary>
    ///     Acquired lock. Dispose or release it to release the underlying lock.
    /// </summary>
    public class LockObject : IDisposable, IAsyncDisposable
    {
        private readonly CancellationTokenSource _releaseCts = new();
        private int _released;

        /// <summary>
        ///     Token that is cancelled when the lock is released.
        /// </summary>
        public CancellationToken ReleaseToken => _releaseCts.Token;

        /// <summary>
        ///     Whether the lock has already been released.
        /// </summary>
        public bool IsReleased => Volatile.Read(ref _released) != 0;

        /// <summary>
        ///     Release the lock.
        /// </summary>
        public void Release()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0)
                return;

            try
            {
                _releaseCts.Cancel();
            }
            finally
            {
                _releaseCts.Dispose();
            }
        }

        /// <inheritdoc />
        public void Dispose() => Release();

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            Release();
            return ValueTask.CompletedTask;
        }
    }
}
