using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using Xunit;

namespace Skidbladnir.DataProtection.MongoDb.Tests
{
    public class KeyStorageTests
    {
        static KeyStorageTests()
        {
            ConventionRegistry.Register(nameof(KeyStorageTests), new ConventionPack
            {
                new CamelCaseElementNameConvention(),
                new IgnoreIfNullConvention(true)
            }, type => type == typeof(DbXmlKey));
        }

        [Theory]
        [InlineData("example-key-id", "<key id=\"example-key-id\" />")]
        [InlineData(null, "<revocation />")]
        public void KeyDocumentsKeepLegacyBsonLayout(string keyId, string xml)
        {
            var legacy = new BsonDocument
            {
                { "_id", ObjectId.GenerateNewId() },
                { "KeyId", BsonValue.Create(keyId) },
                { "Key", xml }
            };

            var document = BsonSerializer.Deserialize<DbXmlKey>(legacy);

            Assert.Equal(legacy, document.ToBsonDocument());
        }

        [Fact]
        public void IndependentServiceProvidersCanConfigureKeyStorage()
        {
            using var first = CreateProvider("first");
            using var second = CreateProvider("second");

            Assert.NotSame(GetRepository(first), GetRepository(second));
        }

        private static ServiceProvider CreateProvider(string collectionName)
        {
            var services = new ServiceCollection();
            services.AddDataProtection().PersistKeysToMongoDb("mongodb://localhost/test", collectionName);
            return services.BuildServiceProvider();
        }

        private static IXmlRepository GetRepository(ServiceProvider services)
        {
            var options = services.GetRequiredService<IOptions<KeyManagementOptions>>();
            return Assert.IsType<XmlRepository>(options.Value.XmlRepository);
        }
    }
}
