using System;
using System.Threading.Tasks;

namespace Skidbladnir.Locking.Abstractions
{
    /// <summary>
    ///     In-memory lock service scoped to the current process.
    /// </summary>
    public interface IInMemoryLockService
    {
        /// <summary>
        ///     Acquire a lock for the specified resource.
        /// </summary>
        /// <param name="key">Resource key.</param>
        /// <param name="timeout">Maximum time to wait for the lock. The implementation default is used when null.</param>
        Task<LockObject> AcquireLockAsync(string key, TimeSpan? timeout = null);
    }
}
