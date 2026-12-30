using System;
using System.Collections.Generic;
using System.Linq;
using Skidbladnir.Messaging.Abstractions;

namespace Skidbladnir.Messaging.MongoDB
{
    internal static class Extensions
    {
        public static Type GetMessageType(this IMongoConsumer consumer)
        {
            return consumer.GetType()
                .GetInterfaces()
                .Where(i => i.IsConstructedGenericType && i.GetGenericTypeDefinition() == typeof(IMongoConsumer<>))
                .Select(x => x.GenericTypeArguments.FirstOrDefault())
                .FirstOrDefault();
        }

        public static IEnumerable<Type> GetMongoConsumers(this Type consumerType)
        {
            var messageTypes = consumerType
                .GetInterfaces()
                .Where(i => i.IsConstructedGenericType && i.GetGenericTypeDefinition() == typeof(IMessageConsumer<>))
                .Select(x => x.GenericTypeArguments[0]);

            foreach (var mType in messageTypes)
            {
                yield return typeof(MongoConsumer<,>).MakeGenericType(mType, consumerType);
            }
        }
    }
}
