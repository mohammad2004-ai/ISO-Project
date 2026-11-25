using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class AuditCyclesAndHierarchyTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;
        private readonly HttpClient _client;

        private static readonly Guid PresidencyUnitId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid FacultyOfItUnitId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly Guid HealthCenterUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        private static readonly Guid Iso9001StandardId = Guid.Parse("99999999-9999-9999-9999-999999999999");
        private static readonly Guid LeadAuditorUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly Guid SeededCycleId = Guid.Parse("88888888-8888-8888-8888-888888888888");

        public AuditCyclesAndHierarchyTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
            _client = factory.CreateClient();
        }

        [Fact]
        public async Task Test1_GetAuditCycles_WithoutToken_Returns401Unauthorized()
        {
            var response = await _client.GetAsync("/api/v1/audit-cycles");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task Test2_GetAuditCycles_WithAuthenticatedToken_ReturnsSeededActiveCycle()
        {
            var authClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(authClient, "qm.dev");

            var response = await authClient.GetAsync("/api/v1/audit-cycles");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var cycles = await response.Content.ReadFromJsonAsync<List<AuditCycleDto>>();
            Assert.NotNull(cycles);
            Assert.NotEmpty(cycles);

            var activeCycle = cycles.FirstOrDefault(c => c.Id == SeededCycleId);
            Assert.NotNull(activeCycle);
            Assert.Equal("CYCLE-2025-2026", activeCycle.Code);
            Assert.True(activeCycle.IsActive);
            Assert.False(string.IsNullOrWhiteSpace(activeCycle.NameAr));
            Assert.False(string.IsNullOrWhiteSpace(activeCycle.NameEn));
            Assert.True(activeCycle.StartDate < activeCycle.EndDate);
        }

        [Fact]
        public async Task Test3_GetSubUnits_ForPresidency_ReturnsDirectChildUnits()
        {
            var authClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(authClient, "qm.dev");

            var response = await authClient.GetAsync($"/api/v1/organization/units/{PresidencyUnitId}/sub-units");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var subUnits = await response.Content.ReadFromJsonAsync<List<OrganizationalUnitDto>>();
            Assert.NotNull(subUnits);
            Assert.Equal(24, subUnits.Count);
            Assert.All(subUnits, u => Assert.Equal(PresidencyUnitId, u.ParentUnitId));
        }

        [Fact]
        public async Task Test4_GetSubUnits_ForFacultyWithoutChildren_ReturnsEmptyList()
        {
            var authClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(authClient, "qm.dev");

            var response = await authClient.GetAsync($"/api/v1/organization/units/{FacultyOfItUnitId}/sub-units");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var subUnits = await response.Content.ReadFromJsonAsync<List<OrganizationalUnitDto>>();
            Assert.NotNull(subUnits);
            Assert.Empty(subUnits);
        }

        [Fact]
        public async Task Test5_GetSubUnits_ForNonExistentUnit_Returns404NotFound()
        {
            var authClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(authClient, "qm.dev");

            var nonExistentId = Guid.NewGuid();
            var response = await authClient.GetAsync($"/api/v1/organization/units/{nonExistentId}/sub-units");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        [Fact]
        public async Task Test6_ScheduleAudit_WithExplicitAuditCycleId_PersistsCycleInIsolatedDatabase()
        {
            var authClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(authClient, "qm.dev");

            var testKey = $"TEST_EXPLICIT_CYCLE_{Guid.NewGuid():N}";
            var request = new CreateAuditRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                IsoStandardId = Iso9001StandardId,
                AuditCycleId = SeededCycleId,
                StartDate = DateTime.UtcNow.AddDays(40),
                EndDate = DateTime.UtcNow.AddDays(45),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "تدقيق اختبار ربط دورة التدقيق الصريحة في قاعدة معزولة",
                IdempotencyKey = testKey
            };

            Guid? createdAuditId = null;
            try
            {
                var response = await authClient.PostAsJsonAsync("/api/v1/audits", request);
                Assert.Equal(HttpStatusCode.Created, response.StatusCode);

                var created = await response.Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(created);
                createdAuditId = created.Id;
                Assert.Equal(SeededCycleId, created.AuditCycleId);

                // Verify via GET /api/v1/audits/{id} (where AuditCycle is eagerly loaded)
                var getRes = await authClient.GetAsync($"/api/v1/audits/{createdAuditId.Value}");
                Assert.Equal(HttpStatusCode.OK, getRes.StatusCode);
                var fetched = await getRes.Content.ReadFromJsonAsync<AuditDetailDto>();
                Assert.NotNull(fetched);
                Assert.Equal(SeededCycleId, fetched.AuditCycleId);
                Assert.Equal("CYCLE-2025-2026", fetched.AuditCycleCode);

                // Verify in isolated database
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var auditInDb = await db.Audits.Include(a => a.AuditCycle).FirstOrDefaultAsync(a => a.Id == createdAuditId.Value);
                Assert.NotNull(auditInDb);
                Assert.Equal(SeededCycleId, auditInDb.AuditCycleId);
                Assert.Equal("CYCLE-2025-2026", auditInDb.AuditCycle?.Code);
            }
            finally
            {
                if (createdAuditId.HasValue)
                {
                    using var scope = _factory.Services.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                    var audit = await db.Audits.FindAsync(createdAuditId.Value);
                    if (audit != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == audit.Id))
                    {
                        db.Audits.Remove(audit);
                        await db.SaveChangesAsync();
                    }
                }
            }
        }

        [Fact]
        public async Task Test7_ScheduleAudit_IdenticalReplay_ReturnsExistingAuditWithoutDuplicate()
        {
            var authClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(authClient, "qm.dev");

            var testKey = $"TEST_IDEM_REPLAY_{Guid.NewGuid():N}";
            var request = new CreateAuditRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                IsoStandardId = Iso9001StandardId,
                AuditCycleId = SeededCycleId,
                StartDate = DateTime.UtcNow.AddDays(50),
                EndDate = DateTime.UtcNow.AddDays(55),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "تدقيق التحقق من إعادة الطلب المطابق",
                IdempotencyKey = testKey
            };

            Guid? createdAuditId = null;
            try
            {
                // First execution: 201 Created
                var resp1 = await authClient.PostAsJsonAsync("/api/v1/audits", request);
                Assert.Equal(HttpStatusCode.Created, resp1.StatusCode);
                var created = await resp1.Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(created);
                createdAuditId = created.Id;

                // Identical replay: 200 OK or 201 Created returning same audit
                var resp2 = await authClient.PostAsJsonAsync("/api/v1/audits", request);
                Assert.True(resp2.StatusCode == HttpStatusCode.OK || resp2.StatusCode == HttpStatusCode.Created);

                var replayed = await resp2.Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(replayed);
                Assert.Equal(createdAuditId, replayed.Id);

                // Verify transitions count in isolated DB remains exactly 1
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var transitionsCount = await db.WorkflowTransitions.CountAsync(t => t.IdempotencyKey == testKey);
                Assert.Equal(1, transitionsCount);
            }
            finally
            {
                if (createdAuditId.HasValue)
                {
                    using var scope = _factory.Services.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                    var audit = await db.Audits.FindAsync(createdAuditId.Value);
                    if (audit != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == audit.Id))
                    {
                        db.Audits.Remove(audit);
                        await db.SaveChangesAsync();
                    }
                }
            }
        }

        [Fact]
        public async Task Test8_ScheduleAudit_ReusingKeyWithDifferentAuditCycleId_Returns409Conflict()
        {
            var authClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(authClient, "qm.dev");

            var testKey = $"TEST_IDEM_CYCLE_CONFLICT_{Guid.NewGuid():N}";
            var firstCycleId = SeededCycleId;
            var differentCycleId = Guid.NewGuid(); // Altered cycle ID

            var initialRequest = new CreateAuditRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                IsoStandardId = Iso9001StandardId,
                AuditCycleId = firstCycleId,
                StartDate = DateTime.UtcNow.AddDays(60),
                EndDate = DateTime.UtcNow.AddDays(65),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "تدقيق اختبار تعارض دورة التدقيق بنفس المفتاح",
                IdempotencyKey = testKey
            };

            Guid? createdAuditId = null;
            try
            {
                // Step 1: Initial successful audit creation
                var resp1 = await authClient.PostAsJsonAsync("/api/v1/audits", initialRequest);
                Assert.Equal(HttpStatusCode.Created, resp1.StatusCode);
                var created = await resp1.Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(created);
                createdAuditId = created.Id;

                // Step 2: Replay request with SAME key and SAME fields, but DIFFERENT AuditCycleId
                var conflictingRequest = new CreateAuditRequest
                {
                    OrganizationalUnitId = HealthCenterUnitId,
                    IsoStandardId = Iso9001StandardId,
                    AuditCycleId = differentCycleId, // Changed!
                    StartDate = DateTime.UtcNow.AddDays(60),
                    EndDate = DateTime.UtcNow.AddDays(65),
                    LeadAuditorUserId = LeadAuditorUserId,
                    ScopeDescription = "تدقيق اختبار تعارض دورة التدقيق بنفس المفتاح",
                    IdempotencyKey = testKey
                };

                var resp2 = await authClient.PostAsJsonAsync("/api/v1/audits", conflictingRequest);
                Assert.Equal(HttpStatusCode.Conflict, resp2.StatusCode);

                // Step 3: Verify conflict error message indicates audit cycle discrepancy
                var errObj = await resp2.Content.ReadFromJsonAsync<Dictionary<string, string>>();
                Assert.NotNull(errObj);
                Assert.True(errObj.ContainsKey("message"));
                Assert.Contains("دورة تدقيق", errObj["message"]);

                // Step 4: Verify in isolated database that audit and transition counts for this key did not duplicate
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var auditsCount = await db.Audits.CountAsync(a => a.Id == createdAuditId.Value);
                Assert.Equal(1, auditsCount);

                var transitionsCount = await db.WorkflowTransitions.CountAsync(t => t.IdempotencyKey == testKey);
                Assert.Equal(1, transitionsCount);
            }
            finally
            {
                if (createdAuditId.HasValue)
                {
                    using var scope = _factory.Services.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                    var audit = await db.Audits.FindAsync(createdAuditId.Value);
                    if (audit != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == audit.Id))
                    {
                        db.Audits.Remove(audit);
                        await db.SaveChangesAsync();
                    }
                }
            }
        }
    }
}
