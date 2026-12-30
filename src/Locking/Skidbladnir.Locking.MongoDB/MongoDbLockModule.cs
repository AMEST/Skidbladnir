using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Skidbladnir.Modules;

namespace Skidbladnir.Locking.MongoDB
{
    public class MongoDbLockModule : Module
    {
        public override void Configure(IServiceCollection services)
        {
            var configuration = Configuration?.Get<MongoDbLockModuleConfiguration>(null);
            if (configuration != null)
            {
                configuration.Validate();
                services.TryAddSingleton(configuration);
            }

            services.AddMongoDbLockServices();
        }
    }
}
