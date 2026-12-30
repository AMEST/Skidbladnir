using System;
using MongoDB.Bson.Serialization.Attributes;

namespace Skidbladnir.Locking.MongoDB
{
    [BsonIgnoreExtraElements]
    internal sealed class LockDocument
    {
        [BsonId]
        public string Id { get; set; }

        public string Owner { get; set; }

        public DateTime ExpiresAtUtc { get; set; }
    }
}
