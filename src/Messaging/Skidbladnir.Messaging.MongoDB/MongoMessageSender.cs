using System.Threading;
using System.Threading.Tasks;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.MongoDB
{
    internal class MongoMessageSender : IMessageSender
    {
        private readonly MongoBus _bus;

        public MongoMessageSender(MongoBus bus)
        {
            _bus = bus;
        }

        public Task PublishEventAsync<TEvent>(TEvent evt, CancellationToken token = default) where TEvent : class, new()
        {
            var messageType = evt.GetType();
            return _bus.PublishAsync(messageType, evt);
        }

        public Task SendCommandAsync<TCommand>(TCommand command, string virtualHost,
            CancellationToken token = default) where TCommand : class, new()
        {
            var messageType = command.GetType();
            return _bus.SendAsync(messageType, command, virtualHost);
        }
    }
}
