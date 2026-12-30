# [Skidbladnir Home](../../../README.md)

## [Locking](../README.md)

## Locking Abstractions

### Description

Base contracts, models and the default implementations:

- `ILockService` - universal lock service selecting a scope with `LockScope`
- `IInMemoryLockService` - process-local lock service
- `IDistributedLockService` - lock service shared between processes
- `DefaultLockService` - forwards calls to the registered `IInMemoryLockService` or `IDistributedLockService`
- `InMemoryLockService` - `IInMemoryLockService` implementation based on semaphores with periodic cleanup
- `LockObject` - acquired lock, released by `Dispose`, `DisposeAsync` or `Release`
- `LockScope` - `InMemory` or `Distributed`
- `AcquireLockException` - thrown when the lock cannot be acquired within the timeout

### Install

```
Install-Package Skidbladnir.Locking.Abstractions
```

### Using

Register the in-memory lock service:

```csharp
using Skidbladnir.Locking.Abstractions;

services.AddInMemoryLockService();
```

Register a distributed implementation from another package, for example:

```csharp
services.AddRedisLock("localhost:6379");
```

Both registrations register `DefaultLockService` as `ILockService`. You can resolve `ILockService`
and choose a scope per call:

```csharp
public class MyService
{
    private readonly ILockService _lockService;

    public MyService(ILockService lockService)
    {
        _lockService = lockService;
    }

    public async Task DoWorkAsync()
    {
        await using var local = await _lockService.AcquireLockAsync("resource", LockScope.InMemory);
        await using var distributed = await _lockService.AcquireLockAsync(
            "resource", LockScope.Distributed, TimeSpan.FromSeconds(10));
    }
}
```

The default acquisition timeout is 30 seconds and can be configured per implementation. Acquisition
methods accept a `CancellationToken`, and `TryAcquireLockAsync` returns `null` when the timeout expires
instead of throwing `AcquireLockException`. If the implementation for the requested scope is not
registered, `DefaultLockService` throws `InvalidOperationException`.
