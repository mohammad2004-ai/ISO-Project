using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class V2MultiEntityOperationalWorkflowTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;

        private static readonly Guid Iso9001StandardId = Guid.Parse("99999999-9999-9999-9999-999999999999");
        private static readonly Guid PresidencyUnitId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid FacItUnitId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly Guid FacNursingUnitId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        private static readonly Guid HealthCenterUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");

        public V2MultiEntityOperationalWorkflowTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
        }

        [Fact]
        public async Task AllEightEntities_AndDistinctColleges_HaveSeededUnits_AndExecuteOperationalLifecycles()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var jsonOpts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            jsonOpts.Converters.Add(new JsonStringEnumConverter());

            // 1a. Backfill any unbound seeded V1 audits first if needed
            var bfDryResp = await qmClient.PostAsync("/api/v1/checklist/backfill/dry-run", null);
            Assert.Equal(HttpStatusCode.OK, bfDryResp.StatusCode);
            var bfDry = await bfDryResp.Content.ReadFromJsonAsync<AuditChecklistBackfillDryRunReport>(jsonOpts);
            Assert.NotNull(bfDry);
            if (bfDry!.ResolvableFromArtifacts + bfDry.ResolvableBySoleV1Rule > 0)
            {
                var bfExecResp = await qmClient.PostAsJsonAsync("/api/v1/checklist/backfill/execute", new AuditChecklistBackfillApprovalRequest
                {
                    ExpectedDryRunFingerprint = bfDry.DryRunFingerprint,
                    ExplicitlyApproved = true,
                    ApprovalJustification = "V2-04 operational enablement test backfill"
                });
                Assert.True(bfExecResp.StatusCode == HttpStatusCode.OK, $"Expected 200 OK for backfill/execute, got {bfExecResp.StatusCode}: {await bfExecResp.Content.ReadAsStringAsync()}");
            }

            // 1b. Activate V2 institutional catalogue (if not already active) so all 8 entity profiles have full domains
            var dryRunResp = await qmClient.PostAsync("/api/v1/checklist/v2-import/dry-run", null);
            Assert.Equal(HttpStatusCode.OK, dryRunResp.StatusCode);
            var dryRun = await dryRunResp.Content.ReadFromJsonAsync<V2CatalogueImportDryRunReport>(jsonOpts);
            Assert.NotNull(dryRun);

            if (dryRun!.SourceValidationPassed && !dryRun.ExistingCatalogues.Any(c => c.Version == dryRun.TargetVersion && c.IsActive))
            {
                var execResp = await qmClient.PostAsJsonAsync("/api/v1/checklist/v2-import/execute", new
                {
                    ExpectedDryRunFingerprint = dryRun.DryRunFingerprint,
                    ExplicitlyApproved = true,
                    ApprovalReference = "V2-04-TEST-APPROVAL"
                });
                Assert.True(execResp.StatusCode == HttpStatusCode.OK, $"Expected 200 OK for v2-import/execute, got {execResp.StatusCode}: {await execResp.Content.ReadAsStringAsync()}");
            }

            // 2. Verify all 6 newly seeded V2 administrative/support units + HC + 3 colleges exist
            List<OrganizationalUnit> allUnits;
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                allUnits = await db.OrganizationalUnits.AsNoTracking().Where(u => u.IsActive).ToListAsync();
            }

            var expectedUnitCodesAndCounts = new (string UnitCode, int ExpectedDomains, int ExpectedQuestions)[]
            {
                ("HEALTH_CENTER", 13, 31),
                ("FAC_SHARIA", 13, 32),
                ("FAC_ARTS", 13, 32),
                ("FAC_ECON_ADMIN", 13, 32),
                ("FAC_EDU", 13, 32),
                ("FAC_LAW", 13, 32),
                ("FAC_ARTS_DESIGN", 13, 32),
                ("FAC_MEDIA", 13, 32),
                ("FAC_DENTISTRY", 13, 32),
                ("FAC_PHARMACY", 13, 32),
                ("FAC_NURSING", 13, 32),
                ("FAC_ALLIED_MEDICAL", 13, 32),
                ("FAC_SCIENCE", 13, 32),
                ("FAC_IT", 13, 32),
                ("FAC_TECH_ENG", 13, 32),
                ("FAC_GRADUATE_STUDIES", 13, 32),
                ("FAC_TECHNICAL_COLLEGE", 13, 32),
                ("LIBRARY", 13, 31),
                ("COMPUTER_CENTER", 12, 30),
                ("ADMISSIONS_REGISTRATION", 13, 30),
                ("PROCUREMENT", 13, 30),
                ("SCIENTIFIC_RESEARCH", 13, 29),
                ("PRESIDENCY_DIWAN", 12, 27)
            };

            foreach (var (unitCode, expectedDomains, expectedQuestions) in expectedUnitCodesAndCounts)
            {
                var unit = allUnits.FirstOrDefault(u => string.Equals(u.Code, unitCode, StringComparison.OrdinalIgnoreCase));
                Assert.NotNull(unit);

                // Create audit
                var createAuditResp = await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
                {
                    OrganizationalUnitId = unit!.Id,
                    IsoStandardId = Iso9001StandardId,
                    StartDate = DateTime.UtcNow.AddDays(1),
                    EndDate = DateTime.UtcNow.AddDays(14),
                    ScopeDescription = $"V2 operational audit for {unitCode}"
                });
                Assert.Equal(HttpStatusCode.Created, createAuditResp.StatusCode);
                var createdAudit = await createAuditResp.Content.ReadFromJsonAsync<AuditDetailDto>();
                Assert.NotNull(createdAudit);
                Assert.Equal(unit.Id, createdAudit!.OrganizationalUnitId);

                // Transition Draft -> Ready -> EvidenceCollection
                var t1 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{createdAudit.Id}/transitions", new TransitionAuditRequest
                {
                    ToStatus = "Ready",
                    Reason = $"Promote {unitCode} audit to Ready",
                    IdempotencyKey = $"v2-t1-{unitCode}-{Guid.NewGuid():N}"
                });
                Assert.Equal(HttpStatusCode.OK, t1.StatusCode);

                var t2 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{createdAudit.Id}/transitions", new TransitionAuditRequest
                {
                    ToStatus = "EvidenceCollection",
                    Reason = $"Start evidence collection for {unitCode}",
                    IdempotencyKey = $"v2-t2-{unitCode}-{Guid.NewGuid():N}"
                });
                Assert.Equal(HttpStatusCode.OK, t2.StatusCode);

                // Checklist resolves exact entity-specific domain & question counts
                var chkResp = await qmClient.GetAsync($"/api/v1/audits/{createdAudit.Id}/checklist");
                Assert.Equal(HttpStatusCode.OK, chkResp.StatusCode);
                var checklist = await chkResp.Content.ReadFromJsonAsync<AuditChecklistWorkspaceDto>();
                Assert.NotNull(checklist);
                Assert.Equal(expectedDomains, checklist!.Domains.Count);
                Assert.Equal(expectedQuestions, checklist.Domains.Sum(d => d.Questions.Count));

                // Create unit-scoped submission request
                var subResp = await qmClient.PostAsJsonAsync("/api/v1/submissions", new CreateSubmissionRequestDto
                {
                    AuditId = createdAudit.Id,
                    Title = $"Submission for {unitCode}",
                    Description = $"Evidence package for {unitCode}",
                    IdempotencyKey = $"v2-sub-{unitCode}-{Guid.NewGuid():N}"
                });
                Assert.True(subResp.StatusCode == HttpStatusCode.OK, $"Expected 200 OK for submission, got {subResp.StatusCode}: {await subResp.Content.ReadAsStringAsync()}");
                var subDetail = await subResp.Content.ReadFromJsonAsync<SubmissionRequestDetailDto>();
                Assert.NotNull(subDetail);
                Assert.Equal(unit.Id, subDetail!.Request.OrganizationalUnitId);
                Assert.Equal(unit.Code, subDetail.Request.UnitCode);

                // Log finding & CAP event
                var findingResp = await qmClient.PostAsJsonAsync($"/api/v1/audits/{createdAudit.Id}/findings", new LogAuditFindingRequest
                {
                    ChecklistQuestionId = checklist.Domains[0].Questions[0].QuestionId,
                    FindingType = "MinorNonConformance",
                    Description = $"Operational finding verified for {unitCode}",
                    CorrectiveActionResponse = $"Initial action plan for {unitCode}"
                });
                Assert.True(findingResp.IsSuccessStatusCode, $"Expected finding success for {unitCode}, got {findingResp.StatusCode}: {await findingResp.Content.ReadAsStringAsync()}");
                var findingJson = await findingResp.Content.ReadFromJsonAsync<JsonElement>();
                var findingId = findingJson.GetProperty("id").GetGuid();

                var capResp = await qmClient.PostAsJsonAsync("/api/v1/cap/events", new SubmitCapEventRequest
                {
                    FindingId = findingId,
                    AuditId = createdAudit.Id,
                    EventType = "ActionAssigned",
                    AssignedToUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                    ActionPlanDetails = $"Corrective plan assigned for {unitCode}",
                    IdempotencyKey = $"v2-cap-{unitCode}-{Guid.NewGuid():N}"
                });
                Assert.True(capResp.IsSuccessStatusCode, $"Expected CAP success for {unitCode}, got {capResp.StatusCode}: {await capResp.Content.ReadAsStringAsync()}");

                // Official report generation works for this entity
                var reportResp = await qmClient.GetAsync($"/api/v1/audits/{createdAudit.Id}/report");
                Assert.Equal(HttpStatusCode.OK, reportResp.StatusCode);
            }
        }

        [Fact]
        public async Task CrossEntityIsolation_DeniesCrossCollegeSubmissions_CrossUnitEvidence_AndUnsupportedUnits()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            // 1. Unsupported non-V2 unit (PRESIDENCY) still fails closed with 403 ScopeViolation
            var unsupportedAuditResp = await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = PresidencyUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(1),
                EndDate = DateTime.UtcNow.AddDays(7),
                ScopeDescription = "Unsupported PRESIDENCY unit"
            });
            Assert.Equal(HttpStatusCode.Forbidden, unsupportedAuditResp.StatusCode);

            // 2. Create separate audits for FAC_IT and FAC_NURSING
            var itAudit = await (await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = FacItUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(1),
                EndDate = DateTime.UtcNow.AddDays(7),
                ScopeDescription = "FAC_IT isolated audit"
            })).Content.ReadFromJsonAsync<AuditDetailDto>();

            var nursingAudit = await (await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = FacNursingUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(1),
                EndDate = DateTime.UtcNow.AddDays(7),
                ScopeDescription = "FAC_NURSING isolated audit"
            })).Content.ReadFromJsonAsync<AuditDetailDto>();

            Assert.NotNull(itAudit);
            Assert.NotNull(nursingAudit);

            // Create submission request for FAC_NURSING
            var nursingSubResp = await qmClient.PostAsJsonAsync("/api/v1/submissions", new CreateSubmissionRequestDto
            {
                AuditId = nursingAudit!.Id,
                Title = "Nursing Package",
                Description = "Nursing isolated submission",
                IdempotencyKey = $"iso-nurs-{Guid.NewGuid():N}"
            });
            Assert.True(nursingSubResp.StatusCode == HttpStatusCode.OK, $"Expected 200 OK for nursing submission, got {nursingSubResp.StatusCode}: {await nursingSubResp.Content.ReadAsStringAsync()}");
            var nursingSub = await nursingSubResp.Content.ReadFromJsonAsync<SubmissionRequestDetailDto>();
            Assert.NotNull(nursingSub);

            // Seed a FAC_IT ROLE_UNIT_REPRESENTATIVE user directly in test DB
            var itRepId = Guid.NewGuid();
            var itRepUsername = $"it.rep.{itRepId:N}"[..16];
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.Users.Add(new User
                {
                    Id = itRepId,
                    Username = itRepUsername,
                    EmployeeNumber = "99881",
                    Email = $"it.rep.{itRepId:N}@zu.edu.jo",
                    FullNameAr = "ممثل كلية تكنولوجيا المعلومات",
                    FullNameEn = "FAC_IT Rep",
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });
                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = itRepId,
                    RoleName = CallerAccessContext.UnitRepRole,
                    OrganizationalUnitId = FacItUnitId,
                    AssignedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync();
            }

            var itRepClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(itRepClient, itRepUsername);

            // FAC_IT rep CANNOT read or mutate FAC_NURSING submission
            var crossRead = await itRepClient.GetAsync($"/api/v1/submissions/{nursingSub!.Request.Id}");
            Assert.Equal(HttpStatusCode.Forbidden, crossRead.StatusCode);

            var crossDraft = await itRepClient.PutAsJsonAsync($"/api/v1/submissions/{nursingSub.Request.Id}/draft", new SaveSubmissionDraftDto
            {
                ExecutiveSummary = "Unauthorized cross-college write",
                ExpectedVersionToken = nursingSub.Request.LatestRevisionNumber
            });
            Assert.Equal(HttpStatusCode.Forbidden, crossDraft.StatusCode);

            // FAC_IT rep CAN access their own college's requirements guide, but CANNOT access FAC_NURSING's guide
            var ownGuide = await itRepClient.GetAsync("/api/v1/checklist/entities/FAC_IT/guide");
            Assert.Equal(HttpStatusCode.OK, ownGuide.StatusCode);
            var crossGuide = await itRepClient.GetAsync("/api/v1/checklist/entities/FAC_NURSING/guide");
            Assert.Equal(HttpStatusCode.Forbidden, crossGuide.StatusCode);

            // 3. Cross-entity EvidenceDocument attachment denial (HEALTH_CENTER doc attached to FAC_IT audit)
            var hcDocResp = await qmClient.PostAsJsonAsync("/api/v1/evidence/documents", new CreateEvidenceDocumentRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                DocumentCode = $"HC-ISO-{Guid.NewGuid():N}"[..16],
                Title = "Health Center Doc",
                Category = "Record"
            });
            Assert.Equal(HttpStatusCode.Created, hcDocResp.StatusCode);
            var hcDoc = await hcDocResp.Content.ReadFromJsonAsync<EvidenceDocumentDto>();
            Assert.NotNull(hcDoc);

            await qmClient.PostAsJsonAsync($"/api/v1/audits/{itAudit!.Id}/transitions", new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "Promote IT audit",
                IdempotencyKey = $"it-t1-{Guid.NewGuid():N}"
            });
            await qmClient.PostAsJsonAsync($"/api/v1/audits/{itAudit.Id}/transitions", new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "Collect IT evidence",
                IdempotencyKey = $"it-t2-{Guid.NewGuid():N}"
            });

            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(itAudit.Id.ToString()), "AuditId");
            form.Add(new StringContent(hcDoc!.Id.ToString()), "EvidenceDocumentId");
            form.Add(new ByteArrayContent(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D }), "File", "cross.pdf");

            var crossUpload = await qmClient.PostAsync("/api/v1/evidence/upload", form);
            Assert.Equal(HttpStatusCode.BadRequest, crossUpload.StatusCode);
        }
    }
}
