using System.Threading;
using System.Threading.Tasks;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.MongoDB
{
    internal sealed class MongoRequestSender : IRequestSender
    {
        private readonly MongoBus _bus;

        public MongoRequestSender(MongoBus bus)
        {
            _bus = bus;
        }

        public Task<TResponse> SendRequestAsync<TRequest, TResponse>(TRequest request, string virtualHost,
            CancellationToken cancellationToken = default)
            where TRequest : class
        {
            return _bus.SendRequestAsync<TRequest, TResponse>(request, virtualHost, cancellationToken);
        }
    }
}
