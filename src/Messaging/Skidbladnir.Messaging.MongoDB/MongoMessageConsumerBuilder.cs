using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.MongoDB
{
    internal class MongoMessageConsumerBuilder : IMessageConsumerBuilder
    {
        private readonly IServiceCollection _services;

        public MongoMessageConsumerBuilder(IServiceCollection services)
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
            var consumers = consumerType.GetMongoConsumers();
            foreach (var consumer in consumers)
            {
                _services.AddSingleton(typeof(IMongoConsumer), consumer);
            }
            return this;
        }
    }
}
