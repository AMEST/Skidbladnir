# Changelog

All notable changes to Skidbladnir are documented in this file. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses semantic versioning
with MinVer.

## [3.0.0] — Unreleased

Skidbladnir 3 is a breaking release targeting **.NET 10** and **MongoDB Server 4.4+**.

### Breaking changes

- **Target framework:** all packages now target `net10.0` (previously `net8.0`).
- **Dependencies:** updated to Microsoft.Extensions 10.0.15, Entity Framework Core 10.0.15,
  MongoDB.Driver 3.14.1, AWS SDK for .NET 4.x, StackExchange.Redis 3.4.35, WebDav.Client 2.9.0
  and Cronos 0.13.0.
- **Storage:** `IStorage.Exist` renamed to `ExistsAsync`; all `IStorage` methods now accept an
  optional `CancellationToken`; path normalization and local storage root validation tightened.
- **Repository:** entity IDs are no longer hard-coded to `string` (MongoDB) or `int` (EF Core);
  entities must implement `IHasId<TId>`. Existing two-parameter repository classes remain as
  compatibility wrappers.
- **Utility.Common:** `Requires.ObjectNotNull` throws `ArgumentNullException`;
  `Requires.StringNotNullOrEmpty` throws `ArgumentException`.
- **Modules:** module dependency order changed to dependencies-first; cycles throw
  `ModuleInitializeException`; start/stop order is sequential forward/reverse.
- **Caching:** v3 document format is not readable by v2 instances. Upgrade all writers together
  and run `MongoDistributedCacheMigration.BackfillLegacyExpirationAsync` for legacy entries.
- **Data Protection:** MongoDB driver 3 BSON conventions; old key documents are still read and new
  keys use v3 conventions. Upgrade all nodes sharing the key store together.

### Added

- **Locking** packages (`Locking.Abstractions`, `Locking.Redis`, `Locking.MongoDB`) with
  `ILockService`, scopes `InMemory`/`Distributed`, `TryAcquireLockAsync`, cancellation token
  support, configurable default timeout and lease renewal.
- **Messaging.MongoDB** and **Messaging.InMemory** buses with direct DI registration and
  `Start...Bus`/`Stop...Bus` helpers.
- **Request/Response messaging** (`IRequestSender`, `IRequestHandler<TRequest, TResponse>`,
  `AddRequestHandler`, `RequestFailedException`) for Redis, MongoDB and InMemory: separate request
  queues per request type, unique reply correlation, single handler per request type per process,
  cancellation-token-only waiting (callers use `CancelAfter` for a deadline), remote error
  propagation and stop/restart requeue behavior.
- Messaging configuration and diagnostics: opt-in `UseFullTypeNameRouting` (default short-name
  routing remains compatible), configurable Request/Response poll interval and reply/request TTLs,
  and OpenTelemetry-compatible `Skidbladnir.Messaging` activities and counters.
- Expanded XML documentation and README explanations comparing Pub/Sub events, Send/Receive
  commands and Request/Response, including when to choose each model.
- Direct DI registration for Caching, Data Protection, Messaging and Locking packages, while
  keeping `Skidbladnir.Modules` integration.
- Generic identifier support for MongoDB and EF Core repositories; bulk Mongo deletes; EF Core
  `DeleteAll(filter)` uses `ExecuteDeleteAsync`.
- Storage cancellation token support across all implementations; safer path handling.
- Documentation: migration guide v2 → v3, examples for direct DI and modules, runnable Locking,
  Caching and Data Protection samples, Request/Response guide and semantic documentation for all
  three messaging models.
- Test projects for Repository (MongoDB fakes and EF Core SQLite), Storage, Utility.Common,
  Module runtime behavior, plus expanded Locking tests.

### Changed

- `Retry.Do` now supports cancellation, removes the extra `Task.Run` wrapper and validates retry
  counts, while continuing to retry on any exception.
- `StreamExtensions.ReadAllBytes`/`ReadAllBytesAsync` return exactly the written bytes and support
  cancellation in the async overload.
- `ScheduledModule` supports 6-field cron expressions with seconds, logs execution errors, stops
  cleanly and can be restarted; `BackgroundModule` logs unhandled failures and can be restarted.
- `ModuleRunner` logs per-module start/stop errors and continues processing other modules.
- MongoDB `DeleteAll(IEnumerable<TEntity>)` issues a single `DeleteManyAsync` with `$in` instead of
  one delete per entity.

### Fixed

- MemoryStream `ReadAllBytes` returning internal buffer capacity instead of written bytes.
- `LocalStorage` upload returning stream length instead of stored file size and path traversal
  outside the storage root.
- Duplicate/leading separator normalization in GridFS and S3 storage paths.
- Lock timeout exception typo (`AquireLockException` → `AcquireLockException`).
- MongoDB cache expiration/sliding expiration races and legacy expiration cleanup.
- MongoDB Data Protection compatibility with driver 3 and legacy key fields.
