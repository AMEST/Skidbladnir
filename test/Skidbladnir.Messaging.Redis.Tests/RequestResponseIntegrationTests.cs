using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Skidbladnir.Messaging.Abstractions;
using Skidbladnir.Modules;
using Xunit;

namespace Skidbladnir.Messaging.Redis.Tests
{
    [Trait("Category", "Integration")]
    public class RequestResponseIntegrationTests : IClassFixture<RedisFixture>
    {
        private readonly string _connectionString;

        public RequestResponseIntegrationTests(RedisFixture fixture)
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
                    new EchoRequest { Value = "redis" }, configuration.VirtualHost, timeout.Token);

                Assert.Equal("Echo:redis", response.Value);
                Assert.Equal(1, handler.Calls);
            }
            finally
            {
                await requesterHost.StopAsync(CancellationToken.None);
                await handlerHost.StopAsync(CancellationToken.None);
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
            }
        }

        [Fact]
        public async Task ConcurrentRequestsReceiveTheirOwnResponses()
        {
            var configuration = CreateConfiguration();
            using var handlerHost = new HostBuilder()
                .ConfigureServices(services =>
                    services.AddRedisBus(configuration)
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
            }
        }

        [Fact]
        public async Task StoppingHandlerHostRequeuesInFlightRequestForRestart()
        {
            var configuration = CreateConfiguration();
            var requesterServices = new ServiceCollection();
            requesterServices.AddRedisBus(configuration);
            using var requesterProvider = requesterServices.BuildServiceProvider();
            var handlerServices = new ServiceCollection();
            handlerServices.AddRedisBus(configuration)
                .AddRequestHandler<BlockingRequest, EchoResponse, BlockingRequestHandler>();
            using var handlerProvider = handlerServices.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await requesterProvider.StartRedisBus();
            await handlerProvider.StartRedisBus();
            try
            {
                var handler = handlerProvider.GetRequiredService<BlockingRequestHandler>();
                var sender = requesterProvider.GetRequiredService<IRequestSender>();

                var requestTask = sender.SendRequestAsync<BlockingRequest, EchoResponse>(
                    new BlockingRequest { Value = "requeue" }, configuration.VirtualHost, timeout.Token);
                await handler.Entered.Task.WaitAsync(timeout.Token);

                await handlerProvider.StopRedisBus();
                await handler.Canceled.Task.WaitAsync(timeout.Token);
                await handlerProvider.StartRedisBus();

                var response = await requestTask.WaitAsync(timeout.Token);
                Assert.Equal("Echo:requeue", response.Value);
                Assert.Equal(2, handler.Calls);
            }
            finally
            {
                await handlerProvider.StopRedisBus();
                await requesterProvider.StopRedisBus();
            }
        }

        private static IHost CreateHandlerHost(RedisBusModuleConfiguration configuration, bool useModules)
        {
            if (useModules)
            {
                return new HostBuilder()
                    .UseSkidbladnirModules<RedisBusModule>(modules => modules.Add(configuration))
                    .ConfigureServices(services =>
                        services.ConfigureConsumers().AddRequestHandler<EchoRequest, EchoResponse, EchoHandler>())
                    .Build();
            }

            return new HostBuilder()
                .ConfigureServices(services =>
                    services.AddRedisBus(configuration)
                        .AddRequestHandler<EchoRequest, EchoResponse, EchoHandler>())
                .Build();
        }

        private static IHost CreateFailingHandlerHost(RedisBusModuleConfiguration configuration) =>
            new HostBuilder()
                .ConfigureServices(services =>
                    services.AddRedisBus(configuration)
                        .AddRequestHandler<FailingRequest, EchoResponse, FailingHandler>())
                .Build();

        private static IHost CreateRequesterHost(RedisBusModuleConfiguration configuration) =>
            new HostBuilder()
                .ConfigureServices(services => services.AddRedisBus(configuration))
                .Build();

        private RedisBusModuleConfiguration CreateConfiguration() => new()
        {
            ConnectionString = _connectionString,
            VirtualHost = $"skidbladnir-request-tests-{Guid.NewGuid():N}"
        };

        private static CancellationTokenSource CreateTimeout()
        {
            var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            return timeout;
        }
    }
}
