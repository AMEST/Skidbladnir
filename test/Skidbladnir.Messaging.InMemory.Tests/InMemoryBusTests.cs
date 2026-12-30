using System;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Skidbladnir.Messaging.Abstractions;
using Skidbladnir.Messaging.InMemory;
using Skidbladnir.Modules;
using Xunit;

namespace Skidbladnir.Messaging.InMemory.Tests
{
    public class InMemoryBusTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task HostDeliversEventsAndCommands(bool useModules)
        {
            var configuration = CreateConfiguration();
            var hostBuilder = new HostBuilder();
            if (useModules)
            {
                hostBuilder.UseSkidbladnirModules<InMemoryBusModule>(modules => modules.Add(configuration));
                hostBuilder.ConfigureServices(services => services.ConfigureConsumers().AddConsumer<RecordingConsumer>());
            }
            else
            {
                hostBuilder.ConfigureServices(services =>
                    services.AddInMemoryBus(configuration).AddConsumer<RecordingConsumer>());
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
            }
        }

        [Fact]
        public async Task EventIsDeliveredToEveryConsumerOfMessageType()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration)
                .AddConsumer<FirstRecordingConsumer>()
                .AddConsumer<SecondRecordingConsumer>();
            using var provider = services.BuildServiceProvider(validateScopes: true);
            using var timeout = CreateTimeout();
            await provider.StartInMemoryBus();

            try
            {
                var first = provider.GetRequiredService<FirstRecordingConsumer>();
                var second = provider.GetRequiredService<SecondRecordingConsumer>();
                var sender = provider.GetRequiredService<IMessageSender>();

                await sender.PublishEventAsync(new Message { Value = "broadcast" }, timeout.Token);
                Assert.Equal("broadcast", await first.Received.Reader.ReadAsync(timeout.Token));
                Assert.Equal("broadcast", await second.Received.Reader.ReadAsync(timeout.Token));
            }
            finally
            {
                await provider.StopInMemoryBus();
            }
        }

        [Fact]
        public async Task EventOrCommandFromAnotherVirtualHostIsNotConsumed()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration).AddConsumer<RecordingConsumer>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await provider.StartInMemoryBus();

            try
            {
                var consumer = provider.GetRequiredService<RecordingConsumer>();
                var sender = provider.GetRequiredService<IMessageSender>();

                await sender.SendCommandAsync(new Message { Value = "foreign" }, "another-host", timeout.Token);
                await sender.PublishEventAsync(new Message { Value = "local" }, timeout.Token);

                Assert.Equal("local", await consumer.Received.Reader.ReadAsync(timeout.Token));
                Assert.False(consumer.Received.Reader.TryRead(out _));
            }
            finally
            {
                await provider.StopInMemoryBus();
            }
        }

        [Fact]
        public async Task CommandSentBeforeStartIsDeliveredAfterStart()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration).AddConsumer<RecordingConsumer>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            var sender = provider.GetRequiredService<IMessageSender>();
            await sender.SendCommandAsync(new Message { Value = "queued" }, configuration.VirtualHost, timeout.Token);

            await provider.StartInMemoryBus();
            try
            {
                var consumer = provider.GetRequiredService<RecordingConsumer>();
                Assert.Equal("queued", await consumer.Received.Reader.ReadAsync(timeout.Token));
            }
            finally
            {
                await provider.StopInMemoryBus();
            }
        }

        [Fact]
        public async Task EventPublishedBeforeStartIsNotReplayed()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration).AddConsumer<RecordingConsumer>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            var sender = provider.GetRequiredService<IMessageSender>();
            await sender.PublishEventAsync(new Message { Value = "missed" }, timeout.Token);

            await provider.StartInMemoryBus();
            try
            {
                var consumer = provider.GetRequiredService<RecordingConsumer>();
                await sender.PublishEventAsync(new Message { Value = "fresh" }, timeout.Token);
                Assert.Equal("fresh", await consumer.Received.Reader.ReadAsync(timeout.Token));
                Assert.False(consumer.Received.Reader.TryRead(out _));
            }
            finally
            {
                await provider.StopInMemoryBus();
            }
        }

        [Fact]
        public async Task FailingEventConsumerDoesNotAffectOthersOrPublish()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration)
                .AddConsumer<FailingEventConsumer>()
                .AddConsumer<RecordingConsumer>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await provider.StartInMemoryBus();

            try
            {
                var sender = provider.GetRequiredService<IMessageSender>();
                var consumer = provider.GetRequiredService<RecordingConsumer>();
                await sender.PublishEventAsync(new Message { Value = "ok" }, timeout.Token);
                Assert.Equal("ok", await consumer.Received.Reader.ReadAsync(timeout.Token));
            }
            finally
            {
                await provider.StopInMemoryBus();
            }
        }

        [Fact]
        public async Task RestartWaitsForInFlightCommandAfterStopIsCanceled()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration).AddConsumer<BlockingConsumer>();
            using var provider = services.BuildServiceProvider();
            var worker = provider.GetServices<IHostedService>().Single();
            var consumer = provider.GetRequiredService<BlockingConsumer>();
            var sender = provider.GetRequiredService<IMessageSender>();
            using var timeout = CreateTimeout();
            await provider.StartInMemoryBus();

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
                await provider.StopInMemoryBus();
            }
        }

        [Fact]
        public async Task RetriesFailedCommandWithoutDoubleEncodingPayload()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration).AddConsumer<FailingOnceConsumer>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await provider.StartInMemoryBus();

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
                await provider.StopInMemoryBus();
            }
        }

        [Fact]
        public async Task StopCancelsCommandConsumerAndRequeuesCommand()
        {
            var configuration = CreateConfiguration();
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration).AddConsumer<CancellationAwareConsumer>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await provider.StartInMemoryBus();

            try
            {
                var consumer = provider.GetRequiredService<CancellationAwareConsumer>();
                var sender = provider.GetRequiredService<IMessageSender>();
                await sender.SendCommandAsync(new Message { Value = "requeue" }, configuration.VirtualHost,
                    timeout.Token);
                await consumer.Started.Task.WaitAsync(timeout.Token);
                await provider.StopInMemoryBus();
                await consumer.Canceled.Task.WaitAsync(timeout.Token);

                await provider.StartInMemoryBus();
                Assert.Equal("requeue", await consumer.Received.Reader.ReadAsync(timeout.Token));
            }
            finally
            {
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

        public sealed class FailingEventConsumer : IMessageConsumer<Message>
        {
            public Task ConsumeAsync(Message message, CancellationToken token) =>
                throw new InvalidOperationException("Event failure");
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
}
