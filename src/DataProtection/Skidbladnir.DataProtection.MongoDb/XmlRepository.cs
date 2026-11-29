using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using MongoDB.Driver;

namespace Skidbladnir.DataProtection.MongoDb
{
    internal sealed class XmlRepository : IXmlRepository
    {
        private readonly Lazy<IMongoCollection<DbXmlKey>> _collection;

        public XmlRepository(Func<IMongoCollection<DbXmlKey>> getCollection)
        {
            _collection = new Lazy<IMongoCollection<DbXmlKey>>(getCollection);
        }

        public IReadOnlyCollection<XElement> GetAllElements()
        {
            // Data Protection exposes a synchronous repository and refreshes the key ring itself.
            return _collection.Value.Find(FilterDefinition<DbXmlKey>.Empty)
                .Project(key => key.Key)
                .ToEnumerable()
                .Select(xml => XElement.Parse(xml, LoadOptions.PreserveWhitespace))
                .ToList();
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