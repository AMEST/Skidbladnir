using System;

namespace Skidbladnir.Messaging.Abstractions
{
    /// <summary>
    ///     Thrown when the remote <see cref="IRequestHandler{TRequest,TResponse}" /> failed while
    ///     processing a Request/Response request.
    /// </summary>
    public sealed class RequestFailedException : Exception
    {
        /// <summary>
        ///     Creates a failure exception from the remote handler error.
        /// </summary>
        public RequestFailedException(string requestId, string remoteExceptionType, string message,
            Exception innerException = null)
            : base(message, innerException)
        {
            RequestId = requestId;
            RemoteExceptionType = remoteExceptionType;
        }

        /// <summary>Identifier of the failed request.</summary>
        public string RequestId { get; }

        /// <summary>Full type name of the exception thrown by the request handler.</summary>
        public string RemoteExceptionType { get; }
    }
}
