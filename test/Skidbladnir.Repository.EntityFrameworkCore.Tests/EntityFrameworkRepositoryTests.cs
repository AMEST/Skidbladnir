using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Skidbladnir.Repository.Abstractions;
using Skidbladnir.Repository.EntityFrameworkCore;
using Xunit;

namespace Skidbladnir.Repository.EntityFrameworkCore.Tests
{
    public class EntityFrameworkRepositoryTests
    {
        [Fact]
        public async Task RegisterContextRegistersGenericRepositories()
        {
            using var database = new TestDatabase();
            using var scope = database.Provider.CreateScope();

            var intRepository = scope.ServiceProvider.GetRequiredService<IRepository<IntEntity>>();
            var guidRepository = scope.ServiceProvider.GetRequiredService<IRepository<GuidEntity>>();

            Assert.IsType<Repository<TestDbContext, IntEntity, int>>(intRepository);
            Assert.IsType<Repository<TestDbContext, GuidEntity, Guid>>(guidRepository);
            await Task.CompletedTask;
        }

        [Fact]
        public async Task RepositorySupportsCrudAndQueryableAsyncExtensions()
        {
            using var database = new TestDatabase();
            using (var scope = database.Provider.CreateScope())
            {
                var repository = scope.ServiceProvider.GetRequiredService<IRepository<IntEntity>>();
                await repository.Create(new IntEntity { Name = "first" });
                await repository.CreateAll(new[]
                {
                    new IntEntity { Name = "second" },
                    new IntEntity { Name = "third" }
                });
                await repository.CreateAll(Array.Empty<IntEntity>());
            }

            using (var scope = database.Provider.CreateScope())
            {
                var repository = scope.ServiceProvider.GetRequiredService<IRepository<IntEntity>>();
                var all = await repository.GetAll().ToListAsync();
                Assert.Equal(3, all.Count);
                Assert.Equal(3, await QueryableAsyncExtensions.CountAsync(repository.GetAll()));
                Assert.True(await QueryableAsyncExtensions.AnyAsync(repository.GetAll(), x => x.Name == "second"));
                Assert.Equal("first",
                    (await QueryableAsyncExtensions.FirstOrDefaultAsync(repository.GetAll(),
                        x => x.Name == "first")).Name);

                var second = all.Single(x => x.Name == "second");
                second.Name = "updated";
                await repository.Update(second);

                var third = all.Single(x => x.Name == "third");
                await repository.Delete(third);
            }

            using (var scope = database.Provider.CreateScope())
            {
                var repository = scope.ServiceProvider.GetRequiredService<IRepository<IntEntity>>();
                var all = await repository.GetAll().ToListAsync();
                Assert.Equal(2, all.Count);
                Assert.Contains(all, x => x.Name == "updated");

                await repository.DeleteAll(new[] { all.Single(x => x.Name == "updated") });
                await repository.DeleteAll(Array.Empty<IntEntity>());
            }

            using (var scope = database.Provider.CreateScope())
            {
                var repository = scope.ServiceProvider.GetRequiredService<IRepository<IntEntity>>();
                Assert.Equal("first", (await repository.GetAll().SingleAsync()).Name);
            }
        }

        [Fact]
        public async Task DeleteAllByFilterExecutesInDatabase()
        {
            using var database = new TestDatabase();
            using (var scope = database.Provider.CreateScope())
            {
                var repository = scope.ServiceProvider.GetRequiredService<IRepository<IntEntity>>();
                await repository.CreateAll(new[]
                {
                    new IntEntity { Name = "keep" },
                    new IntEntity { Name = "remove-1" },
                    new IntEntity { Name = "remove-2" }
                });

                await repository.DeleteAll(x => x.Name.StartsWith("remove"));
            }

            using (var scope = database.Provider.CreateScope())
            {
                var repository = scope.ServiceProvider.GetRequiredService<IRepository<IntEntity>>();
                var remaining = await repository.GetAll().ToListAsync();
                Assert.Equal("keep", Assert.Single(remaining).Name);
            }
        }

        [Fact]
        public async Task RepositorySupportsGuidIdentifiersAndCustomEntityConfiguration()
        {
            using var database = new TestDatabase();
            var id = Guid.NewGuid();
            using (var scope = database.Provider.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
                Assert.Equal("custom_guids",
                    context.Model.FindEntityType(typeof(GuidEntity)).GetTableName());

                var repository = scope.ServiceProvider.GetRequiredService<IRepository<GuidEntity>>();
                await repository.Create(new GuidEntity { Id = id, Name = "guid" });
            }

            using (var scope = database.Provider.CreateScope())
            {
                var repository = scope.ServiceProvider.GetRequiredService<IRepository<GuidEntity>>();
                var entity = await repository.GetAll().FirstOrDefaultAsync(x => x.Id == id);
                Assert.NotNull(entity);
                Assert.Equal("guid", entity.Name);
            }
        }

        [Fact]
        public void RegisterContextRequiresExpectedConstructor()
        {
            var services = new ServiceCollection();

            Assert.Throws<InvalidOperationException>(() => services.RegisterContext<InvalidContext>(
                options => options.UseSqlite("Data Source=:memory:"),
                _ => { }));
        }

        private sealed class TestDatabase : IDisposable
        {
            private readonly SqliteConnection _connection;

            public TestDatabase()
            {
                _connection = new SqliteConnection("Data Source=:memory:");
                _connection.Open();
                var services = new ServiceCollection();
                services.RegisterContext<TestDbContext>(
                    options => options.UseSqlite(_connection),
                    entities =>
                    {
                        entities.AddEntity<IntEntity>();
                        entities.AddEntity<GuidEntity, GuidEntityConfiguration>();
                    });
                Provider = services.BuildServiceProvider();
                using var scope = Provider.CreateScope();
                scope.ServiceProvider.GetRequiredService<TestDbContext>().Database.EnsureCreated();
            }

            public ServiceProvider Provider { get; }

            public void Dispose()
            {
                Provider.Dispose();
                _connection.Dispose();
            }
        }
    }
}
