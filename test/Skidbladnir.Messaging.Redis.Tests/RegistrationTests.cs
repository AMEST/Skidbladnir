using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Skidbladnir.Messaging.Abstractions;
using Skidbladnir.Modules;
using Xunit;

namespace Skidbladnir.Messaging.Redis.Tests
{
    public class RegistrationTests
    {
        [Fact]
        public async Task HostedAndManualLifecycleShareOneWorker()
        {
            var services = new ServiceCollection();
            var configuration = new RedisBusModuleConfiguration { ConnectionString = "localhost:1" };
            services.AddRedisBus(configuration);
            services.AddRedisBus(configuration);
            using var provider = services.BuildServiceProvider(validateScopes: true);
            var worker = Assert.IsAssignableFrom<BackgroundService>(Assert.Single(provider.GetServices<IHostedService>()));
            Assert.Single(provider.GetServices<IMessageSender>());
            Assert.Single(provider.GetServices<IRequestSender>());

            await provider.StartRedisBus();
            var initialExecution = worker.ExecuteTask;
            Assert.NotNull(initialExecution);
            await worker.StartAsync(TestContext.Current.CancellationToken);
            Assert.Same(initialExecution, worker.ExecuteTask);

            await provider.StopRedisBus();
            await provider.StartRedisBus();
            Assert.NotSame(initialExecution, worker.ExecuteTask);
            await provider.StopRedisBus();
        }

        [Fact]
        public void ModuleRegistrationLeavesBusLifecycleToModuleRunner()
        {
            var services = new ServiceCollection();
            var configuration = new RedisBusModuleConfiguration { ConnectionString = "localhost:1" };
            services.AddSkidbladnirModules<RedisBusModule>(modules => modules.Add(configuration));
            using var provider = services.BuildServiceProvider();

            var hostedService = Assert.Single(provider.GetServices<IHostedService>());
            Assert.IsType<ModuleRunner>(hostedService);
            Assert.Single(provider.GetServices<IMessageSender>());
            Assert.Single(provider.GetServices<IRequestSender>());
        }

        [Fact]
        public void AddRedisBusRejectsMissingConnectionString()
        {
            var services = new ServiceCollection();

            Assert.Throws<ArgumentNullException>(() => services.AddRedisBus(null));
            Assert.Throws<ArgumentException>(() =>
                services.AddRedisBus(new RedisBusModuleConfiguration()));
        }

        [Fact]
        public void AddRequestHandlerRejectsDuplicateRequestType()
        {
            var services = new ServiceCollection();
            var builder = services.AddRedisBus(new RedisBusModuleConfiguration
            {
                ConnectionString = "localhost:1"
            });

            builder.AddRequestHandler<EchoRequest, EchoResponse, EchoHandler>();

            Assert.Throws<InvalidOperationException>(() =>
                builder.AddRequestHandler<EchoRequest, EchoResponse, OtherEchoHandler>());
        }

        [Fact]
        public async Task DuplicateRequestHandlerInSeparateRegistrationsFailsOnStart()
        {
            var services = new ServiceCollection();
            services.AddRedisBus(new RedisBusModuleConfiguration { ConnectionString = "localhost:1" });
            services.ConfigureConsumers().AddRequestHandler<EchoRequest, EchoResponse, EchoHandler>();
            services.ConfigureConsumers().AddRequestHandler<EchoRequest, EchoResponse, OtherEchoHandler>();
            using var provider = services.BuildServiceProvider();

            await Assert.ThrowsAsync<InvalidOperationException>(() => provider.StartRedisBus());
        }

        [Fact]
        public void AddRedisBusRejectsNonPositiveRequestTimings()
        {
            var services = new ServiceCollection();

            Assert.Throws<ArgumentOutOfRangeException>(() => services.AddRedisBus(new RedisBusModuleConfiguration
            {
                ConnectionString = "localhost:1",
                RequestPollInterval = System.TimeSpan.Zero
            }));
            Assert.Throws<ArgumentOutOfRangeException>(() => services.AddRedisBus(new RedisBusModuleConfiguration
            {
                ConnectionString = "localhost:1",
                RequestReplyTtl = System.TimeSpan.Zero
            }));
        }
    }
}
