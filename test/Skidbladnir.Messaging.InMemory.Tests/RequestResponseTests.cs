using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Skidbladnir.Messaging.Abstractions;
using Skidbladnir.Messaging.InMemory;
using Skidbladnir.Modules;
using Xunit;

namespace Skidbladnir.Messaging.InMemory.Tests
{
    public class RequestResponseTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task HostDeliversRequestResponseWithDirectAndModuleRegistration(bool useModules)
        {
            var configuration = CreateConfiguration();
            var hostBuilder = new HostBuilder();
            if (useModules)
            {
                hostBuilder.UseSkidbladnirModules<InMemoryBusModule>(modules => modules.Add(configuration));
                hostBuilder.ConfigureServices(services =>
                    services.ConfigureConsumers().AddRequestHandler<EchoRequest, EchoResponse, EchoHandler>());
            }
            else
            {
                hostBuilder.ConfigureServices(services =>
                    services.AddInMemoryBus(configuration)
                        .AddRequestHandler<EchoRequest, EchoResponse, EchoHandler>());
            }

            using var host = hostBuilder.Build();
            using var timeout = CreateTimeout();
            await host.StartAsync(timeout.Token);
            try
            {
                var handler = host.Services.GetRequiredService<EchoHandler>();
                var sender = host.Services.GetRequiredService<IRequestSender>();

                var response = await sender.SendRequestAsync<EchoRequest, EchoResponse>(
                    new EchoRequest { Value = "hello" }, configuration.VirtualHost, timeout.Token);

                Assert.Equal("Echo:hello", response.Value);
                Assert.Equal(1, handler.Calls);
            }
            finally
            {
                await host.StopAsync(CancellationToken.None);
            }
        }

        [Fact]
        public async Task RequestWaitIsCancelledByTimeoutToken()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration);
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await provider.StartInMemoryBus();
            try
            {
                var sender = provider.GetRequiredService<IRequestSender>();
                using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                requestTimeout.CancelAfter(TimeSpan.FromMilliseconds(100));

                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    sender.SendRequestAsync<EchoRequest, EchoResponse>(
                        new EchoRequest { Value = "no-handler" }, configuration.VirtualHost,
                        requestTimeout.Token));
            }
            finally
            {
                await provider.StopInMemoryBus();
            }
        }

        [Fact]
        public async Task HandlerExceptionIsReturnedAsRequestFailedException()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration)
                .AddRequestHandler<FailingRequest, EchoResponse, FailingHandler>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await provider.StartInMemoryBus();
            try
            {
                var sender = provider.GetRequiredService<IRequestSender>();

                var exception = await Assert.ThrowsAsync<RequestFailedException>(() =>
                    sender.SendRequestAsync<FailingRequest, EchoResponse>(
                        new FailingRequest { Value = "fail" }, configuration.VirtualHost, timeout.Token));

                Assert.Equal("boom", exception.Message);
                Assert.Contains(nameof(InvalidOperationException), exception.RemoteExceptionType);
            }
            finally
            {
                await provider.StopInMemoryBus();
            }
        }

        [Fact]
        public async Task CallerCancellationCancelsWaitingRequest()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration);
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await provider.StartInMemoryBus();
            try
            {
                var sender = provider.GetRequiredService<IRequestSender>();
                using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                cancellation.CancelAfter(TimeSpan.FromMilliseconds(50));

                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    sender.SendRequestAsync<EchoRequest, EchoResponse>(
                        new EchoRequest { Value = "cancel" }, configuration.VirtualHost, cancellation.Token));
            }
            finally
            {
                await provider.StopInMemoryBus();
            }
        }

        [Fact]
        public async Task ConcurrentRequestsReceiveTheirOwnResponses()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration)
                .AddRequestHandler<SlowEchoRequest, EchoResponse, SlowEchoHandler>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await provider.StartInMemoryBus();
            try
            {
                var sender = provider.GetRequiredService<IRequestSender>();
                var handler = provider.GetRequiredService<SlowEchoHandler>();

                var first = sender.SendRequestAsync<SlowEchoRequest, EchoResponse>(
                    new SlowEchoRequest { Value = "first", DelayMs = 100 }, configuration.VirtualHost,
                    timeout.Token);
                var second = sender.SendRequestAsync<SlowEchoRequest, EchoResponse>(
                    new SlowEchoRequest { Value = "second", DelayMs = 10 }, configuration.VirtualHost,
                    timeout.Token);

                var responses = await Task.WhenAll(first, second);

                Assert.Equal("Echo:first", responses[0].Value);
                Assert.Equal("Echo:second", responses[1].Value);
                Assert.Equal(2, handler.Calls);
            }
            finally
            {
                await provider.StopInMemoryBus();
            }
        }

        [Fact]
        public async Task CancelledQueuedRequestIsRemovedAndNotHandledOnStart()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration)
                .AddRequestHandler<EchoRequest, EchoResponse, EchoHandler>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            var sender = provider.GetRequiredService<IRequestSender>();
            var handler = provider.GetRequiredService<EchoHandler>();
            using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
            requestTimeout.CancelAfter(TimeSpan.FromMilliseconds(100));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                sender.SendRequestAsync<EchoRequest, EchoResponse>(
                    new EchoRequest { Value = "cancelled" }, configuration.VirtualHost, requestTimeout.Token));

            await provider.StartInMemoryBus();
            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
                Assert.Equal(0, handler.Calls);
            }
            finally
            {
                await provider.StopInMemoryBus();
            }
        }

        [Fact]
        public async Task DisposingBusFailsPendingRequests()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration);
            var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await provider.StartInMemoryBus();
            var sender = provider.GetRequiredService<IRequestSender>();

            var requestTask = sender.SendRequestAsync<EchoRequest, EchoResponse>(
                new EchoRequest { Value = "pending" }, configuration.VirtualHost, CancellationToken.None);
            await provider.StopInMemoryBus();
            provider.Dispose();

            await Assert.ThrowsAsync<ObjectDisposedException>(() => requestTask.WaitAsync(timeout.Token));
        }

        [Fact]
        public void DuplicateRequestHandlerInSameBuilderThrows()
        {
            var services = new ServiceCollection();
            var builder = services.AddInMemoryBus(CreateConfiguration());

            builder.AddRequestHandler<EchoRequest, EchoResponse, EchoHandler>();

            Assert.Throws<InvalidOperationException>(() =>
                builder.AddRequestHandler<EchoRequest, EchoResponse, EchoHandler2>());
        }

        [Fact]
        public async Task DuplicateRequestHandlerInSeparateRegistrationsFailsOnStart()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration);
            services.ConfigureConsumers().AddRequestHandler<EchoRequest, EchoResponse, EchoHandler>();
            services.ConfigureConsumers().AddRequestHandler<EchoRequest, EchoResponse, EchoHandler2>();
            using var provider = services.BuildServiceProvider();

            await Assert.ThrowsAsync<InvalidOperationException>(() => provider.StartInMemoryBus());
        }

        [Fact]
        public async Task StoppingBusRequeuesInFlightRequestForRestart()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration)
                .AddRequestHandler<BlockingRequest, EchoResponse, BlockingRequestHandler>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            var handler = provider.GetRequiredService<BlockingRequestHandler>();
            var sender = provider.GetRequiredService<IRequestSender>();
            await provider.StartInMemoryBus();

            try
            {
                var requestTask = sender.SendRequestAsync<BlockingRequest, EchoResponse>(
                    new BlockingRequest { Value = "requeue" }, configuration.VirtualHost, timeout.Token);
                await handler.Entered.Task.WaitAsync(timeout.Token);

                await provider.StopInMemoryBus();
                await handler.Canceled.Task.WaitAsync(timeout.Token);
                await provider.StartInMemoryBus();

                var response = await requestTask.WaitAsync(timeout.Token);
                Assert.Equal("Echo:requeue", response.Value);
                Assert.Equal(2, handler.Calls);
            }
            finally
            {
                handler.Release.TrySetResult();
                await provider.StopInMemoryBus();
            }
        }

        private static InMemoryBusModuleConfiguration CreateConfiguration() => new()
        {
            VirtualHost = $"skidbladnir-tests-{Guid.NewGuid():N}"
        };

        private static CancellationTokenSource CreateTimeout()
        {
            var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            return timeout;
        }

        public sealed class EchoRequest
        {
            public string Value { get; set; }
        }

        public sealed class FailingRequest
        {
            public string Value { get; set; }
        }

        public sealed class SlowEchoRequest
        {
            public string Value { get; set; }
            public int DelayMs { get; set; }
        }

        public sealed class BlockingRequest
        {
            public string Value { get; set; }
        }

        public sealed class EchoResponse
        {
            public string Value { get; set; }
        }

        public sealed class EchoHandler : IRequestHandler<EchoRequest, EchoResponse>
        {
            private int _calls;

            public int Calls => Volatile.Read(ref _calls);

            public Task<EchoResponse> HandleAsync(EchoRequest request, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref _calls);
                return Task.FromResult(new EchoResponse { Value = $"Echo:{request.Value}" });
            }
        }

        public sealed class EchoHandler2 : IRequestHandler<EchoRequest, EchoResponse>
        {
            public Task<EchoResponse> HandleAsync(EchoRequest request, CancellationToken cancellationToken) =>
                Task.FromResult(new EchoResponse { Value = "second" });
        }

        public sealed class FailingHandler : IRequestHandler<FailingRequest, EchoResponse>
        {
            public Task<EchoResponse> HandleAsync(FailingRequest request, CancellationToken cancellationToken) =>
                throw new InvalidOperationException("boom");
        }

        public sealed class SlowEchoHandler : IRequestHandler<SlowEchoRequest, EchoResponse>
        {
            private int _calls;

            public int Calls => Volatile.Read(ref _calls);

            public async Task<EchoResponse> HandleAsync(SlowEchoRequest request,
                CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref _calls);
                await Task.Delay(request.DelayMs, cancellationToken);
                return new EchoResponse { Value = $"Echo:{request.Value}" };
            }
        }

        public sealed class BlockingRequestHandler : IRequestHandler<BlockingRequest, EchoResponse>
        {
            private int _calls;
            public int Calls => Volatile.Read(ref _calls);
            public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource Canceled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public async Task<EchoResponse> HandleAsync(BlockingRequest request,
                CancellationToken cancellationToken)
            {
                if (Interlocked.Increment(ref _calls) == 1)
                {
                    Entered.TrySetResult();
                    try
                    {
                        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        Canceled.TrySetResult();
                        throw;
                    }
                }

                return new EchoResponse { Value = $"Echo:{request.Value}" };
            }
        }
    }
}
