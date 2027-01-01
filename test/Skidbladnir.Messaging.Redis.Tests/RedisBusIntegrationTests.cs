using System;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Skidbladnir.Messaging.Abstractions;
using Skidbladnir.Modules;
using StackExchange.Redis;
using Testcontainers.Redis;
using Xunit;

namespace Skidbladnir.Messaging.Redis.Tests
{
    [Trait("Category", "Integration")]
    public class RedisBusIntegrationTests : IClassFixture<RedisFixture>
    {
        private readonly string _connectionString;

        public RedisBusIntegrationTests(RedisFixture fixture)
        {
            _connectionString = fixture.ConnectionString;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task HostDeliversEventsAndCommands(bool useModules)
        {
            var configuration = CreateConfiguration();
            var hostBuilder = new HostBuilder();
            if (useModules)
            {
                hostBuilder.UseSkidbladnirModules<RedisBusModule>(modules => modules.Add(configuration));
                hostBuilder.ConfigureServices(services => services.ConfigureConsumers().AddConsumer<RecordingConsumer>());
            }
            else
            {
                hostBuilder.ConfigureServices(services => services.AddRedisBus(configuration).AddConsumer<RecordingConsumer>());
            }

            using var host = hostBuilder.Build();
            using var timeout = CreateTimeout();
            await host.StartAsync(timeout.Token);
            try
            {
                var consumer = host.Services.GetRequiredService<RecordingConsumer>();
                var sender = host.Services.GetRequiredService<IMessageSender>();

                await sender.PublishEventAsync(new Message { Value = "event" }, timeout.Token);
                Assert.Equal("event", await consumer.Received.Reader.ReadAsync(timeout.Token));

                await sender.SendCommandAsync(new Message { Value = "command" }, configuration.VirtualHost, timeout.Token);
                Assert.Equal("command", await consumer.Received.Reader.ReadAsync(timeout.Token));
            }
            finally
            {
                await host.StopAsync(CancellationToken.None);
            }
        }

        [Fact]
        public async Task RestartWaitsForInFlightCommandAfterStopIsCanceled()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddRedisBus(configuration).AddConsumer<BlockingConsumer>();
            using var provider = services.BuildServiceProvider();
            var worker = provider.GetServices<IHostedService>().Single();
            var consumer = provider.GetRequiredService<BlockingConsumer>();
            var sender = provider.GetRequiredService<IMessageSender>();
            using var timeout = CreateTimeout();
            await provider.StartRedisBus();

            try
            {
                await sender.SendCommandAsync(new Message(), configuration.VirtualHost, timeout.Token);
                await consumer.Entered.Task.WaitAsync(timeout.Token);

                using var stopCancellation = new CancellationTokenSource();
                var stop = worker.StopAsync(stopCancellation.Token);
                stopCancellation.Cancel();
                await stop.WaitAsync(timeout.Token);

                var restart = worker.StartAsync(timeout.Token);
                await Assert.ThrowsAsync<TimeoutException>(() => restart.WaitAsync(TimeSpan.FromMilliseconds(300), timeout.Token));

                consumer.Release.TrySetResult();
                await restart;
                await sender.SendCommandAsync(new Message(), configuration.VirtualHost, timeout.Token);
                await consumer.NextDelivery.Task.WaitAsync(timeout.Token);
            }
            finally
            {
                consumer.Release.TrySetResult();
                await provider.StopRedisBus();
            }
        }

        [Fact]
        public async Task ResumesCommandPollingAfterRedisTimeout()
        {
            var configuration = CreateConfiguration();
            var options = ConfigurationOptions.Parse(configuration.ConnectionString);
            options.AsyncTimeout = 500;
            configuration.ConnectionString = options.ToString(includePassword: true);

            var logger = new PollingTimeoutLogger();
            using var host = new HostBuilder()
                .ConfigureLogging(logging => logging.AddProvider(logger))
                .ConfigureServices(services => services.AddRedisBus(configuration).AddConsumer<RecordingConsumer>())
                .Build();
            using var timeout = CreateTimeout();

            options.AllowAdmin = true;
            options.AsyncTimeout = 10_000;
            using var control = await ConnectionMultiplexer.ConnectAsync(options).WaitAsync(timeout.Token);
            var redis = control.GetDatabase();

            await host.StartAsync(timeout.Token);
            try
            {
                var consumer = host.Services.GetRequiredService<RecordingConsumer>();
                var sender = host.Services.GetRequiredService<IMessageSender>();
                var worker = Assert.IsAssignableFrom<BackgroundService>(host.Services.GetServices<IHostedService>().Single());

                await sender.SendCommandAsync(new Message { Value = "before" }, configuration.VirtualHost, timeout.Token);
                Assert.Equal("before", await consumer.Received.Reader.ReadAsync(timeout.Token));

                await redis.ExecuteAsync("CLIENT", "PAUSE", 10_000, "ALL").WaitAsync(timeout.Token);
                try
                {
                    var completed = await Task.WhenAny(logger.TimedOut.Task, worker.ExecuteTask).WaitAsync(timeout.Token);
                    Assert.Same(logger.TimedOut.Task, completed);
                }
                finally
                {
                    await redis.ExecuteAsync("CLIENT", "UNPAUSE");
                }

                await sender.SendCommandAsync(new Message { Value = "after" }, configuration.VirtualHost, timeout.Token);
                Assert.Equal("after", await consumer.Received.Reader.ReadAsync(timeout.Token));
            }
            finally
            {
                await host.StopAsync(CancellationToken.None);
            }
        }

        [Fact]
        public async Task RetriesFailedCommandWithoutDoubleEncodingPayload()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddRedisBus(configuration).AddConsumer<FailingOnceConsumer>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await provider.StartRedisBus();

            try
            {
                var consumer = provider.GetRequiredService<FailingOnceConsumer>();
                var sender = provider.GetRequiredService<IMessageSender>();

                await sender.SendCommandAsync(new Message { Value = "retry" }, configuration.VirtualHost, timeout.Token);
                Assert.Equal("retry", await consumer.Received.Reader.ReadAsync(timeout.Token));
            }
            finally
            {
                await provider.StopRedisBus();
            }
        }

        [Fact]
        public async Task StopCancelsCommandConsumerAndRequeuesCommand()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddRedisBus(configuration).AddConsumer<CancellationAwareConsumer>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await provider.StartRedisBus();

            try
            {
                var consumer = provider.GetRequiredService<CancellationAwareConsumer>();
                var sender = provider.GetRequiredService<IMessageSender>();

                await sender.SendCommandAsync(new Message { Value = "requeue" }, configuration.VirtualHost, timeout.Token);
                await consumer.Started.Task.WaitAsync(timeout.Token);
                await provider.StopRedisBus();
                await consumer.Canceled.Task.WaitAsync(timeout.Token);

                await provider.StartRedisBus();
                Assert.Equal("requeue", await consumer.Received.Reader.ReadAsync(timeout.Token));
            }
            finally
            {
                await provider.StopRedisBus();
            }
        }

        private RedisBusModuleConfiguration CreateConfiguration() => new()
        {
            ConnectionString = _connectionString,
            VirtualHost = $"skidbladnir-tests-{Guid.NewGuid():N}"
        };

        private static CancellationTokenSource CreateTimeout()
        {
            var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            return timeout;
        }

        public sealed class Message
        {
            public string Value { get; set; }
        }

        public sealed class RecordingConsumer : IMessageConsumer<Message>
        {
            public Channel<string> Received { get; } = Channel.CreateUnbounded<string>();

            public Task ConsumeAsync(Message message, CancellationToken token) =>
                Received.Writer.WriteAsync(message.Value, token).AsTask();
        }

        public sealed class BlockingConsumer : IMessageConsumer<Message>
        {
            public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource NextDelivery { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task ConsumeAsync(Message message, CancellationToken token)
            {
                if (Entered.TrySetResult())
                    return Release.Task;

                NextDelivery.TrySetResult();
                return Task.CompletedTask;
            }
        }

        public sealed class FailingOnceConsumer : IMessageConsumer<Message>
        {
            private int _attempts;

            public Channel<string> Received { get; } = Channel.CreateUnbounded<string>();

            public Task ConsumeAsync(Message message, CancellationToken token)
            {
                if (Interlocked.Increment(ref _attempts) == 1)
                    throw new InvalidOperationException("Transient failure");

                return Received.Writer.WriteAsync(message.Value, token).AsTask();
            }
        }

        public sealed class CancellationAwareConsumer : IMessageConsumer<Message>
        {
            private int _attempts;

            public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource Canceled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public Channel<string> Received { get; } = Channel.CreateUnbounded<string>();

            public async Task ConsumeAsync(Message message, CancellationToken token)
            {
                if (Interlocked.Increment(ref _attempts) == 1)
                {
                    Started.TrySetResult();
                    try
                    {
                        await Task.Delay(Timeout.InfiniteTimeSpan, token);
                    }
                    catch (OperationCanceledException)
                    {
                        Canceled.TrySetResult();
                        throw;
                    }
                }

                await Received.Writer.WriteAsync(message.Value, token);
            }
        }

        private sealed class PollingTimeoutLogger : ILoggerProvider, ILogger
        {
            public TaskCompletionSource TimedOut { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public ILogger CreateLogger(string categoryName) => this;

            public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception,
                Func<TState, Exception, string> formatter)
            {
                if (logLevel == LogLevel.Warning && exception is RedisTimeoutException)
                    TimedOut.TrySetResult();
            }

            public void Dispose()
            {
            }
        }
    }

    public sealed class RedisFixture : IAsyncLifetime
    {
        private readonly RedisContainer _container = new RedisBuilder("redis:7.4").Build();

        public string ConnectionString => _container.GetConnectionString();

        public async ValueTask InitializeAsync() =>
            await _container.StartAsync(TestContext.Current.CancellationToken);

        public ValueTask DisposeAsync() => _container.DisposeAsync();
    }
}