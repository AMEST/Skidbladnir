using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.InMemory
{
    internal sealed class InMemoryRequestConsumer<TMessage, TResponse, TConsumer> : IInMemoryRequestConsumer
        where TMessage : class
        where TConsumer : class, IRequestHandler<TMessage, TResponse>
    {
        private readonly TConsumer _handler;

        public InMemoryRequestConsumer(TConsumer handler)
        {
            _handler = handler;
        }

        public Type GetRequestType() => typeof(TMessage);

        public async Task<string> HandleAsync(string requestPayload, CancellationToken cancellationToken = default)
        {
            var request = JsonSerializer.Deserialize<TMessage>(requestPayload);
            var response = await _handler.HandleAsync(request, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Serialize(response);
        }
    }
}
