using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.Redis
{
    internal class RedisMessageConsumerBuilder : IMessageConsumerBuilder
    {
        private readonly IServiceCollection _services;
        private readonly HashSet<Type> _requestTypes = new();

        public RedisMessageConsumerBuilder(IServiceCollection services)
        {
            _services = services;
        }

        public IMessageConsumerBuilder AddConsumer<T>()
        {
            return AddConsumer(typeof(T));
        }

        public IMessageConsumerBuilder AddConsumer(Type consumerType)
        {
            _services.AddSingleton(consumerType);
            var redisConsumers = consumerType.GetRedisConsumers();
            foreach (var redisConsumerType in redisConsumers)
            {
                _services.AddSingleton(typeof(IRedisConsumer), redisConsumerType);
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
            _services.AddSingleton(typeof(IRedisRequestConsumer),
                typeof(RedisRequestConsumer<,,>).MakeGenericType(typeof(TRequest), typeof(TResponse), typeof(THandler)));
            return this;
        }
    }
}
