using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.InMemory
{
    public static class ConfigurationExtensions
    {
        public static IMessageConsumerBuilder AddInMemoryBus(this IServiceCollection services)
        {
            return services.AddInMemoryBus(new InMemoryBusModuleConfiguration());
        }

        public static IMessageConsumerBuilder AddInMemoryBus(this IServiceCollection services,
            InMemoryBusModuleConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);

            services.TryAddSingleton(configuration);
            services.AddInMemoryBusServices();
            // Only direct registration is hosted. The module path is started by ModuleRunner,
            // so registering both would make a generic host start the bus twice.
            services.AddHostedService(provider => provider.GetRequiredService<InMemoryBusHostedService>());
            return services.ConfigureConsumers();
        }

        public static IMessageConsumerBuilder ConfigureConsumers(this IServiceCollection services)
        {
            return new InMemoryMessageConsumerBuilder(services);
        }

        public static Task StartInMemoryBus(this IServiceProvider provider)
        {
            return provider.GetRequiredService<InMemoryBusHostedService>().StartAsync(CancellationToken.None);
        }

        public static Task StopInMemoryBus(this IServiceProvider provider)
        {
            return provider.GetRequiredService<InMemoryBusHostedService>().StopAsync(CancellationToken.None);
        }

        internal static void AddInMemoryBusServices(this IServiceCollection services)
        {
            services.AddLogging();
            services.TryAddSingleton<InMemoryBus>();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IMessageSender, InMemoryMessageSender>());
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IRequestSender, InMemoryRequestSender>());
            services.TryAddSingleton<InMemoryBusHostedService>();
        }
    }
}
