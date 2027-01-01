# [Skidbladnir Home](../../../README.md)

## [Messaging](../README.md)

## Messaging MongoDB

### Description

The `Skidbladnir.Messaging.MongoDB` module is a MongoDB-backed implementation of the message abstraction.
It has the same consumer registration and event processing behavior as the Redis implementation.

The implementation supports Pub/Sub (events), Send/Receive (commands) and Request/Response.
Events are stored in a capped collection and delivered to subscribers through tailable cursors.
Commands are stored in a queue collection and deleted atomically, so each command is processed by only
one service instance. Failed or cancelled commands are requeued without re-encoding the payload.
Request/Response uses separate `messaging_requests` and `messaging_responses` collections with a
unique response `_id` (first response wins) and TTL cleanup. See the
[messaging overview](../README.md#delivery-models) and
[Request/Response details](../../../docs/Request-Response.md) for the comparison of the three
models.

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
    "VirtualHost": "testapp",
    "UseFullTypeNameRouting": false,
    "RequestPollInterval": "00:00:00.100",
    "RequestReplyTtl": "00:05:00",
    "RequestDocumentTtl": "1.00:00:00"
  }
}
```

`UseFullTypeNameRouting` defaults to `false` (route by short type name) and must be enabled on all
producers and consumers sharing a virtual host. `RequestPollInterval` defaults to 100 ms,
`RequestReplyTtl` to 5 minutes and `RequestDocumentTtl` to 24 hours.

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

### Request/Response

Register the single handler for a request type:

```csharp
public sealed class GetUserHandler : IRequestHandler<GetUserRequest, UserResponse>
{
    public Task<UserResponse> HandleAsync(GetUserRequest request, CancellationToken cancellationToken)
        => Task.FromResult(new UserResponse { Name = "Alice" });
}

builder.Services.AddMongoDbBus(configuration)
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
process. Requests and responses have separate collections, handler errors throw
`RequestFailedException`, and cancellation (including a timeout token created with `CancelAfter`)
throws `OperationCanceledException`. There is no separate timeout parameter on `SendRequestAsync`.
Use `ConfigureConsumers().AddRequestHandler<...>()` in the module path.

### Integration tests

The integration tests start their own MongoDB container with Testcontainers, so Docker must be available
locally. They are marked with the `Integration` category and are excluded from automated runs by the
`Category!=Integration` filter. Tests create and drop their own unique databases. Run them locally from
the repository root:

```bash
dotnet test test/Skidbladnir.Messaging.MongoDB.Tests --filter "Category=Integration"
```
