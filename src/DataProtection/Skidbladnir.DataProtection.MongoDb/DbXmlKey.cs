using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Skidbladnir.DataProtection.MongoDb
{
    internal sealed class DbXmlKey
    {
        [BsonId]
        public ObjectId Id { get; set; }

        [BsonElement("KeyId")]
        [BsonIgnoreIfNull(false)]
        [BsonIgnoreIfDefault(false)]
        public string KeyId { get; set; }

        [BsonElement("Key")]
        [BsonRequired]
        public string Key { get; set; }
    }
}