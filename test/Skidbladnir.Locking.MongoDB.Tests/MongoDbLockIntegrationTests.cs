using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Skidbladnir.Locking.Abstractions;
using Testcontainers.MongoDb;
using Xunit;

namespace Skidbladnir.Locking.MongoDB.Tests
{
    [Trait("Category", "Integration")]
    public class MongoDbLockIntegrationTests : IClassFixture<MongoDbFixture>
    {
        private readonly string _connectionString;

        public MongoDbLockIntegrationTests(MongoDbFixture fixture)
        {
            _connectionString = fixture.ConnectionString;
        }

        [Fact]
        public async Task DistributedLockIsExclusiveAcrossProvidersAndReleasesOnDispose()
        {
            var configuration = new MongoDbLockModuleConfiguration
            {
                ConnectionString = _connectionString,
                CollectionName = $"locks-{Guid.NewGuid():N}",
                LockExpiry = TimeSpan.FromSeconds(10),
                RetryDelay = TimeSpan.FromMilliseconds(50)
            };
            using var firstProvider = new ServiceCollection().AddMongoDbLock(configuration).BuildServiceProvider();
            using var secondProvider = new ServiceCollection().AddMongoDbLock(configuration).BuildServiceProvider();
            var first = firstProvider.GetRequiredService<ILockService>();
            var second = secondProvider.GetRequiredService<ILockService>();
            var key = $"lock-{Guid.NewGuid():N}";

            var firstLock = await first.AcquireLockAsync(key, LockScope.Distributed, TimeSpan.FromSeconds(5));
            try
            {
                await Assert.ThrowsAsync<AcquireLockException>(
                    () => second.AcquireLockAsync(key, LockScope.Distributed, TimeSpan.FromMilliseconds(200)));
            }
            finally
            {
                await firstLock.DisposeAsync();
            }

            await using var secondLock = await second.AcquireLockAsync(
                key, LockScope.Distributed, TimeSpan.FromSeconds(5));
            Assert.False(secondLock.IsReleased);
        }
    }

    public sealed class MongoDbFixture : IAsyncLifetime
    {
        private readonly MongoDbContainer _container = new MongoDbBuilder("mongo:7.0.16").Build();

        public string ConnectionString => _container.GetConnectionString();

        public async ValueTask InitializeAsync() =>
            await _container.StartAsync(TestContext.Current.CancellationToken);

        public ValueTask DisposeAsync() => _container.DisposeAsync();
    }
}
