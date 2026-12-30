using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.InMemory
{
    internal class InMemoryMessageConsumerBuilder : IMessageConsumerBuilder
    {
        private readonly IServiceCollection _services;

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
    }
}
