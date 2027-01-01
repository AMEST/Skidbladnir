using System;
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

    internal interface IInMemoryRequestConsumer
    {
        Type GetRequestType();

        Task<string> HandleAsync(string requestPayload, CancellationToken cancellationToken = default);
    }
}
