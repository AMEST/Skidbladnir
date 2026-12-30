using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Skidbladnir.Messaging.Abstractions;
using Skidbladnir.Messaging.InMemory;
using Skidbladnir.Modules;
using Xunit;

namespace Skidbladnir.Messaging.InMemory.Tests
{
    public class RegistrationTests
    {
        [Fact]
        public async Task HostedAndManualLifecycleShareOneWorker()
        {
            var services = new ServiceCollection();
            var configuration = new InMemoryBusModuleConfiguration();
            services.AddInMemoryBus(configuration);
            services.AddInMemoryBus(configuration);
            using var provider = services.BuildServiceProvider(validateScopes: true);
            var worker = Assert.IsAssignableFrom<BackgroundService>(
                Assert.Single(provider.GetServices<IHostedService>()));
            Assert.Single(provider.GetServices<IMessageSender>());
            Assert.Single(provider.GetServices<IRequestSender>());

            await provider.StartInMemoryBus();
            var initialExecution = worker.ExecuteTask;
            Assert.NotNull(initialExecution);
            await worker.StartAsync(TestContext.Current.CancellationToken);
            Assert.Same(initialExecution, worker.ExecuteTask);

            await provider.StopInMemoryBus();
            await provider.StartInMemoryBus();
            Assert.NotSame(initialExecution, worker.ExecuteTask);
            await provider.StopInMemoryBus();
        }

        [Fact]
        public void ModuleRegistrationLeavesBusLifecycleToModuleRunner()
        {
            var services = new ServiceCollection();
            var configuration = new InMemoryBusModuleConfiguration();
            services.AddSkidbladnirModules<InMemoryBusModule>(modules => modules.Add(configuration));
            using var provider = services.BuildServiceProvider();

            var hostedService = Assert.Single(provider.GetServices<IHostedService>());
            Assert.IsType<ModuleRunner>(hostedService);
            Assert.Single(provider.GetServices<IMessageSender>());
            Assert.Single(provider.GetServices<IRequestSender>());
        }

        [Fact]
        public void AddInMemoryBusRejectsNullConfiguration()
        {
            var services = new ServiceCollection();

            Assert.Throws<System.ArgumentNullException>(() => services.AddInMemoryBus(null));
            Assert.NotNull(services.AddInMemoryBus());
        }
    }
}
