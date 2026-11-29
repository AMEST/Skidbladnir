using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Skidbladnir.DataProtection.MongoDb
{
    internal sealed class DbXmlKey
    {
        [BsonId]
        public ObjectId Id { get; set; }

        // The v3 BSON constructor requires this field even for revocations without an id.
        [BsonIgnoreIfNull(false)]
        [BsonIgnoreIfDefault(false)]
        public string KeyId { get; set; }

        [BsonRequired]
        public string Key { get; set; }
    }
}
