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
using ZU.IsoSystem.Api.Services;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class Dev07PostgreSqlChecklistIntegrationTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;

        public Dev07PostgreSqlChecklistIntegrationTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
        }

        [Fact]
        public async Task PostgreSql_Persists13Domains31Questions36Evidence90Links7Historical_AndCatalogIsImmutable()
        {
            var client = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(client, "qm.dev");

            var resp = await client.GetAsync("/api/v1/checklist/catalog?unitCode=HEALTH_CENTER");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

            var catalog = await resp.Content.ReadFromJsonAsync<InstitutionalChecklistCatalogDto>();
            Assert.NotNull(catalog);
            Assert.Equal(13, catalog!.TotalDomains);
            Assert.Equal(9, catalog.SharedDomainsCount);
            Assert.Equal(4, catalog.UnitSpecificDomainsCount);
            Assert.Equal(31, catalog.TotalQuestions);
            Assert.Equal(36, catalog.TotalRequiredEvidenceItems);
            Assert.Equal(7, catalog.HistoricalBaseline.Count);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            Assert.Equal(90, await db.InstitutionalQuestionRequiredEvidences.CountAsync());
        }

        [Fact]
        public async Task PostgreSql_RejectsNotApplicableAndTop0365Constraint_AndRunsFullChecklistCapReportFlow()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var units = await (await qmClient.GetAsync("/api/v1/organization/units")).Content.ReadFromJsonAsync<List<OrganizationalUnitDto>>();
            var standards = await (await qmClient.GetAsync("/api/v1/standards")).Content.ReadFromJsonAsync<List<IsoStandardDto>>();
            var hcUnit = units!.Single(u => u.Code == "HEALTH_CENTER");
            var isoStd = standards!.First();

            // Create isolated HEALTH_CENTER audit on PostgreSQL
            var createAuditResp = await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnit.Id,
                IsoStandardId = isoStd.Id,
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                ScopeDescription = "DEV-07 PG Checklist & Report Alignment Verification Audit",
                IdempotencyKey = $"DEV07_PG_{Guid.NewGuid():N}"
            });
            var createBody = await createAuditResp.Content.ReadAsStringAsync();
            Assert.True(createAuditResp.StatusCode == HttpStatusCode.Created, $"Expected 201 Created, got {createAuditResp.StatusCode}: {createBody}");
            var audit = System.Text.Json.JsonSerializer.Deserialize<AuditDetailDto>(createBody, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            Assert.NotNull(audit);

            // 1. Load workspace: verify NotAssessed=31 initial
            var wsResp = await qmClient.GetAsync($"/api/v1/audits/{audit!.Id}/checklist");
            Assert.Equal(HttpStatusCode.OK, wsResp.StatusCode);
            var ws = await wsResp.Content.ReadFromJsonAsync<AuditChecklistWorkspaceDto>();
            Assert.Equal(31, ws!.NotAssessedCount);

            var firstQ = ws.Domains.First().Questions.First();
            var firstSlot = ws.Domains.First().RequiredEvidenceSlots.First();

            // 2. Reject "NotApplicable" (HTTP 400)
            var naResp = await qmClient.PutAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/checklist/questions/{firstQ.QuestionId}/assessment",
                new UpdateChecklistQuestionAssessmentRequest { AssessmentStatus = "NotApplicable" });
            Assert.Equal(HttpStatusCode.BadRequest, naResp.StatusCode);

            // 3. Reject "TOP-0365" on authorization gate (HTTP 409 Conflict)
            var badGateResp = await qmClient.PutAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/checklist/authorization",
                new UpdateAuditAuthorizationGateRequest
                {
                    AuthorizationStatus = "AuthorizedByReference",
                    ProgrammeReferenceCode = "TOP-0365",
                    CycleLabel = "2026/2027",
                    ApplicableUnitCode = "HEALTH_CENTER",
                    IssuingAuthority = "Quality Assurance Council",
                    DocumentTitle = "Charter Test",
                    IssueDate = new DateTime(2026, 10, 1),
                    SourceDocumentId = "DOC-BAD-01",
                    QmAttestationConfirmed = true,
                    AttestationStatement = "Attempted historical reference test."
                });
            Assert.Equal(HttpStatusCode.Conflict, badGateResp.StatusCode);

            // 4. Verify storage integrity validator independently rejects TOP-0365 even at persistence layer
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var gate = new AuditAuthorizationGate
                {
                    Id = Guid.NewGuid(),
                    AuditId = audit.Id,
                    AuthorizationStatus = "AuthorizedByReference",
                    ProvenanceStatus = "QmAttestedWithSupportingDocument",
                    ProgrammeReferenceCode = "TOP-0365",
                    CycleLabel = "2026/2027",
                    ApplicableUnitCode = "HEALTH_CENTER",
                    HistoricalReferenceCode = "TOP-0365",
                    UpdatedAtUtc = DateTime.UtcNow
                };
                db.AuditAuthorizationGates.Add(gate);
                var ex = await Assert.ThrowsAnyAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", ex.SqlState);
            }

            // 5. Accept valid current programme authorization with full DEV-09 provenance & save compliant assessment
            var goodGateResp = await qmClient.PutAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/checklist/authorization",
                new UpdateAuditAuthorizationGateRequest
                {
                    AuthorizationStatus = "AuthorizedByReference",
                    ProgrammeReferenceCode = "ZU-PG-2026-HC",
                    CycleLabel = "2026/2027",
                    ApplicableUnitCode = "HEALTH_CENTER",
                    IssuingAuthority = "Quality Assurance Council",
                    DocumentTitle = "PG Verification Audit Decree 2026/2027",
                    IssueDate = new DateTime(2026, 10, 5),
                    SourceDocumentId = "PG-DEC-2026-01",
                    QmAttestationConfirmed = true,
                    AttestationStatement = "QM attested PG-DEC-2026-01 for HEALTH_CENTER cycle 2026/2027."
                });
            Assert.Equal(HttpStatusCode.OK, goodGateResp.StatusCode);

            var assessResp = await qmClient.PutAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/checklist/questions/{firstQ.QuestionId}/assessment",
                new UpdateChecklistQuestionAssessmentRequest
                {
                    AssessmentStatus = "مطابق",
                    AuditorObservation = "PG Verified Strategic Plan."
                });
            Assert.Equal(HttpStatusCode.OK, assessResp.StatusCode);

            var slotResp = await qmClient.PutAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/checklist/evidence-items/{firstSlot.RequiredEvidenceItemId}/observation",
                new UpdateChecklistEvidenceObservationRequest
                {
                    SlotCondition = "Verified",
                    ObservationNote = "Signed document verified on PG."
                });
            Assert.Equal(HttpStatusCode.OK, slotResp.StatusCode);

            // 6. Create nullable-ISO Finding from Checklist Question + log CAP event
            var findingResp = await qmClient.PostAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/checklist/questions/{firstQ.QuestionId}/findings",
                new CreateChecklistQuestionFindingRequest
                {
                    FindingType = "Observation",
                    Description = "Minor formatting adjustment needed on quarterly index."
                });
            Assert.Equal(HttpStatusCode.Created, findingResp.StatusCode);
            var createdFinding = await findingResp.Content.ReadFromJsonAsync<AuditChecklistLinkedFindingDto>();
            Assert.NotNull(createdFinding);

            var capResp = await qmClient.PostAsJsonAsync(
                $"/api/v1/cap/events",
                new SubmitCapEventRequest
                {
                    AuditId = audit.Id,
                    FindingId = createdFinding!.FindingId,
                    EventType = "ActionAssigned",
                    IdempotencyKey = Guid.NewGuid().ToString("N"),
                    AssignedToUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                    ActionPlanDetails = "Assign HC admin coordinator to update index."
                });
            var capBody = await capResp.Content.ReadAsStringAsync();
            Assert.True(capResp.StatusCode == HttpStatusCode.OK, $"Expected 200 OK on CAP, got {capResp.StatusCode}: {capBody}");

            // 7. Add standalone Section 7 recommendation + finalize 5-tier "مقبول" report + verify exports
            var recResp = await qmClient.PostAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/report/recommendations",
                new CreateOfficialReportRecommendationRequest
                {
                    RecommendationAr = "اعتماد نموذج موحد لمراجعة خطة الطوارئ الصحية في المركز.",
                    ChecklistQuestionId = firstQ.QuestionId
                });
            Assert.Equal(HttpStatusCode.Created, recResp.StatusCode);

            var finalizeResp = await qmClient.PostAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/report/finalize",
                new FinalizeOfficialReportRequest
                {
                    AuditType = "Periodic",
                    ComplianceLevel = "PartiallyCompliant",
                    InstitutionalRating = "مقبول",
                    RiskLevel = "Medium"
                });
            Assert.Equal(HttpStatusCode.OK, finalizeResp.StatusCode);
            var report = await finalizeResp.Content.ReadFromJsonAsync<OfficialAuditReportDto>();
            Assert.NotNull(report);
            Assert.Empty(report!.Section5NonConformities); // Observation only -> Section 5 is strictly 0 NCs!
            Assert.NotEmpty(report.Section7Recommendations);
            Assert.Equal("مقبول", report.Section8OverallAssessment.InstitutionalRatingAr);
            Assert.Equal(31, report.ChecklistAppendix!.TotalQuestions);

            var pdfExportResp = await qmClient.GetAsync($"/api/v1/audits/{audit.Id}/report/export?format=pdf&lang=bilingual");
            Assert.Equal(HttpStatusCode.OK, pdfExportResp.StatusCode);
            var docxExportResp = await qmClient.GetAsync($"/api/v1/audits/{audit.Id}/report/export?format=docx&lang=ar");
            Assert.Equal(HttpStatusCode.OK, docxExportResp.StatusCode);
        }
    }
}
