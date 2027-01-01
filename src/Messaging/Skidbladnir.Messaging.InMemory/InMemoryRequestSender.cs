using System.Threading;
using System.Threading.Tasks;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.InMemory
{
    internal sealed class InMemoryRequestSender : IRequestSender
    {
        private readonly InMemoryBus _bus;

        public InMemoryRequestSender(InMemoryBus bus)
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
