using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;

namespace ZU.IsoSystem.Api.Tests
{
    public class Stage1AuditChecklistBindingTests : IDisposable
    {
        private readonly List<string> _tempRoots = new();

        private string CreateTempRoot()
        {
            var path = Path.Combine(Path.GetTempPath(), $"zu-iso-stage1-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(path);
            _tempRoots.Add(path);
            return path;
        }

        private static ServiceProvider BuildIsolatedStorageProvider(
            string rootPath,
            bool autoSeedCatalog = true)
        {
            var services = new ServiceCollection();
            services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
            services.Configure<JsonStorageOptions>(opts =>
            {
                opts.StorageRootPath = rootPath;
                opts.AllowMultiInstance = false;
                opts.AutoSeedInstitutionalCatalog = autoSeedCatalog;
                opts.AutoSeedTrustedScannerIdentities = false;
                opts.SchemaVersion = JsonStorageOptions.DefaultSchemaVersion;
                opts.FormatVersion = JsonStorageOptions.DefaultFormatVersion;
            });

            services.AddSingleton<IJsonConcurrencyManager, JsonConcurrencyManager>();
            services.AddSingleton<IJsonIntegrityValidator, JsonIntegrityValidator>();
            services.AddSingleton<IJsonRecoveryService, JsonRecoveryService>();
            services.AddSingleton<IJsonStore, FileSystemJsonStore>();
            services.AddSingleton<IJsonTransactionManager, JsonTransactionManager>();
            services.AddSingleton<IJsonBackupService, JsonBackupService>();

            services.AddScoped<JsonIsoDbContext>();
            services.AddScoped<IsoDbContext>(sp => sp.GetRequiredService<JsonIsoDbContext>());

            return services.BuildServiceProvider();
        }

        private static async Task<(Guid QmUserId, Guid HealthCenterUnitId, Guid IsoStandardId)> SeedMinimumAuditPrerequisitesAsync(
            IsoDbContext db)
        {
            var qmUser = new User
            {
                Id = Guid.NewGuid(),
                Username = "qm.stage1",
                PasswordHash = "hash",
                FullNameAr = "مدير الجودة",
                FullNameEn = "Stage 1 QM",
                Email = "qm.stage1@zu.edu.jo",
                IsActive = true
            };
            var unit = new OrganizationalUnit
            {
                Id = Guid.NewGuid(),
                Code = "HEALTH_CENTER",
                NameAr = "المركز الصحي",
                NameEn = "Health Center",
                UnitType = "Unit",
                IsActive = true
            };
            var standard = new IsoStandard
            {
                Id = Guid.NewGuid(),
                Code = "ISO_21001_2025",
                TitleAr = "آيزو 21001:2025",
                TitleEn = "ISO 21001:2025",
                VersionYear = 2025,
                IsActive = true
            };

            db.Users.Add(qmUser);
            db.UserRoleAssignments.Add(new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = qmUser.Id,
                RoleName = "ROLE_QUALITY_MANAGER"
            });
            db.OrganizationalUnits.Add(unit);
            db.IsoStandards.Add(standard);
            await db.SaveChangesAsync();

            return (qmUser.Id, unit.Id, standard.Id);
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
        public async Task Test1_LegacyV1JsonWithoutInstitutionalChecklistId_LoadsAndFixesUpCleanly()
        {
            var root = CreateTempRoot();
            Guid legacyAuditId;
            Guid unitId;
            Guid stdId;

            using (var sp1 = BuildIsolatedStorageProvider(root, autoSeedCatalog: true))
            {
                var store = sp1.GetRequiredService<IJsonStore>();
                await store.EnsureInitializedAsync();

                using var scope = sp1.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var (qmId, hcId, isoId) = await SeedMinimumAuditPrerequisitesAsync(db);
                unitId = hcId;
                stdId = isoId;
                legacyAuditId = Guid.NewGuid();

                db.Audits.Add(new Audit
                {
                    Id = legacyAuditId,
                    OrganizationalUnitId = unitId,
                    IsoStandardId = stdId,
                    CurrentStatus = "Draft",
                    StartDate = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
                    EndDate = new DateTime(2026, 3, 10, 0, 0, 0, DateTimeKind.Utc),
                    CreatedAtUtc = new DateTime(2026, 2, 20, 0, 0, 0, DateTimeKind.Utc)
                });
                db.WorkflowTransitions.Add(new WorkflowTransition
                {
                    Id = Guid.NewGuid(),
                    AuditId = legacyAuditId,
                    FromStatus = "None",
                    ToStatus = "Draft",
                    TriggeredByUserId = qmId,
                    IdempotencyKey = $"LEGACY_{legacyAuditId:N}"
                });
                await db.SaveChangesAsync();
            }

            // Strip "institutionalChecklistId" from audits.json to simulate pre-Stage-1 V1 JSON on disk
            var auditsPath = Path.Combine(root, "state", "audits.json");
            var envelopeDoc = JsonDocument.Parse(await File.ReadAllTextAsync(auditsPath));
            var legacyRecords = envelopeDoc.RootElement.GetProperty("records")
                .EnumerateArray()
                .Select(el =>
                {
                    var dict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(el.GetRawText())!;
                    dict.Remove("institutionalChecklistId");
                    return dict;
                })
                .ToList();

            var serializedLegacyRecords = JsonSerializer.SerializeToUtf8Bytes(legacyRecords, JsonEntitySerializer.SerializerOptions);
            var rewrittenEnvelope = new
            {
                schemaVersion = "1.0.0",
                collectionName = "audits",
                updatedAtUtc = DateTime.UtcNow,
                recordCount = legacyRecords.Count,
                recordsSha256 = JsonEntitySerializer.ComputeSha256Hex(serializedLegacyRecords),
                records = legacyRecords
            };
            await File.WriteAllTextAsync(auditsPath, JsonSerializer.Serialize(rewrittenEnvelope, JsonEntitySerializer.SerializerOptions));

            // Reload in fresh store instance
            using var sp2 = BuildIsolatedStorageProvider(root, autoSeedCatalog: true);
            var reloadedStore = sp2.GetRequiredService<IJsonStore>();
            await reloadedStore.EnsureInitializedAsync();

            using var scope2 = sp2.CreateScope();
            var db2 = scope2.ServiceProvider.GetRequiredService<IsoDbContext>();
            var loadedAudit = await db2.Audits.FirstOrDefaultAsync(a => a.Id == legacyAuditId);

            Assert.NotNull(loadedAudit);
            Assert.Null(loadedAudit!.InstitutionalChecklistId);
            Assert.Null(loadedAudit.InstitutionalChecklist);
            Assert.Equal("Draft", loadedAudit.CurrentStatus);
            Assert.Equal(unitId, loadedAudit.OrganizationalUnitId);
            Assert.Equal(stdId, loadedAudit.IsoStandardId);
            Assert.NotNull(loadedAudit.OrganizationalUnit);
            Assert.NotNull(loadedAudit.IsoStandard);
            Assert.Single(loadedAudit.Transitions);
        }

        [Fact]
        public async Task Test2_CreateAudit_WithSingleActiveChecklist_BindsChecklistAndResolvesNavigation()
        {
            var root = CreateTempRoot();
            Guid createdAuditId;
            Guid activeChecklistId;

            using (var sp1 = BuildIsolatedStorageProvider(root, autoSeedCatalog: true))
            {
                var store = sp1.GetRequiredService<IJsonStore>();
                await store.EnsureInitializedAsync();

                using var scope = sp1.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var (qmId, hcId, isoId) = await SeedMinimumAuditPrerequisitesAsync(db);
                activeChecklistId = (await db.InstitutionalChecklists.FirstAsync(c => c.IsActive)).Id;

                var auditService = new AuditService(db);
                var dto = await auditService.CreateAuditAsync(new CreateAuditRequest
                {
                    OrganizationalUnitId = hcId,
                    IsoStandardId = isoId,
                    StartDate = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc),
                    EndDate = new DateTime(2026, 4, 5, 0, 0, 0, DateTimeKind.Utc),
                    ScopeDescription = "Stage 1 Active Binding Test"
                }, qmId);

                createdAuditId = dto.Id;
            }

            using var sp2 = BuildIsolatedStorageProvider(root, autoSeedCatalog: true);
            await sp2.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope2 = sp2.CreateScope();
            var db2 = scope2.ServiceProvider.GetRequiredService<IsoDbContext>();

            var reloaded = await db2.Audits.FirstAsync(a => a.Id == createdAuditId);
            Assert.Equal(activeChecklistId, reloaded.InstitutionalChecklistId);
            Assert.NotNull(reloaded.InstitutionalChecklist);
            Assert.Equal(activeChecklistId, reloaded.InstitutionalChecklist!.Id);

            var rawAuditsJson = await File.ReadAllTextAsync(Path.Combine(root, "state", "audits.json"));
            Assert.DoesNotContain("\"domains\"", rawAuditsJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("\"checklistCode\"", rawAuditsJson, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Test3_CreateAudit_WhenNoCatalogueExists_LeavesBindingNullAndCreatesNoSyntheticCatalog()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedStorageProvider(root, autoSeedCatalog: false);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();

            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var (qmId, hcId, isoId) = await SeedMinimumAuditPrerequisitesAsync(db);

            Assert.Empty(db.InstitutionalChecklists);

            var auditService = new AuditService(db);
            var dto = await auditService.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = hcId,
                IsoStandardId = isoId,
                StartDate = new DateTime(2026, 4, 10, 0, 0, 0, DateTimeKind.Utc),
                EndDate = new DateTime(2026, 4, 12, 0, 0, 0, DateTimeKind.Utc)
            }, qmId);

            var persisted = await db.Audits.FirstAsync(a => a.Id == dto.Id);
            Assert.Null(persisted.InstitutionalChecklistId);
            Assert.Null(persisted.InstitutionalChecklist);
            Assert.Empty(db.InstitutionalChecklists);
        }

        [Fact]
        public async Task Test4_CreateAudit_WhenCatalogueExistsButNoneActive_FailsClosedWithoutPartialPersistence()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedStorageProvider(root, autoSeedCatalog: false);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();

            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var (qmId, hcId, isoId) = await SeedMinimumAuditPrerequisitesAsync(db);

            db.InstitutionalChecklists.Add(new InstitutionalChecklist
            {
                Id = Guid.NewGuid(),
                ChecklistCode = "ZU_INACTIVE_BOOK",
                Version = "1.0",
                TitleAr = "قائمة غير نشطة",
                TitleEn = "Inactive Book",
                Status = "Approved",
                IsActive = false
            });
            await db.SaveChangesAsync();

            var auditService = new AuditService(db);
            var ex = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                auditService.CreateAuditAsync(new CreateAuditRequest
                {
                    OrganizationalUnitId = hcId,
                    IsoStandardId = isoId,
                    StartDate = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc),
                    EndDate = new DateTime(2026, 5, 3, 0, 0, 0, DateTimeKind.Utc)
                }, qmId));

            Assert.Equal("NO_ACTIVE_INSTITUTIONAL_CHECKLIST", ex.ErrorCode);
            Assert.Empty(db.Audits);
            Assert.Empty(db.WorkflowTransitions);
        }

        [Fact]
        public async Task Test5_CreateAudit_WhenMultipleActiveChecklistsExist_FailsClosedWithoutPartialPersistence()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedStorageProvider(root, autoSeedCatalog: false);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();

            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var (qmId, hcId, isoId) = await SeedMinimumAuditPrerequisitesAsync(db);

            db.InstitutionalChecklists.Add(new InstitutionalChecklist
            {
                Id = Guid.NewGuid(),
                ChecklistCode = "ZU_BOOK_A",
                Version = "1.0",
                TitleAr = "أ",
                TitleEn = "Book A",
                Status = "Approved",
                IsActive = true
            });
            await db.SaveChangesAsync();

            // Inject second active checklist into WorkingState to test AuditService's defense-in-depth guard
            // even though Stage 2 JsonIntegrityValidator blocks committing two active checklists via SaveChangesAsync.
            var store = sp.GetRequiredService<IJsonStore>();
            store.WorkingState.InstitutionalChecklists.Add(new InstitutionalChecklist
            {
                Id = Guid.NewGuid(),
                ChecklistCode = "ZU_BOOK_B",
                Version = "2.0",
                TitleAr = "ب",
                TitleEn = "Book B",
                Status = "Approved",
                IsActive = true
            });

            var auditService = new AuditService(db);
            var ex = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                auditService.CreateAuditAsync(new CreateAuditRequest
                {
                    OrganizationalUnitId = hcId,
                    IsoStandardId = isoId,
                    StartDate = new DateTime(2026, 5, 10, 0, 0, 0, DateTimeKind.Utc),
                    EndDate = new DateTime(2026, 5, 12, 0, 0, 0, DateTimeKind.Utc)
                }, qmId));

            Assert.Equal("MULTIPLE_ACTIVE_CHECKLISTS", ex.ErrorCode);
            Assert.Empty(db.Audits);
            Assert.Empty(db.WorkflowTransitions);
        }

        [Fact]
        public async Task Test6_CreateAudit_IdempotentReplay_PreservesOriginalBindingAfterActiveCatalogueChanges()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedStorageProvider(root, autoSeedCatalog: true);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();

            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var (qmId, hcId, isoId) = await SeedMinimumAuditPrerequisitesAsync(db);

            var v1 = await db.InstitutionalChecklists.FirstAsync(c => c.IsActive);
            var auditService = new AuditService(db);
            var request = new CreateAuditRequest
            {
                OrganizationalUnitId = hcId,
                IsoStandardId = isoId,
                StartDate = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
                EndDate = new DateTime(2026, 6, 4, 0, 0, 0, DateTimeKind.Utc),
                ScopeDescription = "Idempotent Binding Test",
                IdempotencyKey = "STAGE1-IDEMP-KEY-001"
            };

            var first = await auditService.CreateAuditAsync(request, qmId);
            Assert.False((first as IdempotentAuditItemDto)?.IsReplay ?? false);

            // Switch active catalogue to v2.0 in isolated store
            v1.IsActive = false;
            var v2 = new InstitutionalChecklist
            {
                Id = Guid.NewGuid(),
                ChecklistCode = v1.ChecklistCode,
                Version = "2.0",
                TitleAr = "الإصدار الثاني",
                TitleEn = "Version 2.0",
                Status = "Approved",
                IsActive = true
            };
            db.InstitutionalChecklists.Add(v2);
            await db.SaveChangesAsync();

            // Replay identical request
            var replay = await auditService.CreateAuditAsync(request, qmId);
            var replayDto = Assert.IsType<IdempotentAuditItemDto>(replay);
            Assert.True(replayDto.IsReplay);
            Assert.Equal(first.Id, replayDto.Id);

            Assert.Single(db.Audits);
            Assert.Single(db.WorkflowTransitions);
            var persisted = await db.Audits.FirstAsync();
            Assert.Equal(v1.Id, persisted.InstitutionalChecklistId);
        }

        [Fact]
        public async Task Test7_SerializationAndReload_PersistsFkStripsNavigationAndRetainsSchemaVersion1_0_0()
        {
            var root = CreateTempRoot();
            Guid auditId;
            Guid checklistId;

            using (var sp1 = BuildIsolatedStorageProvider(root, autoSeedCatalog: true))
            {
                await sp1.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp1.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var (qmId, hcId, isoId) = await SeedMinimumAuditPrerequisitesAsync(db);
                checklistId = (await db.InstitutionalChecklists.FirstAsync(c => c.IsActive)).Id;

                var auditService = new AuditService(db);
                var dto = await auditService.CreateAuditAsync(new CreateAuditRequest
                {
                    OrganizationalUnitId = hcId,
                    IsoStandardId = isoId,
                    StartDate = new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc),
                    EndDate = new DateTime(2026, 7, 5, 0, 0, 0, DateTimeKind.Utc)
                }, qmId);
                auditId = dto.Id;
            }

            var rawAuditsJson = await File.ReadAllTextAsync(Path.Combine(root, "state", "audits.json"));
            using (var doc = JsonDocument.Parse(rawAuditsJson))
            {
                Assert.Equal("1.0.0", doc.RootElement.GetProperty("schemaVersion").GetString());
                var record = doc.RootElement.GetProperty("records").EnumerateArray().Single();
                Assert.Equal(checklistId, record.GetProperty("institutionalChecklistId").GetGuid());
                Assert.False(record.TryGetProperty("institutionalChecklist", out _));
            }

            using var sp2 = BuildIsolatedStorageProvider(root, autoSeedCatalog: true);
            await sp2.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope2 = sp2.CreateScope();
            var db2 = scope2.ServiceProvider.GetRequiredService<IsoDbContext>();
            var reloaded = await db2.Audits.FirstAsync(a => a.Id == auditId);

            Assert.Equal(checklistId, reloaded.InstitutionalChecklistId);
            Assert.NotNull(reloaded.InstitutionalChecklist);
            Assert.Equal(checklistId, reloaded.InstitutionalChecklist!.Id);
        }
    }
}
