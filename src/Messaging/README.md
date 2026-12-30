# [Skidbladnir Home](../../README.md)

## Messaging

### Description

Messaging allows you to transfer and coordinate work between various weakly connected components, just as well as the applications that consist of two or more services, for example, divided into a bunch of different services and grocers, distributed not only logically, but also geographically, that perform their specific task.

To support this case, a common tire is well suited for example based on Redis, RabbitMQ or Apache Kafka.

To simplify the work, interfaces are presented that allow you to switch from one implementation of the tire to another with minimal changes in the code.

What does abstraction provide:
* Single event handler interface
  * `ConsumeAsync` is the only method for processing events
* Message sender interface
  * `PublishEventAsync <TEvent>` - sending an event to the bus for all subscribers
  * `SendCommandAsync <TEvent>` - sending a command to a specific service (will be processed with only one copy)

### Use scenarios

There are three main bus use scenarios (Pub/Sub, Send/Receive, Request/Response). Abstraction supports only two of the three scenarios.

#### Supported scenarios

* `Pub / Sub` - all subscribers receive the published event.
* `Send / Receive` - a command is processed by only one host; within that host all registered consumers of the message type are invoked. Failed commands are re-queued, so handlers should be idempotent.

#### Unsupported scenarios

* `Request / Response` - the caller waits for a result from a single handler. This is not implemented in v3; see the [Request/Response assessment](../../docs/Request-Response.md) for requirements, design options and a complexity estimate.

### Registration

Every bus supports both direct DI registration and `Skidbladnir.Modules`:

```csharp
// Direct registration (host starts/stops the bus automatically)
builder.Services.AddRedisBus(configuration)
    .AddConsumer<SampleConsumer>();
```

```csharp
// Modular registration
public sealed class StartupModule : RunnableModule
{
    public override Type[] DependsModules => new[] { typeof(RedisBusModule) };
    public override void Configure(IServiceCollection services) =>
        services.ConfigureConsumers().AddConsumer<SampleConsumer>();
}
```

Do not register both paths for the same bus: the direct `Add...Bus` registers an `IHostedService`,
while the module path is started by `ModuleRunner`. Without a host, call `StartRedisBus` /
`StopRedisBus` (or the MongoDB/InMemory equivalents) manually.

See [Examples](../../docs/Examples.md#messaging) and the
[migration guide](../../docs/Migration-v2-to-v3.md#messaging) for v2 → v3 changes.

### Implementation

* [Messaging.Redis](Skidbladnir.Messaging.Redis/README.md) - Redis implementation of Pub/Sub and Send/Receive
* [Messaging.MongoDB](Skidbladnir.Messaging.MongoDB/README.md) - MongoDB implementation of Pub/Sub and Send/Receive
* [Messaging.InMemory](Skidbladnir.Messaging.InMemory/README.md) - In-process implementation for tests and single-process applications