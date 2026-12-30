using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Skidbladnir.Modules;

namespace Skidbladnir.Locking.Redis
{
    public class RedisLockModule : Module
    {
        public override void Configure(IServiceCollection services)
        {
            var configuration = Configuration?.Get<RedisLockModuleConfiguration>(null);
            if (configuration != null)
            {
                configuration.Validate();
                services.TryAddSingleton(configuration);
            }

            services.AddRedisLockServices();
        }
    }
}
