using System.Threading;
using System.Threading.Tasks;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public interface IJsonUnitOfWork
    {
        IJsonStore Store { get; }
        IJsonRepository<T> Repository<T>() where T : class;
        Task<IJsonTransactionSession> BeginTransactionAsync(CancellationToken cancellationToken = default);
        IJsonTransactionSession BeginTransaction();
        Task PersistChangesAsync(CancellationToken cancellationToken = default);
        void PersistChanges();
        Task<BackupSummaryInfo> CreateBackupAsync(string? reason = null, CancellationToken cancellationToken = default);
    }
}

