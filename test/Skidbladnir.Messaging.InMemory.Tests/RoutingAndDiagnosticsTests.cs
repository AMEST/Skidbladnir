using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Skidbladnir.Messaging.Abstractions;
using Skidbladnir.Messaging.InMemory;
using Xunit;

namespace Skidbladnir.Messaging.InMemory.Tests
{
    public class RoutingAndDiagnosticsTests
    {
        [Fact]
        public async Task FullTypeNameRoutingSeparatesTypesWithSameShortName()
        {
            var configuration = new InMemoryBusModuleConfiguration
            {
                VirtualHost = $"skidbladnir-tests-{Guid.NewGuid():N}",
                UseFullTypeNameRouting = true
            };
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration)
                .AddRequestHandler<First.Payload, RoutingResponse, First.Handler>()
                .AddRequestHandler<Second.Payload, RoutingResponse, Second.Handler>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();
            await provider.StartInMemoryBus();
            try
            {
                var sender = provider.GetRequiredService<IRequestSender>();

                var first = await sender.SendRequestAsync<First.Payload, RoutingResponse>(
                    new First.Payload { Value = "one" }, configuration.VirtualHost, timeout.Token);
                var second = await sender.SendRequestAsync<Second.Payload, RoutingResponse>(
                    new Second.Payload { Value = "two" }, configuration.VirtualHost, timeout.Token);

                Assert.Equal("First:one", first.Value);
                Assert.Equal("Second:two", second.Value);
            }
            finally
            {
                await provider.StopInMemoryBus();
            }
        }

        [Fact]
        public async Task RequestResponseEmitsActivitiesAndMetrics()
        {
            var configuration = new InMemoryBusModuleConfiguration
            {
                VirtualHost = $"skidbladnir-tests-{Guid.NewGuid():N}"
            };
            var services = new ServiceCollection();
            services.AddInMemoryBus(configuration)
                .AddRequestHandler<DiagnosticRequest, RoutingResponse, DiagnosticHandler>();
            using var provider = services.BuildServiceProvider();
            using var timeout = CreateTimeout();

            var activities = new ConcurrentBag<string>();
            using var activityListener = new ActivityListener
            {
                ShouldListenTo = source => source.Name == "Skidbladnir.Messaging",
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStarted = activity => activities.Add(activity.OperationName)
            };
            ActivitySource.AddActivityListener(activityListener);

            var counts = new long[3];
            using var meterListener = new MeterListener
            {
                InstrumentPublished = (instrument, listener) =>
                {
                    if (instrument.Meter.Name == "Skidbladnir.Messaging")
                        listener.EnableMeasurementEvents(instrument);
                }
            };
            meterListener.SetMeasurementEventCallback<long>((instrument, measurement, tags, _) =>
            {
                if (!HasTag(tags, "messaging.request_type", nameof(DiagnosticRequest)))
                    return;
                switch (instrument.Name)
                {
                    case "skidbladnir.messaging.requests.sent":
                        Interlocked.Add(ref counts[0], measurement);
                        break;
                    case "skidbladnir.messaging.requests.completed":
                        Interlocked.Add(ref counts[1], measurement);
                        break;
                    case "skidbladnir.messaging.requests.handled":
                        Interlocked.Add(ref counts[2], measurement);
                        break;
                }
            });
            meterListener.Start();

            await provider.StartInMemoryBus();
            try
            {
                var sender = provider.GetRequiredService<IRequestSender>();
                var response = await sender.SendRequestAsync<DiagnosticRequest, RoutingResponse>(
                    new DiagnosticRequest { Value = "diag" }, configuration.VirtualHost, timeout.Token);

                Assert.Equal("Echo:diag", response.Value);
            }
            finally
            {
                await provider.StopInMemoryBus();
            }

            Assert.Equal(1, Volatile.Read(ref counts[0]));
            Assert.Equal(1, Volatile.Read(ref counts[1]));
            Assert.Equal(1, Volatile.Read(ref counts[2]));
            Assert.Contains("messaging.request.send", activities);
            Assert.Contains("messaging.request.handle", activities);
        }

        private static bool HasTag(ReadOnlySpan<KeyValuePair<string, object>> tags, string key, string expected)
        {
            foreach (var tag in tags)
            {
                if (tag.Key == key && Equals(tag.Value, expected))
                    return true;
            }

            return false;
        }

        private static CancellationTokenSource CreateTimeout()
        {
            var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            return timeout;
        }

        public sealed class RoutingResponse
        {
            public string Value { get; set; }
        }

        public static class First
        {
            public sealed class Payload
            {
                public string Value { get; set; }
            }

            public sealed class Handler : IRequestHandler<Payload, RoutingResponse>
            {
                public Task<RoutingResponse> HandleAsync(Payload request, CancellationToken cancellationToken) =>
                    Task.FromResult(new RoutingResponse { Value = $"First:{request.Value}" });
            }
        }

        public static class Second
        {
            public sealed class Payload
            {
                public string Value { get; set; }
            }

            public sealed class Handler : IRequestHandler<Payload, RoutingResponse>
            {
                public Task<RoutingResponse> HandleAsync(Payload request, CancellationToken cancellationToken) =>
                    Task.FromResult(new RoutingResponse { Value = $"Second:{request.Value}" });
            }
        }

        public sealed class DiagnosticRequest
        {
            public string Value { get; set; }
        }

        public sealed class DiagnosticHandler : IRequestHandler<DiagnosticRequest, RoutingResponse>
        {
            public Task<RoutingResponse> HandleAsync(DiagnosticRequest request, CancellationToken cancellationToken) =>
                Task.FromResult(new RoutingResponse { Value = $"Echo:{request.Value}" });
        }
    }
}
