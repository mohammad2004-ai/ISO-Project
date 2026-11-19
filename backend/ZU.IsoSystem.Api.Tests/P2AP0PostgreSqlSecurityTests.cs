using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class P2AP0PostgreSqlSecurityTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;

        public P2AP0PostgreSqlSecurityTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
        }

        private async Task<string> DevLoginRawAsync(string username)
        {
            using var client = _factory.CreateClient();
            var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/dev-login")
            {
                Content = JsonContent.Create(new DevLoginRequestDto
                {
                    Username = username,
                    DevSecret = TestAuthHelper.DevSecret
                })
            };
            req.Headers.Add("X-Dev-Secret", TestAuthHelper.DevSecret);
            var resp = await client.SendAsync(req);
            resp.EnsureSuccessStatusCode();
            var payload = await resp.Content.ReadFromJsonAsync<AuthTokenResponseDto>();
            return payload!.AccessToken;
        }

        [Fact]
        public async Task PostgreSql_RoleRevocation_PartialUniqueIndexes_StaleJwt_AndUnitResolution_WorkEndToEnd()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var units = await (await qmClient.GetAsync("/api/v1/organization/units")).Content.ReadFromJsonAsync<List<OrganizationalUnitDto>>();
            var standards = await (await qmClient.GetAsync("/api/v1/standards")).Content.ReadFromJsonAsync<List<IsoStandardDto>>();
            var hcUnit = units!.Single(u => u.Code == "HEALTH_CENTER");
            var itUnit = units!.First(u => u.Code == "FAC_IT");
            var isoStd = standards!.First();

            // Create isolated throwaway HC audit & Finding/CAP for live PG P0-A + P0-B checks
            var auditResp = await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnit.Id,
                IsoStandardId = isoStd.Id,
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                ScopeDescription = "P2A PG Security Verification Audit",
                IdempotencyKey = $"P2A_PG_{Guid.NewGuid():N}"
            });
            Assert.Equal(HttpStatusCode.Created, auditResp.StatusCode);
            var hcAudit = (await auditResp.Content.ReadFromJsonAsync<AuditDetailDto>())!;

            var testUserId = Guid.NewGuid();
            var testUsername = $"p2a.qo.{Guid.NewGuid():N}".Substring(0, 24);
            var itUserId = Guid.NewGuid();
            var itUsername = $"p2a.it.{Guid.NewGuid():N}".Substring(0, 24);
            var activeRoleId = Guid.NewGuid();
            var policyId = Guid.NewGuid();
            var policyVerId = Guid.NewGuid();

            try
            {
                using (var scope = _factory.Services.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();

                    db.Users.Add(new User
                    {
                        Id = testUserId,
                        Username = testUsername,
                        Email = $"{testUsername}@zu.edu.jo",
                        FullNameAr = "مستخدم اختبار P2A",
                        FullNameEn = "P2A Test User",
                        IsActive = true
                    });

                    db.Users.Add(new User
                    {
                        Id = itUserId,
                        Username = itUsername,
                        Email = $"{itUsername}@zu.edu.jo",
                        FullNameAr = "مستخدم اختبار IT",
                        FullNameEn = "P2A IT Officer",
                        IsActive = true
                    });

                    // Historical revoked assignment on IT unit must NOT grant IT access and must NOT block active HC assignment
                    db.UserRoleAssignments.Add(new UserRoleAssignment
                    {
                        Id = Guid.NewGuid(),
                        UserId = testUserId,
                        RoleName = "ROLE_QUALITY_OFFICER",
                        OrganizationalUnitId = itUnit.Id,
                        AssignedAtUtc = DateTime.UtcNow.AddDays(-5),
                        RevokedAtUtc = DateTime.UtcNow.AddDays(-2)
                    });

                    db.UserRoleAssignments.Add(new UserRoleAssignment
                    {
                        Id = activeRoleId,
                        UserId = testUserId,
                        RoleName = "ROLE_QUALITY_OFFICER",
                        OrganizationalUnitId = hcUnit.Id,
                        AssignedAtUtc = DateTime.UtcNow.AddDays(-1),
                        RevokedAtUtc = null
                    });

                    // Active IT officer for verifying cross-unit denial against HEALTH_CENTER policies & audits
                    db.UserRoleAssignments.Add(new UserRoleAssignment
                    {
                        Id = Guid.NewGuid(),
                        UserId = itUserId,
                        RoleName = "ROLE_QUALITY_OFFICER",
                        OrganizationalUnitId = itUnit.Id,
                        AssignedAtUtc = DateTime.UtcNow.AddDays(-1),
                        RevokedAtUtc = null
                    });

                    // HC policy (V1 DB constraint chk_quality_policies_unit_v1 locks quality_policies to HEALTH_CENTER)
                    db.QualityPolicies.Add(new QualityPolicy
                    {
                        Id = policyId,
                        PolicyCode = $"POL-HC-{Guid.NewGuid():N}".Substring(0, 18),
                        OrganizationalUnitId = hcUnit.Id,
                        UnitCode = "HEALTH_CENTER",
                        Status = "Draft",
                        OwnerNameAr = hcUnit.NameAr,
                        OwnerNameEn = hcUnit.NameEn,
                        CreatedByUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                        CurrentVersionNumber = 1,
                        CurrentVersionId = policyVerId
                    });
                    db.QualityPolicyVersions.Add(new QualityPolicyVersion
                    {
                        Id = policyVerId,
                        QualityPolicyId = policyId,
                        VersionNumber = 1,
                        TitleAr = "سياسة اختبارية HC",
                        TitleEn = "HC Test Policy",
                        CreatedByUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")
                    });

                    await db.SaveChangesAsync();

                    // 1. Duplicate active (user_id, role_name, organizational_unit_id) blocked by partial unique index 23505
                    db.UserRoleAssignments.Add(new UserRoleAssignment
                    {
                        Id = Guid.NewGuid(),
                        UserId = testUserId,
                        RoleName = "ROLE_QUALITY_OFFICER",
                        OrganizationalUnitId = hcUnit.Id,
                        AssignedAtUtc = DateTime.UtcNow,
                        RevokedAtUtc = null
                    });
                    var dupEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                    Assert.Equal("23505", dupEx.SqlState);

                    // 2. Re-inserting another revoked historical row for the same (user, role, unit) IS allowed
                    db.UserRoleAssignments.Add(new UserRoleAssignment
                    {
                        Id = Guid.NewGuid(),
                        UserId = testUserId,
                        RoleName = "ROLE_QUALITY_OFFICER",
                        OrganizationalUnitId = hcUnit.Id,
                        AssignedAtUtc = DateTime.UtcNow.AddDays(-10),
                        RevokedAtUtc = DateTime.UtcNow.AddDays(-8)
                    });
                    await db.SaveChangesAsync();
                }

                // 3. Login resolves active unit from user_role_assignments.organizational_unit_id (HEALTH_CENTER, NOT revoked FAC_IT)
                var token = await DevLoginRawAsync(testUsername);
                using var scopedClient = _factory.CreateClient();
                scopedClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var meResp = await scopedClient.GetAsync("/api/v1/auth/me");
                Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);
                var meJson = await meResp.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
                Assert.Equal(hcUnit.Id.ToString(), meJson.GetProperty("assignedUnitId").GetString(), ignoreCase: true);

                // Under V1 exclusive Quality Manager governance (REM-05.3/05.4), ROLE_QUALITY_OFFICER without QM authority
                // is excluded from unit-scoped audit/checklist/policy/unit routes (403 Forbidden), while /api/v1/auth/me resolves active identity until revoked.
                Assert.Equal(HttpStatusCode.Forbidden, (await scopedClient.GetAsync($"/api/v1/audits/{hcAudit.Id}/checklist")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await scopedClient.GetAsync($"/api/v1/policies/{policyId}")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await scopedClient.GetAsync($"/api/v1/organization/units/{hcUnit.Id}")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await scopedClient.GetAsync($"/api/v1/organization/units/{itUnit.Id}")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await scopedClient.GetAsync($"/api/v1/organization/units/{itUnit.Id}/sub-units")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await scopedClient.GetAsync("/api/v1/policies?unitCode=FAC_IT")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await scopedClient.GetAsync("/api/v1/checklist/catalog?unitCode=FAC_IT")).StatusCode);

                // Cross-unit officer (FAC_IT) is denied HEALTH_CENTER policies, versions, and audit endpoints 403
                var itToken = await DevLoginRawAsync(itUsername);
                using var itClient = _factory.CreateClient();
                itClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", itToken);
                Assert.Equal(HttpStatusCode.Forbidden, (await itClient.GetAsync($"/api/v1/policies/{policyId}")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await itClient.GetAsync($"/api/v1/policies/{policyId}/versions")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await itClient.GetAsync($"/api/v1/audits/{hcAudit.Id}/checklist")).StatusCode);

                // 4. Revoke active role in JSON store -> reusing the EXACT SAME stale JWT fails closed with 403
                using (var scope = _factory.Services.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                    var roleRow = await db.UserRoleAssignments.FirstAsync(r => r.Id == activeRoleId);
                    roleRow.RevokedAtUtc = DateTime.UtcNow;
                    await db.SaveChangesAsync();
                }

                Assert.Equal(HttpStatusCode.Forbidden, (await scopedClient.GetAsync("/api/v1/auth/me")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await scopedClient.GetAsync($"/api/v1/audits/{hcAudit.Id}/checklist")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await scopedClient.GetAsync("/api/v1/policies")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await scopedClient.GetAsync("/api/v1/organization/units")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await scopedClient.GetAsync("/api/v1/evidence/documents")).StatusCode);
            }
            finally
            {
                using var cleanupScope = _factory.Services.CreateScope();
                var db = cleanupScope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var rolesToRemove = await db.UserRoleAssignments
                    .Where(r => r.UserId == testUserId || r.UserId == itUserId)
                    .ToListAsync();
                db.UserRoleAssignments.RemoveRange(rolesToRemove);
                var usersToRemove = await db.Users
                    .Where(u => u.Id == testUserId || u.Id == itUserId)
                    .ToListAsync();
                db.Users.RemoveRange(usersToRemove);
                await db.SaveChangesAsync();
            }
        }

        [Fact]
        public async Task PostgreSql_OfficialAuditReportTrigger_BlocksSqlMutationOnFinalized_PreservesDraftAndFinalize()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var units = await (await qmClient.GetAsync("/api/v1/organization/units")).Content.ReadFromJsonAsync<List<OrganizationalUnitDto>>();
            var standards = await (await qmClient.GetAsync("/api/v1/standards")).Content.ReadFromJsonAsync<List<IsoStandardDto>>();
            var hcUnit = units!.Single(u => u.Code == "HEALTH_CENTER");
            var isoStd = standards!.First();

            var createResp = await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnit.Id,
                IsoStandardId = isoStd.Id,
                StartDate = DateTime.UtcNow.AddDays(-2),
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                ScopeDescription = "P2A PG Finalized Report Trigger Audit",
                IdempotencyKey = $"P2A_RPT_{Guid.NewGuid():N}"
            });
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
            var audit = (await createResp.Content.ReadFromJsonAsync<AuditDetailDto>())!;

            // 1. DraftPreview row can be inserted AND updated in storage
            var draftReportId = Guid.NewGuid();
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.OfficialAuditReports.Add(new OfficialAuditReport
                {
                    Id = draftReportId,
                    AuditId = audit.Id,
                    ReportNumber = $"DRAFT-{Guid.NewGuid():N}".Substring(0, 20),
                    AuditType = "Periodic",
                    ReportStatus = "DraftPreview",
                    ComplianceLevelAr = "غير محدد",
                    ComplianceLevelEn = "Unspecified",
                    RiskLevelAr = "غير محدد",
                    RiskLevelEn = "Unspecified",
                    ConclusionSummaryEn = "Initial draft",
                    ContentSha256 = string.Empty,
                    SnapshotPayloadJson = "{}",
                    CreatedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync();

                var draftRpt = await db.OfficialAuditReports.FirstAsync(r => r.Id == draftReportId);
                draftRpt.ConclusionSummaryEn = "Updated draft conclusion";
                await db.SaveChangesAsync();
            }

            // 2. Authorize gate & finalize official report via API (DraftPreview -> Finalized transition MUST succeed)
            var gateResp = await qmClient.PutAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/checklist/authorization",
                new UpdateAuditAuthorizationGateRequest
                {
                    AuthorizationStatus = "AuthorizedByReference",
                    ProgrammeReferenceCode = "ZU-PG-2026-P2A",
                    CycleLabel = "2026/2027",
                    ApplicableUnitCode = "HEALTH_CENTER",
                    IssuingAuthority = "Quality Assurance Council",
                    DocumentTitle = "P2A PG Verification Charter",
                    IssueDate = new DateTime(2026, 10, 5),
                    SourceDocumentId = "P2A-CHARTER-01",
                    QmAttestationConfirmed = true,
                    AttestationStatement = "QM attested P2A-CHARTER-01."
                });
            Assert.Equal(HttpStatusCode.OK, gateResp.StatusCode);

            var finalizeResp = await qmClient.PostAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/report/finalize",
                new FinalizeOfficialReportRequest { ComplianceLevel = "Compliant", RiskLevel = "Low", ConclusionSummaryAr = "تقرير معتمد" });
            Assert.Equal(HttpStatusCode.OK, finalizeResp.StatusCode);

            // 3. Re-finalization via API returns 409 Conflict
            var reFinalizeResp = await qmClient.PostAsJsonAsync(
                $"/api/v1/audits/{audit.Id}/report/finalize",
                new FinalizeOfficialReportRequest { ComplianceLevel = "Compliant", RiskLevel = "Low", ConclusionSummaryAr = "تعديل مرفوض" });
            Assert.Equal(HttpStatusCode.Conflict, reFinalizeResp.StatusCode);

            // 4. Direct persistence UPDATE tampering/downgrading on Finalized report is blocked (SQLSTATE 23514)
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var tamperedHash = new string('0', 64);

                var rptForContent = await db.OfficialAuditReports.FirstAsync(r => r.AuditId == audit.Id);
                rptForContent.ConclusionSummaryEn = "TAMPERED_SUMMARY";
                rptForContent.ContentSha256 = tamperedHash;
                var tamperContentEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", tamperContentEx.SqlState);
                Assert.Equal("P2A_FINALIZED_REPORT_IMMUTABLE", tamperContentEx.ErrorCode);

                var rptForDowngrade = await db.OfficialAuditReports.FirstAsync(r => r.AuditId == audit.Id);
                rptForDowngrade.ReportStatus = "DraftPreview";
                var downgradeEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", downgradeEx.SqlState);
                Assert.Equal("P2A_FINALIZED_REPORT_IMMUTABLE", downgradeEx.ErrorCode);
            }

            // 5. Legitimate PDF export continues working
            var pdfResp = await qmClient.GetAsync($"/api/v1/audits/{audit.Id}/report/export?format=pdf&lang=bilingual");
            Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        }
    }
}
