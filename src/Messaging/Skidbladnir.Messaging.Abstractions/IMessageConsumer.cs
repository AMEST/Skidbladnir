using System.Threading;
using System.Threading.Tasks;

namespace Skidbladnir.Messaging.Abstractions
{
    /// <summary>
    ///     Handles fire-and-forget messages delivered by the bus: events from
    ///     <see cref="IMessageSender.PublishEventAsync{TEvent}" /> (Pub/Sub) and commands from
    ///     <see cref="IMessageSender.SendCommandAsync{TCommand}" /> (Send/Receive).
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The same consumer interface is used for both fire-and-forget models, but their delivery
    ///         semantics differ:
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             <description>
    ///                 <b>Event (Pub/Sub):</b> every registered consumer of the event type receives its
    ///                 own copy. Failures are logged and are not retried; there is no response.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 <b>Command (Send/Receive):</b> one host claims the command, then all local
    ///                 consumers of the command type are invoked. Failures/cancellation can requeue the
    ///                 command, so <see cref="ConsumeAsync" /> should be idempotent. The caller does not
    ///                 receive a result from this handler.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 For request/reply with a single handler, a return value and a caller timeout, implement
    ///                 <see cref="IRequestHandler{TRequest,TResponse}" /> instead of this interface.
    ///             </description>
    ///         </item>
    ///     </list>
    /// </remarks>
    public interface IMessageConsumer<in TMessage> where TMessage : class, new()
    {
        /// <summary>
        ///     Processes an event or command delivered by the bus.
        /// </summary>
        /// <param name="message">Deserialized message payload.</param>
        /// <param name="token">Cancellation token cancelled when the bus/host is stopping.</param>
        /// <remarks>
        ///     This method has no return value. To answer a specific caller, use
        ///     <see cref="IRequestHandler{TRequest,TResponse}" /> and
        ///     <see cref="IRequestSender.SendRequestAsync{TRequest,TResponse}" />.
        /// </remarks>
        Task ConsumeAsync(TMessage message, CancellationToken token);
    }
}
