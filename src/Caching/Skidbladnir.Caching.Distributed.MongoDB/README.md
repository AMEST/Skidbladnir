# [Skidbladnir Home](../../../README.md)

## [Caching](../README.md)

## MongoDB distributed cache implementation

[![NuGet](https://img.shields.io/nuget/vpre/Skidbladnir.Caching.Distributed.MongoDB.svg?label=Skidbladnir.Caching.Distributed.MongoDB)](https://www.nuget.org/packages/Skidbladnir.Caching.Distributed.MongoDB/absoluteLatest/)
![GitHub release (latest by date)](https://img.shields.io/github/v/release/amest/Skidbladnir)
![GitHub](https://img.shields.io/github/license/amest/Skidbladnir)

### Description

This library implements a Microsoft distributed cache abstraction using MongoDB as a cache storage.

### Install

For use you needed install packages:

```
Install-Package Skidbladnir.Caching.Distributed.MongoDB
```

### Using

To use the distributed cache, register it directly with `AddMongoDistributedCache(string connectionString)` or `AddMongoDistributedCache(DistributedCacheMongoModuleConfiguration configuration)` on `IServiceCollection`, or use `DistributedCacheMongoModule` through `Skidbladnir.Modules`. Both paths are shown in [Examples](../../../docs/Examples.md#caching) and in the runnable [Caching sample](../../../samples/Caching/Skidbladnir.Caching.Sample/Program.cs).

##### Example add Distributed Cache in `Startup.cs`
```c#
public static void ConfigureServices(this IServiceCollection services)
{
    services.AddMongoDistributedCache("ConnectionString");
}
```

##### Example add Distributed Cache in module system `StartupModule.cs`

In `programm.cs` configure `Skidbladnir.Modules`:

```c#
private static IHostBuilder CreateHostBuilder(string[] args) =>
    Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder(args)
        .ConfigureWebHostDefaults(webBuilder =>
        {
            webBuilder.UseStartup<Startup>();
        })
        .UseSkidbladnirModules<StartupModule>(configuration =>
        {
            var distributedCacheConfig = configuration.AppConfiguration.GetSection("ConnectionStrings:Mongo").Get<DistributedCacheMongoModuleConfiguration>();
            configuration.Add(distributedCacheConfig);
        });
```

And enable module `DistributedCacheMongoModule` inside `StartupModule.cs`:

```c#
public class StartupModule : Module
{
    public override Type[] DependsModules => new []{ typeof(DistributedCacheMongoModule) };

}
```

### Expiration and upgrades

Include the database name in the MongoDB connection string. The cache uses the `DistributedCache` collection.
Entries with no expiration options persist until removed or replaced. `Get` and `Refresh`
extend a sliding lifetime up to the absolute deadline, when one is configured.

The cache creates a sparse TTL index on `ExpiresAtUtc` on first use. The MongoDB account
needs permission to create that index. If you provision indexes separately, create it with
`db.DistributedCache.createIndex({ ExpiresAtUtc: 1 }, { expireAfterSeconds: 0, sparse: true })`
and set `CreateExpirationIndex = false`. The cache filters expired records during reads
while MongoDB removes them in the background.

Upgrade all instances sharing the collection together because earlier versions cannot read
the new document format. The first access checks each old entry using its original expiration
rules. An active entry then uses the new sliding expiration rules, with the original absolute
deadline as its limit. Old entries written without expiration options remain expired.

After stopping all instances that write the old format, run this backfill once for each cache
database so that MongoDB can also expire legacy records that are never read.

```csharp
await MongoDistributedCacheMigration.BackfillLegacyExpirationAsync(
    new DistributedCacheMongoModuleConfiguration { ConnectionString = connectionString });
```

The backfill adds deadlines in batches and can be retried. It preserves the original
expiration rules until each entry is read and leaves new entries alone. Set
`CreateExpirationIndex = false` in the configuration if the TTL index is managed externally.
See the [migration guide](../../../docs/Migration-v2-to-v3.md#caching) for the full v2 → v3
upgrade checklist.

### Integration tests

With Docker running, use `dotnet test Skidbladnir.slnx` to run the integration tests locally.
Testcontainers starts a shared MongoDB container, and each test uses its own database.
CI excludes tests labeled `Category=Integration` with `--filter "Category!=Integration"`.
