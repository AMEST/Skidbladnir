using System;

namespace Skidbladnir.Messaging.MongoDB
{
    public class MongoDbBusModuleConfiguration
    {
        public string ConnectionString { get; set; }

        public string VirtualHost { get; set; }

        /// <summary>
        ///     Route events, commands and requests by <see cref="Type.FullName" /> instead of the short
        ///     <see cref="Type.Name" />. Disabled by default for backward compatibility with v2/v3 documents;
        ///     enable it on every producer and consumer of the same bus virtual host.
        /// </summary>
        public bool UseFullTypeNameRouting { get; set; }

        /// <summary>Polling interval for Request/Response replies and requests. Defaults to 100 ms.</summary>
        public TimeSpan RequestPollInterval { get; set; } = TimeSpan.FromMilliseconds(100);

        /// <summary>Time-to-live of a stored Request/Response reply. Defaults to 5 minutes.</summary>
        public TimeSpan RequestReplyTtl { get; set; } = TimeSpan.FromMinutes(5);

        /// <summary>Time-to-live of an unhandled Request/Response request document. Defaults to 24 hours.</summary>
        public TimeSpan RequestDocumentTtl { get; set; } = TimeSpan.FromHours(24);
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
