using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class FileSystemJsonStore : IJsonStore
    {
        private readonly JsonStorageOptions _options;
        private readonly IJsonConcurrencyManager _concurrency;
        private readonly IJsonRecoveryService _recovery;
        private readonly IJsonIntegrityValidator _validator;
        private readonly ILogger<FileSystemJsonStore> _logger;
        private readonly string? _contentRootPath;
        private readonly SemaphoreSlim _initSemaphore = new(1, 1);
        private readonly SemaphoreSlim _externalReloadSemaphore = new(1, 1);
        private int _commitInProgressCount;

        private readonly Dictionary<string, byte[]> _committedBytes = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _committedRecordsSha = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, (DateTime LastWriteUtc, long Length)> _diskTimestamps = new(StringComparer.OrdinalIgnoreCase);

        private bool _initialized;

        public FileSystemJsonStore(
            IOptions<JsonStorageOptions> options,
            IJsonConcurrencyManager concurrency,
            IJsonRecoveryService recovery,
            ILogger<FileSystemJsonStore> logger,
            IHostEnvironment? hostEnv = null,
            IJsonIntegrityValidator? validator = null)
        {
            _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
            _concurrency = concurrency ?? throw new ArgumentNullException(nameof(concurrency));
            _recovery = recovery ?? throw new ArgumentNullException(nameof(recovery));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _contentRootPath = hostEnv?.ContentRootPath;
            _validator = validator ?? new JsonIntegrityValidator();

            StorageRootPath = _options.ResolveEffectiveRootPath(_contentRootPath);
            StateDirectoryPath = Path.Combine(StorageRootPath, "state");
            JournalDirectoryPath = Path.Combine(StorageRootPath, "journal");
            TransactionsDirectoryPath = Path.Combine(StorageRootPath, "transactions");
            IndexesDirectoryPath = Path.Combine(StorageRootPath, "indexes");
            BackupsDirectoryPath = Path.Combine(StorageRootPath, "backups");
            AttachmentsDirectoryPath = Path.Combine(StorageRootPath, "attachments");
        }

        public string StorageRootPath { get; }
        public string StateDirectoryPath { get; }
        public string JournalDirectoryPath { get; }
        public string TransactionsDirectoryPath { get; }
        public string IndexesDirectoryPath { get; }
        public string BackupsDirectoryPath { get; }
        public string AttachmentsDirectoryPath { get; }

        public bool IsInitialized => _initialized;
        public JsonIsoStateSnapshot WorkingState { get; private set; } = new();
        public JsonIsoStateSnapshot CommittedState { get; private set; } = new();
        public JsonStorageManifest Manifest { get; private set; } = new();

        public void EnsureInitialized()
            => EnsureInitializedAsync(CancellationToken.None).GetAwaiter().GetResult();

        public async Task EnsureInitializedAsync(CancellationToken cancellationToken = default)
        {
            if (_initialized) return;

            await _initSemaphore.WaitAsync(cancellationToken);
            try
            {
                if (_initialized) return;

                if (_options.AllowMultiInstance)
                {
                    throw new InvalidOperationException(
                        "FATAL CONFIGURATION ERROR: JsonStorage:AllowMultiInstance=true is unsupported for local JSON file storage.");
                }

                Directory.CreateDirectory(StorageRootPath);
                Directory.CreateDirectory(StateDirectoryPath);
                Directory.CreateDirectory(JournalDirectoryPath);
                Directory.CreateDirectory(TransactionsDirectoryPath);
                Directory.CreateDirectory(IndexesDirectoryPath);
                Directory.CreateDirectory(BackupsDirectoryPath);
                Directory.CreateDirectory(Path.Combine(AttachmentsDirectoryPath, "evidence"));
                Directory.CreateDirectory(Path.Combine(AttachmentsDirectoryPath, "policies"));
                Directory.CreateDirectory(Path.Combine(AttachmentsDirectoryPath, "submissions"));

                _concurrency.EnsureProcessInstanceLock(StorageRootPath);

                // Run WAL recovery & verify schema/JSON integrity before loading state
                var recoveryOutcome = await _recovery.RecoverAndVerifyOnStartupAsync(StorageRootPath, cancellationToken);

                var manifestPath = Path.Combine(StorageRootPath, "manifest.json");
                var now = DateTime.UtcNow;
                var manifestExisted = recoveryOutcome.ManifestPresent && File.Exists(manifestPath);
                var loadedManifest = manifestExisted
                    ? JsonEntitySerializer.Deserialize<JsonStorageManifest>(
                        await File.ReadAllTextAsync(manifestPath, cancellationToken), manifestPath)
                    : new JsonStorageManifest
                    {
                        FormatVersion = _options.FormatVersion,
                        SchemaVersion = _options.SchemaVersion,
                        CreatedAtUtc = now,
                        LastUpdatedAtUtc = now
                    };

                // Capture original manifest state before rebuilding CollectionInventory
                var priorStatusVerified = manifestExisted &&
                    string.Equals(loadedManifest.IntegrityVerificationStatus, "Verified", StringComparison.Ordinal);
                var formatOrSchemaChanged = !manifestExisted ||
                    !string.Equals(loadedManifest.FormatVersion, _options.FormatVersion, StringComparison.Ordinal) ||
                    !string.Equals(loadedManifest.SchemaVersion, _options.SchemaVersion, StringComparison.Ordinal);
                var inventoryChanged = !manifestExisted ||
                    loadedManifest.CollectionInventory.Count != JsonCollectionNames.All.Count;

                var committed = new JsonIsoStateSnapshot();
                var working = new JsonIsoStateSnapshot();
                var missingCollections = new List<string>();

                foreach (var (colName, _) in JsonCollectionNames.All)
                {
                    var fileName = JsonCollectionNames.GetCollectionFileName(colName);
                    var filePath = Path.Combine(StateDirectoryPath, fileName);
                    if (File.Exists(filePath))
                    {
                        var bytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
                        var raw = Encoding.UTF8.GetString(bytes);
                        var (count, sha) = committed.LoadCollectionEnvelopeFromJson(colName, raw, filePath, _options.SchemaVersion);
                        working.LoadCollectionEnvelopeFromJson(colName, raw, filePath, _options.SchemaVersion);

                        // Validate schema version agreement with manifest entry if listed
                        var hasPriorEntry = loadedManifest.CollectionInventory.TryGetValue(colName, out var priorEntry);
                        if (hasPriorEntry &&
                            priorEntry != null &&
                            !string.IsNullOrWhiteSpace(priorEntry.SchemaVersion) &&
                            !string.Equals(priorEntry.SchemaVersion, _options.SchemaVersion, StringComparison.Ordinal))
                        {
                            throw new JsonSchemaVersionMismatchException(
                                _options.SchemaVersion,
                                priorEntry.SchemaVersion,
                                $"Manifest entry for '{colName}' disagrees with expected schema version '{_options.SchemaVersion}' (found '{priorEntry.SchemaVersion}').");
                        }

                        if (!hasPriorEntry ||
                            priorEntry == null ||
                            !string.Equals(priorEntry.FileName, fileName, StringComparison.Ordinal) ||
                            !string.Equals(priorEntry.SchemaVersion, _options.SchemaVersion, StringComparison.Ordinal) ||
                            priorEntry.RecordCount != count ||
                            !string.Equals(priorEntry.Sha256, sha, StringComparison.Ordinal))
                        {
                            inventoryChanged = true;
                        }

                        _committedBytes[colName] = bytes;
                        _committedRecordsSha[colName] = sha;
                        var fi = new FileInfo(filePath);
                        _diskTimestamps[colName] = (fi.LastWriteTimeUtc, fi.Length);

                        loadedManifest.CollectionInventory[colName] = new CollectionManifestEntry
                        {
                            CollectionName = colName,
                            FileName = fileName,
                            SchemaVersion = _options.SchemaVersion,
                            RecordCount = count,
                            Sha256 = sha,
                            LastUpdatedAtUtc = hasPriorEntry && priorEntry != null && !inventoryChanged
                                ? priorEntry.LastUpdatedAtUtc
                                : fi.LastWriteTimeUtc
                        };
                    }
                    else
                    {
                        missingCollections.Add(colName);
                    }
                }

                // Seed static institutional checklist catalog & default trusted scanner identity ONLY if collections were missing/empty on initial bootstrap
                if (_options.AutoSeedInstitutionalCatalog &&
                    committed.InstitutionalChecklists.Count == 0 &&
                    committed.InstitutionalAuditDomains.Count == 0)
                {
                    SeedInstitutionalCatalogInto(committed);
                    var seededCols = new[]
                    {
                        JsonCollectionNames.InstitutionalChecklists,
                        JsonCollectionNames.InstitutionalAuditDomains,
                        JsonCollectionNames.InstitutionalChecklistQuestions,
                        JsonCollectionNames.InstitutionalRequiredEvidenceItems,
                        JsonCollectionNames.InstitutionalQuestionRequiredEvidences,
                        JsonCollectionNames.InstitutionalHistoricalRecords
                    };
                    foreach (var col in seededCols)
                    {
                        var seededJson = Encoding.UTF8.GetString(committed.SerializeCollectionEnvelope(col, _options.SchemaVersion));
                        working.LoadCollectionEnvelopeFromJson(col, seededJson, col, _options.SchemaVersion);
                        if (!missingCollections.Contains(col)) missingCollections.Add(col);
                    }
                }

                if (_options.AutoSeedInstitutionalCatalog && committed.InstitutionalCycleConfigs.Count == 0)
                {
                    var cfg = new InstitutionalCycleConfig
                    {
                        ConfigKey = "ACTIVE_ACADEMIC_CYCLE",
                        ConfigValue = "2026/2027",
                        IsActive = true,
                        UpdatedAtUtc = now
                    };
                    committed.InstitutionalCycleConfigs.Add(cfg);
                    working.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig
                    {
                        ConfigKey = cfg.ConfigKey,
                        ConfigValue = cfg.ConfigValue,
                        IsActive = cfg.IsActive,
                        UpdatedAtUtc = cfg.UpdatedAtUtc
                    });
                    if (!missingCollections.Contains(JsonCollectionNames.InstitutionalCycleConfig)) missingCollections.Add(JsonCollectionNames.InstitutionalCycleConfig);
                }

                if (_options.AutoSeedTrustedScannerIdentities && committed.TrustedSecurityScannerIdentities.Count == 0)
                {
                    var scannerId = new TrustedSecurityScannerIdentity
                    {
                        Id = Guid.Parse("55555555-aaaa-4444-bbbb-000000000001"),
                        ScannerIdentity = "zu-clamav-daemon",
                        BoundDbRole = "zu_iso_scanner_service",
                        ApprovedScannerName = "ClamAV",
                        IsActive = true,
                        CreatedAtUtc = now
                    };
                    committed.TrustedSecurityScannerIdentities.Add(scannerId);
                    working.TrustedSecurityScannerIdentities.Add(new TrustedSecurityScannerIdentity
                    {
                        Id = scannerId.Id,
                        ScannerIdentity = scannerId.ScannerIdentity,
                        BoundDbRole = scannerId.BoundDbRole,
                        ApprovedScannerName = scannerId.ApprovedScannerName,
                        IsActive = scannerId.IsActive,
                        CreatedAtUtc = scannerId.CreatedAtUtc
                    });
                    if (!missingCollections.Contains(JsonCollectionNames.TrustedSecurityScannerIdentities)) missingCollections.Add(JsonCollectionNames.TrustedSecurityScannerIdentities);
                }

                if (_options.AutoSeedInstitutionalCatalog)
                {
                    var presidencyUnit = committed.OrganizationalUnits.FirstOrDefault(u =>
                        u.Id == Guid.Parse("11111111-1111-1111-1111-111111111111") ||
                        string.Equals(u.Code, "PRESIDENCY", StringComparison.OrdinalIgnoreCase));
                    if (presidencyUnit != null)
                    {
                        var addedAnyV2Unit = false;
                        foreach (var v2Unit in ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.CreateMissingV2AdministrativeUnits(presidencyUnit.Id, now))
                        {
                            if (!committed.OrganizationalUnits.Any(u => string.Equals(u.Code, v2Unit.Code, StringComparison.OrdinalIgnoreCase)))
                            {
                                committed.OrganizationalUnits.Add(v2Unit);
                                working.OrganizationalUnits.Add(new OrganizationalUnit
                                {
                                    Id = v2Unit.Id,
                                    Code = v2Unit.Code,
                                    NameAr = v2Unit.NameAr,
                                    NameEn = v2Unit.NameEn,
                                    UnitType = v2Unit.UnitType,
                                    ParentUnitId = v2Unit.ParentUnitId,
                                    IsActive = v2Unit.IsActive,
                                    CreatedAtUtc = v2Unit.CreatedAtUtc
                                });
                                addedAnyV2Unit = true;
                            }
                        }
                        if (addedAnyV2Unit && !missingCollections.Contains(JsonCollectionNames.OrganizationalUnits))
                        {
                            missingCollections.Add(JsonCollectionNames.OrganizationalUnits);
                        }
                    }
                }

                committed.FixupNavigations();
                working.FixupNavigations();

                // Authoritative startup integrity check after bootstrap/AutoSeed and navigation fixup,
                // before writing missing collection files, publishing state/manifest, or marking initialized.
                var finalIntegrity = _validator.InspectIntegrity(committed);
                if (!finalIntegrity.IsValid)
                {
                    throw new JsonStartupIntegrityException(finalIntegrity.Errors);
                }

                // Materialize any missing collection files atomically
                foreach (var colName in missingCollections.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var fileName = JsonCollectionNames.GetCollectionFileName(colName);
                    var filePath = Path.Combine(StateDirectoryPath, fileName);
                    var bytes = committed.SerializeCollectionEnvelope(colName, _options.SchemaVersion);
                    await JsonEntitySerializer.WriteAtomicAsync(filePath, bytes, "init", false, cancellationToken);
                    var sha = ExtractRecordsSha256(bytes);

                    _committedBytes[colName] = bytes;
                    _committedRecordsSha[colName] = sha;
                    var fi = new FileInfo(filePath);
                    _diskTimestamps[colName] = (fi.LastWriteTimeUtc, fi.Length);

                    loadedManifest.CollectionInventory[colName] = new CollectionManifestEntry
                    {
                        CollectionName = colName,
                        FileName = fileName,
                        SchemaVersion = _options.SchemaVersion,
                        RecordCount = committed.GetCollection(colName).Count,
                        Sha256 = sha,
                        LastUpdatedAtUtc = now
                    };
                }

                var indexesRequireRebuild = await IndexesRequireRebuildAsync(committed, cancellationToken);
                var requiresPublication =
                    !manifestExisted ||
                    recoveryOutcome.RolledBackTransactionsCount > 0 ||
                    recoveryOutcome.CleanedTempFilesCount > 0 ||
                    missingCollections.Count > 0 ||
                    formatOrSchemaChanged ||
                    !priorStatusVerified ||
                    inventoryChanged ||
                    indexesRequireRebuild;

                if (requiresPublication)
                {
                    loadedManifest.FormatVersion = _options.FormatVersion;
                    loadedManifest.SchemaVersion = _options.SchemaVersion;
                    loadedManifest.LastUpdatedAtUtc = now;
                    loadedManifest.IntegrityVerificationStatus = "Verified";
                    loadedManifest.LastIntegrityVerifiedAtUtc = now;
                }

                CommittedState = committed;
                WorkingState = working;
                Manifest = loadedManifest;

                if (requiresPublication)
                {
                    await WriteManifestAndIndexesAsync(cancellationToken);
                }

                _initialized = true;
                _logger.LogInformation(
                    "JSON Storage Engine initialized at '{Root}' (Format={Format}, Schema={Schema}, Collections={Count}, RecoveryRollbacks={Rollbacks}).",
                    StorageRootPath,
                    Manifest.FormatVersion,
                    Manifest.SchemaVersion,
                    JsonCollectionNames.All.Count,
                    recoveryOutcome.RolledBackTransactionsCount);
            }
            finally
            {
                _initSemaphore.Release();
            }
        }

        private static void SeedInstitutionalCatalogInto(JsonIsoStateSnapshot target)
        {
            var chk = InstitutionalChecklistCatalogSeed.CreateOfficialChecklist();
            var domains = InstitutionalChecklistCatalogSeed.CreateDomains();
            var questions = InstitutionalChecklistCatalogSeed.CreateQuestions();
            var evItems = InstitutionalChecklistCatalogSeed.CreateRequiredEvidenceItems();
            var links = InstitutionalChecklistCatalogSeed.CreateQuestionRequiredEvidenceLinks(questions, evItems);
            var historical = InstitutionalChecklistCatalogSeed.CreateHistoricalRecords();

            target.InstitutionalChecklists.Add(chk);
            target.InstitutionalAuditDomains.AddRange(domains);
            target.InstitutionalChecklistQuestions.AddRange(questions);
            target.InstitutionalRequiredEvidenceItems.AddRange(evItems);
            target.InstitutionalQuestionRequiredEvidences.AddRange(links);
            target.InstitutionalHistoricalRecords.AddRange(historical);
        }

        public async Task ReloadExternalChangesIfNeededAsync(CancellationToken cancellationToken = default)
        {
            if (!_initialized)
            {
                await EnsureInitializedAsync(cancellationToken);
                return;
            }

            if (Volatile.Read(ref _commitInProgressCount) > 0)
            {
                return;
            }

            await _externalReloadSemaphore.WaitAsync(cancellationToken);
            try
            {
                if (Volatile.Read(ref _commitInProgressCount) > 0)
                {
                    return;
                }

                var changedOnDisk = new List<(string CollectionName, string FilePath, byte[] Bytes, FileInfo Info)>();
                foreach (var (colName, _) in JsonCollectionNames.All)
                {
                    var filePath = Path.Combine(StateDirectoryPath, JsonCollectionNames.GetCollectionFileName(colName));
                    if (!File.Exists(filePath)) continue;

                    var fi = new FileInfo(filePath);
                    if (!_diskTimestamps.TryGetValue(colName, out var cached) ||
                        fi.LastWriteTimeUtc != cached.LastWriteUtc ||
                        fi.Length != cached.Length)
                    {
                        var bytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
                        changedOnDisk.Add((colName, filePath, bytes, fi));
                    }
                }

                if (changedOnDisk.Count == 0)
                {
                    return;
                }

                _concurrency.ExecuteUnderStateMutationLock(() =>
                {
                    foreach (var (colName, filePath, bytes, fi) in changedOnDisk)
                    {
                        var raw = Encoding.UTF8.GetString(bytes);
                        var (count, sha) = CommittedState.LoadCollectionEnvelopeFromJson(colName, raw, filePath, _options.SchemaVersion);
                        WorkingState.LoadCollectionEnvelopeFromJson(colName, raw, filePath, _options.SchemaVersion);

                        _committedBytes[colName] = bytes;
                        _committedRecordsSha[colName] = sha;
                        _diskTimestamps[colName] = (fi.LastWriteTimeUtc, fi.Length);

                        if (Manifest.CollectionInventory.TryGetValue(colName, out var entry))
                        {
                            entry.RecordCount = count;
                            entry.Sha256 = sha;
                            entry.LastUpdatedAtUtc = fi.LastWriteTimeUtc;
                        }
                    }

                    CommittedState.FixupNavigations();
                    WorkingState.FixupNavigations();
                });
            }
            finally
            {
                _externalReloadSemaphore.Release();
            }
        }

        public Dictionary<string, byte[]> SerializeAllWorkingCollections()
        {
            var result = new Dictionary<string, byte[]>(JsonCollectionNames.All.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var (colName, _) in JsonCollectionNames.All)
            {
                result[colName] = WorkingState.SerializeCollectionEnvelope(colName, _options.SchemaVersion);
            }
            return result;
        }

        public IReadOnlyDictionary<string, byte[]> GetCommittedEnvelopeBytes()
            => _committedBytes;

        public IReadOnlyList<string> DetectChangedCollections(IReadOnlyDictionary<string, byte[]> candidateBytes)
        {
            var changed = new List<string>();
            foreach (var (colName, _) in JsonCollectionNames.All)
            {
                if (!candidateBytes.TryGetValue(colName, out var newBytes)) continue;
                var newSha = ExtractRecordsSha256(newBytes);
                if (!_committedRecordsSha.TryGetValue(colName, out var oldSha) ||
                    !string.Equals(newSha, oldSha, StringComparison.Ordinal))
                {
                    changed.Add(colName);
                }
            }
            return changed;
        }

        public async Task CommitPreparedChangesAsync(
            IReadOnlyList<string> modifiedCollections,
            IReadOnlyDictionary<string, byte[]> postImageBytes,
            string opToken,
            CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            Interlocked.Increment(ref _commitInProgressCount);
            try
            {
                foreach (var colName in modifiedCollections)
                {
                    var fileName = JsonCollectionNames.GetCollectionFileName(colName);
                    var filePath = Path.Combine(StateDirectoryPath, fileName);
                    var bytes = postImageBytes[colName];

                    await JsonEntitySerializer.WriteAtomicAsync(
                        filePath,
                        bytes,
                        opToken,
                        _options.SimulateDiskWriteFailure,
                        cancellationToken);
                }

                _concurrency.ExecuteUnderStateMutationLock(() =>
                {
                    foreach (var colName in modifiedCollections)
                    {
                        var fileName = JsonCollectionNames.GetCollectionFileName(colName);
                        var filePath = Path.Combine(StateDirectoryPath, fileName);
                        var bytes = postImageBytes[colName];
                        var raw = Encoding.UTF8.GetString(bytes);

                        var (count, sha) = CommittedState.LoadCollectionEnvelopeFromJson(colName, raw, filePath, _options.SchemaVersion);
                        _committedBytes[colName] = bytes;
                        _committedRecordsSha[colName] = sha;

                        var fi = new FileInfo(filePath);
                        _diskTimestamps[colName] = (fi.LastWriteTimeUtc, fi.Length);

                        Manifest.CollectionInventory[colName] = new CollectionManifestEntry
                        {
                            CollectionName = colName,
                            FileName = fileName,
                            SchemaVersion = _options.SchemaVersion,
                            RecordCount = count,
                            Sha256 = sha,
                            LastUpdatedAtUtc = now
                        };
                    }

                    CommittedState.FixupNavigations();
                    WorkingState.FixupNavigations();
                    Manifest.LastUpdatedAtUtc = now;
                    Manifest.LastIntegrityVerifiedAtUtc = now;
                    Manifest.IntegrityVerificationStatus = "Verified";
                });

                await WriteManifestAndIndexesAsync(cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref _commitInProgressCount);
            }
        }

        public void RestoreWorkingStateFromCommittedBytes(IEnumerable<string>? collectionsToRestore = null)
        {
            _concurrency.ExecuteUnderStateMutationLock(() =>
            {
                var targets = collectionsToRestore?.ToList() ?? JsonCollectionNames.All.Select(x => x.CollectionName).ToList();
                foreach (var colName in targets)
                {
                    if (_committedBytes.TryGetValue(colName, out var bytes))
                    {
                        var filePath = Path.Combine(StateDirectoryPath, JsonCollectionNames.GetCollectionFileName(colName));
                        var raw = Encoding.UTF8.GetString(bytes);
                        WorkingState.LoadCollectionEnvelopeFromJson(colName, raw, filePath, _options.SchemaVersion);
                    }
                }
                WorkingState.FixupNavigations();
            });
        }

        public async Task ReplaceAllFromSnapshotAsync(
            JsonIsoStateSnapshot newSnapshot,
            MigrationSummaryInfo? migrationSummary = null,
            CancellationToken cancellationToken = default)
        {
            await EnsureInitializedAsync(cancellationToken);

            await using var writerLock = await _concurrency.AcquireWriterLockAsync(cancellationToken);
            var now = DateTime.UtcNow;
            var opToken = "mig-" + Guid.NewGuid().ToString("N")[..8];

            newSnapshot.FixupNavigations();

            var newEnvelopes = new Dictionary<string, byte[]>(JsonCollectionNames.All.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var (colName, _) in JsonCollectionNames.All)
            {
                var bytes = newSnapshot.SerializeCollectionEnvelope(colName, _options.SchemaVersion);
                newEnvelopes[colName] = bytes;
                var filePath = Path.Combine(StateDirectoryPath, JsonCollectionNames.GetCollectionFileName(colName));
                await JsonEntitySerializer.WriteAtomicAsync(filePath, bytes, opToken, false, cancellationToken);
            }

            _concurrency.ExecuteUnderStateMutationLock(() =>
            {
                foreach (var (colName, _) in JsonCollectionNames.All)
                {
                    var fileName = JsonCollectionNames.GetCollectionFileName(colName);
                    var filePath = Path.Combine(StateDirectoryPath, fileName);
                    var bytes = newEnvelopes[colName];
                    var raw = Encoding.UTF8.GetString(bytes);

                    var (count, sha) = CommittedState.LoadCollectionEnvelopeFromJson(colName, raw, filePath, _options.SchemaVersion);
                    WorkingState.LoadCollectionEnvelopeFromJson(colName, raw, filePath, _options.SchemaVersion);

                    _committedBytes[colName] = bytes;
                    _committedRecordsSha[colName] = sha;
                    var fi = new FileInfo(filePath);
                    _diskTimestamps[colName] = (fi.LastWriteTimeUtc, fi.Length);

                    Manifest.CollectionInventory[colName] = new CollectionManifestEntry
                    {
                        CollectionName = colName,
                        FileName = fileName,
                        SchemaVersion = _options.SchemaVersion,
                        RecordCount = count,
                        Sha256 = sha,
                        LastUpdatedAtUtc = now
                    };
                }

                CommittedState.FixupNavigations();
                WorkingState.FixupNavigations();

                Manifest.LastUpdatedAtUtc = now;
                Manifest.LastIntegrityVerifiedAtUtc = now;
                Manifest.IntegrityVerificationStatus = "Verified";
                if (migrationSummary != null)
                {
                    Manifest.LastSuccessfulMigration = migrationSummary;
                }
            });

            await WriteManifestAndIndexesAsync(cancellationToken);
        }

        public async Task UpdateManifestAsync(Action<JsonStorageManifest> mutate, CancellationToken cancellationToken = default)
        {
            await EnsureInitializedAsync(cancellationToken);
            mutate(Manifest);
            await JsonEntitySerializer.WriteAtomicAsync(
                Path.Combine(StorageRootPath, "manifest.json"),
                JsonEntitySerializer.SerializeObjectBytes(Manifest),
                "man-" + Guid.NewGuid().ToString("N")[..6],
                false,
                cancellationToken);
        }

        public async Task<(bool Healthy, string? FailureCategory, string Details)> CheckReadinessAsync(CancellationToken cancellationToken = default)
        {
            if (_options.SimulateStorageUnavailable)
            {
                return (false, "JsonStorageUnavailable", "Simulated storage unavailability active.");
            }

            try
            {
                await EnsureInitializedAsync(cancellationToken);
                var manifestPath = Path.Combine(StorageRootPath, "manifest.json");
                if (!Directory.Exists(StorageRootPath) || !Directory.Exists(StateDirectoryPath) || !File.Exists(manifestPath))
                {
                    return (false, "JsonStorageMissing", "Required JSON storage files are missing.");
                }

                if (_options.AllowMultiInstance)
                {
                    return (false, "UnsupportedMultiInstanceConfig", "Multi-instance execution is unsupported for local JSON storage.");
                }

                return (true, null, $"JSON Storage ready at '{StorageRootPath}' (schema {_options.SchemaVersion}).");
            }
            catch (Exception ex)
            {
                return (false, ex.GetType().Name, ex.Message);
            }
        }

        private (byte[] UsersIndex, byte[] ActiveHcRepIndex, byte[] AuditSummaryIndex) BuildIndexPayloads(JsonIsoStateSnapshot state)
        {
            var usersIndex = state.Users.Select(u => new
            {
                u.Id,
                u.Username,
                u.EmployeeNumber,
                u.IsActive
            }).ToList();

            var activeHcRep = state.HealthCenterRepAssignments
                .Where(h => string.Equals(h.AssignmentStatus, "Active", StringComparison.Ordinal) && h.EffectiveToUtc == null)
                .Select(h => new { h.Id, h.UserId, h.OrganizationalUnitId, h.UnitCode, h.EffectiveFromUtc })
                .FirstOrDefault();

            var auditSummaryIndex = state.Audits
                .GroupBy(a => new { a.OrganizationalUnitId, a.CurrentStatus })
                .Select(g => new
                {
                    g.Key.OrganizationalUnitId,
                    g.Key.CurrentStatus,
                    Count = g.Count(),
                    AuditIds = g.Select(x => x.Id).ToList()
                }).ToList();

            return (
                JsonEntitySerializer.SerializeObjectBytes(usersIndex),
                JsonEntitySerializer.SerializeObjectBytes(new { hasActiveRep = activeHcRep != null, activeRep = activeHcRep }),
                JsonEntitySerializer.SerializeObjectBytes(auditSummaryIndex));
        }

        private async Task<bool> IndexesRequireRebuildAsync(JsonIsoStateSnapshot state, CancellationToken cancellationToken)
        {
            var (usersBytes, hcRepBytes, auditSummaryBytes) = BuildIndexPayloads(state);
            var expectedFiles = new (string Path, byte[] ExpectedBytes)[]
            {
                (Path.Combine(IndexesDirectoryPath, "users_by_identifier.json"), usersBytes),
                (Path.Combine(IndexesDirectoryPath, "active_hc_rep.json"), hcRepBytes),
                (Path.Combine(IndexesDirectoryPath, "audits_by_unit_status.json"), auditSummaryBytes)
            };

            foreach (var (path, expectedBytes) in expectedFiles)
            {
                if (!File.Exists(path)) return true;
                var existingBytes = await File.ReadAllBytesAsync(path, cancellationToken);
                if (!existingBytes.AsSpan().SequenceEqual(expectedBytes)) return true;
            }

            return false;
        }

        private async Task WriteManifestAndIndexesAsync(CancellationToken cancellationToken)
        {
            await JsonEntitySerializer.WriteAtomicAsync(
                Path.Combine(StorageRootPath, "manifest.json"),
                JsonEntitySerializer.SerializeObjectBytes(Manifest),
                "man-" + Guid.NewGuid().ToString("N")[..6],
                false,
                cancellationToken);

            // Maintain lightweight lookup indexes in indexes/
            var (usersBytes, hcRepBytes, auditSummaryBytes) = BuildIndexPayloads(CommittedState);

            await JsonEntitySerializer.WriteAtomicAsync(
                Path.Combine(IndexesDirectoryPath, "users_by_identifier.json"),
                usersBytes,
                "idx-usr",
                false,
                cancellationToken);

            await JsonEntitySerializer.WriteAtomicAsync(
                Path.Combine(IndexesDirectoryPath, "active_hc_rep.json"),
                hcRepBytes,
                "idx-hcr",
                false,
                cancellationToken);

            await JsonEntitySerializer.WriteAtomicAsync(
                Path.Combine(IndexesDirectoryPath, "audits_by_unit_status.json"),
                auditSummaryBytes,
                "idx-aud",
                false,
                cancellationToken);
        }

        private static string ExtractRecordsSha256(byte[] envelopeBytes)
        {
            using var doc = JsonDocument.Parse(envelopeBytes);
            if (doc.RootElement.TryGetProperty("recordsSha256", out var prop))
            {
                return prop.GetString() ?? JsonEntitySerializer.ComputeSha256Hex(envelopeBytes);
            }
            return JsonEntitySerializer.ComputeSha256Hex(envelopeBytes);
        }
    }
}

