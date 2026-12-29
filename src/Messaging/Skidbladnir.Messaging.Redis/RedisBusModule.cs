using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Skidbladnir.Modules;

namespace Skidbladnir.Messaging.Redis
{
    public class RedisBusModule : RunnableModule
    {
        private RedisBusHostedService _hostedService;

        public override void Configure(IServiceCollection services)
        {
            var configuration = Configuration?.Get<RedisBusModuleConfiguration>(null);
            if (configuration != null)
                services.TryAddSingleton(configuration);

            services.AddRedisBusServices();
            services.AddSingleton(this);
        }

        public override Task StartAsync(IServiceProvider provider, CancellationToken cancellationToken)
        {
            _hostedService = provider.GetRequiredService<RedisBusHostedService>();
            return _hostedService.StartAsync(cancellationToken);
        }

        public override Task StopAsync(CancellationToken cancellationToken)
        {
            return _hostedService?.StopAsync(cancellationToken) ?? Task.CompletedTask;
        }
    }
}
