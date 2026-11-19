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
    /// DEV-09 Adversarial & Offline Unit Tests verifying:
    /// - Exact active academic cycle enforcement (2026/2027) and fail-closed config handling.
    /// - Rejection of syntactically plausible but unattested/unprovenanced references (ZU26AUDIT01, QA2026HC01, UNIV26AUTH01).
    /// - Four-stage provenance lifecycle + immutable revision history + honest external-verification disclosure.
    /// - Post-finalization freeze of gate & snapshot binding across report assembly, PDF, and DOCX exports.
    /// </summary>
    public class Dev09AuthorizationProvenanceTests : IDisposable
    {
        private readonly string _tempRoot;

        public Dev09AuthorizationProvenanceTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "zu_dev09_unit_" + Guid.NewGuid().ToString("N"));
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
            AuditReportService ReportSvc) BuildServiceGraph(InstitutionalAuthorizationSettings? authSettings = null)
        {
            var db = new InMemoryIsoDbContext();
            var storage = new LocalFileSystemStorageProvider(
                Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot }),
                NullLogger<LocalFileSystemStorageProvider>.Instance);
            var fileVal = new FileValidator(
                Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot, MaxFileSizeBytes = 10 * 1024 * 1024 }),
                NullLogger<FileValidator>.Instance);
            var compliance = new InstitutionalCompliancePolicy(Options.Create(new InstitutionalCompliancePolicyOptions()));
            var authOpts = authSettings != null ? Options.Create(authSettings) : null;

            var auditSvc = new AuditService(db, compliance, authOpts);
            var checklistSvc = new InstitutionalChecklistService(db, authOpts);
            var policySvc = new PolicyService(db, storage, fileVal, NullLogger<PolicyService>.Instance);
            var aiSvc = new AiAdvisoryService(db, new StubOfflineAiClient(), storage, policySvc, Options.Create(new V1WorkspaceSettings { StorageRootPath = _tempRoot }));
            var reportSvc = new AuditReportService(db, auditSvc, policySvc, aiSvc, compliance, checklistSvc, authOpts);
            return (db, auditSvc, checklistSvc, reportSvc);
        }

        private static UpdateAuditAuthorizationGateRequest ValidHealthCenterGateRequest(string refCode = "ZU-PRG-2026-001", string cycle = "2026/2027") => new()
        {
            AuthorizationStatus = "AuthorizedByReference",
            ProgrammeReferenceCode = refCode,
            CycleLabel = cycle,
            ApplicableUnitCode = "HEALTH_CENTER",
            IssuingAuthority = "Deanship of Academic Development & Quality Assurance",
            DocumentTitle = "Official Annual Audit Programme Decree 2026/2027",
            IssueDate = new DateTime(2026, 10, 15),
            SourceDocumentId = $"DEC-{refCode}",
            SourceDocumentSha256 = new string('a', 64),
            QmAttestationConfirmed = true,
            AttestationStatement = $"Quality Manager internal attestation verifying document DEC-{refCode} for cycle {cycle} and unit HEALTH_CENTER.",
            Notes = "Verified against official signed archive copy."
        };

        [Fact]
        public async Task FailClosed_WhenActiveAcademicCycleConfigIsMissing_Inactive_Historical_OrMismatched()
        {
            // 1. Missing DB config + null settings -> fail closed
            {
                var (db, _, checklistSvc, _) = BuildServiceGraph();
                db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);
                db.Store.InstitutionalCycleConfigs.Clear();

                var dbAuditSvc = new AuditService(db);
                var created = await dbAuditSvc.CreateAuditAsync(new CreateAuditRequest
                {
                    OrganizationalUnitId = hcUnitId,
                    IsoStandardId = stdId,
                    StartDate = DateTime.UtcNow.AddDays(-1),
                    EndDate = DateTime.UtcNow.AddDays(5),
                    LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
                }, qmId);

                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    checklistSvc.UpdateAuthorizationGateAsync(created.Id, ValidHealthCenterGateRequest(), qmId));
                Assert.Equal(AuditTransitionErrorCodes.AuditAuthorizationRequired, ex.ErrorCode);
            }

            // 2. Misconfigured settings values (empty, historical 2025/2026, malformed, future mismatch 2027/2028) -> fail closed
            foreach (var badConfiguredCycle in new[] { "", "   ", "2025/2026", "2024/2025", "2026-2027", "2027/2028", "BAD" })
            {
                var (db, auditSvc, checklistSvc, _) = BuildServiceGraph(new InstitutionalAuthorizationSettings { ActiveAcademicCycle = badConfiguredCycle });
                db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);
                var created = await auditSvc.CreateAuditAsync(new CreateAuditRequest
                {
                    OrganizationalUnitId = hcUnitId,
                    IsoStandardId = stdId,
                    StartDate = DateTime.UtcNow.AddDays(-1),
                    EndDate = DateTime.UtcNow.AddDays(5),
                    LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
                }, qmId);

                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    checklistSvc.UpdateAuthorizationGateAsync(created.Id, ValidHealthCenterGateRequest(), qmId));
                Assert.Equal(AuditTransitionErrorCodes.AuditAuthorizationRequired, ex.ErrorCode);
            }
        }

        [Fact]
        public async Task RejectsSyntacticallyPlausibleReferences_WithoutFullProvenanceAndExplicitQmAttestation()
        {
            var (db, auditSvc, checklistSvc, reportSvc) = BuildServiceGraph(new InstitutionalAuthorizationSettings { ActiveAcademicCycle = "2026/2027" });
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);
            var audit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            // Plausible-looking codes MUST NOT grant AuthorizedByReference without supporting provenance + attestation
            foreach (var candidateRef in new[] { "ZU26AUDIT01", "QA2026HC01", "UNIV26AUTH01" })
            {
                var ex = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    checklistSvc.UpdateAuthorizationGateAsync(audit.Id, new UpdateAuditAuthorizationGateRequest
                    {
                        AuthorizationStatus = "AuthorizedByReference",
                        ProgrammeReferenceCode = candidateRef,
                        CycleLabel = "2026/2027"
                    }, qmId));
                Assert.Equal(AuditTransitionErrorCodes.AuditAuthorizationRequired, ex.ErrorCode);
            }

            // Missing QmAttestationConfirmed even when doc metadata is complete -> REJECTED!
            var noAttestReq = ValidHealthCenterGateRequest("ZU26AUDIT01");
            noAttestReq.QmAttestationConfirmed = false;
            await Assert.ThrowsAsync<TransitionValidationException>(() =>
                checklistSvc.UpdateAuthorizationGateAsync(audit.Id, noAttestReq, qmId));

            // Missing IssuingAuthority -> REJECTED!
            var noAuthReq = ValidHealthCenterGateRequest("QA2026HC01");
            noAuthReq.IssuingAuthority = null;
            await Assert.ThrowsAsync<TransitionValidationException>(() =>
                checklistSvc.UpdateAuthorizationGateAsync(audit.Id, noAuthReq, qmId));

            // Wrong Unit Scope -> AuditScopeException!
            var wrongUnitReq = ValidHealthCenterGateRequest("UNIV26AUTH01");
            wrongUnitReq.ApplicableUnitCode = "MEDICAL_FACULTY";
            await Assert.ThrowsAsync<AuditScopeException>(() =>
                checklistSvc.UpdateAuthorizationGateAsync(audit.Id, wrongUnitReq, qmId));

            // Invalid SHA-256 -> ArgumentException!
            var badShaReq = ValidHealthCenterGateRequest("ZU26AUDIT01");
            badShaReq.SourceDocumentSha256 = "not-valid-hex";
            await Assert.ThrowsAsync<ArgumentException>(() =>
                checklistSvc.UpdateAuthorizationGateAsync(audit.Id, badShaReq, qmId));

            // Report finalization must STILL be blocked!
            var finEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                reportSvc.FinalizeOfficialReportAsync(audit.Id, new FinalizeOfficialReportRequest(), qmId));
            Assert.Equal(AuditTransitionErrorCodes.AuditAuthorizationRequired, finEx.ErrorCode);
        }

        [Fact]
        public async Task ExactAcademicCycleEnforcement_RejectsWrongCyclesAndFormattingVariants()
        {
            var (db, auditSvc, checklistSvc, _) = BuildServiceGraph(new InstitutionalAuthorizationSettings { ActiveAcademicCycle = "2026/2027" });
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);
            var audit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            foreach (var badCycle in new[]
            {
                null, "", "   ",
                "2025/2026", "2024/2025", "2027/2028",
                "2026-2027", "2025-2026", " 2026 / 2027 ",
                "2026", "abc/def", "2026/2028"
            })
            {
                var req = ValidHealthCenterGateRequest("ZU-PRG-2026-CYCLE", badCycle!);
                await Assert.ThrowsAsync<TransitionValidationException>(() =>
                    checklistSvc.UpdateAuthorizationGateAsync(audit.Id, req, qmId));
            }
        }

        [Fact]
        public async Task StagedProvenanceWorkflow_AppendOnlyHistory_PostFinalizationFreeze_AndHonestExports()
        {
            var (db, auditSvc, checklistSvc, reportSvc) = BuildServiceGraph(new InstitutionalAuthorizationSettings { ActiveAcademicCycle = "2026/2027" });
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);
            var audit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            // Stage 1: Reference entered, pending supporting evidence
            var stage1 = await checklistSvc.UpdateAuthorizationGateAsync(audit.Id, new UpdateAuditAuthorizationGateRequest
            {
                AuthorizationStatus = "PendingCurrentAuthorization",
                ProgrammeReferenceCode = "ZU-PRG-2026-HC01",
                CycleLabel = "2026/2027",
                Notes = "Initial reference draft"
            }, qmId);
            Assert.Equal("PendingCurrentAuthorization", stage1.AuthorizationStatus);
            Assert.Equal("ReferenceEnteredPendingEvidence", stage1.ProvenanceStatus);
            Assert.Equal(1, stage1.RevisionNumber);
            Assert.False(stage1.ExternalVerificationSupported);
            Assert.Contains("QM-attested document reference", stage1.VerificationDisclosureEn);
            Assert.Contains("ربط تحقق خارجي", stage1.VerificationDisclosureAr);

            // Stage 2: Supporting document recorded, pending QM attestation
            var stage2 = await checklistSvc.UpdateAuthorizationGateAsync(audit.Id, new UpdateAuditAuthorizationGateRequest
            {
                AuthorizationStatus = "PendingCurrentAuthorization",
                ProgrammeReferenceCode = "ZU-PRG-2026-HC01",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                IssuingAuthority = "Deanship of Academic Development & Quality Assurance",
                DocumentTitle = "Signed Annual Audit Programme Decree #12",
                IssueDate = new DateTime(2026, 10, 12),
                SourceDocumentId = "DEC-2026-12",
                Notes = "Attached supporting decree metadata"
            }, qmId);
            Assert.Equal("PendingCurrentAuthorization", stage2.AuthorizationStatus);
            Assert.Equal("SupportingDocumentRecordedPendingAttestation", stage2.ProvenanceStatus);
            Assert.Equal(2, stage2.RevisionNumber);

            // Stage 2 still blocks formal Finalize!
            await Assert.ThrowsAsync<TransitionValidationException>(() =>
                reportSvc.FinalizeOfficialReportAsync(audit.Id, new FinalizeOfficialReportRequest(), qmId));

            // Stage 3: Explicit QM attestation -> AuthorizedByReference + QmAttestedWithSupportingDocument
            var stage3 = await checklistSvc.UpdateAuthorizationGateAsync(audit.Id, ValidHealthCenterGateRequest("ZU-PRG-2026-HC01", "2026/2027"), qmId);
            Assert.Equal("AuthorizedByReference", stage3.AuthorizationStatus);
            Assert.Equal("QmAttestedWithSupportingDocument", stage3.ProvenanceStatus);
            Assert.Equal(3, stage3.RevisionNumber);

            var history = await checklistSvc.GetAuthorizationGateHistoryAsync(audit.Id);
            Assert.Equal(3, history.Count);
            Assert.Equal(3, history[0].RevisionNumber);
            Assert.Equal("PendingCurrentAuthorization", history[0].PreviousAuthorizationStatus);
            Assert.Equal("AuthorizedByReference", history[0].NewAuthorizationStatus);
            Assert.Equal("SupportingDocumentRecordedPendingAttestation", history[0].PreviousProvenanceStatus);
            Assert.Equal("QmAttestedWithSupportingDocument", history[0].NewProvenanceStatus);

            // Finalize official report -> freezes snapshot on OfficialAuditReport
            var finalized = await reportSvc.FinalizeOfficialReportAsync(audit.Id, new FinalizeOfficialReportRequest
            {
                AuditType = "Periodic",
                ComplianceLevel = "PartiallyCompliant",
                InstitutionalRating = "مقبول",
                RiskLevel = "Medium"
            }, qmId);
            Assert.Equal("Finalized", finalized.ReportStatus);
            Assert.Equal("QmAttestedWithSupportingDocument", finalized.Section1GeneralInfo.AuthorizationProvenanceStatus);
            Assert.Equal("2026/2027", finalized.Section1GeneralInfo.AuthorizationCycleLabel);
            Assert.Equal("QmAttestedWithSupportingDocument", finalized.ChecklistAppendix?.AuthorizationProvenanceStatus);

            var persistedReport = db.Store.OfficialAuditReports.Single(r => r.AuditId == audit.Id);
            Assert.Equal("ZU-PRG-2026-HC01", persistedReport.AuthorizationRefSnapshot);
            Assert.Equal("2026/2027", persistedReport.AuthorizationCycleSnapshot);
            Assert.Equal("HEALTH_CENTER", persistedReport.AuthorizationUnitSnapshot);
            Assert.Equal("QmAttestedWithSupportingDocument", persistedReport.AuthorizationProvenanceSnapshot);

            // Post-finalization freeze: ANY change to gate (even notes or another ref!) MUST FAIL!
            var freezeEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                checklistSvc.UpdateAuthorizationGateAsync(audit.Id, ValidHealthCenterGateRequest("ZU-PRG-2026-TAMPER", "2026/2027"), qmId));
            Assert.Equal(AuditTransitionErrorCodes.AuditAuthorizationRequired, freezeEx.ErrorCode);

            // PDF & DOCX export succeed and include provenance & disclosure notice
            var pdf = await reportSvc.ExportOfficialReportAsync(audit.Id, "pdf", ReportExportLanguage.Bilingual, qmId);
            Assert.True(pdf.Content.Length > 1000);
            var docx = await reportSvc.ExportOfficialReportAsync(audit.Id, "docx", ReportExportLanguage.En, qmId);
            Assert.True(docx.Content.Length > 1000);
        }

        [Fact]
        public void Dev09_MigrationAndRollbackScripts_ArePresent_Transactional_AndLexicallySafe()
        {
            var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var migrationPath = Path.Combine(repoRoot, "database", "migrations", "DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql");
            var rollbackPath = Path.Combine(repoRoot, "database", "migrations", "DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_ROLLBACK.sql");
            var dev091MigrationPath = Path.Combine(repoRoot, "database", "migrations", "DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql");
            var dev091RollbackPath = Path.Combine(repoRoot, "database", "migrations", "DEV09_1_PROVENANCE_BOUNDARY_HARDENING_ROLLBACK.sql");

            Assert.True(File.Exists(migrationPath), $"Missing DEV-09 migration script at {migrationPath}");
            Assert.True(File.Exists(rollbackPath), $"Missing DEV-09 rollback script at {rollbackPath}");
            Assert.True(File.Exists(dev091MigrationPath), $"Missing DEV-09.1 migration script at {dev091MigrationPath}");
            Assert.True(File.Exists(dev091RollbackPath), $"Missing DEV-09.1 rollback script at {dev091RollbackPath}");

            var migrationSql = File.ReadAllText(migrationPath);
            var rollbackSql = File.ReadAllText(rollbackPath);
            var dev091MigrationSql = File.ReadAllText(dev091MigrationPath);
            var dev091RollbackSql = File.ReadAllText(dev091RollbackPath);

            SqlPayloadLexicalScanner.ScanAndValidate(migrationSql);
            SqlPayloadLexicalScanner.ScanAndValidate(rollbackSql);
            SqlPayloadLexicalScanner.ScanAndValidate(dev091MigrationSql);
            SqlPayloadLexicalScanner.ScanAndValidate(dev091RollbackSql);

            Assert.Contains("BEGIN;", migrationSql);
            Assert.Contains("COMMIT;", migrationSql);
            Assert.Contains("institutional_cycle_config", migrationSql);
            Assert.Contains("fn_dev09_get_active_academic_cycle", migrationSql);
            Assert.Contains("audit_authorization_gate_events", migrationSql);
            Assert.Contains("trg_dev09_prevent_gate_event_mutation", migrationSql);
            Assert.Contains("trg_dev09_enforce_auth_gate_invariants", migrationSql);
            Assert.Contains("trg_dev09_prevent_audit_scope_mutation_after_report", migrationSql);
            Assert.Contains("SET search_path = pg_catalog, pg_temp", migrationSql);

            Assert.Contains("BEGIN;", rollbackSql);
            Assert.Contains("COMMIT;", rollbackSql);
            Assert.Contains("DROP TABLE IF EXISTS public.audit_authorization_gate_events", rollbackSql);
            Assert.Contains("DROP TABLE IF EXISTS public.institutional_cycle_config", rollbackSql);

            Assert.Contains("DEV091_EXTERNAL_VERIFICATION_UNSUPPORTED", dev091MigrationSql);
            Assert.Contains("trg_dev091_prevent_gate_event_truncate", dev091MigrationSql);
            Assert.Contains("REVOKE UPDATE, DELETE, TRUNCATE ON TABLE public.audit_authorization_gate_events FROM PUBLIC", dev091MigrationSql);
            Assert.Contains("BEGIN;", dev091RollbackSql);
            Assert.Contains("COMMIT;", dev091RollbackSql);
        }

        [Fact]
        public async Task Dev091_ExternallyVerified_IsRejectedAsAuthorizingProvenance_AndTerminologyIsExplicit()
        {
            var (db, _, checklistSvc, reportSvc) = BuildServiceGraph();
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcId, out var stdId, out _, out _, out _, out _);

            db.Store.InstitutionalCycleConfigs.Add(new InstitutionalCycleConfig
            {
                ConfigKey = "ACTIVE_ACADEMIC_CYCLE",
                ConfigValue = "2026/2027",
                IsActive = true
            });

            var audit = new Audit
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = hcId,
                IsoStandardId = stdId,
                CurrentStatus = "ReadyForClosure",
                StartDate = DateTime.UtcNow.AddDays(-2),
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = qmId
            };
            db.Store.Audits.Add(audit);

            // Simulate tamper where reserved 'ExternallyVerified' was injected directly into storage
            db.Store.AuditAuthorizationGates.Add(new AuditAuthorizationGate
            {
                Id = Guid.NewGuid(),
                AuditId = audit.Id,
                AuthorizationStatus = "AuthorizedByReference",
                ProvenanceStatus = "ExternallyVerified",
                ProgrammeReferenceCode = "ZU-PRG-2026-EXT",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                IssuingAuthority = "Deanship of Quality Assurance",
                DocumentTitle = "Signed Annual Audit Programme",
                IssueDate = new DateTime(2026, 10, 15),
                SourceDocumentId = "DEC-EXT-01",
                AttestedByUserId = qmId,
                AttestedAtUtc = DateTime.UtcNow,
                AuthorizedByUserId = qmId,
                AuthorizedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();

            var ex = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                reportSvc.FinalizeOfficialReportAsync(audit.Id, new FinalizeOfficialReportRequest(), qmId));
            Assert.Equal(AuditTransitionErrorCodes.AuditAuthorizationRequired, ex.ErrorCode);
            Assert.Contains("ExternallyVerified", ex.Message);

            var ws = await checklistSvc.GetAuditChecklistWorkspaceAsync(audit.Id);
            Assert.False(ws.AuthorizationGate.ExternalVerificationSupported);
            Assert.Contains("QM-attested document reference", ws.AuthorizationGate.VerificationDisclosureEn);
            Assert.Contains("مرجع وثيقة مُقرّ من مدير الجودة", ws.AuthorizationGate.VerificationDisclosureAr);
        }
    }
}
