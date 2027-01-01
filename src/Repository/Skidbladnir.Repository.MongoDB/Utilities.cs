using System;
using System.Linq;
using System.Reflection;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.IdGenerators;
using MongoDB.Bson.Serialization.Serializers;
using Skidbladnir.Repository.Abstractions;
using Skidbladnir.Utility.Common;

namespace Skidbladnir.Repository.MongoDB
{
    public static class Utilities
    {
        /// <summary>
        /// Create default entity configuration
        /// </summary>
        public static EntityMapClass<TEntity> CreateDefaultMongoMap<TEntity>()
            where TEntity : class
        {
            var type = typeof(TEntity);
            var idType = type.GetInterfaces()
                .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IHasId<>))
                ?.GetGenericArguments()[0];
            if (idType == null)
                throw new InvalidOperationException(
                    $"Entity {type.FullName} must implement {typeof(IHasId<>).Name}");

            var classMap = new EntityMapClass<TEntity>();
            classMap.ToCollection(type.Name.Plural());
            var configureMethod = typeof(Utilities)
                .GetMethod(nameof(ConfigureDefaultId), BindingFlags.NonPublic | BindingFlags.Static)
                .MakeGenericMethod(type, idType);
            configureMethod.Invoke(null, new object[] { classMap });
            return classMap;
        }

        private static void ConfigureDefaultId<TEntity, TId>(EntityMapClass<TEntity> classMap)
            where TEntity : class, IHasId<TId>
        {
            var memberMap = classMap.MapIdMember(x => x.Id);
            if (typeof(TId) == typeof(string))
            {
                memberMap
                    .SetIdGenerator(StringObjectIdGenerator.Instance)
                    .SetSerializer(new StringSerializer(BsonType.ObjectId));
            }
            else
            {
                memberMap.SetSerializer(BsonSerializer.LookupSerializer<TId>());
            }
        }
    }
}
