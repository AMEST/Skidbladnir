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
