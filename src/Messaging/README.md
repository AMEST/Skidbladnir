# [Skidbladnir Home](../../README.md)

## Messaging

### Description

Messaging allows components and services to exchange messages through a common bus abstraction.
Skidbladnir provides three delivery models with different semantics. Choose the model by asking:
*who must process the message, and does the sender need an answer?*

### Delivery models

| Model | Sender API | Handler API | Who receives it | Result | When to use |
| --- | --- | --- | --- | --- | --- |
| **Pub/Sub** (event) | `IMessageSender.PublishEventAsync<TEvent>` | `IMessageConsumer<TEvent>.ConsumeAsync` | **Every** subscriber of the event type in the current virtual host | None; fire-and-forget, no retry | Facts that already happened: notifications, integration events, cache invalidation, fan-out |
| **Command** (Send/Receive) | `IMessageSender.SendCommandAsync<TCommand>` | `IMessageConsumer<TCommand>.ConsumeAsync` | One host claims the command from the target `virtualHost` queue; on that host **all local consumers** of the command type are invoked | None; failed/cancelled commands may be requeued, so handlers should be idempotent | Asynchronous work/jobs where the caller does not need a result |
| **Request/Response** | `IRequestSender.SendRequestAsync<TRequest,TResponse>` | `IRequestHandler<TRequest,TResponse>.HandleAsync` | **Exactly one request handler on one host**; the response is delivered **only to the requester that sent that request** | `TResponse`; cancellation throws `OperationCanceledException`, handler error throws `RequestFailedException` | Synchronous queries/operations that need a single handler and a result |

Selection guide:

- Need to notify many independent subscribers and do not need a result: **Pub/Sub**.
- Need background work for one service and do not need a result: **Command**.
- Need one handler and a result: **Request/Response**. Use a cancellation token with a deadline
  (`CancellationTokenSource.CancelAfter`) when you need a timeout. Do not use a command and fake a
  reply through events: requests get a dedicated queue, correlation id, reply mailbox and
  one-handler enforcement.

The XML documentation on `IMessageSender`, `IMessageConsumer`, `IRequestSender`, `IRequestHandler`
and `IMessageConsumerBuilder.AddRequestHandler` repeats the distinction at the API method level.

### Pub/Sub events

`PublishEventAsync` publishes to every subscriber of the event type in the current virtual host.
There is no acknowledgement, retry or response; if no subscriber is listening, the event is dropped.
Use the concrete event type name for routing.

### Send/Receive commands

`SendCommandAsync(command, virtualHost)` queues a command for a target virtual host. One host claims
it (Redis `ListLeftPop`, MongoDB `FindOneAndDelete`, InMemory channel), then all local consumers of
that command type are invoked. Failed or cancelled commands are requeued, which means duplicate
processing is possible; keep handlers idempotent.

### Request/Response

`SendRequestAsync<TRequest,TResponse>(request, virtualHost, cancellationToken)` assigns a unique
request id, sends to a separate `request` queue and waits for a response delivered only to that
requester. There is no separate timeout parameter: limit waiting with a cancellation token (for
example `CancellationTokenSource.CreateLinkedTokenSource` plus `CancelAfter`). Handlers are
registered separately from consumers:

```csharp
public sealed class GetUserHandler : IRequestHandler<GetUserRequest, UserResponse>
{
    public Task<UserResponse> HandleAsync(GetUserRequest request, CancellationToken cancellationToken)
        => Task.FromResult(new UserResponse { Name = "Alice" });
}

// direct registration
builder.Services.AddRedisBus(configuration)
    .AddRequestHandler<GetUserRequest, UserResponse, GetUserHandler>();

// or module registration: services.ConfigureConsumers().AddRequestHandler<...>()
```

```csharp
using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
requestTimeout.CancelAfter(TimeSpan.FromSeconds(5));

var response = await requestSender.SendRequestAsync<GetUserRequest, UserResponse>(
    new GetUserRequest { UserId = 1 },
    virtualHost: "users",
    cancellationToken: requestTimeout.Token);
```

Only one request handler per request type is allowed in a process; duplicate registration fails.
Handler exceptions are returned as `RequestFailedException`; cancellation of the token (including a
timeout token created with `CancelAfter`) throws `OperationCanceledException`. The bus has no
built-in timeout; waiting is controlled solely by `cancellationToken`. Handler registration does
not reuse `IMessageConsumer<T>`, so command/event loops never invoke request handlers. See
[Request/Response details](../../docs/Request-Response.md) for transport semantics and limitations.

### Registration

Every bus supports both direct DI registration and `Skidbladnir.Modules`:

```csharp
// Direct registration (host starts/stops the bus automatically)
builder.Services.AddRedisBus(configuration)
    .AddConsumer<SampleConsumer>()
    .AddRequestHandler<GetUserRequest, UserResponse, GetUserHandler>();
```

```csharp
// Modular registration
public sealed class StartupModule : RunnableModule
{
    public override Type[] DependsModules => new[] { typeof(RedisBusModule) };
    public override void Configure(IServiceCollection services) =>
        services.ConfigureConsumers()
            .AddConsumer<SampleConsumer>()
            .AddRequestHandler<GetUserRequest, UserResponse, GetUserHandler>();
}
```

Do not register both paths for the same bus: the direct `Add...Bus` registers an `IHostedService`,
while the module path is started by `ModuleRunner`. Without a host, call `StartRedisBus` /
`StopRedisBus` (or the MongoDB/InMemory equivalents) manually.

### Configuration, routing and diagnostics

All bus configurations expose `UseFullTypeNameRouting` (default `false`). By default messages are
routed by the short `Type.Name` to preserve v2/v3 compatibility. Enable full type names when
different namespaces can contain types with the same short name; enable it on every producer and
consumer sharing the same virtual host because it changes Redis keys, MongoDB routing fields and
InMemory queue names.

Request/Response timing can be tuned per transport without changing the API:

| Setting | Default | Transports | Purpose |
| --- | --- | --- | --- |
| `RequestPollInterval` | 100 ms | Redis, MongoDB | Poll interval for replies/requests |
| `RequestReplyTtl` | 5 minutes | Redis, MongoDB | Expiry of stored replies |
| `RequestDocumentTtl` | 24 hours | MongoDB | Expiry of unhandled request documents |

Request/Response emits OpenTelemetry-compatible diagnostics under the `Skidbladnir.Messaging`
source/meter name: activities `messaging.request.send` and `messaging.request.handle`, and counters
`skidbladnir.messaging.requests.sent`, `...completed`, `...failed`, `...cancelled` and `...handled`
with `messaging.transport`, `messaging.request_type` and (`handled` only) `messaging.outcome` tags.

### Implementation

* [Messaging.Redis](Skidbladnir.Messaging.Redis/README.md) - Redis implementation of Pub/Sub, Send/Receive and Request/Response
* [Messaging.MongoDB](Skidbladnir.Messaging.MongoDB/README.md) - MongoDB implementation of Pub/Sub, Send/Receive and Request/Response
* [Messaging.InMemory](Skidbladnir.Messaging.InMemory/README.md) - In-process implementation for tests and single-process applications

See [Examples](../../docs/Examples.md#messaging), [Request/Response details](../../docs/Request-Response.md)
and the [migration guide](../../docs/Migration-v2-to-v3.md#messaging).
