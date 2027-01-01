using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Skidbladnir.Locking.Abstractions;
using Testcontainers.Redis;
using Xunit;

namespace Skidbladnir.Locking.Redis.Tests
{
    [Trait("Category", "Integration")]
    public class RedisLockIntegrationTests : IClassFixture<RedisFixture>
    {
        private readonly string _connectionString;

        public RedisLockIntegrationTests(RedisFixture fixture)
        {
            _connectionString = fixture.ConnectionString;
        }

        [Fact]
        public async Task DistributedLockIsExclusiveAcrossProvidersAndReleasesOnDispose()
        {
            var configuration = new RedisLockModuleConfiguration
            {
                ConnectionString = _connectionString,
                LockExpiry = TimeSpan.FromSeconds(10),
                RetryTime = TimeSpan.FromMilliseconds(50)
            };
            using var firstProvider = new ServiceCollection().AddRedisLock(configuration).BuildServiceProvider();
            using var secondProvider = new ServiceCollection().AddRedisLock(configuration).BuildServiceProvider();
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

    public sealed class RedisFixture : IAsyncLifetime
    {
        private readonly RedisContainer _container = new RedisBuilder("redis:7.4").Build();

        public string ConnectionString => _container.GetConnectionString();

        public async ValueTask InitializeAsync() =>
            await _container.StartAsync(TestContext.Current.CancellationToken);

        public ValueTask DisposeAsync() => _container.DisposeAsync();
    }
}
