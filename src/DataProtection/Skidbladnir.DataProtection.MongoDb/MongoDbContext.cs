using System;
using MongoDB.Driver;

namespace Skidbladnir.DataProtection.MongoDb
{
    internal sealed class MongoDbContext : IDisposable
    {
        private readonly MongoClient _client;

        public MongoDbContext(DataProtectionMongoModuleConfiguration configuration)
        {
            var url = MongoUrl.Create(configuration.ConnectionString);
            var collectionName = configuration.CollectionName ?? DataProtectionMongoModuleConfiguration.DefaultCollectionName;
            _client = new MongoClient(url);
            try
            {
                Collection = _client.GetDatabase(url.DatabaseName).GetCollection<DbXmlKey>(collectionName);
            }
            catch
            {
                _client.Dispose();
                throw;
            }
        }

        public IMongoCollection<DbXmlKey> Collection { get; }

        public void Dispose()
        {
            _client.Dispose();
        }
    }
}