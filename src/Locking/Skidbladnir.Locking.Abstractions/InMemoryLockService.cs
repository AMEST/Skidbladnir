using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Skidbladnir.Locking.Abstractions
{
    /// <summary>
    ///     In-memory lock service based on semaphores.
    /// </summary>
    public class InMemoryLockService : IInMemoryLockService, IAsyncDisposable, IDisposable
    {
        private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

        private static readonly TimeSpan ClearLocksTimerPeriod = TimeSpan.FromMinutes(5);

        private readonly object _sync = new();
        private readonly Dictionary<string, LockEntry> _locks = new(StringComparer.Ordinal);
        private readonly PeriodicTimer _clearLocksTimer;
        private readonly CancellationTokenSource _clearLocksCts = new();
        private readonly Task _clearLocksTask;
        private int _disposed;

        /// <summary>
        ///     Creates an instance of <see cref="InMemoryLockService" />.
        /// </summary>
        public InMemoryLockService()
        {
            _clearLocksTimer = new PeriodicTimer(ClearLocksTimerPeriod);
            _clearLocksTask = RunTimer();
        }

        /// <inheritdoc />
        public async Task<LockObject> AcquireLockAsync(string key, TimeSpan? timeout = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            var waitTimeout = timeout ?? DefaultTimeout;
            if (waitTimeout < TimeSpan.Zero && waitTimeout != Timeout.InfiniteTimeSpan)
                throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "Timeout cannot be negative");

            LockEntry entry;
            lock (_sync)
            {
                if (_disposed != 0)
                    throw new ObjectDisposedException(nameof(InMemoryLockService));

                if (!_locks.TryGetValue(key, out entry))
                {
                    entry = new LockEntry();
                    _locks.Add(key, entry);
                }

                entry.References++;
            }

            using var timeoutToken = new CancellationTokenSource(waitTimeout);
            try
            {
                await entry.Semaphore.WaitAsync(timeoutToken.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException e)
            {
                ReleaseReference(entry);
                throw new AquireLockException(
                    $"Ошибка получения блокировки на ресурс `{key}`. Время ожидания блокировки истекло", e);
            }
            catch
            {
                ReleaseReference(entry);
                throw;
            }

            var lockObject = new LockObject();
            lockObject.ReleaseToken.Register(() => ReleaseEntry(entry));
            return lockObject;
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            _clearLocksCts.Cancel();
            _clearLocksTimer.Dispose();
            await _clearLocksTask.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            _clearLocksCts.Dispose();
            DisposeLocks();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        private void ReleaseReference(LockEntry entry)
        {
            lock (_sync)
            {
                if (!entry.Disposed)
                    entry.References--;
            }
        }

        private void ReleaseEntry(LockEntry entry)
        {
            lock (_sync)
            {
                if (entry.Disposed)
                    return;

                entry.References--;
                entry.Semaphore.Release();
            }
        }

        private void DisposeLocks()
        {
            lock (_sync)
            {
                foreach (var entry in _locks.Values)
                {
                    entry.Disposed = true;
                    entry.Semaphore.Dispose();
                }

                _locks.Clear();
            }
        }

        private async Task RunTimer()
        {
            try
            {
                while (await _clearLocksTimer.WaitForNextTickAsync(_clearLocksCts.Token).ConfigureAwait(false))
                    ClearLocks();
            }
            catch (OperationCanceledException)
            {
            }
        }

        private void ClearLocks()
        {
            lock (_sync)
            {
                if (_disposed != 0)
                    return;

                List<string> keysToRemove = null;
                foreach (var pair in _locks)
                {
                    if (pair.Value.References != 0)
                        continue;

                    keysToRemove ??= new List<string>();
                    keysToRemove.Add(pair.Key);
                }

                if (keysToRemove == null)
                    return;

                foreach (var key in keysToRemove)
                {
                    if (!_locks.Remove(key, out var entry))
                        continue;

                    entry.Disposed = true;
                    entry.Semaphore.Dispose();
                }
            }
        }

        private sealed class LockEntry
        {
            public SemaphoreSlim Semaphore { get; } = new(1, 1);

            public int References { get; set; }

            public bool Disposed { get; set; }
        }
    }
}
