using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;
using Skidbladnir.Locking.Abstractions;

namespace Skidbladnir.Locking.MongoDB
{
    /// <summary>
    ///     Distributed lock service backed by MongoDB documents with an expiring lease.
    /// </summary>
    public class MongoDbDistributedLockService : IDistributedLockService, IDisposable
    {
        private readonly MongoDbLockModuleConfiguration _configuration;
        private readonly Lazy<MongoClient> _client;
        private readonly Lazy<IMongoCollection<LockDocument>> _collection;
        private int _disposed;

        /// <summary>
        ///     Creates a MongoDB distributed lock service. The client is connected lazily on first use.
        /// </summary>
        public MongoDbDistributedLockService(MongoDbLockModuleConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(configuration);
            configuration.Validate();
            _configuration = configuration;

            var url = MongoUrl.Create(configuration.ConnectionString);
            var databaseName = string.IsNullOrWhiteSpace(url.DatabaseName)
                ? MongoDbLockModuleConfiguration.DefaultDatabaseName
                : url.DatabaseName;
            var collectionName = string.IsNullOrWhiteSpace(configuration.CollectionName)
                ? MongoDbLockModuleConfiguration.DefaultCollectionName
                : configuration.CollectionName;

            _client = new Lazy<MongoClient>(() => new MongoClient(url));
            _collection = new Lazy<IMongoCollection<LockDocument>>(
                () => _client.Value.GetDatabase(databaseName).GetCollection<LockDocument>(collectionName));
        }

        /// <inheritdoc />
        public async Task<LockObject> AcquireLockAsync(string key, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            cancellationToken.ThrowIfCancellationRequested();
            if (Volatile.Read(ref _disposed) != 0)
                throw new ObjectDisposedException(nameof(MongoDbDistributedLockService));

            var waitTimeout = timeout ?? _configuration.DefaultTimeout;
            if (waitTimeout < TimeSpan.Zero && waitTimeout != Timeout.InfiniteTimeSpan)
                throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "Timeout cannot be negative");

            var collection = _collection.Value;
            var owner = Guid.NewGuid().ToString("N");
            var waitUntil = waitTimeout == Timeout.InfiniteTimeSpan
                ? DateTime.MaxValue
                : DateTime.UtcNow.Add(waitTimeout);

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Volatile.Read(ref _disposed) != 0)
                    throw new ObjectDisposedException(nameof(MongoDbDistributedLockService));

                var now = DateTime.UtcNow;
                var expiresAtUtc = AddSafely(now, _configuration.LockExpiry);
                var document = new LockDocument
                {
                    Id = key,
                    Owner = owner,
                    ExpiresAtUtc = expiresAtUtc
                };

                try
                {
                    await collection.InsertOneAsync(document, cancellationToken: cancellationToken)
                        .ConfigureAwait(false);
                    return CreateLockObject(collection, key, owner);
                }
                catch (MongoException exception) when (IsDuplicateKey(exception))
                {
                    var expiredFilter = Builders<LockDocument>.Filter.And(
                        Builders<LockDocument>.Filter.Eq(lockDocument => lockDocument.Id, key),
                        Builders<LockDocument>.Filter.Lte(lockDocument => lockDocument.ExpiresAtUtc, now));
                    var takeoverUpdate = Builders<LockDocument>.Update
                        .Set(lockDocument => lockDocument.Owner, owner)
                        .Set(lockDocument => lockDocument.ExpiresAtUtc, expiresAtUtc);
                    var takeover = await collection
                        .UpdateOneAsync(expiredFilter, takeoverUpdate, cancellationToken: cancellationToken)
                        .ConfigureAwait(false);
                    if (takeover.MatchedCount == 1)
                        return CreateLockObject(collection, key, owner);
                }

                var currentTime = DateTime.UtcNow;
                if (currentTime >= waitUntil)
                    throw new AcquireLockException(
                        $"Ошибка получения блокировки на ресурс `{key}`. Время ожидания блокировки истекло");

                var delay = _configuration.RetryDelay;
                if (waitUntil != DateTime.MaxValue && currentTime + delay > waitUntil)
                    delay = waitUntil - currentTime;
                if (delay > TimeSpan.Zero)
                    await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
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
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            if (_client.IsValueCreated)
                _client.Value.Dispose();
        }

        private LockObject CreateLockObject(IMongoCollection<LockDocument> collection, string key, string owner)
        {
            var lockObject = new LockObject();
            var renewalCts = new CancellationTokenSource();
            var renewalTask = RenewLockAsync(collection, key, owner, renewalCts.Token);
            lockObject.ReleaseToken.Register(() =>
            {
                renewalCts.Cancel();
                try
                {
                    renewalTask.GetAwaiter().GetResult();
                }
                catch (OperationCanceledException)
                {
                }
                catch
                {
                    // Renewal errors must not prevent releasing the lock.
                }

                try
                {
                    var filter = Builders<LockDocument>.Filter.And(
                        Builders<LockDocument>.Filter.Eq(lockDocument => lockDocument.Id, key),
                        Builders<LockDocument>.Filter.Eq(lockDocument => lockDocument.Owner, owner));
                    collection.DeleteOne(filter);
                }
                catch
                {
                    // The lock will expire on its own if it cannot be deleted now.
                }
                finally
                {
                    renewalCts.Dispose();
                }
            });
            return lockObject;
        }

        private async Task RenewLockAsync(
            IMongoCollection<LockDocument> collection,
            string key,
            string owner,
            CancellationToken cancellationToken)
        {
            var renewalInterval = TimeSpan.FromTicks(
                Math.Max(_configuration.LockExpiry.Ticks / 3, TimeSpan.FromMilliseconds(10).Ticks));
            try
            {
                while (true)
                {
                    await Task.Delay(renewalInterval, cancellationToken).ConfigureAwait(false);
                    var filter = Builders<LockDocument>.Filter.And(
                        Builders<LockDocument>.Filter.Eq(lockDocument => lockDocument.Id, key),
                        Builders<LockDocument>.Filter.Eq(lockDocument => lockDocument.Owner, owner));
                    var update = Builders<LockDocument>.Update.Set(
                        lockDocument => lockDocument.ExpiresAtUtc,
                        AddSafely(DateTime.UtcNow, _configuration.LockExpiry));
                    var result = await collection.UpdateOneAsync(
                        filter,
                        update,
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                    if (result.MatchedCount == 0)
                        return;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch
            {
                // Stop renewing; the lease will expire if the lock cannot be renewed.
            }
        }

        private static bool IsDuplicateKey(MongoException exception)
        {
            return exception switch
            {
                MongoWriteException writeException =>
                    writeException.WriteError?.Category == ServerErrorCategory.DuplicateKey,
                MongoCommandException commandException => commandException.Code == 11000,
                MongoBulkWriteException bulkWriteException => bulkWriteException.WriteErrors.Any(
                    error => error.Category == ServerErrorCategory.DuplicateKey),
                _ => false
            };
        }

        private static DateTime AddSafely(DateTime time, TimeSpan lifetime)
        {
            return time.AddTicks(Math.Min(lifetime.Ticks, DateTime.MaxValue.Ticks - time.Ticks));
        }
    }
}
