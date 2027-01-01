using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MongoDB.Driver;
using Skidbladnir.Messaging.Abstractions;
using Skidbladnir.Modules;
using Xunit;

namespace Skidbladnir.Messaging.MongoDB.Tests
{
    [Trait("Category", "Integration")]
    public class RequestResponseIntegrationTests : IClassFixture<MongoDbFixture>
    {
        private readonly string _connectionString;

        public RequestResponseIntegrationTests(MongoDbFixture fixture)
        {
            _connectionString = fixture.ConnectionString;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task RequestIsHandledBySingleHandlerHostAndResponseGoesOnlyToRequester(bool useModules)
        {
            var configuration = CreateConfiguration();
            using var handlerHost = CreateHandlerHost(configuration, useModules);
            using var requesterHost = CreateRequesterHost(configuration);
            using var timeout = CreateTimeout();
            await handlerHost.StartAsync(timeout.Token);
            await requesterHost.StartAsync(timeout.Token);
            try
            {
                var handler = handlerHost.Services.GetRequiredService<EchoHandler>();
                var sender = requesterHost.Services.GetRequiredService<IRequestSender>();

                var response = await sender.SendRequestAsync<EchoRequest, EchoResponse>(
                    new EchoRequest { Value = "mongo" }, configuration.VirtualHost, timeout.Token);

                Assert.Equal("Echo:mongo", response.Value);
                Assert.Equal(1, handler.Calls);
            }
            finally
            {
                await requesterHost.StopAsync(CancellationToken.None);
                await handlerHost.StopAsync(CancellationToken.None);
                await DropDatabaseAsync(configuration);
            }
        }

        [Fact]
        public async Task RequestWaitIsCancelledWhenNoHandlerIsRegistered()
        {
            var configuration = CreateConfiguration();
            using var host = CreateRequesterHost(configuration);
            using var timeout = CreateTimeout();
            await host.StartAsync(timeout.Token);
            try
            {
                var sender = host.Services.GetRequiredService<IRequestSender>();
                using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                requestTimeout.CancelAfter(TimeSpan.FromMilliseconds(300));

                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    sender.SendRequestAsync<EchoRequest, EchoResponse>(
                        new EchoRequest { Value = "none" }, configuration.VirtualHost,
                        requestTimeout.Token));
            }
            finally
            {
                await host.StopAsync(CancellationToken.None);
                await DropDatabaseAsync(configuration);
            }
        }

        [Fact]
        public async Task HandlerExceptionIsReturnedAsRequestFailedException()
        {
            var configuration = CreateConfiguration();
            using var host = CreateFailingHandlerHost(configuration);
            using var timeout = CreateTimeout();
            await host.StartAsync(timeout.Token);
            try
            {
                var sender = host.Services.GetRequiredService<IRequestSender>();

                var exception = await Assert.ThrowsAsync<RequestFailedException>(() =>
                    sender.SendRequestAsync<FailingRequest, EchoResponse>(
                        new FailingRequest { Value = "fail" }, configuration.VirtualHost, timeout.Token));

                Assert.Equal("boom", exception.Message);
                Assert.Contains(nameof(InvalidOperationException), exception.RemoteExceptionType);
            }
            finally
            {
                await host.StopAsync(CancellationToken.None);
                await DropDatabaseAsync(configuration);
            }
        }

        [Fact]
        public async Task ConcurrentRequestsReceiveTheirOwnResponses()
        {
            var configuration = CreateConfiguration();
            using var handlerHost = new HostBuilder()
                .ConfigureServices(services =>
                    services.AddMongoDbBus(configuration)
                        .AddRequestHandler<SlowEchoRequest, EchoResponse, SlowEchoHandler>())
                .Build();
            using var requesterHost = CreateRequesterHost(configuration);
            using var timeout = CreateTimeout();
            await handlerHost.StartAsync(timeout.Token);
            await requesterHost.StartAsync(timeout.Token);
            try
            {
                var handler = handlerHost.Services.GetRequiredService<SlowEchoHandler>();
                var sender = requesterHost.Services.GetRequiredService<IRequestSender>();

                var first = sender.SendRequestAsync<SlowEchoRequest, EchoResponse>(
                    new SlowEchoRequest { Value = "first", DelayMs = 100 },
                    configuration.VirtualHost, timeout.Token);
                var second = sender.SendRequestAsync<SlowEchoRequest, EchoResponse>(
                    new SlowEchoRequest { Value = "second", DelayMs = 10 },
                    configuration.VirtualHost, timeout.Token);

                var responses = await Task.WhenAll(first, second);

                Assert.Equal("Echo:first", responses[0].Value);
                Assert.Equal("Echo:second", responses[1].Value);
                Assert.Equal(2, handler.Calls);
            }
            finally
            {
                await requesterHost.StopAsync(CancellationToken.None);
                await handlerHost.StopAsync(CancellationToken.None);
                await DropDatabaseAsync(configuration);
            }
        }

        [Fact]
        public async Task StoppingHandlerHostRequeuesInFlightRequestForRestart()
        {
            var configuration = CreateConfiguration();
            var requesterServices = new ServiceCollection();
            requesterServices.AddMongoDbBus(configuration);
            using var requesterProvider = requesterServices.BuildServiceProvider();
            var handlerServices = new ServiceCollection();
            handlerServices.AddMongoDbBus(configuration)
                .AddRequestHandler<BlockingRequest, EchoResponse, BlockingRequestHandler>();
            using var handlerProvider = handlerServices.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await requesterProvider.StartMongoDbBus();
            await handlerProvider.StartMongoDbBus();
            try
            {
                var handler = handlerProvider.GetRequiredService<BlockingRequestHandler>();
                var sender = requesterProvider.GetRequiredService<IRequestSender>();

                var requestTask = sender.SendRequestAsync<BlockingRequest, EchoResponse>(
                    new BlockingRequest { Value = "requeue" }, configuration.VirtualHost, timeout.Token);
                await handler.Entered.Task.WaitAsync(timeout.Token);

                await handlerProvider.StopMongoDbBus();
                await handler.Canceled.Task.WaitAsync(timeout.Token);
                await handlerProvider.StartMongoDbBus();

                var response = await requestTask.WaitAsync(timeout.Token);
                Assert.Equal("Echo:requeue", response.Value);
                Assert.Equal(2, handler.Calls);
            }
            finally
            {
                await handlerProvider.StopMongoDbBus();
                await requesterProvider.StopMongoDbBus();
                await DropDatabaseAsync(configuration);
            }
        }

        private static IHost CreateHandlerHost(MongoDbBusModuleConfiguration configuration, bool useModules)
        {
            if (useModules)
            {
                return new HostBuilder()
                    .UseSkidbladnirModules<MongoDbBusModule>(modules => modules.Add(configuration))
                    .ConfigureServices(services =>
                        services.ConfigureConsumers().AddRequestHandler<EchoRequest, EchoResponse, EchoHandler>())
                    .Build();
            }

            return new HostBuilder()
                .ConfigureServices(services =>
                    services.AddMongoDbBus(configuration)
                        .AddRequestHandler<EchoRequest, EchoResponse, EchoHandler>())
                .Build();
        }

        private static IHost CreateFailingHandlerHost(MongoDbBusModuleConfiguration configuration) =>
            new HostBuilder()
                .ConfigureServices(services =>
                    services.AddMongoDbBus(configuration)
                        .AddRequestHandler<FailingRequest, EchoResponse, FailingHandler>())
                .Build();

        private static IHost CreateRequesterHost(MongoDbBusModuleConfiguration configuration) =>
            new HostBuilder()
                .ConfigureServices(services => services.AddMongoDbBus(configuration))
                .Build();

        private MongoDbBusModuleConfiguration CreateConfiguration()
        {
            var url = new MongoUrlBuilder(_connectionString)
            {
                AuthenticationSource = "admin",
                DatabaseName = $"skidbladnir_request_tests_{Guid.NewGuid():N}"
            };
            return new MongoDbBusModuleConfiguration
            {
                ConnectionString = url.ToMongoUrl().Url,
                VirtualHost = $"skidbladnir-request-tests-{Guid.NewGuid():N}"
            };
        }

        private static async Task DropDatabaseAsync(MongoDbBusModuleConfiguration configuration)
        {
            try
            {
                var url = MongoUrl.Create(configuration.ConnectionString);
                using var client = new MongoClient(url);
                await client.DropDatabaseAsync(url.DatabaseName);
            }
            catch
            {
                // Cleanup must not hide the test result.
            }
        }

        private static CancellationTokenSource CreateTimeout()
        {
            var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            return timeout;
        }
    }
}
