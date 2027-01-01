using System;

namespace Skidbladnir.Messaging.Redis
{
    public class RedisBusModuleConfiguration
    {
        public string ConnectionString { get; set; }

        public string VirtualHost { get; set; }

        /// <summary>
        ///     Route events, commands and requests by <see cref="Type.FullName" /> instead of the short
        ///     <see cref="Type.Name" />. Disabled by default for backward compatibility with v2/v3 wire
        ///     keys; enable it on every producer and consumer of the same bus virtual host.
        /// </summary>
        public bool UseFullTypeNameRouting { get; set; }

        /// <summary>Polling interval for Request/Response reply keys. Defaults to 100 ms.</summary>
        public TimeSpan RequestPollInterval { get; set; } = TimeSpan.FromMilliseconds(100);

        /// <summary>Time-to-live of a Request/Response reply key. Defaults to 5 minutes.</summary>
        public TimeSpan RequestReplyTtl { get; set; } = TimeSpan.FromMinutes(5);
    }
}
