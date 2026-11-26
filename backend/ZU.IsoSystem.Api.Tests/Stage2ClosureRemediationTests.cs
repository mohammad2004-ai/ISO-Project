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
    public class Stage2ClosureRemediationTests : IDisposable
    {
        private readonly List<string> _tempRoots = new();

        private string CreateTempRoot()
        {
            var path = Path.Combine(Path.GetTempPath(), $"zu-iso-stage2-rem-{Guid.NewGuid():N}");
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

            services.AddScoped<JsonIsoDbContext>();
            services.AddScoped<IsoDbContext>(sp => sp.GetRequiredService<JsonIsoDbContext>());
            return services.BuildServiceProvider();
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

        private static string BuildFinalizedSnapshotJson(Guid? checklistId, string? checklistVersion) =>
            JsonSerializer.Serialize(new
            {
                reportStatus = "Finalized",
                checklistAppendix = checklistId.HasValue
                    ? new { checklistId = checklistId.Value, checklistVersion }
                    : null
            });

        public void Dispose()
        {
            foreach (var root in _tempRoots)
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
            }
        }

        [Fact]
        public async Task RemediationA_PostFinalizationFreezesAllReportContributors_AndAllowsSubsequentClosure()
        {
            var root = CreateTempRoot();
            Guid userId, unitId, stdId, reqId, chkId, qId, evItemId, docId, evVerId, policyId, policyVerId, finalizedAuditId;

            using (var sp = BuildProvider(root))
            {
                await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();

                userId = Guid.NewGuid();
                unitId = Guid.NewGuid();
                stdId = Guid.NewGuid();
                var clauseId = Guid.NewGuid();
                reqId = Guid.NewGuid();
                chkId = Guid.NewGuid();
                var domId = Guid.NewGuid();
                qId = Guid.NewGuid();
                evItemId = Guid.NewGuid();
                docId = Guid.NewGuid();
                evVerId = Guid.NewGuid();
                policyId = Guid.NewGuid();
                policyVerId = Guid.NewGuid();
                finalizedAuditId = Guid.NewGuid();
                var runId = Guid.NewGuid();

                db.Users.Add(new User { Id = userId, Username = "qm.rem", Email = "qm.rem@zu.edu.jo", FullNameAr = "مدير", FullNameEn = "QM", IsActive = true });
                db.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "المركز", NameEn = "HC", UnitType = "Unit", IsActive = true });
                db.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آيزو", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
                db.IsoClauses.Add(new IsoClause { Id = clauseId, IsoStandardId = stdId, ClauseNumber = "4.1", TitleAr = "بند", TitleEn = "Clause" });
                db.IsoRequirements.Add(new IsoRequirement { Id = reqId, IsoClauseId = clauseId, RequirementCode = "4.1.1", DescriptionAr = "متطلب", DescriptionEn = "Req" });
                db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig { ConfigKey = "ACTIVE_ACADEMIC_CYCLE", ConfigValue = "2026/2027", IsActive = true });

                db.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chkId, ChecklistCode = "ZU_BOOK", Version = "1.0", TitleAr = "1", TitleEn = "V1", Status = "Approved", IsActive = true });
                db.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = domId, ChecklistId = chkId, DomainCode = "A01", DomainScope = "Shared", SequenceOrder = 1, TitleAr = "م" });
                db.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion { Id = qId, DomainId = domId, QuestionCode = "A01-Q01", SequenceInDomain = 1, SequenceGlobal = 1, QuestionTextAr = "س" });
                db.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem { Id = evItemId, DomainId = domId, EvidenceCode = "A01-E01", SequenceInDomain = 1, EvidenceNameAr = "د" });

                db.QualityPolicies.Add(new QualityPolicy { Id = policyId, PolicyCode = "QP-1", OrganizationalUnitId = unitId, CreatedByUserId = userId, Status = "Active" });
                db.QualityPolicyVersions.Add(new QualityPolicyVersion { Id = policyVerId, QualityPolicyId = policyId, VersionNumber = 1, TitleAr = "سياسة", TitleEn = "Policy", OriginalFileName = "p.pdf", Sha256Hash = new string('p', 64), StoragePath = "attachments/policies/p.bin", FileSizeBytes = 10, MimeType = "application/pdf", CreatedByUserId = userId });

                var finalizedAudit = new Audit { Id = finalizedAuditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow.AddDays(-5), EndDate = DateTime.UtcNow };
                db.Audits.Add(finalizedAudit);
                await db.SaveChangesAsync();
                finalizedAudit.CurrentStatus = "ReadyForClosure";
                var scanSha = new string('a', 64);
                var scanCorrId = "SCAN-REM-A-1";
                db.EvidenceDocuments.Add(new EvidenceDocument { Id = docId, DocumentCode = "EV-1", Title = "Doc", OrganizationalUnitId = unitId });
                db.EvidenceVersions.Add(new EvidenceVersion
                {
                    Id = evVerId, EvidenceDocumentId = docId, AuditId = finalizedAuditId, VersionNumber = 1,
                    Sha256Hash = scanSha, StoragePath = "attachments/evidence/a.bin", FileSizeBytes = 10, MimeType = "application/pdf",
                    UploadedByUserId = userId, FileSecurityScanStatus = "Passed", LifecycleStatus = "Active",
                    SecurityScannedAtUtc = DateTime.UtcNow, ScannerIdentity = "zu-clamav-daemon", ScannerName = "ClamAV",
                    ScannerEngineVersion = "1.0", ScannerDefinitionVersion = "2026.11", ScannedFileSha256 = scanSha,
                    ScanReportCorrelationId = scanCorrId
                });
                db.EvidenceSecurityScanEvents.Add(new EvidenceSecurityScanEvent
                {
                    Id = Guid.NewGuid(), EvidenceVersionId = evVerId, ScanResult = "Passed", ScannedFileSha256 = scanSha,
                    ScannerIdentity = "zu-clamav-daemon", ScannerName = "ClamAV", ScanReportCorrelationId = scanCorrId
                });

                db.AuditScopeClassifications.Add(new AuditScopeClassification { Id = Guid.NewGuid(), AuditId = finalizedAuditId, IsoRequirementId = reqId, RequirementCode = "4.1.1", ApplicabilityStatus = "Applicable", ClassifiedByUserId = userId });
                db.AuditScopeSnapshots.Add(new AuditScopeSnapshot { Id = Guid.NewGuid(), AuditId = finalizedAuditId, IsoStandardId = stdId, CatalogSha256Fingerprint = new string('f', 64), ScopeSnapshotSha256 = new string('s', 64), SnapshotPayloadJson = "[]", RatifiedByUserId = userId });
                db.AuditScopeExemptions.Add(new AuditScopeExemption { Id = Guid.NewGuid(), AuditId = finalizedAuditId, DecreeReference = "DEC-1", Justification = "None", AuthorizedByUserId = userId });
                db.EvidenceRequirementMappings.Add(new EvidenceRequirementMapping { Id = Guid.NewGuid(), AuditId = finalizedAuditId, IsoRequirementId = reqId, EvidenceVersionId = evVerId, SufficiencyStatus = "Sufficient" });
                db.QualityPolicyAuditLinks.Add(new QualityPolicyAuditLink { Id = Guid.NewGuid(), QualityPolicyId = policyId, QualityPolicyVersionId = policyVerId, AuditId = finalizedAuditId, LinkedByUserId = userId, IsActive = true });
                db.AiAnalysisRuns.Add(new AiAnalysisRun { Id = runId, AuditId = finalizedAuditId, RequestedByUserId = userId, RunNumber = 1, SessionId = $"sess-{runId:N}", CorrelationId = $"corr-{runId:N}", AdvisoryOnly = true, FindingsCount = 1, AdvisoryNotice = "Advisory" });
                db.AiFindingDrafts.Add(new AiFindingDraft { Id = Guid.NewGuid(), RunId = runId, AuditId = finalizedAuditId, IsoRequirementId = reqId, CriterionCode = "4.1.1", ItemCode = "4.1.1", ClauseNumber = "4.1", CriteriaText = "T", AiConclusionCategory = "Observation", AiSummaryAr = "S", AiRationaleAr = "R", ReviewState = "ProposedByAi" });

                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(finalizedAuditId, userId));
                db.OfficialAuditReports.Add(new OfficialAuditReport { Id = Guid.NewGuid(), AuditId = finalizedAuditId, ReportNumber = "RPT-REM-1", ReportStatus = "Finalized", ChecklistId = chkId, ChecklistVersion = "1.0", ContentSha256 = new string('c', 64), SnapshotPayloadJson = BuildFinalizedSnapshotJson(chkId, "1.0") });
                await db.SaveChangesAsync();
            }

            async Task AssertRejectedAndPreservedAsync(Func<IsoDbContext, Task> mutate)
            {
                using var spCheck = BuildProvider(root);
                await spCheck.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = spCheck.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                await mutate(db);
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("POST_FINALIZATION_CHECKLIST_IMMUTABLE", ex.ErrorCode);
                Assert.Equal("23514", ex.SqlState);
            }

            await AssertRejectedAndPreservedAsync(async db => (await db.AuditScopeClassifications.FirstAsync()).ApplicabilityStatus = "NotApplicable");
            await AssertRejectedAndPreservedAsync(async db => (await db.AuditScopeSnapshots.FirstAsync()).SnapshotPayloadJson = "[{}]");
            await AssertRejectedAndPreservedAsync(async db => (await db.AuditScopeExemptions.FirstAsync()).Justification = "Altered");
            await AssertRejectedAndPreservedAsync(async db => (await db.EvidenceRequirementMappings.FirstAsync()).SufficiencyStatus = "Insufficient");
            await AssertRejectedAndPreservedAsync(async db => (await db.QualityPolicyAuditLinks.FirstAsync()).IsActive = false);
            await AssertRejectedAndPreservedAsync(async db => (await db.EvidenceVersions.FirstAsync()).LifecycleStatus = "Revoked");
            await AssertRejectedAndPreservedAsync(async db => (await db.AiFindingDrafts.FirstAsync()).ReviewState = "RejectedByQm");
            await AssertRejectedAndPreservedAsync(async db => (await db.Audits.FirstAsync()).EndDate = DateTime.UtcNow.AddDays(10));

            // Verify persisted state on disk is completely unchanged AND ReadyForClosure -> Closed transition still succeeds
            using (var spFinal = BuildProvider(root))
            {
                await spFinal.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = spFinal.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                Assert.Equal("Applicable", (await db.AuditScopeClassifications.FirstAsync()).ApplicabilityStatus);
                Assert.True((await db.QualityPolicyAuditLinks.FirstAsync()).IsActive);
                Assert.Equal("Active", (await db.EvidenceVersions.FirstAsync()).LifecycleStatus);
                Assert.Equal("ProposedByAi", (await db.AiFindingDrafts.FirstAsync()).ReviewState);

                var audit = await db.Audits.FirstAsync(a => a.Id == finalizedAuditId);
                audit.CurrentStatus = "Closed";
                audit.ClosureSummary = "Closed cleanly after finalization";
                audit.ClosedAtUtc = DateTime.UtcNow;
                audit.ClosedByUserId = userId;
                await db.SaveChangesAsync();
                Assert.Equal("Closed", (await db.Audits.FirstAsync(a => a.Id == finalizedAuditId)).CurrentStatus);
            }
        }

        [Fact]
        public async Task RemediationB_ReassigningRecordsIntoOrOutOfProtectedAudits_IsRejectedAndPersistedStateUnchanged()
        {
            var root = CreateTempRoot();
            Guid openAuditId, closedAuditId, finalizedAuditId;

            using (var sp = BuildProvider(root))
            {
                await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();

                var userId = Guid.NewGuid();
                var unitId = Guid.NewGuid();
                var stdId = Guid.NewGuid();
                var clauseId = Guid.NewGuid();
                var reqId = Guid.NewGuid();
                var chkId = Guid.NewGuid();
                var domId = Guid.NewGuid();
                var q1Id = Guid.NewGuid();
                var q2Id = Guid.NewGuid();
                var ev1Id = Guid.NewGuid();
                var ev2Id = Guid.NewGuid();
                var docId = Guid.NewGuid();
                var evVerId = Guid.NewGuid();
                var policyId = Guid.NewGuid();

                openAuditId = Guid.NewGuid();
                closedAuditId = Guid.NewGuid();
                finalizedAuditId = Guid.NewGuid();

                db.Users.Add(new User { Id = userId, Username = "qm.b", Email = "qm.b@zu.edu.jo", FullNameAr = "م", FullNameEn = "QM", IsActive = true });
                db.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", UnitType = "Unit", IsActive = true });
                db.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آ", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
                db.IsoClauses.Add(new IsoClause { Id = clauseId, IsoStandardId = stdId, ClauseNumber = "4.1", TitleAr = "ب", TitleEn = "C" });
                db.IsoRequirements.Add(new IsoRequirement { Id = reqId, IsoClauseId = clauseId, RequirementCode = "4.1.1", DescriptionAr = "م", DescriptionEn = "R" });
                db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig { ConfigKey = "ACTIVE_ACADEMIC_CYCLE", ConfigValue = "2026/2027", IsActive = true });
                db.QualityPolicies.Add(new QualityPolicy { Id = policyId, PolicyCode = "QP-B", OrganizationalUnitId = unitId, CreatedByUserId = userId, Status = "Active" });

                db.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chkId, ChecklistCode = "ZU_BOOK", Version = "1.0", TitleAr = "1", TitleEn = "V1", Status = "Approved", IsActive = true });
                db.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = domId, ChecklistId = chkId, DomainCode = "A01", DomainScope = "Shared", SequenceOrder = 1, TitleAr = "م" });
                db.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion { Id = q1Id, DomainId = domId, QuestionCode = "A01-Q01", SequenceInDomain = 1, SequenceGlobal = 1, QuestionTextAr = "س1" });
                db.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion { Id = q2Id, DomainId = domId, QuestionCode = "A01-Q02", SequenceInDomain = 2, SequenceGlobal = 2, QuestionTextAr = "س2" });
                db.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem { Id = ev1Id, DomainId = domId, EvidenceCode = "A01-E01", SequenceInDomain = 1, EvidenceNameAr = "د1" });
                db.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem { Id = ev2Id, DomainId = domId, EvidenceCode = "A01-E02", SequenceInDomain = 2, EvidenceNameAr = "د2" });

                var openAudit = new Audit { Id = openAuditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
                var closedAudit = new Audit { Id = closedAuditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow.AddDays(-2), EndDate = DateTime.UtcNow };
                var finalizedAudit = new Audit { Id = finalizedAuditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow.AddDays(-2), EndDate = DateTime.UtcNow };
                db.Audits.Add(openAudit);
                db.Audits.Add(closedAudit);
                db.Audits.Add(finalizedAudit);
                await db.SaveChangesAsync();
                openAudit.CurrentStatus = "Assessment";
                closedAudit.CurrentStatus = "ReadyForClosure";
                finalizedAudit.CurrentStatus = "ReadyForClosure";

                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(closedAuditId, userId));
                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(finalizedAuditId, userId));
                db.OfficialAuditReports.Add(new OfficialAuditReport { Id = Guid.NewGuid(), AuditId = finalizedAuditId, ReportNumber = "RPT-B1", ReportStatus = "Finalized", ChecklistId = chkId, ChecklistVersion = "1.0", ContentSha256 = new string('a', 64), SnapshotPayloadJson = BuildFinalizedSnapshotJson(chkId, "1.0") });

                db.EvidenceDocuments.Add(new EvidenceDocument { Id = docId, DocumentCode = "EV-B", Title = "Doc", OrganizationalUnitId = unitId });
                db.EvidenceVersions.Add(new EvidenceVersion { Id = evVerId, EvidenceDocumentId = docId, AuditId = openAuditId, VersionNumber = 1, Sha256Hash = new string('a', 64), StoragePath = "attachments/evidence/b.bin", FileSizeBytes = 10, MimeType = "application/pdf", UploadedByUserId = userId, FileSecurityScanStatus = "PendingScan" });

                // Records initially owned by openAuditId
                db.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = openAuditId, ChecklistId = chkId, ChecklistVersion = "1.0", QuestionId = q1Id, AssessmentStatus = "مطابق" });
                db.AuditChecklistEvidenceSlotObservations.Add(new AuditChecklistEvidenceSlotObservation { Id = Guid.NewGuid(), AuditId = openAuditId, RequiredEvidenceItemId = ev1Id, SlotCondition = "Submitted" });
                db.AuditChecklistEvidenceLinks.Add(new AuditChecklistEvidenceLink { Id = Guid.NewGuid(), AuditId = openAuditId, RequiredEvidenceItemId = ev1Id, EvidenceDocumentId = docId, EvidenceVersionId = evVerId, LinkedByUserId = userId, IsActive = true });
                var openFinding = new AuditFinding { Id = Guid.NewGuid(), AuditId = openAuditId, ChecklistQuestionId = q1Id, FindingType = "Observation", Description = "Open", LoggedByUserId = userId, ResponseDueDate = DateTime.UtcNow.AddDays(5) };
                db.AuditFindings.Add(openFinding);
                db.AuditChecklistFindingLinks.Add(new AuditChecklistFindingLink { Id = Guid.NewGuid(), AuditId = openAuditId, QuestionId = q1Id, AuditFindingId = openFinding.Id, LinkedByUserId = userId });
                db.OfficialAuditReportRecommendations.Add(new OfficialAuditReportRecommendation { Id = Guid.NewGuid(), AuditId = openAuditId, RecommendationAr = "توصية", CreatedByUserId = userId });
                db.AuditScopeClassifications.Add(new AuditScopeClassification { Id = Guid.NewGuid(), AuditId = openAuditId, IsoRequirementId = reqId, RequirementCode = "4.1.1", ApplicabilityStatus = "Applicable", ClassifiedByUserId = userId });
                db.QualityPolicyAuditLinks.Add(new QualityPolicyAuditLink { Id = Guid.NewGuid(), QualityPolicyId = policyId, AuditId = openAuditId, LinkedByUserId = userId });

                // Record initially owned by closedAuditId (added before closing)
                db.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = Guid.NewGuid(), AuditId = closedAuditId, ChecklistId = chkId, ChecklistVersion = "1.0", QuestionId = q2Id, AssessmentStatus = "مطابق" });
                await db.SaveChangesAsync();

                // Now transition closedAuditId to Closed
                closedAudit.CurrentStatus = "Closed";
                await db.SaveChangesAsync();
            }

            async Task AssertReassignBlockedAsync(string expectedCode, Func<IsoDbContext, Task> act)
            {
                using var spCheck = BuildProvider(root);
                await spCheck.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = spCheck.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                await act(db);
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal(expectedCode, ex.ErrorCode);
                Assert.Equal("23514", ex.SqlState);
            }

            // Reassigning openAudit -> closedAudit must fail across all collections
            await AssertReassignBlockedAsync("AUDIT_CLOSED_CHECKLIST_IMMUTABLE", async db => (await db.AuditChecklistAssessments.FirstAsync(x => x.AuditId == openAuditId)).AuditId = closedAuditId);
            await AssertReassignBlockedAsync("AUDIT_CLOSED_CHECKLIST_IMMUTABLE", async db => (await db.AuditChecklistEvidenceSlotObservations.FirstAsync(x => x.AuditId == openAuditId)).AuditId = closedAuditId);
            await AssertReassignBlockedAsync("AUDIT_CLOSED_CHECKLIST_IMMUTABLE", async db => (await db.AuditChecklistEvidenceLinks.FirstAsync(x => x.AuditId == openAuditId)).AuditId = closedAuditId);
            await AssertReassignBlockedAsync("AUDIT_CLOSED_CHECKLIST_IMMUTABLE", async db => (await db.AuditFindings.FirstAsync(x => x.AuditId == openAuditId)).AuditId = closedAuditId);
            await AssertReassignBlockedAsync("AUDIT_CLOSED_CHECKLIST_IMMUTABLE", async db => (await db.OfficialAuditReportRecommendations.FirstAsync(x => x.AuditId == openAuditId)).AuditId = closedAuditId);
            await AssertReassignBlockedAsync("AUDIT_CLOSED_CHECKLIST_IMMUTABLE", async db => (await db.AuditScopeClassifications.FirstAsync(x => x.AuditId == openAuditId)).AuditId = closedAuditId);
            await AssertReassignBlockedAsync("AUDIT_CLOSED_CHECKLIST_IMMUTABLE", async db => (await db.QualityPolicyAuditLinks.FirstAsync(x => x.AuditId == openAuditId)).AuditId = closedAuditId);

            // Reassigning openAudit -> finalizedAudit must fail
            await AssertReassignBlockedAsync("POST_FINALIZATION_CHECKLIST_IMMUTABLE", async db => (await db.AuditChecklistAssessments.FirstAsync(x => x.AuditId == openAuditId)).AuditId = finalizedAuditId);
            await AssertReassignBlockedAsync("POST_FINALIZATION_CHECKLIST_IMMUTABLE", async db => (await db.AuditChecklistEvidenceSlotObservations.FirstAsync(x => x.AuditId == openAuditId)).AuditId = finalizedAuditId);

            // Reassigning closedAudit -> openAudit must fail
            await AssertReassignBlockedAsync("AUDIT_CLOSED_CHECKLIST_IMMUTABLE", async db => (await db.AuditChecklistAssessments.FirstAsync(x => x.AuditId == closedAuditId)).AuditId = openAuditId);

            // Verify persisted state on disk remained completely untouched
            using (var spVerify = BuildProvider(root))
            {
                await spVerify.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = spVerify.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                Assert.Single(db.AuditChecklistAssessments, x => x.AuditId == openAuditId);
                Assert.Single(db.AuditChecklistAssessments, x => x.AuditId == closedAuditId);
                Assert.Empty(db.AuditChecklistAssessments.Where(x => x.AuditId == finalizedAuditId));
            }
        }

        [Fact]
        public async Task RemediationC_GenuinePreparedWalCrash_RestoresPreTransactionState_AndIsIdempotent()
        {
            var root = CreateTempRoot();
            Guid auditId, chkId, qId, evItemId, assessId;

            // 1. Seed valid pre-transaction committed state
            using (var sp1 = BuildProvider(root))
            {
                await sp1.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp1.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();

                var unitId = Guid.NewGuid();
                var stdId = Guid.NewGuid();
                chkId = Guid.NewGuid();
                var domId = Guid.NewGuid();
                qId = Guid.NewGuid();
                evItemId = Guid.NewGuid();
                auditId = Guid.NewGuid();
                assessId = Guid.NewGuid();

                db.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", UnitType = "Unit", IsActive = true });
                db.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آ", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
                db.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chkId, ChecklistCode = "ZU_BOOK", Version = "1.0", TitleAr = "1", TitleEn = "V1", Status = "Approved", IsActive = true });
                db.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain { Id = domId, ChecklistId = chkId, DomainCode = "A01", DomainScope = "Shared", SequenceOrder = 1, TitleAr = "م" });
                db.InstitutionalChecklistQuestions.Add(new InstitutionalChecklistQuestion { Id = qId, DomainId = domId, QuestionCode = "A01-Q01", SequenceInDomain = 1, SequenceGlobal = 1, QuestionTextAr = "س" });
                db.InstitutionalRequiredEvidenceItems.Add(new InstitutionalRequiredEvidenceItem { Id = evItemId, DomainId = domId, EvidenceCode = "A01-E01", SequenceInDomain = 1, EvidenceNameAr = "د" });
                var auditC = new Audit { Id = auditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
                db.Audits.Add(auditC);
                await db.SaveChangesAsync();
                auditC.CurrentStatus = "Assessment";
                db.AuditChecklistAssessments.Add(new AuditChecklistAssessment { Id = assessId, AuditId = auditId, ChecklistId = chkId, ChecklistVersion = "1.0", QuestionId = qId, AssessmentStatus = "مطابق" });
                await db.SaveChangesAsync();
            }

            // 2. Simulate crash right after writing Prepared WAL journal
            using (var sp2 = BuildProvider(root, opts => opts.SimulateCrashBeforeCommitCompletion = true))
            {
                await sp2.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp2.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                (await db.AuditChecklistAssessments.FirstAsync(a => a.Id == assessId)).AssessmentStatus = "غير مطابق";
                db.AuditChecklistEvidenceSlotObservations.Add(new AuditChecklistEvidenceSlotObservation { Id = Guid.NewGuid(), AuditId = auditId, RequiredEvidenceItemId = evItemId, SlotCondition = "Submitted" });
                await Assert.ThrowsAsync<IOException>(() => db.SaveChangesAsync());
            }

            // Verify Prepared WAL journal actually exists on disk before restart
            var journalDirs = Directory.GetDirectories(Path.Combine(root, "journal"), "tx-*");
            Assert.Single(journalDirs);
            Assert.Contains("\"Prepared\"", await File.ReadAllTextAsync(Path.Combine(journalDirs[0], "meta.json")));

            // 3. Restart store through normal EnsureInitializedAsync -> WAL recovery + FixupNavigations + InspectIntegrity
            using (var sp3 = BuildProvider(root))
            {
                var store3 = sp3.GetRequiredService<IJsonStore>();
                await store3.EnsureInitializedAsync();
                Assert.True(store3.IsInitialized);
                Assert.Equal("Verified", store3.Manifest.IntegrityVerificationStatus);
                Assert.Empty(Directory.GetDirectories(Path.Combine(root, "journal"), "tx-*"));
                Assert.Single(Directory.GetFiles(Path.Combine(root, "transactions"), "*.rolledback.json"));

                using var scope3 = sp3.CreateScope();
                var db3 = scope3.ServiceProvider.GetRequiredService<IsoDbContext>();
                Assert.Equal("مطابق", (await db3.AuditChecklistAssessments.FirstAsync(a => a.Id == assessId)).AssessmentStatus);
                Assert.Empty(db3.AuditChecklistEvidenceSlotObservations);
            }

            // 4. Restart again to verify idempotency
            using (var sp4 = BuildProvider(root))
            {
                var store4 = sp4.GetRequiredService<IJsonStore>();
                await store4.EnsureInitializedAsync();
                Assert.True(store4.IsInitialized);
                using var scope4 = sp4.CreateScope();
                var db4 = scope4.ServiceProvider.GetRequiredService<IsoDbContext>();
                Assert.Equal("مطابق", (await db4.AuditChecklistAssessments.FirstAsync(a => a.Id == assessId)).AssessmentStatus);
                Assert.Empty(db4.AuditChecklistEvidenceSlotObservations);
            }
        }

        [Fact]
        public async Task RemediationD_FinalizedSnapshot_ValidNoChecklistSucceeds_AndMissingChecklistIdOnBoundAuditFailsClosed()
        {
            var root = CreateTempRoot();
            Guid userId, unitId, stdId, chkId, unboundAuditId, boundAuditId;

            using (var sp = BuildProvider(root))
            {
                await sp.GetRequiredService<IJsonStore>().EnsureInitializedAsync();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();

                userId = Guid.NewGuid();
                unitId = Guid.NewGuid();
                stdId = Guid.NewGuid();
                chkId = Guid.NewGuid();
                unboundAuditId = Guid.NewGuid();
                boundAuditId = Guid.NewGuid();

                db.Users.Add(new User { Id = userId, Username = "qm.d", Email = "qm.d@zu.edu.jo", FullNameAr = "م", FullNameEn = "QM", IsActive = true });
                db.OrganizationalUnits.Add(new OrganizationalUnit { Id = unitId, Code = "HEALTH_CENTER", NameAr = "م", NameEn = "HC", UnitType = "Unit", IsActive = true });
                db.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "آ", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
                db.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig { ConfigKey = "ACTIVE_ACADEMIC_CYCLE", ConfigValue = "2026/2027", IsActive = true });
                db.InstitutionalChecklists.Add(new InstitutionalChecklist { Id = chkId, ChecklistCode = "ZU_BOOK", Version = "1.0", TitleAr = "1", TitleEn = "V1", Status = "Approved", IsActive = true });

                var unboundAudit = new Audit { Id = unboundAuditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = null, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
                var boundAudit = new Audit { Id = boundAuditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, InstitutionalChecklistId = chkId, CurrentStatus = "Draft", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1) };
                db.Audits.Add(unboundAudit);
                db.Audits.Add(boundAudit);
                await db.SaveChangesAsync();
                unboundAudit.CurrentStatus = "ReadyForClosure";
                boundAudit.CurrentStatus = "ReadyForClosure";

                // Valid Finalized report with no checklist on an unbound audit
                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(unboundAuditId, userId));
                db.OfficialAuditReports.Add(new OfficialAuditReport
                {
                    Id = Guid.NewGuid(), AuditId = unboundAuditId, ReportNumber = "RPT-NOCHK", ReportStatus = "Finalized",
                    ChecklistId = null, ChecklistVersion = null, ContentSha256 = new string('a', 64),
                    SnapshotPayloadJson = BuildFinalizedSnapshotJson(null, null)
                });
                await db.SaveChangesAsync();

                // Missing ChecklistId on a checklist-bound audit must fail closed
                db.AuditAuthorizationGates.Add(MakeAuthorizedGate(boundAuditId, userId));
                db.OfficialAuditReports.Add(new OfficialAuditReport
                {
                    Id = Guid.NewGuid(), AuditId = boundAuditId, ReportNumber = "RPT-BOUND-NULL", ReportStatus = "Finalized",
                    ChecklistId = null, ChecklistVersion = null, ContentSha256 = new string('b', 64),
                    SnapshotPayloadJson = BuildFinalizedSnapshotJson(null, null)
                });
                var ex = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("FINALIZED_REPORT_METADATA_MISMATCH", ex.ErrorCode);
                Assert.Equal("23514", ex.SqlState);
            }
        }
    }
}
