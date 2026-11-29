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
            services.AddSingleton(configuration);
            services.AddRedisBusServices();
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
            services.TryAddSingleton<RedisBusHostedService>();
        }
    }
}
