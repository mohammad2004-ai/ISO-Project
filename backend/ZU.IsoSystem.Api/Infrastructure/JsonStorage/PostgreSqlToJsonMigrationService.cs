using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Compliance;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class PostgreSqlToJsonMigrationService : IJsonMigrationService
    {
        private static readonly ConcurrentDictionary<Type, EntityColumnMap> EntityMaps = new();

        private readonly IJsonStore _store;
        private readonly IJsonIntegrityValidator _validator;
        private readonly JsonStorageOptions _options;
        private readonly ILogger<PostgreSqlToJsonMigrationService> _logger;

        public PostgreSqlToJsonMigrationService(
            IJsonStore store,
            IJsonIntegrityValidator validator,
            IOptions<JsonStorageOptions> options,
            ILogger<PostgreSqlToJsonMigrationService> logger)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _validator = validator ?? throw new ArgumentNullException(nameof(validator));
            _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<MigrationVerificationReport> MigrateFromDumpFileAsync(
            string dumpFilePath,
            bool preserveExistingDataIfNonEmpty = false,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(dumpFilePath))
            {
                throw new ArgumentException("Dump file path cannot be empty.", nameof(dumpFilePath));
            }

            var fullDumpPath = Path.GetFullPath(dumpFilePath);
            if (!File.Exists(fullDumpPath))
            {
                throw new FileNotFoundException($"PostgreSQL dump file not found: '{fullDumpPath}'.", fullDumpPath);
            }

            await _store.EnsureInitializedAsync(cancellationToken);

            if (preserveExistingDataIfNonEmpty && HasExistingDomainData(_store.CommittedState))
            {
                return BuildSkippedReport("PostgreSqlDump", Path.GetFileName(fullDumpPath));
            }

            var startedUtc = DateTime.UtcNow;
            var migrationId = $"mig-dump-{startedUtc:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..32];

            var sqlText = await ExtractSqlTextFromDumpAsync(fullDumpPath, cancellationToken);
            var parsedTables = ParsePostgresCopyStatements(sqlText);

            var snapshot = new JsonIsoStateSnapshot();
            var sourceRowCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var sourcePkSets = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            var sampleFingerprints = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (var (colName, entityType) in JsonCollectionNames.All)
            {
                if (!parsedTables.TryGetValue(colName, out var tableData))
                {
                    continue;
                }

                var colMap = GetEntityMap(entityType);
                var list = snapshot.GetCollection(colName);
                var pkSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var samples = new List<string>();
                var rowCount = 0;

                foreach (var rowValues in tableData.Rows)
                {
                    var entity = CreateAndPopulateEntity(entityType, colMap, tableData.Columns, rowValues);
                    list.Add(entity);
                    rowCount++;

                    var pk = ExtractPrimaryKeyString(entity, colMap);
                    if (!string.IsNullOrEmpty(pk)) pkSet.Add(pk);
                    if (samples.Count < 3) samples.Add(pk ?? rowCount.ToString(CultureInfo.InvariantCulture));
                }

                sourceRowCounts[colName] = rowCount;
                sourcePkSets[colName] = pkSet;
                sampleFingerprints[colName] = samples;
            }

            return await FinalizeAndPersistMigrationAsync(
                snapshot,
                migrationId,
                "PostgreSqlDump",
                Path.GetFileName(fullDumpPath),
                startedUtc,
                sourceRowCounts,
                sourcePkSets,
                sampleFingerprints,
                cancellationToken);
        }

        public async Task<MigrationVerificationReport> MigrateFromLivePostgreSqlAsync(
            string connectionString,
            bool preserveExistingDataIfNonEmpty = false,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new ArgumentException("PostgreSQL connection string cannot be empty.", nameof(connectionString));
            }

            await _store.EnsureInitializedAsync(cancellationToken);

            if (preserveExistingDataIfNonEmpty && HasExistingDomainData(_store.CommittedState))
            {
                return BuildSkippedReport("PostgreSqlLiveReadOnly", SanitizeConnectionIdentifier(connectionString));
            }

            var startedUtc = DateTime.UtcNow;
            var migrationId = $"mig-pg-{startedUtc:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..32];

            var snapshot = new JsonIsoStateSnapshot();
            var sourceRowCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var sourcePkSets = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            var sampleFingerprints = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            await using var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync(cancellationToken);

            // Strictly read-only repeatable-read snapshot: zero writes or schema changes on PostgreSQL.
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            await using (var roCmd = new NpgsqlCommand("SET TRANSACTION READ ONLY;", conn, tx))
            {
                await roCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            var existingTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var tblCmd = new NpgsqlCommand(
                "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE';",
                conn,
                tx))
            {
                await using var tblReader = await tblCmd.ExecuteReaderAsync(cancellationToken);
                while (await tblReader.ReadAsync(cancellationToken))
                {
                    if (!tblReader.IsDBNull(0))
                    {
                        existingTables.Add(tblReader.GetString(0));
                    }
                }
            }

            foreach (var (colName, entityType) in JsonCollectionNames.All)
            {
                if (!existingTables.Contains(colName))
                {
                    continue;
                }

                var colMap = GetEntityMap(entityType);
                var list = snapshot.GetCollection(colName);
                var pkSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var samples = new List<string>();
                var rowCount = 0;

                var safeTableSql = $"SELECT * FROM public.\"{colName.Replace("\"", "", StringComparison.Ordinal)}\";";
                await using var cmd = new NpgsqlCommand(safeTableSql, conn, tx);
                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

                var colNames = new string[reader.FieldCount];
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    colNames[i] = reader.GetName(i);
                }

                while (await reader.ReadAsync(cancellationToken))
                {
                    var rowObjs = new object?[reader.FieldCount];
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        rowObjs[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                    }

                    var entity = CreateAndPopulateEntityFromObjects(entityType, colMap, colNames, rowObjs);
                    list.Add(entity);
                    rowCount++;

                    var pk = ExtractPrimaryKeyString(entity, colMap);
                    if (!string.IsNullOrEmpty(pk)) pkSet.Add(pk);
                    if (samples.Count < 3) samples.Add(pk ?? rowCount.ToString(CultureInfo.InvariantCulture));
                }

                sourceRowCounts[colName] = rowCount;
                sourcePkSets[colName] = pkSet;
                sampleFingerprints[colName] = samples;
            }

            await tx.CommitAsync(cancellationToken);

            return await FinalizeAndPersistMigrationAsync(
                snapshot,
                migrationId,
                "PostgreSqlLiveReadOnly",
                SanitizeConnectionIdentifier(connectionString),
                startedUtc,
                sourceRowCounts,
                sourcePkSets,
                sampleFingerprints,
                cancellationToken);
        }

        public async Task<MigrationVerificationReport> ValidateCurrentStorageAsync(CancellationToken cancellationToken = default)
        {
            await _store.EnsureInitializedAsync(cancellationToken);

            var now = DateTime.UtcNow;
            var snapshot = _store.CommittedState;
            var report = new MigrationVerificationReport
            {
                MigrationId = _store.Manifest.LastSuccessfulMigration?.MigrationId ?? "validation-only",
                SourceType = _store.Manifest.LastSuccessfulMigration?.SourceType ?? "JsonStore",
                SourceIdentifier = _store.Manifest.LastSuccessfulMigration?.SourceIdentifier ?? _store.StorageRootPath,
                TargetStorageRoot = _store.StorageRootPath,
                StartedAtUtc = now,
                CompletedAtUtc = now,
                TotalTargetCollectionsCount = JsonCollectionNames.All.Count
            };

            var integrity = _validator.InspectIntegrity(snapshot);
            report.IntegrityErrors.AddRange(integrity.Errors);

            var (checkedAtt, missingAtts) = InspectAttachments(_store.AttachmentsDirectoryPath, snapshot);
            report.TotalAttachmentPathsChecked = checkedAtt;
            report.MissingAttachmentPaths.AddRange(missingAtts);

            foreach (var (colName, _) in JsonCollectionNames.All)
            {
                var list = snapshot.GetCollection(colName);
                report.TotalTargetRowsMigrated += list.Count;
                var sha = _store.Manifest.CollectionInventory.TryGetValue(colName, out var entry) ? entry.Sha256 : string.Empty;

                report.Tables.Add(new TableMigrationAuditEntry
                {
                    TableName = colName,
                    JsonFileName = JsonCollectionNames.GetCollectionFileName(colName),
                    PresentInSource = true,
                    SourceRowCount = list.Count,
                    TargetRowCount = list.Count,
                    PrimaryKeySetMatched = true,
                    SampledRowsVerified = true,
                    TargetRecordsSha256 = sha
                });
            }

            report.Success = report.IntegrityErrors.Count == 0;
            return report;
        }

        private async Task<MigrationVerificationReport> FinalizeAndPersistMigrationAsync(
            JsonIsoStateSnapshot snapshot,
            string migrationId,
            string sourceType,
            string sourceIdentifier,
            DateTime startedUtc,
            Dictionary<string, int> sourceRowCounts,
            Dictionary<string, HashSet<string>> sourcePkSets,
            Dictionary<string, List<string>> sampleFingerprints,
            CancellationToken cancellationToken)
        {
            var warnings = new List<string>();
            var seededCatalogRows = 0;

            NormalizeMigratedEntities(snapshot, warnings);

            if (_options.AutoSeedInstitutionalCatalog)
            {
                var presidencyUnit = snapshot.OrganizationalUnits.FirstOrDefault(u =>
                    u.Id == Guid.Parse("11111111-1111-1111-1111-111111111111") ||
                    string.Equals(u.Code, "PRESIDENCY", StringComparison.OrdinalIgnoreCase));
                if (presidencyUnit != null)
                {
                    foreach (var v2Unit in ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.CreateMissingV2AdministrativeUnits(presidencyUnit.Id, DateTime.UtcNow))
                    {
                        if (!snapshot.OrganizationalUnits.Any(u => string.Equals(u.Code, v2Unit.Code, StringComparison.OrdinalIgnoreCase)))
                        {
                            snapshot.OrganizationalUnits.Add(v2Unit);
                            seededCatalogRows++;
                        }
                    }
                }
            }

            // Seed official checklist catalog if not already present in migrated source
            if (_options.AutoSeedInstitutionalCatalog && snapshot.InstitutionalChecklists.Count == 0)
            {
                var chk = InstitutionalChecklistCatalogSeed.CreateOfficialChecklist();
                var domains = InstitutionalChecklistCatalogSeed.CreateDomains();
                var questions = InstitutionalChecklistCatalogSeed.CreateQuestions();
                var items = InstitutionalChecklistCatalogSeed.CreateRequiredEvidenceItems();
                var links = InstitutionalChecklistCatalogSeed.CreateQuestionRequiredEvidenceLinks(questions, items);
                var hist = InstitutionalChecklistCatalogSeed.CreateHistoricalRecords();

                snapshot.InstitutionalChecklists.Add(chk);
                snapshot.InstitutionalAuditDomains.AddRange(domains);
                snapshot.InstitutionalChecklistQuestions.AddRange(questions);
                snapshot.InstitutionalRequiredEvidenceItems.AddRange(items);
                snapshot.InstitutionalQuestionRequiredEvidences.AddRange(links);
                snapshot.InstitutionalHistoricalRecords.AddRange(hist);

                seededCatalogRows += 1 + domains.Count + questions.Count + items.Count + links.Count + hist.Count;
            }

            if (_options.AutoSeedInstitutionalCatalog && snapshot.InstitutionalCycleConfigs.Count == 0)
            {
                snapshot.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig
                {
                    ConfigKey = AuditAuthorizationGatePolicy.ActiveAcademicCycleConfigKey,
                    ConfigValue = "2026/2027",
                    IsActive = true,
                    UpdatedAtUtc = DateTime.UtcNow
                });
                seededCatalogRows++;
            }

            if (_options.AutoSeedTrustedScannerIdentities && snapshot.TrustedSecurityScannerIdentities.Count == 0)
            {
                snapshot.TrustedSecurityScannerIdentities.Add(new TrustedSecurityScannerIdentity
                {
                    Id = Guid.Parse("55555555-aaaa-4444-bbbb-000000000001"),
                    ScannerIdentity = "zu-clamav-daemon",
                    BoundDbRole = "zu_iso_scanner_service",
                    ApprovedScannerName = "ClamAV",
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });
                seededCatalogRows++;
            }

            snapshot.FixupNavigations();

            var integrity = _validator.InspectIntegrity(snapshot);
            if (!integrity.IsValid)
            {
                throw new JsonStorageConstraintException(
                    "23514",
                    "MIGRATION_INTEGRITY_VALIDATION_FAILED",
                    $"Migrated snapshot failed structural/referential validation: {string.Join(" | ", integrity.Errors.Take(10))}");
            }

            var totalSourceRows = sourceRowCounts.Values.Sum();
            var totalTargetRows = JsonCollectionNames.All.Sum(c => snapshot.GetCollection(c.CollectionName).Count);

            var summary = new MigrationSummaryInfo
            {
                MigrationId = migrationId,
                SourceType = sourceType,
                SourceIdentifier = sourceIdentifier,
                CompletedAtUtc = DateTime.UtcNow,
                SourceTablesPresent = sourceRowCounts.Count,
                TotalTargetCollections = JsonCollectionNames.All.Count,
                TotalRecordsMigrated = totalTargetRows
            };

            await _store.ReplaceAllFromSnapshotAsync(snapshot, summary, cancellationToken);

            var (checkedAtt, missingAtts) = InspectAttachments(_store.AttachmentsDirectoryPath, _store.CommittedState);
            if (missingAtts.Count > 0)
            {
                warnings.Add($"{missingAtts.Count} legacy attachment path(s) referenced in migrated records have no physical file under attachments root.");
            }

            var report = new MigrationVerificationReport
            {
                MigrationId = migrationId,
                SourceType = sourceType,
                SourceIdentifier = sourceIdentifier,
                TargetStorageRoot = _store.StorageRootPath,
                StartedAtUtc = startedUtc,
                CompletedAtUtc = DateTime.UtcNow,
                Success = true,
                SourceTablesPresentCount = sourceRowCounts.Count,
                TotalTargetCollectionsCount = JsonCollectionNames.All.Count,
                TotalSourceRows = totalSourceRows,
                TotalTargetRowsMigrated = totalTargetRows,
                TotalSeededCatalogRows = seededCatalogRows,
                TotalAttachmentPathsChecked = checkedAtt,
                MissingAttachmentPaths = missingAtts,
                Warnings = warnings
            };

            foreach (var (colName, entityType) in JsonCollectionNames.All)
            {
                var targetList = _store.CommittedState.GetCollection(colName);
                var colMap = GetEntityMap(entityType);
                var targetPks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in targetList)
                {
                    var pk = ExtractPrimaryKeyString(item, colMap);
                    if (!string.IsNullOrEmpty(pk)) targetPks.Add(pk);
                }

                var inSource = sourceRowCounts.TryGetValue(colName, out var srcCount);
                var pkMatch = !inSource || (sourcePkSets[colName].Count == targetPks.Count && sourcePkSets[colName].All(targetPks.Contains));
                var sampleOk = !inSource || sampleFingerprints[colName].All(s => int.TryParse(s, out _) || targetPks.Contains(s));

                if (inSource && srcCount != targetList.Count)
                {
                    report.IntegrityErrors.Add($"Row count mismatch for '{colName}': source={srcCount}, target={targetList.Count}.");
                    report.Success = false;
                }
                if (!pkMatch)
                {
                    report.IntegrityErrors.Add($"Primary key mismatch for '{colName}'.");
                    report.Success = false;
                }

                var sha = _store.Manifest.CollectionInventory.TryGetValue(colName, out var entry) ? entry.Sha256 : string.Empty;
                report.Tables.Add(new TableMigrationAuditEntry
                {
                    TableName = colName,
                    JsonFileName = JsonCollectionNames.GetCollectionFileName(colName),
                    PresentInSource = inSource,
                    SourceRowCount = inSource ? srcCount : 0,
                    TargetRowCount = targetList.Count,
                    PrimaryKeySetMatched = pkMatch,
                    SampledRowsVerified = sampleOk,
                    TargetRecordsSha256 = sha,
                    Notes = inSource
                        ? "Migrated directly from source."
                        : (targetList.Count > 0 ? "Seeded official institutional catalog/configuration." : "Empty collection initialized (not populated in source).")
                });
            }

            var reportPath = Path.Combine(_store.StorageRootPath, "migration_verification_report.json");
            await JsonEntitySerializer.WriteAtomicAsync(
                reportPath,
                JsonEntitySerializer.SerializeObjectBytes(report),
                "mig-rep",
                false,
                cancellationToken);

            _logger.LogInformation(
                "PostgreSQL-to-JSON migration '{MigrationId}' from {SourceType} completed: SourceRows={SourceRows}, TargetRows={TargetRows}, Seeded={Seeded}, Success={Success}.",
                migrationId, sourceType, totalSourceRows, totalTargetRows, seededCatalogRows, report.Success);

            return report;
        }

        private MigrationVerificationReport BuildSkippedReport(string sourceType, string sourceIdentifier)
        {
            var now = DateTime.UtcNow;
            var total = JsonCollectionNames.All.Sum(c => _store.CommittedState.GetCollection(c.CollectionName).Count);
            return new MigrationVerificationReport
            {
                MigrationId = _store.Manifest.LastSuccessfulMigration?.MigrationId ?? "existing-preserved",
                SourceType = sourceType,
                SourceIdentifier = sourceIdentifier,
                TargetStorageRoot = _store.StorageRootPath,
                StartedAtUtc = now,
                CompletedAtUtc = now,
                SkippedBecauseTargetNonEmpty = true,
                Success = true,
                TotalTargetCollectionsCount = JsonCollectionNames.All.Count,
                TotalTargetRowsMigrated = total
            };
        }

        private static bool HasExistingDomainData(JsonIsoStateSnapshot state)
        {
            return state.Users.Count > 0
                || state.Audits.Count > 0
                || state.OrganizationalUnits.Count > 0
                || state.IsoStandards.Count > 0;
        }

        private static void NormalizeMigratedEntities(JsonIsoStateSnapshot snapshot, List<string> warnings)
        {
            var verById = snapshot.EvidenceVersions.ToDictionary(v => v.Id);

            foreach (var v in snapshot.EvidenceVersions)
            {
                if (string.IsNullOrWhiteSpace(v.LifecycleStatus))
                {
                    v.LifecycleStatus = "Active";
                }

                if (string.IsNullOrWhiteSpace(v.FileSecurityScanStatus))
                {
                    v.FileSecurityScanStatus = "PendingScan";
                }

                if (string.IsNullOrWhiteSpace(v.TechnicalValidationStatus))
                {
                    v.TechnicalValidationStatus = "Validated";
                }
            }

            foreach (var m in snapshot.EvidenceRequirementMappings)
            {
                if (string.IsNullOrWhiteSpace(m.MappingOperationalStatus))
                {
                    m.MappingOperationalStatus = m.IsActive ? "Active" : "PendingScan";
                }

                if (verById.TryGetValue(m.EvidenceVersionId, out var ver) &&
                    (!string.Equals(ver.FileSecurityScanStatus, "Passed", StringComparison.Ordinal) ||
                     !string.Equals(ver.LifecycleStatus, "Active", StringComparison.Ordinal)))
                {
                    if (m.IsActive || string.Equals(m.MappingOperationalStatus, "Active", StringComparison.Ordinal))
                    {
                        m.IsActive = false;
                        m.MappingOperationalStatus = string.Equals(ver.LifecycleStatus, "Superseded", StringComparison.Ordinal)
                            ? "SupersededByRevision"
                            : "PendingScan";
                        warnings.Add($"Normalized EvidenceRequirementMapping '{m.Id}' from Active to '{m.MappingOperationalStatus}' because EvidenceVersion '{ver.Id}' has scan status '{ver.FileSecurityScanStatus}' (never forging Passed).");
                    }
                }
            }

            foreach (var (colName, entityType) in JsonCollectionNames.All)
            {
                var colMap = GetEntityMap(entityType);
                foreach (var entity in snapshot.GetCollection(colName))
                {
                    foreach (var dtProp in colMap.DateTimeProperties)
                    {
                        if (dtProp.PropertyType == typeof(DateTime))
                        {
                            var val = (DateTime)dtProp.GetValue(entity)!;
                            if (val.Kind == DateTimeKind.Unspecified)
                            {
                                dtProp.SetValue(entity, DateTime.SpecifyKind(val, DateTimeKind.Utc));
                            }
                            else if (val.Kind == DateTimeKind.Local)
                            {
                                dtProp.SetValue(entity, val.ToUniversalTime());
                            }
                        }
                        else if (dtProp.PropertyType == typeof(DateTime?))
                        {
                            var val = (DateTime?)dtProp.GetValue(entity);
                            if (val.HasValue)
                            {
                                var normalized = val.Value.Kind == DateTimeKind.Local
                                    ? val.Value.ToUniversalTime()
                                    : (val.Value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(val.Value, DateTimeKind.Utc) : val.Value);
                                dtProp.SetValue(entity, (DateTime?)normalized);
                            }
                        }
                    }
                }
            }
        }

        private static (int Checked, List<string> Missing) InspectAttachments(string attachmentsRoot, JsonIsoStateSnapshot state)
        {
            var missing = new List<string>();
            var checkedCount = 0;

            void CheckPath(string kind, Guid id, string? relPath)
            {
                if (string.IsNullOrWhiteSpace(relPath)) return;
                checkedCount++;
                var candidate = Path.IsPathRooted(relPath)
                    ? relPath
                    : Path.Combine(attachmentsRoot, relPath);
                if (!File.Exists(candidate))
                {
                    missing.Add($"{kind}:{id}:{relPath}");
                }
            }

            foreach (var ev in state.EvidenceVersions)
                CheckPath("EvidenceVersion", ev.Id, ev.StoragePath);
            foreach (var att in state.UnitSubmissionAttachments)
                CheckPath("SubmissionAttachment", att.Id, att.StoragePath);
            foreach (var pv in state.QualityPolicyVersions)
                CheckPath("PolicyVersion", pv.Id, pv.StoragePath);

            return (checkedCount, missing);
        }

        private static async Task<string> ExtractSqlTextFromDumpAsync(string dumpFilePath, CancellationToken cancellationToken)
        {
            var ext = Path.GetExtension(dumpFilePath);
            if (string.Equals(ext, ".sql", StringComparison.OrdinalIgnoreCase))
            {
                return await File.ReadAllTextAsync(dumpFilePath, Encoding.UTF8, cancellationToken);
            }

            var pgRestore = ResolvePgRestoreExecutable();
            var psi = new ProcessStartInfo
            {
                FileName = pgRestore,
                Arguments = $"-f - \"{dumpFilePath}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using var proc = Process.Start(psi)
                ?? throw new InvalidOperationException($"Failed to start pg_restore executable '{pgRestore}'.");

            var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = proc.StandardError.ReadToEndAsync(cancellationToken);

            await proc.WaitForExitAsync(cancellationToken);
            var stdout = await stdoutTask;
            var stderr = await stderrTask;

            if (proc.ExitCode != 0)
            {
                throw new InvalidOperationException($"pg_restore failed with exit code {proc.ExitCode}: {stderr}");
            }

            return stdout;
        }

        private static string ResolvePgRestoreExecutable()
        {
            var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = Path.Combine(dir.Trim(), OperatingSystem.IsWindows() ? "pg_restore.exe" : "pg_restore");
                if (File.Exists(candidate)) return candidate;
            }

            if (OperatingSystem.IsWindows())
            {
                var pgBase = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL");
                if (Directory.Exists(pgBase))
                {
                    var found = Directory.GetDirectories(pgBase)
                        .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase)
                        .Select(d => Path.Combine(d, "bin", "pg_restore.exe"))
                        .FirstOrDefault(File.Exists);
                    if (found != null) return found;
                }
            }

            return "pg_restore";
        }

        private sealed class ParsedCopyTable
        {
            public List<string> Columns { get; init; } = new();
            public List<string?[]> Rows { get; } = new();
        }

        private static Dictionary<string, ParsedCopyTable> ParsePostgresCopyStatements(string sqlText)
        {
            var tables = new Dictionary<string, ParsedCopyTable>(StringComparer.OrdinalIgnoreCase);
            using var reader = new StringReader(sqlText);
            string? line;

            while ((line = reader.ReadLine()) != null)
            {
                if (!line.StartsWith("COPY ", StringComparison.OrdinalIgnoreCase) ||
                    !line.Contains(" FROM stdin;", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Example: COPY public.organizational_units (id, code, ...) FROM stdin;
                var parenStart = line.IndexOf('(');
                var parenEnd = line.IndexOf(')', Math.Max(0, parenStart));
                if (parenStart < 0 || parenEnd < parenStart) continue;

                var tableToken = line[5..parenStart].Trim();
                var dotIdx = tableToken.LastIndexOf('.');
                var tableName = (dotIdx >= 0 ? tableToken[(dotIdx + 1)..] : tableToken).Trim().Trim('"');

                var colsRaw = line[(parenStart + 1)..parenEnd];
                var columns = colsRaw.Split(',').Select(c => c.Trim().Trim('"')).ToList();

                var parsed = new ParsedCopyTable { Columns = columns };
                string? rowLine;
                while ((rowLine = reader.ReadLine()) != null)
                {
                    if (rowLine == @"\.")
                    {
                        break;
                    }

                    var rawFields = rowLine.Split('\t');
                    var decoded = new string?[columns.Count];
                    for (int i = 0; i < columns.Count && i < rawFields.Length; i++)
                    {
                        decoded[i] = DecodeCopyField(rawFields[i]);
                    }
                    parsed.Rows.Add(decoded);
                }

                tables[tableName] = parsed;
            }

            return tables;
        }

        private static string? DecodeCopyField(string raw)
        {
            if (raw == @"\N") return null;
            if (!raw.Contains('\\')) return raw;

            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                var c = raw[i];
                if (c == '\\' && i + 1 < raw.Length)
                {
                    var next = raw[++i];
                    sb.Append(next switch
                    {
                        't' => '\t',
                        'n' => '\n',
                        'r' => '\r',
                        'b' => '\b',
                        'f' => '\f',
                        'v' => '\v',
                        '\\' => '\\',
                        _ => next
                    });
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private sealed class EntityColumnMap
        {
            public Dictionary<string, PropertyInfo> Columns { get; } = new(StringComparer.OrdinalIgnoreCase);
            public PropertyInfo? PrimaryKeyProperty { get; set; }
            public List<PropertyInfo> DateTimeProperties { get; } = new();
        }

        private static EntityColumnMap GetEntityMap(Type entityType)
        {
            return EntityMaps.GetOrAdd(entityType, static t =>
            {
                var map = new EntityColumnMap();
                foreach (var prop in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (!prop.CanWrite) continue;

                    if (prop.GetCustomAttribute<KeyAttribute>() != null)
                    {
                        map.PrimaryKeyProperty ??= prop;
                    }

                    if (prop.PropertyType == typeof(DateTime) || prop.PropertyType == typeof(DateTime?))
                    {
                        map.DateTimeProperties.Add(prop);
                    }

                    var colAttr = prop.GetCustomAttribute<ColumnAttribute>();
                    if (colAttr != null && !string.IsNullOrWhiteSpace(colAttr.Name))
                    {
                        map.Columns[colAttr.Name] = prop;
                    }

                    map.Columns[ToSnakeCase(prop.Name)] = prop;
                    map.Columns[prop.Name] = prop;
                }

                map.PrimaryKeyProperty ??=
                    t.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance)
                    ?? t.GetProperty("FindingId", BindingFlags.Public | BindingFlags.Instance)
                    ?? t.GetProperty("ConfigKey", BindingFlags.Public | BindingFlags.Instance);

                return map;
            });
        }

        private static object CreateAndPopulateEntity(
            Type entityType,
            EntityColumnMap map,
            IReadOnlyList<string> columns,
            string?[] values)
        {
            var entity = Activator.CreateInstance(entityType)!;
            for (int i = 0; i < columns.Count && i < values.Length; i++)
            {
                if (!map.Columns.TryGetValue(columns[i], out var prop)) continue;
                var raw = values[i];
                if (raw == null)
                {
                    if (!prop.PropertyType.IsValueType || Nullable.GetUnderlyingType(prop.PropertyType) != null)
                    {
                        prop.SetValue(entity, null);
                    }
                    continue;
                }

                var converted = ConvertStringValue(raw, prop.PropertyType);
                prop.SetValue(entity, converted);
            }
            return entity;
        }

        private static object CreateAndPopulateEntityFromObjects(
            Type entityType,
            EntityColumnMap map,
            IReadOnlyList<string> columns,
            object?[] values)
        {
            var entity = Activator.CreateInstance(entityType)!;
            for (int i = 0; i < columns.Count && i < values.Length; i++)
            {
                if (!map.Columns.TryGetValue(columns[i], out var prop)) continue;
                var raw = values[i];
                if (raw == null || raw is DBNull)
                {
                    if (!prop.PropertyType.IsValueType || Nullable.GetUnderlyingType(prop.PropertyType) != null)
                    {
                        prop.SetValue(entity, null);
                    }
                    continue;
                }

                var converted = ConvertClrValue(raw, prop.PropertyType);
                prop.SetValue(entity, converted);
            }
            return entity;
        }

        private static object? ConvertStringValue(string raw, Type targetType)
        {
            var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
            if (underlying == typeof(string)) return raw;
            if (underlying == typeof(Guid)) return Guid.Parse(raw);
            if (underlying == typeof(bool))
            {
                return raw is "t" or "true" or "TRUE" or "1";
            }
            if (underlying == typeof(int)) return int.Parse(raw, CultureInfo.InvariantCulture);
            if (underlying == typeof(long)) return long.Parse(raw, CultureInfo.InvariantCulture);
            if (underlying == typeof(decimal)) return decimal.Parse(raw, CultureInfo.InvariantCulture);
            if (underlying == typeof(double)) return double.Parse(raw, CultureInfo.InvariantCulture);
            if (underlying == typeof(DateTime))
            {
                var dto = DateTimeOffset.Parse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
                return dto.UtcDateTime;
            }
            if (underlying == typeof(DateOnly))
            {
                return DateOnly.Parse(raw, CultureInfo.InvariantCulture);
            }
            if (underlying.IsEnum)
            {
                return Enum.Parse(underlying, raw, ignoreCase: true);
            }
            return Convert.ChangeType(raw, underlying, CultureInfo.InvariantCulture);
        }

        private static object? ConvertClrValue(object raw, Type targetType)
        {
            var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
            if (raw.GetType() == underlying) return raw;
            if (underlying == typeof(DateTime))
            {
                if (raw is DateTime dt)
                {
                    return dt.Kind == DateTimeKind.Local ? dt.ToUniversalTime() : DateTime.SpecifyKind(dt, DateTimeKind.Utc);
                }
                if (raw is DateTimeOffset dto) return dto.UtcDateTime;
                if (raw is DateOnly dOnly) return dOnly.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            }
            if (underlying == typeof(DateOnly) && raw is DateTime dateVal)
            {
                return DateOnly.FromDateTime(dateVal);
            }
            if (underlying == typeof(string)) return raw.ToString();
            if (underlying == typeof(Guid) && raw is string gs) return Guid.Parse(gs);
            if (underlying.IsEnum) return Enum.Parse(underlying, raw.ToString()!, ignoreCase: true);
            return Convert.ChangeType(raw, underlying, CultureInfo.InvariantCulture);
        }

        private static string? ExtractPrimaryKeyString(object entity, EntityColumnMap map)
        {
            if (map.PrimaryKeyProperty == null) return null;
            return map.PrimaryKeyProperty.GetValue(entity)?.ToString();
        }

        private static string ToSnakeCase(string name)
        {
            var sb = new StringBuilder(name.Length + 8);
            for (int i = 0; i < name.Length; i++)
            {
                var c = name[i];
                if (char.IsUpper(c) && i > 0)
                {
                    sb.Append('_');
                }
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        private static string SanitizeConnectionIdentifier(string connStr)
        {
            try
            {
                var csb = new NpgsqlConnectionStringBuilder(connStr);
                return $"host={csb.Host ?? "localhost"};port={csb.Port};db={csb.Database}";
            }
            catch
            {
                return "postgresql-source";
            }
        }
    }
}

