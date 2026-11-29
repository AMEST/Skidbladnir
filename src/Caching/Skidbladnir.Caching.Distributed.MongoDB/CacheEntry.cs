using System;
using Microsoft.Extensions.Caching.Distributed;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace Skidbladnir.Caching.Distributed.MongoDB
{
    [BsonIgnoreExtraElements]
    internal sealed class CacheEntry
    {
        private static readonly UpdateDefinitionBuilder<CacheEntry> Updates = Builders<CacheEntry>.Update;
        public static readonly ProjectionDefinition<CacheEntry, CacheEntry> Metadata =
            Builders<CacheEntry>.Projection.Exclude(entry => entry.Value);

        [BsonId]
        [BsonRequired]
        public string Id { get; set; }

        public byte[] Value { get; set; }

        [BsonIgnoreIfNull]
        [BsonRepresentation(BsonType.Array)]
        public DateTimeOffset? AbsoluteExpiration { get; set; }

        [BsonIgnoreIfNull]
        public TimeSpan? SlidingExpiration { get; set; }

        [BsonIgnoreIfNull]
        [BsonElement(nameof(ExpiresAtUtc))]
        public DateTime? ExpiresAtUtc { get; set; }

        [BsonIgnoreIfNull]
        public ObjectId? Version { get; set; }

        // These fields are read from documents written by earlier versions.
        [BsonIgnoreIfNull]
        public TimeSpan? AbsoluteExpirationRelativeToNow { get; set; }

        [BsonIgnoreIfNull]
        [BsonRepresentation(BsonType.Array)]
        public DateTimeOffset? CreationDateTimeOffset { get; set; }

        public static CacheEntry Create(string key, byte[] value, DistributedCacheEntryOptions options, DateTime now)
        {
            ArgumentNullException.ThrowIfNull(key);
            ArgumentNullException.ThrowIfNull(value);
            ArgumentNullException.ThrowIfNull(options);

            var absoluteExpiration = options.AbsoluteExpiration?.UtcDateTime ??
                                     AddLifetime(now, options.AbsoluteExpirationRelativeToNow);
            return new CacheEntry
            {
                Id = key,
                Value = value,
                Version = ObjectId.GenerateNewId(),
                AbsoluteExpiration = absoluteExpiration,
                SlidingExpiration = options.SlidingExpiration,
                ExpiresAtUtc = GetExpiration(now, absoluteExpiration, options.SlidingExpiration)
            };
        }

        public (bool IsExpired, UpdateDefinition<CacheEntry> Update) Access(DateTime now)
        {
            if (!Version.HasValue && CreationDateTimeOffset.HasValue)
                return AccessLegacy(now);

            if (ExpiresAtUtc <= now)
                return (true, null);

            if (!SlidingExpiration.HasValue)
                return (false, null);

            var nextExpiration = GetExpiration(now, AbsoluteExpiration?.UtcDateTime, SlidingExpiration);
            return nextExpiration > ExpiresAtUtc
                ? (false, Updates.Max(entry => entry.ExpiresAtUtc, nextExpiration))
                : (false, null);
        }

        public DateTime GetLegacyExpiration()
        {
            // In v3 the sliding window only applies when neither absolute option is set.
            var expiration = GetLegacyAbsoluteExpiration() ??
                             AddLifetime(CreationDateTimeOffset.Value.UtcDateTime, SlidingExpiration) ??
                             DateTime.UnixEpoch;
            return RoundUpToMillisecond(expiration);
        }

        private (bool IsExpired, UpdateDefinition<CacheEntry> Update) AccessLegacy(DateTime now)
        {
            var absoluteExpiration = GetLegacyAbsoluteExpiration();
            var expiration = GetLegacyExpiration();
            var isExpired = expiration <= now;
            var nextExpiration = isExpired ? expiration : GetExpiration(now, absoluteExpiration, SlidingExpiration);
            return (isExpired, Updates
                .Set(entry => entry.Version, ObjectId.GenerateNewId())
                .Set(entry => entry.AbsoluteExpiration, (DateTimeOffset?)absoluteExpiration)
                .Set(entry => entry.ExpiresAtUtc, nextExpiration)
                .Unset(entry => entry.AbsoluteExpirationRelativeToNow)
                .Unset(entry => entry.CreationDateTimeOffset));
        }

        private DateTime? GetLegacyAbsoluteExpiration() => AbsoluteExpiration?.UtcDateTime ??
            AddLifetime(CreationDateTimeOffset.Value.UtcDateTime, AbsoluteExpirationRelativeToNow);

        private static DateTime? GetExpiration(DateTime now, DateTime? absoluteExpiration, TimeSpan? sliding)
        {
            var expiration = AddLifetime(now, sliding);
            if (absoluteExpiration.HasValue && (!expiration.HasValue || absoluteExpiration < expiration))
                expiration = absoluteExpiration;
            return expiration.HasValue ? RoundUpToMillisecond(expiration.Value) : null;
        }

        // BSON dates have millisecond precision. Round up to keep positive sub-millisecond lifetimes usable.
        private static DateTime RoundUpToMillisecond(DateTime date)
        {
            var remainder = date.Ticks % TimeSpan.TicksPerMillisecond;
            var extraTicks = remainder == 0 ? 0 : TimeSpan.TicksPerMillisecond - remainder;
            return date.AddTicks(Math.Min(extraTicks, DateTime.MaxValue.Ticks - date.Ticks));
        }

        private static DateTime? AddLifetime(DateTime now, TimeSpan? lifetime)
        {
            return lifetime.HasValue
                ? now.AddTicks(Math.Min(lifetime.Value.Ticks, DateTime.MaxValue.Ticks - now.Ticks))
                : null;
        }
    }
}
