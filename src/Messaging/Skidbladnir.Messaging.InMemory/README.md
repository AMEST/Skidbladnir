# [Skidbladnir Home](../../../README.md)

## [Messaging](../README.md)

## Messaging InMemory

### Description

The `Skidbladnir.Messaging.InMemory` module is an in-process implementation of the message abstraction.
It has the same consumer registration and event processing behavior as the Redis implementation and is
intended for tests, local development and single-process applications.

The implementation supports the same two work scenarios as Redis: Send / Receive and Pub / Sub.
Events are delivered to every registered consumer of the matching message type. Commands are processed
by a single service instance and are requeued if their consumer fails or is cancelled.

### Install

```
Install-Package Skidbladnir.Messaging.InMemory
```

### Using

The event class and consumer are the same as for any other bus implementation:

```c#
public class SampleEntity
{
    public long Timestamp { get; set; } = DateTime.UtcNow.ToFileTimeUtc();

    public string Message { get; set; }
}

public class SampleConsumer : IMessageConsumer<SampleEntity>
{
    public Task ConsumeAsync(SampleEntity message, CancellationToken token)
    {
        // handle the message
        return Task.CompletedTask;
    }
}
```

#### Via modular system

```c#
    .UseSkidbladnirModules<StartupModule>(configuration =>
    {
        configuration.Add(configuration.AppConfiguration.GetSection("InMemoryBus")
            .Get<InMemoryBusModuleConfiguration>());
    });
```

```c#
    public class StartupModule : RunnableModule
    {
        public override Type[] DependsModules => new[] {typeof(InMemoryBusModule)};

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
var inMemory = builder.Configuration.GetRequiredSection("InMemoryBus")
    .Get<InMemoryBusModuleConfiguration>();

builder.Services.AddInMemoryBus(inMemory)
    .AddConsumer<SampleConsumer>();

await builder.Build().RunAsync();
```

When using an `IServiceProvider` without a host, call `await provider.StartInMemoryBus()` after building it
and `await provider.StopInMemoryBus()` before disposing it. Do not combine direct registration with
`InMemoryBusModule` in the same application; see [Examples](../../../docs/Examples.md#messaging) and
the [migration guide](../../../docs/Migration-v2-to-v3.md#messaging).

### Configuration

```json
{
  "InMemoryBus": {
    "VirtualHost": "testapp"
  }
}
```
