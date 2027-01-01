using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Skidbladnir.Locking.Abstractions;

namespace Skidbladnir.Locking.MongoDB
{
    public static class ConfigurationExtensions
    {
        /// <summary>
        ///     Registers MongoDB distributed locking and the universal <see cref="ILockService" />.
        /// </summary>
        public static IServiceCollection AddMongoDbLock(this IServiceCollection services, string connectionString,
            string collectionName = null)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new ArgumentException("A MongoDB connection string is required.", nameof(connectionString));

            var configuration = new MongoDbLockModuleConfiguration { ConnectionString = connectionString };
            if (!string.IsNullOrWhiteSpace(collectionName))
                configuration.CollectionName = collectionName;
            return services.AddMongoDbLock(configuration);
        }

        /// <summary>
        ///     Registers MongoDB distributed locking and the universal <see cref="ILockService" />.
        /// </summary>
        public static IServiceCollection AddMongoDbLock(this IServiceCollection services,
            MongoDbLockModuleConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);
            configuration.Validate();

            services.TryAddSingleton(configuration);
            services.AddMongoDbLockServices();
            return services;
        }

        internal static void AddMongoDbLockServices(this IServiceCollection services)
        {
            services.AddDefaultLockService();
            services.TryAddSingleton<IDistributedLockService, MongoDbDistributedLockService>();
        }
    }
}
