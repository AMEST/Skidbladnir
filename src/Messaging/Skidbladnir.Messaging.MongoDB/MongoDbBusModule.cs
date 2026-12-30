using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Skidbladnir.Modules;

namespace Skidbladnir.Messaging.MongoDB
{
    public class MongoDbBusModule : RunnableModule
    {
        private MongoDbBusHostedService _hostedService;

        public override void Configure(IServiceCollection services)
        {
            MongoDbBusModuleConfiguration configuration = null;
            if (Configuration != null)
            {
                configuration = Configuration.Get<MongoDbBusModuleConfiguration>(null);
                if (configuration == null)
                    configuration = Configuration.Get<MongoDBBusModuleConfiguration>(null);
                if (configuration == null)
                    configuration = Configuration.Get<MongoBusModuleConfiguration>(null);
            }
            if (configuration != null)
                services.TryAddSingleton<MongoDbBusModuleConfiguration>(configuration);

            services.AddMongoDbBusServices();
            services.AddSingleton(this);
        }

        public override Task StartAsync(IServiceProvider provider, CancellationToken cancellationToken)
        {
            _hostedService = provider.GetRequiredService<MongoDbBusHostedService>();
            return _hostedService.StartAsync(cancellationToken);
        }

        public override Task StopAsync(CancellationToken cancellationToken)
        {
            return _hostedService?.StopAsync(cancellationToken) ?? Task.CompletedTask;
        }
    }

    /// <summary>
    /// Alias for <see cref="MongoDbBusModule"/>.
    /// </summary>
    public class MongoBusModule : MongoDbBusModule
    {
    }

    /// <summary>
    /// Alias for <see cref="MongoDbBusModule"/> using the acronym capitalization.
    /// </summary>
    public class MongoDBBusModule : MongoDbBusModule
    {
    }
}
