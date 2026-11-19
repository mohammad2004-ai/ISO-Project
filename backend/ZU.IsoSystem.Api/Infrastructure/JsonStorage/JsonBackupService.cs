using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class JsonBackupService : IJsonBackupService
    {
        private readonly IJsonStore _store;
        private readonly IJsonConcurrencyManager _concurrency;
        private readonly JsonStorageOptions _options;
        private readonly ILogger<JsonBackupService> _logger;

        public JsonBackupService(
            IJsonStore store,
            IJsonConcurrencyManager concurrency,
            IOptions<JsonStorageOptions> options,
            ILogger<JsonBackupService> logger)
        {
            _store = store;
            _concurrency = concurrency;
            _options = options.Value;
            _logger = logger;
        }

        public async Task<BackupSummaryInfo> CreateBackupAsync(string? reason = null, CancellationToken cancellationToken = default)
        {
            await _store.EnsureInitializedAsync(cancellationToken);

            await using var writerLock = await _concurrency.AcquireWriterLockAsync(cancellationToken);
            await _store.ReloadExternalChangesIfNeededAsync(cancellationToken);

            var now = DateTime.UtcNow;
            var backupId = $"bkp-{now:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..32];
            var backupDir = Path.Combine(_store.BackupsDirectoryPath, backupId);
            var backupStateDir = Path.Combine(backupDir, "state");
            Directory.CreateDirectory(backupStateDir);

            var totalRecords = 0;
            var committedBytes = _store.GetCommittedEnvelopeBytes();
            foreach (var (colName, _) in JsonCollectionNames.All)
            {
                var fileName = JsonCollectionNames.GetCollectionFileName(colName);
                var bytes = committedBytes[colName];
                var target = Path.Combine(backupStateDir, fileName);
                await JsonEntitySerializer.WriteAtomicAsync(target, bytes, backupId, false, cancellationToken);
                totalRecords += _store.CommittedState.GetCollection(colName).Count;
            }

            var summary = new BackupSummaryInfo
            {
                BackupId = backupId,
                BackupPath = backupDir,
                CreatedAtUtc = now,
                CollectionsCount = JsonCollectionNames.All.Count,
                TotalRecords = totalRecords
            };

            await _store.UpdateManifestAsync(m =>
            {
                m.LastBackup = summary;
                m.LastUpdatedAtUtc = now;
            }, cancellationToken);

            var manifestBytes = JsonEntitySerializer.SerializeObjectBytes(_store.Manifest);
            await JsonEntitySerializer.WriteAtomicAsync(
                Path.Combine(backupDir, "manifest.json"),
                manifestBytes,
                backupId,
                false,
                cancellationToken);

            var metadata = new
            {
                backupId,
                reason = reason ?? "Scheduled / On-Demand JSON Storage Backup",
                createdAtUtc = now,
                collectionsCount = summary.CollectionsCount,
                totalRecords
            };
            await JsonEntitySerializer.WriteAtomicAsync(
                Path.Combine(backupDir, "backup_meta.json"),
                JsonEntitySerializer.SerializeObjectBytes(metadata),
                backupId,
                false,
                cancellationToken);

            _logger.LogInformation("Created JSON storage backup '{BackupId}' ({Records} records across {Collections} collections) at '{Path}'.",
                backupId, totalRecords, summary.CollectionsCount, backupDir);

            return summary;
        }

        public async Task RestoreBackupAsync(string backupDirectoryPath, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(backupDirectoryPath) || !Directory.Exists(backupDirectoryPath))
            {
                throw new JsonStorageException("BACKUP_NOT_FOUND", $"Backup directory '{backupDirectoryPath}' does not exist.");
            }

            var backupStateDir = Path.Combine(backupDirectoryPath, "state");
            if (!Directory.Exists(backupStateDir))
            {
                throw new JsonStorageException("BACKUP_INVALID", $"Backup directory '{backupDirectoryPath}' does not contain a 'state' directory.");
            }

            await _store.EnsureInitializedAsync(cancellationToken);

            var snapshot = new JsonIsoStateSnapshot();
            foreach (var (colName, _) in JsonCollectionNames.All)
            {
                var filePath = Path.Combine(backupStateDir, JsonCollectionNames.GetCollectionFileName(colName));
                if (!File.Exists(filePath))
                {
                    throw new JsonStorageCorruptionException(filePath, $"Backup is missing collection file '{filePath}'.");
                }
                var raw = await File.ReadAllTextAsync(filePath, cancellationToken);
                snapshot.LoadCollectionEnvelopeFromJson(colName, raw, filePath, _options.SchemaVersion);
            }
            snapshot.FixupNavigations();

            await _store.ReplaceAllFromSnapshotAsync(snapshot, migrationSummary: null, cancellationToken);
            _logger.LogInformation("Restored JSON storage cleanly from backup directory '{BackupDir}'.", backupDirectoryPath);
        }
    }
}

