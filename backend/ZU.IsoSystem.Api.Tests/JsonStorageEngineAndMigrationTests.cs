using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;
using Xunit.Abstractions;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class JsonStorageEngineAndMigrationTests : IDisposable
    {
        private readonly ITestOutputHelper _output;
        private readonly List<string> _tempRoots = new();

        public JsonStorageEngineAndMigrationTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private string CreateTempRoot()
        {
            var path = Path.Combine(Path.GetTempPath(), $"zu-iso-engine-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(path);
            _tempRoots.Add(path);
            return path;
        }

        private static ServiceProvider BuildIsolatedStorageProvider(
            string rootPath,
            Action<JsonStorageOptions>? configure = null)
        {
            var services = new ServiceCollection();
            services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
            services.Configure<JsonStorageOptions>(opts =>
            {
                opts.StorageRootPath = rootPath;
                opts.AllowMultiInstance = false;
                opts.AutoSeedInstitutionalCatalog = true;
                opts.AutoSeedTrustedScannerIdentities = true;
                opts.SchemaVersion = JsonStorageOptions.DefaultSchemaVersion;
                opts.FormatVersion = JsonStorageOptions.DefaultFormatVersion;
                configure?.Invoke(opts);
            });

            services.AddSingleton<IJsonConcurrencyManager, JsonConcurrencyManager>();
            services.AddSingleton<IJsonIntegrityValidator, JsonIntegrityValidator>();
            services.AddSingleton<IJsonRecoveryService, JsonRecoveryService>();
            services.AddSingleton<IJsonStore, FileSystemJsonStore>();
            services.AddSingleton<IJsonTransactionManager, JsonTransactionManager>();
            services.AddSingleton<IJsonBackupService, JsonBackupService>();
            services.AddSingleton<IJsonMigrationService, PostgreSqlToJsonMigrationService>();

            services.AddScoped<JsonIsoDbContext>();
            services.AddScoped<IsoDbContext>(sp => sp.GetRequiredService<JsonIsoDbContext>());

            return services.BuildServiceProvider();
        }

        private static string ResolveDumpPath()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "database", "backups", "zu_iso_db.dump");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
                dir = dir.Parent;
            }
            throw new FileNotFoundException("Could not locate database/backups/zu_iso_db.dump.");
        }

        public void Dispose()
        {
            foreach (var root in _tempRoots)
            {
                try
                {
                    if (Directory.Exists(root))
                    {
                        Directory.Delete(root, recursive: true);
                    }
                }
                catch
                {
                    // Best-effort cleanup
                }
            }
        }

        [Fact]
        public async Task AtomicWriteAndOrphanTempCleanup_InitializesManifestAndAll52Collections()
        {
            var root = CreateTempRoot();
            var stateDir = Path.Combine(root, "state");
            var journalDir = Path.Combine(root, "journal");
            Directory.CreateDirectory(stateDir);
            Directory.CreateDirectory(journalDir);

            var orphanStateTmp = Path.Combine(stateDir, "audits.json.tx-orphan.tmp");
            var orphanJournalTmp = Path.Combine(journalDir, "leftover.tmp");
            await File.WriteAllTextAsync(orphanStateTmp, "{\"partial\":true");
            await File.WriteAllTextAsync(orphanJournalTmp, "abandoned");

            await using var sp = BuildIsolatedStorageProvider(root);
            var recovery = sp.GetRequiredService<IJsonRecoveryService>();
            var store = sp.GetRequiredService<IJsonStore>();

            var outcome = await recovery.RecoverAndVerifyOnStartupAsync(root);
            Assert.True(outcome.CleanedTempFilesCount >= 2);
            Assert.False(File.Exists(orphanStateTmp));
            Assert.False(File.Exists(orphanJournalTmp));

            await store.EnsureInitializedAsync();
            Assert.True(File.Exists(Path.Combine(root, "manifest.json")));
            Assert.Equal(52, JsonCollectionNames.All.Count);
            Assert.Equal(52, store.Manifest.CollectionInventory.Count);

            foreach (var (colName, _) in JsonCollectionNames.All)
            {
                var colPath = Path.Combine(stateDir, JsonCollectionNames.GetCollectionFileName(colName));
                Assert.True(File.Exists(colPath), $"Expected collection file '{colPath}' to exist.");
            }
        }

        [Fact]
        public async Task WalCrashRecovery_SimulateCrashBeforeCommitCompletion_RollsBackPreparedJournalOnStartup()
        {
            var root = CreateTempRoot();
            var markerUnitId = Guid.NewGuid();

            await using (var sp1 = BuildIsolatedStorageProvider(root))
            {
                var store = sp1.GetRequiredService<IJsonStore>();
                await store.EnsureInitializedAsync();

                var options = sp1.GetRequiredService<IOptions<JsonStorageOptions>>().Value;
                options.SimulateCrashBeforeCommitCompletion = true;

                var txManager = sp1.GetRequiredService<IJsonTransactionManager>();
                var concurrency = sp1.GetRequiredService<IJsonConcurrencyManager>();

                await using var tx = await txManager.BeginTransactionAsync();
                concurrency.ExecuteUnderStateMutationLock(() =>
                {
                    store.WorkingState.OrganizationalUnits.Add(new OrganizationalUnit
                    {
                        Id = markerUnitId,
                        Code = "CRASH_MARKER_UNIT",
                        NameAr = "وحدة اختبار الانقطاع",
                        NameEn = "Crash Marker Unit",
                        UnitType = "Academic",
                        IsActive = true
                    });
                });

                await Assert.ThrowsAsync<IOException>(() => tx.CommitAsync());
            }

            // Confirm Prepared journal remains on disk after simulated crash
            var journalDirs = Directory.EnumerateDirectories(Path.Combine(root, "journal"), "tx-*").ToList();
            Assert.NotEmpty(journalDirs);

            // Fresh process startup recovers & rolls back Prepared WAL journal
            await using (var sp2 = BuildIsolatedStorageProvider(root))
            {
                var recovery = sp2.GetRequiredService<IJsonRecoveryService>();
                var outcome = await recovery.RecoverAndVerifyOnStartupAsync(root);
                Assert.Equal(1, outcome.RolledBackTransactionsCount);

                var store2 = sp2.GetRequiredService<IJsonStore>();
                await store2.EnsureInitializedAsync();

                Assert.Empty(Directory.EnumerateDirectories(Path.Combine(root, "journal"), "tx-*"));
                Assert.NotEmpty(Directory.EnumerateFiles(Path.Combine(root, "transactions"), "*.rolledback.json"));
                Assert.DoesNotContain(store2.CommittedState.OrganizationalUnits, u => u.Id == markerUnitId);
            }
        }

        [Fact]
        public async Task DiskWriteFailure_SimulateDiskWriteFailure_FailsSafelyAndPreservesCommittedState()
        {
            var root = CreateTempRoot();
            var baselineUnitId = Guid.NewGuid();
            var failedUnitId = Guid.NewGuid();

            await using var sp = BuildIsolatedStorageProvider(root);
            var store = sp.GetRequiredService<IJsonStore>();
            await store.EnsureInitializedAsync();

            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.OrganizationalUnits.Add(new OrganizationalUnit
                {
                    Id = baselineUnitId,
                    Code = "SAFE_UNIT_01",
                    NameAr = "وحدة سليمة",
                    NameEn = "Safe Unit 01",
                    UnitType = "Administrative",
                    IsActive = true
                });
                await db.SaveChangesAsync();
            }

            var opts = sp.GetRequiredService<IOptions<JsonStorageOptions>>().Value;
            opts.SimulateDiskWriteFailure = true;

            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.OrganizationalUnits.Add(new OrganizationalUnit
                {
                    Id = failedUnitId,
                    Code = "FAILED_DISK_UNIT",
                    NameAr = "وحدة فاشلة",
                    NameEn = "Failed Disk Unit",
                    UnitType = "Administrative",
                    IsActive = true
                });
                await Assert.ThrowsAsync<IOException>(() => db.SaveChangesAsync());
            }

            opts.SimulateDiskWriteFailure = false;
            Assert.Contains(store.CommittedState.OrganizationalUnits, u => u.Id == baselineUnitId);
            Assert.DoesNotContain(store.CommittedState.OrganizationalUnits, u => u.Id == failedUnitId);
            Assert.DoesNotContain(store.WorkingState.OrganizationalUnits, u => u.Id == failedUnitId);

            var readiness = await store.CheckReadinessAsync();
            Assert.True(readiness.Healthy, readiness.Details);
        }

        [Fact]
        public async Task CorruptedJsonFile_FailsClosedOnInitializationAndReadinessCheck()
        {
            var root = CreateTempRoot();

            await using (var sp1 = BuildIsolatedStorageProvider(root))
            {
                await sp1.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            }

            var auditsFile = Path.Combine(root, "state", JsonCollectionNames.GetCollectionFileName(JsonCollectionNames.Audits));
            await File.WriteAllTextAsync(auditsFile, "{ \"schemaVersion\": \"1.0.0\", \"records\": [ CORRUPTED");

            await using var sp2 = BuildIsolatedStorageProvider(root);
            var store2 = sp2.GetRequiredService<IJsonStore>();

            await Assert.ThrowsAsync<JsonStorageCorruptionException>(() => store2.EnsureInitializedAsync());
            var readiness = await store2.CheckReadinessAsync();
            Assert.False(readiness.Healthy);
        }

        [Fact]
        public async Task SchemaVersionMismatch_ThrowsJsonSchemaVersionMismatchException()
        {
            var root = CreateTempRoot();

            await using (var sp1 = BuildIsolatedStorageProvider(root))
            {
                await sp1.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            }

            var manifestPath = Path.Combine(root, "manifest.json");
            var rawManifest = await File.ReadAllTextAsync(manifestPath);
            using var doc = JsonDocument.Parse(rawManifest);
            var tamperedManifest = rawManifest.Replace(
                $"\"{JsonStorageOptions.DefaultSchemaVersion}\"",
                "\"99.0.0\"");
            await File.WriteAllTextAsync(manifestPath, tamperedManifest);

            await using var sp2 = BuildIsolatedStorageProvider(root);
            var recovery = sp2.GetRequiredService<IJsonRecoveryService>();
            await Assert.ThrowsAsync<JsonSchemaVersionMismatchException>(() =>
                recovery.RecoverAndVerifyOnStartupAsync(root));
        }

        [Fact]
        public void MultiInstanceAndProcessLock_EnforcesSingleInstanceGuarantee()
        {
            Assert.Throws<InvalidOperationException>(() =>
                new JsonConcurrencyManager(Options.Create(new JsonStorageOptions
                {
                    StorageRootPath = CreateTempRoot(),
                    AllowMultiInstance = true
                })));

            var root = CreateTempRoot();
            using var mgr1 = new JsonConcurrencyManager(Options.Create(new JsonStorageOptions { StorageRootPath = root }));
            using var mgr2 = new JsonConcurrencyManager(Options.Create(new JsonStorageOptions { StorageRootPath = root }));

            mgr1.EnsureProcessInstanceLock(root);
            Assert.True(mgr1.IsSingleProcessLockHeld);
            Assert.True(File.Exists(Path.Combine(root, "storage.lock")));

            var lockEx = Assert.Throws<JsonConcurrencyException>(() => mgr2.EnsureProcessInstanceLock(root));
            Assert.Equal("JSON_CONCURRENCY_CONFLICT", lockEx.ErrorCode);
        }

        [Fact]
        public async Task BackupAndRestore_CreatesSnapshotAndRestoresPriorStateCleanly()
        {
            var root = CreateTempRoot();
            var keepUnitId = Guid.NewGuid();
            var dropUnitId = Guid.NewGuid();

            await using var sp = BuildIsolatedStorageProvider(root);
            var store = sp.GetRequiredService<IJsonStore>();
            var backupService = sp.GetRequiredService<IJsonBackupService>();
            await store.EnsureInitializedAsync();

            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.OrganizationalUnits.Add(new OrganizationalUnit
                {
                    Id = keepUnitId,
                    Code = "BKP_KEEP_01",
                    NameAr = "وحدة قبل النسخ الاحتياطي",
                    NameEn = "Pre-Backup Unit",
                    UnitType = "Administrative",
                    IsActive = true
                });
                await db.SaveChangesAsync();
            }

            var backupInfo = await backupService.CreateBackupAsync("Engine verification backup");
            Assert.Equal(52, backupInfo.CollectionsCount);
            Assert.True(Directory.Exists(backupInfo.BackupPath));

            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.OrganizationalUnits.Add(new OrganizationalUnit
                {
                    Id = dropUnitId,
                    Code = "BKP_DROP_02",
                    NameAr = "وحدة بعد النسخ الاحتياطي",
                    NameEn = "Post-Backup Unit",
                    UnitType = "Administrative",
                    IsActive = true
                });
                await db.SaveChangesAsync();
            }

            Assert.Contains(store.CommittedState.OrganizationalUnits, u => u.Id == dropUnitId);

            await backupService.RestoreBackupAsync(backupInfo.BackupPath);

            Assert.Contains(store.CommittedState.OrganizationalUnits, u => u.Id == keepUnitId);
            Assert.DoesNotContain(store.CommittedState.OrganizationalUnits, u => u.Id == dropUnitId);
        }

        [Fact]
        public async Task OptimisticConcurrency_VersionMismatch_ThrowsJsonConcurrencyException()
        {
            var root = CreateTempRoot();
            await using var sp = BuildIsolatedStorageProvider(root);
            var concurrency = sp.GetRequiredService<IJsonConcurrencyManager>();

            var ex = Assert.Throws<JsonConcurrencyException>(() =>
                concurrency.ValidateOptimisticVersion(expectedVersion: 1, actualVersion: 2, entityName: "Audit", entityId: Guid.NewGuid()));
            Assert.Equal("JSON_CONCURRENCY_CONFLICT", ex.ErrorCode);
        }

        [Fact]
        public async Task PostgreSqlDumpMigration_RoundTripFromZuIsoDump_ValidatesCountsPrimaryKeysAndIntegrity()
        {
            var root = CreateTempRoot();
            var dumpPath = ResolveDumpPath();

            await using var sp = BuildIsolatedStorageProvider(root);
            var migrator = sp.GetRequiredService<IJsonMigrationService>();
            var store = sp.GetRequiredService<IJsonStore>();

            var report = await migrator.MigrateFromDumpFileAsync(dumpPath, preserveExistingDataIfNonEmpty: false);

            Assert.True(report.Success, string.Join("; ", report.IntegrityErrors));
            Assert.Empty(report.IntegrityErrors);
            Assert.Equal(52, report.TotalTargetCollectionsCount);
            Assert.True(report.TotalSourceRows > 0);
            Assert.True(report.TotalTargetRowsMigrated >= report.TotalSourceRows);
            Assert.True(File.Exists(Path.Combine(root, "migration_verification_report.json")));

            foreach (var table in report.Tables.Where(t => t.PresentInSource))
            {
                Assert.True(table.TargetRowCount >= table.SourceRowCount,
                    $"Table '{table.TableName}' target count {table.TargetRowCount} < source count {table.SourceRowCount}.");
                Assert.True(table.PrimaryKeySetMatched,
                    $"Primary key set mismatch for table '{table.TableName}'.");
            }

            var postCheck = await migrator.ValidateCurrentStorageAsync();
            Assert.True(postCheck.Success, string.Join("; ", postCheck.IntegrityErrors));

            _output.WriteLine(
                $"Dump Migration Validated: sourceTables={report.SourceTablesPresentCount}, totalSourceRows={report.TotalSourceRows}, " +
                $"migratedRows={report.TotalTargetRowsMigrated}, seededCatalogRows={report.TotalSeededCatalogRows}");
        }

        [Fact]
        public async Task LatencyBenchmarks_ReadQueryWriteAndConcurrency_MeetSubSecondTargets()
        {
            var root = CreateTempRoot();

            await using var sp = BuildIsolatedStorageProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using (var seedScope = sp.CreateScope())
            {
                var seedDb = seedScope.ServiceProvider.GetRequiredService<IsoDbContext>();
                NativeJsonBaselineTestFixture.EnsureSeeded(seedDb);
            }

            var hcUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");

            // Warm-up read
            using (var warmScope = sp.CreateScope())
            {
                var warmDb = warmScope.ServiceProvider.GetRequiredService<IsoDbContext>();
                _ = await warmDb.OrganizationalUnits.AsNoTracking().ToListAsync();
            }

            // 1. Single indexed/keyed reads (100 iterations)
            var swRead = Stopwatch.StartNew();
            for (var i = 0; i < 100; i++)
            {
                using var s = sp.CreateScope();
                var db = s.ServiceProvider.GetRequiredService<IsoDbContext>();
                var u = await db.OrganizationalUnits.AsNoTracking().FirstOrDefaultAsync(x => x.Id == hcUnitId);
                Assert.NotNull(u);
            }
            swRead.Stop();

            // 2. Filtered hierarchical & catalog query (50 iterations)
            var swQuery = Stopwatch.StartNew();
            for (var i = 0; i < 50; i++)
            {
                using var s = sp.CreateScope();
                var db = s.ServiceProvider.GetRequiredService<IsoDbContext>();
                var questions = await db.InstitutionalChecklistQuestions
                    .AsNoTracking()
                    .OrderBy(q => q.SequenceGlobal)
                    .ToListAsync();
                Assert.True(questions.Count >= 31);
            }
            swQuery.Stop();

            // 3. Atomic write transaction (10 sequential saves)
            var swWrite = Stopwatch.StartNew();
            for (var i = 0; i < 10; i++)
            {
                using var s = sp.CreateScope();
                var db = s.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.OrganizationalUnits.Add(new OrganizationalUnit
                {
                    Id = Guid.NewGuid(),
                    Code = $"BENCH_U_{i:D2}_{Guid.NewGuid():N}"[..18],
                    NameAr = $"وحدة قياس الأداء {i}",
                    NameEn = $"Benchmark Unit {i}",
                    UnitType = "Administrative",
                    IsActive = true
                });
                await db.SaveChangesAsync();
            }
            swWrite.Stop();

            // 4. 10 simultaneous concurrent read+write operations
            var swConcurrent = Stopwatch.StartNew();
            var tasks = Enumerable.Range(0, 10).Select(async idx =>
            {
                using var s = sp.CreateScope();
                var db = s.ServiceProvider.GetRequiredService<IsoDbContext>();
                var units = await db.OrganizationalUnits.AsNoTracking().CountAsync();
                Assert.True(units > 0);
                db.OrganizationalUnits.Add(new OrganizationalUnit
                {
                    Id = Guid.NewGuid(),
                    Code = $"CONC_U_{idx:D2}_{Guid.NewGuid():N}"[..18],
                    NameAr = $"وحدة تزامن {idx}",
                    NameEn = $"Concurrent Unit {idx}",
                    UnitType = "Administrative",
                    IsActive = true
                });
                await db.SaveChangesAsync();
            });
            await Task.WhenAll(tasks);
            swConcurrent.Stop();

            Assert.True(swRead.ElapsedMilliseconds < 3000, $"100 PK reads took {swRead.ElapsedMilliseconds}ms");
            Assert.True(swQuery.ElapsedMilliseconds < 3000, $"50 filtered queries took {swQuery.ElapsedMilliseconds}ms");
            Assert.True(swWrite.ElapsedMilliseconds < 5000, $"10 atomic writes took {swWrite.ElapsedMilliseconds}ms");
            Assert.True(swConcurrent.ElapsedMilliseconds < 5000, $"10 concurrent RW took {swConcurrent.ElapsedMilliseconds}ms");

            _output.WriteLine(
                $"Benchmarks (ms): 100_PK_Reads={swRead.ElapsedMilliseconds}ms (avg {swRead.ElapsedMilliseconds / 100.0:F2}ms) | " +
                $"50_Catalog_Queries={swQuery.ElapsedMilliseconds}ms (avg {swQuery.ElapsedMilliseconds / 50.0:F2}ms) | " +
                $"10_Atomic_Writes={swWrite.ElapsedMilliseconds}ms (avg {swWrite.ElapsedMilliseconds / 10.0:F2}ms) | " +
                $"10_Concurrent_RW={swConcurrent.ElapsedMilliseconds}ms");
        }

        private static Dictionary<string, byte[]> CaptureAllRootBytes(string root)
        {
            var map = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
            {
                var rel = Path.GetRelativePath(root, file)
                    .Replace(Path.DirectorySeparatorChar, '/')
                    .Replace(Path.AltDirectorySeparatorChar, '/');
                map[rel] = File.ReadAllBytes(file);
            }
            return map;
        }

        [Fact]
        public async Task CleanVerifiedReopen_PerformsZeroPersistentWrites_IncludingManifestAndIndexes()
        {
            var root = CreateTempRoot();
            using (var sp1 = BuildIsolatedStorageProvider(root))
            {
                await sp1.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            }

            // Allow clock tick to ensure any timestamp rewrite would produce different bytes
            await Task.Delay(25);
            var beforeBytes = CaptureAllRootBytes(root);
            Assert.True(beforeBytes.ContainsKey("manifest.json"));
            Assert.True(beforeBytes.ContainsKey("indexes/users_by_identifier.json"));
            Assert.True(beforeBytes.ContainsKey("indexes/active_hc_rep.json"));
            Assert.True(beforeBytes.ContainsKey("indexes/audits_by_unit_status.json"));

            using (var sp2 = BuildIsolatedStorageProvider(root))
            {
                var store2 = sp2.GetRequiredService<IJsonStore>();
                await store2.EnsureInitializedAsync();
                Assert.Equal("Verified", store2.Manifest.IntegrityVerificationStatus);
            }

            var afterBytes = CaptureAllRootBytes(root);
            Assert.Equal(beforeBytes.Keys, afterBytes.Keys);
            foreach (var kv in beforeBytes)
            {
                Assert.Equal(kv.Value, afterBytes[kv.Key]);
            }
        }

        [Fact]
        public async Task StaleManifestOrMissingCollection_TriggersRepairAndPublishesVerifiedManifestAndIndexes()
        {
            var root = CreateTempRoot();
            DateTime? originalVerifiedAt;
            using (var sp1 = BuildIsolatedStorageProvider(root))
            {
                var store1 = sp1.GetRequiredService<IJsonStore>();
                await store1.EnsureInitializedAsync();
                originalVerifiedAt = store1.Manifest.LastIntegrityVerifiedAtUtc;
            }

            // Simulate stale manifest inventory & non-Verified status + missing index file
            var manifestPath = Path.Combine(root, "manifest.json");
            var manifest = JsonEntitySerializer.Deserialize<JsonStorageManifest>(await File.ReadAllTextAsync(manifestPath), manifestPath);
            manifest.IntegrityVerificationStatus = "Pending";
            manifest.CollectionInventory[JsonCollectionNames.Audits].Sha256 = new string('0', 64);
            await File.WriteAllBytesAsync(manifestPath, JsonEntitySerializer.SerializeObjectBytes(manifest));
            File.Delete(Path.Combine(root, "indexes", "audits_by_unit_status.json"));

            await Task.Delay(25);
            using (var sp2 = BuildIsolatedStorageProvider(root))
            {
                var store2 = sp2.GetRequiredService<IJsonStore>();
                await store2.EnsureInitializedAsync();
                Assert.Equal("Verified", store2.Manifest.IntegrityVerificationStatus);
                Assert.True(store2.Manifest.LastIntegrityVerifiedAtUtc > originalVerifiedAt);
                Assert.NotEqual(new string('0', 64), store2.Manifest.CollectionInventory[JsonCollectionNames.Audits].Sha256);
                Assert.True(File.Exists(Path.Combine(root, "indexes", "audits_by_unit_status.json")));
            }
        }

        [Theory]
        [InlineData("unknown_collection_one")]
        [InlineData("unknown_alpha,unknown_beta")]
        public async Task UnknownManifestInventoryKeys_FailClosed_AndPreserveManifestAndIndexBytes(string unknownKeysCsv)
        {
            var unknownKeys = unknownKeysCsv.Split(',');
            var root = CreateTempRoot();
            using (var sp1 = BuildIsolatedStorageProvider(root))
            {
                await sp1.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            }

            var manifestPath = Path.Combine(root, "manifest.json");
            var manifest = JsonEntitySerializer.Deserialize<JsonStorageManifest>(await File.ReadAllTextAsync(manifestPath), manifestPath);
            foreach (var key in unknownKeys)
            {
                manifest.CollectionInventory[key] = new CollectionManifestEntry
                {
                    CollectionName = key,
                    FileName = $"{key}.json",
                    SchemaVersion = JsonStorageOptions.DefaultSchemaVersion,
                    RecordCount = 0,
                    Sha256 = new string('f', 64)
                };
            }
            await File.WriteAllBytesAsync(manifestPath, JsonEntitySerializer.SerializeObjectBytes(manifest));

            var beforeBytes = CaptureAllRootBytes(root);

            using (var sp2 = BuildIsolatedStorageProvider(root))
            {
                var store2 = sp2.GetRequiredService<IJsonStore>();
                var ex = await Assert.ThrowsAsync<JsonStartupIntegrityException>(() => store2.EnsureInitializedAsync());
                foreach (var key in unknownKeys)
                {
                    Assert.Contains(key, ex.Message);
                }
            }

            // Reopening again must still fail closed with zero writes (no repeated publication)
            using (var sp3 = BuildIsolatedStorageProvider(root))
            {
                var store3 = sp3.GetRequiredService<IJsonStore>();
                await Assert.ThrowsAsync<JsonStartupIntegrityException>(() => store3.EnsureInitializedAsync());
            }

            var afterBytes = CaptureAllRootBytes(root);
            Assert.Equal(beforeBytes.Keys, afterBytes.Keys);
            foreach (var kv in beforeBytes)
            {
                Assert.Equal(kv.Value, afterBytes[kv.Key]);
            }
        }
    }
}
