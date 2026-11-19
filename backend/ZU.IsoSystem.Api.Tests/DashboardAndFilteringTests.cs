using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class DashboardAndFilteringTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;
        private readonly HttpClient _client;
        private static readonly Guid FacultyOfItUnitId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly Guid FacultyOfPharmacyUnitId = Guid.Parse("55555555-5555-5555-5555-555555555555");
        private static readonly Guid HealthCenterUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        private static readonly Guid Iso9001StandardId = Guid.Parse("99999999-9999-9999-9999-999999999999");
        private static readonly Guid Iso21001StandardId = Guid.Parse("88888888-9999-9999-9999-999999999999");
        private static readonly Guid LeadAuditorUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

        public DashboardAndFilteringTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
            _client = factory.CreateClient();
        }

        [Fact]
        public async Task DevLogin_WithoutDevSecret_Returns401Unauthorized()
        {
            var req = new DevLoginRequestDto
            {
                Username = "qm.dev",
                DevSecret = null
            };

            var res = await _client.PostAsJsonAsync("/api/v1/auth/dev-login", req);
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        }

        [Fact]
        public async Task DevLogin_WithInvalidDevSecret_Returns401Unauthorized()
        {
            var req = new DevLoginRequestDto
            {
                Username = "qm.dev",
                DevSecret = "WRONG_SECRET_VALUE"
            };

            var res = await _client.PostAsJsonAsync("/api/v1/auth/dev-login", req);
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        }

        [Fact]
        public async Task DevLogin_WithValidDevSecret_ReturnsBearerTokenAndProfile()
        {
            var req = new DevLoginRequestDto
            {
                Username = "qm.dev",
                DevSecret = TestAuthHelper.DevSecret
            };

            var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/dev-login")
            {
                Content = JsonContent.Create(req)
            };
            message.Headers.Add("X-Dev-Secret", TestAuthHelper.DevSecret);

            var res = await _client.SendAsync(message);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);

            var tokenRes = await res.Content.ReadFromJsonAsync<AuthTokenResponseDto>();
            Assert.NotNull(tokenRes);
            Assert.False(string.IsNullOrEmpty(tokenRes.AccessToken));
            Assert.Equal("Bearer", tokenRes.TokenType);
            Assert.Equal("qm.dev", tokenRes.User.Username);
            Assert.Contains("ROLE_QUALITY_MANAGER", tokenRes.User.Roles);
        }

        [Fact]
        public async Task GetCandidates_WithoutToken_Returns401Unauthorized()
        {
            // Personnel candidate data must be protected against unauthenticated callers
            var res = await _client.GetAsync("/api/v1/quality-officers/candidates");
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        }

        [Fact]
        public async Task CreateAudit_WithSpoofedHeaderAndNoToken_Returns401Unauthorized()
        {
            // Spoofed X-User-Role header must NOT grant access
            var req = new CreateAuditRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(40),
                EndDate = DateTime.UtcNow.AddDays(45),
                LeadAuditorUserId = LeadAuditorUserId,
                IdempotencyKey = $"ROLE_ASSERTION_{Guid.NewGuid():N}"
            };

            var msg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/audits") { Content = JsonContent.Create(req) };
            msg.Headers.Add("X-User-Role", "ROLE_QUALITY_MANAGER");
            var res = await _client.SendAsync(msg);
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        }

        [Fact]
        public async Task QualityOfficer_AccessingDifferentUnitAudit_Returns403Forbidden()
        {
            var createdIds = new List<Guid>();
            try
            {
                // 1. Quality Manager creates an audit for Health Center (pilot unit)
                var qmClient = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

                var reqHealth = new CreateAuditRequest
                {
                    OrganizationalUnitId = HealthCenterUnitId,
                    IsoStandardId = Iso9001StandardId,
                    StartDate = DateTime.UtcNow.AddDays(10),
                    EndDate = DateTime.UtcNow.AddDays(14),
                    LeadAuditorUserId = LeadAuditorUserId,
                    IdempotencyKey = $"UNIT_SCOPE_TEST_{Guid.NewGuid():N}"
                };

                var resHealth = await qmClient.PostAsJsonAsync("/api/v1/audits", reqHealth);
                Assert.Equal(HttpStatusCode.Created, resHealth.StatusCode);
                var auditHealth = await resHealth.Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(auditHealth);
                createdIds.Add(auditHealth.Id);

                // 2. IT Quality Officer (assigned to Faculty of IT) attempts to view Health Center audit detail
                var qoClient = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(qoClient, "qo.it");

                var resDetail = await qoClient.GetAsync($"/api/v1/audits/{auditHealth.Id}");
                Assert.Equal(HttpStatusCode.Forbidden, resDetail.StatusCode);

                // 3. IT Quality Officer attempts to filter audits by Health Center unit
                var resList = await qoClient.GetAsync($"/api/v1/audits?unitId={HealthCenterUnitId}");
                Assert.Equal(HttpStatusCode.Forbidden, resList.StatusCode);
            }
            finally
            {
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                foreach (var id in createdIds)
                {
                    var a = await db.Audits.FindAsync(id);
                    if (a != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == id))
                    {
                        db.Audits.Remove(a);
                    }
                }
                await db.SaveChangesAsync();
            }
        }

        [Fact]
        public async Task HighConcurrency_10SimultaneousRequests_ReturnsSuccess_No500InternalServerError()
        {
            // Condition 6 verification: 10 parallel simultaneous requests with the exact same IdempotencyKey
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var sharedKey = $"CONCURRENCY_TEST_{Guid.NewGuid():N}";
            var req = new CreateAuditRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(20),
                EndDate = DateTime.UtcNow.AddDays(25),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "فحص مقاومة سباق التزامن عند إرسال 10 طلبات متزامنة بنفس مفتاح الأصالة",
                IdempotencyKey = sharedKey
            };

            const int concurrentCalls = 10;
            var tasks = new Task<HttpResponseMessage>[concurrentCalls];

            for (int i = 0; i < concurrentCalls; i++)
            {
                tasks[i] = qmClient.PostAsJsonAsync("/api/v1/audits", req);
            }

            var responses = await Task.WhenAll(tasks);

            Guid? winningAuditId = null;
            try
            {
                foreach (var res in responses)
                {
                    // Every concurrent request MUST return 200 or 201. NO 500 Internal Server Error is acceptable.
                    Assert.True(res.StatusCode == HttpStatusCode.Created || res.StatusCode == HttpStatusCode.OK,
                        $"Expected 200/201 but received {res.StatusCode}");

                    var item = await res.Content.ReadFromJsonAsync<AuditItemDto>();
                    Assert.NotNull(item);
                    if (winningAuditId == null)
                    {
                        winningAuditId = item.Id;
                    }
                    else
                    {
                        // Every request must return the exact same audit record
                        Assert.Equal(winningAuditId.Value, item.Id);
                    }
                }
            }
            finally
            {
                if (winningAuditId.HasValue)
                {
                    using var scope = _factory.Services.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                    var a = await db.Audits.FindAsync(winningAuditId.Value);
                    if (a != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == a.Id))
                    {
                        db.Audits.Remove(a);
                        await db.SaveChangesAsync();
                    }
                }
            }
        }

        [Fact]
        public async Task GetAudits_WithUnitFilter_ReturnsOnlyTargetUnitAudits()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var createdIds = new List<Guid>();
            try
            {
                // Create an operational audit for Health Center
                var reqHealth = new CreateAuditRequest
                {
                    OrganizationalUnitId = HealthCenterUnitId,
                    IsoStandardId = Iso9001StandardId,
                    StartDate = DateTime.UtcNow.AddDays(5),
                    EndDate = DateTime.UtcNow.AddDays(8),
                    LeadAuditorUserId = LeadAuditorUserId,
                    IdempotencyKey = $"FILTER_TEST_HC_{Guid.NewGuid():N}"
                };
                var resHealth = await qmClient.PostAsJsonAsync("/api/v1/audits", reqHealth);
                Assert.Equal(HttpStatusCode.Created, resHealth.StatusCode);
                var auditHealth = await resHealth.Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(auditHealth);
                createdIds.Add(auditHealth.Id);

                // Insert an audit directly for Faculty of IT into DB for filter testing
                using (var insertScope = _factory.Services.CreateScope())
                {
                    var insertDb = insertScope.ServiceProvider.GetRequiredService<IsoDbContext>();
                    var itAudit = new ZU.IsoSystem.Api.Models.Entities.Audit
                    {
                        Id = Guid.NewGuid(),
                        OrganizationalUnitId = FacultyOfItUnitId,
                        IsoStandardId = Iso9001StandardId,
                        CurrentStatus = "Ready",
                        StartDate = DateTime.UtcNow.AddDays(10),
                        EndDate = DateTime.UtcNow.AddDays(14),
                        LeadAuditorUserId = LeadAuditorUserId,
                        CreatedAtUtc = DateTime.UtcNow
                    };
                    insertDb.Audits.Add(itAudit);
                    await insertDb.SaveChangesAsync();
                    createdIds.Add(itAudit.Id);
                }

                // Filter by Health Center
                var filterRes = await qmClient.GetAsync($"/api/v1/audits?unitId={HealthCenterUnitId}");
                Assert.Equal(HttpStatusCode.OK, filterRes.StatusCode);
                var healthAudits = await filterRes.Content.ReadFromJsonAsync<List<AuditItemDto>>();
                Assert.NotNull(healthAudits);
                Assert.NotEmpty(healthAudits);
                Assert.All(healthAudits, a => Assert.Equal(HealthCenterUnitId, a.OrganizationalUnitId));

                // Filter by Faculty of IT
                var itRes = await qmClient.GetAsync($"/api/v1/audits?unitId={FacultyOfItUnitId}");
                Assert.Equal(HttpStatusCode.OK, itRes.StatusCode);
                var itAudits = await itRes.Content.ReadFromJsonAsync<List<AuditItemDto>>();
                Assert.NotNull(itAudits);
                Assert.NotEmpty(itAudits);
                Assert.All(itAudits, a => Assert.Equal(FacultyOfItUnitId, a.OrganizationalUnitId));
            }
            finally
            {
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                foreach (var id in createdIds)
                {
                    var a = await db.Audits.FindAsync(id);
                    if (a != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == id))
                    {
                        db.Audits.Remove(a);
                    }
                }
                await db.SaveChangesAsync();
            }
        }

        [Fact]
        public async Task GetAudits_WithStatusFilter_ReturnsOnlyMatchingStatusAudits()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var createdIds = new List<Guid>();
            try
            {
                // Create a Ready audit (with Lead Auditor)
                var reqReady = new CreateAuditRequest
                {
                    OrganizationalUnitId = HealthCenterUnitId,
                    IsoStandardId = Iso9001StandardId,
                    StartDate = DateTime.UtcNow.AddDays(2),
                    EndDate = DateTime.UtcNow.AddDays(5),
                    LeadAuditorUserId = LeadAuditorUserId,
                    IdempotencyKey = $"STATUS_TEST_READY_{Guid.NewGuid():N}"
                };
                var resReady = await qmClient.PostAsJsonAsync("/api/v1/audits", reqReady);
                var auditReady = await resReady.Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(auditReady);
                createdIds.Add(auditReady.Id);

                // Create a Draft audit (without Lead Auditor)
                var reqDraft = new CreateAuditRequest
                {
                    OrganizationalUnitId = HealthCenterUnitId,
                    IsoStandardId = Iso21001StandardId,
                    StartDate = DateTime.UtcNow.AddDays(7),
                    EndDate = DateTime.UtcNow.AddDays(9),
                    LeadAuditorUserId = null,
                    IdempotencyKey = $"STATUS_TEST_DRAFT_{Guid.NewGuid():N}"
                };
                var resDraft = await qmClient.PostAsJsonAsync("/api/v1/audits", reqDraft);
                var auditDraft = await resDraft.Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(auditDraft);
                createdIds.Add(auditDraft.Id);

                // Filter by Ready status
                var readyRes = await qmClient.GetAsync("/api/v1/audits?status=Ready");
                Assert.Equal(HttpStatusCode.OK, readyRes.StatusCode);
                var readyAudits = await readyRes.Content.ReadFromJsonAsync<List<AuditItemDto>>();
                Assert.NotNull(readyAudits);
                Assert.All(readyAudits, a => Assert.Equal("Ready", a.CurrentStatus));

                // Filter by Draft status
                var draftRes = await qmClient.GetAsync("/api/v1/audits?status=Draft");
                Assert.Equal(HttpStatusCode.OK, draftRes.StatusCode);
                var draftAudits = await draftRes.Content.ReadFromJsonAsync<List<AuditItemDto>>();
                Assert.NotNull(draftAudits);
                Assert.All(draftAudits, a => Assert.Equal("Draft", a.CurrentStatus));
            }
            finally
            {
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                foreach (var id in createdIds)
                {
                    var a = await db.Audits.FindAsync(id);
                    if (a != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == id))
                    {
                        db.Audits.Remove(a);
                    }
                }
                await db.SaveChangesAsync();
            }
        }

        [Fact]
        public async Task DashboardMetrics_AfterAuditCreation_ReflectsNewAuditInStatusCounts()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var createdIds = new List<Guid>();
            try
            {
                // 1. Get initial metrics
                var initialRes = await qmClient.GetAsync("/api/v1/dashboard/metrics");
                Assert.Equal(HttpStatusCode.OK, initialRes.StatusCode);
                var initialMetrics = await initialRes.Content.ReadFromJsonAsync<DashboardMetricsDto>();
                Assert.NotNull(initialMetrics);
                var initialReady = initialMetrics.AuditsByStatus.Ready;
                var initialActive = initialMetrics.ActiveAudits;

                // 2. Create a Ready audit in V1 pilot unit (Health Center)
                var req = new CreateAuditRequest
                {
                    OrganizationalUnitId = HealthCenterUnitId,
                    IsoStandardId = Iso9001StandardId,
                    StartDate = DateTime.UtcNow.AddDays(15),
                    EndDate = DateTime.UtcNow.AddDays(20),
                    LeadAuditorUserId = LeadAuditorUserId,
                    IdempotencyKey = $"METRICS_SYNC_TEST_{Guid.NewGuid():N}"
                };
                var createRes = await qmClient.PostAsJsonAsync("/api/v1/audits", req);
                Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
                var createdAudit = await createRes.Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(createdAudit);
                createdIds.Add(createdAudit.Id);

                // 3. Verify metrics updated dynamically
                var updatedRes = await qmClient.GetAsync("/api/v1/dashboard/metrics");
                Assert.Equal(HttpStatusCode.OK, updatedRes.StatusCode);
                var updatedMetrics = await updatedRes.Content.ReadFromJsonAsync<DashboardMetricsDto>();
                Assert.NotNull(updatedMetrics);

                Assert.Equal(initialReady + 1, updatedMetrics.AuditsByStatus.Ready);
                Assert.Equal(initialActive + 1, updatedMetrics.ActiveAudits);
            }
            finally
            {
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                foreach (var id in createdIds)
                {
                    var a = await db.Audits.FindAsync(id);
                    if (a != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == id))
                    {
                        db.Audits.Remove(a);
                    }
                }
                await db.SaveChangesAsync();
            }
        }
    }
}
