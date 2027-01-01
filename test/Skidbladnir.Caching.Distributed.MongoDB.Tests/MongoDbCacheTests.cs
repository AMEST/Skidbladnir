using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using Testcontainers.MongoDb;
using Xunit;

namespace Skidbladnir.Caching.Distributed.MongoDB.Tests
{
    [Trait("Category", "Integration")]
    public class MongoDbCacheTests : IClassFixture<MongoDbFixture>, IAsyncLifetime
    {
        private readonly MongoClient _client;
        private readonly IMongoDatabase _database;
        private readonly IMongoCollection<BsonDocument> _collection;
        private readonly string _connectionString;

        public MongoDbCacheTests(MongoDbFixture fixture)
        {
            var url = new MongoUrlBuilder(fixture.ConnectionString)
            {
                AuthenticationSource = "admin",
                DatabaseName = $"skidbladnir_cache_tests_{Guid.NewGuid():N}"
            }.ToMongoUrl();
            _connectionString = url.Url;
            _client = new MongoClient(url);
            _database = _client.GetDatabase(url.DatabaseName);
            _collection = _database.GetCollection<BsonDocument>("DistributedCache");
        }

        [Fact]
        public async Task EntriesWithoutExpirationPersistUntilRemoved()
        {
            using var services = CreateServices();
            var cache = services.GetRequiredService<IDistributedCache>();
            var token = TestContext.Current.CancellationToken;

            cache.Set("key", [1], new DistributedCacheEntryOptions());
            Assert.Equal(new byte[] { 1 }, await cache.GetAsync("key", token));
            Assert.False((await ReadDocumentAsync("key")).Contains("ExpiresAtUtc"));

            await cache.SetAsync("key", [2], new DistributedCacheEntryOptions(), token);
            cache.Refresh("key");
            Assert.Equal(new byte[] { 2 }, cache.Get("key"));
            await cache.RemoveAsync("key", token);
            await cache.RefreshAsync("key", token);
            Assert.Null(await cache.GetAsync("key", token));

            using var indexes = await _collection.Indexes.ListAsync(token);
            var ttl = Assert.Single(await indexes.ToListAsync(token), index => index.Contains("expireAfterSeconds"));
            Assert.Equal(new BsonDocument("ExpiresAtUtc", 1), ttl["key"]);
            Assert.Equal(0, ttl["expireAfterSeconds"].ToInt32());
            Assert.True(ttl["sparse"].AsBoolean);
        }

        [Fact]
        public async Task ReadsAndRefreshRenewSlidingExpirationWithinAbsoluteDeadline()
        {
            using var services = CreateServices();
            var cache = services.GetRequiredService<IDistributedCache>();
            var token = TestContext.Current.CancellationToken;
            var absoluteDeadline = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                .AddMinutes(5);
            var options = new DistributedCacheEntryOptions
            {
                AbsoluteExpiration = absoluteDeadline.ToOffset(TimeSpan.FromHours(5)),
                SlidingExpiration = TimeSpan.FromMinutes(10)
            };

            await cache.SetAsync("key", [1], options, token);
            var entry = await ReadDocumentAsync("key");
            var version = entry["Version"];
            Assert.Equal(absoluteDeadline.UtcDateTime, entry["ExpiresAtUtc"].ToUniversalTime());

            await BackdateExpirationAsync("key", absoluteDeadline.UtcDateTime.AddMinutes(-2));
            Assert.Equal(new byte[] { 1 }, cache.Get("key"));
            Assert.Equal(absoluteDeadline.UtcDateTime, (await ReadDocumentAsync("key"))["ExpiresAtUtc"].ToUniversalTime());

            await BackdateExpirationAsync("key", absoluteDeadline.UtcDateTime.AddMinutes(-2));
            await cache.RefreshAsync("key", token);
            entry = await ReadDocumentAsync("key");
            Assert.Equal(absoluteDeadline.UtcDateTime, entry["ExpiresAtUtc"].ToUniversalTime());
            Assert.Equal(version, entry["Version"]);
            Assert.Equal(new byte[] { 1 }, entry["Value"].AsBsonBinaryData.Bytes);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task FirstSetStartsRelativeExpirationAfterIndexCreation(bool useAsync)
        {
            using var services = CreateServices();
            var cache = services.GetRequiredService<IDistributedCache>();
            var token = TestContext.Current.CancellationToken;
            var lifetime = TimeSpan.FromSeconds(30);
            var options = new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = lifetime };
            var failPoint = await DelayNextCommandAsync("createIndexes", 2000);
            var set = useAsync ? cache.SetAsync("key", [1], options, token) :
                Task.Run(() => cache.Set("key", [1], options), token);
            try
            {
                await WaitForDelayedCommandAsync(failPoint);
                var duringIndexCreation = DateTime.UtcNow;
                Assert.False(set.IsCompleted);

                await set;
                var entry = await ReadDocumentAsync("key");
                Assert.InRange(entry["ExpiresAtUtc"].ToUniversalTime(), duringIndexCreation.Add(lifetime),
                    DateTime.UtcNow.Add(lifetime).AddMilliseconds(1));
            }
            finally
            {
                await ClearCommandDelayAsync();
                await set;
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public async Task GetRechecksKeyWhenRenewalDoesNotMatch(bool useAsync, bool replace)
        {
            using var services = CreateServices(createExpirationIndex: false);
            var cache = services.GetRequiredService<IDistributedCache>();
            var token = TestContext.Current.CancellationToken;
            await cache.SetAsync("key", [1], new DistributedCacheEntryOptions
            {
                SlidingExpiration = TimeSpan.FromMinutes(5)
            }, token);
            await BackdateExpirationAsync("key", DateTime.UtcNow.AddMinutes(1));

            var failPoint = await DelayNextCommandAsync("update", 2500);
            var get = useAsync ? cache.GetAsync("key", token) : Task.Run(() => cache.Get("key"), token);
            try
            {
                await WaitForDelayedCommandAsync(failPoint);
                var expired = new BsonDateTime(DateTime.UtcNow.AddMinutes(-1));
                if (replace)
                    await cache.SetAsync("key", [2], new DistributedCacheEntryOptions(), token);
                else
                    await BackdateExpirationAsync("key", expired.ToUniversalTime());
                Assert.False(get.IsCompleted);

                var value = await get;
                if (replace)
                    Assert.Equal(new byte[] { 2 }, value);
                else
                {
                    Assert.Null(value);
                    Assert.Equal(expired, (await ReadDocumentAsync("key"))["ExpiresAtUtc"]);
                }
            }
            finally
            {
                await ClearCommandDelayAsync();
                await get;
            }
        }

        [Fact]
        public async Task GetConfirmsRenewalWithUnacknowledgedWriteConcern()
        {
            using var services = CreateServices(createExpirationIndex: false);
            var cache = services.GetRequiredService<IDistributedCache>();
            var token = TestContext.Current.CancellationToken;
            await cache.SetAsync("key", [1], new DistributedCacheEntryOptions
            {
                SlidingExpiration = TimeSpan.FromMinutes(5)
            }, token);
            var earlierExpiration = DateTime.UtcNow.AddMinutes(1);
            await BackdateExpirationAsync("key", earlierExpiration);

            var configuration = CreateConfiguration(createExpirationIndex: false);
            configuration.ConnectionString = new MongoUrlBuilder(_connectionString) { W = 0 }.ToMongoUrl().Url;
            using var unacknowledgedServices = new ServiceCollection().AddMongoDistributedCache(configuration)
                .BuildServiceProvider();
            var reader = unacknowledgedServices.GetRequiredService<IDistributedCache>();

            Assert.Equal(new byte[] { 1 }, await reader.GetAsync("key", token));
            Assert.True((await ReadDocumentAsync("key"))["ExpiresAtUtc"].ToUniversalTime() > earlierExpiration);
        }

        [Fact]
        public async Task ExpiredEntriesAreMissesBeforeMongoRemovesThem()
        {
            using var services = CreateServices(createExpirationIndex: false);
            var cache = services.GetRequiredService<IDistributedCache>();
            var token = TestContext.Current.CancellationToken;
            var now = DateTime.UtcNow;
            await cache.SetAsync("key", [1], new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15),
                SlidingExpiration = TimeSpan.FromMinutes(5)
            }, token);

            Assert.InRange((await ReadDocumentAsync("key"))["ExpiresAtUtc"].ToUniversalTime(),
                now.AddMinutes(5), DateTime.UtcNow.AddMinutes(5).AddMilliseconds(1));

            var past = new BsonDateTime(now.AddMinutes(-1));
            await BackdateExpirationAsync("key", past.ToUniversalTime());
            Assert.Null(cache.Get("key"));
            await cache.RefreshAsync("key", token);
            Assert.Equal(past, (await ReadDocumentAsync("key"))["ExpiresAtUtc"]);
            using var indexes = await _collection.Indexes.ListAsync(token);
            Assert.Single(await indexes.ToListAsync(token));
        }

        [Fact]
        public async Task LegacyRecordsKeepTheirPayloadAndRelativeDeadline()
        {
            using var services = CreateServices();
            var cache = services.GetRequiredService<IDistributedCache>();
            var token = TestContext.Current.CancellationToken;
            var created = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                .AddMinutes(-1).ToOffset(TimeSpan.FromHours(5));
            var lifetime = TimeSpan.FromMinutes(15);
            await _collection.InsertOneAsync(LegacyEntry("old", created, relativeLifetime: lifetime),
                cancellationToken: token);

            Assert.Equal(new byte[] { 4, 2 }, await cache.GetAsync("old", token));
            var migrated = await ReadDocumentAsync("old");
            Assert.Equal(created.Add(lifetime).UtcDateTime, migrated["ExpiresAtUtc"].ToUniversalTime());
            Assert.False(migrated.Contains("AbsoluteExpirationRelativeToNow"));
            Assert.Equal(new byte[] { 4, 2 }, cache.Get("old"));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task DelayedRefreshCannotReviveAnExpiredEntry(bool legacy)
        {
            using var services = CreateServices(createExpirationIndex: false);
            var cache = services.GetRequiredService<IDistributedCache>();
            var token = TestContext.Current.CancellationToken;
            var sliding = TimeSpan.FromMinutes(5);
            var expiration = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                .AddSeconds(4);
            if (legacy)
            {
                await _collection.InsertOneAsync(LegacyEntry("key", expiration - sliding, sliding: sliding),
                    cancellationToken: token);
            }
            else
            {
                await cache.SetAsync("key", [1], new DistributedCacheEntryOptions { SlidingExpiration = sliding }, token);
                await BackdateExpirationAsync("key", expiration.UtcDateTime);
            }

            var failPoint = await DelayNextCommandAsync("update", 6500);
            var refresh = cache.RefreshAsync("key", token);
            try
            {
                await WaitForDelayedCommandAsync(failPoint);
                var timeUntilExpired = expiration.UtcDateTime.AddMilliseconds(50) - DateTime.UtcNow;
                if (timeUntilExpired > TimeSpan.Zero)
                    await Task.Delay(timeUntilExpired, token);
                if (!legacy)
                    Assert.Null(await cache.GetAsync("key", token));
                Assert.False(refresh.IsCompleted);

                await refresh;
                var entry = await ReadDocumentAsync("key");
                if (legacy)
                    Assert.False(entry.Contains("Version"));
                else
                    Assert.Equal(expiration.UtcDateTime, entry["ExpiresAtUtc"].ToUniversalTime());
                Assert.Null(await cache.GetAsync("key", token));
            }
            finally
            {
                await ClearCommandDelayAsync();
                await refresh;
            }
        }

        [Fact]
        public async Task LegacyEntriesWithoutExpirationRemainExpired()
        {
            using var services = CreateServices(createExpirationIndex: false);
            var cache = services.GetRequiredService<IDistributedCache>();
            var token = TestContext.Current.CancellationToken;
            await _collection.InsertOneAsync(LegacyEntry("old", DateTimeOffset.UtcNow.AddHours(-1)),
                cancellationToken: token);

            Assert.Null(cache.Get("old"));
            Assert.True((await ReadDocumentAsync("old"))["ExpiresAtUtc"].ToUniversalTime() < DateTime.UtcNow);
            Assert.Null(await cache.GetAsync("old", token));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task LegacyAbsoluteDeadlineTakesPriorityUntilFirstRead(bool relative)
        {
            using var services = CreateServices();
            var cache = services.GetRequiredService<IDistributedCache>();
            var token = TestContext.Current.CancellationToken;
            var created = DateTimeOffset.UtcNow.AddHours(-1);
            var lifetime = TimeSpan.FromHours(2);
            var absoluteDeadline = created.Add(lifetime);
            var sliding = TimeSpan.FromMinutes(5);
            await _collection.InsertOneAsync(LegacyEntry("old", created,
                absolute: relative ? null : absoluteDeadline,
                relativeLifetime: relative ? lifetime : null, sliding: sliding), cancellationToken: token);

            var beforeRead = DateTime.UtcNow;
            Assert.Equal(new byte[] { 4, 2 }, await cache.GetAsync("old", token));
            var entry = await ReadDocumentAsync("old");
            Assert.InRange(entry["ExpiresAtUtc"].ToUniversalTime(),
                beforeRead.Add(sliding), DateTime.UtcNow.Add(sliding).AddMilliseconds(1));
            Assert.Equal(WriteLegacyDate(absoluteDeadline), entry["AbsoluteExpiration"]);
        }

        [Fact]
        public async Task BackfillMakesUnreadLegacyDocumentsEligibleForTtl()
        {
            var token = TestContext.Current.CancellationToken;
            var now = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            var absoluteDeadline = now.AddMinutes(10);
            await _collection.InsertManyAsync(new[]
            {
                LegacyEntry("expired", now.AddHours(-1), relativeLifetime: TimeSpan.FromMinutes(10)),
                LegacyEntry("no-expiration", now.AddHours(-1)),
                LegacyEntry("active", now.AddHours(-1), absolute: absoluteDeadline, sliding: TimeSpan.FromMinutes(1))
            }, cancellationToken: token);
            using var services = CreateServices();
            var cache = services.GetRequiredService<IDistributedCache>();
            await cache.SetAsync("current", [1], new DistributedCacheEntryOptions(), token);

            var configuration = CreateConfiguration(createExpirationIndex: true);
            await MongoDistributedCacheMigration.BackfillLegacyExpirationAsync(configuration, token);
            var active = await ReadDocumentAsync("active");
            Assert.Equal(absoluteDeadline.UtcDateTime, active["ExpiresAtUtc"].ToUniversalTime());
            Assert.False(active.Contains("Version"));

            using var waitForTtl = CancellationTokenSource.CreateLinkedTokenSource(token);
            waitForTtl.CancelAfter(TimeSpan.FromSeconds(15));
            var expired = Builders<BsonDocument>.Filter.In("_id", new[] { "expired", "no-expiration" });
            while (await _collection.CountDocumentsAsync(expired, cancellationToken: waitForTtl.Token) > 0)
                await Task.Delay(100, waitForTtl.Token);

            await MongoDistributedCacheMigration.BackfillLegacyExpirationAsync(configuration, token);
            Assert.Equal(active, await ReadDocumentAsync("active"));
            Assert.False((await ReadDocumentAsync("current")).Contains("ExpiresAtUtc"));
            Assert.Equal(new byte[] { 4, 2 }, await cache.GetAsync("active", token));
        }

        public ValueTask InitializeAsync() => ValueTask.CompletedTask;

        public async ValueTask DisposeAsync()
        {
            try
            {
                await _client.DropDatabaseAsync(_database.DatabaseNamespace.DatabaseName);
            }
            finally
            {
                _client.Dispose();
            }
        }

        private ServiceProvider CreateServices(bool createExpirationIndex = true) => new ServiceCollection()
            .AddMongoDistributedCache(CreateConfiguration(createExpirationIndex)).BuildServiceProvider();

        private DistributedCacheMongoModuleConfiguration CreateConfiguration(bool createExpirationIndex) =>
            new DistributedCacheMongoModuleConfiguration
            {
                ConnectionString = _connectionString,
                CreateExpirationIndex = createExpirationIndex
            };

        private static BsonDocument LegacyEntry(string key, DateTimeOffset created, DateTimeOffset? absolute = null,
            TimeSpan? relativeLifetime = null, TimeSpan? sliding = null) => new BsonDocument
        {
            { "_id", key },
            { "Value", new BsonBinaryData(new byte[] { 4, 2 }) },
            { "AbsoluteExpiration", absolute.HasValue ? WriteLegacyDate(absolute.Value) : BsonNull.Value },
            { "AbsoluteExpirationRelativeToNow", WriteLegacyLifetime(relativeLifetime) },
            { "SlidingExpiration", WriteLegacyLifetime(sliding) },
            { "CreationDateTimeOffset", WriteLegacyDate(created) }
        };

        private static BsonArray WriteLegacyDate(DateTimeOffset value) =>
            new BsonArray { value.Ticks, (int)value.Offset.TotalMinutes };

        private static BsonValue WriteLegacyLifetime(TimeSpan? lifetime) => lifetime.HasValue
            ? new BsonString(lifetime.Value.ToString("c", CultureInfo.InvariantCulture))
            : BsonNull.Value;

        private Task<BsonDocument> ReadDocumentAsync(string key) => _collection
            .Find(Builders<BsonDocument>.Filter.Eq("_id", key))
            .SingleAsync(TestContext.Current.CancellationToken);

        private Task BackdateExpirationAsync(string key, DateTime expiration) => _collection.UpdateOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", key),
            Builders<BsonDocument>.Update.Set("ExpiresAtUtc", expiration),
            cancellationToken: TestContext.Current.CancellationToken);

        private Task<BsonDocument> DelayNextCommandAsync(string command, int blockTimeMs) =>
            _client.GetDatabase("admin").RunCommandAsync<BsonDocument>(new BsonDocument
            {
                { "configureFailPoint", "failCommand" },
                { "mode", new BsonDocument("times", 1) },
                { "data", new BsonDocument
                    {
                        { "failCommands", new BsonArray { command } },
                        { "blockConnection", true },
                        { "blockTimeMS", blockTimeMs }
                    }
                }
            }, cancellationToken: TestContext.Current.CancellationToken);

        private Task WaitForDelayedCommandAsync(BsonDocument failPoint) =>
            _client.GetDatabase("admin").RunCommandAsync<BsonDocument>(new BsonDocument
            {
                { "waitForFailPoint", "failCommand" },
                { "timesEntered", failPoint["count"].ToInt64() + 1 },
                { "maxTimeMS", 3500 }
            }, cancellationToken: TestContext.Current.CancellationToken);

        private Task ClearCommandDelayAsync() => _client.GetDatabase("admin").RunCommandAsync<BsonDocument>(
            new BsonDocument { { "configureFailPoint", "failCommand" }, { "mode", "off" } });
    }

    public sealed class MongoDbFixture : IAsyncLifetime
    {
        private readonly MongoDbContainer _container = new MongoDbBuilder("mongo:7.0.16")
            .WithCommand("--setParameter", "enableTestCommands=1", "--setParameter", "ttlMonitorSleepSecs=1")
            .Build();

        public string ConnectionString => _container.GetConnectionString();

        public async ValueTask InitializeAsync() => await _container.StartAsync(TestContext.Current.CancellationToken);

        public ValueTask DisposeAsync() => _container.DisposeAsync();
    }
}
