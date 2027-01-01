# Request / Response

Request/Response is implemented in Skidbladnir 3 as an additive messaging model next to Pub/Sub and
Send/Receive commands. Existing events and commands are unchanged.

## Three messaging models

| Model | Delivery | Result | Failure behavior | Best for |
| --- | --- | --- | --- | --- |
| **Pub/Sub** `PublishEventAsync` | One-to-many broadcast to every subscriber of the event type in the current virtual host | None | Logged; event is not retried and is dropped if there are no subscribers | Notifications, integration events, cache invalidation, fan-out |
| **Command** `SendCommandAsync` | One host claims the command from the target `virtualHost` queue; all local consumers of the type on that host run (`Task.WhenAll`) | None | Failed/cancelled commands can be requeued, so handling may happen more than once; handlers must be idempotent | Background/asynchronous work where the caller does not need an answer |
| **Request/Response** `SendRequestAsync` | One request handler on one host runs; the response is delivered only to the requester via a unique correlation/reply id | `TResponse` | Handler exception becomes `RequestFailedException`; cancellation (including a caller-created timeout token) throws `OperationCanceledException` | Synchronous queries/operations that need one handler and a result |

Use **Pub/Sub** for facts that already happened and may interest many components. Use **Command** for
fire-and-forget work that should be executed by one service. Use **Request/Response** when the
caller needs a value or confirmed outcome; it is not a replacement for events or long-running
background jobs.

## API

```csharp
public interface IRequestHandler<in TRequest, TResponse>
    where TRequest : class
{
    Task<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken);
}

public interface IRequestSender
{
    Task<TResponse> SendRequestAsync<TRequest, TResponse>(
        TRequest request,
        string virtualHost,
        CancellationToken cancellationToken = default)
        where TRequest : class;
}
```

Register the single handler for a request type on the bus builder:

```csharp
builder.Services.AddRedisBus(configuration)
    .AddRequestHandler<GetUserRequest, UserResponse, GetUserHandler>();
```

Request handlers are deliberately **not** registered as `IMessageConsumer<T>`, so event/command
processing never invokes them. A request type may have only one handler per process; duplicate
registration throws `InvalidOperationException` (at registration time for the same builder and at
bus start for separate registrations). Handlers are registered on the module path with the same
`ConfigureConsumers().AddRequestHandler<...>()` call.

Send a request. There is no separate timeout parameter; limit waiting with a cancellation token:

```csharp
using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
requestTimeout.CancelAfter(TimeSpan.FromSeconds(5));

var response = await requestSender.SendRequestAsync<GetUserRequest, UserResponse>(
    new GetUserRequest { UserId = id },
    virtualHost: "users",
    cancellationToken: requestTimeout.Token);
```

The bus does not impose its own timeout. Waiting ends on response, `cancellationToken` cancellation
(including a caller-created timeout token), or a remote error response. This matches standard .NET
cancellation semantics and lets callers compose timeout, request cancellation and application
shutdown into one token.

## Semantics and per-transport implementation

- **Correlation and reply routing:** each request gets a unique `requestId` and reply address. The
  response carries the same id and is delivered only to the waiting requester. A unique reply key or
  document id means only the first response for a request id is accepted.
- **Type routing:** by default routes use the short `Type.Name` for backward compatibility. Set
  `UseFullTypeNameRouting = true` on all hosts sharing a virtual host to route by `Type.FullName`
  and avoid collisions between same-named types in different namespaces.
- **Single host:** Redis uses a `request` queue per `virtualHost + request type`
  (`messaging:{vh}:request:{type}.queue`) with `ListLeftPop`; MongoDB claims one document from
  `messaging_requests` with `FindOneAndDelete`; InMemory uses an in-process queue per request type.
- **Single handler:** each bus groups request consumers by request type and verifies there is only
  one handler; it does not use the command path's `Task.WhenAll` over multiple local consumers.
- **Redis reply:** responder writes the first response to
  `messaging:{vh}:reply:{requestId}` with `StringSet(..., When.NotExists)` and a TTL
  (`RequestReplyTtl`, default 5 minutes); the requester polls the key at `RequestPollInterval`
  (default 100 ms), deletes it after reading, and on cancellation deletes the reply key and removes
  its still-queued request from the request list.
- **MongoDB reply:** responder inserts a document into `messaging_responses` whose `_id` is the
  request id, so duplicate responses are ignored; a TTL index expires abandoned replies using
  `RequestReplyTtl` (default 5 minutes). Requests are stored in `messaging_requests` with a TTL
  index using `RequestDocumentTtl` (default 24 hours). Polling uses `RequestPollInterval`
  (default 100 ms).
- **InMemory:** pending requests are a `ConcurrentDictionary<requestId, TaskCompletionSource>` in
  the bus; cancellation removes the pending entry and its still-queued request, disposing the bus
  fails still-pending requests with `ObjectDisposedException`, and late responses are ignored.
- **Stopping:** if a host stops while handling a request, the request is requeued for the next
  start (when possible) so a requester can still receive a response if it has not cancelled.
- **Errors:** a handler exception is serialized as an error response with the remote exception type
  and message; the requester throws `RequestFailedException`. Cancellation of the caller's token
  throws `OperationCanceledException`.
- **Observability:** all transports emit OpenTelemetry-compatible activities
  (`messaging.request.send`, `messaging.request.handle`) and request counters on the
  `Skidbladnir.Messaging` source/meter with transport, request type and outcome tags.

## Reliability notes / limitations

- Redis uses a list pop and MongoDB uses `FindOneAndDelete` before the handler runs. If a host
  crashes after claiming a request and before completing/requeuing it, the request is lost and the
  caller is eventually cancelled. If the handler fails, an error response is returned rather than
  retrying the handler (this avoids accidental duplicate execution). For stronger durability,
  migrate request claiming to Redis Streams consumer groups with `XACK` and MongoDB lease/claim
  documents with expiry and recovery.
- A requester can cancel while a handler is still running; the late response is ignored by the
  requester and cleaned up by TTL/in-memory removal. Exactly-once execution across arbitrary crash
  scenarios is not guaranteed by any of these transports; request/response guarantees at-most-one
  accepted reply per `requestId` and best-effort single-host delivery.
- Multiple different buses in one application are still not a supported composition pattern; use
  one configured bus per application/service.

## Tests

InMemory request/response behavior is covered by unit tests (round-trip, direct and module
registration, timeout-token cancellation, cancellation and queue cleanup, failure, concurrent
correlation, duplicate handler rejection, stop/restart requeue, disposal of pending requests,
full-type-name routing and diagnostics). Redis and MongoDB have Testcontainers integration tests
marked `Category=Integration` covering request/response across a handler host and a separate
requester host, concurrent correlation, handler failure and stop/restart requeue. Duplicate
handler rejection on start and configuration validation are covered by unit tests for all
transports.
