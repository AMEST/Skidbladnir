using System;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MongoDB.Driver;
using Skidbladnir.Messaging.Abstractions;
using Skidbladnir.Messaging.MongoDB;
using Skidbladnir.Modules;
using Testcontainers.MongoDb;
using Xunit;

namespace Skidbladnir.Messaging.MongoDB.Tests
{
    [Trait("Category", "Integration")]
    public class MongoDbBusIntegrationTests : IClassFixture<MongoDbFixture>
    {
        private readonly string _connectionString;

        public MongoDbBusIntegrationTests(MongoDbFixture fixture)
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
                hostBuilder.UseSkidbladnirModules<MongoDbBusModule>(modules => modules.Add(configuration));
                hostBuilder.ConfigureServices(services =>
                    services.ConfigureConsumers().AddConsumer<RecordingConsumer>());
            }
            else
            {
                hostBuilder.ConfigureServices(services =>
                    services.AddMongoDbBus(configuration).AddConsumer<RecordingConsumer>());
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

                await sender.SendCommandAsync(new Message { Value = "command" }, configuration.VirtualHost,
                    timeout.Token);
                Assert.Equal("command", await consumer.Received.Reader.ReadAsync(timeout.Token));
            }
            finally
            {
                await host.StopAsync(CancellationToken.None);
                await DropDatabaseAsync(configuration);
            }
        }

        [Fact]
        public async Task EventIsDeliveredToEverySubscriberAndCommandOnlyOnce()
        {
            var configuration = CreateConfiguration();
            using var firstHost = CreateHost(configuration, typeof(FirstRecordingConsumer));
            using var secondHost = CreateHost(configuration, typeof(SecondRecordingConsumer));
            using var timeout = CreateTimeout();
            await firstHost.StartAsync(timeout.Token);
            await secondHost.StartAsync(timeout.Token);

            try
            {
                var first = firstHost.Services.GetRequiredService<FirstRecordingConsumer>();
                var second = secondHost.Services.GetRequiredService<SecondRecordingConsumer>();
                var sender = firstHost.Services.GetRequiredService<IMessageSender>();

                await sender.PublishEventAsync(new Message { Value = "broadcast" }, timeout.Token);
                Assert.Equal("broadcast", await first.Received.Reader.ReadAsync(timeout.Token));
                Assert.Equal("broadcast", await second.Received.Reader.ReadAsync(timeout.Token));

                await sender.SendCommandAsync(new Message { Value = "single" }, configuration.VirtualHost,
                    timeout.Token);
                var received = await Task.WhenAny(
                    first.Received.Reader.ReadAsync(timeout.Token).AsTask(),
                    second.Received.Reader.ReadAsync(timeout.Token).AsTask()).Unwrap();
                Assert.Equal("single", received);
            }
            finally
            {
                await firstHost.StopAsync(CancellationToken.None);
                await secondHost.StopAsync(CancellationToken.None);
                await DropDatabaseAsync(configuration);
            }
        }

        [Fact]
        public async Task RestartWaitsForInFlightCommandAfterStopIsCanceled()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddMongoDbBus(configuration).AddConsumer<BlockingConsumer>();
            using var provider = services.BuildServiceProvider();
            var worker = provider.GetServices<IHostedService>().Single();
            var consumer = provider.GetRequiredService<BlockingConsumer>();
            var sender = provider.GetRequiredService<IMessageSender>();
            using var timeout = CreateTimeout();
            await provider.StartMongoDbBus();

            try
            {
                await sender.SendCommandAsync(new Message(), configuration.VirtualHost, timeout.Token);
                await consumer.Entered.Task.WaitAsync(timeout.Token);

                using var stopCancellation = new CancellationTokenSource();
                var stop = worker.StopAsync(stopCancellation.Token);
                stopCancellation.Cancel();
                await stop.WaitAsync(timeout.Token);

                var restart = worker.StartAsync(timeout.Token);
                await Assert.ThrowsAsync<TimeoutException>(() =>
                    restart.WaitAsync(TimeSpan.FromMilliseconds(300), timeout.Token));

                consumer.Release.TrySetResult();
                await restart;
                await sender.SendCommandAsync(new Message(), configuration.VirtualHost, timeout.Token);
                await consumer.NextDelivery.Task.WaitAsync(timeout.Token);
            }
            finally
            {
                consumer.Release.TrySetResult();
                await provider.StopMongoDbBus();
                await DropDatabaseAsync(configuration);
            }
        }

        [Fact]
        public async Task RetriesFailedCommandWithoutDoubleEncodingPayload()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddMongoDbBus(configuration).AddConsumer<FailingOnceConsumer>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await provider.StartMongoDbBus();

            try
            {
                var consumer = provider.GetRequiredService<FailingOnceConsumer>();
                var sender = provider.GetRequiredService<IMessageSender>();
                await sender.SendCommandAsync(new Message { Value = "retry" }, configuration.VirtualHost,
                    timeout.Token);
                Assert.Equal("retry", await consumer.Received.Reader.ReadAsync(timeout.Token));
            }
            finally
            {
                await provider.StopMongoDbBus();
                await DropDatabaseAsync(configuration);
            }
        }

        [Fact]
        public async Task StopCancelsCommandConsumerAndRequeuesCommand()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddMongoDbBus(configuration).AddConsumer<CancellationAwareConsumer>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await provider.StartMongoDbBus();

            try
            {
                var consumer = provider.GetRequiredService<CancellationAwareConsumer>();
                var sender = provider.GetRequiredService<IMessageSender>();
                await sender.SendCommandAsync(new Message { Value = "requeue" }, configuration.VirtualHost,
                    timeout.Token);
                await consumer.Started.Task.WaitAsync(timeout.Token);
                await provider.StopMongoDbBus();
                await consumer.Canceled.Task.WaitAsync(timeout.Token);

                await provider.StartMongoDbBus();
                Assert.Equal("requeue", await consumer.Received.Reader.ReadAsync(timeout.Token));
            }
            finally
            {
                await provider.StopMongoDbBus();
                await DropDatabaseAsync(configuration);
            }
        }

        private static IHost CreateHost(MongoDbBusModuleConfiguration configuration, Type consumerType) =>
            new HostBuilder()
                .ConfigureServices(services =>
                    services.AddMongoDbBus(configuration).AddConsumer(consumerType))
                .Build();

        private MongoDbBusModuleConfiguration CreateConfiguration()
        {
            var url = new MongoUrlBuilder(_connectionString)
            {
                AuthenticationSource = "admin",
                DatabaseName = $"skidbladnir_messaging_tests_{Guid.NewGuid():N}"
            };
            return new MongoDbBusModuleConfiguration
            {
                ConnectionString = url.ToMongoUrl().Url,
                VirtualHost = $"skidbladnir-tests-{Guid.NewGuid():N}"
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

        public sealed class Message
        {
            public string Value { get; set; }
        }

        public class RecordingConsumer : IMessageConsumer<Message>
        {
            public Channel<string> Received { get; } = Channel.CreateUnbounded<string>();

            public Task ConsumeAsync(Message message, CancellationToken token) =>
                Received.Writer.WriteAsync(message.Value, token).AsTask();
        }

        public sealed class FirstRecordingConsumer : RecordingConsumer
        {
        }

        public sealed class SecondRecordingConsumer : RecordingConsumer
        {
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
    }

    public sealed class MongoDbFixture : IAsyncLifetime
    {
        private readonly MongoDbContainer _container = new MongoDbBuilder("mongo:7.0.16").Build();

        public string ConnectionString => _container.GetConnectionString();

        public async ValueTask InitializeAsync() =>
            await _container.StartAsync(TestContext.Current.CancellationToken);

        public ValueTask DisposeAsync() => _container.DisposeAsync();
    }
}
