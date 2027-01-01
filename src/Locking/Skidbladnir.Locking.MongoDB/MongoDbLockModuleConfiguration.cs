using System;
using MongoDB.Driver;

namespace Skidbladnir.Locking.MongoDB
{
    public class MongoDbLockModuleConfiguration
    {
        internal const string DefaultCollectionName = "locks";
        internal const string DefaultDatabaseName = "skidbladnir_locking";

        /// <summary>
        ///     MongoDB connection string.
        /// </summary>
        public string ConnectionString { get; set; }

        /// <summary>
        ///     Collection used to store lock documents.
        /// </summary>
        public string CollectionName { get; set; } = DefaultCollectionName;

        /// <summary>
        ///     Default maximum time to wait for a lock when no timeout is passed to the lock method.
        /// </summary>
        public TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>
        ///     Lock lease time. Active locks are extended automatically while alive.
        /// </summary>
        public TimeSpan LockExpiry { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>
        ///     Delay between attempts to acquire the lock.
        /// </summary>
        public TimeSpan RetryDelay { get; set; } = TimeSpan.FromMilliseconds(100);

        internal void Validate()
        {
            if (string.IsNullOrWhiteSpace(ConnectionString))
                throw new ArgumentException("A MongoDB connection string is required.", nameof(ConnectionString));
            if (string.IsNullOrWhiteSpace(CollectionName))
                throw new ArgumentException("A MongoDB collection name is required.", nameof(CollectionName));
            if (DefaultTimeout < TimeSpan.Zero && DefaultTimeout != System.Threading.Timeout.InfiniteTimeSpan)
                throw new ArgumentOutOfRangeException(nameof(DefaultTimeout), DefaultTimeout,
                    "Default timeout cannot be negative");
            if (LockExpiry <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(LockExpiry), LockExpiry, "Lock expiry must be positive");
            if (RetryDelay <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(RetryDelay), RetryDelay, "Retry delay must be positive");

            MongoUrl.Create(ConnectionString);
        }
    }
}
