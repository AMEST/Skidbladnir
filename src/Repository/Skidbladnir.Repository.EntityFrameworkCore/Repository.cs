using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Skidbladnir.Repository.Abstractions;

namespace Skidbladnir.Repository.EntityFrameworkCore
{
    public class Repository<TDbContext, TEntity, TId> : IRepository<TEntity>
        where TDbContext : DbContext
        where TEntity : class, IHasId<TId>
    {
        private readonly TDbContext _context;
        private DbSet<TEntity> _entities;

        public Repository(TDbContext context)
        {
            _context = context;
        }

        protected DbSet<TEntity> Entities => _entities ?? (_entities = _context.Set<TEntity>());

        public async Task Create(TEntity obj, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(obj);

            await Entities.AddAsync(obj, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task CreateAll(IEnumerable<TEntity> objs, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(objs);

            var entitiesList = objs as IList<TEntity> ?? objs.ToList();

            if (entitiesList.Count == 0) return;

            await Entities.AddRangeAsync(entitiesList, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
        }

        public async Task Update(TEntity obj, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(obj);

            Entities.Update(obj);
            await _context.SaveChangesAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task Delete(TEntity obj, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(obj);

            Entities.Remove(obj);
            await _context.SaveChangesAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task DeleteAll(IEnumerable<TEntity> objs, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(objs);

            var entitiesList = objs as IList<TEntity> ?? objs.ToList();

            if (entitiesList.Count == 0) return;

            Entities.RemoveRange(entitiesList);
            await _context.SaveChangesAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task DeleteAll(Expression<Func<TEntity, bool>> filter, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(filter);
            cancellationToken.ThrowIfCancellationRequested();

            await Entities.Where(filter).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public IQueryable<TEntity> GetAll()
        {
            return Entities;
        }
    }

    /// <summary>
    ///     Compatibility repository for entities with an integer identifier.
    /// </summary>
    public class Repository<TDbContext, TEntity> : Repository<TDbContext, TEntity, int>
        where TDbContext : DbContext
        where TEntity : class, IHasId<int>
    {
        public Repository(TDbContext context) : base(context)
        {
        }
    }
}
