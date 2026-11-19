using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class JsonRepository<T> : IJsonRepository<T> where T : class
    {
        private static readonly PropertyInfo? IdProperty = typeof(T).GetProperty("Id", BindingFlags.Public | BindingFlags.Instance);
        private static readonly PropertyInfo? FindingIdProperty = typeof(T).GetProperty("FindingId", BindingFlags.Public | BindingFlags.Instance);

        private readonly IJsonStore _store;
        private readonly IJsonConcurrencyManager _concurrency;

        public JsonRepository(IJsonStore store, IJsonConcurrencyManager concurrency)
        {
            _store = store;
            _concurrency = concurrency;
        }

        public IQueryable<T> Query()
        {
            _store.EnsureInitialized();
            return _concurrency.ExecuteUnderReadLock(() => _store.WorkingState.GetTypedList<T>().ToList().AsQueryable());
        }

        public async Task<List<T>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            await _store.EnsureInitializedAsync(cancellationToken);
            await _store.ReloadExternalChangesIfNeededAsync(cancellationToken);
            return _concurrency.ExecuteUnderReadLock(() => _store.WorkingState.GetTypedList<T>().ToList());
        }

        public async Task<List<T>> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        {
            await _store.EnsureInitializedAsync(cancellationToken);
            await _store.ReloadExternalChangesIfNeededAsync(cancellationToken);
            var compiled = predicate.Compile();
            return _concurrency.ExecuteUnderReadLock(() => _store.WorkingState.GetTypedList<T>().Where(compiled).ToList());
        }

        public async Task<T?> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        {
            await _store.EnsureInitializedAsync(cancellationToken);
            await _store.ReloadExternalChangesIfNeededAsync(cancellationToken);
            var compiled = predicate.Compile();
            return _concurrency.ExecuteUnderReadLock(() => _store.WorkingState.GetTypedList<T>().FirstOrDefault(compiled));
        }

        public async Task<T?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            await _store.EnsureInitializedAsync(cancellationToken);
            await _store.ReloadExternalChangesIfNeededAsync(cancellationToken);
            var keyProp = IdProperty ?? FindingIdProperty;
            if (keyProp == null || keyProp.PropertyType != typeof(Guid))
            {
                return null;
            }

            return _concurrency.ExecuteUnderReadLock(() =>
            {
                foreach (var item in _store.WorkingState.GetTypedList<T>())
                {
                    if (keyProp.GetValue(item) is Guid val && val == id)
                    {
                        return item;
                    }
                }
                return null;
            });
        }

        public async Task<bool> AnyAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        {
            await _store.EnsureInitializedAsync(cancellationToken);
            await _store.ReloadExternalChangesIfNeededAsync(cancellationToken);
            var compiled = predicate.Compile();
            return _concurrency.ExecuteUnderReadLock(() => _store.WorkingState.GetTypedList<T>().Any(compiled));
        }

        public async Task<int> CountAsync(Expression<Func<T, bool>>? predicate = null, CancellationToken cancellationToken = default)
        {
            await _store.EnsureInitializedAsync(cancellationToken);
            await _store.ReloadExternalChangesIfNeededAsync(cancellationToken);
            var compiled = predicate?.Compile();
            return _concurrency.ExecuteUnderReadLock(() =>
            {
                var list = _store.WorkingState.GetTypedList<T>();
                return compiled == null ? list.Count : list.Count(compiled);
            });
        }

        public async Task<(IReadOnlyList<T> Items, int TotalCount)> GetPagedAsync<TKey>(
            Expression<Func<T, bool>>? predicate,
            Expression<Func<T, TKey>> orderBy,
            bool descending = false,
            int page = 1,
            int pageSize = 50,
            CancellationToken cancellationToken = default)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 1;

            await _store.EnsureInitializedAsync(cancellationToken);
            await _store.ReloadExternalChangesIfNeededAsync(cancellationToken);

            var filter = predicate?.Compile();
            var sorter = orderBy.Compile();

            return _concurrency.ExecuteUnderReadLock(() =>
            {
                IEnumerable<T> seq = _store.WorkingState.GetTypedList<T>();
                if (filter != null)
                {
                    seq = seq.Where(filter);
                }

                var filtered = seq.ToList();
                var total = filtered.Count;
                var ordered = descending ? filtered.OrderByDescending(sorter) : filtered.OrderBy(sorter);
                var items = ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
                return ((IReadOnlyList<T>)items, total);
            });
        }

        public void Add(T entity)
        {
            ArgumentNullException.ThrowIfNull(entity);
            _store.EnsureInitialized();
            _concurrency.ExecuteUnderStateMutationLock(() =>
            {
                var list = _store.WorkingState.GetTypedList<T>();
                if (!list.Any(existing => ReferenceEquals(existing, entity)))
                {
                    list.Add(entity);
                }
            });
        }

        public void AddRange(IEnumerable<T> entities)
        {
            ArgumentNullException.ThrowIfNull(entities);
            _store.EnsureInitialized();
            _concurrency.ExecuteUnderStateMutationLock(() =>
            {
                var list = _store.WorkingState.GetTypedList<T>();
                foreach (var entity in entities)
                {
                    if (entity != null && !list.Any(existing => ReferenceEquals(existing, entity)))
                    {
                        list.Add(entity);
                    }
                }
            });
        }

        public void Update(T entity)
        {
            ArgumentNullException.ThrowIfNull(entity);
            _store.EnsureInitialized();
            _concurrency.ExecuteUnderStateMutationLock(() =>
            {
                var list = _store.WorkingState.GetTypedList<T>();
                if (list.Any(existing => ReferenceEquals(existing, entity)))
                {
                    return;
                }

                var keyProp = IdProperty ?? FindingIdProperty;
                if (keyProp != null && keyProp.PropertyType == typeof(Guid))
                {
                    var targetKey = keyProp.GetValue(entity);
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (Equals(keyProp.GetValue(list[i]), targetKey))
                        {
                            list[i] = entity;
                            return;
                        }
                    }
                }

                list.Add(entity);
            });
        }

        public void Remove(T entity)
        {
            ArgumentNullException.ThrowIfNull(entity);
            _store.EnsureInitialized();
            _concurrency.ExecuteUnderStateMutationLock(() =>
            {
                var list = _store.WorkingState.GetTypedList<T>();
                if (list.Remove(entity))
                {
                    return;
                }

                var keyProp = IdProperty ?? FindingIdProperty;
                if (keyProp != null && keyProp.PropertyType == typeof(Guid))
                {
                    var targetKey = keyProp.GetValue(entity);
                    list.RemoveAll(item => Equals(keyProp.GetValue(item), targetKey));
                }
            });
        }

        public void RemoveRange(IEnumerable<T> entities)
        {
            ArgumentNullException.ThrowIfNull(entities);
            foreach (var entity in entities.ToList())
            {
                Remove(entity);
            }
        }
    }
}

