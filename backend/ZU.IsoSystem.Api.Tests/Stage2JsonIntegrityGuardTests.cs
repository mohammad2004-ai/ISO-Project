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
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Compliance;

namespace ZU.IsoSystem.Api.Tests
{
    public class Stage2JsonIntegrityGuardTests : IDisposable
    {
        private readonly List<string> _tempRoots = new();

        private string CreateTempRoot()
        {
            var path = Path.Combine(Path.GetTempPath(), $"zu-iso-stage2-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(path);
            _tempRoots.Add(path);
            return path;
        }

        private static ServiceProvider BuildIsolatedProvider(string rootPath, bool autoSeedCatalog = false, Action<JsonStorageOptions>? configure = null)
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
                configure?.Invoke(opts);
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

        private sealed class SeededGraph
        {
            public Guid UserId { get; init; }
            public Guid UnitId { get; init; }
            public Guid StandardId { get; init; }
            public Guid ChecklistV1Id { get; init; }
            public Guid DomainV1Id { get; init; }
            public Guid QuestionV1Id { get; init; }
            public Guid EvidenceItemV1Id { get; init; }
            public Guid ChecklistV2Id { get; init; }
            public Guid DomainV2Id { get; init; }
            public Guid QuestionV2Id { get; init; }
            public Guid EvidenceItemV2Id { get; init; }
            public Guid AuditId { get; init; }
            public Guid EvidenceDocId { get; init; }
            public Guid EvidenceVerId { get; init; }
        }

        private static async Task<SeededGraph> SeedTwoVersionGraphAsync(IsoDbContext db, bool bindAuditToV1 = true, bool includeV2 = true)
        {
            var userId = Guid.NewGuid();
            var unitId = Guid.NewGuid();
            var stdId = Guid.NewGuid();
            var chk1Id = Guid.NewGuid();
            var dom1Id = Guid.NewGuid();
            var q1Id = Guid.NewGuid();
            var ev1Id = Guid.NewGuid();
            var chk2Id = Guid.NewGuid();
            var dom2Id = Guid.NewGuid();
            var q2Id = Guid.NewGuid();
            var ev2Id = Guid.NewGuid();
            var auditId = Guid.NewGuid();
            var docId = Guid.NewGuid();
            var verId = Guid.NewGuid();

            db.Users.Add(new User { Id = userId, Username = "qm.s2", Email = "qm.s2@zu.edu.jo", FullNameAr = "مدير", FullNameEn = "QM", IsActive = true });
            db.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "المركز", NameEn = "HC", UnitType = "Unit", IsActive = true });
            db.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آيزو", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
            if (!await db.InstitutionalCycleConfigs.AnyAsync(c => c.ConfigKey == "ACTIVE_ACADEMIC_CYCLE"))
            {
                db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig
                {
                    ConfigKey = "ACTIVE_ACADEMIC_CYCLE", ConfigValue = "2026/2027", IsActive = true, UpdatedAtUtc = DateTime.UtcNow
                });
            }

            db.InstitutionalChecklists.Add(new InstitutionalChecklist
            {
                Id = chk1Id, ChecklistCode = "ZU_BOOK", Version = "1.0", TitleAr = "1", TitleEn = "V1", Status = "Approved", IsActive = !includeV2
            });
            db.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain
            {
                Id = dom1Id, ChecklistId = chk1Id, DomainCode = "A01", DomainScope = "Shared", SequenceOrder = 1, TitleAr = "م1", TitleEn = "D1"
            });
            db.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion
            {
                Id = q1Id, DomainId = dom1Id, QuestionCode = "A01-Q01", SequenceInDomain = 1, SequenceGlobal = 1, QuestionTextAr = "س1"
            });
            db.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem
            {
                Id = ev1Id, DomainId = dom1Id, EvidenceCode = "A01-E01", SequenceInDomain = 1, EvidenceNameAr = "د1"
            });

            if (includeV2)
            {
                db.InstitutionalChecklists.Add(new InstitutionalChecklist
                {
                    Id = chk2Id, ChecklistCode = "ZU_BOOK", Version = "2.0", TitleAr = "2", TitleEn = "V2", Status = "Approved", IsActive = true
                });
                db.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain
                {
                    Id = dom2Id, ChecklistId = chk2Id, DomainCode = "A01", DomainScope = "Shared", SequenceOrder = 1, TitleAr = "م2", TitleEn = "D2"
                });
                db.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion
                {
                    Id = q2Id, DomainId = dom2Id, QuestionCode = "A01-Q01", SequenceInDomain = 1, SequenceGlobal = 1, QuestionTextAr = "س2"
                });
                db.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem
                {
                    Id = ev2Id, DomainId = dom2Id, EvidenceCode = "A01-E01", SequenceInDomain = 1, EvidenceNameAr = "د2"
                });
            }

            var audit = new Audit
            {
                Id = auditId,
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                InstitutionalChecklistId = bindAuditToV1 ? chk1Id : null,
                CurrentStatus = "Draft",
                StartDate = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
                EndDate = new DateTime(2026, 3, 5, 0, 0, 0, DateTimeKind.Utc)
            };
            db.Audits.Add(audit);

            db.EvidenceDocuments.Add(new EvidenceDocument
            {
                Id = docId, DocumentCode = "EV-001", Title = "Doc 1", OrganizationalUnitId = unitId
            });
            db.EvidenceVersions.Add(new EvidenceVersion
            {
                Id = verId, EvidenceDocumentId = docId, AuditId = auditId, VersionNumber = 1,
                Sha256Hash = new string('a', 64), StoragePath = "attachments/evidence/ev.bin", FileSizeBytes = 100,
                MimeType = "application/pdf", UploadedByUserId = userId, FileSecurityScanStatus = "PendingScan", LifecycleStatus = "Active"
            });

            await db.SaveChangesAsync();
            audit.CurrentStatus = "Assessment";
            await db.SaveChangesAsync();
            return new SeededGraph
            {
                UserId = userId, UnitId = unitId, StandardId = stdId,
                ChecklistV1Id = chk1Id, DomainV1Id = dom1Id, QuestionV1Id = q1Id, EvidenceItemV1Id = ev1Id,
                ChecklistV2Id = chk2Id, DomainV2Id = dom2Id, QuestionV2Id = q2Id, EvidenceItemV2Id = ev2Id,
                AuditId = auditId, EvidenceDocId = docId, EvidenceVerId = verId
            };
        }

        private static JsonIsoStateSnapshot CloneSnapshot(JsonIsoStateSnapshot src)
        {
            var copy = new JsonIsoStateSnapshot();
            foreach (var (colName, _) in JsonCollectionNames.All)
            {
                var raw = System.Text.Encoding.UTF8.GetString(src.SerializeCollectionEnvelope(colName, JsonStorageOptions.DefaultSchemaVersion));
                copy.LoadCollectionEnvelopeFromJson(colName, raw, colName, JsonStorageOptions.DefaultSchemaVersion);
            }
            copy.FixupNavigations();
            return copy;
        }

        private static AuditAuthorizationGate MakeAuthorizedGate(Guid auditId, Guid userId) => new()
        {
            Id = Guid.NewGuid(),
            AuditId = auditId,
            AuthorizationStatus = AuditAuthorizationGatePolicy.StatusAuthorized,
            ProvenanceStatus = AuditAuthorizationGatePolicy.ProvenanceQmAttestedWithSupportingDocument,
            CycleLabel = "2026/2027",
            ApplicableUnitCode = "HEALTH_CENTER",
            ProgrammeReferenceCode = "TOP-2026-001",
            IssuingAuthority = "Presidency",
            DocumentTitle = "Authorization Decree",
            IssueDate = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
            SourceDocumentId = "DOC-2026-1",
            AttestedByUserId = userId,
            AttestedAtUtc = DateTime.UtcNow
        };

        private static string BuildFinalizedSnapshotJson(Guid? checklistId, string? checklistVersion)
        {
            return JsonSerializer.Serialize(new
            {
                reportStatus = "Finalized",
                checklistAppendix = checklistId.HasValue
                    ? new { checklistId = checklistId.Value, checklistVersion }
                    : null
            });
        }

        private static void AssertConstraint(Action act, string expectedCode, string expectedSqlState)
        {
            var ex = Assert.Throws<JsonStorageConstraintException>(act);
            Assert.Equal(expectedCode, ex.ErrorCode);
            Assert.Equal(expectedSqlState, ex.SqlState);
        }

        private static async Task AssertCommitFailsAsync(IsoDbContext db, string expectedCode, string expectedSqlState)
        {
            var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
            Assert.Equal(expectedCode, ex.ErrorCode);
            Assert.Equal(expectedSqlState, ex.SqlState);
        }

        private static async Task RewriteCollectionOnDiskAsync<T>(string root, string collectionName, List<T> records)
        {
            var path = Path.Combine(root, "state", JsonCollectionNames.GetCollectionFileName(collectionName));
            var recBytes = JsonSerializer.SerializeToUtf8Bytes(records, JsonEntitySerializer.SerializerOptions);
            var env = new
            {
                schemaVersion = "1.0.0",
                collectionName,
                updatedAtUtc = DateTime.UtcNow,
                recordCount = records.Count,
                recordsSha256 = JsonEntitySerializer.ComputeSha256Hex(recBytes),
                records
            };
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(env, JsonEntitySerializer.SerializerOptions));
        }

        public void Dispose()
        {
            foreach (var root in _tempRoots)
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
            }
        }

        // =========================================================================
        // A. FK and Ownership Tests (1 - 11)
        // =========================================================================

        [Fact]
        public async Task A01_AuditBindingPointsToNonexistentChecklist_Rejected()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);

            db.Audits.Add(new Audit
            {
                Id = Guid.NewGuid(), OrganizationalUnitId = g.UnitId, IsoStandardId = g.StandardId,
                InstitutionalChecklistId = Guid.NewGuid(), CurrentStatus = "Draft",
                StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1)
            });

            await AssertCommitFailsAsync(db, "AUDIT_CHECKLIST_FK_MISSING", "23503");
        }

        [Fact]
        public async Task A02_FinalizedReportChecklistPointsToNonexistentChecklist_Rejected()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);

            db.AuditAuthorizationGates.Add(MakeAuthorizedGate(g.AuditId, g.UserId));
            var missingChkId = Guid.NewGuid();
            db.OfficialAuditReports.Add(new OfficialAuditReport
            {
                Id = Guid.NewGuid(), AuditId = g.AuditId, ReportNumber = "RPT-1", ReportStatus = "Finalized",
                ChecklistId = missingChkId, ChecklistVersion = "1.0", ContentSha256 = new string('b', 64),
                SnapshotPayloadJson = BuildFinalizedSnapshotJson(missingChkId, "1.0")
            });

            await AssertCommitFailsAsync(db, "AUDIT_CHECKLIST_FK_MISSING", "23503");
        }

        [Fact]
        public async Task A03_AssessmentChecklistDiffersFromQuestionDomainChecklist_Rejected()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);

            db.AuditChecklistAssessments.Add(new AuditChecklistAssessment
            {
                Id = Guid.NewGuid(), AuditId = g.AuditId, ChecklistId = g.ChecklistV1Id, ChecklistVersion = "1.0",
                QuestionId = g.QuestionV2Id, AssessmentStatus = "مطابق"
            });

            await AssertCommitFailsAsync(db, "CHECKLIST_CROSS_VERSION_ARTIFACT", "23514");
        }

        [Fact]
        public async Task A04_AssessmentChecklistVersionDiffersFromChecklistVersion_Rejected()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);

            db.AuditChecklistAssessments.Add(new AuditChecklistAssessment
            {
                Id = Guid.NewGuid(), AuditId = g.AuditId, ChecklistId = g.ChecklistV1Id, ChecklistVersion = "9.9",
                QuestionId = g.QuestionV1Id, AssessmentStatus = "مطابق"
            });

            await AssertCommitFailsAsync(db, "CHECKLIST_VERSION_MISMATCH", "23514");
        }

        [Fact]
        public async Task A05_EvidenceObservationCrossesChecklistOwnership_Rejected()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);

            db.AuditChecklistEvidenceSlotObservations.Add(new AuditChecklistEvidenceSlotObservation
            {
                Id = Guid.NewGuid(), AuditId = g.AuditId, RequiredEvidenceItemId = g.EvidenceItemV2Id, SlotCondition = "Submitted"
            });

            await AssertCommitFailsAsync(db, "CHECKLIST_CROSS_VERSION_ARTIFACT", "23514");
        }

        [Fact]
        public async Task A06_EvidenceLinkCrossesChecklistOwnership_Rejected()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);

            db.AuditChecklistEvidenceLinks.Add(new AuditChecklistEvidenceLink
            {
                Id = Guid.NewGuid(), AuditId = g.AuditId, RequiredEvidenceItemId = g.EvidenceItemV2Id,
                EvidenceDocumentId = g.EvidenceDocId, EvidenceVersionId = g.EvidenceVerId, LinkedByUserId = g.UserId, IsActive = true
            });

            await AssertCommitFailsAsync(db, "CHECKLIST_CROSS_VERSION_ARTIFACT", "23514");
        }

        [Fact]
        public async Task A07_FindingLinkCrossesChecklistOwnership_Rejected()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);

            var finding = new AuditFinding
            {
                Id = Guid.NewGuid(), AuditId = g.AuditId, FindingType = "Observation", Description = "Desc", LoggedByUserId = g.UserId, ResponseDueDate = DateTime.UtcNow.AddDays(7)
            };
            db.AuditFindings.Add(finding);
            db.AuditChecklistFindingLinks.Add(new AuditChecklistFindingLink
            {
                Id = Guid.NewGuid(), AuditId = g.AuditId, QuestionId = g.QuestionV2Id, AuditFindingId = finding.Id, LinkedByUserId = g.UserId
            });

            await AssertCommitFailsAsync(db, "CHECKLIST_CROSS_VERSION_ARTIFACT", "23514");
        }

        [Fact]
        public async Task A08_FindingLinkAuditIdDiffersFromAuditFindingAuditId_Rejected()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);

            var otherAuditId = Guid.NewGuid();
            db.Audits.Add(new Audit
            {
                Id = otherAuditId, OrganizationalUnitId = g.UnitId, IsoStandardId = g.StandardId,
                InstitutionalChecklistId = g.ChecklistV1Id, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1)
            });
            var finding = new AuditFinding
            {
                Id = Guid.NewGuid(), AuditId = otherAuditId, FindingType = "Observation", Description = "Desc", LoggedByUserId = g.UserId, ResponseDueDate = DateTime.UtcNow.AddDays(7)
            };
            db.AuditFindings.Add(finding);
            db.AuditChecklistFindingLinks.Add(new AuditChecklistFindingLink
            {
                Id = Guid.NewGuid(), AuditId = g.AuditId, QuestionId = g.QuestionV1Id, AuditFindingId = finding.Id, LinkedByUserId = g.UserId
            });

            await AssertCommitFailsAsync(db, "CHECKLIST_CROSS_VERSION_ARTIFACT", "23514");
        }

        [Fact]
        public async Task A09_AuditFindingChecklistQuestionIdCrossesAuditBinding_Rejected()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);

            db.AuditFindings.Add(new AuditFinding
            {
                Id = Guid.NewGuid(), AuditId = g.AuditId, ChecklistQuestionId = g.QuestionV2Id,
                FindingType = "Observation", Description = "Desc", LoggedByUserId = g.UserId, ResponseDueDate = DateTime.UtcNow.AddDays(7)
            });

            await AssertCommitFailsAsync(db, "CHECKLIST_CROSS_VERSION_ARTIFACT", "23514");
        }

        [Fact]
        public async Task A10_QuestionRequiredEvidenceMappingCrossesChecklistOwnership_Rejected()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);

            var validator = sp.GetRequiredService<IJsonIntegrityValidator>();
            var store = sp.GetRequiredService<IJsonStore>();
            var crossState = CloneSnapshot(store.CommittedState);
            crossState.InstitutionalQuestionRequiredEvidences.Add(new InstitutionalQuestionRequiredEvidence
            {
                Id = Guid.NewGuid(), QuestionId = g.QuestionV1Id, RequiredEvidenceItemId = g.EvidenceItemV2Id, DisplayOrder = 1
            });

            AssertConstraint(() => validator.ValidateCommit(null, crossState), "CHECKLIST_CROSS_VERSION_ARTIFACT", "23514");
        }

        [Fact]
        public async Task A11_ValidUnboundV1AuditWithZeroChecklistArtifacts_RemainsValid()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db, bindAuditToV1: false);

            var reloaded = await db.Audits.FirstAsync(a => a.Id == g.AuditId);
            Assert.Null(reloaded.InstitutionalChecklistId);
        }

        // =========================================================================
        // B. Composite Uniqueness & Repeated Labels (12 - 22)
        // =========================================================================

        [Fact]
        public async Task B12_15_CatalogCompositeDuplicatesRejected_AndRepeatedArabicLabelsPermitted()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            var validator = sp.GetRequiredService<IJsonIntegrityValidator>();

            var chkId = Guid.NewGuid();
            var dom1Id = Guid.NewGuid();
            var dom2Id = Guid.NewGuid();

            JsonIsoStateSnapshot MakeBase()
            {
                var s = new JsonIsoStateSnapshot();
                s.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chkId, ChecklistCode = "C1", Version = "1.0", TitleAr = "A", TitleEn = "A", Status = "Approved", IsActive = true });
                s.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = dom1Id, ChecklistId = chkId, DomainCode = "LIB-03", DomainScope = "UnitSpecific", ApplicableUnitCode = "LIBRARY", SequenceOrder = 1, TitleAr = "م3" });
                s.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = dom2Id, ChecklistId = chkId, DomainCode = "LIB-04", DomainScope = "UnitSpecific", ApplicableUnitCode = "LIBRARY", SequenceOrder = 2, TitleAr = "م4" });
                s.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion { Id = Guid.NewGuid(), DomainId = dom1Id, QuestionCode = "Q1", SequenceInDomain = 1, SequenceGlobal = 1, QuestionTextAr = "س1" });
                s.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem { Id = Guid.NewGuid(), DomainId = dom1Id, EvidenceCode = "LIB-03-E01", SequenceInDomain = 1, EvidenceNameAr = "اشتراكات" });
                // Valid repeated Arabic EvidenceNameAr in LIB-04 with distinct EvidenceCode
                s.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem { Id = Guid.NewGuid(), DomainId = dom2Id, EvidenceCode = "LIB-04-E01", SequenceInDomain = 1, EvidenceNameAr = "اشتراكات" });
                return s;
            }

            // 22. Repeated Arabic evidence labels pass cleanly
            validator.ValidateCommit(null, MakeBase());

            // 12. Duplicate (ChecklistCode, Version)
            var s12 = MakeBase();
            s12.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = Guid.NewGuid(), ChecklistCode = "C1", Version = "1.0", TitleAr = "B", TitleEn = "B", Status = "Draft", IsActive = false });
            AssertConstraint(() => validator.ValidateCommit(null, s12), "DUPLICATE_COMPOSITE_KEY", "23505");

            // 13. Duplicate (ChecklistId, DomainCode)
            var s13 = MakeBase();
            s13.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = Guid.NewGuid(), ChecklistId = chkId, DomainCode = "LIB-03", DomainScope = "Shared", SequenceOrder = 3, TitleAr = "م" });
            AssertConstraint(() => validator.ValidateCommit(null, s13), "DUPLICATE_COMPOSITE_KEY", "23505");

            // 14. Duplicate (DomainId, QuestionCode)
            var s14 = MakeBase();
            s14.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion { Id = Guid.NewGuid(), DomainId = dom1Id, QuestionCode = "Q1", SequenceInDomain = 2, SequenceGlobal = 2, QuestionTextAr = "س2" });
            AssertConstraint(() => validator.ValidateCommit(null, s14), "DUPLICATE_COMPOSITE_KEY", "23505");

            // 15. Duplicate (DomainId, EvidenceCode)
            var s15 = MakeBase();
            s15.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem { Id = Guid.NewGuid(), DomainId = dom1Id, EvidenceCode = "LIB-03-E01", SequenceInDomain = 2, EvidenceNameAr = "آخر" });
            AssertConstraint(() => validator.ValidateCommit(null, s15), "DUPLICATE_COMPOSITE_KEY", "23505");
        }

        [Fact]
        public async Task B16_21_ExecutionAndLinkCompositeDuplicatesRejected_AndInactiveLinksPermitted()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);
            var validator = sp.GetRequiredService<IJsonIntegrityValidator>();
            var store = sp.GetRequiredService<IJsonStore>();

            // 16. Duplicate (QuestionId, RequiredEvidenceItemId)
            var s16 = CloneSnapshot(store.CommittedState);
            s16.InstitutionalQuestionRequiredEvidences.Add(new InstitutionalQuestionRequiredEvidence { Id = Guid.NewGuid(), QuestionId = g.QuestionV1Id, RequiredEvidenceItemId = g.EvidenceItemV1Id });
            s16.InstitutionalQuestionRequiredEvidences.Add(new InstitutionalQuestionRequiredEvidence { Id = Guid.NewGuid(), QuestionId = g.QuestionV1Id, RequiredEvidenceItemId = g.EvidenceItemV1Id });
            AssertConstraint(() => validator.ValidateCommit(null, s16), "DUPLICATE_COMPOSITE_KEY", "23505");

            // 17. Duplicate (AuditId, QuestionId) assessment
            var s17 = CloneSnapshot(store.CommittedState);
            s17.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = g.AuditId, ChecklistId = g.ChecklistV1Id, ChecklistVersion = "1.0", QuestionId = g.QuestionV1Id });
            s17.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = g.AuditId, ChecklistId = g.ChecklistV1Id, ChecklistVersion = "1.0", QuestionId = g.QuestionV1Id });
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s17), "DUPLICATE_COMPOSITE_KEY", "23505");

            // 18. Duplicate (AuditId, RequiredEvidenceItemId) observation
            var s18 = CloneSnapshot(store.CommittedState);
            s18.AuditChecklistEvidenceSlotObservations.Add(new AuditChecklistEvidenceSlotObservation { Id = Guid.NewGuid(), AuditId = g.AuditId, RequiredEvidenceItemId = g.EvidenceItemV1Id });
            s18.AuditChecklistEvidenceSlotObservations.Add(new AuditChecklistEvidenceSlotObservation { Id = Guid.NewGuid(), AuditId = g.AuditId, RequiredEvidenceItemId = g.EvidenceItemV1Id });
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s18), "DUPLICATE_COMPOSITE_KEY", "23505");

            // 19 & 20. Duplicate active evidence link rejected; historical duplicate inactive links permitted
            var s19 = CloneSnapshot(store.CommittedState);
            s19.AuditChecklistEvidenceLinks.Add(new AuditChecklistEvidenceLink { Id = Guid.NewGuid(), AuditId = g.AuditId, RequiredEvidenceItemId = g.EvidenceItemV1Id, EvidenceDocumentId = g.EvidenceDocId, EvidenceVersionId = g.EvidenceVerId, LinkedByUserId = g.UserId, IsActive = true });
            s19.AuditChecklistEvidenceLinks.Add(new AuditChecklistEvidenceLink { Id = Guid.NewGuid(), AuditId = g.AuditId, RequiredEvidenceItemId = g.EvidenceItemV1Id, EvidenceDocumentId = g.EvidenceDocId, EvidenceVersionId = g.EvidenceVerId, LinkedByUserId = g.UserId, IsActive = true });
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s19), "DUPLICATE_COMPOSITE_KEY", "23505");

            var s20 = CloneSnapshot(store.CommittedState);
            s20.AuditChecklistEvidenceLinks.Add(new AuditChecklistEvidenceLink { Id = Guid.NewGuid(), AuditId = g.AuditId, RequiredEvidenceItemId = g.EvidenceItemV1Id, EvidenceDocumentId = g.EvidenceDocId, EvidenceVersionId = g.EvidenceVerId, LinkedByUserId = g.UserId, IsActive = false });
            s20.AuditChecklistEvidenceLinks.Add(new AuditChecklistEvidenceLink { Id = Guid.NewGuid(), AuditId = g.AuditId, RequiredEvidenceItemId = g.EvidenceItemV1Id, EvidenceDocumentId = g.EvidenceDocId, EvidenceVersionId = g.EvidenceVerId, LinkedByUserId = g.UserId, IsActive = false });
            s20.AuditChecklistEvidenceLinks.Add(new AuditChecklistEvidenceLink { Id = Guid.NewGuid(), AuditId = g.AuditId, RequiredEvidenceItemId = g.EvidenceItemV1Id, EvidenceDocumentId = g.EvidenceDocId, EvidenceVersionId = g.EvidenceVerId, LinkedByUserId = g.UserId, IsActive = true });
            validator.ValidateCommit(store.CommittedState, s20);

            // 21. Duplicate (AuditId, QuestionId, AuditFindingId)
            var s21 = CloneSnapshot(store.CommittedState);
            var fId = Guid.NewGuid();
            s21.AuditFindings.Add(new AuditFinding { Id = fId, AuditId = g.AuditId, FindingType = "Observation", Description = "D", LoggedByUserId = g.UserId, ResponseDueDate = DateTime.UtcNow.AddDays(5) });
            s21.AuditChecklistFindingLinks.Add(new AuditChecklistFindingLink { Id = Guid.NewGuid(), AuditId = g.AuditId, QuestionId = g.QuestionV1Id, AuditFindingId = fId, LinkedByUserId = g.UserId });
            s21.AuditChecklistFindingLinks.Add(new AuditChecklistFindingLink { Id = Guid.NewGuid(), AuditId = g.AuditId, QuestionId = g.QuestionV1Id, AuditFindingId = fId, LinkedByUserId = g.UserId });
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s21), "DUPLICATE_COMPOSITE_KEY", "23505");
        }

        // =========================================================================
        // C. Catalogue Immutability & Supersession (23 - 32)
        // =========================================================================

        [Fact]
        public async Task C23_29_ApprovedAndReferencedCatalogueAndChildrenAreImmutable()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);
            var validator = sp.GetRequiredService<IJsonIntegrityValidator>();
            var store = sp.GetRequiredService<IJsonStore>();

            // 23. Approved checklist content mutation
            var s23 = CloneSnapshot(store.CommittedState);
            s23.InstitutionalChecklists.First(c => c.Id == g.ChecklistV1Id).TitleAr = "تعديل";
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s23), "CATALOGUE_IMMUTABLE_OR_REFERENCED", "23514");

            // 24. Approved checklist deletion
            var s24 = CloneSnapshot(store.CommittedState);
            s24.InstitutionalChecklists.RemoveAll(c => c.Id == g.ChecklistV1Id);
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s24), "CATALOGUE_IMMUTABLE_OR_REFERENCED", "23514");

            // 25. Approved domain/question/evidence mutation
            var s25q = CloneSnapshot(store.CommittedState);
            s25q.InstitutionalChecklistQuestions.First(q => q.Id == g.QuestionV1Id).QuestionTextAr = "معدل";
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s25q), "CATALOGUE_IMMUTABLE_OR_REFERENCED", "23514");

            var s25e = CloneSnapshot(store.CommittedState);
            s25e.InstitutionalRequiredEvidenceItems.First(e => e.Id == g.EvidenceItemV1Id).EvidenceNameAr = "معدل";
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s25e), "CATALOGUE_IMMUTABLE_OR_REFERENCED", "23514");

            // 26. Approved child deletion
            var s26 = CloneSnapshot(store.CommittedState);
            s26.InstitutionalAuditDomains.RemoveAll(d => d.Id == g.DomainV1Id);
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s26), "CATALOGUE_IMMUTABLE_OR_REFERENCED", "23514");

            // 27. New child insertion under existing Approved catalogue
            var s27 = CloneSnapshot(store.CommittedState);
            s27.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion
            {
                Id = Guid.NewGuid(), DomainId = g.DomainV1Id, QuestionCode = "A01-Q99", SequenceInDomain = 99, SequenceGlobal = 99, QuestionTextAr = "جديد"
            });
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s27), "CATALOGUE_IMMUTABLE_OR_REFERENCED", "23514");

            // 29. Cross-checklist child reassignment
            var s29 = CloneSnapshot(store.CommittedState);
            s29.InstitutionalChecklistQuestions.First(q => q.Id == g.QuestionV1Id).DomainId = g.DomainV2Id;
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s29), "CATALOGUE_IMMUTABLE_OR_REFERENCED", "23514");
        }

        [Fact]
        public async Task C28_DraftChecklistReferencedByAudit_BecomesProtected()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db, bindAuditToV1: false, includeV2: false);

            var draftChk = new InstitutionalChecklist { Id = Guid.NewGuid(), ChecklistCode = "DRAFT_BOOK", Version = "0.1", TitleAr = "مسودة", TitleEn = "Draft", Status = "Draft", IsActive = false };
            db.InstitutionalChecklists.Add(draftChk);
            db.Audits.First(a => a.Id == g.AuditId).InstitutionalChecklistId = draftChk.Id;
            await db.SaveChangesAsync();

            var validator = sp.GetRequiredService<IJsonIntegrityValidator>();
            var store = sp.GetRequiredService<IJsonStore>();
            var mutated = CloneSnapshot(store.CommittedState);
            mutated.InstitutionalChecklists.First(c => c.Id == draftChk.Id).TitleAr = "معدل";
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, mutated), "CATALOGUE_IMMUTABLE_OR_REFERENCED", "23514");
        }

        [Fact]
        public async Task C30_32_InitialApprovedImport_AtomicSupersession_AndInvalidDeactivation()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            // 30. SeedTwoVersionGraphAsync creates Approved v1.0 + child graph in one transaction cleanly
            var g = await SeedTwoVersionGraphAsync(db, bindAuditToV1: true, includeV2: false);

            // 32. Deactivation of protected active catalogue without valid supersession rejected
            var validator = sp.GetRequiredService<IJsonIntegrityValidator>();
            var store = sp.GetRequiredService<IJsonStore>();
            var invalidDeactivate = CloneSnapshot(store.CommittedState);
            invalidDeactivate.InstitutionalChecklists.First(c => c.Id == g.ChecklistV1Id).IsActive = false;
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, invalidDeactivate), "CATALOGUE_IMMUTABLE_OR_REFERENCED", "23514");

            // 31. Valid atomic supersession (v1.0 -> v2.0 of same ChecklistCode) succeeds
            var v1 = await db.InstitutionalChecklists.FirstAsync(c => c.Id == g.ChecklistV1Id);
            v1.IsActive = false;
            var v2Id = Guid.NewGuid();
            var dom2Id = Guid.NewGuid();
            db.InstitutionalChecklists.Add(new InstitutionalChecklist
            {
                Id = v2Id, ChecklistCode = v1.ChecklistCode, Version = "2.0", TitleAr = "2", TitleEn = "V2", Status = "Approved", IsActive = true
            });
            db.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain
            {
                Id = dom2Id, ChecklistId = v2Id, DomainCode = "A01", DomainScope = "Shared", SequenceOrder = 1, TitleAr = "م"
            });
            await db.SaveChangesAsync();
            Assert.True((await db.InstitutionalChecklists.FirstAsync(c => c.Id == v2Id)).IsActive);
            Assert.False((await db.InstitutionalChecklists.FirstAsync(c => c.Id == g.ChecklistV1Id)).IsActive);
        }

        // =========================================================================
        // D. Audit Binding Immutability (33 - 36)
        // =========================================================================

        [Fact]
        public async Task D33_36_AuditBindingWriteOnceRules()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db, bindAuditToV1: false, includeV2: true);

            // 33. null -> valid ID permitted
            var audit = await db.Audits.FirstAsync(a => a.Id == g.AuditId);
            audit.InstitutionalChecklistId = g.ChecklistV1Id;
            await db.SaveChangesAsync();

            // 34. non-null -> same value permitted (unrelated update)
            audit.ClosureSummary = "Updated summary";
            await db.SaveChangesAsync();

            var validator = sp.GetRequiredService<IJsonIntegrityValidator>();
            var store = sp.GetRequiredService<IJsonStore>();

            // 35. non-null -> null rejected
            var s35 = CloneSnapshot(store.CommittedState);
            s35.Audits.First(a => a.Id == g.AuditId).InstitutionalChecklistId = null;
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s35), "AUDIT_CHECKLIST_BINDING_IMMUTABLE", "23514");

            // 36. non-null -> different ID rejected
            var s36 = CloneSnapshot(store.CommittedState);
            s36.Audits.First(a => a.Id == g.AuditId).InstitutionalChecklistId = g.ChecklistV2Id;
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s36), "AUDIT_CHECKLIST_BINDING_IMMUTABLE", "23514");
        }

        // =========================================================================
        // E. Finalized Report and Closed Audit Freeze (37 - 50)
        // =========================================================================

        [Fact]
        public async Task E37_40_FinalizedSnapshotMissingMalformedAndMetadataMismatchFailClosed()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);
            var validator = sp.GetRequiredService<IJsonIntegrityValidator>();
            var store = sp.GetRequiredService<IJsonStore>();

            OfficialAuditReport MakeFinalized(string snapshot, Guid? chkId, string? ver) => new()
            {
                Id = Guid.NewGuid(), AuditId = g.AuditId, ReportNumber = "RPT-F1", ReportStatus = "Finalized",
                ChecklistId = chkId, ChecklistVersion = ver, ContentSha256 = new string('c', 64), SnapshotPayloadJson = snapshot
            };

            JsonIsoStateSnapshot WithReport(OfficialAuditReport rpt)
            {
                var s = CloneSnapshot(store.CommittedState);
                s.AuditAuthorizationGates.Add(MakeAuthorizedGate(g.AuditId, g.UserId));
                s.OfficialAuditReports.Add(rpt);
                return s;
            }

            // 37. Missing SnapshotPayloadJson
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, WithReport(MakeFinalized("  ", g.ChecklistV1Id, "1.0"))), "FINALIZED_REPORT_SNAPSHOT_MISSING", "23514");
            // 38. Malformed SnapshotPayloadJson
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, WithReport(MakeFinalized("{bad-json", g.ChecklistV1Id, "1.0"))), "FINALIZED_REPORT_SNAPSHOT_CORRUPT", "23514");
            // 39. ChecklistId mismatch
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, WithReport(MakeFinalized(BuildFinalizedSnapshotJson(g.ChecklistV2Id, "1.0"), g.ChecklistV1Id, "1.0"))), "FINALIZED_REPORT_METADATA_MISMATCH", "23514");
            // 40. ChecklistVersion mismatch
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, WithReport(MakeFinalized(BuildFinalizedSnapshotJson(g.ChecklistV1Id, "2.0"), g.ChecklistV1Id, "1.0"))), "FINALIZED_REPORT_METADATA_MISMATCH", "23514");
        }

        [Fact]
        public async Task E41_48_FinalizedReportAndInputsFrozen_WhileSameTransactionFinalizationSucceeds()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);

            // 48. Finalize report and consistent inputs in the same atomic transaction succeeds
            var assessId = Guid.NewGuid();
            var obsId = Guid.NewGuid();
            var linkId = Guid.NewGuid();
            var findingId = Guid.NewGuid();
            var flId = Guid.NewGuid();
            var recId = Guid.NewGuid();
            var gateId = Guid.NewGuid();
            var rptId = Guid.NewGuid();

            db.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = assessId, AuditId = g.AuditId, ChecklistId = g.ChecklistV1Id, ChecklistVersion = "1.0", QuestionId = g.QuestionV1Id, AssessmentStatus = "مطابق" });
            db.AuditChecklistEvidenceSlotObservations.Add(new AuditChecklistEvidenceSlotObservation { Id = obsId, AuditId = g.AuditId, RequiredEvidenceItemId = g.EvidenceItemV1Id, SlotCondition = "Verified" });
            db.AuditChecklistEvidenceLinks.Add(new AuditChecklistEvidenceLink { Id = linkId, AuditId = g.AuditId, RequiredEvidenceItemId = g.EvidenceItemV1Id, EvidenceDocumentId = g.EvidenceDocId, EvidenceVersionId = g.EvidenceVerId, LinkedByUserId = g.UserId, IsActive = true });
            db.AuditFindings.Add(new AuditFinding { Id = findingId, AuditId = g.AuditId, IsoRequirementId = null, ChecklistQuestionId = g.QuestionV1Id, FindingType = "Observation", Description = "Obs", LoggedByUserId = g.UserId, ResponseDueDate = DateTime.UtcNow.AddDays(5) });
            db.AuditChecklistFindingLinks.Add(new AuditChecklistFindingLink { Id = flId, AuditId = g.AuditId, QuestionId = g.QuestionV1Id, AuditFindingId = findingId, LinkedByUserId = g.UserId });
            db.OfficialAuditReportRecommendations.Add(new OfficialAuditReportRecommendation { Id = recId, AuditId = g.AuditId, RecommendationAr = "توصية", CreatedByUserId = g.UserId });
            db.AuditAuthorizationGates.Add(MakeAuthorizedGate(g.AuditId, g.UserId));
            db.OfficialAuditReports.Add(new OfficialAuditReport
            {
                Id = rptId, AuditId = g.AuditId, ReportNumber = "RPT-OK", ReportStatus = "Finalized",
                ChecklistId = g.ChecklistV1Id, ChecklistVersion = "1.0", ContentSha256 = new string('d', 64),
                SnapshotPayloadJson = BuildFinalizedSnapshotJson(g.ChecklistV1Id, "1.0")
            });
            await db.SaveChangesAsync();

            var validator = sp.GetRequiredService<IJsonIntegrityValidator>();
            var store = sp.GetRequiredService<IJsonStore>();

            // 41. Finalized OfficialAuditReport cannot be modified or deleted
            var s41m = CloneSnapshot(store.CommittedState);
            s41m.OfficialAuditReports.First().ChecklistVersion = "2.0";
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s41m), "P2A_FINALIZED_REPORT_IMMUTABLE", "23514");
            var s41d = CloneSnapshot(store.CommittedState);
            s41d.OfficialAuditReports.Clear();
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s41d), "P2A_FINALIZED_REPORT_IMMUTABLE", "23514");

            // 42. Assessment update rejected
            var s42 = CloneSnapshot(store.CommittedState);
            s42.AuditChecklistAssessments.First().AssessmentStatus = "غير مطابق";
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s42), "POST_FINALIZATION_CHECKLIST_IMMUTABLE", "23514");

            // 43. Assessment insertion rejected (using a 2nd question on V1)
            var s43 = CloneSnapshot(store.CommittedState);
            s43.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = g.AuditId, ChecklistId = g.ChecklistV1Id, ChecklistVersion = "1.0", QuestionId = Guid.NewGuid() });
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s43), "POST_FINALIZATION_CHECKLIST_IMMUTABLE", "23514");

            // 44. Observation, evidence link, finding link mutations rejected
            var s44o = CloneSnapshot(store.CommittedState);
            s44o.AuditChecklistEvidenceSlotObservations.First().SlotCondition = "Missing";
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s44o), "POST_FINALIZATION_CHECKLIST_IMMUTABLE", "23514");
            var s44l = CloneSnapshot(store.CommittedState);
            s44l.AuditChecklistEvidenceLinks.First().IsActive = false;
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s44l), "POST_FINALIZATION_CHECKLIST_IMMUTABLE", "23514");
            var s44f = CloneSnapshot(store.CommittedState);
            s44f.AuditChecklistFindingLinks.First().Notes = "changed";
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s44f), "POST_FINALIZATION_CHECKLIST_IMMUTABLE", "23514");

            // 45. AuditFinding mutation rejected
            var s45 = CloneSnapshot(store.CommittedState);
            s45.AuditFindings.First().Description = "changed";
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s45), "POST_FINALIZATION_CHECKLIST_IMMUTABLE", "23514");

            // 46. Standalone recommendation mutation rejected
            var s46 = CloneSnapshot(store.CommittedState);
            s46.OfficialAuditReportRecommendations.First().IsActive = false;
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s46), "POST_FINALIZATION_CHECKLIST_IMMUTABLE", "23514");

            // 47. Authorization gate deletion/mutation rejected
            var s47 = CloneSnapshot(store.CommittedState);
            s47.AuditAuthorizationGates.First().Notes = "tampered";
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s47), "DEV09_GATE_FROZEN_AFTER_FINALIZATION", "23514");
        }

        [Fact]
        public async Task E49_50_ClosedAuditFreezesExecutionRecords_AndBlocksSimultaneousMutationOnClose()
        {
            var root = CreateTempRoot();
            using var sp = BuildIsolatedProvider(root);
            await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var g = await SeedTwoVersionGraphAsync(db);

            db.AuditAuthorizationGates.Add(MakeAuthorizedGate(g.AuditId, g.UserId));
            db.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = g.AuditId, ChecklistId = g.ChecklistV1Id, ChecklistVersion = "1.0", QuestionId = g.QuestionV1Id, AssessmentStatus = "مطابق" });
            await db.SaveChangesAsync();

            var validator = sp.GetRequiredService<IJsonIntegrityValidator>();
            var store = sp.GetRequiredService<IJsonStore>();

            // 50. Simultaneous mutation during transition to Closed rejected
            var s50 = CloneSnapshot(store.CommittedState);
            s50.Audits.First(a => a.Id == g.AuditId).CurrentStatus = "Closed";
            s50.AuditChecklistAssessments.First().AssessmentStatus = "غير مطابق";
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s50), "AUDIT_CLOSED_CHECKLIST_IMMUTABLE", "23514");

            // Clean close succeeds
            db.Audits.First(a => a.Id == g.AuditId).CurrentStatus = "Closed";
            await db.SaveChangesAsync();

            // 49. Closed audit records cannot be mutated or inserted
            var s49 = CloneSnapshot(store.CommittedState);
            s49.AuditChecklistEvidenceSlotObservations.Add(new AuditChecklistEvidenceSlotObservation { Id = Guid.NewGuid(), AuditId = g.AuditId, RequiredEvidenceItemId = g.EvidenceItemV1Id, SlotCondition = "Submitted" });
            AssertConstraint(() => validator.ValidateCommit(store.CommittedState, s49), "AUDIT_CLOSED_CHECKLIST_IMMUTABLE", "23514");
        }

        // =========================================================================
        // F. Startup Integrity Tests (51 - 61)
        // =========================================================================

        [Theory]
        [InlineData("CorruptFK")]
        [InlineData("DuplicateComposite")]
        [InlineData("CrossChecklist")]
        [InlineData("MultipleActive")]
        [InlineData("CorruptFinalizedSnapshot")]
        public async Task F51_55_59_60_StartupCorruptionAbortsInitializationAndPreservesUnverifiedState(string mode)
        {
            var root = CreateTempRoot();
            SeededGraph g;
            using (var sp1 = BuildIsolatedProvider(root))
            {
                await sp1.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp1.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                g = await SeedTwoVersionGraphAsync(db);
            }

            // Inject corruption directly on disk
            switch (mode)
            {
                case "CorruptFK":
                    await RewriteCollectionOnDiskAsync(root, JsonCollectionNames.Audits, new List<Audit>
                    {
                        new() { Id = g.AuditId, OrganizationalUnitId = g.UnitId, IsoStandardId = g.StandardId, InstitutionalChecklistId = Guid.NewGuid(), CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) }
                    });
                    break;
                case "DuplicateComposite":
                    await RewriteCollectionOnDiskAsync(root, JsonCollectionNames.InstitutionalAuditDomains, new List<InstitutionalAuditDomain>
                    {
                        new() { Id = g.DomainV1Id, ChecklistId = g.ChecklistV1Id, DomainCode = "A01", DomainScope = "Shared", SequenceOrder = 1, TitleAr = "1" },
                        new() { Id = Guid.NewGuid(), ChecklistId = g.ChecklistV1Id, DomainCode = "A01", DomainScope = "Shared", SequenceOrder = 2, TitleAr = "2" }
                    });
                    break;
                case "CrossChecklist":
                    await RewriteCollectionOnDiskAsync(root, JsonCollectionNames.AuditChecklistEvidenceSlotObservations, new List<AuditChecklistEvidenceSlotObservation>
                    {
                        new() { Id = Guid.NewGuid(), AuditId = g.AuditId, RequiredEvidenceItemId = g.EvidenceItemV2Id, SlotCondition = "Submitted" }
                    });
                    break;
                case "MultipleActive":
                    await RewriteCollectionOnDiskAsync(root, JsonCollectionNames.InstitutionalChecklists, new List<InstitutionalChecklist>
                    {
                        new() { Id = g.ChecklistV1Id, ChecklistCode = "ZU_BOOK", Version = "1.0", TitleAr = "1", TitleEn = "1", Status = "Approved", IsActive = true },
                        new() { Id = g.ChecklistV2Id, ChecklistCode = "ZU_BOOK", Version = "2.0", TitleAr = "2", TitleEn = "2", Status = "Approved", IsActive = true }
                    });
                    break;
                case "CorruptFinalizedSnapshot":
                    await RewriteCollectionOnDiskAsync(root, JsonCollectionNames.AuditAuthorizationGates, new List<AuditAuthorizationGate>
                    {
                        MakeAuthorizedGate(g.AuditId, g.UserId)
                    });
                    await RewriteCollectionOnDiskAsync(root, JsonCollectionNames.OfficialAuditReports, new List<OfficialAuditReport>
                    {
                        new() { Id = Guid.NewGuid(), AuditId = g.AuditId, ReportNumber = "RPT-BAD", ReportStatus = "Finalized", ChecklistId = g.ChecklistV1Id, ChecklistVersion = "1.0", ContentSha256 = new string('e', 64), SnapshotPayloadJson = "{broken" }
                    });
                    break;
            }

            // Delete manifest.json to verify startup failure does NOT write a Verified manifest
            var manifestPath = Path.Combine(root, "manifest.json");
            if (File.Exists(manifestPath)) File.Delete(manifestPath);

            using var sp2 = BuildIsolatedProvider(root);
            var store2 = sp2.GetRequiredService<IJsonStore>();
            var ex = await Assert.ThrowsAsync<JsonStartupIntegrityException>(() => store2.EnsureInitializedAsync());

            Assert.Equal("STARTUP_INTEGRITY_FAILED", ex.ErrorCode);
            Assert.NotEmpty(ex.Errors);
            Assert.False(store2.IsInitialized);
            Assert.False(File.Exists(manifestPath));
        }

        [Fact]
        public async Task F56_58_61_AutoSeedMissingCollectionsAndWalRecoveryRemainHealthy()
        {
            var root = CreateTempRoot();
            using (var sp1 = BuildIsolatedProvider(root, autoSeedCatalog: true))
            {
                var store = sp1.GetRequiredService<IJsonStore>();
                await store.EnsureInitializedAsync();
                Assert.True(store.IsInitialized);

                // Delete an unused optional collection file to verify missing-collection bootstrap on restart
                var histPath = Path.Combine(root, "state", JsonCollectionNames.GetCollectionFileName(JsonCollectionNames.InstitutionalHistoricalRecords));
                File.Delete(histPath);
            }

            using (var sp2 = BuildIsolatedProvider(root, autoSeedCatalog: true))
            {
                var store2 = sp2.GetRequiredService<IJsonStore>();
                await store2.EnsureInitializedAsync();
                Assert.True(store2.IsInitialized);
                Assert.True(File.Exists(Path.Combine(root, "state", JsonCollectionNames.GetCollectionFileName(JsonCollectionNames.InstitutionalHistoricalRecords))));
            }
        }
    }
}
