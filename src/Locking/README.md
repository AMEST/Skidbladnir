# [Skidbladnir Home](../../README.md)

## Locking

### Description

The Locking packages provide a common abstraction for process-local and distributed locks.

`ILockService` is the universal entry point. It accepts `LockScope.InMemory` or `LockScope.Distributed`
and forwards the call to the registered `IInMemoryLockService` or `IDistributedLockService` implementation.
The default implementation is `DefaultLockService`.

### Implementations

- [Locking.Abstractions](Skidbladnir.Locking.Abstractions/README.md) - Interfaces, models, `DefaultLockService` and `InMemoryLockService`
- [Locking.Redis](Skidbladnir.Locking.Redis/README.md) - Distributed locking using Redis and RedLock
- [Locking.MongoDB](Skidbladnir.Locking.MongoDB/README.md) - Distributed locking using MongoDB

### Basic usage

```csharp
using Skidbladnir.Locking.Abstractions;

services.AddInMemoryLockService();
services.AddRedisLock("localhost:6379");

ILockService locks = provider.GetRequiredService<ILockService>();

await using var localLock = await locks.AcquireLockAsync("local-resource", LockScope.InMemory);
await using var distributedLock = await locks.AcquireLockAsync("shared-resource", LockScope.Distributed,
    TimeSpan.FromSeconds(10));

// Returns null instead of throwing when the timeout expires.
var optionalLock = await locks.TryAcquireLockAsync("shared-resource", LockScope.Distributed,
    TimeSpan.FromMilliseconds(100));
```

All acquisition methods accept a `CancellationToken`. See [Examples](../../docs/Examples.md#locking)
for direct DI and `Skidbladnir.Modules` registration side by side, and run the
[Locking sample](../../samples/Locking/Skidbladnir.Locking.Sample/Program.cs). The
[migration guide](../../docs/Migration-v2-to-v3.md#locking) covers v2 → v3 changes.

### Registration paths

- Direct: `AddInMemoryLockService`, `AddRedisLock`, `AddMongoDbLock`
- Modules: `RedisLockModule`, `MongoDbLockModule` with their configuration classes
