using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Skidbladnir.Messaging.Abstractions;
using Skidbladnir.Messaging.Redis.Sample.Entities;
using Skidbladnir.Modules;

namespace Skidbladnir.Messaging.Redis.Sample
{
    /// <summary>
    /// Demonstrates all three delivery models:
    /// Pub/Sub event (DateTimeEvent), Send/Receive command (CommandEvent) and
    /// Request/Response (GetDateTimeRequest -> DateTimeResponse).
    /// </summary>
    public class PublisherModule : BackgroundModule
    {
        private readonly Random _rand = new();

        public override async Task ExecuteAsync(IServiceProvider provider, CancellationToken cancellationToken = default)
        {
            var messageSender = provider.GetRequiredService<IMessageSender>();
            var requestSender = provider.GetRequiredService<IRequestSender>();
            var logger = provider.GetService<ILogger<PublisherModule>>();

            while (!cancellationToken.IsCancellationRequested)
            {
                // Pub/Sub: every subscriber of DateTimeEvent receives this event. No result.
                await messageSender.PublishEventAsync(new DateTimeEvent
                {
                    Date = DateTime.UtcNow,
                    Random = _rand.NextDouble()
                }, cancellationToken);

                // Send/Receive: one host claims the command; no result is returned.
                await messageSender.SendCommandAsync(new CommandEvent
                {
                    Command = $"Execute command eval({Guid.NewGuid()})"
                }, "testapp", cancellationToken);

                // Request/Response: wait for the single handler's response. There is no separate
                // timeout parameter; create a linked token with CancelAfter when a deadline is needed.
                using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                requestTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                try
                {
                    var response = await requestSender.SendRequestAsync<GetDateTimeRequest, DateTimeResponse>(
                        new GetDateTimeRequest { RequestedBy = Environment.MachineName },
                        "testapp",
                        requestTimeout.Token);

                    logger?.LogInformation("Request response: {Date} from {HandledBy}",
                        response.Date, response.HandledBy);
                }
                catch (RequestFailedException exception)
                {
                    logger?.LogError(exception, "Request handler failed");
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    logger?.LogWarning("Request timed out after 5 seconds");
                }

                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            }
        }
    }
}
