using System;
using System.Threading;
using System.Threading.Tasks;

namespace Skidbladnir.Locking.Abstractions
{
    /// <summary>
    ///     Universal lock service that can acquire in-memory or distributed locks.
    /// </summary>
    public interface ILockService
    {
        /// <summary>
        ///     Acquire a lock for the specified resource.
        /// </summary>
        /// <param name="key">Resource key.</param>
        /// <param name="scope">Lock scope.</param>
        /// <param name="timeout">Maximum time to wait for the lock. The implementation default is used when null.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        Task<LockObject> AcquireLockAsync(string key, LockScope scope = LockScope.InMemory, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        ///     Try to acquire a lock for the specified resource. Returns <c>null</c> when the timeout expires.
        /// </summary>
        /// <param name="key">Resource key.</param>
        /// <param name="scope">Lock scope.</param>
        /// <param name="timeout">Maximum time to wait for the lock. The implementation default is used when null.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        Task<LockObject> TryAcquireLockAsync(string key, LockScope scope = LockScope.InMemory, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }
}
