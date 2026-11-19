using System.Threading;
using System.Threading.Tasks;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public interface IJsonBackupService
    {
        Task<BackupSummaryInfo> CreateBackupAsync(string? reason = null, CancellationToken cancellationToken = default);
        Task RestoreBackupAsync(string backupDirectoryPath, CancellationToken cancellationToken = default);
    }
}

