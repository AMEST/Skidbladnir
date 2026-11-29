using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;

namespace Skidbladnir.DataProtection.MongoDb
{
    internal sealed class XmlRepository : IXmlRepository
    {
        private const string DefaultKeyFieldName = nameof(DbXmlKey.Key);
        private const string CamelCaseKeyFieldName = "key";

        private readonly Lazy<IMongoCollection<DbXmlKey>> _collection;

        public XmlRepository(Func<IMongoCollection<DbXmlKey>> getCollection)
        {
            _collection = new Lazy<IMongoCollection<DbXmlKey>>(getCollection);
        }

        public IReadOnlyCollection<XElement> GetAllElements()
        {
            var collection = _collection.Value;
            var documentSerializer = (IBsonDocumentSerializer)collection.DocumentSerializer;
            if (!documentSerializer.TryGetMemberSerializationInfo(DefaultKeyFieldName, out var keyField))
                throw new InvalidOperationException("The MongoDB document serializer does not map DbXmlKey.Key.");

            // Data Protection exposes a synchronous repository and refreshes the key ring itself.
            return collection.Find(FilterDefinition<DbXmlKey>.Empty)
                .Project(CreateKeyProjection(keyField.ElementName))
                .ToEnumerable()
                .Select(document => ReadElement(document, keyField))
                .ToList();
        }

        internal static ProjectionDefinition<DbXmlKey, BsonDocument> CreateKeyProjection(string keyFieldName)
        {
            return new BsonDocument
            {
                [DefaultKeyFieldName] = 1,
                [CamelCaseKeyFieldName] = 1,
                [keyFieldName] = 1,
                ["_id"] = 0
            };
        }

        internal static XElement ReadElement(BsonDocument document, BsonSerializationInfo keyField)
        {
            var xml = document.GetValue(keyField.ElementName, BsonNull.Value);
            if (xml.IsBsonNull)
                xml = document.GetValue(DefaultKeyFieldName, BsonNull.Value);
            if (xml.IsBsonNull)
                xml = document.GetValue(CamelCaseKeyFieldName, BsonNull.Value);

            if (xml.IsBsonNull)
                throw new FormatException("The MongoDB Data Protection document is missing a key field containing XML.");

            return XElement.Parse((string)keyField.DeserializeValue(xml), LoadOptions.PreserveWhitespace);
        }

        public void StoreElement(XElement element, string friendlyName)
        {
            _collection.Value.InsertOne(new DbXmlKey
            {
                KeyId = element.Attribute("id")?.Value,
                Key = element.ToString(SaveOptions.DisableFormatting)
            });
        }
    }
}
