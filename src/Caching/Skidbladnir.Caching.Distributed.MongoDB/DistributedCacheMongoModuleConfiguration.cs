namespace Skidbladnir.Caching.Distributed.MongoDB
{
    public class DistributedCacheMongoModuleConfiguration
    {
        /// <summary>
        ///     MongoDB ConnectionString
        /// </summary>
        public string ConnectionString { get; set; }

        /// <summary>
        ///     Create the expiration index on first use. Disable this when the index is managed externally.
        /// </summary>
        public bool CreateExpirationIndex { get; set; } = true;
    }
}
