using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using Xunit;

namespace Skidbladnir.Caching.Distributed.MongoDB.Tests
{
    public class MongoDbCacheTests : IAsyncLifetime
    {
        private readonly MongoClient _client;
        private readonly IMongoDatabase _database;
        private readonly IMongoCollection<BsonDocument> _collection;
        private readonly string _connectionString;

        public MongoDbCacheTests()
        {
            var url = new MongoUrlBuilder(Environment.GetEnvironmentVariable(MongoFactAttribute.ConnectionStringVariable))
            {
                DatabaseName = $"skidbladnir_cache_tests_{Guid.NewGuid():N}"
            }.ToMongoUrl();
            _connectionString = url.ToString();
            _client = new MongoClient(url);
            _database = _client.GetDatabase(url.DatabaseName);
            _collection = _database.GetCollection<BsonDocument>("DistributedCache");
        }

        [MongoFact]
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

        [MongoFact]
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

        [MongoFact]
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

        [MongoFact]
        public async Task LegacyRecordsKeepTheirPayloadAndRelativeDeadline()
        {
            using var services = CreateServices();
            var cache = services.GetRequiredService<IDistributedCache>();
            var token = TestContext.Current.CancellationToken;
            var created = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                .AddMinutes(-1).ToOffset(TimeSpan.FromHours(5));
            var lifetime = TimeSpan.FromMinutes(15);
            await _collection.InsertOneAsync(new BsonDocument
            {
                { "_id", "old" },
                { "Value", new BsonBinaryData(new byte[] { 4, 2 }) },
                { "AbsoluteExpiration", BsonNull.Value },
                { "AbsoluteExpirationRelativeToNow", lifetime.ToString("c", CultureInfo.InvariantCulture) },
                { "SlidingExpiration", BsonNull.Value },
                { "CreationDateTimeOffset", new BsonArray { created.Ticks, (int)created.Offset.TotalMinutes } }
            }, cancellationToken: token);

            Assert.Equal(new byte[] { 4, 2 }, await cache.GetAsync("old", token));
            var migrated = await ReadDocumentAsync("old");
            Assert.Equal(created.Add(lifetime).UtcDateTime, migrated["ExpiresAtUtc"].ToUniversalTime());
            Assert.False(migrated.Contains("AbsoluteExpirationRelativeToNow"));
            Assert.Equal(new byte[] { 4, 2 }, cache.Get("old"));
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
            .AddMongoDistributedCache(new DistributedCacheMongoModuleConfiguration
            {
                ConnectionString = _connectionString,
                CreateExpirationIndex = createExpirationIndex
            }).BuildServiceProvider();

        private Task<BsonDocument> ReadDocumentAsync(string key) => _collection
            .Find(Builders<BsonDocument>.Filter.Eq("_id", key))
            .SingleAsync(TestContext.Current.CancellationToken);

        private Task BackdateExpirationAsync(string key, DateTime expiration) => _collection.UpdateOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", key),
            Builders<BsonDocument>.Update.Set("ExpiresAtUtc", expiration),
            cancellationToken: TestContext.Current.CancellationToken);
    }

    public sealed class MongoFactAttribute : FactAttribute
    {
        public const string ConnectionStringVariable = "SKIDBLADNIR_TEST_MONGODB";

        public MongoFactAttribute(
            [CallerFilePath] string sourceFilePath = null,
            [CallerLineNumber] int sourceLineNumber = 0) : base(sourceFilePath, sourceLineNumber)
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionStringVariable)))
                Skip = $"Set {ConnectionStringVariable} to run MongoDB integration tests.";
        }
    }
}
