using System;

namespace Skidbladnir.Messaging.Abstractions
{
    /// <summary>
    ///     Registers fire-and-forget consumers and request handlers for a message bus.
    /// </summary>
    public interface IMessageConsumerBuilder
    {
        /// <summary>
        ///     Registers a message consumer for events (Pub/Sub) and commands (Send/Receive).
        /// </summary>
        /// <typeparam name="T">Consumer type implementing one or more <see cref="IMessageConsumer{TMessage}" /> interfaces.</typeparam>
        /// <remarks>
        ///     The consumer can be invoked for published events (every subscriber receives a copy) and
        ///     for commands (all local consumers of the command type are invoked on the host that claims
        ///     the command). It is not used for Request/Response; use
        ///     <see cref="AddRequestHandler{TRequest,TResponse,THandler}" /> for that.
        /// </remarks>
        IMessageConsumerBuilder AddConsumer<T>();

        /// <summary>
        ///     Registers a message consumer by runtime type.
        /// </summary>
        /// <param name="consumerType">Consumer type implementing one or more <see cref="IMessageConsumer{TMessage}" /> interfaces.</param>
        IMessageConsumerBuilder AddConsumer(Type consumerType);

        /// <summary>
        ///     Registers the single handler for a Request/Response request type.
        /// </summary>
        /// <typeparam name="TRequest">Request payload type.</typeparam>
        /// <typeparam name="TResponse">Response payload type returned to the requester.</typeparam>
        /// <typeparam name="THandler">Handler implementation type.</typeparam>
        /// <remarks>
        ///     Request handlers use a separate queue and are <b>not</b> registered as
        ///     <see cref="IMessageConsumer{TMessage}" />, so ordinary event/command processing never
        ///     invokes them. A request type may have only one registered handler in a process;
        ///     registering a second handler for the same request type throws
        ///     <see cref="InvalidOperationException" />. Use this for Request/Response; use
        ///     <see cref="AddConsumer{T}" /> for Pub/Sub events and asynchronous commands.
        /// </remarks>
        IMessageConsumerBuilder AddRequestHandler<TRequest, TResponse, THandler>()
            where TRequest : class
            where THandler : class, IRequestHandler<TRequest, TResponse>;
    }
}
