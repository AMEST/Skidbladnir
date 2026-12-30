using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.InMemory
{
    internal class InMemoryMessageConsumerBuilder : IMessageConsumerBuilder
    {
        private readonly IServiceCollection _services;
        private readonly HashSet<Type> _requestTypes = new();

        public InMemoryMessageConsumerBuilder(IServiceCollection services)
        {
            _services = services;
        }

        public IMessageConsumerBuilder AddConsumer<T>()
        {
            return AddConsumer(typeof(T));
        }

        public IMessageConsumerBuilder AddConsumer(Type consumerType)
        {
            _services.TryAddSingleton(consumerType);
            var consumers = consumerType.GetInMemoryConsumers();
            foreach (var consumer in consumers)
            {
                _services.AddSingleton(typeof(IInMemoryConsumer), consumer);
            }
            return this;
        }

        public IMessageConsumerBuilder AddRequestHandler<TRequest, TResponse, THandler>()
            where TRequest : class
            where THandler : class, IRequestHandler<TRequest, TResponse>
        {
            if (!_requestTypes.Add(typeof(TRequest)))
                throw new InvalidOperationException(
                    $"Only one request handler is allowed per request type. Duplicate handler for `{typeof(TRequest).FullName}`.");

            _services.TryAddSingleton<THandler>();
            _services.AddSingleton(typeof(IInMemoryRequestConsumer),
                typeof(InMemoryRequestConsumer<,,>).MakeGenericType(typeof(TRequest), typeof(TResponse), typeof(THandler)));
            return this;
        }
    }
}
