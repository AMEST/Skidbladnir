using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.MongoDB
{
    public static class ConfigurationExtensions
    {
        public static IMessageConsumerBuilder AddMongoDbBus(this IServiceCollection services,
            MongoDbBusModuleConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);
            if (string.IsNullOrWhiteSpace(configuration.ConnectionString))
                throw new ArgumentException("A MongoDB connection string is required.", nameof(configuration));
            if (configuration.RequestPollInterval <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(configuration),
                    "RequestPollInterval must be positive.");
            if (configuration.RequestReplyTtl <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(configuration),
                    "RequestReplyTtl must be positive.");
            if (configuration.RequestDocumentTtl <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(configuration),
                    "RequestDocumentTtl must be positive.");

            services.TryAddSingleton<MongoDbBusModuleConfiguration>(configuration);
            services.AddMongoDbBusServices();
            // Only direct registration is hosted. The module path is started by ModuleRunner,
            // so registering both would make a generic host start the bus twice.
            services.AddHostedService(provider => provider.GetRequiredService<MongoDbBusHostedService>());
            return services.ConfigureConsumers();
        }

        /// <summary>
        /// Alias for <see cref="AddMongoDbBus"/>.
        /// </summary>
        public static IMessageConsumerBuilder AddMongoBus(this IServiceCollection services,
            MongoDbBusModuleConfiguration configuration)
        {
            return services.AddMongoDbBus(configuration);
        }

        /// <summary>
        /// Alias for <see cref="AddMongoDbBus"/> using the acronym capitalization.
        /// </summary>
        public static IMessageConsumerBuilder AddMongoDBBus(this IServiceCollection services,
            MongoDbBusModuleConfiguration configuration)
        {
            return services.AddMongoDbBus(configuration);
        }

        public static IMessageConsumerBuilder ConfigureConsumers(this IServiceCollection services)
        {
            return new MongoMessageConsumerBuilder(services);
        }

        public static Task StartMongoDbBus(this IServiceProvider provider)
        {
            return provider.GetRequiredService<MongoDbBusHostedService>().StartAsync(CancellationToken.None);
        }

        public static Task StopMongoDbBus(this IServiceProvider provider)
        {
            return provider.GetRequiredService<MongoDbBusHostedService>().StopAsync(CancellationToken.None);
        }

        /// <summary>
        /// Alias for <see cref="StartMongoDbBus"/>.
        /// </summary>
        public static Task StartMongoBus(this IServiceProvider provider)
        {
            return provider.StartMongoDbBus();
        }

        /// <summary>
        /// Alias for <see cref="StopMongoDbBus"/>.
        /// </summary>
        public static Task StopMongoBus(this IServiceProvider provider)
        {
            return provider.StopMongoDbBus();
        }

        /// <summary>
        /// Alias for <see cref="StartMongoDbBus"/> using the acronym capitalization.
        /// </summary>
        public static Task StartMongoDBBus(this IServiceProvider provider)
        {
            return provider.StartMongoDbBus();
        }

        /// <summary>
        /// Alias for <see cref="StopMongoDbBus"/> using the acronym capitalization.
        /// </summary>
        public static Task StopMongoDBBus(this IServiceProvider provider)
        {
            return provider.StopMongoDbBus();
        }

        internal static void AddMongoDbBusServices(this IServiceCollection services)
        {
            services.AddLogging();
            services.TryAddSingleton<MongoBus>();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IMessageSender, MongoMessageSender>());
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IRequestSender, MongoRequestSender>());
            services.TryAddSingleton<MongoDbBusHostedService>();
        }
    }
}
