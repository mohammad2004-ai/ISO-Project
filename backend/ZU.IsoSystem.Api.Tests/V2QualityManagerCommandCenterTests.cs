using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class V2QualityManagerCommandCenterTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;
        private static readonly Guid Iso9001StandardId = Guid.Parse("99999999-9999-9999-9999-999999999999");

        public V2QualityManagerCommandCenterTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
        }

        [Fact]
        public async Task QualityManager_V2Overview_ReturnsAll16Colleges_And7AdminServiceEntities_WithRealData()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var overviewResp = await qmClient.GetAsync("/api/v1/dashboard/v2/overview");
            Assert.Equal(HttpStatusCode.OK, overviewResp.StatusCode);

            var overview = await overviewResp.Content.ReadFromJsonAsync<V2InstitutionalOverviewDto>();
            Assert.NotNull(overview);
            Assert.Equal(23, overview!.TotalSupportedEntities);
            Assert.Equal(16, overview.TotalColleges);
            Assert.Equal(7, overview.TotalAdminAndServiceEntities);
            Assert.Equal(23, overview.Entities.Count);

            var colleges = overview.Entities.Where(e => e.Category == "College").ToList();
            Assert.Equal(16, colleges.Count);

            // Specific official colleges requested in V2-05-A must appear once each
            Assert.Single(colleges, c => c.Code == "FAC_ARTS");
            Assert.Single(colleges, c => c.Code == "FAC_IT");
            Assert.Single(colleges, c => c.Code == "FAC_GRADUATE_STUDIES");
            Assert.Single(colleges, c => c.Code == "FAC_TECHNICAL_COLLEGE");

            // Health Center and Library must appear in AdminService
            var adminServices = overview.Entities.Where(e => e.Category == "AdminService").ToList();
            Assert.Equal(7, adminServices.Count);
            Assert.Single(adminServices, e => e.Code == "HEALTH_CENTER");
            Assert.Single(adminServices, e => e.Code == "LIBRARY");

            // Category filter works server-side
            var collegeOnlyResp = await qmClient.GetAsync("/api/v1/dashboard/v2/overview?category=College");
            Assert.Equal(HttpStatusCode.OK, collegeOnlyResp.StatusCode);
            var collegeOnly = await collegeOnlyResp.Content.ReadFromJsonAsync<V2InstitutionalOverviewDto>();
            Assert.NotNull(collegeOnly);
            Assert.Equal(16, collegeOnly!.Entities.Count);
            Assert.All(collegeOnly.Entities, e => Assert.Equal("College", e.Category));
        }

        [Fact]
        public async Task QualityManager_V2EntityFiltering_Search_Findings_Evidence_Reports_PreserveEntityIsolation()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            Assert.NotNull(overview);
            var facArts = overview!.Entities.Single(e => e.Code == "FAC_ARTS");
            var facIt = overview.Entities.Single(e => e.Code == "FAC_IT");

            // Create an audit specifically in FAC_ARTS
            var createArtsResp = await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = facArts.UnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(1),
                EndDate = DateTime.UtcNow.AddDays(10),
                IdempotencyKey = $"V2_05A_ARTS_{Guid.NewGuid():N}"
            });
            Assert.Equal(HttpStatusCode.Created, createArtsResp.StatusCode);
            var artsAudit = await createArtsResp.Content.ReadFromJsonAsync<AuditItemDto>();
            Assert.NotNull(artsAudit);

            // Filter v2/overview by FAC_IT -> must NOT include FAC_ARTS audit
            var itOverview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>($"/api/v1/dashboard/v2/overview?unitId={facIt.UnitId}");
            Assert.NotNull(itOverview);
            Assert.Single(itOverview!.Entities);
            Assert.Equal("FAC_IT", itOverview.Entities[0].Code);

            // Global search scoped to FAC_IT must not return FAC_ARTS audit
            var itSearch = await qmClient.GetFromJsonAsync<V2GlobalSearchResponseDto>($"/api/v1/dashboard/v2/search?unitId={facIt.UnitId}&type=audits");
            Assert.NotNull(itSearch);
            Assert.DoesNotContain(itSearch!.Items, i => i.Id == artsAudit!.Id);

            // Global search for FAC_ARTS finds the audit with entity context
            var artsSearch = await qmClient.GetFromJsonAsync<V2GlobalSearchResponseDto>($"/api/v1/dashboard/v2/search?unitId={facArts.UnitId}&type=audits");
            Assert.NotNull(artsSearch);
            var foundArts = Assert.Single(artsSearch!.Items, i => i.Id == artsAudit!.Id);
            Assert.Equal("FAC_ARTS", foundArts.UnitCode);
            Assert.Equal(facArts.UnitId, foundArts.UnitId);

            // Reports scoped to FAC_IT must not include FAC_ARTS audit
            var itReports = await qmClient.GetFromJsonAsync<List<V2CrossEntityReportItemDto>>($"/api/v1/dashboard/v2/reports?unitId={facIt.UnitId}");
            Assert.NotNull(itReports);
            Assert.DoesNotContain(itReports!, r => r.AuditId == artsAudit!.Id);

            // Evidence & Findings endpoints enforce unitId scoping
            var artsEvidence = await qmClient.GetFromJsonAsync<V2CrossEntityEvidenceOverviewDto>($"/api/v1/dashboard/v2/evidence?unitId={facArts.UnitId}");
            Assert.NotNull(artsEvidence);
            Assert.All(artsEvidence!.Documents, d => Assert.Equal("FAC_ARTS", d.OrganizationalUnitCode));

            var artsFindings = await qmClient.GetFromJsonAsync<List<V2CrossEntityFindingDto>>($"/api/v1/dashboard/v2/findings?unitId={facArts.UnitId}");
            Assert.NotNull(artsFindings);
            Assert.All(artsFindings!, f => Assert.Equal("FAC_ARTS", f.UnitCode));
        }

        [Fact]
        public async Task NonQualityManagerUsers_AreRejectedFromAllV2CommandCenterEndpoints_AndCrossEntitySubmissions()
        {
            var anonClient = _factory.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/v1/dashboard/v2/overview")).StatusCode);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var facSharia = overview!.Entities.Single(e => e.Code == "FAC_SHARIA");
            var facDentistry = overview.Entities.Single(e => e.Code == "FAC_DENTISTRY");

            var laUsername = $"la.v205a.{Guid.NewGuid():N}"[..20];
            var repUsername = $"rep.v205a.{Guid.NewGuid():N}"[..20];
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var laId = Guid.NewGuid();
                db.Users.Add(new User
                {
                    Id = laId,
                    EmployeeNumber = "EMP-LA-V205A",
                    Username = laUsername,
                    Email = $"{laUsername}@zu.edu.jo",
                    FullNameAr = "مدقق اختباري",
                    FullNameEn = "Test Lead Auditor",
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });
                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = laId,
                    RoleName = "ROLE_LEAD_AUDITOR",
                    AssignedAtUtc = DateTime.UtcNow
                });

                var repId = Guid.NewGuid();
                db.Users.Add(new User
                {
                    Id = repId,
                    EmployeeNumber = "EMP-REP-V205A",
                    Username = repUsername,
                    Email = $"{repUsername}@zu.edu.jo",
                    FullNameAr = "ممثل كلية طب الأسنان",
                    FullNameEn = "Dentistry Rep",
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });
                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = repId,
                    RoleName = CallerAccessContext.UnitRepRole,
                    OrganizationalUnitId = facDentistry.UnitId,
                    AssignedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync();
            }

            var laClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(laClient, laUsername);
            Assert.Equal(HttpStatusCode.Forbidden, (await laClient.GetAsync("/api/v1/dashboard/v2/overview")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laClient.GetAsync("/api/v1/dashboard/v2/search?q=FAC")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laClient.GetAsync("/api/v1/dashboard/v2/findings")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laClient.GetAsync("/api/v1/dashboard/v2/evidence")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laClient.GetAsync("/api/v1/dashboard/v2/reports")).StatusCode);

            // Dentistry rep cannot access QM endpoints or query FAC_SHARIA submissions
            var repClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(repClient, repUsername);
            Assert.Equal(HttpStatusCode.Forbidden, (await repClient.GetAsync("/api/v1/dashboard/v2/overview")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await repClient.GetAsync("/api/v1/dashboard/v2/reports")).StatusCode);

            var crossSubResp = await repClient.GetAsync($"/api/v1/submissions?unitId={facSharia.UnitId}");
            Assert.Equal(HttpStatusCode.Forbidden, crossSubResp.StatusCode);
        }
    }
}
