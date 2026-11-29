using System;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Driver;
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
            Assert.True(XNode.DeepEquals(XElement.Parse(xml), XmlRepository.ReadElement(legacy)));
        }

        [Theory]
        // Fixtures serialized by the v3 class map with the camel-case convention.
        [InlineData("""{ "keyId": "old-key", "key": "<key id=\"old-key\"/>", "_id": { "$oid": "6b0c51f0b630e80fbb1d05de" } }""",
            """<key id="old-key"/>""")]
        [InlineData("""{ "keyId": null, "key": "<revocation/>", "_id": { "$oid": "6b0c51f0b630e80fbb1d05df" } }""",
            "<revocation/>")]
        public void ReadsDocumentsWrittenWithTheV3CamelCaseConvention(string bson, string xml)
        {
            var element = XmlRepository.ReadElement(BsonDocument.Parse(bson));

            Assert.True(XNode.DeepEquals(XElement.Parse(xml), element));
        }

        [Fact]
        public void ReadProjectionIncludesBothXmlFields()
        {
            var serializer = BsonSerializer.LookupSerializer<DbXmlKey>();
            var projection = XmlRepository.KeyProjection.Render(
                new RenderArgs<DbXmlKey>(serializer, BsonSerializer.SerializerRegistry, renderForFind: true));

            Assert.Equal(new BsonDocument { { "Key", 1 }, { "key", 1 }, { "_id", 0 } }, projection.Document);
        }

        [Fact]
        public void RejectsDocumentsWithoutXml()
        {
            Assert.Throws<FormatException>(() => XmlRepository.ReadElement(new BsonDocument()));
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
