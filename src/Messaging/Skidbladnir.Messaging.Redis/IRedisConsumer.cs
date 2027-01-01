using System;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace Skidbladnir.Messaging.Redis
{
    internal interface IRedisConsumer
    {
        Task Consume(RedisChannel channel, RedisValue message, CancellationToken cancellationToken = default);
    }

    internal interface IRedisConsumer<TMessage> : IRedisConsumer
        where TMessage : class, new()
    {
    }

    internal interface IRedisRequestConsumer
    {
        Type GetRequestType();

        Task<string> HandleAsync(string requestPayload, CancellationToken cancellationToken = default);
    }
}
