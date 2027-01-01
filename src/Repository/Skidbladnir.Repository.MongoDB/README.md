# [Skidbladnir Home](../../../README.md)

## [Repository](../README.md)

## MongoDB repository

[![NuGet](https://img.shields.io/nuget/vpre/Skidbladnir.Repository.MongoDB.svg?label=Skidbladnir.Repository.MongoDB)](https://www.nuget.org/packages/Skidbladnir.Repository.MongoDB/absoluteLatest/)
![GitHub release (latest by date)](https://img.shields.io/github/v/release/amest/Skidbladnir)
![GitHub](https://img.shields.io/github/license/amest/Skidbladnir)

### Description

Implementing abstraction of repositories using MongoDB as a data store.

The repository can work with one context, or with several (for example, to connect to two databases
or to different servers). When you need to work with only one database, use the non-generic
`AddMongoDbContext(...)` registration and the `BaseMongoDbContext`. If you need to work with two or
more databases, create an additional context per database (inherited from `BaseMongoDbContext`) and
register it with `AddMongoDbContext<TDbContext>(...)`.

`AddMongoDbContext` registers the context and entities for that context. Use
`ConfigureMongoDbContext` if you need to add entity registrations to a context from another module
or assembly. Entities must implement `IHasId<TId>`; `string`, `int`, `Guid` and other MongoDB
BSON-supported identifier types are supported.

MongoDB Server 4.4 or later is required. See the
[migration guide](../../../docs/Migration-v2-to-v3.md#repository) for v2 → v3 changes.

### Install

For use you needed install packages:

```
Install-Package Skidbladnir.Repository.MongoDB
```

### Using

#### Preparation

Sample entity:

```c#
public class FeedItem : IHasId<string>
{
    public string Id { get; set; }
    public string Title { get; set; }
    public string Link { get; set; }
    public string Description { get; set; }
    public DateTime PubDate { get; set; }
    public string ChannelName { get; set; }
}
```

Sample entity map (optional when default collection naming is acceptable):

```c#
public class FeedItemMap : EntityMapClass<FeedItem>
{
    public FeedItemMap()
    {
        ToCollection("FeedItems");
        MapId(x => x.Id);
    }
}
```

#### Registration

Register the main `BaseMongoDbContext` and entities:

```c#
public void ConfigureServices(IServiceCollection services)
{
    services.AddMongoDbContext(builder =>
    {
        builder
            .UseConnectionString("mongodb://user:password@mongodb/sampledb")
            .UseRetry(3)
            .AddEntity<FeedItem, FeedItemMap>();
    });
}
```

Register an additional `ExampleMongoContext` (inherited from `BaseMongoDbContext`) with default
entity mapping:

```c#
public void ConfigureServices(IServiceCollection services)
{
    services.AddMongoDbContext<ExampleMongoContext>(builder =>
    {
        builder
            .UseConnectionString("mongodb://user:password@mongodb/sampledb2")
            .AddEntity<FeedItem>();
    });
}
```

Use `ConfigureMongoDbContext`/`ConfigureMongoDbContext<TDbContext>` when entities are registered
separately from the context:

```c#
services.ConfigureMongoDbContext(builder => builder.AddEntity<FeedItem, FeedItemMap>());
```

#### Usage

```c#
public class FeedService
{
    private readonly IRepository<FeedItem> _repository;

    public FeedService(IRepository<FeedItem> repository)
    {
        _repository = repository;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await _repository.Create(new FeedItem { Title = "first" }, cancellationToken);
        await _repository.CreateAll(new[]
        {
            new FeedItem { Title = "second" },
            new FeedItem { Title = "third" }
        }, cancellationToken);

        var items = await _repository.GetAll()
            .Where(x => x.Title != null)
            .ToListAsync(cancellationToken);

        await _repository.DeleteAll(new[] { items[0] }, cancellationToken);
        await _repository.DeleteAll(x => x.Title == "second", cancellationToken);
    }
}
```

`DeleteAll(IEnumerable<TEntity>)` sends one `DeleteManyAsync` with `$in`; `DeleteAll(filter)` also
uses `DeleteManyAsync` and respects the configured retry count. `Update` uses upsert replace.
