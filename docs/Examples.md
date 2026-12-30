# Examples

This page shows both ways to connect Skidbladnir 3 components:

- **Direct DI** — the recommended approach for new applications; register services directly on
  `IServiceCollection`.
- **Skidbladnir.Modules** — for applications that already use the modular system; module classes
  register the same services and own their lifecycle through `ModuleRunner`.

Storage and Repository are always registered directly; they do not have module wrappers.

Runnable sample projects are available under [`samples/`](../samples):

- [`samples/Locking/Skidbladnir.Locking.Sample`](../samples/Locking/Skidbladnir.Locking.Sample/Program.cs)
- [`samples/Caching/Skidbladnir.Caching.Sample`](../samples/Caching/Skidbladnir.Caching.Sample/Program.cs)
- [`samples/DataProtection/Skidbladnir.DataProtection.Sample`](../samples/DataProtection/Skidbladnir.DataProtection.Sample/Program.cs)

## Locking

### Direct registration

```csharp
using Skidbladnir.Locking.Abstractions;
using Skidbladnir.Locking.MongoDB;
using Skidbladnir.Locking.Redis;

// In-memory locks (process-local).
services.AddInMemoryLockService(defaultTimeout: TimeSpan.FromSeconds(10));

// Optional distributed implementations.
services.AddRedisLock(new RedisLockModuleConfiguration
{
    ConnectionString = "localhost:6379",
    LockExpiry = TimeSpan.FromSeconds(30),
    RetryTime = TimeSpan.FromMilliseconds(100),
    DefaultTimeout = TimeSpan.FromSeconds(30)
});

services.AddMongoDbLock(new MongoDbLockModuleConfiguration
{
    ConnectionString = "mongodb://localhost:27017/app",
    CollectionName = "locks",
    LockExpiry = TimeSpan.FromSeconds(30),
    RetryDelay = TimeSpan.FromMilliseconds(100),
    DefaultTimeout = TimeSpan.FromSeconds(30)
});
```

Using the universal service:

```csharp
ILockService locks = provider.GetRequiredService<ILockService>();

using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
await using (var held = await locks.AcquireLockAsync(
    "resource", LockScope.Distributed, timeout: TimeSpan.FromSeconds(5), cancellationToken: cts.Token))
{
    // Critical section. Disposing held releases the lock.
}

var optional = await locks.TryAcquireLockAsync(
    "resource", LockScope.InMemory, timeout: TimeSpan.FromMilliseconds(100));
if (optional is not null)
{
    await using (optional)
    {
        // Acquired without exception.
    }
}
```

### Via Skidbladnir.Modules

```csharp
public sealed class StartupModule : Module
{
    public override Type[] DependsModules => new[]
    {
        typeof(RedisLockModule),
        typeof(MongoDbLockModule)
    };
}

Host.CreateDefaultBuilder(args)
    .UseSkidbladnirModules<StartupModule>(modules =>
    {
        modules.Add(configuration.GetSection("RedisLock").Get<RedisLockModuleConfiguration>());
        modules.Add(configuration.GetSection("MongoDbLock").Get<MongoDbLockModuleConfiguration>());
    });
```

In-memory locking has no package-specific module; call `services.AddInMemoryLockService()` from
your module's `Configure` method if you use modules.

## Caching

### Direct registration

```csharp
using Microsoft.Extensions.Caching.Distributed;
using Skidbladnir.Caching.Distributed.MongoDB;

services.AddMongoDistributedCache(new DistributedCacheMongoModuleConfiguration
{
    ConnectionString = "mongodb://localhost:27017/app",
    CreateExpirationIndex = true
});

IDistributedCache cache = provider.GetRequiredService<IDistributedCache>();
await cache.SetStringAsync("key", "value", new DistributedCacheEntryOptions
{
    SlidingExpiration = TimeSpan.FromMinutes(5)
});
var value = await cache.GetStringAsync("key");
```

### Via Skidbladnir.Modules

```csharp
public sealed class StartupModule : Module
{
    public override Type[] DependsModules => new[] { typeof(DistributedCacheMongoModule) };
}

Host.CreateDefaultBuilder(args)
    .UseSkidbladnirModules<StartupModule>(modules =>
    {
        modules.Add(configuration.GetSection("MongoCache")
            .Get<DistributedCacheMongoModuleConfiguration>());
    });
```

The connection string must include the database name. The cache creates a sparse TTL index on
`ExpiresAtUtc` on first use; set `CreateExpirationIndex = false` if you provision indexes
separately. See the [Caching README](../src/Caching/Skidbladnir.Caching.Distributed.MongoDB/README.md)
for the v2-to-v3 cache format migration and backfill command.

## Data Protection

### Direct registration

```csharp
using Microsoft.AspNetCore.DataProtection;
using Skidbladnir.DataProtection.MongoDb;

// Reuse an application-owned IMongoDatabase.
services.AddDataProtection()
    .PersistKeysToMongoDb(database, "dataProtection");

// Or let Skidbladnir create/manage its own client from a connection string:
services.AddDataProtectionMongoDb(new DataProtectionMongoModuleConfiguration
{
    ConnectionString = "mongodb://localhost:27017/app",
    CollectionName = "dataProtection"
});

IDataProtectionProvider provider = app.Services.GetRequiredService<IDataProtectionProvider>();
var protector = provider.CreateProtector("MyApp.Cookies");
var protectedValue = protector.Protect("secret");
var original = protector.Unprotect(protectedValue);
```

### Via Skidbladnir.Modules

```csharp
public sealed class StartupModule : Module
{
    public override Type[] DependsModules => new[] { typeof(DataProtectionMongoModule) };
}

Host.CreateDefaultBuilder(args)
    .UseSkidbladnirModules<StartupModule>(modules =>
    {
        modules.Add(new DataProtectionMongoModuleConfiguration
        {
            ConnectionString = "mongodb://localhost:27017/app",
            CollectionName = "dataProtection"
        });
    });
```

See [Migrating from v2 to v3](Migration-v2-to-v3.md#data-protection) for key compatibility notes.

## Messaging

### Direct registration

```csharp
var builder = Host.CreateApplicationBuilder(args);
var redis = builder.Configuration.GetRequiredSection("RedisBus")
    .Get<RedisBusModuleConfiguration>();

builder.Services.AddRedisBus(redis)
    .AddConsumer<SampleConsumer>();

await builder.Build().RunAsync();
```

`AddRedisBus`, `AddMongoDbBus` and `AddInMemoryBus` register an `IHostedService`, so the host
starts/stops the bus automatically. For a plain `IServiceProvider`, call `StartRedisBus()` /
`StopRedisBus()` (or the corresponding methods for MongoDB/InMemory).

### Via Skidbladnir.Modules

```csharp
public sealed class StartupModule : RunnableModule
{
    public override Type[] DependsModules => new[] { typeof(RedisBusModule) };

    public override void Configure(IServiceCollection services)
    {
        services.ConfigureConsumers()
            .AddConsumer<SampleConsumer>();
    }
}
```

Do not combine direct `Add...Bus` with its module in the same application: the bus would be
started twice. The package READMEs have full configuration and integration test instructions:
[Messaging.Redis](../src/Messaging/Skidbladnir.Messaging.Redis/README.md),
[Messaging.MongoDB](../src/Messaging/Skidbladnir.Messaging.MongoDB/README.md) and
[Messaging.InMemory](../src/Messaging/Skidbladnir.Messaging.InMemory/README.md).
