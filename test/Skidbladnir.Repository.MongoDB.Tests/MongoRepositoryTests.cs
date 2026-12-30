using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FakeItEasy;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using Skidbladnir.Repository.Abstractions;
using Skidbladnir.Repository.MongoDB;
using Xunit;

namespace Skidbladnir.Repository.MongoDB.Tests
{
    public class MongoRepositoryTests
    {
        [Fact]
        public async Task DeleteAllWithManyEntitiesUsesSingleDeleteMany()
        {
            var collection = A.Fake<IMongoCollection<TestEntity>>();
            FilterDefinition<TestEntity> capturedFilter = null;
            A.CallTo(() => collection.DeleteManyAsync(A<FilterDefinition<TestEntity>>._, A<CancellationToken>._))
                .Invokes(call => capturedFilter = call.GetArgument<FilterDefinition<TestEntity>>(0))
                .Returns(Task.FromResult<DeleteResult>(null));
            var repository = CreateRepository(collection);

            await repository.DeleteAll(new[]
            {
                new TestEntity { Id = "1" },
                new TestEntity { Id = "2" }
            });

            A.CallTo(() => collection.DeleteManyAsync(A<FilterDefinition<TestEntity>>._, A<CancellationToken>._))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => collection.DeleteOneAsync(A<FilterDefinition<TestEntity>>._, A<DeleteOptions>._,
                    A<CancellationToken>._))
                .MustNotHaveHappened();
            Assert.NotNull(capturedFilter);
            var rendered = capturedFilter.Render(new RenderArgs<TestEntity>(
                BsonSerializer.SerializerRegistry.GetSerializer<TestEntity>(),
                BsonSerializer.SerializerRegistry));
            Assert.Equal(2, rendered["_id"]["$in"].AsBsonArray.Count);
        }

        [Fact]
        public async Task DeleteAllWithEmptyCollectionDoesNothing()
        {
            var collection = A.Fake<IMongoCollection<TestEntity>>();
            var repository = CreateRepository(collection);

            await repository.DeleteAll(Array.Empty<TestEntity>());

            A.CallTo(() => collection.DeleteManyAsync(A<FilterDefinition<TestEntity>>._, A<CancellationToken>._))
                .MustNotHaveHappened();
        }

        [Fact]
        public async Task DeleteAllByFilterUsesDeleteManyAndRespectsRetryCount()
        {
            var collection = A.Fake<IMongoCollection<TestEntity>>();
            var attempts = 0;
            A.CallTo(() => collection.DeleteManyAsync(A<FilterDefinition<TestEntity>>._, A<CancellationToken>._))
                .Invokes(() =>
                {
                    attempts++;
                    if (attempts == 1)
                        throw new InvalidOperationException("temporary");
                })
                .Returns(Task.FromResult<DeleteResult>(null));
            var repository = CreateRepository(collection, retryCount: 2);

            await repository.DeleteAll(x => x.Name == "remove");

            Assert.Equal(2, attempts);
        }

        [Fact]
        public async Task UpdateUsesUpsertReplace()
        {
            var collection = A.Fake<IMongoCollection<TestEntity>>();
            ReplaceOptions capturedOptions = null;
            A.CallTo(() => collection.ReplaceOneAsync(A<FilterDefinition<TestEntity>>._, A<TestEntity>._,
                    A<ReplaceOptions>._, A<CancellationToken>._))
                .Invokes(call => capturedOptions = call.GetArgument<ReplaceOptions>(2))
                .Returns(Task.FromResult<ReplaceOneResult>(null));
            var repository = CreateRepository(collection);

            await repository.Update(new TestEntity { Id = "1", Name = "updated" });

            Assert.NotNull(capturedOptions);
            Assert.True(capturedOptions.IsUpsert);
        }

        [Fact]
        public async Task CreateAllSkipsEmptyAndInsertsManyForNonEmpty()
        {
            var collection = A.Fake<IMongoCollection<TestEntity>>();
            var repository = CreateRepository(collection);

            await repository.CreateAll(Array.Empty<TestEntity>());
            A.CallTo(() => collection.InsertManyAsync(A<IEnumerable<TestEntity>>._, A<InsertManyOptions>._,
                    A<CancellationToken>._))
                .MustNotHaveHappened();

            await repository.CreateAll(new[] { new TestEntity { Id = "1" }, new TestEntity { Id = "2" } });
            A.CallTo(() => collection.InsertManyAsync(
                    A<IEnumerable<TestEntity>>.That.Matches(items => items.Count() == 2),
                    A<InsertManyOptions>._, A<CancellationToken>._))
                .MustHaveHappenedOnceExactly();
        }

        [Fact]
        public async Task CancelledTokenStopsOperationBeforeCallingMongo()
        {
            var collection = A.Fake<IMongoCollection<TestEntity>>();
            var repository = CreateRepository(collection);
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => repository.Create(new TestEntity { Id = "1" }, cts.Token));

            A.CallTo(() => collection.InsertOneAsync(A<TestEntity>._, A<InsertOneOptions>._,
                    A<CancellationToken>._))
                .MustNotHaveHappened();
        }

        [Fact]
        public void UtilitiesCreateDefaultMongoMapSupportsStringAndGenericIds()
        {
            var stringMap = Utilities.CreateDefaultMongoMap<StringIdEntity>();
            var intMap = Utilities.CreateDefaultMongoMap<IntIdEntity>();

            Assert.Equal("StringIdEntities", stringMap.CollectionName);
            Assert.Equal("IntIdEntities", intMap.CollectionName);
        }

        [Fact]
        public void AddEntityRegistersRepositoryUsingActualIdType()
        {
            var services = new ServiceCollection();
            services.AddMongoDbContext<BaseMongoDbContext>(builder => builder
                .UseConnectionString("mongodb://localhost:27017/test")
                .AddEntity<StringIdEntity>());
            services.AddMongoDbContext<BaseMongoDbContext>(builder => builder
                .UseConnectionString("mongodb://localhost:27017/test")
                .AddEntity<IntIdEntity>());

            var descriptors = services.Where(d => d.ServiceType == typeof(IRepository<StringIdEntity>)).ToList();
            Assert.Contains(descriptors, d =>
                d.ImplementationType == typeof(MongoRepository<StringIdEntity, string, BaseMongoDbContext>));
            Assert.Contains(services, d =>
                d.ServiceType == typeof(IRepository<IntIdEntity>) &&
                d.ImplementationType == typeof(MongoRepository<IntIdEntity, int, BaseMongoDbContext>));
        }

        [Fact]
        public void AddEntityRejectsEntitiesWithoutIdentifier()
        {
            var services = new ServiceCollection();

            Assert.Throws<InvalidOperationException>(() => services.AddMongoDbContext<BaseMongoDbContext>(builder =>
                builder.UseConnectionString("mongodb://localhost:27017/test").AddEntity<NoIdEntity>()));
        }

        private static MongoRepository<TestEntity, string, TestMongoDbContext> CreateRepository(
            IMongoCollection<TestEntity> collection, int retryCount = 1)
        {
            var context = new TestMongoDbContext { Collection = collection };
            var configuration = new MongoDbContextConfiguration<TestMongoDbContext>
            {
                ConnectionString = "mongodb://localhost:27017/test",
                RetryCount = retryCount
            };
            return new MongoRepository<TestEntity, string, TestMongoDbContext>(context, configuration);
        }

        public class TestEntity : IHasId<string>
        {
            public string Id { get; set; }
            public string Name { get; set; }
        }

        public class StringIdEntity : IHasId<string>
        {
            public string Id { get; set; }
        }

        public class IntIdEntity : IHasId<int>
        {
            public int Id { get; set; }
        }

        public class NoIdEntity
        {
            public string Id { get; set; }
        }

        private sealed class TestMongoDbContext : IMongoDbContext
        {
            public object Collection { get; set; }

            public IMongoCollection<T> GetCollection<T>() => (IMongoCollection<T>)Collection;
        }
    }
}
