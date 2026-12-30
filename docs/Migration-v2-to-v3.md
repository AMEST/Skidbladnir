# Migrating from Skidbladnir 2 to Skidbladnir 3

Skidbladnir 3 is a breaking release focused on .NET 10, direct DI registration without the modular
system, MongoDB driver 3 and new production building blocks: locking, additional message buses and
expanded tests. This guide covers the required changes and the recommended upgrade order.

- [Requirements](#requirements)
- [Package and runtime changes](#package-and-runtime-changes)
- [Step-by-step upgrade](#step-by-step-upgrade)
- [Direct DI or Skidbladnir.Modules](#direct-di-or-skidbladnirmodules)
- [What changed per package](#what-changed-per-package)
  - [Modules](#modules)
  - [Locking](#locking)
  - [Messaging](#messaging)
  - [Caching](#caching)
  - [Data Protection](#data-protection)
  - [Repository](#repository)
  - [Storage](#storage)
  - [Utility.Common](#utilitycommon)
- [Upgrade checklist](#upgrade-checklist)

## Requirements

- **.NET 10 SDK/runtime** — all v3 projects target `net10.0`. Skidbladnir 2 targeted `net8.0`.
- **MongoDB Server 4.4 or later** — required by all MongoDB-backed packages (Repository, GridFS
  storage, Caching, Data Protection, Locking.MongoDB and Messaging.MongoDB).
- Review the updated **MongoDB.Driver 3** and **AWS SDK for .NET 4** release notes for your own code
  that uses these clients directly; the Skidbladnir packages are built against those major versions.

## Package and runtime changes

| Area | Skidbladnir 2 | Skidbladnir 3 |
| --- | --- | --- |
| Target framework | `net8.0` | `net10.0` |
| Microsoft.Extensions.* | 8.x | 10.0.15 |
| MongoDB.Driver | 2.30.0 | 3.14.1 |
| Entity Framework Core | 8.0.15 | 10.0.15 |
| ASP.NET Core Data Protection | 8.x | 10.0.15 |
| AWS SDK for .NET | 3.7.x | 4.x |
| StackExchange.Redis | 2.2.88 | 3.4.35 |
| WebDav.Client | 2.8.0 | 2.9.0 |
| Cronos | 0.7.0 | 0.13.0 |

New packages in v3:

- `Skidbladnir.Locking.Abstractions`
- `Skidbladnir.Locking.Redis`
- `Skidbladnir.Locking.MongoDB`
- `Skidbladnir.Messaging.MongoDB`
- `Skidbladnir.Messaging.InMemory`

The old `src/Jobs` and `src/Client` projects are not part of the v3 solution or packages.

## Step-by-step upgrade

1. Install .NET 10 SDK and update every `TargetFramework` in your solution to `net10.0`.
2. Update all Skidbladnir package references to the v3 version. If you use NuGet, update the
   `Skidbladnir.Modules` dependency only where you actually use modules; all application libraries
   now have direct `IServiceCollection` registration.
3. Update MongoDB clients and server to MongoDB 4.4+. Upgrade all application instances that share
   the same MongoDB cache/database together where noted below.
4. Update calls affected by the breaking API changes in the sections below.
5. Run your unit tests, then integration tests against MongoDB/Redis. For the repository itself,
   use `Category!=Integration` for unit-only runs and `Category=Integration` with Docker for
   Testcontainers integration tests.
6. For distributed cache users, run the legacy cache expiration backfill **after** stopping all
   instances that still write v2 cache documents.

## Direct DI or Skidbladnir.Modules

In v2 most integrations were only available through `Skidbladnir.Modules`. In v3 direct
registration on `IServiceCollection` is the primary path, while the module classes remain available
for existing modular applications.

| Component | Direct registration | Module registration |
| --- | --- | --- |
| Locking (in-memory) | `services.AddInMemoryLockService()` | no package module; call from your `Module.Configure` if needed |
| Locking.Redis | `services.AddRedisLock(...)` | `RedisLockModule` + `RedisLockModuleConfiguration` |
| Locking.MongoDB | `services.AddMongoDbLock(...)` | `MongoDbLockModule` + `MongoDbLockModuleConfiguration` |
| Caching.MongoDB | `services.AddMongoDistributedCache(...)` | `DistributedCacheMongoModule` + `DistributedCacheMongoModuleConfiguration` |
| DataProtection.MongoDb | `services.AddDataProtection().PersistKeysToMongoDb(...)` or `services.AddDataProtectionMongoDb(...)` | `DataProtectionMongoModule` + `DataProtectionMongoModuleConfiguration` |
| Messaging.Redis | `services.AddRedisBus(config).AddConsumer<T>()` | `RedisBusModule` + `ConfigureConsumers()` |
| Messaging.MongoDB | `services.AddMongoDbBus(config).AddConsumer<T>()` | `MongoDbBusModule` + `ConfigureConsumers()` |
| Messaging.InMemory | `services.AddInMemoryBus(config).AddConsumer<T>()` | `InMemoryBusModule` + `ConfigureConsumers()` |
| Storage / Repository | direct extensions only | not module-based |

### Important lifecycle rule for message buses

With direct registration, `AddRedisBus`, `AddMongoDbBus` and `AddInMemoryBus` register an
`IHostedService`, so a generic host starts and stops the bus automatically. The module path starts
the same hosted service through `ModuleRunner`. **Do not register both paths for the same bus**,
otherwise the bus will be started twice. Choose either direct registration or the module.

When using an `IServiceProvider` without a host, call the corresponding `Start...Bus()` extension
after building the provider (`StartRedisBus`, `StartMongoDbBus`, `StartInMemoryBus`) and
`Stop...Bus()` before disposing it.

### Modules dependency order

Modules are now resolved in dependency-first (topological) order and stopped in reverse order.
Cyclic module dependencies throw `ModuleInitializeException`. `ScheduledModule` supports both
5-field and 6-field (with seconds) cron expressions, logs failures instead of silently stopping
the schedule and can be restarted after stopping. `BackgroundModule` logs unhandled exceptions,
supports restart and stops cleanly.

## What changed per package

### Modules

- Dependency graph is traversed depth-first, dependencies are instantiated and started before the
  modules that depend on them; stopping is reversed.
- Cycles are detected and reported with `ModuleInitializeException`.
- `ModuleRunner` logs start/stop failures per module and continues with other modules.
- `ScheduledModule` parses 6-field expressions with `CronFormat.IncludeSeconds`; the loop continues
  after an execution exception and stops cleanly when cancelled.
- `BackgroundModule` catches and logs background failures; cancellation exceptions are expected on
  stop.

No source changes are required for simple modules, but the changed start/stop order may reveal
hidden dependencies that previously worked by accident.

### Locking

Locking is a new v3 area. It was not present in v2, so add the needed packages and register one of
the implementations:

```csharp
services.AddInMemoryLockService();
services.AddRedisLock("localhost:6379");
services.AddMongoDbLock("mongodb://localhost:27017/app");
```

`AcquireLockAsync` accepts a `CancellationToken`. `TryAcquireLockAsync` returns `null` when the
lock timeout expires instead of throwing `AcquireLockException`; use `AcquireLockAsync` when a
timeout should be an exception. The default timeout is configurable via `DefaultTimeout` on the
Redis/MongoDB configuration classes (or the constructor/registration overload for in-memory locks).

### Messaging

- Redis bus keeps the same event/command model and configuration class names, but now supports
  direct registration and exposes `StartRedisBus`/`StopRedisBus` for non-hosted applications.
- New MongoDB and InMemory buses implement the same `IMessageSender`/`IMessageConsumer<T>`
  contract. Register them with `AddMongoDbBus`/`AddMongoDbBus` aliases or `AddInMemoryBus`.
- Custom consumers are registered with `.AddConsumer<T>()` on the builder returned by the `Add...Bus`
  or `ConfigureConsumers()` call.
- Consumer failures are logged; failed commands are requeued by the bus implementation. Ensure
  consumers are idempotent because a command can be delivered more than once on failure/restart.
- **Request/Response is new in v3** and is additive to Pub/Sub and commands. Implement
  `IRequestHandler<TRequest, TResponse>`, register it with
  `.AddRequestHandler<TRequest, TResponse, THandler>()` on the bus builder (or
  `ConfigureConsumers()` in a module), and send with `IRequestSender.SendRequestAsync`. Request
  handlers are separate from `IMessageConsumer<T>`: one handler per request type per process runs
  on one host and the response is delivered only to the requester. Waiting is controlled by the
  `CancellationToken` passed to `SendRequestAsync`; create a linked token source with
  `CancelAfter` for a timeout. See [Examples.md](Examples.md#messaging) and
  [Request-Response.md](Request-Response.md) for details and reliability notes.

### Caching

`AddMongoDistributedCache` and `DistributedCacheMongoModule` remain available, but the document
format changed in v3 to support expiration properly:

- Include the database name in the MongoDB connection string.
- Upgrade all instances that share the cache collection together; v2 instances cannot read the v3
  document format.
- Include the database name and ensure the account can create the sparse TTL index on
  `ExpiresAtUtc`, or provision the index manually and set `CreateExpirationIndex = false`.
- After stopping all v2 writers, run the backfill once per cache database:

```csharp
await MongoDistributedCacheMigration.BackfillLegacyExpirationAsync(
    new DistributedCacheMongoModuleConfiguration { ConnectionString = connectionString });
```

The backfill preserves the original expiration rules for legacy entries until they are read and
leaves new entries untouched. It is retryable.

### Data Protection

`PersistKeysToMongoDb` and `AddDataProtectionMongoDb` remain available on `IDataProtectionBuilder`
and `IServiceCollection`. v3 adds overloads that accept an existing `IMongoDatabase` so the
application can reuse its MongoDB client (the caller owns the client; with a connection string the
provider owns it).

MongoDB driver 3 changed BSON conventions. New documents use an ObjectId for `_id` and follow the
conventions in effect when the provider is registered. The repository still reads existing v2 keys
and revocations, including legacy camel-case `key` fields, so existing key rings continue to work.
Upgrade all nodes sharing the key store together before writing new keys with v3, and verify that
old cookies/tokens can still be unprotected after deployment. If you need to roll back, restore
from a backup of the key collection: v2 may not understand v3-written documents.

### Repository

- Entity identifiers are no longer restricted to `string` in MongoDB or `int` in EF Core. Both
  providers now support `IHasId<TId>` for any identifier type supported by the provider (for example
  `string`, `int`, `Guid`). Existing `MongoRepository<TEntity, TDbContext>` and
  `Repository<TDbContext, TEntity>` classes remain as compatibility wrappers for `string`/`int`.
- `AddEntity<TEntity>()` and `AddEntity<TEntity, TConfiguration>()` detect the identifier type from
  the `IHasId<TId>` interface. Entities without `IHasId<>` are rejected during registration.
- MongoDB `DeleteAll(IEnumerable<TEntity>)` now issues one `DeleteManyAsync` with `$in` instead of
  one delete per entity. `DeleteAll(filter)` respects `RetryCount`.
- EF Core `DeleteAll(Expression<Func<TEntity, bool>>)` uses `ExecuteDeleteAsync` instead of loading
  entities into memory. It does not affect already-tracked entities in the current change tracker;
  clear/reload tracked entities if you keep a long-lived context after a bulk delete.
- MongoDB registration syntax is the builder-based API:
  `services.AddMongoDbContext(builder => builder.UseConnectionString(...).AddEntity<TEntity>())`.
  `ConfigureMongoDbContext` is for adding entity registrations to an existing context configuration.

### Storage

Storage has a source-breaking interface change:

- `IStorage.Exist(string path)` was renamed to **`ExistsAsync(string path, CancellationToken cancellationToken = default)`**.
- Every `IStorage` method now accepts an optional trailing `CancellationToken`. Custom storage
  implementations and mocks must update their method signatures.
- `EscapePath` now normalizes separators and resolves/removes traversal segments instead of only
  stripping `..\\`/`../`. Local storage additionally verifies the resolved path stays inside the
  storage root. Absolute-looking paths are treated as relative paths inside the store.
- GridFS/S3 path normalization collapses duplicate separators and handles backslashes consistently.
- `LocalStorage.UploadFileAsync` returns the real stored file size and normalized relative path.
- S3 package uses AWS SDK for .NET 4; review credential and endpoint configuration behavior.

### Utility.Common

- `Retry.Do` still retries on any exception (as in v2), now accepts an optional `CancellationToken`,
  validates negative retry counts, no longer wraps work in `Task.Run` and awaits between attempts
  only when a delay is configured. Existing calls remain source-compatible; pass a token where
  cancellation is needed.
- `StreamExtensions.ReadAllBytes` and `ReadAllBytesAsync` return exactly the written bytes from a
  `MemoryStream` even when it has extra capacity. `ReadAllBytesAsync` accepts a `CancellationToken`.
- `Requires.ObjectNotNull` now throws `ArgumentNullException`; `StringNotNullOrEmpty` throws
  `ArgumentException` for null or empty strings. Update code that catches the old
  `ArgumentException`/`NullReferenceException` types.
- `Try`, `ObjectExtensions.DeepClone` and `Pluralization` keep their existing behavior.

## Upgrade checklist

- [ ] All projects target `net10.0` and all Skidbladnir packages are updated to 3.x.
- [ ] MongoDB Server is 4.4+; direct MongoDB/AWS SDK code is updated for driver 3/AWS SDK 4.
- [ ] Message bus uses either direct registration **or** modules, never both.
- [ ] Storage custom implementations use `ExistsAsync` and `CancellationToken` parameters.
- [ ] Code catching `Requires` exceptions and `AquireLockException` (if porting pre-release code) is updated.
- [ ] Cache collection upgrade plan is executed, including upgrade of all writers and backfill.
- [ ] Data Protection key round-trip and rollback plan are verified.
- [ ] Unit and integration tests pass.

See [Examples.md](Examples.md) for ready-to-use registration examples for Locking, Caching,
DataProtection and both DI styles, and the [CHANGELOG](../CHANGELOG.md) for the full list of changes.
