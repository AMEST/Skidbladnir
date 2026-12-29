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
using MongoDB.Bson.Serialization.IdGenerators;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using Skidbladnir.Modules;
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
            }, type => type == typeof(DbXmlKey) || type == typeof(V3DbXmlKey));

            BsonClassMap.RegisterClassMap<V3DbXmlKey>(map =>
            {
                map.AutoMap();
                map.MapProperty(x => x.Key).SetIsRequired(true);
                map.MapIdMember(x => x.Id)
                    .SetIdGenerator(StringObjectIdGenerator.Instance)
                    .SetSerializer(new StringSerializer(BsonType.ObjectId));
                map.MapCreator(x => new V3DbXmlKey(x.Id, x.KeyId, x.Key));
            });

            var services = new ServiceCollection();
            services.AddDataProtection().PersistKeysToMongoDb("mongodb://localhost/test");

            // Application startup can register more conventions before the first key operation.
            ConventionRegistry.Register($"{nameof(KeyStorageTests)}.Late", new ConventionPack
            {
                new MemberNameElementNameConvention()
            }, type => type == typeof(DbXmlKey) || type == typeof(V3DbXmlKey));
        }

        [Theory]
        [InlineData("example-key-id", "<key id=\"example-key-id\" />")]
        [InlineData(null, "<revocation />")]
        public void V3CanReadNewDocumentsAfterAnotherConventionIsRegistered(string keyId, string xml)
        {
            var id = ObjectId.GenerateNewId();
            var document = new DbXmlKey
            {
                Id = id,
                KeyId = keyId,
                Key = xml
            }.ToBsonDocument();

            var key = BsonSerializer.Deserialize<V3DbXmlKey>(document);

            Assert.Equal(id.ToString(), key.Id);
            Assert.Equal(keyId, key.KeyId);
            Assert.Equal(xml, key.Key);
            Assert.Equal(BsonValue.Create(keyId), document["keyId"]);
        }

        [Theory]
        // Fixtures serialized by the v3 class map with the camel-case convention.
        [InlineData("""{ "keyId": "old-key", "key": "<key id=\"old-key\"/>", "_id": { "$oid": "6b0c51f0b630e80fbb1d05de" } }""",
            """<key id="old-key"/>""")]
        [InlineData("""{ "keyId": null, "key": "<revocation/>", "_id": { "$oid": "6b0c51f0b630e80fbb1d05df" } }""",
            "<revocation/>")]
        public void ReadsDocumentsWrittenWithTheV3CamelCaseConvention(string bson, string xml)
        {
            var element = XmlRepository.ReadElement(BsonDocument.Parse(bson), KeyField("Key"));

            Assert.True(XNode.DeepEquals(XElement.Parse(xml), element));
        }

        [Theory]
        [InlineData("key", "Key")]
        [InlineData("storedXml", "storedXml")]
        public void ReadsXmlFromMappedOrDefaultField(string keyFieldName, string storedFieldName)
        {
            var document = new BsonDocument(storedFieldName, "<revocation/>");

            var element = XmlRepository.ReadElement(document, KeyField(keyFieldName));

            Assert.Equal("revocation", element.Name.LocalName);
        }

        [Fact]
        public void ReadProjectionIncludesMappedAndLegacyXmlFields()
        {
            var serializer = BsonSerializer.LookupSerializer<DbXmlKey>();
            var projection = XmlRepository.CreateKeyProjection("storedXml").Render(
                new RenderArgs<DbXmlKey>(serializer, BsonSerializer.SerializerRegistry, renderForFind: true));

            Assert.Equal(new BsonDocument { { "Key", 1 }, { "key", 1 }, { "storedXml", 1 }, { "_id", 0 } },
                projection.Document);
        }

        [Fact]
        public void RejectsDocumentsWithoutXml()
        {
            Assert.Throws<FormatException>(() => XmlRepository.ReadElement(new BsonDocument(), KeyField("key")));
        }

        [Fact]
        public void IndependentServiceProvidersCanConfigureKeyStorage()
        {
            using var first = CreateProvider("first");
            using var second = CreateProvider("second");

            Assert.NotSame(GetRepository(first), GetRepository(second));
        }

        [Fact]
        public void DirectRegistrationEnablesDataProtectionWithMongoKeyStorage()
        {
            var services = new ServiceCollection();
            services.AddDataProtectionMongoDb("mongodb://localhost/test");
            using var provider = services.BuildServiceProvider();

            Assert.NotNull(provider.GetRequiredService<IDataProtectionProvider>());
            GetRepository(provider);
        }

        [Fact]
        public void ModuleRegistrationEnablesDataProtectionWithMongoKeyStorage()
        {
            var services = new ServiceCollection();
            services.AddSkidbladnirModules<DataProtectionMongoModule>(modules =>
                modules.Add(new DataProtectionMongoModuleConfiguration
                {
                    ConnectionString = "mongodb://localhost/test"
                }));
            using var provider = services.BuildServiceProvider();

            Assert.NotNull(provider.GetRequiredService<IDataProtectionProvider>());
            GetRepository(provider);
        }

        [Fact]
        public void RejectsMissingConnectionString()
        {
            var services = new ServiceCollection();

            Assert.Throws<ArgumentException>(() => services.AddDataProtectionMongoDb(" "));
            Assert.Throws<ArgumentException>(() =>
                services.AddDataProtectionMongoDb(new DataProtectionMongoModuleConfiguration()));
        }

        private static BsonSerializationInfo KeyField(string name) =>
            new(name, StringSerializer.Instance, typeof(string));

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

        private sealed class V3DbXmlKey
        {
            public V3DbXmlKey(string id, string keyId, string key)
            {
                Id = id;
                KeyId = keyId;
                Key = key;
            }

            public string Id { get; internal set; }
            public string KeyId { get; internal set; }
            public string Key { get; internal set; }
        }
    }
}
