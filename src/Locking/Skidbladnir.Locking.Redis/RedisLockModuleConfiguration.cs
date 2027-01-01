using System;

namespace Skidbladnir.Locking.Redis
{
    public class RedisLockModuleConfiguration
    {
        internal const string DefaultKeyFormat = "redlock:{0}";

        /// <summary>
        ///     StackExchange.Redis connection string.
        /// </summary>
        public string ConnectionString { get; set; }

        /// <summary>
        ///     Default maximum time to wait for a lock when no timeout is passed to the lock method.
        /// </summary>
        public TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>
        ///     Lease time of the lock. Acquired RedLocks are extended automatically while alive.
        /// </summary>
        public TimeSpan LockExpiry { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>
        ///     Delay between attempts to acquire the lock.
        /// </summary>
        public TimeSpan RetryTime { get; set; } = TimeSpan.FromMilliseconds(100);

        /// <summary>
        ///     Redis database index. The connection string database is used when null.
        /// </summary>
        public int? Database { get; set; }

        /// <summary>
        ///     Redis key format. Must contain the <c>{0}</c> placeholder for the resource key.
        /// </summary>
        public string KeyFormat { get; set; } = DefaultKeyFormat;

        internal void Validate()
        {
            if (string.IsNullOrWhiteSpace(ConnectionString))
                throw new ArgumentException("A Redis connection string is required.", nameof(ConnectionString));
            if (DefaultTimeout < TimeSpan.Zero && DefaultTimeout != System.Threading.Timeout.InfiniteTimeSpan)
                throw new ArgumentOutOfRangeException(nameof(DefaultTimeout), DefaultTimeout,
                    "Default timeout cannot be negative");
            if (LockExpiry <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(LockExpiry), LockExpiry, "Lock expiry must be positive");
            if (RetryTime <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(RetryTime), RetryTime, "Retry time must be positive");
            if (string.IsNullOrWhiteSpace(KeyFormat) || !KeyFormat.Contains("{0}", StringComparison.Ordinal))
                throw new ArgumentException("Redis key format must contain the {0} placeholder.", nameof(KeyFormat));
            if (Database < 0)
                throw new ArgumentOutOfRangeException(nameof(Database), Database, "Database index cannot be negative");
        }
    }
}
