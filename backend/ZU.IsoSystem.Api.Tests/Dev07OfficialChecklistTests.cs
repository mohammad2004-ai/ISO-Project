using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.Migrations;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Reporting;
using ZU.IsoSystem.Api.Services.Storage;
using ZU.IsoSystem.Api.Services.Validation;
using ZU.IsoSystem.Api.Tests.Infrastructure;

namespace ZU.IsoSystem.Api.Tests
{
    public class Dev07OfficialChecklistTests : IDisposable
    {
        private readonly string _tempRoot;

        public Dev07OfficialChecklistTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "zu_dev07_unit_" + Guid.NewGuid().ToString("N"));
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
            CapService CapSvc,
            PolicyService PolicySvc,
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
            var capSvc = new CapService(db);
            var policySvc = new PolicyService(db, storage, fileVal, NullLogger<PolicyService>.Instance);
            var aiClient = new StubOfflineAiClient();
            var aiSvc = new AiAdvisoryService(db, aiClient, storage, policySvc, Options.Create(new V1WorkspaceSettings { StorageRootPath = _tempRoot }));
            var reportSvc = new AuditReportService(db, auditSvc, policySvc, aiSvc, compliance, checklistSvc);
            return (db, auditSvc, checklistSvc, capSvc, policySvc, reportSvc);
        }

        private static string MintJwt(Guid userId, string role)
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(InMemoryApiWebApplicationFactory.TestJwtSecret));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Name, userId.ToString()),
                new Claim(ClaimTypes.Role, role),
                new Claim("role", role),
                new Claim("username", "test.actor")
            };
            var token = new JwtSecurityToken(
                issuer: "ZU.IsoSystem.Api",
                audience: "ZU.IsoSystem.Client",
                claims: claims,
                expires: DateTime.UtcNow.AddHours(1),
                signingCredentials: creds);
            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        [Fact]
        public async Task CatalogSeed_ExactCountsAndSeparation_FromIsoStandards()
        {
            var (db, _, checklistSvc, _, _, _) = BuildServiceGraph();
            db.SeedBasicHealthCenterScenario(out _, out _, out _, out _, out _, out _, out _);

            var catalog = await checklistSvc.GetActiveCatalogAsync("HEALTH_CENTER");

            Assert.Equal(InstitutionalChecklistCatalogSeed.OfficialBookChecklistId, catalog.ChecklistId);
            Assert.Equal("ZU_OFFICIAL_INTERNAL_AUDIT_BOOK", catalog.ChecklistCode);
            Assert.Equal(13, catalog.TotalDomains);
            Assert.Equal(9, catalog.SharedDomainsCount);
            Assert.Equal(4, catalog.UnitSpecificDomainsCount);
            Assert.Equal(31, catalog.TotalQuestions);
            Assert.Equal(36, catalog.TotalRequiredEvidenceItems);
            Assert.Equal(90, db.Store.InstitutionalQuestionRequiredEvidences.Count);
            Assert.Equal(7, catalog.HistoricalBaseline.Count);

            // Both Shared (A01-A09) and HEALTH_CENTER (H01-H04) domains are always present
            Assert.Equal(9, catalog.Domains.Count(d => d.DomainScope == "Shared"));
            Assert.Equal(4, catalog.Domains.Count(d => d.DomainScope == "UnitSpecific" && d.ApplicableUnitCode == "HEALTH_CENTER"));
            Assert.Equal(24, catalog.Domains.Where(d => d.DomainScope == "Shared").Sum(d => d.Questions.Count));
            Assert.Equal(7, catalog.Domains.Where(d => d.DomainScope == "UnitSpecific").Sum(d => d.Questions.Count));

            // Strictly separate from IsoStandard / IsoClause / IsoRequirement
            Assert.All(db.Store.IsoRequirements, r =>
                Assert.DoesNotContain("A01-Q01", r.RequirementCode, StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task ChecklistAssessment_DefaultsNotAssessed_NeverCountsAsCompliant_AndRejectsNotApplicable()
        {
            var (db, auditSvc, checklistSvc, _, _, _) = BuildServiceGraph();
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var audit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-2),
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            // Initially 0/31 assessed, NotAssessed=31, rate=null
            var initialWs = await checklistSvc.GetAuditChecklistWorkspaceAsync(audit.Id);
            Assert.Equal(13, initialWs.TotalDomains);
            Assert.Equal(9, initialWs.SharedDomainsCount);
            Assert.Equal(4, initialWs.UnitSpecificDomainsCount);
            Assert.Equal(31, initialWs.TotalQuestions);
            Assert.Equal(0, initialWs.AssessedCount);
            Assert.Equal(0, initialWs.CompliantCount);
            Assert.Equal(0, initialWs.NonCompliantCount);
            Assert.Equal(31, initialWs.NotAssessedCount);
            Assert.Null(initialWs.AssessedComplianceRatePercentage);
            Assert.Equal(7, initialWs.HistoricalBaseline.Count);

            // NotApplicable is strictly forbidden on checklist question assessment
            var q1 = initialWs.Domains.First().Questions.First();
            await Assert.ThrowsAsync<ArgumentException>(() =>
                checklistSvc.UpdateQuestionAssessmentAsync(audit.Id, q1.QuestionId, new UpdateChecklistQuestionAssessmentRequest
                {
                    AssessmentStatus = "NotApplicable"
                }, qmId));

            // Mark Q1 = مطابق and Q2 = غير مطابق; remaining 29 stay NotAssessed and must NOT count as مطابق
            var q2 = initialWs.Domains.First().Questions.Skip(1).First();
            await checklistSvc.UpdateQuestionAssessmentAsync(audit.Id, q1.QuestionId, new UpdateChecklistQuestionAssessmentRequest
            {
                AssessmentStatus = "مطابق",
                AuditorObservation = "Verified signed annual plan."
            }, qmId);
            await checklistSvc.UpdateQuestionAssessmentAsync(audit.Id, q2.QuestionId, new UpdateChecklistQuestionAssessmentRequest
            {
                AssessmentStatus = "غير مطابق",
                AuditorObservation = "Quarterly review minutes unsigned."
            }, qmId);

            var updatedWs = await checklistSvc.GetAuditChecklistWorkspaceAsync(audit.Id);
            Assert.Equal(2, updatedWs.AssessedCount);
            Assert.Equal(1, updatedWs.CompliantCount);
            Assert.Equal(1, updatedWs.NonCompliantCount);
            Assert.Equal(29, updatedWs.NotAssessedCount);
            Assert.Equal(50.0, updatedWs.AssessedComplianceRatePercentage);
        }

        [Fact]
        public async Task EvidenceSlots_AndFindingTraceability_SupportsNullableIsoRequirementAndCap()
        {
            var (db, auditSvc, checklistSvc, capSvc, _, _) = BuildServiceGraph();
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var audit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-2),
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            var doc = new EvidenceDocument
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = hcUnitId,
                DocumentCode = "HC-DOC-01",
                Title = "Infection Control Register",
                Category = "ChecklistEvidence",
                IsActive = true
            };
            var ver = new EvidenceVersion
            {
                Id = Guid.NewGuid(),
                AuditId = audit.Id,
                EvidenceDocumentId = doc.Id,
                VersionNumber = 1,
                StoragePath = Path.Combine(_tempRoot, "hc_infection_register.pdf"),
                MimeType = "application/pdf",
                FileSizeBytes = 2048,
                Sha256Hash = "abcd1234",
                LifecycleStatus = "Active",
                TechnicalValidationStatus = "Validated",
                FileSecurityScanStatus = "Passed",
                UploadedByUserId = qmId,
                UploadedAtUtc = DateTime.UtcNow,
                RevisionReason = "Initial official HC upload"
            };
            db.Store.EvidenceDocuments.Add(doc);
            db.Store.EvidenceVersions.Add(ver);
            db.Store.FixupNavigations();

            var ws = await checklistSvc.GetAuditChecklistWorkspaceAsync(audit.Id);
            var h01Domain = ws.Domains.Single(d => d.DomainCode == "H01");
            var h01Slot = h01Domain.RequiredEvidenceSlots.First();
            var h01Question = h01Domain.Questions.First();

            var updatedSlot = await checklistSvc.UpdateEvidenceSlotObservationAsync(audit.Id, h01Slot.RequiredEvidenceItemId,
                new UpdateChecklistEvidenceObservationRequest
                {
                    SlotCondition = "DraftUnsigned",
                    ObservationNote = "Register present on clinic PC but missing director signature."
                }, qmId);
            Assert.Equal("DraftUnsigned", updatedSlot.SlotCondition);

            var linkedSlot = await checklistSvc.LinkEvidenceToSlotAsync(audit.Id, h01Slot.RequiredEvidenceItemId,
                new LinkChecklistEvidenceRequest
                {
                    EvidenceVersionId = ver.Id,
                    ObservationNote = "Linked infection register PDF."
                }, qmId);
            Assert.Single(linkedSlot.LinkedEvidence);
            Assert.Equal("hc_infection_register.pdf", linkedSlot.LinkedEvidence[0].FileName);

            // Create Finding linked strictly to ChecklistQuestion (nullable IsoRequirementId = null)
            var linkedFinding = await checklistSvc.CreateFindingForQuestionAsync(audit.Id, h01Question.QuestionId,
                new CreateChecklistQuestionFindingRequest
                {
                    FindingType = "NonConformance",
                    Description = "Sterilization calibration log lacks current supervisor approval signature.",
                    OptionalIsoRequirementId = null,
                    ResponseDueDate = DateTime.UtcNow.AddDays(14)
                }, qmId);

            var entityFinding = db.Store.AuditFindings.Single(f => f.Id == linkedFinding.FindingId);
            Assert.Null(entityFinding.IsoRequirementId);
            Assert.Equal(h01Question.QuestionId, entityFinding.ChecklistQuestionId);

            // CAP integration works natively on checklist-only finding
            var capResult = await capSvc.SubmitEventAsync(
                new SubmitCapEventRequest
                {
                    AuditId = audit.Id,
                    FindingId = entityFinding.Id,
                    EventType = "ActionAssigned",
                    IdempotencyKey = Guid.NewGuid().ToString("N"),
                    AssignedToUserId = qmId,
                    ActionPlanDetails = "Assign HC nursing supervisor to formalize calibration sign-off.",
                    ReviewNotes = "Checklist H01 CAP"
                },
                qmId,
                new[] { "ROLE_QUALITY_MANAGER" },
                CancellationToken.None);
            Assert.Equal("Assigned", capResult.CurrentState);
        }

        [Fact]
        public async Task AuthorizationGate_RejectsTop0365And20252026_AcceptsCurrentAuthorizedReference()
        {
            var (db, auditSvc, checklistSvc, _, _, _) = BuildServiceGraph();
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var audit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-2),
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            await Assert.ThrowsAsync<TransitionValidationException>(() =>
                checklistSvc.UpdateAuthorizationGateAsync(audit.Id, new UpdateAuditAuthorizationGateRequest
                {
                    AuthorizationStatus = "AuthorizedByReference",
                    ProgrammeReferenceCode = "TOP-0365",
                    CycleLabel = "2026/2027",
                    ApplicableUnitCode = "HEALTH_CENTER",
                    IssuingAuthority = "Quality Assurance Council",
                    DocumentTitle = "Official Charter 2026/2027",
                    IssueDate = new DateTime(2026, 10, 1),
                    SourceDocumentId = "CHARTER-DEV07-01",
                    QmAttestationConfirmed = true,
                    AttestationStatement = "QM attested charter document reference."
                }, qmId));

            await Assert.ThrowsAsync<TransitionValidationException>(() =>
                checklistSvc.UpdateAuthorizationGateAsync(audit.Id, new UpdateAuditAuthorizationGateRequest
                {
                    AuthorizationStatus = "AuthorizedByReference",
                    ProgrammeReferenceCode = "ZU-CURR-2026-01",
                    CycleLabel = "2025/2026",
                    ApplicableUnitCode = "HEALTH_CENTER",
                    IssuingAuthority = "Quality Assurance Council",
                    DocumentTitle = "Official Charter 2025/2026",
                    IssueDate = new DateTime(2026, 10, 1),
                    SourceDocumentId = "CHARTER-DEV07-02",
                    QmAttestationConfirmed = true,
                    AttestationStatement = "QM attested charter document reference."
                }, qmId));

            await Assert.ThrowsAsync<ArgumentException>(() =>
                checklistSvc.UpdateAuthorizationGateAsync(audit.Id, new UpdateAuditAuthorizationGateRequest
                {
                    AuthorizationStatus = "AuthorizedByReference",
                    ProgrammeReferenceCode = ""
                }, qmId));

            var accepted = await checklistSvc.UpdateAuthorizationGateAsync(audit.Id, new UpdateAuditAuthorizationGateRequest
            {
                AuthorizationStatus = "AuthorizedByReference",
                ProgrammeReferenceCode = "ZU-PRG-2026-Q4",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                IssuingAuthority = "Quality Assurance Council",
                DocumentTitle = "Quality Assurance Council Decree #44 (2026/2027)",
                IssueDate = new DateTime(2026, 10, 1),
                SourceDocumentId = "QAC-DEC-2026-44",
                QmAttestationConfirmed = true,
                AttestationStatement = "Quality Manager attests decree #44 applies to HEALTH_CENTER for cycle 2026/2027.",
                Notes = "Approved by Quality Assurance Council decree #44"
            }, qmId);

            Assert.Equal("AuthorizedByReference", accepted.AuthorizationStatus);
            Assert.Equal("QmAttestedWithSupportingDocument", accepted.ProvenanceStatus);
            Assert.Equal("ZU-PRG-2026-Q4", accepted.ProgrammeReferenceCode);
            Assert.Equal("TOP-0365", accepted.HistoricalReferenceCode);
        }

        [Fact]
        public async Task OfficialReportRemediation_Sections5_7_8_10_AndExporters_MeetBookRules()
        {
            var (db, auditSvc, checklistSvc, _, _, reportSvc) = BuildServiceGraph();
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out var req1Id, out _, out _);

            var audit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-2),
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            // Log Observation (NOT NC) -> Section 5 MUST stay empty; Section 6 holds the observation
            await auditSvc.LogAuditFindingAsync(audit.Id, new LogAuditFindingRequest
            {
                IsoRequirementId = req1Id,
                FindingType = "Observation",
                Description = "Waiting room brochure rack could be updated for better visibility."
            }, qmId);

            // Standalone Section 7 recommendation works with 0 NCs!
            var ws = await checklistSvc.GetAuditChecklistWorkspaceAsync(audit.Id);
            var firstQuestion = ws.Domains.First().Questions.First();
            var rec = await checklistSvc.AddReportRecommendationAsync(audit.Id, new CreateOfficialReportRecommendationRequest
            {
                RecommendationAr = "توحيد سجل التوثيق المخبري واعتماد توقيعه إلكترونياً قبل التدقيق الدوري القادم.",
                RecommendationEn = "Standardize laboratory documentation register sign-off before next periodic cycle.",
                ChecklistQuestionId = firstQuestion.QuestionId,
                ResponsibleAr = "إدارة المركز الصحي",
                Timeline = "خلال 30 يوماً"
            }, qmId);

            Assert.Equal("ChecklistLinked", db.Store.OfficialAuditReportRecommendations.Single(r => r.Id == rec.RecommendationId).Provenance);

            // DEV-08: Attempting Finalize before AuthorizedByReference must fail fail-closed
            var preAuthEx = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                reportSvc.FinalizeOfficialReportAsync(audit.Id, new FinalizeOfficialReportRequest
                {
                    AuditType = "Periodic",
                    ComplianceLevel = "PartiallyCompliant",
                    InstitutionalRating = "مقبول",
                    RiskLevel = "Medium"
                }, qmId));
            Assert.Equal(AuditTransitionErrorCodes.AuditAuthorizationRequired, preAuthEx.ErrorCode);

            // Now approve current-cycle Authorization Gate with full provenance & QM attestation so Finalize succeeds cleanly
            await checklistSvc.UpdateAuthorizationGateAsync(audit.Id, new UpdateAuditAuthorizationGateRequest
            {
                AuthorizationStatus = "AuthorizedByReference",
                ProgrammeReferenceCode = "ZU-PRG-2026-DEV07-RPT",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                IssuingAuthority = "Deanship of Quality Assurance",
                DocumentTitle = "Annual Internal Audit Charter — Health Center",
                IssueDate = new DateTime(2026, 10, 5),
                SourceDocumentId = "CHARTER-DEV07-RPT",
                QmAttestationConfirmed = true,
                AttestationStatement = "QM verified CHARTER-DEV07-RPT for HEALTH_CENTER cycle 2026/2027."
            }, qmId);

            // Finalize with explicit 5-tier rating "مقبول" while keeping 3-state closure separate
            var finalized = await reportSvc.FinalizeOfficialReportAsync(audit.Id, new FinalizeOfficialReportRequest
            {
                AuditType = "Periodic",
                ComplianceLevel = "PartiallyCompliant",
                InstitutionalRating = "مقبول",
                RiskLevel = "Medium",
                ConclusionSummaryAr = "أظهر المركز الصحي التزاماً مقبولاً مع الحاجة لتوثيق بعض السجلات."
            }, qmId);

            // Section 5 strict NC check (Observation must NOT appear in Section 5)
            Assert.Empty(finalized.Section5NonConformities);
            Assert.Single(finalized.Section6OpportunitiesForImprovement);

            // Section 7 standalone recommendation check
            Assert.Contains(finalized.Section7Recommendations, r =>
                r.RecommendationId == rec.RecommendationId &&
                r.ChecklistQuestionCode == firstQuestion.QuestionCode);

            // Section 8 5-tier university rating vs 3-state closure separation
            Assert.Equal("مقبول", finalized.Section8OverallAssessment.InstitutionalRatingAr);
            Assert.Equal("Acceptable", finalized.Section8OverallAssessment.InstitutionalRatingEn);

            // Section 10 Official Book Roles preserved
            Assert.Contains(finalized.Section10Approvals.Signatures, s => s.RoleAr.Contains("المدقق"));
            Assert.Contains(finalized.Section10Approvals.Signatures, s => s.RoleAr.Contains("رئيس الفريق"));
            Assert.Contains(finalized.Section10Approvals.Signatures, s => s.RoleAr.Contains("ممثل الجهة"));

            // Checklist Appendix contains all 13 domains / 31 questions
            Assert.NotNull(finalized.ChecklistAppendix);
            Assert.Equal(13, finalized.ChecklistAppendix!.TotalDomains);
            Assert.Equal(31, finalized.ChecklistAppendix.TotalQuestions);
            Assert.Equal(31, finalized.ChecklistAppendix.Items.Count);

            // DOCX & PDF binary export check (RTL bordered tables & Checklist Appendix)
            var docxBytes = OfficialAuditReportDocxExporter.Export(finalized, ReportExportLanguage.Bilingual);
            using (var ms = new MemoryStream(docxBytes))
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Read))
            {
                var docEntry = zip.GetEntry("word/document.xml")!;
                using var reader = new StreamReader(docEntry.Open(), Encoding.UTF8);
                var xml = reader.ReadToEnd();
                Assert.Contains("مقبول", xml);
                Assert.Contains(firstQuestion.QuestionCode, xml);
                Assert.Contains("توحيد سجل التوثيق المخبري", xml);
                Assert.Contains("ممثل الجهة", xml);
            }

            var pdfAr = OfficialAuditReportPdfExporter.Generate(finalized, ReportExportLanguage.Ar);
            var pdfEn = OfficialAuditReportPdfExporter.Generate(finalized, ReportExportLanguage.En);
            Assert.StartsWith("%PDF-1.4", Encoding.ASCII.GetString(pdfAr, 0, 8));
            Assert.StartsWith("%PDF-1.4", Encoding.ASCII.GetString(pdfEn, 0, 8));
            Assert.True(pdfAr.Length > 5000);
            Assert.True(pdfEn.Length > 5000);
        }

        [Fact]
        public async Task AuthorizationHttpGuards_EnforceQualityManagerAndHealthCenterUnitOnly()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmUserId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var itUnitId = Guid.NewGuid();
            factory.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = itUnitId,
                Code = "PRESIDENCY",
                NameAr = "رئاسة الجامعة",
                NameEn = "University Presidency",
                UnitType = "Presidency",
                IsActive = true
            });

            var qmClient = factory.CreateClient();
            qmClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", MintJwt(qmUserId, "ROLE_QUALITY_MANAGER"));

            // Seed a Lead Auditor and a non-HEALTH_CENTER audit
            var auditorId = Guid.NewGuid();
            factory.Store.Users.Add(new User
            {
                Id = auditorId,
                EmployeeNumber = "EMP-LA-07",
                Username = "la.dev07",
                Email = "la@zu.edu.jo",
                FullNameAr = "د. مدقق فرعي",
                FullNameEn = "Lead Auditor",
                IsActive = true
            });
            factory.Store.UserRoleAssignments.Add(new UserRoleAssignment { UserId = auditorId, RoleName = "ROLE_LEAD_AUDITOR" });
            var hcAuditId = Guid.NewGuid();
            var itAuditId = Guid.NewGuid();
            factory.Store.Audits.Add(new Audit
            {
                Id = hcAuditId,
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                LeadAuditorUserId = qmUserId,
                CurrentStatus = "InExecution",
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(5)
            });
            factory.Store.Audits.Add(new Audit
            {
                Id = itAuditId,
                OrganizationalUnitId = itUnitId,
                IsoStandardId = stdId,
                LeadAuditorUserId = qmUserId,
                CurrentStatus = "InExecution",
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(5)
            });
            factory.Store.FixupNavigations();

            var q1Id = factory.Store.InstitutionalChecklistQuestions.First().Id;

            // 1. Lead Auditor gets 403 Forbidden on checklist assessment PUT
            var laClient = factory.CreateClient();
            laClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", MintJwt(auditorId, "ROLE_LEAD_AUDITOR"));
            var laResp = await laClient.PutAsJsonAsync(
                $"/api/v1/audits/{hcAuditId}/checklist/questions/{q1Id}/assessment",
                new UpdateChecklistQuestionAssessmentRequest { AssessmentStatus = "مطابق" });
            Assert.Equal(HttpStatusCode.Forbidden, laResp.StatusCode);

            // 2. QM on non-HEALTH_CENTER unit audit is blocked (403/400)
            var itResp = await qmClient.PutAsJsonAsync(
                $"/api/v1/audits/{itAuditId}/checklist/questions/{q1Id}/assessment",
                new UpdateChecklistQuestionAssessmentRequest { AssessmentStatus = "مطابق" });
            Assert.True(itResp.StatusCode == HttpStatusCode.Forbidden || itResp.StatusCode == HttpStatusCode.BadRequest,
                $"Expected 403 or 400 on non-HEALTH_CENTER unit write, got {itResp.StatusCode}");

            // 3. QM on HEALTH_CENTER succeeds 200 OK
            var okResp = await qmClient.PutAsJsonAsync(
                $"/api/v1/audits/{hcAuditId}/checklist/questions/{q1Id}/assessment",
                new UpdateChecklistQuestionAssessmentRequest { AssessmentStatus = "مطابق", AuditorObservation = "Verified." });
            Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
        }

        [Fact]
        public void Dev07MigrationAndRollbackSql_PassLexicalScanner()
        {
            var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var migrationPath = Path.Combine(repoRoot, "database", "migrations", "DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_MIGRATION.sql");
            var rollbackPath = Path.Combine(repoRoot, "database", "migrations", "DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_ROLLBACK.sql");

            Assert.True(File.Exists(migrationPath), $"Missing migration file: {migrationPath}");
            Assert.True(File.Exists(rollbackPath), $"Missing rollback file: {rollbackPath}");

            SqlPayloadLexicalScanner.ScanAndValidate(File.ReadAllText(migrationPath, Encoding.UTF8));
            SqlPayloadLexicalScanner.ScanAndValidate(File.ReadAllText(rollbackPath, Encoding.UTF8));
        }
    }
}
