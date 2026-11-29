using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Skidbladnir.DataProtection.MongoDb
{
    internal sealed class XmlRepository : IXmlRepository
    {
        private const string LegacyKeyFieldName = "key";

        internal static readonly ProjectionDefinition<DbXmlKey, BsonDocument> KeyProjection = new BsonDocument
        {
            { DbXmlKey.KeyFieldName, 1 },
            { LegacyKeyFieldName, 1 },
            { "_id", 0 }
        };

        private readonly Lazy<IMongoCollection<DbXmlKey>> _collection;

        public XmlRepository(Func<IMongoCollection<DbXmlKey>> getCollection)
        {
            _collection = new Lazy<IMongoCollection<DbXmlKey>>(getCollection);
        }

        public IReadOnlyCollection<XElement> GetAllElements()
        {
            // Data Protection exposes a synchronous repository and refreshes the key ring itself.
            return _collection.Value.Find(FilterDefinition<DbXmlKey>.Empty)
                .Project(KeyProjection)
                .ToEnumerable()
                .Select(ReadElement)
                .ToList();
        }

        internal static XElement ReadElement(BsonDocument document)
        {
            var xml = document.GetValue(DbXmlKey.KeyFieldName, BsonNull.Value);
            if (xml.IsBsonNull)
                xml = document.GetValue(LegacyKeyFieldName, BsonNull.Value);

            if (!xml.IsString)
                throw new FormatException("The MongoDB Data Protection document must contain XML in 'Key' or 'key'.");

            return XElement.Parse(xml.AsString, LoadOptions.PreserveWhitespace);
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