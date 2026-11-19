using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Tests.Infrastructure;

namespace ZU.IsoSystem.Api.Tests
{
    public class QualityManagerUiCompletionTests
    {
        private static string MintJwt(Guid userId, string role)
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(InMemoryApiWebApplicationFactory.TestJwtSecret));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role),
                new Claim("username", "test.user")
            };
            var token = new JwtSecurityToken(
                issuer: "ZU.IsoSystem.Api",
                audience: "ZU.IsoSystem.Client",
                claims: claims,
                expires: DateTime.UtcNow.AddHours(2),
                signingCredentials: creds);
            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        [Fact]
        public async Task DashboardMetrics_IncludesCorrectiveActionsCountAndRealEvidenceAndFindingCounts()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out var r1, out _, out _);

            var cycleId = Guid.NewGuid();
            db.Store.AuditCycles.Add(new AuditCycle
            {
                Id = cycleId,
                Code = "CYC-2026-UI",
                NameAr = "دورة 2026",
                NameEn = "Cycle 2026",
                StartDate = DateTime.UtcNow.AddDays(-5),
                EndDate = DateTime.UtcNow.AddDays(30),
                IsActive = true
            });

            var auditCapId = Guid.NewGuid();
            db.Store.Audits.Add(new Audit
            {
                Id = auditCapId,
                AuditCycleId = cycleId,
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                CurrentStatus = "CorrectiveActions",
                StartDate = DateTime.UtcNow.AddDays(-2),
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = qmId,
                CreatedAtUtc = DateTime.UtcNow
            });

            var docId = Guid.NewGuid();
            var verId = Guid.NewGuid();
            db.Store.EvidenceDocuments.Add(new EvidenceDocument
            {
                Id = docId,
                OrganizationalUnitId = unitId,
                DocumentCode = "EV-DASH-01",
                Title = "تقرير فحص مختبر المركز",
                Category = "Quality",
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });
            db.Store.EvidenceVersions.Add(new EvidenceVersion
            {
                Id = verId,
                AuditId = auditCapId,
                EvidenceDocumentId = docId,
                VersionNumber = 1,
                StoragePath = "dash/v1.pdf",
                MimeType = "application/pdf",
                FileSizeBytes = 1024,
                Sha256Hash = new string('a', 64),
                LifecycleStatus = EvidenceLifecycleStatuses.Active,
                FileSecurityScanStatus = FileSecurityScanStatuses.Passed,
                TechnicalValidationStatus = TechnicalValidationStatuses.Validated,
                UploadedByUserId = qmId,
                UploadedAtUtc = DateTime.UtcNow
            });
            db.Store.EvidenceRequirementMappings.Add(new EvidenceRequirementMapping
            {
                Id = Guid.NewGuid(),
                AuditId = auditCapId,
                IsoRequirementId = r1,
                EvidenceVersionId = verId,
                SufficiencyStatus = "Sufficient",
                IsActive = true,
                MappingOperationalStatus = MappingOperationalStatuses.Active,
                CreatedAtUtc = DateTime.UtcNow
            });

            db.Store.AuditFindings.AddRange(new[]
            {
                new AuditFinding
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditCapId,
                    IsoRequirementId = r1,
                    FindingType = "MinorNonConformance",
                    Description = "ملاحظة مفتوحة 1",
                    Status = "Open",
                    LoggedByUserId = qmId,
                    LoggedAtUtc = DateTime.UtcNow
                },
                new AuditFinding
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditCapId,
                    IsoRequirementId = r1,
                    FindingType = "MinorNonConformance",
                    Description = "ملاحظة مغلقة 2",
                    Status = "Closed",
                    LoggedByUserId = qmId,
                    LoggedAtUtc = DateTime.UtcNow
                }
            });
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var resp = await client.GetAsync("/api/v1/dashboard/metrics");
            resp.EnsureSuccessStatusCode();
            var dto = await resp.Content.ReadFromJsonAsync<DashboardMetricsDto>();

            Assert.NotNull(dto);
            Assert.Equal(1, dto!.AuditsByStatus.CorrectiveActions);
            var summary = Assert.Single(dto.RecentAudits, r => r.Id == auditCapId);
            Assert.Equal(1, summary.EvidenceCount);
            Assert.Equal(1, summary.OpenFindingsCount);
        }

        [Fact]
        public async Task EvidenceEndpoints_ReturnMappingOperationalStatusAndAuditOrDocumentVersions()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out var r1, out var r2, out _);

            var auditId = Guid.NewGuid();
            db.Store.Audits.Add(new Audit
            {
                Id = auditId,
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                CurrentStatus = "EvidenceCollection",
                StartDate = DateTime.UtcNow,
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = qmId,
                CreatedAtUtc = DateTime.UtcNow
            });

            var docId = Guid.NewGuid();
            db.Store.EvidenceDocuments.Add(new EvidenceDocument
            {
                Id = docId,
                OrganizationalUnitId = unitId,
                DocumentCode = "EV-HC-VER-01",
                Title = "سجل التطعيمات",
                Category = "HealthCenter",
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });

            var verPassed = Guid.NewGuid();
            var verPending = Guid.NewGuid();
            db.Store.EvidenceVersions.AddRange(new[]
            {
                new EvidenceVersion
                {
                    Id = verPassed,
                    AuditId = auditId,
                    EvidenceDocumentId = docId,
                    VersionNumber = 1,
                    StoragePath = "ev/v1.pdf",
                    MimeType = "application/pdf",
                    FileSizeBytes = 2048,
                    Sha256Hash = new string('1', 64),
                    LifecycleStatus = EvidenceLifecycleStatuses.Active,
                    FileSecurityScanStatus = FileSecurityScanStatuses.Passed,
                    TechnicalValidationStatus = TechnicalValidationStatuses.Validated,
                    UploadedByUserId = qmId,
                    UploadedAtUtc = DateTime.UtcNow.AddMinutes(-10)
                },
                new EvidenceVersion
                {
                    Id = verPending,
                    AuditId = auditId,
                    EvidenceDocumentId = docId,
                    VersionNumber = 2,
                    StoragePath = "ev/v2.pdf",
                    MimeType = "application/pdf",
                    FileSizeBytes = 4096,
                    Sha256Hash = new string('2', 64),
                    LifecycleStatus = EvidenceLifecycleStatuses.Active,
                    FileSecurityScanStatus = FileSecurityScanStatuses.PendingScan,
                    TechnicalValidationStatus = TechnicalValidationStatuses.Validated,
                    UploadedByUserId = qmId,
                    UploadedAtUtc = DateTime.UtcNow
                }
            });

            db.Store.EvidenceRequirementMappings.AddRange(new[]
            {
                new EvidenceRequirementMapping
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    IsoRequirementId = r1,
                    EvidenceVersionId = verPassed,
                    SufficiencyStatus = "NotEvaluated",
                    IsActive = true,
                    MappingOperationalStatus = MappingOperationalStatuses.Active,
                    StatusReason = null,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new EvidenceRequirementMapping
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    IsoRequirementId = r2,
                    EvidenceVersionId = verPending,
                    SufficiencyStatus = "NotEvaluated",
                    IsActive = false,
                    MappingOperationalStatus = MappingOperationalStatuses.PendingScan,
                    StatusReason = "Awaiting authoritative security scan",
                    CreatedAtUtc = DateTime.UtcNow
                }
            });
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var summaryResp = await client.GetAsync($"/api/v1/evidence/audits/{auditId}");
            summaryResp.EnsureSuccessStatusCode();
            var summary = await summaryResp.Content.ReadFromJsonAsync<AuditEvidenceSummaryDto>();
            Assert.NotNull(summary);
            Assert.Equal(2, summary!.Mappings.Count);
            var activeMap = Assert.Single(summary.Mappings, m => m.EvidenceVersionId == verPassed);
            Assert.True(activeMap.IsActive);
            Assert.Equal(MappingOperationalStatuses.Active, activeMap.MappingOperationalStatus);
            var pendingMap = Assert.Single(summary.Mappings, m => m.EvidenceVersionId == verPending);
            Assert.False(pendingMap.IsActive);
            Assert.Equal(MappingOperationalStatuses.PendingScan, pendingMap.MappingOperationalStatus);
            Assert.Equal("Awaiting authoritative security scan", pendingMap.StatusReason);

            var auditVersResp = await client.GetAsync($"/api/v1/evidence/audits/{auditId}/versions");
            auditVersResp.EnsureSuccessStatusCode();
            var auditVers = await auditVersResp.Content.ReadFromJsonAsync<List<EvidenceVersionDto>>();
            Assert.Equal(2, auditVers!.Count);

            var docVersResp = await client.GetAsync($"/api/v1/evidence/documents/{docId}/versions");
            docVersResp.EnsureSuccessStatusCode();
            var docVers = await docVersResp.Content.ReadFromJsonAsync<List<EvidenceVersionDto>>();
            Assert.Equal(2, docVers!.Count);
        }

        [Fact]
        public async Task CapController_GetEvents_ReturnsChronologicalAppendOnlyLedger()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out var r1, out _, out _);

            var assigneeId = Guid.NewGuid();
            db.Store.Users.Add(new User
            {
                Id = assigneeId,
                Username = "hc.assignee",
                Email = "assignee@zu.edu.jo",
                FullNameAr = "د. المكلف بالتصحيح",
                FullNameEn = "Assignee",
                IsActive = true
            });

            var auditId = Guid.NewGuid();
            var findingId = Guid.NewGuid();
            db.Store.Audits.Add(new Audit
            {
                Id = auditId,
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                CurrentStatus = "Assessment",
                StartDate = DateTime.UtcNow,
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = qmId,
                CreatedAtUtc = DateTime.UtcNow
            });
            db.Store.AuditFindings.Add(new AuditFinding
            {
                Id = findingId,
                AuditId = auditId,
                IsoRequirementId = r1,
                FindingType = "MinorNonConformance",
                Description = "ملاحظة اختبارية لسجل CAP",
                Status = "Open",
                LoggedByUserId = qmId,
                LoggedAtUtc = DateTime.UtcNow
            });
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var assignResp = await client.PostAsJsonAsync("/api/v1/cap/events", new SubmitCapEventRequest
            {
                FindingId = findingId,
                AuditId = auditId,
                EventType = CapEventTypes.ActionAssigned,
                AssignedToUserId = assigneeId,
                ReviewNotes = "تكليف مباشر",
                IdempotencyKey = "CAP-UI-1"
            });
            assignResp.EnsureSuccessStatusCode();

            var planResp = await client.PostAsJsonAsync("/api/v1/cap/events", new SubmitCapEventRequest
            {
                FindingId = findingId,
                AuditId = auditId,
                EventType = CapEventTypes.ActionPlanSubmitted,
                ActionPlanDetails = "تحديث إجراء التعقيم وإلزامية التوثيق اليومي",
                IdempotencyKey = "CAP-UI-2"
            });
            planResp.EnsureSuccessStatusCode();

            var eventsResp = await client.GetAsync($"/api/v1/cap/findings/{findingId}/events?auditId={auditId}");
            eventsResp.EnsureSuccessStatusCode();
            var eventsList = await eventsResp.Content.ReadFromJsonAsync<List<CapEventItemDto>>();
            Assert.NotNull(eventsList);
            Assert.Equal(2, eventsList!.Count);
            Assert.Equal(1, eventsList[0].SequenceNumber);
            Assert.Equal(CapEventTypes.ActionAssigned, eventsList[0].EventType);
            Assert.Equal("د. المكلف بالتصحيح", eventsList[0].AssignedToNameAr);
            Assert.Equal(2, eventsList[1].SequenceNumber);
            Assert.Equal("تحديث إجراء التعقيم وإلزامية التوثيق اليومي", eventsList[1].ActionPlanDetails);
        }

        [Fact]
        public async Task AuditsController_AssignLeadAuditor_EnforcesV1HealthCenterAndDraftOrReadyRules()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var leadId = Guid.NewGuid();
            var otherUnitId = Guid.NewGuid();
            db.Store.Users.Add(new User
            {
                Id = leadId,
                Username = "lead.auditor",
                Email = "lead@zu.edu.jo",
                FullNameAr = "أ. المدقق الرئيس",
                FullNameEn = "Lead Auditor",
                IsActive = true
            });
            db.Store.UserRoleAssignments.Add(new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = leadId,
                RoleName = "ROLE_LEAD_AUDITOR",
                AssignedByUserId = qmId
            });
            db.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = otherUnitId,
                Code = "FAC_ENG",
                NameAr = "كلية الهندسة",
                NameEn = "Faculty of Engineering",
                UnitType = "Faculty"
            });

            var hcDraftAuditId = Guid.NewGuid();
            var hcAssessmentAuditId = Guid.NewGuid();
            var otherDraftAuditId = Guid.NewGuid();
            db.Store.Audits.AddRange(new[]
            {
                new Audit
                {
                    Id = hcDraftAuditId,
                    OrganizationalUnitId = hcUnitId,
                    IsoStandardId = stdId,
                    CurrentStatus = "Draft",
                    StartDate = DateTime.UtcNow,
                    EndDate = DateTime.UtcNow.AddDays(5),
                    LeadAuditorUserId = null,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new Audit
                {
                    Id = hcAssessmentAuditId,
                    OrganizationalUnitId = hcUnitId,
                    IsoStandardId = stdId,
                    CurrentStatus = "Assessment",
                    StartDate = DateTime.UtcNow,
                    EndDate = DateTime.UtcNow.AddDays(5),
                    LeadAuditorUserId = qmId,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new Audit
                {
                    Id = otherDraftAuditId,
                    OrganizationalUnitId = otherUnitId,
                    IsoStandardId = stdId,
                    CurrentStatus = "Draft",
                    StartDate = DateTime.UtcNow,
                    EndDate = DateTime.UtcNow.AddDays(5),
                    LeadAuditorUserId = null,
                    CreatedAtUtc = DateTime.UtcNow
                }
            });
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            // V1 Final Operating Model: AssignLeadAuditor is retired and returns 400 Bad Request
            var retiredResp = await client.PatchAsJsonAsync($"/api/v1/audits/{hcDraftAuditId}/lead-auditor", new AssignLeadAuditorRequest
            {
                LeadAuditorUserId = leadId
            });
            Assert.Equal(HttpStatusCode.BadRequest, retiredResp.StatusCode);
            var err = await retiredResp.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.Equal("LEAD_AUDITOR_ASSIGNMENT_RETIRED", err?.ErrorCode);
        }

        [Fact]
        public async Task AuditReportsController_PostPreview_AppliesOverridesWithoutFinalizingReport()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out _, out _, out _);

            var auditId = Guid.NewGuid();
            db.Store.Audits.Add(new Audit
            {
                Id = auditId,
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                CurrentStatus = "QualityReview",
                StartDate = DateTime.UtcNow.AddDays(-2),
                EndDate = DateTime.UtcNow.AddDays(3),
                LeadAuditorUserId = qmId,
                CreatedAtUtc = DateTime.UtcNow
            });
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var resp = await client.PostAsJsonAsync($"/api/v1/audits/{auditId}/report/preview", new FinalizeOfficialReportRequest
            {
                AuditType = "FollowUp",
                ComplianceLevel = "VeryGood",
                RiskLevel = "Low",
                ConclusionSummaryAr = "معاينة خلاصة مدير الجودة قبل التثبيت النهائي.",
                ConclusionSummaryEn = "Quality Manager preview conclusion before finalization."
            });
            resp.EnsureSuccessStatusCode();
            var preview = await resp.Content.ReadFromJsonAsync<OfficialAuditReportDto>();

            Assert.NotNull(preview);
            Assert.Equal("DraftPreview", preview!.ReportStatus);
            Assert.Equal("Very Good", preview.Section8OverallAssessment.ComplianceLevelEn);
            Assert.Equal("معاينة خلاصة مدير الجودة قبل التثبيت النهائي.", preview.Section9Conclusion.ConclusionAr);
            Assert.Empty(db.Store.OfficialAuditReports);
        }

        [Fact]
        public async Task CreateAudit_WithActiveSuppliedAuditCycle_ReturnsCreatedAndAssignsCycle()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out _, out _, out _);

            var activeCycleId = Guid.NewGuid();
            db.Store.AuditCycles.Add(new AuditCycle
            {
                Id = activeCycleId,
                Code = "CYCLE-ACTIVE-REM04",
                NameAr = "دورة نشطة",
                NameEn = "Active Cycle",
                StartDate = DateTime.UtcNow.AddDays(-3),
                EndDate = DateTime.UtcNow.AddDays(60),
                IsActive = true
            });
            var leadId = db.SeedLeadAuditorUser(qmId);
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var resp = await client.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                AuditCycleId = activeCycleId,
                StartDate = DateTime.UtcNow.Date,
                EndDate = DateTime.UtcNow.Date.AddDays(5),
                LeadAuditorUserId = leadId
            });

            Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
            var created = await resp.Content.ReadFromJsonAsync<AuditItemDto>();
            Assert.NotNull(created);
            Assert.Equal(activeCycleId, created!.AuditCycleId);
            Assert.Equal("CYCLE-ACTIVE-REM04", created.AuditCycleCode);
        }

        [Fact]
        public async Task CreateAudit_WithInactiveSuppliedAuditCycle_ReturnsBadRequest()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out _, out _, out _);

            var inactiveCycleId = Guid.NewGuid();
            db.Store.AuditCycles.Add(new AuditCycle
            {
                Id = inactiveCycleId,
                Code = "CYCLE-INACTIVE-REM04",
                NameAr = "دورة غير نشطة",
                NameEn = "Inactive Cycle",
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(30),
                IsActive = false
            });
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var resp = await client.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                AuditCycleId = inactiveCycleId,
                StartDate = DateTime.UtcNow.Date,
                EndDate = DateTime.UtcNow.Date.AddDays(5),
                LeadAuditorUserId = null
            });

            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            var body = await resp.Content.ReadAsStringAsync();
            Assert.Contains("دورة التدقيق المحددة غير موجودة أو غير نشطة", body);
            Assert.Empty(db.Store.Audits);
        }

        [Fact]
        public async Task CreateAudit_WithHistoricalSuppliedAuditCycle_ReturnsBadRequest()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out _, out _, out _);

            var historicalCycleId = Guid.NewGuid();
            db.Store.AuditCycles.Add(new AuditCycle
            {
                Id = historicalCycleId,
                Code = "CYCLE-2023-2024",
                NameAr = "الدورة الأكاديمية السابقة",
                NameEn = "Historical Cycle 2023-2024",
                StartDate = new DateTime(2023, 10, 1, 0, 0, 0, DateTimeKind.Utc),
                EndDate = new DateTime(2024, 9, 30, 0, 0, 0, DateTimeKind.Utc),
                IsActive = false
            });
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var resp = await client.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                AuditCycleId = historicalCycleId,
                StartDate = DateTime.UtcNow.Date,
                EndDate = DateTime.UtcNow.Date.AddDays(5),
                LeadAuditorUserId = null
            });

            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            var body = await resp.Content.ReadAsStringAsync();
            Assert.Contains("دورة التدقيق المحددة غير موجودة أو غير نشطة", body);
            Assert.Empty(db.Store.Audits);
        }

        [Fact]
        public async Task CreateAudit_WithNonexistentOrEmptySuppliedAuditCycle_ReturnsBadRequest()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out _, out _, out _);

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var nonexistentResp = await client.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                AuditCycleId = Guid.NewGuid(),
                StartDate = DateTime.UtcNow.Date,
                EndDate = DateTime.UtcNow.Date.AddDays(5),
                LeadAuditorUserId = null
            });
            Assert.Equal(HttpStatusCode.BadRequest, nonexistentResp.StatusCode);
            var nonexistentBody = await nonexistentResp.Content.ReadAsStringAsync();
            Assert.Contains("دورة التدقيق المحددة غير موجودة أو غير نشطة", nonexistentBody);

            var emptyGuidResp = await client.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                AuditCycleId = Guid.Empty,
                StartDate = DateTime.UtcNow.Date,
                EndDate = DateTime.UtcNow.Date.AddDays(5),
                LeadAuditorUserId = null
            });
            Assert.Equal(HttpStatusCode.BadRequest, emptyGuidResp.StatusCode);
            var emptyBody = await emptyGuidResp.Content.ReadAsStringAsync();
            Assert.Contains("دورة التدقيق المحددة غير موجودة أو غير نشطة", emptyBody);
            Assert.Empty(db.Store.Audits);
        }

        [Fact]
        public async Task CreateAudit_WithOmittedAuditCycleId_ResolvesLatestActiveCycle()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out _, out _, out _);

            var latestActiveCycleId = Guid.NewGuid();
            db.Store.AuditCycles.AddRange(new[]
            {
                new AuditCycle
                {
                    Id = latestActiveCycleId,
                    Code = "2026-C2-LATEST",
                    NameAr = "الدورة النشطة الأحدث",
                    NameEn = "Latest Active Cycle",
                    StartDate = DateTime.UtcNow.AddDays(-2),
                    EndDate = DateTime.UtcNow.AddDays(90),
                    IsActive = true
                },
                new AuditCycle
                {
                    Id = Guid.NewGuid(),
                    Code = "2026-C3-INACTIVE-NEWER",
                    NameAr = "دورة غير نشطة أحدث",
                    NameEn = "Newer Inactive Cycle",
                    StartDate = DateTime.UtcNow,
                    EndDate = DateTime.UtcNow.AddDays(120),
                    IsActive = false
                }
            });
            var leadId = db.SeedLeadAuditorUser(qmId);
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var resp = await client.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                AuditCycleId = null,
                StartDate = DateTime.UtcNow.Date,
                EndDate = DateTime.UtcNow.Date.AddDays(5),
                LeadAuditorUserId = leadId
            });

            Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
            var created = await resp.Content.ReadFromJsonAsync<AuditItemDto>();
            Assert.NotNull(created);
            Assert.Equal(latestActiveCycleId, created!.AuditCycleId);
            Assert.Equal("2026-C2-LATEST", created.AuditCycleCode);
        }

        [Fact]
        public async Task CreateAudit_IdempotencyConflictWithNonexistentCycleId_StillReturnsConflict()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitId, out var stdId, out _, out _, out _, out _);

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var leadId = db.SeedLeadAuditorUser(qmId);
            var activeCycleId = db.Store.AuditCycles.First(c => c.IsActive).Id;
            var idempotencyKey = "rem04-idempotency-" + Guid.NewGuid();
            var start = DateTime.UtcNow.Date;
            var end = DateTime.UtcNow.Date.AddDays(5);

            var firstResp = await client.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                AuditCycleId = activeCycleId,
                StartDate = start,
                EndDate = end,
                LeadAuditorUserId = leadId,
                IdempotencyKey = idempotencyKey
            });
            Assert.Equal(HttpStatusCode.Created, firstResp.StatusCode);

            var replayResp = await client.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                AuditCycleId = Guid.NewGuid(),
                StartDate = start,
                EndDate = end,
                LeadAuditorUserId = leadId,
                IdempotencyKey = idempotencyKey
            });
            Assert.Equal(HttpStatusCode.Conflict, replayResp.StatusCode);
        }

        [Fact]
        public async Task StandardsController_GetStandardById_ActiveStandard_ReturnsOk()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out _, out var activeStdId, out _, out _, out _, out _);

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var resp = await client.GetAsync($"/api/v1/standards/{activeStdId}");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

            var dto = await resp.Content.ReadFromJsonAsync<IsoStandardDto>();
            Assert.NotNull(dto);
            Assert.Equal(activeStdId, dto!.Id);
            Assert.Equal("ISO 21001:2018", dto.Code);
            Assert.True(dto.ClausesCount >= 1);
            Assert.True(dto.RequirementsCount >= 1);
        }

        [Fact]
        public async Task StandardsController_GetStandardById_InactiveStandard_ReturnsNotFound()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out _, out _, out _, out _, out _, out _);

            var inactiveStdId = Guid.NewGuid();
            db.Store.IsoStandards.Add(new IsoStandard
            {
                Id = inactiveStdId,
                Code = "ISO 9001:2008-RETIRED",
                TitleAr = "معيار غير نشط",
                TitleEn = "Inactive Standard",
                VersionYear = 2008,
                IsActive = false
            });
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var resp = await client.GetAsync($"/api/v1/standards/{inactiveStdId}");
            Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        }

        [Fact]
        public async Task Rem03_QualityOfficer_Revoke_SoftRevokesRole_AndPreservesHistoryRecords()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out _, out _, out _, out _, out _);

            var itUnitId = Guid.NewGuid();
            var officerId = Guid.NewGuid();
            var originalAssignedAt = new DateTime(2026, 1, 15, 8, 0, 0, DateTimeKind.Utc);
            var apptId = Guid.NewGuid();

            db.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = itUnitId,
                Code = "FACULTY_IT",
                NameAr = "كلية تكنولوجيا المعلومات",
                NameEn = "Faculty of IT",
                UnitType = "Faculty",
                IsActive = true
            });
            db.Store.Users.Add(new User
            {
                Id = officerId,
                Username = "qo.it.rem03",
                Email = "qo.it.rem03@zu.edu.jo",
                FullNameAr = "مسؤول جودة IT",
                FullNameEn = "IT Quality Officer",
                IsActive = true
            });
            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = officerId,
                    RoleName = "ROLE_QUALITY_OFFICER",
                    OrganizationalUnitId = itUnitId,
                    AssignedAtUtc = originalAssignedAt,
                    AssignedByUserId = qmId,
                    RevokedAtUtc = null
                },
                new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = officerId,
                    RoleName = "ROLE_LEAD_AUDITOR",
                    OrganizationalUnitId = null,
                    AssignedAtUtc = originalAssignedAt,
                    AssignedByUserId = qmId,
                    RevokedAtUtc = null
                },
                new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = officerId,
                    RoleName = "ROLE_QUALITY_OFFICER",
                    OrganizationalUnitId = hcUnitId,
                    AssignedAtUtc = originalAssignedAt,
                    AssignedByUserId = qmId,
                    RevokedAtUtc = null
                }
            });
            db.Store.QualityOfficerAppointments.Add(new QualityOfficerAppointment
            {
                Id = apptId,
                OrganizationalUnitId = itUnitId,
                NewOfficerUserId = officerId,
                AppointedByUserId = qmId,
                AppointmentStatus = "Active",
                EffectiveFromUtc = originalAssignedAt,
                Reason = "قرار تكليف أصلي محفوظ",
                TaskHandoverSummary = "[{\"TaskId\":\"T-1\",\"TaskDescription\":\"Follow-up\",\"Disposition\":\"Reassign\"}]"
            });
            db.Store.FixupNavigations();

            var qmClient = factory.CreateClient();
            qmClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var removeResp = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
            {
                OrganizationalUnitId = itUnitId,
                Reason = "إنهاء التكليف مع حفظ السجل التاريخي"
            });
            Assert.Equal(HttpStatusCode.OK, removeResp.StatusCode);

            // IT QO role assignment is soft-revoked and preserved with original metadata
            var itQoRole = Assert.Single(db.Store.UserRoleAssignments, r =>
                r.UserId == officerId && r.RoleName == "ROLE_QUALITY_OFFICER" && r.OrganizationalUnitId == itUnitId);
            Assert.NotNull(itQoRole.RevokedAtUtc);
            Assert.Equal(originalAssignedAt, itQoRole.AssignedAtUtc);
            Assert.Equal(qmId, itQoRole.AssignedByUserId);

            // Unrelated roles and other-unit QO roles remain active
            Assert.Contains(db.Store.UserRoleAssignments, r =>
                r.UserId == officerId && r.RoleName == "ROLE_LEAD_AUDITOR" && r.RevokedAtUtc == null);
            Assert.Contains(db.Store.UserRoleAssignments, r =>
                r.UserId == officerId && r.RoleName == "ROLE_QUALITY_OFFICER" && r.OrganizationalUnitId == hcUnitId && r.RevokedAtUtc == null);

            // Appointment history row is preserved as Terminated with original reason & handover summary
            var appt = Assert.Single(db.Store.QualityOfficerAppointments, a => a.Id == apptId);
            Assert.Equal("Terminated", appt.AppointmentStatus);
            Assert.NotNull(appt.EffectiveToUtc);
            Assert.Equal("إنهاء التكليف مع حفظ السجل التاريخي", appt.TerminationReason);
            Assert.Equal("قرار تكليف أصلي محفوظ", appt.Reason);
            Assert.Contains("T-1", appt.TaskHandoverSummary);
        }

        [Fact]
        public async Task Rem03_QualityOfficer_RevokedAssignment_ExcludedFromActiveQueries_AndAuthRejected()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out _, out _, out _, out _, out _);

            var secondUnitId = Guid.NewGuid();
            var officerId = Guid.NewGuid();
            var dualRoleUserId = Guid.NewGuid();
            var assignedAt = DateTime.UtcNow.AddDays(-5);

            db.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = secondUnitId,
                Code = "FACULTY_ENG",
                NameAr = "كلية الهندسة",
                NameEn = "Faculty of Engineering",
                UnitType = "Faculty",
                IsActive = true
            });

            var officerUser = new User
            {
                Id = officerId,
                Username = "qo.hc.rem03",
                EmployeeNumber = "49001",
                Email = "qo.hc.rem03@zu.edu.jo",
                FullNameAr = "مسؤول جودة المركز الصحي",
                FullNameEn = "HC Quality Officer",
                IsActive = true
            };
            var dualRoleUser = new User
            {
                Id = dualRoleUserId,
                Username = "qo.la.rem03",
                EmployeeNumber = "49002",
                Email = "qo.la.rem03@zu.edu.jo",
                FullNameAr = "مدقق ومسؤول جودة سابق",
                FullNameEn = "Dual Role Officer",
                IsActive = true
            };
            var hasher = new PasswordHasher<User>();
            officerUser.PasswordHash = hasher.HashPassword(officerUser, "ZuIso@2026!");
            dualRoleUser.PasswordHash = hasher.HashPassword(dualRoleUser, "ZuIso@2026!");
            db.Store.Users.AddRange(new[] { officerUser, dualRoleUser });

            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = officerId,
                    RoleName = "ROLE_QUALITY_OFFICER",
                    OrganizationalUnitId = hcUnitId,
                    AssignedAtUtc = assignedAt,
                    AssignedByUserId = qmId,
                    RevokedAtUtc = null
                },
                new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = dualRoleUserId,
                    RoleName = "ROLE_QUALITY_OFFICER",
                    OrganizationalUnitId = secondUnitId,
                    AssignedAtUtc = assignedAt,
                    AssignedByUserId = qmId,
                    RevokedAtUtc = null
                },
                new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = dualRoleUserId,
                    RoleName = "ROLE_LEAD_AUDITOR",
                    OrganizationalUnitId = null,
                    AssignedAtUtc = assignedAt,
                    AssignedByUserId = qmId,
                    RevokedAtUtc = null
                }
            });
            db.Store.QualityOfficerAppointments.AddRange(new[]
            {
                new QualityOfficerAppointment
                {
                    Id = Guid.NewGuid(),
                    OrganizationalUnitId = hcUnitId,
                    NewOfficerUserId = officerId,
                    AppointedByUserId = qmId,
                    AppointmentStatus = "Active",
                    EffectiveFromUtc = assignedAt,
                    Reason = "تكليف نشط للمركز الصحي"
                },
                new QualityOfficerAppointment
                {
                    Id = Guid.NewGuid(),
                    OrganizationalUnitId = secondUnitId,
                    NewOfficerUserId = dualRoleUserId,
                    AppointedByUserId = qmId,
                    AppointmentStatus = "Active",
                    EffectiveFromUtc = assignedAt,
                    Reason = "تكليف نشط لكلية الهندسة"
                }
            });
            db.Store.FixupNavigations();

            var qoClient = factory.CreateClient();
            qoClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(officerId, "ROLE_QUALITY_OFFICER"));

            // Before revocation: officer token works on scoped GET /api/v1/quality-officers
            var preResp = await qoClient.GetAsync("/api/v1/quality-officers");
            Assert.Equal(HttpStatusCode.OK, preResp.StatusCode);

            // QM revokes both officers
            var qmClient = factory.CreateClient();
            qmClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));
            Assert.Equal(HttpStatusCode.OK, (await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
            {
                OrganizationalUnitId = hcUnitId,
                Reason = "إنهاء التكليف والتحقق من سقوط الصلاحيات"
            })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
            {
                OrganizationalUnitId = secondUnitId,
                Reason = "إنهاء التكليف والتحقق من بقاء دور المدقق"
            })).StatusCode);

            // 1. Existing QO-only JWT must now fail with 403 Forbidden (revoked role stripped in OnTokenValidated)
            var postQoResp = await qoClient.GetAsync("/api/v1/quality-officers");
            Assert.Equal(HttpStatusCode.Forbidden, postQoResp.StatusCode);

            // 2. Active QO overview & Organization units exclude revoked officer
            var overviewResp = await qmClient.GetAsync("/api/v1/quality-officers");
            Assert.Equal(HttpStatusCode.OK, overviewResp.StatusCode);
            var overview = await overviewResp.Content.ReadFromJsonAsync<List<QualityOfficerItemDto>>();
            var hcOverview = Assert.Single(overview!, o => o.OrganizationalUnitId == hcUnitId);
            Assert.Equal("Unassigned", hcOverview.AppointmentStatus);
            Assert.Equal(Guid.Empty, hcOverview.OfficerUserId);

            var orgResp = await qmClient.GetAsync("/api/v1/organization/units");
            Assert.Equal(HttpStatusCode.OK, orgResp.StatusCode);
            var orgUnits = await orgResp.Content.ReadFromJsonAsync<List<OrganizationalUnitDto>>();
            var hcOrg = Assert.Single(orgUnits!, u => u.Id == hcUnitId);
            Assert.Null(hcOrg.ActiveQualityOfficerNameAr);

            // 3. Fresh login for dual-role user drops ROLE_QUALITY_OFFICER and unit while keeping ROLE_LEAD_AUDITOR and active account; QO-only login rejected (no active roles)
            var dualLoginResp = await factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto
            {
                EmployeeNumber = "49002",
                Password = "ZuIso@2026!"
            });
            Assert.Equal(HttpStatusCode.OK, dualLoginResp.StatusCode);
            var dualTokenDto = await dualLoginResp.Content.ReadFromJsonAsync<AuthTokenResponseDto>();
            Assert.NotNull(dualTokenDto);
            Assert.DoesNotContain("ROLE_QUALITY_OFFICER", dualTokenDto!.User.Roles);
            Assert.Contains("ROLE_LEAD_AUDITOR", dualTokenDto.User.Roles);
            Assert.Null(dualTokenDto.User.AssignedUnitId);

            var qoOnlyLoginResp = await factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto
            {
                EmployeeNumber = "49001",
                Password = "ZuIso@2026!"
            });
            Assert.Equal(HttpStatusCode.Unauthorized, qoOnlyLoginResp.StatusCode);

            using var scope = factory.Services.CreateScope();
            var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();
            Assert.Null(await authService.GetActiveOfficerUnitIdAsync(officerId));
            Assert.Null(await authService.GetActiveOfficerUnitIdAsync(dualRoleUserId));
            Assert.True(await authService.IsUserActiveAsync(officerId));
        }

        [Fact]
        public async Task Rem03_QualityOfficer_Candidates_ExcludesInactiveScannerAndActiveQo_ReIncludesRevoked_AndAppointRejectsInvalidTargets()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out _, out _, out _, out _, out _);

            var inactiveUserId = Guid.NewGuid();
            var scannerUserId = Guid.NewGuid();
            var activeQoUserId = Guid.NewGuid();
            var eligibleUserId = Guid.NewGuid();
            var inactiveUnitId = Guid.NewGuid();
            var assignedAt = DateTime.UtcNow.AddDays(-2);

            db.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = inactiveUnitId,
                Code = "RETIRED_UNIT",
                NameAr = "وحدة غير نشطة",
                NameEn = "Inactive Unit",
                UnitType = "Department",
                IsActive = false
            });

            db.Store.Users.AddRange(new[]
            {
                new User { Id = inactiveUserId, Username = "inactive.user", Email = "inactive@zu.edu.jo", FullNameAr = "مستخدم معطل", FullNameEn = "Inactive User", IsActive = false },
                new User { Id = scannerUserId, Username = "scanner.svc", Email = "scanner@zu.edu.jo", FullNameAr = "حساب فحص", FullNameEn = "Scanner Service", IsActive = true },
                new User { Id = activeQoUserId, Username = "active.qo", Email = "active.qo@zu.edu.jo", FullNameAr = "مسؤول نشط", FullNameEn = "Active QO", IsActive = true },
                new User { Id = eligibleUserId, Username = "eligible.user", Email = "eligible@zu.edu.jo", FullNameAr = "مرشح مؤهل", FullNameEn = "Eligible Candidate", IsActive = true }
            });
            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = scannerUserId, RoleName = AuthService.ReservedScannerServiceRole, AssignedByUserId = qmId },
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = activeQoUserId, RoleName = "ROLE_QUALITY_OFFICER", OrganizationalUnitId = hcUnitId, AssignedAtUtc = assignedAt, AssignedByUserId = qmId }
            });
            db.Store.QualityOfficerAppointments.Add(new QualityOfficerAppointment
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = hcUnitId,
                NewOfficerUserId = activeQoUserId,
                AppointedByUserId = qmId,
                AppointmentStatus = "Active",
                EffectiveFromUtc = assignedAt,
                Reason = "تكليف حالي"
            });
            db.Store.FixupNavigations();

            var qmClient = factory.CreateClient();
            qmClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            // Candidates list must exclude inactive user, scanner service account, and active QO for the target unit
            var candidatesResp = await qmClient.GetAsync($"/api/v1/quality-officers/candidates?unitId={hcUnitId}");
            Assert.Equal(HttpStatusCode.OK, candidatesResp.StatusCode);
            var candidates = await candidatesResp.Content.ReadFromJsonAsync<List<CandidateUserDto>>();
            Assert.DoesNotContain(candidates!, c => c.Id == inactiveUserId);
            Assert.DoesNotContain(candidates!, c => c.Id == scannerUserId);
            Assert.DoesNotContain(candidates!, c => c.Id == activeQoUserId);
            Assert.Contains(candidates!, c => c.Id == eligibleUserId);

            // Appointing inactive target, scanner account, or inactive unit must be rejected
            var badInactive = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
            {
                OrganizationalUnitId = hcUnitId,
                NewOfficerUserId = inactiveUserId,
                Reason = "محاولة تكليف مستخدم معطل"
            });
            Assert.Equal(HttpStatusCode.BadRequest, badInactive.StatusCode);

            var badScanner = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
            {
                OrganizationalUnitId = hcUnitId,
                NewOfficerUserId = scannerUserId,
                Reason = "محاولة تكليف حساب فحص"
            });
            Assert.Equal(HttpStatusCode.BadRequest, badScanner.StatusCode);

            var badUnit = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
            {
                OrganizationalUnitId = inactiveUnitId,
                NewOfficerUserId = eligibleUserId,
                Reason = "محاولة تكليف على وحدة غير نشطة"
            });
            Assert.Equal(HttpStatusCode.BadRequest, badUnit.StatusCode);

            // After revoking activeQoUserId, they become eligible again in candidates
            var removeResp = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
            {
                OrganizationalUnitId = hcUnitId,
                Reason = "إنهاء التكليف لإعادة إتاحة الترشح"
            });
            Assert.Equal(HttpStatusCode.OK, removeResp.StatusCode);

            var postRevokeCandidatesResp = await qmClient.GetAsync($"/api/v1/quality-officers/candidates?unitId={hcUnitId}");
            Assert.Equal(HttpStatusCode.OK, postRevokeCandidatesResp.StatusCode);
            var postRevokeCandidates = await postRevokeCandidatesResp.Content.ReadFromJsonAsync<List<CandidateUserDto>>();
            Assert.Contains(postRevokeCandidates!, c => c.Id == activeQoUserId);
        }

        [Fact]
        public async Task Rem03_QualityOfficer_AuthorizationAndReadScope_QmAllowed_NonQmForbidden_AndScopedReads()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out _, out _, out _, out _, out _);

            var secondUnitId = Guid.NewGuid();
            var qoHcUserId = Guid.NewGuid();
            var leadAuditorUserId = Guid.NewGuid();
            var hcRepUserId = Guid.NewGuid();
            var candidateUserId = Guid.NewGuid();

            db.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = secondUnitId,
                Code = "FACULTY_ENG",
                NameAr = "كلية الهندسة",
                NameEn = "Faculty of Engineering",
                UnitType = "Faculty",
                IsActive = true
            });
            db.Store.Users.AddRange(new[]
            {
                new User { Id = qoHcUserId, Username = "qo.hc", Email = "qo.hc@zu.edu.jo", FullNameAr = "مسؤول المركز", FullNameEn = "HC Officer", IsActive = true },
                new User { Id = leadAuditorUserId, Username = "la.user", Email = "la@zu.edu.jo", FullNameAr = "مدقق رئيسي", FullNameEn = "Lead Auditor", IsActive = true },
                new User { Id = hcRepUserId, Username = "hc.rep", Email = "rep@zu.edu.jo", FullNameAr = "ممثل المركز", FullNameEn = "HC Rep", IsActive = true },
                new User { Id = candidateUserId, Username = "cand.user", Email = "cand@zu.edu.jo", FullNameAr = "مرشح", FullNameEn = "Candidate", IsActive = true }
            });
            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qoHcUserId, RoleName = "ROLE_QUALITY_OFFICER", OrganizationalUnitId = hcUnitId, AssignedByUserId = qmId },
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = leadAuditorUserId, RoleName = "ROLE_LEAD_AUDITOR", AssignedByUserId = qmId },
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = hcRepUserId, RoleName = "ROLE_HEALTH_CENTER_REP", OrganizationalUnitId = hcUnitId, AssignedByUserId = qmId }
            });
            db.Store.QualityOfficerAppointments.Add(new QualityOfficerAppointment
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = hcUnitId,
                NewOfficerUserId = qoHcUserId,
                AppointedByUserId = qmId,
                AppointmentStatus = "Active",
                EffectiveFromUtc = DateTime.UtcNow.AddDays(-3),
                Reason = "تكليف المركز الصحي"
            });
            db.Store.FixupNavigations();

            // Non-QM callers cannot access candidates, appoint, or remove
            foreach (var (userId, role) in new[]
            {
                (qoHcUserId, "ROLE_QUALITY_OFFICER"),
                (leadAuditorUserId, "ROLE_LEAD_AUDITOR"),
                (hcRepUserId, "ROLE_HEALTH_CENTER_REP")
            })
            {
                var client = factory.CreateClient();
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(userId, role));

                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/quality-officers/candidates?unitId={hcUnitId}")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
                {
                    OrganizationalUnitId = hcUnitId,
                    NewOfficerUserId = candidateUserId,
                    Reason = "محاولة غير مصرح بها للتكليف"
                })).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
                {
                    OrganizationalUnitId = hcUnitId,
                    Reason = "محاولة غير مصرح بها للإنهاء"
                })).StatusCode);
            }

            // Direct service defense-in-depth rejects non-QM caller
            using (var scope = factory.Services.CreateScope())
            {
                var svc = scope.ServiceProvider.GetRequiredService<IQualityOfficerService>();
                await Assert.ThrowsAsync<QualityManagerAuthorizationException>(() => svc.AppointOfficerAsync(new AppointOfficerRequest
                {
                    OrganizationalUnitId = hcUnitId,
                    NewOfficerUserId = candidateUserId,
                    Reason = "استدعاء مباشر غير مصرح به"
                }, qoHcUserId));
                await Assert.ThrowsAsync<QualityManagerAuthorizationException>(() => svc.RemoveOfficerAsync(new RemoveOfficerRequest
                {
                    OrganizationalUnitId = hcUnitId,
                    Reason = "استدعاء إنهاء مباشر غير مصرح به"
                }, leadAuditorUserId));
            }

            // QO read scope: only sees own unit in GetOfficers and allowed unit in GetHistory
            var qoClient = factory.CreateClient();
            qoClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qoHcUserId, "ROLE_QUALITY_OFFICER"));

            var qoOverviewResp = await qoClient.GetAsync("/api/v1/quality-officers");
            Assert.Equal(HttpStatusCode.OK, qoOverviewResp.StatusCode);
            var qoOverview = await qoOverviewResp.Content.ReadFromJsonAsync<List<QualityOfficerItemDto>>();
            var onlyUnit = Assert.Single(qoOverview!);
            Assert.Equal(hcUnitId, onlyUnit.OrganizationalUnitId);

            Assert.Equal(HttpStatusCode.OK, (await qoClient.GetAsync($"/api/v1/quality-officers/history/{hcUnitId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoClient.GetAsync($"/api/v1/quality-officers/history/{secondUnitId}")).StatusCode);

            // QM can appoint, replace (preserving previous Superceded + RevokedAtUtc), and see all active units
            var qmClient = factory.CreateClient();
            qmClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var replaceResp = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
            {
                OrganizationalUnitId = hcUnitId,
                NewOfficerUserId = candidateUserId,
                Reason = "استبدال مسؤول الجودة بصلاحية مدير الجودة"
            });
            Assert.Equal(HttpStatusCode.Created, replaceResp.StatusCode);

            var unitAppts = db.Store.QualityOfficerAppointments.Where(a => a.OrganizationalUnitId == hcUnitId).ToList();
            Assert.Equal(2, unitAppts.Count);
            Assert.Single(unitAppts, a => a.AppointmentStatus == "Superceded" && a.NewOfficerUserId == qoHcUserId && a.EffectiveToUtc != null);
            Assert.Single(unitAppts, a => a.AppointmentStatus == "Active" && a.NewOfficerUserId == candidateUserId && a.EffectiveToUtc == null);

            var unitRoles = db.Store.UserRoleAssignments.Where(r => r.OrganizationalUnitId == hcUnitId && r.RoleName == "ROLE_QUALITY_OFFICER").ToList();
            Assert.Single(unitRoles, r => r.UserId == qoHcUserId && r.RevokedAtUtc != null);
            Assert.Single(unitRoles, r => r.UserId == candidateUserId && r.RevokedAtUtc == null);

            // Second remove after already unassigned returns 409 Conflict without corrupting history
            Assert.Equal(HttpStatusCode.OK, (await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
            {
                OrganizationalUnitId = hcUnitId,
                Reason = "إنهاء أول سليم"
            })).StatusCode);

            var snapshotTerminatedAt = db.Store.QualityOfficerAppointments.Where(a => a.OrganizationalUnitId == hcUnitId && a.NewOfficerUserId == candidateUserId).Select(a => a.EffectiveToUtc).Single();
            var secondRemoveResp = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
            {
                OrganizationalUnitId = hcUnitId,
                Reason = "محاولة إنهاء ثانية مكررة"
            });
            Assert.Equal(HttpStatusCode.Conflict, secondRemoveResp.StatusCode);
            Assert.Equal(snapshotTerminatedAt, db.Store.QualityOfficerAppointments.Where(a => a.OrganizationalUnitId == hcUnitId && a.NewOfficerUserId == candidateUserId).Select(a => a.EffectiveToUtc).Single());
        }

        [Fact]
        public async Task Rem03_QualityOfficer_ConcurrentAppointRequests_MaintainSingleActiveAssignmentAndRole()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out _, out _, out _, out _, out _);

            var user1Id = Guid.NewGuid();
            var user2Id = Guid.NewGuid();
            var user3Id = Guid.NewGuid();
            db.Store.Users.AddRange(new[]
            {
                new User { Id = user1Id, Username = "cand.1", Email = "c1@zu.edu.jo", FullNameAr = "مرشح 1", FullNameEn = "Candidate 1", IsActive = true },
                new User { Id = user2Id, Username = "cand.2", Email = "c2@zu.edu.jo", FullNameAr = "مرشح 2", FullNameEn = "Candidate 2", IsActive = true },
                new User { Id = user3Id, Username = "cand.3", Email = "c3@zu.edu.jo", FullNameAr = "مرشح 3", FullNameEn = "Candidate 3", IsActive = true }
            });
            db.Store.FixupNavigations();

            var token = MintJwt(qmId, "ROLE_QUALITY_MANAGER");
            var clients = Enumerable.Range(0, 3).Select(_ =>
            {
                var c = factory.CreateClient();
                c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
                return c;
            }).ToArray();

            var responses = await Task.WhenAll(
                clients[0].PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest { OrganizationalUnitId = hcUnitId, NewOfficerUserId = user1Id, Reason = "تكليف متزامن رقم 1" }),
                clients[1].PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest { OrganizationalUnitId = hcUnitId, NewOfficerUserId = user2Id, Reason = "تكليف متزامن رقم 2" }),
                clients[2].PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest { OrganizationalUnitId = hcUnitId, NewOfficerUserId = user3Id, Reason = "تكليف متزامن رقم 3" })
            );

            Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));

            var activeAppts = db.Store.QualityOfficerAppointments
                .Where(a => a.OrganizationalUnitId == hcUnitId && a.AppointmentStatus == "Active" && a.EffectiveToUtc == null)
                .ToList();
            Assert.Single(activeAppts);
            Assert.Equal(2, db.Store.QualityOfficerAppointments.Count(a => a.OrganizationalUnitId == hcUnitId && a.AppointmentStatus == "Superceded" && a.EffectiveToUtc != null));

            var activeRoles = db.Store.UserRoleAssignments
                .Where(r => r.OrganizationalUnitId == hcUnitId && r.RoleName == "ROLE_QUALITY_OFFICER" && r.RevokedAtUtc == null)
                .ToList();
            Assert.Single(activeRoles);
            Assert.Equal(activeAppts[0].NewOfficerUserId, activeRoles[0].UserId);
            Assert.Equal(2, db.Store.UserRoleAssignments.Count(r => r.OrganizationalUnitId == hcUnitId && r.RoleName == "ROLE_QUALITY_OFFICER" && r.RevokedAtUtc != null));
        }

        [Fact]
        public async Task Rem032_CandidateEligibility_MultiUnitMatrix_Validation_AndDuplicateSameUnitConflict()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var unitAId, out _, out _, out _, out _, out _);

            var unitBId = Guid.NewGuid();
            var inactiveUnitId = Guid.NewGuid();
            db.Store.OrganizationalUnits.AddRange(new[]
            {
                new OrganizationalUnit
                {
                    Id = unitBId,
                    Code = "FAC_SCIENCE",
                    NameAr = "كلية العلوم",
                    NameEn = "Faculty of Science",
                    UnitType = "Faculty",
                    IsActive = true
                },
                new OrganizationalUnit
                {
                    Id = inactiveUnitId,
                    Code = "OLD_CENTER",
                    NameAr = "مركز ملغى",
                    NameEn = "Inactive Center",
                    UnitType = "Administrative",
                    IsActive = false
                }
            });

            var eligibleNoRoleId = Guid.NewGuid();
            var qoUnitAId = Guid.NewGuid();
            var revokedFormerQoId = Guid.NewGuid();
            var inactiveUserId = Guid.NewGuid();
            var scannerUserId = Guid.NewGuid();

            db.Store.Users.AddRange(new[]
            {
                new User { Id = eligibleNoRoleId, Username = "eligible.user", Email = "eligible@zu.edu.jo", FullNameAr = "مرشح مؤهل", FullNameEn = "Eligible", IsActive = true },
                new User { Id = qoUnitAId, Username = "qo.a", Email = "qo.a@zu.edu.jo", FullNameAr = "مسؤول وحدة أ", FullNameEn = "QO Unit A", IsActive = true },
                new User { Id = revokedFormerQoId, Username = "former.qo", Email = "former@zu.edu.jo", FullNameAr = "مسؤول سابق", FullNameEn = "Former QO", IsActive = true },
                new User { Id = inactiveUserId, Username = "inactive.u", Email = "inactive@zu.edu.jo", FullNameAr = "مستخدم معطل", FullNameEn = "Inactive", IsActive = false },
                new User { Id = scannerUserId, Username = "scanner.svc", Email = "scanner@zu.edu.jo", FullNameAr = "فاحص أمني", FullNameEn = "Scanner", IsActive = true }
            });

            var now = DateTime.UtcNow;
            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qoUnitAId, RoleName = "ROLE_QUALITY_OFFICER", OrganizationalUnitId = unitAId, AssignedByUserId = qmId, AssignedAtUtc = now.AddDays(-10) },
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = revokedFormerQoId, RoleName = "ROLE_QUALITY_OFFICER", OrganizationalUnitId = unitAId, AssignedByUserId = qmId, AssignedAtUtc = now.AddDays(-30), RevokedAtUtc = now.AddDays(-15) },
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = scannerUserId, RoleName = AuthService.ReservedScannerServiceRole, AssignedByUserId = qmId, AssignedAtUtc = now.AddDays(-20) }
            });

            db.Store.QualityOfficerAppointments.AddRange(new[]
            {
                new QualityOfficerAppointment
                {
                    Id = Guid.NewGuid(),
                    OrganizationalUnitId = unitAId,
                    NewOfficerUserId = qoUnitAId,
                    AppointedByUserId = qmId,
                    AppointmentStatus = "Active",
                    EffectiveFromUtc = now.AddDays(-10),
                    Reason = "تكليف نشط في الوحدة أ"
                },
                new QualityOfficerAppointment
                {
                    Id = Guid.NewGuid(),
                    OrganizationalUnitId = unitAId,
                    NewOfficerUserId = revokedFormerQoId,
                    AppointedByUserId = qmId,
                    AppointmentStatus = "Terminated",
                    EffectiveFromUtc = now.AddDays(-30),
                    EffectiveToUtc = now.AddDays(-15),
                    Reason = "تكليف سابق",
                    TerminationReason = "إنهاء التكليف السابق"
                }
            });
            db.Store.FixupNavigations();

            var qmClient = factory.CreateClient();
            qmClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            // 1-6: Candidate eligibility for Unit A
            var unitAResp = await qmClient.GetAsync($"/api/v1/quality-officers/candidates?unitId={unitAId}");
            Assert.Equal(HttpStatusCode.OK, unitAResp.StatusCode);
            var unitACandidates = await unitAResp.Content.ReadFromJsonAsync<List<CandidateUserDto>>();
            Assert.Contains(unitACandidates!, c => c.Id == eligibleNoRoleId);
            Assert.Contains(unitACandidates!, c => c.Id == revokedFormerQoId);
            Assert.DoesNotContain(unitACandidates!, c => c.Id == qoUnitAId);
            Assert.DoesNotContain(unitACandidates!, c => c.Id == inactiveUserId);
            Assert.DoesNotContain(unitACandidates!, c => c.Id == scannerUserId);

            // 2: Active QO in Unit A IS eligible for Unit B
            var unitBResp = await qmClient.GetAsync($"/api/v1/quality-officers/candidates?unitId={unitBId}");
            Assert.Equal(HttpStatusCode.OK, unitBResp.StatusCode);
            var unitBCandidates = await unitBResp.Content.ReadFromJsonAsync<List<CandidateUserDto>>();
            Assert.Contains(unitBCandidates!, c => c.Id == qoUnitAId);
            Assert.Contains(unitBCandidates!, c => c.Id == eligibleNoRoleId);
            Assert.DoesNotContain(unitBCandidates!, c => c.Id == inactiveUserId);
            Assert.DoesNotContain(unitBCandidates!, c => c.Id == scannerUserId);

            // 7-8: Missing, empty, nonexistent, or inactive unitId rejected consistently with 400 BadRequest
            Assert.Equal(HttpStatusCode.BadRequest, (await qmClient.GetAsync("/api/v1/quality-officers/candidates")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await qmClient.GetAsync($"/api/v1/quality-officers/candidates?unitId={Guid.Empty}")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await qmClient.GetAsync($"/api/v1/quality-officers/candidates?unitId={Guid.NewGuid()}")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await qmClient.GetAsync($"/api/v1/quality-officers/candidates?unitId={inactiveUnitId}")).StatusCode);

            // 9: Direct duplicate appoint of active QO to the same Unit A is rejected (409 Conflict)
            var dupSameUnitResp = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
            {
                OrganizationalUnitId = unitAId,
                NewOfficerUserId = qoUnitAId,
                Reason = "محاولة إعادة تكليف نفس مسؤول الجودة على نفس الوحدة"
            });
            Assert.Equal(HttpStatusCode.Conflict, dupSameUnitResp.StatusCode);
            Assert.Single(db.Store.QualityOfficerAppointments, a => a.OrganizationalUnitId == unitAId && a.NewOfficerUserId == qoUnitAId && a.AppointmentStatus == "Active");
            Assert.Single(db.Store.UserRoleAssignments, r => r.OrganizationalUnitId == unitAId && r.UserId == qoUnitAId && r.RoleName == "ROLE_QUALITY_OFFICER" && r.RevokedAtUtc == null);

            // 10: Valid multi-unit appointment of qoUnitAId to Unit B succeeds and preserves Unit A assignment & role
            var appointUnitBResp = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
            {
                OrganizationalUnitId = unitBId,
                NewOfficerUserId = qoUnitAId,
                Reason = "تكليف متعدد الوحدات في كلية العلوم"
            });
            Assert.Equal(HttpStatusCode.Created, appointUnitBResp.StatusCode);

            // Unit A stays intact AND Unit B is now active
            Assert.Single(db.Store.QualityOfficerAppointments, a => a.OrganizationalUnitId == unitAId && a.NewOfficerUserId == qoUnitAId && a.AppointmentStatus == "Active" && a.EffectiveToUtc == null);
            Assert.Single(db.Store.QualityOfficerAppointments, a => a.OrganizationalUnitId == unitBId && a.NewOfficerUserId == qoUnitAId && a.AppointmentStatus == "Active" && a.EffectiveToUtc == null);
            Assert.Single(db.Store.UserRoleAssignments, r => r.OrganizationalUnitId == unitAId && r.UserId == qoUnitAId && r.RoleName == "ROLE_QUALITY_OFFICER" && r.RevokedAtUtc == null);
            Assert.Single(db.Store.UserRoleAssignments, r => r.OrganizationalUnitId == unitBId && r.UserId == qoUnitAId && r.RoleName == "ROLE_QUALITY_OFFICER" && r.RevokedAtUtc == null);

            // 3: Now active in Unit B -> excluded from ?unitId={unitBId}
            var unitBAfterResp = await qmClient.GetAsync($"/api/v1/quality-officers/candidates?unitId={unitBId}");
            Assert.Equal(HttpStatusCode.OK, unitBAfterResp.StatusCode);
            var unitBAfterCandidates = await unitBAfterResp.Content.ReadFromJsonAsync<List<CandidateUserDto>>();
            Assert.DoesNotContain(unitBAfterCandidates!, c => c.Id == qoUnitAId);
        }

        [Fact]
        public async Task Rem032_ReportPreview_RequiresActiveOfficerAndRole_AndPreservesFinalizedSnapshot()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out var cycleId, out _, out _, out _);

            var qoUserId = Guid.NewGuid();
            const string qoName = "أ. مسؤول جودة المركز النشط";
            db.Store.Users.Add(new User
            {
                Id = qoUserId,
                Username = "qo.hc.report",
                Email = "qo.hc.report@zu.edu.jo",
                FullNameAr = qoName,
                FullNameEn = "Active HC Officer",
                IsActive = true
            });

            var roleId = Guid.NewGuid();
            db.Store.UserRoleAssignments.Add(new UserRoleAssignment
            {
                Id = roleId,
                UserId = qoUserId,
                RoleName = "ROLE_QUALITY_OFFICER",
                OrganizationalUnitId = hcUnitId,
                AssignedByUserId = qmId,
                AssignedAtUtc = DateTime.UtcNow.AddDays(-5)
            });

            var apptId = Guid.NewGuid();
            db.Store.QualityOfficerAppointments.Add(new QualityOfficerAppointment
            {
                Id = apptId,
                OrganizationalUnitId = hcUnitId,
                NewOfficerUserId = qoUserId,
                AppointedByUserId = qmId,
                AppointmentStatus = "Active",
                EffectiveFromUtc = DateTime.UtcNow.AddDays(-5),
                Reason = "تكليف نشط للمركز الصحي"
            });

            var audit = new Audit
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                AuditCycleId = cycleId,
                LeadAuditorUserId = qmId,
                CurrentStatus = "InProgress",
                StartDate = DateTime.UtcNow.AddDays(-2),
                EndDate = DateTime.UtcNow.AddDays(5)
            };
            db.Store.Audits.Add(audit);
            db.Store.FixupNavigations();

            var qmClient = factory.CreateClient();
            qmClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            // 11: Active QO + active role + active user appears in unfinalized report preview
            var activePreviewResp = await qmClient.GetAsync($"/api/v1/audits/{audit.Id}/report/preview");
            Assert.Equal(HttpStatusCode.OK, activePreviewResp.StatusCode);
            var activePreview = await activePreviewResp.Content.ReadFromJsonAsync<OfficialAuditReportDto>();
            var activeRepSig = Assert.Single(activePreview!.Section10Approvals.Signatures, s => s.RoleEn == "Entity Representative");
            Assert.Equal(qoName, activeRepSig.NameAr);

            // 13: Orphaned active appointment with revoked ROLE_QUALITY_OFFICER must be excluded from unfinalized preview
            var role = db.Store.UserRoleAssignments.Single(r => r.Id == roleId);
            role.RevokedAtUtc = DateTime.UtcNow;
            var revokedRolePreviewResp = await qmClient.GetAsync($"/api/v1/audits/{audit.Id}/report/preview");
            Assert.Equal(HttpStatusCode.OK, revokedRolePreviewResp.StatusCode);
            var revokedRolePreview = await revokedRolePreviewResp.Content.ReadFromJsonAsync<OfficialAuditReportDto>();
            Assert.Equal("غير محدد (الجهة الخاضعة للتدقيق)", Assert.Single(revokedRolePreview!.Section10Approvals.Signatures, s => s.RoleEn == "Entity Representative").NameAr);

            // Restore active role, then test #14: inactive user must be excluded from unfinalized preview
            role.RevokedAtUtc = null;
            var qoUser = db.Store.Users.Single(u => u.Id == qoUserId);
            qoUser.IsActive = false;
            var inactiveUserPreviewResp = await qmClient.GetAsync($"/api/v1/audits/{audit.Id}/report/preview");
            Assert.Equal(HttpStatusCode.OK, inactiveUserPreviewResp.StatusCode);
            var inactiveUserPreview = await inactiveUserPreviewResp.Content.ReadFromJsonAsync<OfficialAuditReportDto>();
            Assert.Equal("غير محدد (الجهة الخاضعة للتدقيق)", Assert.Single(inactiveUserPreview!.Section10Approvals.Signatures, s => s.RoleEn == "Entity Representative").NameAr);

            // Restore active user, then test #12: terminated appointment excluded from unfinalized preview
            qoUser.IsActive = true;
            var appt = db.Store.QualityOfficerAppointments.Single(a => a.Id == apptId);
            appt.AppointmentStatus = "Terminated";
            appt.EffectiveToUtc = DateTime.UtcNow;
            appt.TerminationReason = "إنهاء التكليف";
            var terminatedPreviewResp = await qmClient.GetAsync($"/api/v1/audits/{audit.Id}/report/preview");
            Assert.Equal(HttpStatusCode.OK, terminatedPreviewResp.StatusCode);
            var terminatedPreview = await terminatedPreviewResp.Content.ReadFromJsonAsync<OfficialAuditReportDto>();
            Assert.Equal("غير محدد (الجهة الخاضعة للتدقيق)", Assert.Single(terminatedPreview!.Section10Approvals.Signatures, s => s.RoleEn == "Entity Representative").NameAr);

            // Restore active appointment for finalization, then test #15: Finalized report retains persisted sign-off after revocation
            appt.AppointmentStatus = "Active";
            appt.EffectiveToUtc = null;
            appt.TerminationReason = null;

            db.Store.AuditAuthorizationGates.Add(new AuditAuthorizationGate
            {
                Id = Guid.NewGuid(),
                AuditId = audit.Id,
                AuthorizationStatus = "AuthorizedByReference",
                ProvenanceStatus = "QmAttestedWithSupportingDocument",
                ProgrammeReferenceCode = "ZU-PRG-2026-REM032",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                IssuingAuthority = "Quality Assurance Council",
                DocumentTitle = "Annual Internal Audit Charter 2026/2027",
                IssueDate = new DateTime(2026, 10, 1),
                SourceDocumentId = "CHARTER-2026-REM032",
                AttestedByUserId = qmId,
                AttestedAtUtc = DateTime.UtcNow,
                AttestationStatement = "QM attested.",
                HistoricalReferenceCode = "TOP-0365",
                AuthorizedByUserId = qmId,
                AuthorizedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            });
            db.Store.FixupNavigations();

            var finalizeResp = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/report/finalize", new FinalizeOfficialReportRequest
            {
                AuditType = "Periodic",
                ComplianceLevel = "Compliant",
                RiskLevel = "Low",
                ConclusionSummaryAr = "اعتماد التقرير الرسمي قبل إنهاء تكليف مسؤول الجودة."
            });
            Assert.Equal(HttpStatusCode.OK, finalizeResp.StatusCode);
            var finalized = await finalizeResp.Content.ReadFromJsonAsync<OfficialAuditReportDto>();
            Assert.Equal(qoName, Assert.Single(finalized!.Section10Approvals.Signatures, s => s.RoleEn == "Entity Representative").NameAr);

            // Revoke the QO via API after report finalization
            var removeResp = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
            {
                OrganizationalUnitId = hcUnitId,
                Reason = "إنهاء التكليف بعد اعتماد التقرير النهائي"
            });
            Assert.Equal(HttpStatusCode.OK, removeResp.StatusCode);

            // Finalized report continues returning the persisted historical sign-off name
            var postRevokeFinalizedResp = await qmClient.GetAsync($"/api/v1/audits/{audit.Id}/report/preview");
            Assert.Equal(HttpStatusCode.OK, postRevokeFinalizedResp.StatusCode);
            var postRevokeFinalized = await postRevokeFinalizedResp.Content.ReadFromJsonAsync<OfficialAuditReportDto>();
            Assert.Equal("Finalized", postRevokeFinalized!.ReportStatus);
            Assert.Equal(qoName, Assert.Single(postRevokeFinalized.Section10Approvals.Signatures, s => s.RoleEn == "Entity Representative").NameAr);
        }
    }
}
