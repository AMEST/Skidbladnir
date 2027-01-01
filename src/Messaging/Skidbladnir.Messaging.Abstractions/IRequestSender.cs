using System;
using System.Threading;
using System.Threading.Tasks;

namespace Skidbladnir.Messaging.Abstractions
{
    /// <summary>
    ///     Sends a request and waits for the response from exactly one
    ///     <see cref="IRequestHandler{TRequest,TResponse}" /> (Request/Response).
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Compare the three messaging models:
    ///     </para>
    ///     <list type="table">
    ///         <listheader>
    ///             <term>Model</term>
    ///             <description>Delivery, result and typical use</description>
    ///         </listheader>
    ///         <item>
    ///             <term>Pub/Sub</term>
    ///             <description>
    ///                 One-to-many broadcast; every subscriber gets a copy; no result and no retry.
    ///                 Best for events, notifications and fan-out.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <term>Command (Send/Receive)</term>
    ///             <description>
    ///                 One host claims the command, then all local consumers of that type run; no result;
    ///                 possible requeue/retry. Best for asynchronous background work.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <term>Request/Response</term>
    ///             <description>
    ///                 One handler on one host runs; the response goes only to the requester; supports
    ///                 cancellation and remote error propagation. Best for synchronous queries and
    ///                 operations that need a result. Only one handler per request type per process is
    ///                 allowed.
    ///             </description>
    ///         </item>
    ///     </list>
    /// </remarks>
    public interface IRequestSender
    {
        /// <summary>
        ///     Sends a request to a target virtual host, waits for the single response and returns it to
        ///     this caller only.
        /// </summary>
        /// <typeparam name="TRequest">Request payload type. The type name is used to route to the handler.</typeparam>
        /// <typeparam name="TResponse">Expected response payload type.</typeparam>
        /// <param name="request">Request payload.</param>
        /// <param name="virtualHost">
        ///     Target virtual host/service name that owns the request handler. Use <c>null</c> or an empty
        ///     string to target the current bus virtual host.
        /// </param>
        /// <param name="cancellationToken">
        ///     Cancellation token for waiting and sending the request. To limit the wait time, create a
        ///     token source with a deadline and link it with the application token:
        ///     <c>using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        ///     timeout.CancelAfter(TimeSpan.FromSeconds(5));</c> and pass <c>timeout.Token</c>.
        /// </param>
        /// <returns>The response returned by the single request handler.</returns>
        /// <exception cref="RequestFailedException">
        ///     Thrown when the request handler failed. Contains the remote exception type and message.
        /// </exception>
        /// <exception cref="OperationCanceledException">
        ///     Thrown when <paramref name="cancellationToken" /> is cancelled, including cancellation by a
        ///     caller-created timeout token.
        /// </exception>
        /// <remarks>
        ///     Use this method only when the caller needs the result. For fire-and-forget events use
        ///     <see cref="IMessageSender.PublishEventAsync{TEvent}" />; for background commands without
        ///     a response use <see cref="IMessageSender.SendCommandAsync{TCommand}" />. Request handlers
        ///     are registered with
        ///     <see cref="IMessageConsumerBuilder.AddRequestHandler{TRequest,TResponse,THandler}" />.
        ///     The bus does not impose its own timeout; waiting is controlled solely by
        ///     <paramref name="cancellationToken" />, matching standard .NET cancellation semantics.
        /// </remarks>
        Task<TResponse> SendRequestAsync<TRequest, TResponse>(
            TRequest request,
            string virtualHost,
            CancellationToken cancellationToken = default)
            where TRequest : class;
    }
}
