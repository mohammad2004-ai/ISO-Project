using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class JsonUnitOfWork : IJsonUnitOfWork
    {
        private readonly IJsonStore _store;
        private readonly IJsonConcurrencyManager _concurrency;
        private readonly IJsonTransactionManager _transactionManager;
        private readonly IJsonBackupService _backupService;
        private readonly ConcurrentDictionary<Type, object> _repositories = new();

        public JsonUnitOfWork(
            IJsonStore store,
            IJsonConcurrencyManager concurrency,
            IJsonTransactionManager transactionManager,
            IJsonBackupService backupService)
        {
            _store = store;
            _concurrency = concurrency;
            _transactionManager = transactionManager;
            _backupService = backupService;
        }

        public IJsonStore Store => _store;

        public IJsonRepository<T> Repository<T>() where T : class
        {
            return (IJsonRepository<T>)_repositories.GetOrAdd(
                typeof(T),
                _ => new JsonRepository<T>(_store, _concurrency));
        }

        public Task<IJsonTransactionSession> BeginTransactionAsync(CancellationToken cancellationToken = default)
            => _transactionManager.BeginTransactionAsync(cancellationToken);

        public IJsonTransactionSession BeginTransaction()
            => _transactionManager.BeginTransaction();

        public Task PersistChangesAsync(CancellationToken cancellationToken = default)
            => _transactionManager.PersistChangesAsync(cancellationToken);

        public void PersistChanges()
            => _transactionManager.PersistChanges();

        public Task<BackupSummaryInfo> CreateBackupAsync(string? reason = null, CancellationToken cancellationToken = default)
            => _backupService.CreateBackupAsync(reason, cancellationToken);
    }
}

