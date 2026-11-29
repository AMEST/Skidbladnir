using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Skidbladnir.DataProtection.MongoDb
{
    internal sealed class DbXmlKey
    {
        internal const string KeyFieldName = "Key";

        [BsonId]
        public ObjectId Id { get; set; }

        [BsonElement("KeyId")]
        [BsonIgnoreIfNull(false)]
        [BsonIgnoreIfDefault(false)]
        public string KeyId { get; set; }

        [BsonElement(KeyFieldName)]
        [BsonRequired]
        public string Key { get; set; }
    }
}
