using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;

namespace Skidbladnir.Caching.Distributed.MongoDB
{
    public static class MongoDistributedCacheMigration
    {
        /// <summary>
        ///     Adds TTL deadlines to legacy cache entries using their original expiration rules.
        ///     Run this once after all instances writing the legacy format have stopped.
        /// </summary>
        public static async Task BackfillLegacyExpirationAsync(DistributedCacheMongoModuleConfiguration configuration,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(configuration);
            using var context = new MongoDbContext(configuration);
            var collection = await context.GetCollectionAsync(cancellationToken).ConfigureAwait(false);

            var filters = Builders<CacheEntry>.Filter;
            var updates = Builders<CacheEntry>.Update;
            var pending = filters.Eq(entry => entry.Version, null) &
                          filters.Eq(entry => entry.ExpiresAtUtc, null) &
                          filters.Ne(entry => entry.CreationDateTimeOffset, null);

            using var cursor = await collection.Find(pending, new FindOptions { BatchSize = 500 })
                .Project(CacheEntry.Metadata)
                .ToCursorAsync(cancellationToken).ConfigureAwait(false);
            while (await cursor.MoveNextAsync(cancellationToken).ConfigureAwait(false))
            {
                var writes = cursor.Current.Select(entry => new UpdateOneModel<CacheEntry>(
                    pending & filters.Eq(current => current.Id, entry.Id),
                    updates.Set(current => current.ExpiresAtUtc, entry.GetLegacyExpiration()))).ToList();
                if (writes.Count > 0)
                    await collection.BulkWriteAsync(writes, new BulkWriteOptions { IsOrdered = false }, cancellationToken)
                        .ConfigureAwait(false);
            }
        }
    }
}
