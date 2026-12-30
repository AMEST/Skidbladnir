# [Skidbladnir Home](../../../README.md)

## [Messaging](../README.md)

## Messaging Redis

### Description

The `Skidbladnir.Messaging.Redis` module is a message abstraction using Redis as an intermediary.
 
The implementation supports only two work scenarios: Send / Receive and Pub / Sub.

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
    "VirtualHost": "testapp"
  } 
}
```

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

### Integration tests

The integration tests start their own Redis container with Testcontainers, so Docker must be available locally.
They are marked with the `Integration` category and are excluded from automated runs by the
`Category!=Integration` filter. Run them locally from the repository root:

```bash
dotnet test test/Skidbladnir.Messaging.Redis.Tests --filter "Category=Integration"
```

The timeout recovery test briefly pauses the container with `CLIENT PAUSE` and resumes it with
`CLIENT UNPAUSE`.
