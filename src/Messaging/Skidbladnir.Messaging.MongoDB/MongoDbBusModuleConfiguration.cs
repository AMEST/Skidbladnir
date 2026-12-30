namespace Skidbladnir.Messaging.MongoDB
{
    public class MongoDbBusModuleConfiguration
    {
        public string ConnectionString { get; set; }

        public string VirtualHost { get; set; }
    }

    /// <summary>
    /// Alias for <see cref="MongoDbBusModuleConfiguration"/> using the acronym capitalization.
    /// </summary>
    public class MongoDBBusModuleConfiguration : MongoDbBusModuleConfiguration
    {
    }

    /// <summary>
    /// Alias for <see cref="MongoDbBusModuleConfiguration"/>.
    /// </summary>
    public class MongoBusModuleConfiguration : MongoDbBusModuleConfiguration
    {
    }
}
