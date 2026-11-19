using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class RecoveryOutcome
    {
        public int CleanedTempFilesCount { get; set; }
        public int RolledBackTransactionsCount { get; set; }
        public List<string> RecoveredTransactionIds { get; } = new();
        public int VerifiedCollectionsCount { get; set; }
        public bool ManifestPresent { get; set; }
        public JsonIntegrityReport? IntegrityReport { get; set; }
    }

    public interface IJsonRecoveryService
    {
        Task<RecoveryOutcome> RecoverAndVerifyOnStartupAsync(string storageRootPath, CancellationToken cancellationToken = default);
        int CleanupOrphanedTempFiles(string storageRootPath);
    }
}

