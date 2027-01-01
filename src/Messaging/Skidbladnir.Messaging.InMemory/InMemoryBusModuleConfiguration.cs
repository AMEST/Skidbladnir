using System;

namespace Skidbladnir.Messaging.InMemory
{
    public class InMemoryBusModuleConfiguration
    {
        public string VirtualHost { get; set; }

        /// <summary>
        ///     Route events, commands and requests by <see cref="Type.FullName" /> instead of the short
        ///     <see cref="Type.Name" />. Disabled by default for backward compatibility with existing keys;
        ///     enable it on every bus instance in the same process that must exchange messages.
        /// </summary>
        public bool UseFullTypeNameRouting { get; set; }
    }
}
