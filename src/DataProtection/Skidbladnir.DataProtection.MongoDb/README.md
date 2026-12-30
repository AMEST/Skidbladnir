# [Skidbladnir Home](../../../README.md)

## [DataProtection](../README.md)

## MongoDB data protection implementation

[![NuGet](https://img.shields.io/nuget/vpre/Skidbladnir.DataProtection.MongoDb.svg?label=Skidbladnir.DataProtection.MongoDb)](https://www.nuget.org/packages/Skidbladnir.DataProtection.MongoDb/absoluteLatest/)
![GitHub release (latest by date)](https://img.shields.io/github/v/release/amest/Skidbladnir)
![GitHub](https://img.shields.io/github/license/amest/Skidbladnir)

### Description

This library implements a Microsoft DataProtection abstraction using MongoDB as a data protection store.

### Install

For use you needed install packages:

```
Install-Package Skidbladnir.DataProtection.MongoDb
```

### Using

To use the data protection, you need enable data protection using extension method `PersistKeysToMongoDb(string connectionString, string collectionName = null)` on `IDataProtectionBuilder` or `AddDataProtectionMongoDb(string connectionString, string collectionName = null)` on `IServiceCollection`. Both direct DI and module registration, plus a runnable sample, are linked from [Examples](../../../docs/Examples.md#data-protection); the [DataProtection sample](../../../samples/DataProtection/Skidbladnir.DataProtection.Sample/Program.cs) can be run with `dotnet run --project samples/DataProtection/Skidbladnir.DataProtection.Sample`.

##### Enable Data Protection MongoDb in `Startup.cs`

`PersistKeysToMongoDb`:

```c#
public void ConfigureServices(this IServiceCollection services)
{
    services.AddDataProtection()
        .PersistKeysToMongoDb("ConnectionString");
}
```

`IServiceCollection`:

```c#
public void ConfigureServices(this IServiceCollection services)
{
    services.AddDataProtectionMongoDb("ConnectionString");
}
```

If the application already has an `IMongoDatabase`, pass it to the provider to reuse its client:

```csharp
services.AddDataProtection()
    .PersistKeysToMongoDb(database, "data_protection_keys");
```

The application owns the supplied client. When you pass a connection string, the service provider owns the client and creates it on the first key read or write.

The default collection is `dataProtection`. New documents use an ObjectId for `_id` and follow the BSON conventions in effect when the application first registers the Data Protection provider, as in v3. The repository also reads existing key and revocation documents with XML in `Key` or `key`. See the [migration guide](../../../docs/Migration-v2-to-v3.md#data-protection) for v2 → v3 upgrade and rollback notes.

##### Register through Skidbladnir.Modules

Include `DataProtectionMongoModule` in your startup module's `DependsModules` and add a `DataProtectionMongoModuleConfiguration` when configuring the host.

```csharp
hostBuilder.UseSkidbladnirModules<StartupModule>(modules =>
    modules.Add(new DataProtectionMongoModuleConfiguration
    {
        ConnectionString = connectionString
    }));
```

## Integration tests

With Docker running, run the MongoDB integration tests from the repository root.

```sh
dotnet test test/Skidbladnir.DataProtection.MongoDb.IntegrationTests --filter "Category=Integration"
```

These tests start MongoDB through Testcontainers and skip when `CI=true`. Use `--filter "Category!=Integration"` to exclude them from a local solution test run.
