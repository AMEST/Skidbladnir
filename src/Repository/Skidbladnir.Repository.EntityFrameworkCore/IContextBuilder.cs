using Microsoft.EntityFrameworkCore;

namespace Skidbladnir.Repository.EntityFrameworkCore
{
    public interface IContextBuilder<TContext> where TContext : DbContext
    {
        /// <summary>
        /// Register entity with default configuration and repository in IoC container
        /// </summary>
        IContextBuilder<TContext> AddEntity<TEntity>() where TEntity : class;

        /// <summary>
        /// Register entity with type configuration and repository in IoC container
        /// </summary>
        IContextBuilder<TContext> AddEntity<TEntity, TConfiguration>() where TEntity : class
            where TConfiguration : IEntityTypeConfiguration<TEntity>, new();
    }
}
