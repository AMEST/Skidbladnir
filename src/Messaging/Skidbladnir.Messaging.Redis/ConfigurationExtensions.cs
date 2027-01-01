using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.Redis
{
    public static class ConfigurationExtensions
    {
        public static IMessageConsumerBuilder AddRedisBus(this IServiceCollection services, RedisBusModuleConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);
            if (string.IsNullOrWhiteSpace(configuration.ConnectionString))
                throw new ArgumentException("A Redis connection string is required.", nameof(configuration));
            if (configuration.RequestPollInterval <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(configuration),
                    "RequestPollInterval must be positive.");
            if (configuration.RequestReplyTtl <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(configuration),
                    "RequestReplyTtl must be positive.");

            services.TryAddSingleton(configuration);
            services.AddRedisBusServices();
            // Only direct registration is hosted. The module path is started by ModuleRunner,
            // so registering both would make a generic host start the bus twice.
            services.AddHostedService(provider => provider.GetRequiredService<RedisBusHostedService>());
            return services.ConfigureConsumers();
        }

        public static IMessageConsumerBuilder ConfigureConsumers(this IServiceCollection services)
        {
            return new RedisMessageConsumerBuilder(services);
        }

        public static Task StartRedisBus(this IServiceProvider provider)
        {
            return provider.GetRequiredService<RedisBusHostedService>().StartAsync(CancellationToken.None);
        }

        public static Task StopRedisBus(this IServiceProvider provider)
        {
            return provider.GetRequiredService<RedisBusHostedService>().StopAsync(CancellationToken.None);
        }

        internal static void AddRedisBusServices(this IServiceCollection services)
        {
            services.AddLogging();
            services.TryAddSingleton<RedisBus>();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IMessageSender, RedisMessageSender>());
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IRequestSender, RedisRequestSender>());
            services.TryAddSingleton<RedisBusHostedService>();
        }
    }
}
