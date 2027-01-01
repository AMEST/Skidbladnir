using System;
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

    internal interface IMongoRequestConsumer
    {
        Type GetRequestType();

        Task<string> HandleAsync(string requestPayload, CancellationToken cancellationToken = default);
    }
}
