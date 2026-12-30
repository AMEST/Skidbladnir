# [Skidbladnir Home](../../../README.md)

## [Messaging](../README.md)

## Messaging MongoDB

### Description

The `Skidbladnir.Messaging.MongoDB` module is a MongoDB-backed implementation of the message abstraction.
It has the same consumer registration and event processing behavior as the Redis implementation.

The implementation supports the same two work scenarios as Redis: Send / Receive and Pub / Sub.
Events are stored in a capped collection and delivered to subscribers through tailable cursors.
Commands are stored in a queue collection and deleted atomically, so each command is processed by only
one service instance. Failed or cancelled commands are requeued without re-encoding the payload.

MongoDB Server 4.4 or later is required. If the connection string does not specify a database,
`skidbladnir_messaging` is used.

### Install

```
Install-Package Skidbladnir.Messaging.MongoDB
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

Bus configuration in appsettings.json:

```json
{
  "MongoDbBus": {
    "ConnectionString": "mongodb://localhost:27017/testapp",
    "VirtualHost": "testapp"
  }
}
```

#### Via modular system

```c#
    .UseSkidbladnirModules<StartupModule>(configuration =>
    {
        configuration.Add(configuration.AppConfiguration.GetSection("MongoDbBus")
            .Get<MongoDbBusModuleConfiguration>());
    });
```

```c#
    public class StartupModule : RunnableModule
    {
        public override Type[] DependsModules => new[] {typeof(MongoDbBusModule)};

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
var mongo = builder.Configuration.GetRequiredSection("MongoDbBus")
    .Get<MongoDbBusModuleConfiguration>();

builder.Services.AddMongoDbBus(mongo)
    .AddConsumer<SampleConsumer>();

await builder.Build().RunAsync();
```

The host starts the event subscriptions and command processing automatically. When using an
`IServiceProvider` without a host, call `await provider.StartMongoDbBus()` after building it and
`await provider.StopMongoDbBus()` before disposing it. Do not combine direct registration with
`MongoDbBusModule` in the same application; see [Examples](../../../docs/Examples.md#messaging) and
the [migration guide](../../../docs/Migration-v2-to-v3.md#messaging).

### Integration tests

The integration tests start their own MongoDB container with Testcontainers, so Docker must be available
locally. They are marked with the `Integration` category and are excluded from automated runs by the
`Category!=Integration` filter. Tests create and drop their own unique databases. Run them locally from
the repository root:

```bash
dotnet test test/Skidbladnir.Messaging.MongoDB.Tests --filter "Category=Integration"
```
