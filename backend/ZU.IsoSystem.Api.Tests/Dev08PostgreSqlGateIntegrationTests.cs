using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class Dev08PostgreSqlGateIntegrationTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;

        public Dev08PostgreSqlGateIntegrationTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
        }

        [Fact]
        public async Task PostgreSql_EnforcesXorFindingAttribution_AuthorizationGates_AndDiagnosticLock_AtApiAndSqlLayers()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var units = await (await qmClient.GetAsync("/api/v1/organization/units")).Content.ReadFromJsonAsync<List<OrganizationalUnitDto>>();
            var standards = await (await qmClient.GetAsync("/api/v1/standards")).Content.ReadFromJsonAsync<List<IsoStandardDto>>();
            var hcUnit = units!.Single(u => u.Code == "HEALTH_CENTER");
            var isoStd = standards!.FirstOrDefault(s => s.Code == "ISO_9001_2015") ?? standards!.First();

            var catalog = await (await qmClient.GetAsync($"/api/v1/standards/{isoStd.Id}/catalog")).Content.ReadFromJsonAsync<IsoStandardCatalogDto>();
            var firstReqId = catalog!.Clauses.SelectMany(c => c.Requirements).First().RequirementId;

            var createAuditResp = await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnit.Id,
                IsoStandardId = isoStd.Id,
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                ScopeDescription = "DEV-08 PostgreSQL Gate & XOR Verification Audit",
                IdempotencyKey = $"DEV08_PG_{Guid.NewGuid():N}"
            });
            Assert.Equal(HttpStatusCode.Created, createAuditResp.StatusCode);
            var audit = await createAuditResp.Content.ReadFromJsonAsync<AuditDetailDto>();
            Assert.NotNull(audit);

            var ws = await (await qmClient.GetAsync($"/api/v1/audits/{audit!.Id}/checklist")).Content.ReadFromJsonAsync<AuditChecklistWorkspaceDto>();
            var firstQ = ws!.Domains.First().Questions.First();

            // 1. DEV08-01 API & DB SQL XOR checks
            var dualFindingResp = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/findings", new LogAuditFindingRequest
            {
                IsoRequirementId = firstReqId,
                ChecklistQuestionId = firstQ.QuestionId,
                FindingType = "Observation",
                Description = "Dual source finding attempt must be rejected cleanly on PG."
            });
            Assert.Equal(HttpStatusCode.BadRequest, dualFindingResp.StatusCode);

            var mixedChecklistFindingResp = await qmClient.PostAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/checklist/questions/{firstQ.QuestionId}/findings",
                new CreateChecklistQuestionFindingRequest
                {
                    FindingType = "Observation",
                    Description = "Checklist question finding attempting to mix OptionalIsoRequirementId.",
                    OptionalIsoRequirementId = firstReqId
                });
            Assert.Equal(HttpStatusCode.BadRequest, mixedChecklistFindingResp.StatusCode);

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();

                // Storage validator attempting BOTH iso_requirement_id and checklist_question_id must hit SQLSTATE 23514
                db.AuditFindings.Add(new AuditFinding
                {
                    Id = Guid.NewGuid(),
                    AuditId = audit.Id,
                    IsoRequirementId = firstReqId,
                    ChecklistQuestionId = firstQ.QuestionId,
                    FindingType = "Observation",
                    Description = "Storage XOR bypass test",
                    Status = "Open",
                    LoggedByUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                    LoggedAtUtc = DateTime.UtcNow,
                    ResponseDueDate = DateTime.UtcNow.Date
                });
                var xorEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", xorEx.SqlState);

                // Storage validator attempting Finalized official_audit_reports while PendingCurrentAuthorization hits SQLSTATE 23514
                db.OfficialAuditReports.Add(new OfficialAuditReport
                {
                    Id = Guid.NewGuid(),
                    AuditId = audit.Id,
                    ReportNumber = "ZU-SQL-BYPASS-01",
                    AuditType = "Periodic",
                    ReportStatus = "Finalized",
                    ComplianceLevelAr = "ممتثل",
                    ComplianceLevelEn = "Compliant",
                    CompliancePercentage = 100.0,
                    RiskLevelAr = "منخفض",
                    RiskLevelEn = "Low",
                    ConclusionSummaryAr = "summary",
                    ConclusionSummaryEn = "summary",
                    SnapshotPayloadJson = "{}",
                    ContentSha256 = new string('a', 64),
                    FinalizedByUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                    FinalizedAtUtc = DateTime.UtcNow,
                    CreatedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                });
                var sqlFinalizeEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", sqlFinalizeEx.SqlState);

                // Storage validator attempting Closed transition on audits while PendingCurrentAuthorization hits SQLSTATE 23514
                var trackedAudit = await db.Audits.FindAsync(audit.Id);
                Assert.NotNull(trackedAudit);
                trackedAudit!.CurrentStatus = "Closed";
                var sqlCloseEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", sqlCloseEx.SqlState);
            }

            // 2. DEV08-02 API Finalize & Placeholder checks while PendingCurrentAuthorization
            var pendingFinalizeResp = await qmClient.PostAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/report/finalize",
                new FinalizeOfficialReportRequest { AuditType = "Periodic", ComplianceLevel = "Compliant", RiskLevel = "Low" });
            Assert.Equal(HttpStatusCode.Conflict, pendingFinalizeResp.StatusCode);

            var badPlaceholderResp = await qmClient.PutAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/checklist/authorization",
                new UpdateAuditAuthorizationGateRequest
                {
                    AuthorizationStatus = "AuthorizedByReference",
                    ProgrammeReferenceCode = "PENDING",
                    CycleLabel = "2026/2027",
                    ApplicableUnitCode = "HEALTH_CENTER",
                    IssuingAuthority = "Quality Assurance Council",
                    DocumentTitle = "Placeholder Rejection Charter",
                    IssueDate = new DateTime(2026, 10, 1),
                    SourceDocumentId = "DOC-PLACEHOLDER-TEST",
                    QmAttestationConfirmed = true,
                    AttestationStatement = "Attempt with blocked PENDING placeholder code."
                });
            Assert.Equal(HttpStatusCode.Conflict, badPlaceholderResp.StatusCode);

            // 3. DiagnosticPreAuditOnly locks against promotion at BOTH API (409) & PostgreSQL trigger (23514) layers
            var setDiagResp = await qmClient.PutAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/checklist/authorization",
                new UpdateAuditAuthorizationGateRequest
                {
                    AuthorizationStatus = "DiagnosticPreAuditOnly",
                    Notes = "PG Diagnostic pre-audit lock test"
                });
            Assert.Equal(HttpStatusCode.OK, setDiagResp.StatusCode);

            var diagFinalizeResp = await qmClient.PostAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/report/finalize",
                new FinalizeOfficialReportRequest { AuditType = "Periodic", ComplianceLevel = "Compliant", RiskLevel = "Low" });
            Assert.Equal(HttpStatusCode.Conflict, diagFinalizeResp.StatusCode);

            var diagPromoteResp = await qmClient.PutAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/checklist/authorization",
                new UpdateAuditAuthorizationGateRequest
                {
                    AuthorizationStatus = "AuthorizedByReference",
                    ProgrammeReferenceCode = "ZU-PRG-2026-ILLEGAL",
                    CycleLabel = "2026/2027",
                    ApplicableUnitCode = "HEALTH_CENTER",
                    IssuingAuthority = "Quality Assurance Council",
                    DocumentTitle = "Diagnostic Promotion Test Charter",
                    IssueDate = new DateTime(2026, 10, 1),
                    SourceDocumentId = "DOC-DIAG-ILLEGAL",
                    QmAttestationConfirmed = true,
                    AttestationStatement = "Attempted diagnostic to authorized transition."
                });
            Assert.Equal(HttpStatusCode.Conflict, diagPromoteResp.StatusCode);

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var gate = db.AuditAuthorizationGates.First(g => g.AuditId == audit.Id);
                gate.AuthorizationStatus = "AuthorizedByReference";
                gate.ProgrammeReferenceCode = "ZU-PRG-2026-SQLTRY";
                gate.AuthorizedByUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
                gate.AuthorizedAtUtc = DateTime.UtcNow;
                var trigEx = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", trigEx.SqlState);
            }
        }
    }
}
