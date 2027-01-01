using System.Threading;
using System.Threading.Tasks;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.Redis
{
    internal sealed class RedisRequestSender : IRequestSender
    {
        private readonly RedisBus _bus;

        public RedisRequestSender(RedisBus bus)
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
