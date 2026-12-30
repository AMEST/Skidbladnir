using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Skidbladnir.Locking.Abstractions;

namespace Skidbladnir.Locking.Redis
{
    public static class ConfigurationExtensions
    {
        /// <summary>
        ///     Registers Redis distributed locking and the universal <see cref="ILockService" />.
        /// </summary>
        public static IServiceCollection AddRedisLock(this IServiceCollection services, string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new ArgumentException("A Redis connection string is required.", nameof(connectionString));

            return services.AddRedisLock(new RedisLockModuleConfiguration { ConnectionString = connectionString });
        }

        /// <summary>
        ///     Registers Redis distributed locking and the universal <see cref="ILockService" />.
        /// </summary>
        public static IServiceCollection AddRedisLock(this IServiceCollection services,
            RedisLockModuleConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);
            configuration.Validate();

            services.TryAddSingleton(configuration);
            services.AddRedisLockServices();
            return services;
        }

        internal static void AddRedisLockServices(this IServiceCollection services)
        {
            services.AddDefaultLockService();
            services.TryAddSingleton<IDistributedLockService, RedisDistributedLockService>();
        }
    }
}
