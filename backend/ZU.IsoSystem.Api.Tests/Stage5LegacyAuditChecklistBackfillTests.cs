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
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Tests.Infrastructure;

namespace ZU.IsoSystem.Api.Tests
{
    public class Stage5LegacyAuditChecklistBackfillTests : IDisposable
    {
        private readonly List<string> _tempRoots = new();

        private string CreateTempRoot()
        {
            var path = Path.Combine(Path.GetTempPath(), $"zu-iso-stage5-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(path);
            _tempRoots.Add(path);
            return path;
        }

        private static ServiceProvider BuildProvider(string rootPath, Action<JsonStorageOptions>? configure = null)
        {
            var services = new ServiceCollection();
            services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
            services.Configure<JsonStorageOptions>(opts =>
            {
                opts.StorageRootPath = rootPath;
                opts.AllowMultiInstance = false;
                opts.AutoSeedInstitutionalCatalog = false;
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
            services.AddScoped<ILegacyAuditChecklistBackfillService, LegacyAuditChecklistBackfillService>();
            return services.BuildServiceProvider();
        }

        private static LegacyAuditChecklistBackfillService BuildInMemoryBackfillService(IsoDbContext db)
            => new(db, transactionManager: null, jsonStore: null, integrityValidator: null);

        private static InMemoryIsoDbContext CreateEmptyInMemoryDbContext()
        {
            var db = new InMemoryIsoDbContext();
            db.Store.InstitutionalChecklists.Clear();
            db.Store.InstitutionalAuditDomains.Clear();
            db.Store.InstitutionalChecklistQuestions.Clear();
            db.Store.InstitutionalRequiredEvidenceItems.Clear();
            db.Store.InstitutionalQuestionRequiredEvidences.Clear();
            db.Store.InstitutionalHistoricalRecords.Clear();
            return db;
        }

        private static (Guid unitId, Guid stdId, Guid qmId, Guid chkId, Guid domId, Guid qId, Guid evItemId) SeedBaseCatalog(
            IsoDbContext db,
            string checklistCode = "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK",
            string version = "1.0",
            bool includeChecklist = true)
        {
            var unitId = Guid.NewGuid();
            var stdId = Guid.NewGuid();
            var qmId = Guid.NewGuid();
            var chkId = Guid.NewGuid();
            var domId = Guid.NewGuid();
            var qId = Guid.NewGuid();
            var evItemId = Guid.NewGuid();

            db.Users.Add(new User
            {
                Id = qmId,
                Username = $"qm_{qmId:N}".Substring(0, 16),
                Email = $"qm_{qmId:N}@zu.edu.jo",
                FullNameAr = "مدير الجودة",
                FullNameEn = "Quality Manager",
                IsActive = true
            });
            db.UserRoleAssignments.Add(new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = qmId,
                RoleName = "ROLE_QUALITY_MANAGER"
            });
            db.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = unitId,
                Code = "HEALTH_CENTER",
                NameAr = "المركز الصحي",
                NameEn = "Health Center",
                UnitType = "Unit",
                IsActive = true
            });
            db.IsoStandards.Add(new IsoStandard
            {
                Id = stdId,
                Code = $"ISO_{stdId:N}".Substring(0, 16),
                TitleAr = "آيزو 21001",
                TitleEn = "ISO 21001",
                VersionYear = 2025,
                IsActive = true
            });

            if (includeChecklist)
            {
                db.InstitutionalChecklists.Add(new InstitutionalChecklist
                {
                    Id = chkId,
                    ChecklistCode = checklistCode,
                    Version = version,
                    TitleAr = "قائمة التدقيق",
                    TitleEn = "Checklist",
                    Status = "Approved",
                    IsActive = true
                });
                db.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain
                {
                    Id = domId,
                    ChecklistId = chkId,
                    DomainCode = "D01",
                    DomainScope = "Shared",
                    SequenceOrder = 1,
                    TitleAr = "المجال الأول"
                });
                db.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion
                {
                    Id = qId,
                    DomainId = domId,
                    QuestionCode = "Q01",
                    SequenceInDomain = 1,
                    SequenceGlobal = 1,
                    QuestionTextAr = "السؤال الأول"
                });
                db.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem
                {
                    Id = evItemId,
                    DomainId = domId,
                    EvidenceCode = "E01",
                    SequenceInDomain = 1,
                    EvidenceNameAr = "الدليل الأول"
                });
            }

            return (unitId, stdId, qmId, chkId, domId, qId, evItemId);
        }

        private static (Guid chk2Id, Guid dom2Id, Guid q2Id, Guid evItem2Id) AddSecondChecklist(
            IsoDbContext db,
            string code = "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK",
            string version = "2.0")
        {
            var chk2Id = Guid.NewGuid();
            var dom2Id = Guid.NewGuid();
            var q2Id = Guid.NewGuid();
            var evItem2Id = Guid.NewGuid();

            db.InstitutionalChecklists.Add(new InstitutionalChecklist
            {
                Id = chk2Id,
                ChecklistCode = code,
                Version = version,
                TitleAr = "قائمة 2",
                TitleEn = "Checklist 2",
                Status = "Approved",
                IsActive = false
            });
            db.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain
            {
                Id = dom2Id,
                ChecklistId = chk2Id,
                DomainCode = "D01",
                DomainScope = "Shared",
                SequenceOrder = 1,
                TitleAr = "المجال"
            });
            db.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion
            {
                Id = q2Id,
                DomainId = dom2Id,
                QuestionCode = "Q01",
                SequenceInDomain = 1,
                SequenceGlobal = 1,
                QuestionTextAr = "السؤال"
            });
            db.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem
            {
                Id = evItem2Id,
                DomainId = dom2Id,
                EvidenceCode = "E01",
                SequenceInDomain = 1,
                EvidenceNameAr = "الدليل"
            });

            return (chk2Id, dom2Id, q2Id, evItem2Id);
        }

        private static string BuildFinalizedSnapshotWithAppendix(Guid auditId, Guid? checklistId, string checklistVersion)
        {
            var dto = new OfficialAuditReportDto
            {
                ReportNumber = "ZU-HC-2026-S5",
                ReportStatus = "Finalized",
                Audit = new AuditDetailDto { Id = auditId, OrganizationalUnitCode = "HEALTH_CENTER", CurrentStatus = "ReadyForClosure" },
                Section1GeneralInfo = new ReportSection1GeneralInfoDto { ReportNumber = "ZU-HC-2026-S5", AuditedEntityCode = "HEALTH_CENTER", CurrentAuditStatus = "ReadyForClosure" },
                Section8OverallAssessment = new ReportSection8OverallAssessmentDto { ComplianceLevelAr = "مقبول", ComplianceLevelEn = "Acceptable" },
                Section9Conclusion = new ReportSection9ConclusionDto { ConclusionAr = "خلاصة", ConclusionEn = "Conclusion" },
                Section10Approvals = new ReportSection10ApprovalsDto { ContentSha256 = new string('a', 64) },
                ChecklistAppendix = checklistId.HasValue
                    ? new ReportChecklistAppendixDto { ChecklistId = checklistId.Value, ChecklistVersion = checklistVersion }
                    : null
            };
            return JsonSerializer.Serialize(dto);
        }

        private static Dictionary<string, byte[]> CaptureStoreStateBytes(string root)
        {
            var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
            {
                var rel = Path.GetRelativePath(root, file)
                    .Replace(Path.DirectorySeparatorChar, '/')
                    .Replace(Path.AltDirectorySeparatorChar, '/');
                result[rel] = File.ReadAllBytes(file);
            }
            return result;
        }

        public void Dispose()
        {
            foreach (var root in _tempRoots)
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
            }
        }

        // Scenarios 1-6: Already bound, individual artifact recoveries, inactive evidence link, finding link, multi-artifact agreement
        [Fact]
        public async Task Scenarios_01_To_06_AlreadyBoundAndArtifactRecoveries_ResolveDeterministically()
        {
            using var db = new InMemoryIsoDbContext();
            var (unitId, stdId, _, chkId, _, qId, evItemId) = SeedBaseCatalog(db);
            AddSecondChecklist(db);

            // 1. Already bound with agreeing assessment
            var a1 = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Assessment", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
            db.Audits.Add(a1);
            db.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = a1.Id, ChecklistId = chkId, ChecklistVersion = "1.0", QuestionId = qId, AssessmentStatus = "مطابق" });

            // 2. Assessment-only recovery
            var a2 = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Assessment", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
            db.Audits.Add(a2);
            db.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = a2.Id, ChecklistId = chkId, ChecklistVersion = "1.0", QuestionId = qId, AssessmentStatus = "مطابق" });

            // 3. Evidence-observation-only recovery
            var a3 = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "EvidenceSubmission", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
            db.Audits.Add(a3);
            db.AuditChecklistEvidenceSlotObservations.Add(new AuditChecklistEvidenceSlotObservation { Id = Guid.NewGuid(), AuditId = a3.Id, RequiredEvidenceItemId = evItemId, SlotCondition = "Submitted" });

            // 4. Evidence-link-only recovery (inactive historical link included!)
            var a4 = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "EvidenceSubmission", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
            db.Audits.Add(a4);
            var evDocId = Guid.NewGuid();
            db.EvidenceDocuments.Add(new EvidenceDocument { Id = evDocId, OrganizationalUnitId = unitId, DocumentCode = "HC-DOC-S5", Title = "Evidence Doc", Category = "ChecklistEvidence", IsActive = true });
            db.AuditChecklistEvidenceLinks.Add(new AuditChecklistEvidenceLink { Id = Guid.NewGuid(), AuditId = a4.Id, RequiredEvidenceItemId = evItemId, EvidenceDocumentId = evDocId, IsActive = false });

            // 5. Finding-link-only recovery (+ AuditFinding.ChecklistQuestionId)
            var a5 = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
            db.Audits.Add(a5);
            var findingId = Guid.NewGuid();
            db.AuditFindings.Add(new AuditFinding { Id = findingId, AuditId = a5.Id, ChecklistQuestionId = qId, Description = "Finding", FindingType = "Minor" });
            db.AuditChecklistFindingLinks.Add(new AuditChecklistFindingLink { Id = Guid.NewGuid(), AuditId = a5.Id, QuestionId = qId, AuditFindingId = findingId });

            // 6. Multiple independent artifacts that all agree
            var a6 = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Assessment", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
            db.Audits.Add(a6);
            db.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = a6.Id, ChecklistId = chkId, ChecklistVersion = "1.0", QuestionId = qId, AssessmentStatus = "مطابق" });
            db.AuditChecklistEvidenceSlotObservations.Add(new AuditChecklistEvidenceSlotObservation { Id = Guid.NewGuid(), AuditId = a6.Id, RequiredEvidenceItemId = evItemId, SlotCondition = "Submitted" });
            db.AuditChecklistEvidenceLinks.Add(new AuditChecklistEvidenceLink { Id = Guid.NewGuid(), AuditId = a6.Id, RequiredEvidenceItemId = evItemId, EvidenceDocumentId = evDocId, IsActive = true });
            db.AuditChecklistFindingLinks.Add(new AuditChecklistFindingLink { Id = Guid.NewGuid(), AuditId = a6.Id, QuestionId = qId, AuditFindingId = findingId });

            await db.SaveChangesAsync();

            var svc = BuildInMemoryBackfillService(db);
            var report = await svc.RunDryRunAsync();

            Assert.Equal(6, report.TotalAudits);
            Assert.Equal(1, report.AlreadyBound);
            Assert.Equal(5, report.ResolvableFromArtifacts);
            Assert.False(report.HasBlockingOutcomes);

            Assert.Equal(AuditChecklistResolutionOutcome.ALREADY_BOUND, report.Audits.Single(x => x.AuditId == a1.Id).Outcome);
            foreach (var id in new[] { a2.Id, a3.Id, a4.Id, a5.Id, a6.Id })
            {
                var item = report.Audits.Single(x => x.AuditId == id);
                Assert.Equal(AuditChecklistResolutionOutcome.RESOLVABLE_FROM_ARTIFACTS, item.Outcome);
                Assert.Equal(chkId, item.CandidateChecklistId);
                Assert.Equal("1.0", item.CandidateChecklistVersion);
            }
        }

        // Scenarios 7-10: Conflicting references, missing checklist, missing child, version mismatch
        [Fact]
        public async Task Scenarios_07_To_10_ConflictsMissingChildrenAndVersionMismatch_ClassifiedStrictly()
        {
            using var db = new InMemoryIsoDbContext();
            var (unitId, stdId, _, chkId, _, qId, _) = SeedBaseCatalog(db);
            var (chk2Id, _, q2Id, _) = AddSecondChecklist(db);

            // 7. Conflicting checklist references (bound to chk1, assessment on chk2)
            var aConflict = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Assessment", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
            db.Audits.Add(aConflict);
            db.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = aConflict.Id, ChecklistId = chk2Id, ChecklistVersion = "2.0", QuestionId = q2Id, AssessmentStatus = "مطابق" });

            // 8. Missing checklist
            var missingChkId = Guid.NewGuid();
            var aMissingChk = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = missingChkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
            db.Audits.Add(aMissingChk);

            // 9. Missing domain/question/evidence child
            var missingEvId = Guid.NewGuid();
            var aMissingChild = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "EvidenceSubmission", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
            db.Audits.Add(aMissingChild);
            db.AuditChecklistEvidenceSlotObservations.Add(new AuditChecklistEvidenceSlotObservation { Id = Guid.NewGuid(), AuditId = aMissingChild.Id, RequiredEvidenceItemId = missingEvId, SlotCondition = "Submitted" });

            // 10. Assessment checklist-version mismatch
            var aVerMismatch = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Assessment", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
            db.Audits.Add(aVerMismatch);
            db.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = aVerMismatch.Id, ChecklistId = chkId, ChecklistVersion = "9.9", QuestionId = qId, AssessmentStatus = "مطابق" });

            await db.SaveChangesAsync();

            var svc = BuildInMemoryBackfillService(db);
            var report = await svc.RunDryRunAsync();

            Assert.Equal(4, report.TotalAudits);
            Assert.Equal(2, report.ConflictingReferences);
            Assert.Equal(2, report.MissingChild);
            Assert.True(report.HasBlockingOutcomes);

            var conflictItem = report.Audits.Single(x => x.AuditId == aConflict.Id);
            Assert.Equal(AuditChecklistResolutionOutcome.CONFLICTING_REFERENCES, conflictItem.Outcome);
            Assert.Contains(chkId, conflictItem.ConflictingChecklistIds);
            Assert.Contains(chk2Id, conflictItem.ConflictingChecklistIds);

            Assert.Equal(AuditChecklistResolutionOutcome.MISSING_CHILD, report.Audits.Single(x => x.AuditId == aMissingChk.Id).Outcome);
            Assert.Equal(AuditChecklistResolutionOutcome.MISSING_CHILD, report.Audits.Single(x => x.AuditId == aMissingChild.Id).Outcome);

            var verItem = report.Audits.Single(x => x.AuditId == aVerMismatch.Id);
            Assert.Equal(AuditChecklistResolutionOutcome.CONFLICTING_REFERENCES, verItem.Outcome);
            Assert.NotNull(verItem.VersionMismatchDetails);
        }

        // Scenarios 11-14: Finalized report recovery, missing snapshot, corrupt snapshot, metadata/snapshot checklist mismatch
        [Fact]
        public async Task Scenarios_11_To_14_FinalizedReports_RecoverOrFailClosed()
        {
            using var db = new InMemoryIsoDbContext();
            var (unitId, stdId, _, chkId, _, _, _) = SeedBaseCatalog(db);
            var (chk2Id, _, _, _) = AddSecondChecklist(db);

            // 11. Finalized report with valid snapshot & matching metadata
            var aValid = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "ReadyForClosure", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
            db.Audits.Add(aValid);
            db.OfficialAuditReports.Add(new OfficialAuditReport { Id = Guid.NewGuid(), AuditId = aValid.Id, ReportNumber = "R-11", ReportStatus = "Finalized", ChecklistId = chkId, ChecklistVersion = "1.0", ContentSha256 = new string('a', 64), SnapshotPayloadJson = BuildFinalizedSnapshotWithAppendix(aValid.Id, chkId, "1.0") });

            // 12. Finalized report with missing snapshot
            var aMissingSnap = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "ReadyForClosure", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
            db.Audits.Add(aMissingSnap);
            db.OfficialAuditReports.Add(new OfficialAuditReport { Id = Guid.NewGuid(), AuditId = aMissingSnap.Id, ReportNumber = "R-12", ReportStatus = "Finalized", ChecklistId = chkId, ChecklistVersion = "1.0", ContentSha256 = new string('a', 64), SnapshotPayloadJson = "" });

            // 13. Finalized report with corrupt snapshot
            var aCorruptSnap = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "ReadyForClosure", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
            db.Audits.Add(aCorruptSnap);
            db.OfficialAuditReports.Add(new OfficialAuditReport { Id = Guid.NewGuid(), AuditId = aCorruptSnap.Id, ReportNumber = "R-13", ReportStatus = "Finalized", ChecklistId = chkId, ChecklistVersion = "1.0", ContentSha256 = new string('a', 64), SnapshotPayloadJson = "{not-json" });

            // 14. Finalized report metadata/snapshot checklist mismatch
            var aMismatch = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "ReadyForClosure", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
            db.Audits.Add(aMismatch);
            db.OfficialAuditReports.Add(new OfficialAuditReport { Id = Guid.NewGuid(), AuditId = aMismatch.Id, ReportNumber = "R-14", ReportStatus = "Finalized", ChecklistId = chkId, ChecklistVersion = "1.0", ContentSha256 = new string('a', 64), SnapshotPayloadJson = BuildFinalizedSnapshotWithAppendix(aMismatch.Id, chk2Id, "2.0") });

            await db.SaveChangesAsync();

            var svc = BuildInMemoryBackfillService(db);
            var report = await svc.RunDryRunAsync();

            Assert.Equal(AuditChecklistResolutionOutcome.RESOLVABLE_FROM_ARTIFACTS, report.Audits.Single(x => x.AuditId == aValid.Id).Outcome);
            Assert.Equal(chkId, report.Audits.Single(x => x.AuditId == aValid.Id).CandidateChecklistId);
            Assert.Equal(AuditChecklistResolutionOutcome.MISSING_CHILD, report.Audits.Single(x => x.AuditId == aMissingSnap.Id).Outcome);
            Assert.Equal(AuditChecklistResolutionOutcome.MISSING_CHILD, report.Audits.Single(x => x.AuditId == aCorruptSnap.Id).Outcome);
            Assert.Equal(AuditChecklistResolutionOutcome.CONFLICTING_REFERENCES, report.Audits.Single(x => x.AuditId == aMismatch.Id).Outcome);
        }

        // Scenarios 15-18: Sole V1 rule, multi-catalogue zero-artifact, recommendation-only boundary, empty catalogue store
        [Fact]
        public async Task Scenarios_15_To_18_SoleV1_MultiCatalogue_RecommendationBoundary_AndEmptyStore()
        {
            // 15. Sole V1 rule
            using (var dbSole = CreateEmptyInMemoryDbContext())
            {
                var (unitId, stdId, _, chkId, _, _, _) = SeedBaseCatalog(dbSole, "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK", "1.0", includeChecklist: true);
                Assert.Equal(1, dbSole.InstitutionalChecklists.Count());
                var aSole = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
                dbSole.Audits.Add(aSole);
                await dbSole.SaveChangesAsync();

                var report = await BuildInMemoryBackfillService(dbSole).RunDryRunAsync();
                Assert.Equal(1, report.ResolvableBySoleV1Rule);
                Assert.Equal(chkId, report.Audits.Single().CandidateChecklistId);
            }

            // 16 & 17. Multi-catalogue store: zero-artifact & recommendation-only must yield MANUAL_REVIEW_REQUIRED
            using (var dbMulti = new InMemoryIsoDbContext())
            {
                var (unitId, stdId, _, _, _, qId, _) = SeedBaseCatalog(dbMulti, "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK", "1.0", includeChecklist: true);
                AddSecondChecklist(dbMulti);

                var aZero = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
                var aRecOnly = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
                dbMulti.Audits.AddRange(aZero, aRecOnly);
                dbMulti.OfficialAuditReportRecommendations.Add(new OfficialAuditReportRecommendation { Id = Guid.NewGuid(), AuditId = aRecOnly.Id, ChecklistQuestionId = qId, RecommendationAr = "توصية", Provenance = "ChecklistLinked" });
                await dbMulti.SaveChangesAsync();

                var report = await BuildInMemoryBackfillService(dbMulti).RunDryRunAsync();
                Assert.Equal(2, report.ManualReviewRequired);
                Assert.Equal(AuditChecklistResolutionOutcome.MANUAL_REVIEW_REQUIRED, report.Audits.Single(x => x.AuditId == aZero.Id).Outcome);
                Assert.Equal(AuditChecklistResolutionOutcome.MANUAL_REVIEW_REQUIRED, report.Audits.Single(x => x.AuditId == aRecOnly.Id).Outcome);
            }

            // 18. Empty catalogue store -> NO_CATALOGUE_APPLICABLE only when no invalid references exist
            using (var dbEmpty = CreateEmptyInMemoryDbContext())
            {
                var (unitId, stdId, _, _, _, _, _) = SeedBaseCatalog(dbEmpty, includeChecklist: false);
                Assert.Equal(0, dbEmpty.InstitutionalChecklists.Count());
                var aClean = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
                var aInvalidRef = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = Guid.NewGuid(), CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
                dbEmpty.Audits.AddRange(aClean, aInvalidRef);
                await dbEmpty.SaveChangesAsync();

                var report = await BuildInMemoryBackfillService(dbEmpty).RunDryRunAsync();
                Assert.Equal(1, report.NoCatalogueApplicable);
                Assert.Equal(1, report.MissingChild);
                Assert.Equal(AuditChecklistResolutionOutcome.NO_CATALOGUE_APPLICABLE, report.Audits.Single(x => x.AuditId == aClean.Id).Outcome);
                Assert.Equal(AuditChecklistResolutionOutcome.MISSING_CHILD, report.Audits.Single(x => x.AuditId == aInvalidRef.Id).Outcome);
            }
        }

        // Scenarios 19-24: Dry-Run zero-write byte proof, approval validation, stale fingerprint, blocking abort, atomic execution, idempotency
        [Fact]
        public async Task Scenarios_19_To_24_DryRunZeroWrites_ApprovalGuards_AtomicExecution_AndIdempotency()
        {
            var root = CreateTempRoot();
            Guid qmId, nonQmId, chkId, aBoundId, aArtifactId, aSoleId;

            using (var sp = BuildProvider(root))
            {
                await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var (unitId, stdId, seededQmId, seededChkId, _, qId, _) = SeedBaseCatalog(db, "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK", "1.0", includeChecklist: true);
                qmId = seededQmId;
                chkId = seededChkId;
                nonQmId = Guid.NewGuid();
                db.Users.Add(new User { Id = nonQmId, Username = "auditor.s5", Email = "auditor.s5@zu.edu.jo", FullNameAr = "مدقق", FullNameEn = "Auditor", IsActive = true });
                db.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = nonQmId, RoleName = "ROLE_AUDITOR" });

                aBoundId = Guid.NewGuid();
                aArtifactId = Guid.NewGuid();
                aSoleId = Guid.NewGuid();

                db.Audits.AddRange(
                    new Audit { Id = aBoundId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) },
                    new Audit { Id = aArtifactId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) },
                    new Audit { Id = aSoleId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) });
                db.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = aArtifactId, ChecklistId = chkId, ChecklistVersion = "1.0", QuestionId = qId, AssessmentStatus = "مطابق" });
                await db.SaveChangesAsync();
            }

            // 19. Dry-Run performs zero writes and preserves all store bytes; deterministic fingerprint
            var bytesBeforeDryRun = CaptureStoreStateBytes(root);
            string fingerprint;
            using (var sp = BuildProvider(root))
            using (var scope = sp.CreateScope())
            {
                var svc = scope.ServiceProvider.GetRequiredService<ILegacyAuditChecklistBackfillService>();
                var dry1 = await svc.RunDryRunAsync();
                var dry2 = await svc.RunDryRunAsync();
                Assert.Equal(dry1.DryRunFingerprint, dry2.DryRunFingerprint);
                Assert.Equal(3, dry1.TotalAudits);
                Assert.Equal(1, dry1.AlreadyBound);
                Assert.Equal(1, dry1.ResolvableFromArtifacts);
                Assert.Equal(1, dry1.ResolvableBySoleV1Rule);
                fingerprint = dry1.DryRunFingerprint;
            }
            var bytesAfterDryRun = CaptureStoreStateBytes(root);
            Assert.Equal(bytesBeforeDryRun.Keys, bytesAfterDryRun.Keys);
            foreach (var kv in bytesBeforeDryRun)
            {
                Assert.Equal(kv.Value, bytesAfterDryRun[kv.Key]);
            }

            // 20. Missing / invalid explicit approval rejected with zero writes
            using (var sp = BuildProvider(root))
            using (var scope = sp.CreateScope())
            {
                var svc = scope.ServiceProvider.GetRequiredService<ILegacyAuditChecklistBackfillService>();
                var exFalse = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.ExecuteApprovedBackfillAsync(new AuditChecklistBackfillApprovalRequest { ExplicitlyApproved = false, ExpectedDryRunFingerprint = fingerprint, ApprovingUserId = qmId }));
                Assert.Equal("BACKFILL_APPROVAL_REQUIRED", exFalse.ErrorCode);

                var exNoFp = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.ExecuteApprovedBackfillAsync(new AuditChecklistBackfillApprovalRequest { ExplicitlyApproved = true, ExpectedDryRunFingerprint = "", ApprovingUserId = qmId }));
                Assert.Equal("BACKFILL_FINGERPRINT_REQUIRED", exNoFp.ErrorCode);

                var exAuth = await Assert.ThrowsAsync<QualityManagerAuthorizationException>(() => svc.ExecuteApprovedBackfillAsync(new AuditChecklistBackfillApprovalRequest { ExplicitlyApproved = true, ExpectedDryRunFingerprint = fingerprint, ApprovingUserId = nonQmId }));
                Assert.Equal("FORBIDDEN_ROLE", exAuth.ErrorCode);
            }
            Assert.Equal(bytesBeforeDryRun["state/audits.json"], File.ReadAllBytes(Path.Combine(root, "state", "audits.json")));

            // 21. Stale fingerprint rejected with zero writes
            using (var sp = BuildProvider(root))
            using (var scope = sp.CreateScope())
            {
                var svc = scope.ServiceProvider.GetRequiredService<ILegacyAuditChecklistBackfillService>();
                var exStale = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.ExecuteApprovedBackfillAsync(new AuditChecklistBackfillApprovalRequest { ExplicitlyApproved = true, ExpectedDryRunFingerprint = new string('0', 64), ApprovingUserId = qmId }));
                Assert.Equal("BACKFILL_FINGERPRINT_MISMATCH", exStale.ErrorCode);
            }
            Assert.Equal(bytesBeforeDryRun["state/audits.json"], File.ReadAllBytes(Path.Combine(root, "state", "audits.json")));

            // 23. Approved eligible audits bind atomically
            using (var sp = BuildProvider(root))
            using (var scope = sp.CreateScope())
            {
                var svc = scope.ServiceProvider.GetRequiredService<ILegacyAuditChecklistBackfillService>();
                var exec = await svc.ExecuteApprovedBackfillAsync(new AuditChecklistBackfillApprovalRequest
                {
                    ExplicitlyApproved = true,
                    ExpectedDryRunFingerprint = fingerprint,
                    ApprovingUserId = qmId,
                    ApprovalJustification = "Stage 5 approved test backfill"
                });

                Assert.True(exec.Executed);
                Assert.Equal(2, exec.BoundAuditIds.Count);
                Assert.Equal(1, exec.BoundFromArtifactsCount);
                Assert.Equal(1, exec.BoundBySoleV1RuleCount);
                Assert.True(exec.PostCommitIntegrityPassed);
            }

            // 24. Re-running Dry-Run yields all ALREADY_BOUND; second execution performs zero writes
            var bytesAfterExec = CaptureStoreStateBytes(root);
            using (var sp = BuildProvider(root))
            using (var scope = sp.CreateScope())
            {
                var svc = scope.ServiceProvider.GetRequiredService<ILegacyAuditChecklistBackfillService>();
                var dryAfter = await svc.RunDryRunAsync();
                Assert.Equal(3, dryAfter.AlreadyBound);
                Assert.Equal(0, dryAfter.ResolvableFromArtifacts);
                Assert.Equal(0, dryAfter.ResolvableBySoleV1Rule);

                var exec2 = await svc.ExecuteApprovedBackfillAsync(new AuditChecklistBackfillApprovalRequest
                {
                    ExplicitlyApproved = true,
                    ExpectedDryRunFingerprint = dryAfter.DryRunFingerprint,
                    ApprovingUserId = qmId
                });
                Assert.False(exec2.Executed);
                Assert.Empty(exec2.BoundAuditIds);
            }
            Assert.Equal(bytesAfterExec["state/audits.json"], File.ReadAllBytes(Path.Combine(root, "state", "audits.json")));
        }

        // Scenario 22: Any blocking outcome aborts entire execution with zero partial bindings
        [Fact]
        public async Task Scenario_22_BlockingOutcomeInStore_AbortsExecutionWithZeroPartialBindings()
        {
            var root = CreateTempRoot();
            Guid qmId, aEligibleId, aBlockedId;

            using (var sp = BuildProvider(root))
            {
                await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var (unitId, stdId, seededQmId, chkId, _, qId, _) = SeedBaseCatalog(db);
                var (chk2Id, _, _, _) = AddSecondChecklist(db);
                qmId = seededQmId;

                aEligibleId = Guid.NewGuid();
                aBlockedId = Guid.NewGuid();
                db.Audits.AddRange(
                    new Audit { Id = aEligibleId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) },
                    new Audit { Id = aBlockedId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) });
                db.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = aEligibleId, ChecklistId = chkId, ChecklistVersion = "1.0", QuestionId = qId, AssessmentStatus = "مطابق" });
                // aBlockedId is zero-artifact in a multi-catalogue store -> MANUAL_REVIEW_REQUIRED
                Assert.NotEqual(chkId, chk2Id);
                await db.SaveChangesAsync();
            }

            using (var sp = BuildProvider(root))
            using (var scope = sp.CreateScope())
            {
                var svc = scope.ServiceProvider.GetRequiredService<ILegacyAuditChecklistBackfillService>();
                var dry = await svc.RunDryRunAsync();
                Assert.True(dry.HasBlockingOutcomes);

                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() => svc.ExecuteApprovedBackfillAsync(new AuditChecklistBackfillApprovalRequest
                {
                    ExplicitlyApproved = true,
                    ExpectedDryRunFingerprint = dry.DryRunFingerprint,
                    ApprovingUserId = qmId
                }));
                Assert.Equal("BACKFILL_BLOCKING_OUTCOMES_EXIST", ex.ErrorCode);

                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                Assert.Null((await db.Audits.AsNoTracking().SingleAsync(a => a.Id == aEligibleId)).InstitutionalChecklistId);
            }
        }

        // Scenario 25: Simulated WAL crash after Prepared journal restores pre-transaction state with zero partial bindings
        [Fact]
        public async Task Scenario_25_WalCrashAfterPreparedJournal_RollsBackWithZeroPartialBindings()
        {
            var root = CreateTempRoot();
            Guid qmId, a1Id, a2Id;
            string fingerprint;

            using (var sp = BuildProvider(root))
            {
                await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var (unitId, stdId, seededQmId, chkId, _, qId, _) = SeedBaseCatalog(db);
                qmId = seededQmId;

                a1Id = Guid.NewGuid();
                a2Id = Guid.NewGuid();
                db.Audits.AddRange(
                    new Audit { Id = a1Id, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) },
                    new Audit { Id = a2Id, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) });
                db.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = a1Id, ChecklistId = chkId, ChecklistVersion = "1.0", QuestionId = qId, AssessmentStatus = "مطابق" });
                await db.SaveChangesAsync();

                fingerprint = (await scope.ServiceProvider.GetRequiredService<ILegacyAuditChecklistBackfillService>().RunDryRunAsync()).DryRunFingerprint;
            }

            // Simulate crash right after writing Prepared WAL journal during atomic execution
            using (var spCrash = BuildProvider(root, opts => opts.SimulateCrashBeforeCommitCompletion = true))
            {
                await spCrash.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = spCrash.CreateScope();
                var svc = scope.ServiceProvider.GetRequiredService<ILegacyAuditChecklistBackfillService>();
                await Assert.ThrowsAsync<IOException>(() => svc.ExecuteApprovedBackfillAsync(new AuditChecklistBackfillApprovalRequest
                {
                    ExplicitlyApproved = true,
                    ExpectedDryRunFingerprint = fingerprint,
                    ApprovingUserId = qmId
                }));
            }

            // Confirm Prepared journal exists on disk
            var journalDirs = Directory.GetDirectories(Path.Combine(root, "journal"), "tx-*");
            Assert.Single(journalDirs);
            Assert.Contains("\"Prepared\"", await File.ReadAllTextAsync(Path.Combine(journalDirs[0], "meta.json")));

            // Restart store -> WAL recovery rolls back Prepared journal cleanly with zero partial bindings
            using (var spRecover = BuildProvider(root))
            {
                var store = spRecover.GetRequiredService<IJsonStore>();
                await store.EnsureInitializedAsync();
                Assert.True(store.IsInitialized);
                Assert.Equal("Verified", store.Manifest.IntegrityVerificationStatus);
                Assert.Empty(Directory.GetDirectories(Path.Combine(root, "journal"), "tx-*"));

                using var scope = spRecover.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                Assert.Null((await db.Audits.AsNoTracking().SingleAsync(a => a.Id == a1Id)).InstitutionalChecklistId);
                Assert.Null((await db.Audits.AsNoTracking().SingleAsync(a => a.Id == a2Id)).InstitutionalChecklistId);
            }
        }

        // Scenario 26 (Stage 5.1): Context-owned transaction durable persistence across disposed & reopened FileSystemJsonStore
        [Fact]
        public async Task Scenario_26_DurablePersistenceAcrossReopenedStore_PreservesUnrelatedCollectionsAndSnapshots()
        {
            var root = CreateTempRoot();
            Guid qmId, chkId, unitId, stdId, aArtifactId, aSoleId, aFinalizedId;
            DateTime startDate = new(2026, 1, 10, 0, 0, 0, DateTimeKind.Utc);
            DateTime endDate = new(2026, 1, 20, 0, 0, 0, DateTimeKind.Utc);
            string finalizedSnapJson;
            string finalizedSha;

            using (var sp1 = BuildProvider(root))
            {
                await sp1.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp1.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var seeded = SeedBaseCatalog(db, "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK", "1.0", includeChecklist: true);
                unitId = seeded.unitId;
                stdId = seeded.stdId;
                qmId = seeded.qmId;
                chkId = seeded.chkId;

                aArtifactId = Guid.NewGuid();
                aSoleId = Guid.NewGuid();
                aFinalizedId = Guid.NewGuid();

                db.Audits.AddRange(
                    new Audit { Id = aArtifactId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Draft", StartDate = startDate, EndDate = endDate },
                    new Audit { Id = aSoleId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Draft", StartDate = startDate, EndDate = endDate },
                    new Audit { Id = aFinalizedId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = startDate, EndDate = endDate });
                db.AuditChecklistAssessments.Add(new AuditChecklistAssessment
                {
                    Id = Guid.NewGuid(),
                    AuditId = aArtifactId,
                    ChecklistId = chkId,
                    ChecklistVersion = "1.0",
                    QuestionId = seeded.qId,
                    AssessmentStatus = "مطابق"
                });

                finalizedSnapJson = BuildFinalizedSnapshotWithAppendix(aFinalizedId, chkId, "1.0");
                finalizedSha = new string('a', 64);
                db.AuditAuthorizationGates.Add(new AuditAuthorizationGate
                {
                    Id = Guid.NewGuid(),
                    AuditId = aFinalizedId,
                    AuthorizationStatus = AuditAuthorizationGatePolicy.StatusAuthorized,
                    ProvenanceStatus = AuditAuthorizationGatePolicy.ProvenanceQmAttestedWithSupportingDocument,
                    CycleLabel = "2026/2027",
                    ApplicableUnitCode = "HEALTH_CENTER",
                    ProgrammeReferenceCode = "TOP-2026-S5",
                    HistoricalReferenceCode = "TOP-0365",
                    AuthorizedByUserId = qmId,
                    AuthorizedAtUtc = new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc),
                    IssuingAuthority = "Presidency",
                    DocumentTitle = "Decree",
                    IssueDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    SourceDocumentId = "DOC-S5",
                    SourceDocumentSha256 = new string('f', 64),
                    AttestedByUserId = qmId,
                    AttestedAtUtc = new DateTime(2026, 1, 6, 0, 0, 0, DateTimeKind.Utc),
                    AttestationStatement = "Verified",
                    RevisionNumber = 1,
                    UpdatedAtUtc = new DateTime(2026, 1, 6, 0, 0, 0, DateTimeKind.Utc)
                });
                db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig
                {
                    ConfigKey = "ACTIVE_ACADEMIC_CYCLE",
                    ConfigValue = "2026/2027",
                    IsActive = true
                });
                db.OfficialAuditReports.Add(new OfficialAuditReport
                {
                    Id = Guid.NewGuid(),
                    AuditId = aFinalizedId,
                    ReportNumber = "ZU-HC-2026-S5",
                    ReportStatus = "Finalized",
                    ChecklistId = chkId,
                    ChecklistVersion = "1.0",
                    FinalizedByUserId = qmId,
                    FinalizedAtUtc = new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc),
                    ContentSha256 = finalizedSha,
                    SnapshotPayloadJson = finalizedSnapJson
                });
                await db.SaveChangesAsync();
            }

            var beforeBytes = CaptureStoreStateBytes(root);
            string fingerprint;
            using (var spExec = BuildProvider(root))
            using (var scope = spExec.CreateScope())
            {
                var svc = scope.ServiceProvider.GetRequiredService<ILegacyAuditChecklistBackfillService>();
                var dry = await svc.RunDryRunAsync();
                Assert.Equal(3, dry.TotalAudits);
                Assert.Equal(1, dry.AlreadyBound);
                Assert.Equal(1, dry.ResolvableFromArtifacts);
                Assert.Equal(1, dry.ResolvableBySoleV1Rule);
                fingerprint = dry.DryRunFingerprint;

                var exec = await svc.ExecuteApprovedBackfillAsync(new AuditChecklistBackfillApprovalRequest
                {
                    ExplicitlyApproved = true,
                    ExpectedDryRunFingerprint = fingerprint,
                    ApprovingUserId = qmId,
                    ApprovalJustification = "Stage 5.1 durable persistence verification"
                });

                Assert.True(exec.Executed);
                Assert.True(exec.PostCommitIntegrityPassed);
                Assert.Equal(new[] { aArtifactId, aSoleId }.OrderBy(x => x), exec.BoundAuditIds);
            }

            var afterBytes = CaptureStoreStateBytes(root);
            Assert.False(beforeBytes["state/audits.json"].AsSpan().SequenceEqual(afterBytes["state/audits.json"]));
            Assert.Equal(beforeBytes["state/official_audit_reports.json"], afterBytes["state/official_audit_reports.json"]);
            Assert.Equal(beforeBytes["state/audit_checklist_assessments.json"], afterBytes["state/audit_checklist_assessments.json"]);
            Assert.Equal(beforeBytes["state/institutional_checklists.json"], afterBytes["state/institutional_checklists.json"]);

            // Dispose original provider/store and reopen completely new provider & FileSystemJsonStore
            using (var spReopened = BuildProvider(root))
            {
                var store2 = spReopened.GetRequiredService<IJsonStore>();
                await store2.EnsureInitializedAsync();
                Assert.Equal("Verified", store2.Manifest.IntegrityVerificationStatus);

                using var scope2 = spReopened.CreateScope();
                var svc2 = scope2.ServiceProvider.GetRequiredService<ILegacyAuditChecklistBackfillService>();
                var dryReopened = await svc2.RunDryRunAsync();
                Assert.Equal(3, dryReopened.TotalAudits);
                Assert.Equal(3, dryReopened.AlreadyBound);
                Assert.Equal(0, dryReopened.ResolvableFromArtifacts);
                Assert.Equal(0, dryReopened.ResolvableBySoleV1Rule);

                var db2 = scope2.ServiceProvider.GetRequiredService<JsonIsoDbContext>();
                var persistedAudits = await db2.Audits.AsNoTracking().ToDictionaryAsync(a => a.Id);
                Assert.Equal(chkId, persistedAudits[aArtifactId].InstitutionalChecklistId);
                Assert.Equal(chkId, persistedAudits[aSoleId].InstitutionalChecklistId);
                Assert.Equal(chkId, persistedAudits[aFinalizedId].InstitutionalChecklistId);

                foreach (var id in new[] { aArtifactId, aSoleId })
                {
                    Assert.Equal("Draft", persistedAudits[id].CurrentStatus);
                    Assert.Equal(unitId, persistedAudits[id].OrganizationalUnitId);
                    Assert.Equal(stdId, persistedAudits[id].IsoStandardId);
                    Assert.Equal(startDate, persistedAudits[id].StartDate);
                    Assert.Equal(endDate, persistedAudits[id].EndDate);
                }

                var persistedReport = await db2.OfficialAuditReports.AsNoTracking().SingleAsync(r => r.AuditId == aFinalizedId);
                Assert.Equal(finalizedSnapJson, persistedReport.SnapshotPayloadJson);
                Assert.Equal(finalizedSha, persistedReport.ContentSha256);
            }
        }
    }
}
