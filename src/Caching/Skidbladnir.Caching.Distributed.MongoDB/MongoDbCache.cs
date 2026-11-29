using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Skidbladnir.Caching.Distributed.MongoDB
{
    internal sealed class MongoDbCache : IDistributedCache
    {
        // Re-read once if the entry changes or expires before its update.
        private const int AccessAttempts = 2;

        private static readonly FilterDefinitionBuilder<CacheEntry> Filters = Builders<CacheEntry>.Filter;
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
            ValidateSetArguments(key, value, options);
            var collection = _dbContext.GetCollection();
            var entry = CacheEntry.Create(key, value, options, DateTime.UtcNow);
            collection.ReplaceOne(ByKey(key), entry, Upsert);
        }

        public async Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options,
            CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            ValidateSetArguments(key, value, options);
            var collection = await _dbContext.GetCollectionAsync(token).ConfigureAwait(false);
            var entry = CacheEntry.Create(key, value, options, DateTime.UtcNow);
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
            for (var attempt = 0; attempt < AccessAttempts; attempt++)
            {
                var entry = FindActiveEntry(collection, key, includeValue).FirstOrDefault();
                if (entry == null)
                    return null;

                var (isExpired, update) = entry.Access(DateTime.UtcNow);
                if (update == null)
                    return isExpired ? null : entry.Value;

                var checkMatch = includeValue && !isExpired;
                var result = GetUpdateCollection(collection, checkMatch).UpdateOne(ForUpdate(entry, isExpired), update);
                if (!checkMatch)
                    return null;
                if (result.MatchedCount > 0)
                    return entry.Value;
            }

            return null;
        }

        private async Task<byte[]> AccessAsync(string key, bool includeValue, CancellationToken token)
        {
            ArgumentNullException.ThrowIfNull(key);
            var collection = await _dbContext.GetCollectionAsync(token).ConfigureAwait(false);
            for (var attempt = 0; attempt < AccessAttempts; attempt++)
            {
                var entry = await FindActiveEntry(collection, key, includeValue).FirstOrDefaultAsync(token)
                    .ConfigureAwait(false);
                if (entry == null)
                    return null;

                var (isExpired, update) = entry.Access(DateTime.UtcNow);
                if (update == null)
                    return isExpired ? null : entry.Value;

                var checkMatch = includeValue && !isExpired;
                var result = await GetUpdateCollection(collection, checkMatch)
                    .UpdateOneAsync(ForUpdate(entry, isExpired), update, cancellationToken: token)
                    .ConfigureAwait(false);
                if (!checkMatch)
                    return null;
                if (result.MatchedCount > 0)
                    return entry.Value;
            }

            return null;
        }

        private static void ValidateSetArguments(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            ArgumentNullException.ThrowIfNull(key);
            ArgumentNullException.ThrowIfNull(value);
            ArgumentNullException.ThrowIfNull(options);
        }

        // Get needs the match count even when other writes use w=0.
        private static IMongoCollection<CacheEntry> GetUpdateCollection(
            IMongoCollection<CacheEntry> collection, bool checkMatch) =>
            checkMatch && !collection.Settings.WriteConcern.IsAcknowledged
                ? collection.WithWriteConcern(WriteConcern.W1)
                : collection;

        private static IFindFluent<CacheEntry, CacheEntry> FindActiveEntry(
            IMongoCollection<CacheEntry> collection, string key, bool includeValue)
        {
            var filter = ByKey(key) & (Filters.Eq(entry => entry.ExpiresAtUtc, null) |
                                       Filters.Gt(entry => entry.ExpiresAtUtc, DateTime.UtcNow));
            var find = collection.Find(filter);
            return includeValue ? find : find.Project(CacheEntry.Metadata);
        }

        private static FilterDefinition<CacheEntry> ByKey(string key) => Filters.Eq(entry => entry.Id, key);

        private static FilterDefinition<CacheEntry> ForUpdate(CacheEntry entry, bool isExpired)
        {
            var filter = ByKey(entry.Id) & Filters.Eq(current => current.Version, entry.Version);
            if (isExpired)
                return filter;

            // Expiration can pass between the read and the update while the document still exists.
            BsonValue expiration = entry.Version.HasValue
                ? new BsonString("$" + nameof(CacheEntry.ExpiresAtUtc))
                : new BsonDateTime(entry.GetLegacyExpiration());
            return filter & new BsonDocument("$expr", new BsonDocument("$gt", new BsonArray { expiration, "$$NOW" }));
        }
    }
}
