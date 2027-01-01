using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.IdGenerators;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;

namespace Skidbladnir.DataProtection.MongoDb.IntegrationTests
{
    // Keep the v3 BSON map and repository behavior here to verify both directions of a rolling upgrade.
    internal sealed class V3XmlRepository(IMongoCollection<V3XmlRepository.DbXmlKey> collection) : IXmlRepository
    {
        public static void RegisterClassMap()
        {
            BsonClassMap.RegisterClassMap<DbXmlKey>(map =>
            {
                map.AutoMap();
                map.MapProperty(x => x.Key).SetIsRequired(true);
                map.MapIdMember(x => x.Id)
                    .SetIdGenerator(StringObjectIdGenerator.Instance)
                    .SetSerializer(new StringSerializer(BsonType.ObjectId));
                map.MapCreator(x => new DbXmlKey(x.Id, x.KeyId, x.Key));
            });
        }

        public IReadOnlyCollection<XElement> GetAllElements() =>
            collection.AsQueryable().ToList().Select(key => XElement.Parse(key.Key)).ToList();

        public void StoreElement(XElement element, string friendlyName) =>
            collection.InsertOne(new DbXmlKey(string.Empty, element.Attribute("id")?.Value,
                element.ToString(SaveOptions.DisableFormatting)));

        internal sealed class DbXmlKey
        {
            public DbXmlKey(string id, string keyId, string key)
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
