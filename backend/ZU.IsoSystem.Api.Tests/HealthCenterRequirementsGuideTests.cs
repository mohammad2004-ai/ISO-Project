using System;
using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class HealthCenterRequirementsGuideTests
    {
        private static readonly Guid QualityManagerUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

        [Fact]
        public async Task HealthCenterGuide_EnforcesAuthorization_UnitApplicability_AndPreservesV1RoleBoundaries()
        {
            using var factory = new TestWebApplicationFactory();

            // 1. Unauthenticated caller is denied 401
            using (var anonClient = factory.CreateClient())
            {
                var anonResp = await anonClient.GetAsync("/api/v1/checklist/health-center-guide");
                Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);
            }

            // Provision a clean candidate user, appoint as HEALTH_CENTER Rep, and seed a non-HC unit-specific domain
            var hcRepUserId = Guid.NewGuid();
            var hcRepUsername = $"hc.guide.{hcRepUserId:N}".Substring(0, 22);
            Guid nonHcDomainId = Guid.NewGuid();

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var hcRepService = scope.ServiceProvider.GetRequiredService<IHealthCenterRepService>();

                var current = await hcRepService.GetCurrentAsync(QualityManagerUserId);
                if (current.HasActiveRep)
                {
                    await hcRepService.RevokeAsync(
                        new RevokeHealthCenterRepRequest { Reason = "Reset before guide integration test" },
                        QualityManagerUserId);
                }

                var qmHash = (await db.Users.AsNoTracking().FirstAsync(u => u.Id == QualityManagerUserId)).PasswordHash;
                db.Users.Add(new User
                {
                    Id = hcRepUserId,
                    Username = hcRepUsername,
                    Email = $"{hcRepUsername}@zu.edu.jo",
                    EmployeeNumber = $"97{Random.Shared.Next(1000, 9999)}",
                    FullNameAr = "ممثل المركز لدليل المتطلبات",
                    FullNameEn = "HC Requirements Guide Rep",
                    PasswordHash = qmHash,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });

                // Seed a UnitSpecific domain belonging to FAC_IT to prove non-HEALTH_CENTER domains are excluded
                var activeChecklist = await db.InstitutionalChecklists.AsNoTracking().FirstAsync();
                db.InstitutionalAuditDomains.Add(new InstitutionalAuditDomain
                {
                    Id = nonHcDomainId,
                    ChecklistId = activeChecklist.Id,
                    DomainCode = "IT99",
                    DomainScope = "UnitSpecific",
                    ApplicableUnitCode = "FAC_IT",
                    SequenceOrder = 99,
                    TitleAr = "مجال خاص بكلية تكنولوجيا المعلومات فقط",
                    TitleEn = "FAC_IT Exclusive Domain",
                    OfficialSourceSection = "UnitSpecific FAC_IT Test Annex"
                });

                await db.SaveChangesAsync();

                await hcRepService.AssignAsync(
                    new AssignHealthCenterRepRequest
                    {
                        UserId = hcRepUserId,
                        Reason = "Authorize HC Rep to browse Requirements & Evidence Guide"
                    },
                    QualityManagerUserId);
            }

            // 2. Active ROLE_HEALTH_CENTER_REP receives 200 OK with strictly HEALTH_CENTER-applicable domains
            using var hcRepClient = factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(hcRepClient, hcRepUsername);

            var repResp = await hcRepClient.GetAsync("/api/v1/checklist/health-center-guide");
            Assert.Equal(HttpStatusCode.OK, repResp.StatusCode);

            var guide = await repResp.Content.ReadFromJsonAsync<InstitutionalChecklistCatalogDto>();
            Assert.NotNull(guide);
            Assert.NotEmpty(guide!.Domains);
            Assert.DoesNotContain(guide.Domains, d => d.Id == nonHcDomainId || d.DomainCode == "IT99");
            Assert.All(guide.Domains, d =>
                Assert.True(
                    d.DomainScope == "Shared" ||
                    (d.DomainScope == "UnitSpecific" && string.Equals(d.ApplicableUnitCode, "HEALTH_CENTER", StringComparison.OrdinalIgnoreCase)),
                    $"Unexpected domain '{d.DomainCode}' with scope '{d.DomainScope}' and unit '{d.ApplicableUnitCode}'."));

            // Verify real question-to-evidence mappings exist and reference real evidence items in the same domain
            Assert.Contains(guide.Domains, d => d.DomainScope == "Shared");
            Assert.Contains(guide.Domains, d => d.DomainScope == "UnitSpecific" && d.ApplicableUnitCode == "HEALTH_CENTER");
            foreach (var domain in guide.Domains)
            {
                var evCodes = domain.RequiredEvidenceItems.Select(e => e.EvidenceCode).ToHashSet();
                foreach (var q in domain.Questions)
                {
                    foreach (var linkedCode in q.RequiredEvidenceCodes)
                    {
                        Assert.Contains(linkedCode, evCodes);
                    }
                }
            }

            // 3. ROLE_HEALTH_CENTER_REP must remain strictly forbidden (403) from QM-only routes
            Assert.Equal(HttpStatusCode.Forbidden, (await hcRepClient.GetAsync("/api/v1/checklist/catalog")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcRepClient.GetAsync("/api/v1/audits")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcRepClient.GetAsync("/api/v1/dashboard/metrics")).StatusCode);

            // 4. ROLE_QUALITY_MANAGER can read both guide and full catalog cleanly
            using var qmClient = factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            Assert.Equal(HttpStatusCode.OK, (await qmClient.GetAsync("/api/v1/checklist/health-center-guide")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await qmClient.GetAsync("/api/v1/checklist/catalog?unitCode=HEALTH_CENTER")).StatusCode);

            // 5. Out-of-scope V1 roles (ROLE_QUALITY_OFFICER, ROLE_LEAD_AUDITOR) are denied 403
            using var qoClient = factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qoClient, "qo.it");
            Assert.Equal(HttpStatusCode.Forbidden, (await qoClient.GetAsync("/api/v1/checklist/health-center-guide")).StatusCode);

            using var laClient = factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(laClient, "auditor.lead");
            Assert.Equal(HttpStatusCode.Forbidden, (await laClient.GetAsync("/api/v1/checklist/health-center-guide")).StatusCode);

            // 6. Revoking HC Rep immediately blocks stale JWT with 403 Forbidden
            using (var scope = factory.Services.CreateScope())
            {
                var hcRepService = scope.ServiceProvider.GetRequiredService<IHealthCenterRepService>();
                await hcRepService.RevokeAsync(
                    new RevokeHealthCenterRepRequest { Reason = "Revoke HC Rep to verify immediate guide denial" },
                    QualityManagerUserId);
            }

            Assert.Equal(HttpStatusCode.Forbidden, (await hcRepClient.GetAsync("/api/v1/checklist/health-center-guide")).StatusCode);
        }
    }
}
