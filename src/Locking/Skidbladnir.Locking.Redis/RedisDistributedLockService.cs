using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RedLockNet;
using RedLockNet.SERedis;
using RedLockNet.SERedis.Configuration;
using Skidbladnir.Locking.Abstractions;
using StackExchange.Redis;

namespace Skidbladnir.Locking.Redis
{
    /// <summary>
    ///     Distributed lock service backed by Redis using the RedLock algorithm.
    /// </summary>
    public class RedisDistributedLockService : IDistributedLockService, IAsyncDisposable, IDisposable
    {
        private readonly RedisLockModuleConfiguration _configuration;
        private readonly ILoggerFactory _loggerFactory;
        private readonly SemaphoreSlim _initLock = new(1, 1);
        private ConnectionMultiplexer _multiplexer;
        private RedLockFactory _factory;
        private int _disposed;

        /// <summary>
        ///     Creates a Redis distributed lock service. The connection is opened on first use.
        /// </summary>
        public RedisDistributedLockService(
            RedisLockModuleConfiguration configuration,
            ILoggerFactory loggerFactory = null)
        {
            ArgumentNullException.ThrowIfNull(configuration);
            configuration.Validate();
            _configuration = configuration;
            _loggerFactory = loggerFactory;
        }

        /// <inheritdoc />
        public async Task<LockObject> AcquireLockAsync(string key, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            cancellationToken.ThrowIfCancellationRequested();
            if (Volatile.Read(ref _disposed) != 0)
                throw new ObjectDisposedException(nameof(RedisDistributedLockService));

            var waitTimeout = timeout ?? _configuration.DefaultTimeout;
            if (waitTimeout < TimeSpan.Zero && waitTimeout != Timeout.InfiniteTimeSpan)
                throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "Timeout cannot be negative");

            var waitTime = waitTimeout == Timeout.InfiniteTimeSpan ? TimeSpan.MaxValue : waitTimeout;
            var factory = await GetFactoryAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var redLock = await factory.CreateLockAsync(
                key,
                _configuration.LockExpiry,
                waitTime,
                _configuration.RetryTime).ConfigureAwait(false);

            if (cancellationToken.IsCancellationRequested)
            {
                redLock.Dispose();
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (!redLock.IsAcquired)
            {
                redLock.Dispose();
                throw new AcquireLockException(
                    $"Ошибка получения блокировки на ресурс `{key}`. Время ожидания блокировки истекло");
            }

            var lockObject = new LockObject();
            lockObject.ReleaseToken.Register(() =>
            {
                try
                {
                    redLock.Dispose();
                }
                catch
                {
                    // The lock will expire on the Redis side anyway.
                }
            });
            return lockObject;
        }

        /// <inheritdoc />
        public async Task<LockObject> TryAcquireLockAsync(string key, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                return await AcquireLockAsync(key, timeout, cancellationToken).ConfigureAwait(false);
            }
            catch (AcquireLockException)
            {
                return null;
            }
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            await _initLock.WaitAsync().ConfigureAwait(false);
            try
            {
                _factory?.Dispose();
                _multiplexer?.Dispose();
                _factory = null;
                _multiplexer = null;
            }
            finally
            {
                _initLock.Release();
                _initLock.Dispose();
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        private async Task<RedLockFactory> GetFactoryAsync(CancellationToken cancellationToken = default)
        {
            if (_factory != null)
                return _factory;

            await _initLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Volatile.Read(ref _disposed) != 0)
                    throw new ObjectDisposedException(nameof(RedisDistributedLockService));
                if (_factory != null)
                    return _factory;

                ConnectionMultiplexer multiplexer = null;
                RedLockFactory factory = null;
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    multiplexer = await ConnectionMultiplexer.ConnectAsync(_configuration.ConnectionString)
                        .ConfigureAwait(false);
                    var redLockMultiplexer = new RedLockMultiplexer(multiplexer)
                    {
                        RedisDatabase = _configuration.Database,
                        RedisKeyFormat = _configuration.KeyFormat
                    };
                    factory = RedLockFactory.Create(
                        new List<RedLockMultiplexer> { redLockMultiplexer },
                        loggerFactory: _loggerFactory);
                    _multiplexer = multiplexer;
                    _factory = factory;
                    return factory;
                }
                catch
                {
                    factory?.Dispose();
                    multiplexer?.Dispose();
                    throw;
                }
            }
            finally
            {
                _initLock.Release();
            }
        }
    }
}
