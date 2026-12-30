using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.MongoDB
{
    internal sealed class MongoRequestConsumer<TRequest, TResponse, THandler> : IMongoRequestConsumer
        where TRequest : class
        where THandler : class, IRequestHandler<TRequest, TResponse>
    {
        private readonly THandler _handler;

        public MongoRequestConsumer(THandler handler)
        {
            _handler = handler;
        }

        public Type GetRequestType() => typeof(TRequest);

        public async Task<string> HandleAsync(string requestPayload, CancellationToken cancellationToken = default)
        {
            var request = JsonSerializer.Deserialize<TRequest>(requestPayload);
            var response = await _handler.HandleAsync(request, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Serialize(response);
        }
    }
}
