# [Skidbladnir Home](../../../README.md)

## [Locking](../README.md)

## Locking MongoDB

### Description

Distributed locking implementation using MongoDB documents with an expiring lease.
Lock documents are stored in a collection; the default database is taken from the connection string
(`skidbladnir_locking` when it is omitted). Active locks are renewed automatically while the
`LockObject` is alive.

### Install

```
Install-Package Skidbladnir.Locking.MongoDB
```

### Using

```csharp
services.AddMongoDbLock("mongodb://localhost:27017/app");
```

or with configuration:

```csharp
services.AddMongoDbLock(new MongoDbLockModuleConfiguration
{
    ConnectionString = "mongodb://localhost:27017/app",
    CollectionName = "locks",
    DefaultTimeout = TimeSpan.FromSeconds(30),
    LockExpiry = TimeSpan.FromSeconds(30),
    RetryDelay = TimeSpan.FromMilliseconds(100)
});
```

Registration registers both `IDistributedLockService` (`MongoDbDistributedLockService`) and the
universal `ILockService`:

```csharp
var locks = provider.GetRequiredService<ILockService>();
await using var @lock = await locks.AcquireLockAsync("resource", LockScope.Distributed, TimeSpan.FromSeconds(10));
```

Or inject `IDistributedLockService` directly:

```csharp
await using var @lock = await distributedLocks.AcquireLockAsync("resource");
```

The default wait timeout is 30 seconds and can be configured with `DefaultTimeout`. All acquisition
methods accept a `CancellationToken`; use `TryAcquireLockAsync` to get `null` on timeout instead of
`AcquireLockException`. See [Examples](../../../docs/Examples.md#locking) and the
[migration guide](../../../docs/Migration-v2-to-v3.md#locking).

Lock documents contain an `_id` equal to the lock key and an absolute UTC expiry. The MongoDB
client is created lazily by the service. You may add a TTL index on `ExpiresAtUtc` to remove
abandoned documents faster, but it is not required because expired locks are overwritten on the
next acquisition.

#### Via Skidbladnir.Modules

```csharp
public class StartupModule : Module
{
    public override Type[] DependsModules => new[] { typeof(MongoDbLockModule) };
}
```

Register `MongoDbLockModuleConfiguration` in `UseSkidbladnirModules`:

```csharp
.UseSkidbladnirModules<StartupModule>(modules =>
{
    modules.Add(configuration.GetSection("MongoDbLock").Get<MongoDbLockModuleConfiguration>());
});
```

### Integration tests

With Docker running, run the MongoDB lock integration tests from the repository root:

```bash
dotnet test test/Skidbladnir.Locking.MongoDB.Tests --filter "Category=Integration"
```

Integration tests start their own MongoDB container with Testcontainers and are excluded from automated
runs by the `Category!=Integration` filter.
