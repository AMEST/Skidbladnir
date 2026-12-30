using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;
using Skidbladnir.Repository.Abstractions;
using Skidbladnir.Utility.Common;

namespace Skidbladnir.Repository.MongoDB
{
    public class MongoRepository<TEntity, TId, TDbContext> : IRepository<TEntity>
        where TEntity : class, IHasId<TId>
        where TDbContext : class, IMongoDbContext
    {
        private readonly TDbContext _mongoContext;
        private readonly IMongoDbContextConfiguration _configuration;
        private readonly IMongoCollection<TEntity> _dbCollection;

        public MongoRepository(TDbContext context, MongoDbContextConfiguration<TDbContext> configuration)
        {
            _mongoContext = context;
            _configuration = configuration;
            _dbCollection = _mongoContext.GetCollection<TEntity>();
        }

        protected IMongoCollection<TEntity> Entities => _dbCollection;

        public Task Create(TEntity obj, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(obj);

            return Retry.Do(() => _dbCollection.InsertOneAsync(obj, null, cancellationToken),
                _configuration.RetryCount, cancellationToken: cancellationToken);
        }

        public Task CreateAll(IEnumerable<TEntity> objs, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(objs);

            var entitiesList = objs as IList<TEntity> ?? objs.ToList();
            if (entitiesList.Count != 0)
                return _dbCollection.InsertManyAsync(entitiesList, null, cancellationToken);

            return Task.CompletedTask;
        }

        public Task Delete(TEntity obj, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(obj);

            return Retry.Do(() => _dbCollection.DeleteOneAsync(Builders<TEntity>.Filter.Eq(x => x.Id, obj.Id),
                    cancellationToken),
                _configuration.RetryCount, cancellationToken: cancellationToken);
        }

        public Task DeleteAll(IEnumerable<TEntity> objs, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(objs);

            var entitiesList = objs as IList<TEntity> ?? objs.ToList();
            if (entitiesList.Count == 0)
                return Task.CompletedTask;

            var filter = Builders<TEntity>.Filter.In(x => x.Id, entitiesList.Select(x => x.Id));
            return Retry.Do(() => _dbCollection.DeleteManyAsync(filter, cancellationToken),
                _configuration.RetryCount, cancellationToken: cancellationToken);
        }

        public Task DeleteAll(Expression<Func<TEntity, bool>> filter, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(filter);

            return Retry.Do(() => _dbCollection.DeleteManyAsync(filter, cancellationToken),
                _configuration.RetryCount, cancellationToken: cancellationToken);
        }

        public virtual Task Update(TEntity obj, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(obj);

            return Retry.Do(() => _dbCollection.ReplaceOneAsync(Builders<TEntity>.Filter.Eq(x => x.Id, obj.Id), obj,
                    new ReplaceOptions()
                    {
                        IsUpsert = true
                    }, cancellationToken),
                _configuration.RetryCount, cancellationToken: cancellationToken);
        }

        public IQueryable<TEntity> GetAll()
        {
            return _dbCollection.AsQueryable();
        }
    }

    /// <summary>
    ///     Compatibility repository for entities with a string identifier.
    /// </summary>
    public class MongoRepository<TEntity, TDbContext> : MongoRepository<TEntity, string, TDbContext>
        where TEntity : class, IHasId<string>
        where TDbContext : class, IMongoDbContext
    {
        public MongoRepository(TDbContext context, MongoDbContextConfiguration<TDbContext> configuration)
            : base(context, configuration)
        {
        }
    }
}
