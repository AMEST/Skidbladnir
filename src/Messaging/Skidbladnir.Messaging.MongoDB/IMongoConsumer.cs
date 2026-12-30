using System.Threading;
using System.Threading.Tasks;

namespace Skidbladnir.Messaging.MongoDB
{
    internal interface IMongoConsumer
    {
        Task Consume(string message, bool isEvent, CancellationToken cancellationToken = default);
    }

    internal interface IMongoConsumer<TMessage> : IMongoConsumer
        where TMessage : class, new()
    {
    }
}
