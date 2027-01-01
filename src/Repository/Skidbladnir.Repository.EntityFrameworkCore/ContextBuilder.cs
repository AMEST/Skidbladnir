using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Skidbladnir.Repository.Abstractions;

namespace Skidbladnir.Repository.EntityFrameworkCore
{
    public class ContextBuilder<TContext> : IContextBuilder<TContext> where TContext : DbContext
    {
        private readonly IServiceCollection _collection;
        private readonly EntityTypeDefinitionsExtension _entityTypeDefinitionsExtension;

        public ContextBuilder(IServiceCollection collection)
        {
            _collection = collection;
            _entityTypeDefinitionsExtension = new EntityTypeDefinitionsExtension();
        }

        public IContextBuilder<TContext> AddEntity<TEntity>() where TEntity : class
        {
            RegisterRepository<TEntity>();
            _entityTypeDefinitionsExtension.Define<TEntity>();
            return this;
        }

        public IContextBuilder<TContext> AddEntity<TEntity, TConfiguration>() where TEntity : class
            where TConfiguration : IEntityTypeConfiguration<TEntity>, new()
        {
            RegisterRepository<TEntity>();
            _entityTypeDefinitionsExtension.Define<TEntity, TConfiguration>();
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

            var repositoryType = typeof(Repository<,,>).MakeGenericType(typeof(TContext), entityType, idType);
            _collection.AddScoped(typeof(IRepository<>).MakeGenericType(entityType), repositoryType);
        }

        internal EntityTypeDefinitionsExtension Build()
        {
            return _entityTypeDefinitionsExtension;
        }
    }
}
