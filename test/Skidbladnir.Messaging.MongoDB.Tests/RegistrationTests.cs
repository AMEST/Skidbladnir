using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Skidbladnir.Messaging.Abstractions;
using Skidbladnir.Messaging.MongoDB;
using Skidbladnir.Modules;
using Xunit;

namespace Skidbladnir.Messaging.MongoDB.Tests
{
    public class RegistrationTests
    {
        [Fact]
        public async Task HostedAndManualLifecycleShareOneWorker()
        {
            var services = new ServiceCollection();
            var configuration = new MongoDbBusModuleConfiguration
            {
                ConnectionString = "mongodb://localhost:1/messaging"
            };
            services.AddMongoDbBus(configuration);
            services.AddMongoDbBus(configuration);
            using var provider = services.BuildServiceProvider(validateScopes: true);
            var worker = Assert.IsAssignableFrom<BackgroundService>(
                Assert.Single(provider.GetServices<IHostedService>()));
            Assert.Single(provider.GetServices<IMessageSender>());
            Assert.Single(provider.GetServices<IRequestSender>());

            await provider.StartMongoDbBus();
            var initialExecution = worker.ExecuteTask;
            Assert.NotNull(initialExecution);
            await worker.StartAsync(TestContext.Current.CancellationToken);
            Assert.Same(initialExecution, worker.ExecuteTask);

            await provider.StopMongoDbBus();
            await provider.StartMongoDbBus();
            Assert.NotSame(initialExecution, worker.ExecuteTask);
            await provider.StopMongoDbBus();
        }

        [Fact]
        public void ModuleRegistrationLeavesBusLifecycleToModuleRunner()
        {
            var services = new ServiceCollection();
            var configuration = new MongoDbBusModuleConfiguration
            {
                ConnectionString = "mongodb://localhost:1/messaging"
            };
            services.AddSkidbladnirModules<MongoDbBusModule>(modules => modules.Add(configuration));
            using var provider = services.BuildServiceProvider();

            var hostedService = Assert.Single(provider.GetServices<IHostedService>());
            Assert.IsType<ModuleRunner>(hostedService);
            Assert.Single(provider.GetServices<IMessageSender>());
            Assert.Single(provider.GetServices<IRequestSender>());
        }

        [Fact]
        public void AddMongoDbBusRejectsMissingConnectionString()
        {
            var services = new ServiceCollection();

            Assert.Throws<ArgumentNullException>(() => services.AddMongoDbBus(null));
            Assert.Throws<ArgumentException>(() =>
                services.AddMongoDbBus(new MongoDbBusModuleConfiguration()));
        }

        [Fact]
        public void AddRequestHandlerRejectsDuplicateRequestType()
        {
            var services = new ServiceCollection();
            var builder = services.AddMongoDbBus(new MongoDbBusModuleConfiguration
            {
                ConnectionString = "mongodb://localhost:1/messaging"
            });

            builder.AddRequestHandler<EchoRequest, EchoResponse, EchoHandler>();

            Assert.Throws<InvalidOperationException>(() =>
                builder.AddRequestHandler<EchoRequest, EchoResponse, OtherEchoHandler>());
        }

        [Fact]
        public async Task DuplicateRequestHandlerInSeparateRegistrationsFailsOnStart()
        {
            var services = new ServiceCollection();
            services.AddMongoDbBus(new MongoDbBusModuleConfiguration
            {
                ConnectionString = "mongodb://localhost:1/messaging"
            });
            services.ConfigureConsumers().AddRequestHandler<EchoRequest, EchoResponse, EchoHandler>();
            services.ConfigureConsumers().AddRequestHandler<EchoRequest, EchoResponse, OtherEchoHandler>();
            using var provider = services.BuildServiceProvider();

            await Assert.ThrowsAsync<InvalidOperationException>(() => provider.StartMongoDbBus());
        }

        [Fact]
        public void AddMongoDbBusRejectsNonPositiveRequestTimings()
        {
            var services = new ServiceCollection();

            Assert.Throws<ArgumentOutOfRangeException>(() => services.AddMongoDbBus(new MongoDbBusModuleConfiguration
            {
                ConnectionString = "mongodb://localhost:1/messaging",
                RequestPollInterval = System.TimeSpan.Zero
            }));
            Assert.Throws<ArgumentOutOfRangeException>(() => services.AddMongoDbBus(new MongoDbBusModuleConfiguration
            {
                ConnectionString = "mongodb://localhost:1/messaging",
                RequestReplyTtl = System.TimeSpan.Zero
            }));
            Assert.Throws<ArgumentOutOfRangeException>(() => services.AddMongoDbBus(new MongoDbBusModuleConfiguration
            {
                ConnectionString = "mongodb://localhost:1/messaging",
                RequestDocumentTtl = System.TimeSpan.Zero
            }));
        }
    }
}
