using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.Migrations;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Storage;
using ZU.IsoSystem.Api.Services.Validation;
using ZU.IsoSystem.Api.Tests.Infrastructure;

namespace ZU.IsoSystem.Api.Tests
{
    /// <summary>
    /// DEV-08 Offline Unit & Governance Regression Tests covering:
    /// - DEFECT DEV08-01: Strict XOR finding attribution (ISO vs Institutional Checklist Question)
    /// - DEFECT DEV08-02: Workstream C Authorization Gate enforcement (Official Report Finalize,
    ///   T-10 Audit Closure, DiagnosticPreAuditOnly immutability, non-placeholder decree codes,
    ///   and historical TOP-0365 / 2025-2026 rejection).
    /// - SQL migration & rollback lexical safety verification.
    /// </summary>
    public class Dev08OperationalReadinessGateTests : IDisposable
    {
        private readonly string _tempRoot;

        public Dev08OperationalReadinessGateTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "zu_dev08_unit_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempRoot))
            {
                try { Directory.Delete(_tempRoot, recursive: true); } catch { }
            }
        }

        private sealed class StubOfflineAiClient : IAiAnalysisClient
        {
            public Task<AiServiceStatusDto> GetHealthAsync(CancellationToken cancellationToken = default)
                => Task.FromResult(new AiServiceStatusDto { Enabled = true, IsOnline = false, AirGapped = true });

            public Task<FastApiAnalyzeAuditResponse?> AnalyzeAuditAsync(FastApiAnalyzeAuditRequest request, CancellationToken cancellationToken = default)
                => Task.FromResult<FastApiAnalyzeAuditResponse?>(null);
        }

        private (
            InMemoryIsoDbContext Db,
            AuditService AuditSvc,
            InstitutionalChecklistService ChecklistSvc,
            AuditReportService ReportSvc) BuildServiceGraph()
        {
            var db = new InMemoryIsoDbContext();
            var storage = new LocalFileSystemStorageProvider(
                Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot }),
                NullLogger<LocalFileSystemStorageProvider>.Instance);
            var fileVal = new FileValidator(
                Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot, MaxFileSizeBytes = 10 * 1024 * 1024 }),
                NullLogger<FileValidator>.Instance);
            var compliance = new InstitutionalCompliancePolicy(Options.Create(new InstitutionalCompliancePolicyOptions()));
            var auditSvc = new AuditService(db, compliance);
            var checklistSvc = new InstitutionalChecklistService(db);
            var policySvc = new PolicyService(db, storage, fileVal, NullLogger<PolicyService>.Instance);
            var aiSvc = new AiAdvisoryService(db, new StubOfflineAiClient(), storage, policySvc, Options.Create(new V1WorkspaceSettings { StorageRootPath = _tempRoot }));
            var reportSvc = new AuditReportService(db, auditSvc, policySvc, aiSvc, compliance, checklistSvc);
            return (db, auditSvc, checklistSvc, reportSvc);
        }

        [Fact]
        public async Task Dev08_01_StrictXorFindingAttribution_RejectsDualSourceAndPreservesExistingIsoFindingOnCrossLink()
        {
            var (db, auditSvc, checklistSvc, _) = BuildServiceGraph();
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out var req1Id, out _, out _);

            var audit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-2),
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            var ws = await checklistSvc.GetAuditChecklistWorkspaceAsync(audit.Id);
            var h01Q = ws.Domains.Single(d => d.DomainCode == "H01").Questions.First();

            // 1. LogAuditFindingAsync rejects setting BOTH IsoRequirementId AND ChecklistQuestionId
            var dualEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                auditSvc.LogAuditFindingAsync(audit.Id, new LogAuditFindingRequest
                {
                    IsoRequirementId = req1Id,
                    ChecklistQuestionId = h01Q.QuestionId,
                    FindingType = "NonConformance",
                    Description = "Dual source finding attempt must be rejected under DEV-08 XOR rule."
                }, qmId));
            Assert.Equal(AuditTransitionErrorCodes.InvalidFindingRelationship, dualEx.ErrorCode);

            // 2. CreateFindingForQuestionAsync rejects non-empty OptionalIsoRequirementId
            await Assert.ThrowsAsync<ArgumentException>(() =>
                checklistSvc.CreateFindingForQuestionAsync(audit.Id, h01Q.QuestionId, new CreateChecklistQuestionFindingRequest
                {
                    FindingType = "Observation",
                    Description = "Checklist question finding with forbidden ISO requirement mixing.",
                    OptionalIsoRequirementId = req1Id
                }, qmId));

            // 3. Log valid ISO-only finding, then cross-link via LinkExistingFindingToQuestionAsync:
            //    Link table receives row while audit_findings.ChecklistQuestionId MUST stay null!
            var isoFinding = await auditSvc.LogAuditFindingAsync(audit.Id, new LogAuditFindingRequest
            {
                IsoRequirementId = req1Id,
                ChecklistQuestionId = null,
                FindingType = "Observation",
                Description = "Pure ISO normative clause observation linked cleanly for reference."
            }, qmId);

            await checklistSvc.LinkExistingFindingToQuestionAsync(audit.Id, h01Q.QuestionId, new LinkExistingFindingToChecklistQuestionRequest
            {
                FindingId = isoFinding.Id,
                Notes = "Cross-reference note only"
            }, qmId);

            var persistedFinding = db.Store.AuditFindings.Single(f => f.Id == isoFinding.Id);
            Assert.Equal(req1Id, persistedFinding.IsoRequirementId);
            Assert.Null(persistedFinding.ChecklistQuestionId);
            Assert.Single(db.Store.AuditChecklistFindingLinks, l => l.AuditFindingId == isoFinding.Id && l.QuestionId == h01Q.QuestionId);
        }

        [Fact]
        public async Task Dev08_02_AuthorizationGate_BlocksPendingAndDiagnosticCompletion_RejectsPlaceholders_AndLocksDiagnosticMode()
        {
            var (db, auditSvc, checklistSvc, reportSvc) = BuildServiceGraph();
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var audit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-5),
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            // Place audit at ReadyForClosure directly in InMemory store to test T-10 and Report Finalize gates
            db.Store.Audits.Single(a => a.Id == audit.Id).CurrentStatus = "ReadyForClosure";
            await db.SaveChangesAsync();

            // 1. Default PendingCurrentAuthorization blocks Finalize AND T-10 Closure (Preview remains allowed!)
            var previewPending = await reportSvc.BuildOfficialReportAsync(audit.Id, qmId);
            Assert.Equal("DraftPreview", previewPending.ReportStatus);

            var finalizePendingEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                reportSvc.FinalizeOfficialReportAsync(audit.Id, new FinalizeOfficialReportRequest(), qmId));
            Assert.Equal(AuditTransitionErrorCodes.AuditAuthorizationRequired, finalizePendingEx.ErrorCode);

            var closePendingEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                auditSvc.TransitionAuditAsync(audit.Id, new TransitionAuditRequest
                {
                    ToStatus = "Closed",
                    ClosureSummary = "Attempt closure without current programme authorization.",
                    FinalComplianceRating = "Compliant",
                    IdempotencyKey = "DEV08-CLOSE-PENDING"
                }, qmId));
            Assert.Equal(AuditTransitionErrorCodes.AuditAuthorizationRequired, closePendingEx.ErrorCode);

            // 2. Reject trivial placeholders / short tokens / 2025-2026 variants on AuthorizedByReference
            foreach (var badRef in new[] { "PENDING", "TBD", "N/A", "TEST", "123456", "ABCDEF", "top 0365", "Z-1" })
            {
                var ex = await Record.ExceptionAsync(() =>
                    checklistSvc.UpdateAuthorizationGateAsync(audit.Id, new UpdateAuditAuthorizationGateRequest
                    {
                        AuthorizationStatus = "AuthorizedByReference",
                        ProgrammeReferenceCode = badRef,
                        CycleLabel = "2026/2027",
                        ApplicableUnitCode = "HEALTH_CENTER",
                        IssuingAuthority = "Quality Assurance Council",
                        DocumentTitle = "Test Placeholder Check Charter",
                        IssueDate = new DateTime(2026, 10, 1),
                        SourceDocumentId = "DOC-TEST-CHK",
                        QmAttestationConfirmed = true,
                        AttestationStatement = "Testing rejection of placeholder reference tokens."
                    }, qmId));
                Assert.NotNull(ex);
                Assert.True(ex is ArgumentException || ex is TransitionValidationException, $"Unexpected exception type: {ex.GetType().Name}");
            }

            // 3. Put audit into DiagnosticPreAuditOnly -> blocks Finalize, blocks T-10 Closure, AND blocks silent promotion!
            var diagGate = await checklistSvc.UpdateAuthorizationGateAsync(audit.Id, new UpdateAuditAuthorizationGateRequest
            {
                AuthorizationStatus = "DiagnosticPreAuditOnly",
                Notes = "Pre-audit baseline gap assessment without 2026/2027 decree"
            }, qmId);
            Assert.Equal("DiagnosticPreAuditOnly", diagGate.AuthorizationStatus);

            var finalizeDiagEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                reportSvc.FinalizeOfficialReportAsync(audit.Id, new FinalizeOfficialReportRequest(), qmId));
            Assert.Equal(AuditTransitionErrorCodes.AuditAuthorizationRequired, finalizeDiagEx.ErrorCode);

            var closeDiagEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                auditSvc.TransitionAuditAsync(audit.Id, new TransitionAuditRequest
                {
                    ToStatus = "Closed",
                    ClosureSummary = "Attempt closing diagnostic pre-audit as formal audit.",
                    FinalComplianceRating = "Compliant",
                    IdempotencyKey = "DEV08-CLOSE-DIAG"
                }, qmId));
            Assert.Equal(AuditTransitionErrorCodes.AuditAuthorizationRequired, closeDiagEx.ErrorCode);

            var promoteDiagEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                checklistSvc.UpdateAuthorizationGateAsync(audit.Id, new UpdateAuditAuthorizationGateRequest
                {
                    AuthorizationStatus = "AuthorizedByReference",
                    ProgrammeReferenceCode = "ZU-PRG-2026-PROMOTE",
                    CycleLabel = "2026/2027",
                    ApplicableUnitCode = "HEALTH_CENTER",
                    IssuingAuthority = "Quality Assurance Council",
                    DocumentTitle = "Diagnostic Promotion Test Decree",
                    IssueDate = new DateTime(2026, 10, 1),
                    SourceDocumentId = "DEC-DIAG-TRY",
                    QmAttestationConfirmed = true,
                    AttestationStatement = "Attempted silent promotion from diagnostic pre-audit."
                }, qmId));
            Assert.Equal(AuditTransitionErrorCodes.AuditAuthorizationRequired, promoteDiagEx.ErrorCode);

            // Updating diagnostic notes while remaining DiagnosticPreAuditOnly is allowed
            var updatedDiag = await checklistSvc.UpdateAuthorizationGateAsync(audit.Id, new UpdateAuditAuthorizationGateRequest
            {
                AuthorizationStatus = "DiagnosticPreAuditOnly",
                Notes = "Updated diagnostic note"
            }, qmId);
            Assert.Equal("DiagnosticPreAuditOnly", updatedDiag.AuthorizationStatus);
        }

        [Fact]
        public void Dev08_MigrationAndRollbackScripts_ArePresent_Transactional_AndLexicallySafe()
        {
            var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var migrationPath = Path.Combine(repoRoot, "database", "migrations", "DEV08_OPERATIONAL_READINESS_AND_GATE_MIGRATION.sql");
            var rollbackPath = Path.Combine(repoRoot, "database", "migrations", "DEV08_OPERATIONAL_READINESS_AND_GATE_ROLLBACK.sql");

            Assert.True(File.Exists(migrationPath), $"Missing migration script at {migrationPath}");
            Assert.True(File.Exists(rollbackPath), $"Missing rollback script at {rollbackPath}");

            var migrationSql = File.ReadAllText(migrationPath);
            var rollbackSql = File.ReadAllText(rollbackPath);

            SqlPayloadLexicalScanner.ScanAndValidate(migrationSql);
            SqlPayloadLexicalScanner.ScanAndValidate(rollbackSql);

            Assert.Contains("BEGIN;", migrationSql);
            Assert.Contains("COMMIT;", migrationSql);
            Assert.Contains("(iso_requirement_id IS NOT NULL) <> (checklist_question_id IS NOT NULL)", migrationSql);
            Assert.Contains("chk_audit_auth_gate_no_historical_cycle", migrationSql);
            Assert.Contains("chk_audit_auth_gate_ref_required", migrationSql);
            Assert.Contains("trg_audit_auth_gate_no_diagnostic_promotion", migrationSql);
            Assert.Contains("trg_official_report_require_authorized_gate", migrationSql);
            Assert.Contains("trg_audit_closure_require_authorized_gate", migrationSql);
            Assert.Contains("SET search_path = pg_catalog, pg_temp", migrationSql);

            Assert.Contains("BEGIN;", rollbackSql);
            Assert.Contains("COMMIT;", rollbackSql);
            Assert.Contains("DROP TRIGGER IF EXISTS trg_audit_closure_require_authorized_gate", rollbackSql);
        }
    }
}
