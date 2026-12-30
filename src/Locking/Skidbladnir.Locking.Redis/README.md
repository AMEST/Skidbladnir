# [Skidbladnir Home](../../../README.md)

## [Locking](../README.md)

## Locking Redis

### Description

Distributed locking implementation using Redis and the RedLock algorithm (`RedLock.net`).
Acquired locks are extended automatically while the `LockObject` is alive.

### Install

```
Install-Package Skidbladnir.Locking.Redis
```

### Using

```csharp
services.AddRedisLock("localhost:6379");
```

or with configuration:

```csharp
services.AddRedisLock(new RedisLockModuleConfiguration
{
    ConnectionString = "localhost:6379",
    LockExpiry = TimeSpan.FromSeconds(30),
    RetryTime = TimeSpan.FromMilliseconds(100),
    Database = 0,
    KeyFormat = "redlock:{0}"
});
```

The connection is opened on first lock acquisition. Registration registers both
`IDistributedLockService` (`RedisDistributedLockService`) and the universal `ILockService`:

```csharp
var locks = provider.GetRequiredService<ILockService>();
await using var @lock = await locks.AcquireLockAsync("resource", LockScope.Distributed, TimeSpan.FromSeconds(10));
```

Or inject `IDistributedLockService` directly:

```csharp
await using var @lock = await distributedLocks.AcquireLockAsync("resource");
```

The default wait timeout is 30 seconds.

#### Via Skidbladnir.Modules

```csharp
public class StartupModule : Module
{
    public override Type[] DependsModules => new[] { typeof(RedisLockModule) };
}
```

Register `RedisLockModuleConfiguration` in `UseSkidbladnirModules`:

```csharp
.UseSkidbladnirModules<StartupModule>(modules =>
{
    modules.Add(configuration.GetSection("RedisLock").Get<RedisLockModuleConfiguration>());
});
```

### Integration tests

With Docker running, run the Redis lock integration tests from the repository root:

```bash
dotnet test test/Skidbladnir.Locking.Redis.Tests --filter "Category=Integration"
```

Integration tests start their own Redis container with Testcontainers and are excluded from automated
runs by the `Category!=Integration` filter.
