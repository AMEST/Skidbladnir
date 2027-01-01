# [Skidbladnir Home](../../../README.md)

## [Messaging](../README.md)

## Messaging InMemory

### Description

The `Skidbladnir.Messaging.InMemory` module is an in-process implementation of the message abstraction.
It has the same consumer registration and event processing behavior as the Redis implementation and is
intended for tests, local development and single-process applications.

The implementation supports Pub/Sub (events), Send/Receive (commands) and Request/Response.
Events are delivered to every registered consumer of the matching message type. Commands are processed
by a single service instance and are requeued if their consumer fails or is cancelled.
Request/Response completes the caller's pending `TaskCompletionSource` with the result of the single
handler for the request type and is suitable for tests and single-process applications. See the
[messaging overview](../README.md#delivery-models) and
[Request/Response details](../../../docs/Request-Response.md) for the comparison of the three
models.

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

### Request/Response

```csharp
public sealed class GetUserHandler : IRequestHandler<GetUserRequest, UserResponse>
{
    public Task<UserResponse> HandleAsync(GetUserRequest request, CancellationToken cancellationToken)
        => Task.FromResult(new UserResponse { Name = "Alice" });
}

builder.Services.AddInMemoryBus(configuration)
    .AddRequestHandler<GetUserRequest, UserResponse, GetUserHandler>();

using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
requestTimeout.CancelAfter(TimeSpan.FromSeconds(5));

var sender = provider.GetRequiredService<IRequestSender>();
var response = await sender.SendRequestAsync<GetUserRequest, UserResponse>(
    new GetUserRequest { UserId = 1 },
    virtualHost: "users",
    cancellationToken: requestTimeout.Token);
```

Only one handler per request type is allowed per process; handler errors throw
`RequestFailedException`, and cancellation (including a timeout token created with `CancelAfter`)
throws `OperationCanceledException`. There is no separate timeout parameter on `SendRequestAsync`.
Request handlers are separate from `IMessageConsumer<T>` and are not invoked by event/command
processing.

### Configuration

```json
{
  "InMemoryBus": {
    "VirtualHost": "testapp",
    "UseFullTypeNameRouting": false
  }
}
```

`UseFullTypeNameRouting` defaults to `false` (route by short type name). Enable it on every bus
instance that must exchange messages with types whose short names collide across namespaces.
