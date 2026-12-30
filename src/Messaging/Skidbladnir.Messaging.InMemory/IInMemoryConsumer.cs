using System.Threading;
using System.Threading.Tasks;

namespace Skidbladnir.Messaging.InMemory
{
    internal interface IInMemoryConsumer
    {
        Task Consume(string message, bool isEvent, CancellationToken cancellationToken = default);
    }

    internal interface IInMemoryConsumer<TMessage> : IInMemoryConsumer
        where TMessage : class, new()
    {
    }
}
