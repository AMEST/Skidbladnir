using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Skidbladnir.Caching.Distributed.MongoDB.Tests
{
    public class RegistrationTests
    {
        [Fact]
        public async Task RepeatedRegistrationAndCanceledOperationsDoNotRequireMongo()
        {
            const string connectionString = "mongodb://localhost:1/cache";
            using var firstProvider = new ServiceCollection().AddMongoDistributedCache(connectionString)
                .BuildServiceProvider();
            using var secondProvider = new ServiceCollection().AddMongoDistributedCache(connectionString)
                .BuildServiceProvider();
            var firstCache = firstProvider.GetRequiredService<IDistributedCache>();
            var secondCache = secondProvider.GetRequiredService<IDistributedCache>();
            Assert.NotSame(firstCache, secondCache);

            var canceled = new CancellationToken(canceled: true);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstCache.GetAsync("key", canceled));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstCache.RefreshAsync("key", canceled));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstCache.RemoveAsync("key", canceled));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                secondCache.SetAsync("key", [1], new DistributedCacheEntryOptions(), canceled));
        }
    }
}
