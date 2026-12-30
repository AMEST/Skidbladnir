using System.Threading;
using System.Threading.Tasks;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.MongoDB.Tests
{
    public sealed class EchoRequest
    {
        public string Value { get; set; }
    }

    public sealed class EchoResponse
    {
        public string Value { get; set; }
    }

    public sealed class EchoHandler : IRequestHandler<EchoRequest, EchoResponse>
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public Task<EchoResponse> HandleAsync(EchoRequest request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return Task.FromResult(new EchoResponse { Value = $"Echo:{request.Value}" });
        }
    }

    public sealed class OtherEchoHandler : IRequestHandler<EchoRequest, EchoResponse>
    {
        public Task<EchoResponse> HandleAsync(EchoRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new EchoResponse { Value = "other" });
    }

    public sealed class FailingRequest
    {
        public string Value { get; set; }
    }

    public sealed class FailingHandler : IRequestHandler<FailingRequest, EchoResponse>
    {
        public Task<EchoResponse> HandleAsync(FailingRequest request, CancellationToken cancellationToken) =>
            throw new System.InvalidOperationException("boom");
    }
}
