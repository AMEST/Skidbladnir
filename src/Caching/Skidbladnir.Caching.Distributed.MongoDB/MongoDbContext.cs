using System;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;

namespace Skidbladnir.Caching.Distributed.MongoDB
{
    internal sealed class MongoDbContext : IDisposable
    {
        private const string CollectionName = "DistributedCache";
        private static readonly CreateIndexModel<CacheEntry> ExpirationIndex = new CreateIndexModel<CacheEntry>(
            Builders<CacheEntry>.IndexKeys.Ascending(entry => entry.ExpiresAtUtc),
            new CreateIndexOptions { ExpireAfter = TimeSpan.Zero, Sparse = true });

        private readonly Lazy<MongoClient> _client;
        private readonly Lazy<IMongoCollection<CacheEntry>> _collection;
        private readonly SemaphoreSlim _indexLock = new SemaphoreSlim(1);
        private volatile bool _indexReady;

        public MongoDbContext(DistributedCacheMongoModuleConfiguration configuration)
        {
            var url = MongoUrl.Create(configuration.ConnectionString);
            if (string.IsNullOrEmpty(url.DatabaseName))
                throw new ArgumentException("The MongoDB cache connection string must specify a database.", nameof(configuration));

            _client = new Lazy<MongoClient>(() => new MongoClient(url));
            _collection = new Lazy<IMongoCollection<CacheEntry>>(
                () => _client.Value.GetDatabase(url.DatabaseName).GetCollection<CacheEntry>(CollectionName));
            _indexReady = !configuration.CreateExpirationIndex;
        }

        public IMongoCollection<CacheEntry> GetCollection()
        {
            var collection = _collection.Value;
            if (_indexReady)
                return collection;

            _indexLock.Wait();
            try
            {
                if (!_indexReady)
                {
                    collection.Indexes.CreateOne(ExpirationIndex);
                    _indexReady = true;
                }
                return collection;
            }
            finally
            {
                _indexLock.Release();
            }
        }

        public async ValueTask<IMongoCollection<CacheEntry>> GetCollectionAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var collection = _collection.Value;
            if (_indexReady)
                return collection;

            await _indexLock.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (!_indexReady)
                {
                    await collection.Indexes.CreateOneAsync(ExpirationIndex, cancellationToken: token)
                        .ConfigureAwait(false);
                    _indexReady = true;
                }
                return collection;
            }
            finally
            {
                _indexLock.Release();
            }
        }

        public void Dispose()
        {
            if (_client.IsValueCreated)
                _client.Value.Dispose();
            _indexLock.Dispose();
        }
    }
}