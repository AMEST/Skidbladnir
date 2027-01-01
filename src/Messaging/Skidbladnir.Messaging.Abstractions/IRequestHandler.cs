using System.Threading;
using System.Threading.Tasks;

namespace Skidbladnir.Messaging.Abstractions
{
    /// <summary>
    ///     Handles a request sent with <see cref="IRequestSender.SendRequestAsync{TRequest,TResponse}" />
    ///     and returns a response to the caller that sent that specific request.
    /// </summary>
    /// <typeparam name="TRequest">Request payload type.</typeparam>
    /// <typeparam name="TResponse">Response payload type returned to the requester.</typeparam>
    /// <remarks>
    ///     <para>
    ///         This is the Request/Response counterpart of <see cref="IMessageConsumer{TMessage}" />.
    ///         Unlike an event (delivered to every subscriber) or a command (fire-and-forget, delivered
    ///         to every local consumer of the type on one host), a request is delivered to exactly one
    ///         registered request handler on one host and the returned value is sent back only to the
    ///         requester that created the request.
    ///     </para>
    ///     <para>
    ///         Register request handlers with
    ///         <see cref="IMessageConsumerBuilder.AddRequestHandler{TRequest,TResponse,THandler}" />.
    ///         Only one handler per request type is allowed in a process; duplicate registration fails.
    ///         If the handler throws, the exception message/type is returned to the caller as
    ///         <see cref="RequestFailedException" />. Waiting is cancelled by the caller's
    ///         <see cref="IRequestSender.SendRequestAsync{TRequest,TResponse}" />
    ///         <c>cancellationToken</c> (use a linked token source with <c>CancelAfter</c> for a timeout).
    ///     </para>
    ///     <para>
    ///         Use this interface when the caller needs a result or a confirmed outcome. Use
    ///         <see cref="IMessageConsumer{TMessage}" /> for Pub/Sub events and asynchronous commands
    ///         where no response is needed.
    ///     </para>
    /// </remarks>
    public interface IRequestHandler<in TRequest, TResponse>
        where TRequest : class
    {
        /// <summary>
        ///     Handles the request and returns the response for the caller.
        /// </summary>
        /// <param name="request">Deserialized request payload.</param>
        /// <param name="cancellationToken">
        ///     Cancellation token cancelled when the bus/host is stopping. The caller controls how long
        ///     it waits with the token passed to
        ///     <see cref="IRequestSender.SendRequestAsync{TRequest,TResponse}" />.
        /// </param>
        /// <returns>Response payload returned only to the requester.</returns>
        Task<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken);
    }
}
