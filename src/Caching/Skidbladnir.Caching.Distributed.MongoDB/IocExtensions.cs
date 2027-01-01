using System;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;

namespace Skidbladnir.Caching.Distributed.MongoDB
{
    public static class IocExtensions
    {
        /// <summary>
        ///     Add MongoDB Distributed Cache
        /// </summary>
        public static IServiceCollection AddMongoDistributedCache(this IServiceCollection services,
            string connectionString)
        {
            return services.AddMongoDistributedCache(new DistributedCacheMongoModuleConfiguration
                { ConnectionString = connectionString });
        }

        /// <summary>
        ///     Add MongoDB Distributed Cache
        /// </summary>
        public static IServiceCollection AddMongoDistributedCache(this IServiceCollection services,
            DistributedCacheMongoModuleConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);
            if (string.IsNullOrWhiteSpace(configuration.ConnectionString))
                throw new ArgumentException("A MongoDB cache connection string is required.", nameof(configuration));

            return services
                .AddSingleton(configuration)
                .AddSingleton<MongoDbContext>()
                .AddSingleton<IDistributedCache, MongoDbCache>();
        }
    }
}
