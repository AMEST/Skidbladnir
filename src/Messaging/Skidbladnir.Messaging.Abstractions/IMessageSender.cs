using System.Threading;
using System.Threading.Tasks;

namespace Skidbladnir.Messaging.Abstractions
{
    /// <summary>
    ///     Sends messages to the bus in two fire-and-forget delivery models: events (Pub/Sub) and
    ///     commands (Send/Receive).
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Choose the delivery model based on who must process the message and whether the caller
    ///         needs a result:
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             <description>
    ///                 <b>Pub/Sub event</b> (<see cref="PublishEventAsync{TEvent}" />): one message is
    ///                 broadcast to <b>every</b> subscriber of the event type in the current virtual host.
    ///                 There is no acknowledgement, retry or response. Use it for notifications,
    ///                 integration events, cache invalidation or fan-out to independent components.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 <b>Send/Receive command</b> (<see cref="SendCommandAsync{TCommand}" />): one
    ///                 message is queued for a target <c>virtualHost</c> and claimed by <b>one host</b>
    ///                 (competing consumers). Inside that host the bus invokes every local consumer of
    ///                 the command type. The caller does not wait for completion or receive a result;
    ///                 failed commands are retried/requeued by the bus. Use it for asynchronous work
    ///                 where the caller does not need an answer and handlers are idempotent.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 For synchronous request/reply where exactly one handler must run and the caller
    ///                 needs the returned value (or an error), use <see cref="IRequestSender" /> instead.
    ///                 A request is routed to a single handler on a single host and the response is
    ///                 delivered only to the requester that sent it.
    ///             </description>
    ///         </item>
    ///     </list>
    /// </remarks>
    public interface IMessageSender
    {
        /// <summary>
        ///     Publishes an event to every subscriber of <typeparamref name="TEvent" /> in the current
        ///     virtual host (Pub/Sub, one-to-many fan-out).
        /// </summary>
        /// <typeparam name="TEvent">Event payload type. The concrete runtime type name is used for routing.</typeparam>
        /// <param name="evt">Event payload.</param>
        /// <param name="token">Cancellation token.</param>
        /// <remarks>
        ///     The method completes when the event has been handed to the bus. It does not wait for
        ///     consumers, does not retry failed consumers and returns no result. If no subscriber is
        ///     listening, the event is dropped. Use this for facts that already happened; use
        ///     <see cref="SendCommandAsync{TCommand}" /> for work that must be executed once and
        ///     <see cref="IRequestSender.SendRequestAsync{TRequest,TResponse}" /> when an answer is needed.
        /// </remarks>
        Task PublishEventAsync<TEvent>(TEvent evt,
            CancellationToken token = default(CancellationToken))
            where TEvent : class, new();

        /// <summary>
        ///     Sends a command to a target virtual host for asynchronous Send/Receive processing by
        ///     one host.
        /// </summary>
        /// <typeparam name="TCommand">Command payload type. The concrete runtime type name is used for routing.</typeparam>
        /// <param name="command">Command payload.</param>
        /// <param name="virtualHost">
        ///     Target virtual host/service name that owns the command queue. Use <c>null</c> or an empty
        ///     string to target the current bus virtual host.
        /// </param>
        /// <param name="token">Cancellation token.</param>
        /// <remarks>
        ///     <para>
        ///         A command is claimed atomically by <b>one host</b> among all hosts consuming the same
        ///         command queue. On that host the current implementations invoke all local consumers of
        ///         <typeparamref name="TCommand" />; it is not a request/reply call and there is no
        ///         response channel.
        ///     </para>
        ///     <para>
        ///         Failed or cancelled commands can be requeued, which means a command can be processed
        ///         more than once after a failure/restart. Handlers must be idempotent. If you need a
        ///         result, one handler per request type and a timeout, use
        ///         <see cref="IRequestSender.SendRequestAsync{TRequest,TResponse}" /> instead.
        ///     </para>
        /// </remarks>
        Task SendCommandAsync<TCommand>(TCommand command, string virtualHost,
            CancellationToken token = default(CancellationToken))
            where TCommand : class, new();
    }
}
