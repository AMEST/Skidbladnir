using System;
using System.Threading;
using System.Threading.Tasks;

namespace Skidbladnir.Locking.Abstractions
{
    /// <summary>
    ///     Universal lock service that forwards calls to the registered in-memory or distributed lock implementation.
    /// </summary>
    public class DefaultLockService : ILockService
    {
        private readonly IInMemoryLockService _inMemoryLockService;
        private readonly IDistributedLockService _distributedLockService;

        /// <summary>
        ///     Creates a universal lock service.
        /// </summary>
        /// <param name="inMemoryLockService">Registered in-memory lock implementation, if any.</param>
        /// <param name="distributedLockService">Registered distributed lock implementation, if any.</param>
        public DefaultLockService(
            IInMemoryLockService inMemoryLockService = null,
            IDistributedLockService distributedLockService = null)
        {
            _inMemoryLockService = inMemoryLockService;
            _distributedLockService = distributedLockService;
        }

        /// <inheritdoc />
        public Task<LockObject> AcquireLockAsync(
            string key,
            LockScope scope = LockScope.InMemory,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);

            return scope switch
            {
                LockScope.InMemory => AcquireInMemoryLockAsync(key, timeout, cancellationToken),
                LockScope.Distributed => AcquireDistributedLockAsync(key, timeout, cancellationToken),
                _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "Unknown lock scope")
            };
        }

        /// <inheritdoc />
        public Task<LockObject> TryAcquireLockAsync(
            string key,
            LockScope scope = LockScope.InMemory,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);

            return scope switch
            {
                LockScope.InMemory => TryAcquireInMemoryLockAsync(key, timeout, cancellationToken),
                LockScope.Distributed => TryAcquireDistributedLockAsync(key, timeout, cancellationToken),
                _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "Unknown lock scope")
            };
        }

        private Task<LockObject> AcquireInMemoryLockAsync(string key, TimeSpan? timeout,
            CancellationToken cancellationToken)
        {
            if (_inMemoryLockService == null)
                throw new InvalidOperationException(
                    $"No implementation of {nameof(IInMemoryLockService)} is registered");

            return _inMemoryLockService.AcquireLockAsync(key, timeout, cancellationToken);
        }

        private Task<LockObject> AcquireDistributedLockAsync(string key, TimeSpan? timeout,
            CancellationToken cancellationToken)
        {
            if (_distributedLockService == null)
                throw new InvalidOperationException(
                    $"No implementation of {nameof(IDistributedLockService)} is registered");

            return _distributedLockService.AcquireLockAsync(key, timeout, cancellationToken);
        }

        private Task<LockObject> TryAcquireInMemoryLockAsync(string key, TimeSpan? timeout,
            CancellationToken cancellationToken)
        {
            if (_inMemoryLockService == null)
                throw new InvalidOperationException(
                    $"No implementation of {nameof(IInMemoryLockService)} is registered");

            return _inMemoryLockService.TryAcquireLockAsync(key, timeout, cancellationToken);
        }

        private Task<LockObject> TryAcquireDistributedLockAsync(string key, TimeSpan? timeout,
            CancellationToken cancellationToken)
        {
            if (_distributedLockService == null)
                throw new InvalidOperationException(
                    $"No implementation of {nameof(IDistributedLockService)} is registered");

            return _distributedLockService.TryAcquireLockAsync(key, timeout, cancellationToken);
        }
    }
}
