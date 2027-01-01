using System;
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

    public sealed class SlowEchoRequest
    {
        public string Value { get; set; }
        public int DelayMs { get; set; }
    }

    public sealed class SlowEchoHandler : IRequestHandler<SlowEchoRequest, EchoResponse>
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public async Task<EchoResponse> HandleAsync(SlowEchoRequest request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            await Task.Delay(request.DelayMs, cancellationToken);
            return new EchoResponse { Value = $"Echo:{request.Value}" };
        }
    }

    public sealed class BlockingRequest
    {
        public string Value { get; set; }
    }

    public sealed class BlockingRequestHandler : IRequestHandler<BlockingRequest, EchoResponse>
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Canceled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<EchoResponse> HandleAsync(BlockingRequest request, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                Entered.TrySetResult();
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    Canceled.TrySetResult();
                    throw;
                }
            }

            return new EchoResponse { Value = $"Echo:{request.Value}" };
        }
    }
}
