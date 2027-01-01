using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver.Linq;
using Skidbladnir.Repository.Abstractions;

namespace Skidbladnir.Repository.MongoDB
{
    public class MongoQueryableAsyncAdapter : IQueryableAsyncAdapter
    {
        /// <inheritdoc />
        public Task<List<T>> ToListAsync<T>(IQueryable<T> query)
        {
            return MongoQueryable.ToListAsync(query);
        }

        /// <inheritdoc />
        public Task<List<T>> ToListAsync<T>(IQueryable<T> query, CancellationToken cancellationToken)
        {
            return MongoQueryable.ToListAsync(query, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<T[]> ToArrayAsync<T>(IQueryable<T> query)
        {
            return (await MongoQueryable.ToListAsync(query)).ToArray();
        }

        /// <inheritdoc />
        public async Task<T[]> ToArrayAsync<T>(IQueryable<T> query, CancellationToken cancellationToken)
        {
            return (await MongoQueryable.ToListAsync(query, cancellationToken)).ToArray();
        }

        /// <inheritdoc />
        public async Task<Dictionary<TKey, TSource>> ToDictionaryAsync<TSource, TKey>(IQueryable<TSource> query,
            Func<TSource, TKey> keySelector)
        {
            var list = await MongoQueryable.ToListAsync(query);

            return list.ToDictionary(keySelector);
        }

        /// <inheritdoc />
        public async Task<Dictionary<TKey, TSource>> ToDictionaryAsync<TSource, TKey>(IQueryable<TSource> query,
            Func<TSource, TKey> keySelector, CancellationToken cancellationToken)
        {
            var list = await MongoQueryable.ToListAsync(query, cancellationToken);

            return list.ToDictionary(keySelector);
        }

        /// <inheritdoc />
        public async Task<Dictionary<TKey, TElement>> ToDictionaryAsync<TSource, TKey, TElement>(
            IQueryable<TSource> query, Func<TSource, TKey> keySelector, Func<TSource, TElement> elementSelector)
        {
            var list = await MongoQueryable.ToListAsync(query);

            return list.ToDictionary(keySelector, elementSelector);
        }

        /// <inheritdoc />
        public async Task<Dictionary<TKey, TElement>> ToDictionaryAsync<TSource, TKey, TElement>(
            IQueryable<TSource> query, Func<TSource, TKey> keySelector, Func<TSource, TElement> elementSelector,
            CancellationToken cancellationToken)
        {
            var list = await MongoQueryable.ToListAsync(query, cancellationToken);

            return list.ToDictionary(keySelector, elementSelector);
        }

        /// <inheritdoc />
        public Task<T> FirstOrDefaultAsync<T>(IQueryable<T> query)
        {
            return MongoQueryable.FirstOrDefaultAsync(query);
        }

        /// <inheritdoc />
        public Task<T> FirstOrDefaultAsync<T>(IQueryable<T> query, CancellationToken cancellationToken)
        {
            return MongoQueryable.FirstOrDefaultAsync(query, cancellationToken);
        }

        /// <inheritdoc />
        public Task<T> FirstOrDefaultAsync<T>(IQueryable<T> query, Expression<Func<T, bool>> filter)
        {
            return MongoQueryable.FirstOrDefaultAsync(query, filter);
        }

        /// <inheritdoc />
        public Task<T> FirstOrDefaultAsync<T>(IQueryable<T> query, Expression<Func<T, bool>> filter,
            CancellationToken cancellationToken)
        {
            return MongoQueryable.FirstOrDefaultAsync(query, filter, cancellationToken);
        }

        /// <inheritdoc />
        public Task<int> CountAsync<T>(IQueryable<T> query,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return MongoQueryable.CountAsync(query, cancellationToken);
        }

        /// <inheritdoc />
        public Task<int> CountAsync<T>(IQueryable<T> query, Expression<Func<T, bool>> predicate,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return MongoQueryable.CountAsync(query, predicate, cancellationToken);
        }

        /// <inheritdoc />
        public Task<bool> AnyAsync<T>(IQueryable<T> query,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return MongoQueryable.AnyAsync(query, cancellationToken);
        }

        /// <inheritdoc />
        public Task<bool> AnyAsync<T>(IQueryable<T> query, Expression<Func<T, bool>> predicate,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return MongoQueryable.AnyAsync(query, predicate, cancellationToken);
        }

        /// <inheritdoc />
        public IQueryable<T> Include<T>(IQueryable<T> query, string path) where T : class
        {
            throw new NotSupportedException("MongoDB not supported Include");
        }

        /// <inheritdoc />
        public IQueryable<T> Include<T, TProperty>(IQueryable<T> query, Expression<Func<T, TProperty>> path)
            where T : class
        {
            throw new NotSupportedException("MongoDB not supported Include");
        }

        /// <inheritdoc />
        public bool IsQueryableSupported<T>(IQueryable<T> query)
        {
            return query?.Provider is IMongoQueryProvider;
        }

    }
}