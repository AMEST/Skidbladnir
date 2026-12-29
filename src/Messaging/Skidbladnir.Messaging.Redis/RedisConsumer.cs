using System.Threading.Tasks;
using Skidbladnir.Messaging.Abstractions;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using System.Text.Json;
using System.Threading;
using System;

namespace Skidbladnir.Messaging.Redis
{
    internal class RedisConsumer<TMessage, TConsumer> : IRedisConsumer<TMessage>
        where TMessage : class, new()
        where TConsumer : class, IMessageConsumer<TMessage>
    {
        private readonly TConsumer _consumer;
        private readonly ILogger<RedisConsumer<TMessage, TConsumer>> _logger;
        private readonly RedisBusModuleConfiguration _configuration;
        private readonly RedisBus _redisBus;

        public RedisConsumer(TConsumer consumer, ILogger<RedisConsumer<TMessage, TConsumer>> logger,
            RedisBusModuleConfiguration configuration,
            RedisBus redisBus)
        {
            _consumer = consumer;
            _logger = logger;
            _configuration = configuration;
            _redisBus = redisBus;
        }

        public async Task Consume(RedisChannel channel, RedisValue message,
            CancellationToken cancellationToken = default)
        {
            var isEvent = channel.ToString()
                .StartsWith($"messaging:{_configuration.VirtualHost}:event", StringComparison.Ordinal);
            try
            {
                var payload = JsonSerializer.Deserialize<TMessage>(message.ToString());
                await _consumer.ConsumeAsync(payload, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                if (!isEvent)
                    await _redisBus.SendRawAsync(typeof(TMessage), message, _configuration.VirtualHost);
            }
            catch (Exception e)
            {
                if (isEvent)
                {
                    _logger.LogError(e, "Error occurred while consume message");
                    throw;
                }
                _logger.LogError(e, "Error occurred while consume command. Retry send command");
                await _redisBus.SendRawAsync(typeof(TMessage), message, _configuration.VirtualHost);
            }
        }
    }
}
