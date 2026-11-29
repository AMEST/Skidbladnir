using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using MongoDB.Driver;

namespace Skidbladnir.Caching.Distributed.MongoDB
{
    internal sealed class MongoDbCache : IDistributedCache
    {
        private static readonly FilterDefinitionBuilder<CacheEntry> Filters = Builders<CacheEntry>.Filter;
        private static readonly ProjectionDefinition<CacheEntry, CacheEntry> Metadata =
            Builders<CacheEntry>.Projection.Exclude(entry => entry.Value);
        private static readonly ReplaceOptions Upsert = new ReplaceOptions { IsUpsert = true };

        private readonly MongoDbContext _dbContext;

        public MongoDbCache(MongoDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public byte[] Get(string key) => Access(key, includeValue: true);

        public Task<byte[]> GetAsync(string key, CancellationToken token = default) =>
            AccessAsync(key, includeValue: true, token);

        public void Refresh(string key) => Access(key, includeValue: false);

        public Task RefreshAsync(string key, CancellationToken token = default) =>
            AccessAsync(key, includeValue: false, token);

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            var entry = CacheEntry.Create(key, value, options, DateTime.UtcNow);
            _dbContext.GetCollection().ReplaceOne(ByKey(key), entry, Upsert);
        }

        public async Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options,
            CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            var entry = CacheEntry.Create(key, value, options, DateTime.UtcNow);
            var collection = await _dbContext.GetCollectionAsync(token).ConfigureAwait(false);
            await collection.ReplaceOneAsync(ByKey(key), entry, Upsert, token).ConfigureAwait(false);
        }

        public void Remove(string key)
        {
            ArgumentNullException.ThrowIfNull(key);
            _dbContext.GetCollection().DeleteOne(ByKey(key));
        }

        public async Task RemoveAsync(string key, CancellationToken token = default)
        {
            ArgumentNullException.ThrowIfNull(key);
            var collection = await _dbContext.GetCollectionAsync(token).ConfigureAwait(false);
            await collection.DeleteOneAsync(ByKey(key), token).ConfigureAwait(false);
        }

        private byte[] Access(string key, bool includeValue)
        {
            ArgumentNullException.ThrowIfNull(key);
            var collection = _dbContext.GetCollection();
            var entry = FindActiveEntry(collection, key, includeValue).FirstOrDefault();
            if (entry == null)
                return null;

            var (isExpired, update) = entry.Access(DateTime.UtcNow);
            if (update != null)
                collection.UpdateOne(ByVersion(entry), update);

            return isExpired ? null : entry.Value;
        }

        private async Task<byte[]> AccessAsync(string key, bool includeValue, CancellationToken token)
        {
            ArgumentNullException.ThrowIfNull(key);
            var collection = await _dbContext.GetCollectionAsync(token).ConfigureAwait(false);
            var entry = await FindActiveEntry(collection, key, includeValue).FirstOrDefaultAsync(token)
                .ConfigureAwait(false);
            if (entry == null)
                return null;

            var (isExpired, update) = entry.Access(DateTime.UtcNow);
            if (update != null)
                await collection.UpdateOneAsync(ByVersion(entry), update, cancellationToken: token)
                    .ConfigureAwait(false);

            return isExpired ? null : entry.Value;
        }

        private static IFindFluent<CacheEntry, CacheEntry> FindActiveEntry(
            IMongoCollection<CacheEntry> collection, string key, bool includeValue)
        {
            var filter = ByKey(key) & (Filters.Eq(entry => entry.ExpiresAtUtc, null) |
                                       Filters.Gt(entry => entry.ExpiresAtUtc, DateTime.UtcNow));
            var find = collection.Find(filter);
            return includeValue ? find : find.Project(Metadata);
        }

        private static FilterDefinition<CacheEntry> ByKey(string key) => Filters.Eq(entry => entry.Id, key);

        // A refresh can only modify the version read by this operation.
        private static FilterDefinition<CacheEntry> ByVersion(CacheEntry entry) =>
            ByKey(entry.Id) & Filters.Eq(current => current.Version, entry.Version);
    }
}