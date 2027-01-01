using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Skidbladnir.Messaging.Abstractions;
using Skidbladnir.Messaging.Redis.Sample.Entities;

namespace Skidbladnir.Messaging.Redis.Sample.Consumers
{
    /// <summary>
    /// Request/Response handler. It is registered separately from IMessageConsumer&lt;T&gt; and is
    /// invoked only by SendRequestAsync for GetDateTimeRequest.
    /// </summary>
    public class GetDateTimeRequestHandler : IRequestHandler<GetDateTimeRequest, DateTimeResponse>
    {
        private readonly ILogger<GetDateTimeRequestHandler> _logger;

        public GetDateTimeRequestHandler(ILogger<GetDateTimeRequestHandler> logger)
        {
            _logger = logger;
        }

        public Task<DateTimeResponse> HandleAsync(GetDateTimeRequest request, CancellationToken cancellationToken)
        {
            _logger.LogInformation("Handling request from {RequestedBy}", request.RequestedBy);
            return Task.FromResult(new DateTimeResponse
            {
                Date = DateTime.UtcNow,
                HandledBy = Environment.MachineName
            });
        }
    }
}
