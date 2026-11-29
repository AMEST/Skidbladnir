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
Install-Package Skidbladnir.Modules
Install-Package Skidbladnir.Caching.Distributed.MongoDB
```

### Using

To use the distributed cache, you need execute extension method `AddMongoDistributedCache(string connectionString)` or `AddMongoDistributedCache(DistributedCacheMongoModuleConfiguration configuration)` on `IServiceCollection`:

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
the new document format. Existing records with expiration options are converted on first access.
Legacy records that are never accessed lack the TTL field and can be cleared separately if needed.

### Integration tests

Set `SKIDBLADNIR_TEST_MONGODB` to a connection string for a test MongoDB instance and
run `dotnet test Skidbladnir.sln`. The tests create and drop their own databases.
