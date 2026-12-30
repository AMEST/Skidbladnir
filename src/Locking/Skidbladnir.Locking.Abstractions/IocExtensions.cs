using System;
using System.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Skidbladnir.Locking.Abstractions
{
    public static class IocExtensions
    {
        /// <summary>
        ///     Registers the in-memory lock service and the universal <see cref="ILockService" />.
        /// </summary>
        public static IServiceCollection AddInMemoryLockService(this IServiceCollection services,
            TimeSpan? defaultTimeout = null)
        {
            ArgumentNullException.ThrowIfNull(services);
            if (defaultTimeout.HasValue)
            {
                var timeout = defaultTimeout.Value;
                if (timeout < TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan)
                    throw new ArgumentOutOfRangeException(nameof(defaultTimeout), timeout,
                        "Timeout cannot be negative");
                services.TryAddSingleton<IInMemoryLockService>(_ => new InMemoryLockService(timeout));
            }
            else
            {
                services.TryAddSingleton<IInMemoryLockService, InMemoryLockService>();
            }

            return services.AddDefaultLockService();
        }

        /// <summary>
        ///     Registers the universal <see cref="ILockService" /> that forwards calls to registered lock services.
        /// </summary>
        public static IServiceCollection AddDefaultLockService(this IServiceCollection services)
        {
            ArgumentNullException.ThrowIfNull(services);
            services.TryAddSingleton<DefaultLockService>();
            services.TryAddSingleton<ILockService>(provider => provider.GetRequiredService<DefaultLockService>());
            return services;
        }

        /// <summary>
        ///     Alias for <see cref="AddInMemoryLockService" />.
        /// </summary>
        public static IServiceCollection AddLocking(this IServiceCollection services)
        {
            return services.AddInMemoryLockService();
        }
    }
}
