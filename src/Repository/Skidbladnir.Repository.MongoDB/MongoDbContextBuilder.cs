using System;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson.Serialization;
using Skidbladnir.Repository.Abstractions;

namespace Skidbladnir.Repository.MongoDB
{
    /// <summary>
    /// Configuring MongoDbContext settings and Entities
    /// </summary>
    public class MongoDbContextBuilder<TDbContext> : IMongoDbContextBuilder where TDbContext : class, IMongoDbContext
    {
        private readonly IServiceCollection _services;
        private readonly MongoDbContextConfiguration<TDbContext> _configuration;

        public MongoDbContextBuilder(IServiceCollection services, MongoDbContextConfiguration<TDbContext> configuration)
        {
            _services = services;
            _configuration = configuration;
        }

        /// <inheritdoc />
        public IMongoDbContextBuilder AddEntity<TEntity>() where TEntity : class
        {
            RegisterRepository<TEntity>();
            var defaultEntityConfiguration = Utilities.CreateDefaultMongoMap<TEntity>();
            BsonClassMap.RegisterClassMap(defaultEntityConfiguration);
            return this;
        }

        /// <inheritdoc />
        public IMongoDbContextBuilder AddEntity<TEntity, TEntityConfiguration>()
            where TEntity : class
            where TEntityConfiguration : EntityMapClass<TEntity>, new()
        {
            RegisterRepository<TEntity>();
            BsonClassMap.RegisterClassMap(new TEntityConfiguration());
            return this;
        }

        /// <inheritdoc />
        public IMongoDbContextBuilder UseConnectionString(string connectionString)
        {
            _configuration.ConnectionString = connectionString;
            return this;
        }

        /// <inheritdoc />
        public IMongoDbContextBuilder UseRetry(int retryCount)
        {
            if (retryCount < 1)
                throw new ArgumentException("Can't be less 1", nameof(retryCount));
            _configuration.RetryCount = retryCount;
            return this;
        }

        private void RegisterRepository<TEntity>() where TEntity : class
        {
            var entityType = typeof(TEntity);
            var idType = entityType.GetInterfaces()
                .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IHasId<>))
                ?.GetGenericArguments()[0];
            if (idType == null)
                throw new InvalidOperationException(
                    $"Entity {entityType.FullName} must implement {typeof(IHasId<>).Name}");

            var repositoryType = typeof(MongoRepository<,,>)
                .MakeGenericType(entityType, idType, typeof(TDbContext));
            _services.AddSingleton(typeof(IRepository<>).MakeGenericType(entityType), repositoryType);
        }
    }
}
