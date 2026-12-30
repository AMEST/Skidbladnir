# [Skidbladnir Home](../../../README.md)

## [Repository](../README.md)

## EntityFramework Core repository

[![NuGet](https://img.shields.io/nuget/vpre/Skidbladnir.Repository.EntityFrameworkCore.svg?label=Skidbladnir.Repository.EntityFrameworkCore)](https://www.nuget.org/packages/Skidbladnir.Repository.EntityFrameworkCore/absoluteLatest/)
![GitHub release (latest by date)](https://img.shields.io/github/release/amest/Skidbladnir)
![GitHub](https://img.shields.io/github/license/amest/Skidbladnir)

### Description

Implementing abstraction of repositories using EntityFramework Core for access to data store.

Registration and configuration of the context and entities is done with
`RegisterContext<TDbContext>(dbContextOptionsBuilder => {}, entitiesBuilder => {})`. Entities must
implement `IHasId<TId>`; any identifier type supported by EF Core can be used. The repository is
registered as `IRepository<TEntity>` in the DI container.

See the [migration guide](../../../docs/Migration-v2-to-v3.md#repository) for v2 → v3 changes.

### Install

For use you needed install packages:

```
Install-Package Skidbladnir.Repository.EntityFrameworkCore
```

### Using

#### Preparation

Sample entity:

```c#
public class SimpleMessage : IHasId<int>
{
    public int Id { get; set; }
    public string Text { get; set; }
    public DateTime? Timestamp { get; set; }
}
```

Sample entity configuration:

```c#
public class SimpleMessageConfiguration : IEntityTypeConfiguration<SimpleMessage>
{
    public void Configure(EntityTypeBuilder<SimpleMessage> builder)
    {
        builder.ToTable("MessageStore");
    }
}
```

Sample DbContext (inherits `DbContextBase`):

```c#
public class SampleDbContext : DbContextBase
{
    public SampleDbContext(DbContextOptions<SampleDbContext> options) : base(options)
    {
    }

    public DbSet<SimpleMessage> Messages { get; set; }
    public DbSet<SimpleGuid> Guids { get; set; }
}
```

#### Registration

Register the context, entities and their configurations. The example uses SQLite:

```c#
public void ConfigureServices(IServiceCollection services)
{
    services.RegisterContext<SampleDbContext>(
        builder => builder.UseSqlite("Data Source=sample.db;Cache=Shared"),
        entities =>
        {
            entities.AddEntity<SimpleMessage, SimpleMessageConfiguration>();
            entities.AddEntity<SimpleGuid>(); // any IHasId<TId>, including Guid/string keys
        });
}
```

#### Usage

```c#
public class MessageService
{
    private readonly IRepository<SimpleMessage> _repository;

    public MessageService(IRepository<SimpleMessage> repository)
    {
        _repository = repository;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await _repository.Create(new SimpleMessage { Text = "hello" }, cancellationToken);
        await _repository.CreateAll(new[]
        {
            new SimpleMessage { Text = "one" },
            new SimpleMessage { Text = "two" }
        }, cancellationToken);

        var messages = await _repository.GetAll()
            .Where(x => x.Text != null)
            .ToListAsync(cancellationToken);

        // Executes DELETE directly in the database instead of loading entries into memory.
        await _repository.DeleteAll(x => x.Text.StartsWith("temp"), cancellationToken);
    }
}
```

`DeleteAll(Expression<Func<TEntity, bool>>)` uses EF Core `ExecuteDeleteAsync`. Already-tracked
entities in the current change tracker are not automatically updated by a bulk delete; reload or
detach them if a long-lived context is reused.
