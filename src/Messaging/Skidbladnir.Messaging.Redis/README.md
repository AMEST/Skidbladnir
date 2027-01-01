# [Skidbladnir Home](../../../README.md)

## [Messaging](../README.md)

## Messaging Redis

### Description

The `Skidbladnir.Messaging.Redis` module is a message abstraction using Redis as an intermediary.
 
The implementation supports Pub/Sub (events), Send/Receive (commands) and Request/Response.
Use Pub/Sub when every subscriber must receive an event and no result is needed, Send/Receive for
fire-and-forget background commands, and Request/Response when one handler must return a result to
the specific caller. See the [messaging overview](../README.md#delivery-models) and
[Request/Response details](../../../docs/Request-Response.md) for the full comparison.

### Install

For use client you only needed install package:

```
Install-Package Skidbladnir.Messaging.Redis
```

### Using

Creating an event class that we will send to the tire and process:

```c#
public class SampleEntity
{
    public long Timestamp { get; set; } = DateTime.UtcNow.ToFileTimeUtc();

    public string Message { get; set; }
}
```

Create event handler :

```c#
public class SampleConsumer : IMessageConsumer<SampleEntity>
{
    private readonly ILogger<SampleConsumer> _logger;

    public SampleConsumer(ILogger<SampleConsumer> logger)
    {
        _logger = logger;
    }

    public Task ConsumeAsync(SampleEntity message, CancellationToken token)
    {
        _logger.LogInformation("Received Message {Message} with timestamp {Time}", message.Message, message.Timestamp);
        return Task.CompletedTask;
    }
}
```

Bus configuration in appsettings.json
```json
{
  "RedisBus": {
    "ConnectionString": "localhost",
    "VirtualHost": "testapp",
    "UseFullTypeNameRouting": false,
    "RequestPollInterval": "00:00:00.100",
    "RequestReplyTtl": "00:05:00"
  } 
}
```

`UseFullTypeNameRouting` defaults to `false` (route by short type name) and must be enabled on all
producers and consumers sharing a virtual host. `RequestPollInterval` defaults to 100 ms and
`RequestReplyTtl` to 5 minutes.

Register the bus directly in a .NET host or through Skidbladnir.Modules.

#### Via modular system

In `Program.cs` configure Bus settings:
```c#
    .UseSkidbladnirModules<StartupModule>(configuration =>
    {
        configuration.Add(configuration.AppConfiguration.GetSection("RedisBus").Get<RedisBusModuleConfiguration>());
    });
```

Inside `StartupModule.cs` add depended module `RedisBusModule` and register consumers. In this mode `RedisBusModule` owns the bus lifecycle through `ModuleRunner`; `RedisBusHostedService` is not registered as a separate `IHostedService`:
```c#
    public class StartupModule : RunnableModule
    {
        public override Type[] DependsModules => new[] {typeof(RedisBusModule)};

        public override void Configure(IServiceCollection services)
        {
            services.ConfigureConsumers()
                .AddConsumer<SampleConsumer>();
        }
    }
```

#### Direct registration

```csharp
var builder = Host.CreateApplicationBuilder(args);
var redis = builder.Configuration.GetRequiredSection("RedisBus").Get<RedisBusModuleConfiguration>();

builder.Services.AddRedisBus(redis)
    .AddConsumer<SampleConsumer>();

await builder.Build().RunAsync();
```

The host starts the Redis subscriptions and command processing automatically. When using an `IServiceProvider` without a host, call `await provider.StartRedisBus()` after building it and `await provider.StopRedisBus()` before disposing it. Do not combine direct registration with `RedisBusModule` in the same application; see [Examples](../../../docs/Examples.md#messaging) and the [migration guide](../../../docs/Migration-v2-to-v3.md#messaging).

#### Publish event
At now, we can get `IMessageSender` from DI and publish event:

```c#
    public class TestController : ControllerBase
    {
        private readonly IMessageSender _messageSender;
        public TestController(IMessageSender messageSender)
        {
            _messageSender = messageSender;
        }

        [HttpGet]
        public override async Task Get([FromQuery] string text)
        {
            await _messageSender.PublishEventAsync(new DateTimeEvent()
            {
                Message = text
            });
        }
    }

```

### Request/Response

The runnable [Redis messaging sample](../../../samples/Messaging/Skidbladnir.Messaging.Redis.Sample/Program.cs)
shows Pub/Sub, Send/Receive and Request/Response together, including a `GetDateTimeRequestHandler`
and a `SendRequestAsync` call with a linked timeout token.


Register the single handler for a request type on the same builder:

```csharp
public sealed class GetUserHandler : IRequestHandler<GetUserRequest, UserResponse>
{
    public Task<UserResponse> HandleAsync(GetUserRequest request, CancellationToken cancellationToken)
        => Task.FromResult(new UserResponse { Name = "Alice" });
}

builder.Services.AddRedisBus(configuration)
    .AddRequestHandler<GetUserRequest, UserResponse, GetUserHandler>();
```

Send and wait for the response:

```csharp
using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
requestTimeout.CancelAfter(TimeSpan.FromSeconds(5));

var sender = provider.GetRequiredService<IRequestSender>();
var response = await sender.SendRequestAsync<GetUserRequest, UserResponse>(
    new GetUserRequest { UserId = 1 },
    virtualHost: "users",
    cancellationToken: requestTimeout.Token);
```

Request handlers are not `IMessageConsumer<T>`; only one handler per request type is allowed per
process. Requests use a separate queue and reply key, handler errors throw
`RequestFailedException`, and cancellation (including a timeout token created with `CancelAfter`)
throws `OperationCanceledException`. There is no separate timeout parameter on `SendRequestAsync`.
Use `ConfigureConsumers().AddRequestHandler<...>()` in the module path.

### Integration tests

The integration tests start their own Redis container with Testcontainers, so Docker must be available locally.
They are marked with the `Integration` category and are excluded from automated runs by the
`Category!=Integration` filter. Run them locally from the repository root:

```bash
dotnet test test/Skidbladnir.Messaging.Redis.Tests --filter "Category=Integration"
```

The timeout recovery test briefly pauses the container with `CLIENT PAUSE` and resumes it with
`CLIENT UNPAUSE`.
