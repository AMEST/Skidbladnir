using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using Testcontainers.MongoDb;
using Xunit;

namespace Skidbladnir.DataProtection.MongoDb.IntegrationTests
{
    [Trait("Category", "Integration")]
    public class KeyStorageIntegrationTests
    {
        private const string Image = "mongo:7.0.16";
        private const string DatabaseName = "data_protection_tests";
        private const string SkipInCi = "MongoDB integration tests run locally with Docker.";

        static KeyStorageIntegrationTests()
        {
            var xmlConvention = new DelegateMemberMapConvention("XML as BSON Symbol", member =>
            {
                if (member.MemberName == "Key")
                    member.SetSerializer(new StringSerializer(BsonType.Symbol));
            });
            ConventionRegistry.Register("Key representation", new ConventionPack { xmlConvention },
                type => type.Assembly == typeof(IocExtensions).Assembly || type == typeof(V3XmlRepository.DbXmlKey));

            V3XmlRepository.RegisterClassMap();
            new ServiceCollection().AddDataProtectionMongoDb($"mongodb://localhost/{DatabaseName}");

            // Model an application that registers camelCase after registering Data Protection.
            ConventionRegistry.Register(nameof(KeyStorageIntegrationTests),
                new ConventionPack { new CamelCaseElementNameConvention() },
                type => type.Assembly == typeof(IocExtensions).Assembly || type == typeof(V3XmlRepository.DbXmlKey));
        }

        public static bool IsCi => string.Equals(Environment.GetEnvironmentVariable("CI"), "true",
            StringComparison.OrdinalIgnoreCase);

        [Theory(Skip = SkipInCi, SkipWhen = nameof(IsCi))]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ExchangesKeysAndRevocationsWithV3(bool reuseClient)
        {
            await using var mongo = new MongoDbBuilder(Image).Build();
            await mongo.StartAsync(TestContext.Current.CancellationToken);
            var endpoint = new UriBuilder(mongo.GetConnectionString()) { Path = DatabaseName };
            endpoint.Query += "&authSource=admin";
            var url = endpoint.Uri.AbsoluteUri;
            using var client = new MongoClient(url);
            var database = client.GetDatabase(DatabaseName);
            var plaintext = new byte[] { 1, 2, 3 };

            using (var v3Writer = CreateV3Provider(database, "v3_keys"))
            using (var currentReader = CreateProvider(database, url, "v3_keys", reuseClient))
            {
                var ciphertext = GetProtector(v3Writer).Protect(plaintext);
                var stored = await database.GetCollection<BsonDocument>("v3_keys")
                    .Find(FilterDefinition<BsonDocument>.Empty).SingleAsync(TestContext.Current.CancellationToken);
                Assert.Equal(BsonType.Symbol, stored["Key"].BsonType);
                Assert.Equal(plaintext, GetProtector(currentReader).Unprotect(ciphertext));
            }

            using (var currentWriter = CreateProvider(database, url, "current_keys", reuseClient))
            using (var v3Reader = CreateV3Provider(database, "current_keys"))
            {
                var ciphertext = GetProtector(currentWriter).Protect(plaintext);
                Assert.Equal(plaintext, GetProtector(v3Reader).Unprotect(ciphertext));

                var manager = currentWriter.GetRequiredService<IKeyManager>();
                manager.RevokeAllKeys(DateTimeOffset.UtcNow.AddMinutes(1), "Integration test");
            }

            using var v3AfterRevocation = CreateV3Provider(database, "current_keys");
            Assert.True(Assert.Single(v3AfterRevocation.GetRequiredService<IKeyManager>().GetAllKeys()).IsRevoked);
        }

        [Fact(Skip = SkipInCi, SkipWhen = nameof(IsCi))]
        public async Task ReadsBothBsonFieldNamesFromTheSameCollection()
        {
            await using var mongo = new MongoDbBuilder(Image).Build();
            var cancellationToken = TestContext.Current.CancellationToken;
            await mongo.StartAsync(cancellationToken);
            var url = mongo.GetConnectionString();
            using var client = new MongoClient(url);
            var database = client.GetDatabase(DatabaseName);
            const string collectionName = "mixed_keys";
            await database.GetCollection<BsonDocument>(collectionName).InsertManyAsync(new[]
            {
                new BsonDocument { { "KeyId", "legacy" }, { "Key", "<key id='legacy' />" } },
                new BsonDocument { { "keyId", BsonNull.Value }, { "key", "<revocation />" } }
            }, cancellationToken: cancellationToken);

            using var provider = CreateProvider(database, url, collectionName, reuseClient: true);
            var repository = provider.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlRepository;

            var names = repository.GetAllElements().Select(element => element.Name.LocalName).Order().ToArray();
            Assert.Equal(new[] { "key", "revocation" }, names);
        }

        private static ServiceProvider CreateProvider(IMongoDatabase database, string url, string collectionName,
            bool reuseClient)
        {
            var builder = new ServiceCollection().AddDataProtection();
            if (reuseClient)
                builder.PersistKeysToMongoDb(database, collectionName);
            else
                builder.PersistKeysToMongoDb(url, collectionName);

            return builder.Services.BuildServiceProvider();
        }

        private static ServiceProvider CreateV3Provider(IMongoDatabase database, string collectionName)
        {
            var builder = new ServiceCollection().AddDataProtection();
            builder.Services.Configure<KeyManagementOptions>(options =>
                options.XmlRepository = new V3XmlRepository(database.GetCollection<V3XmlRepository.DbXmlKey>(collectionName)));
            return builder.Services.BuildServiceProvider();
        }

        private static IDataProtector GetProtector(IServiceProvider services) =>
            services.GetRequiredService<IDataProtectionProvider>().CreateProtector(nameof(KeyStorageIntegrationTests));
    }
}
