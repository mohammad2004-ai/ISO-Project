using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class JsonRecoveryService : IJsonRecoveryService
    {
        private readonly IJsonIntegrityValidator _validator;
        private readonly JsonStorageOptions _options;
        private readonly ILogger<JsonRecoveryService> _logger;

        public JsonRecoveryService(
            IJsonIntegrityValidator validator,
            IOptions<JsonStorageOptions> options,
            ILogger<JsonRecoveryService> logger)
        {
            _validator = validator;
            _options = options.Value;
            _logger = logger;
        }

        public int CleanupOrphanedTempFiles(string storageRootPath)
        {
            var cleaned = 0;
            foreach (var dirName in new[] { "", "state", "journal", "indexes", "transactions", "backups" })
            {
                var dir = string.IsNullOrEmpty(dirName) ? storageRootPath : Path.Combine(storageRootPath, dirName);
                if (!Directory.Exists(dir)) continue;

                foreach (var tmpFile in Directory.EnumerateFiles(dir, "*.tmp", SearchOption.AllDirectories))
                {
                    JsonEntitySerializer.TryDeleteTempFile(tmpFile);
                    cleaned++;
                }
            }
            return cleaned;
        }

        public async Task<RecoveryOutcome> RecoverAndVerifyOnStartupAsync(string storageRootPath, CancellationToken cancellationToken = default)
        {
            var outcome = new RecoveryOutcome();
            var stateDir = Path.Combine(storageRootPath, "state");
            var journalDir = Path.Combine(storageRootPath, "journal");
            var txArchiveDir = Path.Combine(storageRootPath, "transactions");

            Directory.CreateDirectory(stateDir);
            Directory.CreateDirectory(journalDir);
            Directory.CreateDirectory(txArchiveDir);

            // 1. Clean abandoned .tmp files left by interrupted atomic writes
            outcome.CleanedTempFilesCount = CleanupOrphanedTempFiles(storageRootPath);
            if (outcome.CleanedTempFilesCount > 0)
            {
                _logger.LogWarning("Cleaned {Count} abandoned temporary file(s) under JSON storage root '{Root}'.",
                    outcome.CleanedTempFilesCount, storageRootPath);
            }

            // 2. Recover any interrupted WAL transaction journals
            foreach (var txDir in Directory.EnumerateDirectories(journalDir, "tx-*"))
            {
                var metaPath = Path.Combine(txDir, "meta.json");
                if (!File.Exists(metaPath))
                {
                    continue;
                }

                var metaJson = await File.ReadAllTextAsync(metaPath, cancellationToken);
                var meta = JsonEntitySerializer.Deserialize<TransactionJournalMeta>(metaJson, metaPath);

                if (string.Equals(meta.Status, "Prepared", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(meta.Status, "Active", StringComparison.OrdinalIgnoreCase))
                {
                    var preDir = Path.Combine(txDir, "pre");
                    if (Directory.Exists(preDir))
                    {
                        foreach (var preFile in Directory.EnumerateFiles(preDir, "*.json"))
                        {
                            var fileName = Path.GetFileName(preFile);
                            var targetStatePath = Path.Combine(stateDir, fileName);
                            var preBytes = await File.ReadAllBytesAsync(preFile, cancellationToken);
                            await JsonEntitySerializer.WriteAtomicAsync(
                                targetStatePath,
                                preBytes,
                                $"recover-{meta.TransactionId:N}"[..16],
                                false,
                                cancellationToken);
                        }
                    }

                    meta.Status = "RolledBackOnRecovery";
                    meta.CompletedAtUtc = DateTime.UtcNow;
                    meta.RecoveryNotes = "Interrupted transaction automatically rolled back to pre-image state on startup.";

                    var archivePath = Path.Combine(txArchiveDir, $"{Path.GetFileName(txDir)}.rolledback.json");
                    await JsonEntitySerializer.WriteAtomicAsync(
                        archivePath,
                        JsonEntitySerializer.SerializeObjectBytes(meta),
                        $"arc-{meta.TransactionId:N}"[..16],
                        false,
                        cancellationToken);

                    outcome.RolledBackTransactionsCount++;
                    outcome.RecoveredTransactionIds.Add(meta.TransactionId.ToString("N"));
                    _logger.LogWarning(
                        "Recovered interrupted JSON transaction '{TxId}' by rolling back {Count} modified collection(s) to pre-image state.",
                        meta.TransactionId, meta.ModifiedCollections.Count);
                }

                try { Directory.Delete(txDir, recursive: true); } catch { }
            }

            // 3. Validate manifest.json if present
            var manifestPath = Path.Combine(storageRootPath, "manifest.json");
            if (File.Exists(manifestPath))
            {
                outcome.ManifestPresent = true;
                var manifestRaw = await File.ReadAllTextAsync(manifestPath, cancellationToken);
                var manifest = JsonEntitySerializer.Deserialize<JsonStorageManifest>(manifestRaw, manifestPath);

                if (!string.Equals(manifest.FormatVersion, _options.FormatVersion, StringComparison.Ordinal))
                {
                    throw new JsonSchemaVersionMismatchException(
                        _options.FormatVersion,
                        manifest.FormatVersion ?? "<missing>",
                        $"Storage manifest format version mismatch at '{manifestPath}': expected '{_options.FormatVersion}', found '{manifest.FormatVersion}'.");
                }

                if (!string.Equals(manifest.SchemaVersion, _options.SchemaVersion, StringComparison.Ordinal))
                {
                    throw new JsonSchemaVersionMismatchException(
                        _options.SchemaVersion,
                        manifest.SchemaVersion ?? "<missing>",
                        $"Storage manifest schema version mismatch at '{manifestPath}': expected '{_options.SchemaVersion}', found '{manifest.SchemaVersion}'.");
                }

                if (manifest.CollectionInventory != null && manifest.CollectionInventory.Count > 0)
                {
                    var knownCollections = new System.Collections.Generic.HashSet<string>(
                        JsonCollectionNames.All.Select(c => c.CollectionName),
                        StringComparer.OrdinalIgnoreCase);
                    var unknownKeys = manifest.CollectionInventory.Keys
                        .Where(k => !knownCollections.Contains(k))
                        .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    if (unknownKeys.Count > 0)
                    {
                        throw new JsonStartupIntegrityException(new[]
                        {
                            $"Storage manifest at '{manifestPath}' contains {unknownKeys.Count} unknown CollectionInventory key(s): {string.Join(", ", unknownKeys)}."
                        });
                    }
                }
            }

            // 4. Verify all existing state/*.json collection files parse cleanly & match schema version
            var snapshot = new JsonIsoStateSnapshot();
            var verifiedCount = 0;
            foreach (var (colName, _) in JsonCollectionNames.All)
            {
                var filePath = Path.Combine(stateDir, JsonCollectionNames.GetCollectionFileName(colName));
                if (!File.Exists(filePath))
                {
                    continue;
                }

                var raw = await File.ReadAllTextAsync(filePath, cancellationToken);
                snapshot.LoadCollectionEnvelopeFromJson(colName, raw, filePath, _options.SchemaVersion);
                verifiedCount++;
            }

            outcome.VerifiedCollectionsCount = verifiedCount;
            if (verifiedCount > 0)
            {
                snapshot.FixupNavigations();
                outcome.IntegrityReport = _validator.InspectIntegrity(snapshot);
            }

            return outcome;
        }
    }

    public sealed class TransactionJournalMeta
    {
        public Guid TransactionId { get; set; }
        public string Status { get; set; } = "Active"; // Active | Prepared | Committed | RolledBack | RolledBackOnRecovery
        public DateTime StartedAtUtc { get; set; }
        public DateTime? PreparedAtUtc { get; set; }
        public DateTime? CompletedAtUtc { get; set; }
        public List<string> ModifiedCollections { get; set; } = new();
        public string? RecoveryNotes { get; set; }
    }
}

