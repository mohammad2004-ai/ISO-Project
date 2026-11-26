using System;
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
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class AuditSchedulingTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;
        private readonly HttpClient _client;
        private static readonly Guid FacultyOfItUnitId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly Guid FacultyOfPharmacyUnitId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        private static readonly Guid HealthCenterUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        private static readonly Guid Iso9001StandardId = Guid.Parse("99999999-9999-9999-9999-999999999999");
        private static readonly Guid Iso21001StandardId = Guid.Parse("88888888-9999-9999-9999-999999999999");
        private static readonly Guid LeadAuditorUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

        public AuditSchedulingTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
            _client = factory.CreateClient();
        }

        [Fact]
        public async Task GetStandards_WithoutToken_Returns401Unauthorized()
        {
            var response = await _client.GetAsync("/api/v1/standards");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task GetStandards_WithAuthenticatedToken_ReturnsActiveIsoStandardsFromDatabase()
        {
            var authClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(authClient, "qm.dev");

            var response = await authClient.GetAsync("/api/v1/standards");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var standards = await response.Content.ReadFromJsonAsync<List<IsoStandardDto>>();
            Assert.NotNull(standards);
            Assert.True(standards.Count >= 2);
            Assert.Contains(standards, s => s.Code == "ISO_9001_2015");
            Assert.Contains(standards, s => s.Code == "ISO_21001_2025");
        }

        [Fact]
        public async Task ScheduleAudit_WithoutToken_Returns401Unauthorized()
        {
            var request = new CreateAuditRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(7),
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "تدقيق بدون مصادقة"
            };

            var response = await _client.PostAsJsonAsync("/api/v1/audits", request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task ScheduleAudit_WithSpoofedHeader_WithoutToken_Returns401Unauthorized()
        {
            // Sending X-User-Role: ROLE_QUALITY_MANAGER without a valid Bearer token must be ignored and rejected
            var request = new CreateAuditRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(7),
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "محاولة تزوير الترويسة"
            };

            var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/audits")
            {
                Content = JsonContent.Create(request)
            };
            message.Headers.Add("X-User-Role", "ROLE_QUALITY_MANAGER");

            var response = await _client.SendAsync(message);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task ScheduleAudit_AsQualityOfficer_Returns403Forbidden()
        {
            var qoClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qoClient, "qo.it");

            var request = new CreateAuditRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(7),
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "تدقيق نظام إدارة الجودة لكلية تكنولوجيا المعلومات"
            };

            var response = await qoClient.PostAsJsonAsync("/api/v1/audits", request);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        [Fact]
        public async Task ScheduleAudit_WithNonPilotUnit_Returns403Forbidden()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var request = new CreateAuditRequest
            {
                OrganizationalUnitId = Guid.Parse("11111111-1111-1111-1111-111111111111"), // Non-operational unit (PRESIDENCY)
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(7),
                EndDate = DateTime.UtcNow.AddDays(10),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "تدقيق لكلية تكنولوجيا المعلومات خارج نطاق المركز الصحي التجريبي"
            };

            var response = await qmClient.PostAsJsonAsync("/api/v1/audits", request);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        [Fact]
        public async Task ScheduleAudit_WithInvalidDateRange_Returns400BadRequest()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            // Arrange: EndDate precedes StartDate
            var request = new CreateAuditRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(10),
                EndDate = DateTime.UtcNow.AddDays(5),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "فحص نطاق التاريخ الخاطئ"
            };

            var response = await qmClient.PostAsJsonAsync("/api/v1/audits", request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task ScheduleAudit_WithNonExistentUnit_Returns400BadRequest()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var request = new CreateAuditRequest
            {
                OrganizationalUnitId = Guid.NewGuid(),
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(1),
                EndDate = DateTime.UtcNow.AddDays(3),
                LeadAuditorUserId = LeadAuditorUserId
            };

            var response = await qmClient.PostAsJsonAsync("/api/v1/audits", request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task ScheduleAudit_AsQualityManager_CreatesAuditAndInitialTransition()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            // Arrange
            var testKey = $"TEST_SCHED_{Guid.NewGuid():N}";
            var request = new CreateAuditRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(14),
                EndDate = DateTime.UtcNow.AddDays(17),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "تدقيق رسمي لدورة 2025-2026 لمركز صحي الجامعة",
                IdempotencyKey = testKey
            };

            // Act: Create Audit
            var response = await qmClient.PostAsJsonAsync("/api/v1/audits", request);

            // Assert: 201 Created
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var created = await response.Content.ReadFromJsonAsync<AuditItemDto>();
            Assert.NotNull(created);
            Assert.NotEqual(Guid.Empty, created.Id);
            Assert.Equal(HealthCenterUnitId, created.OrganizationalUnitId);
            Assert.Equal("Ready", created.CurrentStatus);
            Assert.Equal("ISO_9001_2015", created.StandardCode);

            // Verify Audit Detail and Initial Transition via GET /api/v1/audits/{id}
            var detailResponse = await qmClient.GetAsync($"/api/v1/audits/{created.Id}");
            Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
            var detail = await detailResponse.Content.ReadFromJsonAsync<AuditDetailDto>();
            Assert.NotNull(detail);
            Assert.NotEmpty(detail.Transitions);
            var firstTransition = detail.Transitions[0];
            Assert.Equal("None", firstTransition.FromStatus);
            Assert.Equal("Ready", firstTransition.ToStatus);
            Assert.Equal(testKey, firstTransition.IdempotencyKey);

            // Verify Idempotent Replay returns the exact same audit without duplicate creation
            var replayResponse = await qmClient.PostAsJsonAsync("/api/v1/audits", request);
            Assert.True(replayResponse.StatusCode == HttpStatusCode.Created || replayResponse.StatusCode == HttpStatusCode.OK);
            var replayed = await replayResponse.Content.ReadFromJsonAsync<AuditItemDto>();
            Assert.NotNull(replayed);
            Assert.Equal(created.Id, replayed.Id);

            // Cleanup: remove the test audit so subsequent tests enjoy a pristine database state
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var auditToDelete = await db.Audits.FindAsync(created.Id);
            if (auditToDelete != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == auditToDelete.Id))
            {
                db.Audits.Remove(auditToDelete);
                await db.SaveChangesAsync();
            }
        }

        [Fact]
        public async Task ScheduleAudit_ReusingKeyWithDifferentUnit_Returns409Conflict()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var testKey = $"TEST_DIFF_UNIT_{Guid.NewGuid():N}";
            var request1 = new CreateAuditRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(10),
                EndDate = DateTime.UtcNow.AddDays(14),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "تدقيق أول لمركز صحي الجامعة",
                IdempotencyKey = testKey
            };

            Guid? createdId = null;
            try
            {
                // Step 1: Initial successful creation
                var resp1 = await qmClient.PostAsJsonAsync("/api/v1/audits", request1);
                Assert.Equal(HttpStatusCode.Created, resp1.StatusCode);
                var created = await resp1.Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(created);
                createdId = created.Id;

                // Step 2: Reusing the same Idempotency-Key with a different Unit (rejected with 409 or 403)
                var request2 = new CreateAuditRequest
                {
                    OrganizationalUnitId = FacultyOfPharmacyUnitId,
                    IsoStandardId = Iso9001StandardId,
                    StartDate = DateTime.UtcNow.AddDays(10),
                    EndDate = DateTime.UtcNow.AddDays(14),
                    LeadAuditorUserId = LeadAuditorUserId,
                    ScopeDescription = "تدقيق أول لمركز صحي الجامعة",
                    IdempotencyKey = testKey
                };

                var resp2 = await qmClient.PostAsJsonAsync("/api/v1/audits", request2);
                Assert.True(resp2.StatusCode == HttpStatusCode.Conflict || resp2.StatusCode == HttpStatusCode.Forbidden);

                // Verify that only 1 audit exists in the database
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var auditsWithKey = await db.WorkflowTransitions
                    .Where(t => t.IdempotencyKey == testKey)
                    .Select(t => t.AuditId)
                    .Distinct()
                    .ToListAsync();
                Assert.Single(auditsWithKey);
            }
            finally
            {
                if (createdId.HasValue)
                {
                    using var scope = _factory.Services.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                    var audit = await db.Audits.FindAsync(createdId.Value);
                    if (audit != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == audit.Id))
                    {
                        db.Audits.Remove(audit);
                        await db.SaveChangesAsync();
                    }
                }
            }
        }

        [Fact]
        public async Task ScheduleAudit_ReusingKeyWithDifferentStandard_Returns409Conflict()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var testKey = $"TEST_DIFF_STD_{Guid.NewGuid():N}";
            var request1 = new CreateAuditRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(10),
                EndDate = DateTime.UtcNow.AddDays(14),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "تدقيق معيار 9001",
                IdempotencyKey = testKey
            };

            Guid? createdId = null;
            try
            {
                var resp1 = await qmClient.PostAsJsonAsync("/api/v1/audits", request1);
                Assert.Equal(HttpStatusCode.Created, resp1.StatusCode);
                var created = await resp1.Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(created);
                createdId = created.Id;

                // Reusing same key with ISO 21001 instead of ISO 9001
                var request2 = new CreateAuditRequest
                {
                    OrganizationalUnitId = HealthCenterUnitId,
                    IsoStandardId = Iso21001StandardId,
                    StartDate = DateTime.UtcNow.AddDays(10),
                    EndDate = DateTime.UtcNow.AddDays(14),
                    LeadAuditorUserId = LeadAuditorUserId,
                    ScopeDescription = "تدقيق معيار 9001",
                    IdempotencyKey = testKey
                };

                var resp2 = await qmClient.PostAsJsonAsync("/api/v1/audits", request2);
                Assert.Equal(HttpStatusCode.Conflict, resp2.StatusCode);
            }
            finally
            {
                if (createdId.HasValue)
                {
                    using var scope = _factory.Services.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                    var audit = await db.Audits.FindAsync(createdId.Value);
                    if (audit != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == audit.Id))
                    {
                        db.Audits.Remove(audit);
                        await db.SaveChangesAsync();
                    }
                }
            }
        }

        [Fact]
        public async Task ScheduleAudit_ReusingKeyWithDifferentDates_Returns409Conflict()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var testKey = $"TEST_DIFF_DATE_{Guid.NewGuid():N}";
            var request1 = new CreateAuditRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(10),
                EndDate = DateTime.UtcNow.AddDays(14),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "تدقيق تاريخ محدد",
                IdempotencyKey = testKey
            };

            Guid? createdId = null;
            try
            {
                var resp1 = await qmClient.PostAsJsonAsync("/api/v1/audits", request1);
                Assert.Equal(HttpStatusCode.Created, resp1.StatusCode);
                var created = await resp1.Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(created);
                createdId = created.Id;

                // Reusing same key with StartDate shifted by 1 day
                var request2 = new CreateAuditRequest
                {
                    OrganizationalUnitId = HealthCenterUnitId,
                    IsoStandardId = Iso9001StandardId,
                    StartDate = DateTime.UtcNow.AddDays(11),
                    EndDate = DateTime.UtcNow.AddDays(14),
                    LeadAuditorUserId = LeadAuditorUserId,
                    ScopeDescription = "تدقيق تاريخ محدد",
                    IdempotencyKey = testKey
                };

                var resp2 = await qmClient.PostAsJsonAsync("/api/v1/audits", request2);
                Assert.Equal(HttpStatusCode.Conflict, resp2.StatusCode);
            }
            finally
            {
                if (createdId.HasValue)
                {
                    using var scope = _factory.Services.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                    var audit = await db.Audits.FindAsync(createdId.Value);
                    if (audit != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == audit.Id))
                    {
                        db.Audits.Remove(audit);
                        await db.SaveChangesAsync();
                    }
                }
            }
        }

        [Fact]
        public async Task ScheduleAudit_ReusingKeyWithDifferentScope_Returns409Conflict()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var testKey = $"TEST_DIFF_SCOPE_{Guid.NewGuid():N}";
            var request1 = new CreateAuditRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(10),
                EndDate = DateTime.UtcNow.AddDays(14),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "النطاق الأصلي الأول",
                IdempotencyKey = testKey
            };

            Guid? createdId = null;
            try
            {
                var resp1 = await qmClient.PostAsJsonAsync("/api/v1/audits", request1);
                Assert.Equal(HttpStatusCode.Created, resp1.StatusCode);
                var created = await resp1.Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(created);
                createdId = created.Id;

                // Reusing same key with different scope description
                var request2 = new CreateAuditRequest
                {
                    OrganizationalUnitId = HealthCenterUnitId,
                    IsoStandardId = Iso9001StandardId,
                    StartDate = DateTime.UtcNow.AddDays(10),
                    EndDate = DateTime.UtcNow.AddDays(14),
                    LeadAuditorUserId = LeadAuditorUserId,
                    ScopeDescription = "نطاق مغاير تمامًا للطلب الأصلي",
                    IdempotencyKey = testKey
                };

                var resp2 = await qmClient.PostAsJsonAsync("/api/v1/audits", request2);
                Assert.Equal(HttpStatusCode.Conflict, resp2.StatusCode);
            }
            finally
            {
                if (createdId.HasValue)
                {
                    using var scope = _factory.Services.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                    var audit = await db.Audits.FindAsync(createdId.Value);
                    if (audit != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == audit.Id))
                    {
                        db.Audits.Remove(audit);
                        await db.SaveChangesAsync();
                    }
                }
            }
        }

        [Fact]
        public async Task ScheduleAudit_ConcurrentIdenticalRequests_CreatesExactlyOneAuditAndOneTransition()
        {
            var qmClient1 = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient1, "qm.dev");

            var qmClient2 = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient2, "qm.dev");

            var testKey = $"CONCURRENT_IDEM_{Guid.NewGuid():N}";
            var request = new CreateAuditRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(20),
                EndDate = DateTime.UtcNow.AddDays(25),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "تدقيق متزامن متطابق",
                IdempotencyKey = testKey
            };

            Guid? createdId = null;
            try
            {
                // Run both requests concurrently
                var task1 = qmClient1.PostAsJsonAsync("/api/v1/audits", request);
                var task2 = qmClient2.PostAsJsonAsync("/api/v1/audits", request);
                var responses = await Task.WhenAll(task1, task2);

                // Both must succeed (one 201 Created, the other 200 OK or 201 Created)
                Assert.All(responses, r => Assert.True(r.StatusCode == HttpStatusCode.Created || r.StatusCode == HttpStatusCode.OK));

                var audit1 = await responses[0].Content.ReadFromJsonAsync<AuditItemDto>();
                var audit2 = await responses[1].Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(audit1);
                Assert.NotNull(audit2);
                Assert.Equal(audit1.Id, audit2.Id);
                createdId = audit1.Id;

                // Verify in DB that only 1 audit and 1 transition exist for this idempotency key
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var transitionsCount = await db.WorkflowTransitions.CountAsync(t => t.IdempotencyKey == testKey);
                Assert.Equal(1, transitionsCount);

                var auditsCount = await db.Audits.CountAsync(a => a.Id == createdId.Value);
                Assert.Equal(1, auditsCount);
            }
            finally
            {
                if (createdId.HasValue)
                {
                    using var scope = _factory.Services.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                    var audit = await db.Audits.FindAsync(createdId.Value);
                    if (audit != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == audit.Id))
                    {
                        db.Audits.Remove(audit);
                        await db.SaveChangesAsync();
                    }
                }
            }
        }

        [Fact]
        public async Task ScheduleAudit_ConcurrentConflictingRequests_CreatesAtMostOneAuditAndRejectsConflictWith409()
        {
            var qmClient1 = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient1, "qm.dev");

            var qmClient2 = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient2, "qm.dev");

            var testKey = $"CONCURRENT_CONFLICT_{Guid.NewGuid():N}";
            var requestA = new CreateAuditRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(20),
                EndDate = DateTime.UtcNow.AddDays(25),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "تدقيق متنافس أ",
                IdempotencyKey = testKey
            };

            var requestB = new CreateAuditRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                IsoStandardId = Iso21001StandardId, // Conflicting ISO standard under same idempotency key
                StartDate = DateTime.UtcNow.AddDays(20),
                EndDate = DateTime.UtcNow.AddDays(25),
                LeadAuditorUserId = LeadAuditorUserId,
                ScopeDescription = "تدقيق متنافس ب",
                IdempotencyKey = testKey
            };

            Guid? createdId = null;
            try
            {
                // Run both competing requests concurrently
                var task1 = qmClient1.PostAsJsonAsync("/api/v1/audits", requestA);
                var task2 = qmClient2.PostAsJsonAsync("/api/v1/audits", requestB);
                var responses = await Task.WhenAll(task1, task2);

                // Exactly one must succeed with 201 Created, and the competing one must be rejected with 409 Conflict
                var statusCodes = responses.Select(r => r.StatusCode).ToList();
                Assert.Contains(HttpStatusCode.Created, statusCodes);
                Assert.Contains(HttpStatusCode.Conflict, statusCodes);

                var successResp = responses.First(r => r.StatusCode == HttpStatusCode.Created);
                var created = await successResp.Content.ReadFromJsonAsync<AuditItemDto>();
                Assert.NotNull(created);
                createdId = created.Id;

                // Verify in DB that only 1 audit and 1 transition exist for this idempotency key
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var transitionsCount = await db.WorkflowTransitions.CountAsync(t => t.IdempotencyKey == testKey);
                Assert.Equal(1, transitionsCount);
            }
            finally
            {
                if (createdId.HasValue)
                {
                    using var scope = _factory.Services.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                    var audit = await db.Audits.FindAsync(createdId.Value);
                    if (audit != null && !await db.WorkflowTransitions.AnyAsync(t => t.AuditId == audit.Id))
                    {
                        db.Audits.Remove(audit);
                        await db.SaveChangesAsync();
                    }
                }
            }
        }

        #region Stage 1A — Backend Audit Authorization Hardening Tests

        private async Task<(Guid dualUserId, Guid auditLeadAssignedId, Guid auditDualAssignedId, Guid auditUnitOnlyId, Guid auditForeignUnassignedId, Guid auditBothId, Guid auditDualBothId)> SetupStage1AAuthorizationAuditsAsync()
        {
            var dualUserId = Guid.Parse("e2222222-2222-2222-2222-222222222222");

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();

            // 1. Ensure dual-role test user exists in zu_iso_test_db
            var existingUser = await db.Users.FindAsync(dualUserId);
            var qm = await db.Users.FirstAsync(u => u.Username == "qm.dev");
            if (existingUser == null)
            {
                var dualUser = new User
                {
                    Id = dualUserId,
                    Username = "auditor.dual.test",
                    FullNameAr = "مدقق مزدوج الصلاحيات للتجربة",
                    FullNameEn = "Dual Role Test Auditor",
                    Email = "dual.test@zu.edu.jo",
                    EmployeeNumber = "4999",
                    PasswordHash = qm.PasswordHash,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                };
                db.Users.Add(dualUser);
            }

            var hasLeadRole = await db.UserRoleAssignments.AnyAsync(r => r.UserId == dualUserId && r.RoleName == "ROLE_LEAD_AUDITOR");
            if (!hasLeadRole)
            {
                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = dualUserId,
                    RoleName = "ROLE_LEAD_AUDITOR",
                    AssignedAtUtc = DateTime.UtcNow
                });
            }

            var hasQoRole = await db.UserRoleAssignments.AnyAsync(r => r.UserId == dualUserId && r.RoleName == "ROLE_QUALITY_OFFICER");
            if (!hasQoRole)
            {
                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = dualUserId,
                    RoleName = "ROLE_QUALITY_OFFICER",
                    OrganizationalUnitId = FacultyOfItUnitId,
                    AssignedAtUtc = DateTime.UtcNow
                });
            }

            var hasActiveAppt = await db.QualityOfficerAppointments.AnyAsync(q => q.NewOfficerUserId == dualUserId && q.AppointmentStatus == "Active");
            if (!hasActiveAppt)
            {
                db.QualityOfficerAppointments.Add(new QualityOfficerAppointment
                {
                    Id = Guid.NewGuid(),
                    OrganizationalUnitId = FacultyOfItUnitId,
                    NewOfficerUserId = dualUserId,
                    AppointedByUserId = qm.Id,
                    AppointmentStatus = "Active",
                    Reason = "Dual role test fixture"
                });
            }

            await db.SaveChangesAsync();

            // 2. Create test audits in zu_iso_test_db
            // Audit 1: Pharmacy unit, assigned to pure Lead Auditor (auditor.lead)
            var auditLeadAssigned = new Audit
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = FacultyOfPharmacyUnitId,
                IsoStandardId = Iso9001StandardId,
                CurrentStatus = "Ready",
                StartDate = DateTime.UtcNow.AddDays(10),
                EndDate = DateTime.UtcNow.AddDays(15),
                LeadAuditorUserId = LeadAuditorUserId,
                CreatedAtUtc = DateTime.UtcNow
            };

            // Audit 2: Pharmacy unit, assigned to dual-role user (auditor.dual.test)
            var auditDualAssigned = new Audit
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = FacultyOfPharmacyUnitId,
                IsoStandardId = Iso9001StandardId,
                CurrentStatus = "Ready",
                StartDate = DateTime.UtcNow.AddDays(12),
                EndDate = DateTime.UtcNow.AddDays(17),
                LeadAuditorUserId = dualUserId,
                CreatedAtUtc = DateTime.UtcNow
            };

            // Audit 3: IT unit, unassigned lead (unit-only audit for qo.it and auditor.dual.test)
            var auditUnitOnly = new Audit
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = FacultyOfItUnitId,
                IsoStandardId = Iso9001StandardId,
                CurrentStatus = "Draft",
                StartDate = DateTime.UtcNow.AddDays(20),
                EndDate = DateTime.UtcNow.AddDays(25),
                LeadAuditorUserId = null,
                CreatedAtUtc = DateTime.UtcNow
            };

            // Audit 4: Pharmacy unit, unassigned lead (foreign to IT, unassigned to any auditor)
            var auditForeignUnassigned = new Audit
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = FacultyOfPharmacyUnitId,
                IsoStandardId = Iso9001StandardId,
                CurrentStatus = "Draft",
                StartDate = DateTime.UtcNow.AddDays(30),
                EndDate = DateTime.UtcNow.AddDays(35),
                LeadAuditorUserId = null,
                CreatedAtUtc = DateTime.UtcNow
            };

            // Audit 5: IT unit, assigned to pure Lead Auditor (auditor.lead)
            var auditBoth = new Audit
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = FacultyOfItUnitId,
                IsoStandardId = Iso9001StandardId,
                CurrentStatus = "Ready",
                StartDate = DateTime.UtcNow.AddDays(40),
                EndDate = DateTime.UtcNow.AddDays(45),
                LeadAuditorUserId = LeadAuditorUserId,
                CreatedAtUtc = DateTime.UtcNow
            };

            // Audit 6: IT unit, assigned to dual-role user (auditor.dual.test)
            var auditDualBoth = new Audit
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = FacultyOfItUnitId,
                IsoStandardId = Iso9001StandardId,
                CurrentStatus = "Ready",
                StartDate = DateTime.UtcNow.AddDays(42),
                EndDate = DateTime.UtcNow.AddDays(47),
                LeadAuditorUserId = dualUserId,
                CreatedAtUtc = DateTime.UtcNow
            };

            db.Audits.AddRange(auditLeadAssigned, auditDualAssigned, auditUnitOnly, auditForeignUnassigned, auditBoth, auditDualBoth);
            await db.SaveChangesAsync();

            return (dualUserId, auditLeadAssigned.Id, auditDualAssigned.Id, auditUnitOnly.Id, auditForeignUnassigned.Id, auditBoth.Id, auditDualBoth.Id);
        }

        private async Task CleanupStage1AAuthorizationAuditsAsync(params Guid[] auditIds)
        {
            var dualUserId = Guid.Parse("e2222222-2222-2222-2222-222222222222");
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var audits = await db.Audits.Where(a => auditIds.Contains(a.Id)).ToListAsync();
            if (audits.Count > 0)
            {
                db.Audits.RemoveRange(audits);
            }

            var appts = await db.QualityOfficerAppointments.Where(q => q.NewOfficerUserId == dualUserId).ToListAsync();
            if (appts.Count > 0)
            {
                db.QualityOfficerAppointments.RemoveRange(appts);
            }

            var roles = await db.UserRoleAssignments.Where(r => r.UserId == dualUserId).ToListAsync();
            if (roles.Count > 0)
            {
                db.UserRoleAssignments.RemoveRange(roles);
            }

            await db.SaveChangesAsync();
        }

        [Fact]
        public async Task LeadAuditor_ListAudits_Returns403Forbidden_UnderV1ExclusiveQualityManagerGovernance()
        {
            var fixture = await SetupStage1AAuthorizationAuditsAsync();
            try
            {
                var leadClient = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(leadClient, "auditor.lead");

                var response = await leadClient.GetAsync("/api/v1/audits");
                Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            }
            finally
            {
                await CleanupStage1AAuthorizationAuditsAsync(
                    fixture.auditLeadAssignedId, fixture.auditDualAssignedId,
                    fixture.auditUnitOnlyId, fixture.auditForeignUnassignedId,
                    fixture.auditBothId, fixture.auditDualBothId);
            }
        }

        [Fact]
        public async Task LeadAuditor_GetAuditById_Returns403Forbidden_UnderV1ExclusiveQualityManagerGovernance()
        {
            var fixture = await SetupStage1AAuthorizationAuditsAsync();
            try
            {
                var leadClient = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(leadClient, "auditor.lead");

                var assignedResp = await leadClient.GetAsync($"/api/v1/audits/{fixture.auditLeadAssignedId}");
                Assert.Equal(HttpStatusCode.Forbidden, assignedResp.StatusCode);

                var unassignedResp = await leadClient.GetAsync($"/api/v1/audits/{fixture.auditForeignUnassignedId}");
                Assert.Equal(HttpStatusCode.Forbidden, unassignedResp.StatusCode);

                var unitOnlyResp = await leadClient.GetAsync($"/api/v1/audits/{fixture.auditUnitOnlyId}");
                Assert.Equal(HttpStatusCode.Forbidden, unitOnlyResp.StatusCode);
            }
            finally
            {
                await CleanupStage1AAuthorizationAuditsAsync(
                    fixture.auditLeadAssignedId, fixture.auditDualAssignedId,
                    fixture.auditUnitOnlyId, fixture.auditForeignUnassignedId,
                    fixture.auditBothId, fixture.auditDualBothId);
            }
        }

        [Fact]
        public async Task QualityOfficer_ListAudits_Returns403Forbidden_UnderV1ExclusiveQualityManagerGovernance()
        {
            var fixture = await SetupStage1AAuthorizationAuditsAsync();
            try
            {
                var qoClient = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(qoClient, "qo.it");

                var response = await qoClient.GetAsync("/api/v1/audits");
                Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            }
            finally
            {
                await CleanupStage1AAuthorizationAuditsAsync(
                    fixture.auditLeadAssignedId, fixture.auditDualAssignedId,
                    fixture.auditUnitOnlyId, fixture.auditForeignUnassignedId,
                    fixture.auditBothId, fixture.auditDualBothId);
            }
        }

        [Fact]
        public async Task QualityOfficer_GetAuditById_Returns403Forbidden_UnderV1ExclusiveQualityManagerGovernance()
        {
            var fixture = await SetupStage1AAuthorizationAuditsAsync();
            try
            {
                var qoClient = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(qoClient, "qo.it");

                var ownUnitResp = await qoClient.GetAsync($"/api/v1/audits/{fixture.auditUnitOnlyId}");
                Assert.Equal(HttpStatusCode.Forbidden, ownUnitResp.StatusCode);

                var foreignResp = await leadAuditorOrForbiddenCheck(qoClient, fixture.auditLeadAssignedId);
                Assert.Equal(HttpStatusCode.Forbidden, foreignResp);

                var foreignUnassignedResp = await qoClient.GetAsync($"/api/v1/audits/{fixture.auditForeignUnassignedId}");
                Assert.Equal(HttpStatusCode.Forbidden, foreignUnassignedResp.StatusCode);
            }
            finally
            {
                await CleanupStage1AAuthorizationAuditsAsync(
                    fixture.auditLeadAssignedId, fixture.auditDualAssignedId,
                    fixture.auditUnitOnlyId, fixture.auditForeignUnassignedId,
                    fixture.auditBothId, fixture.auditDualBothId);
            }

            static async Task<HttpStatusCode> leadAuditorOrForbiddenCheck(HttpClient client, Guid id)
                => (await client.GetAsync($"/api/v1/audits/{id}")).StatusCode;
        }

        [Fact]
        public async Task DualRoleUser_ListAudits_Returns403Forbidden_UnderV1ExclusiveQualityManagerGovernance()
        {
            var fixture = await SetupStage1AAuthorizationAuditsAsync();
            try
            {
                var dualClient = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(dualClient, "auditor.dual.test");

                var response = await dualClient.GetAsync("/api/v1/audits");
                Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            }
            finally
            {
                await CleanupStage1AAuthorizationAuditsAsync(
                    fixture.auditLeadAssignedId, fixture.auditDualAssignedId,
                    fixture.auditUnitOnlyId, fixture.auditForeignUnassignedId,
                    fixture.auditBothId, fixture.auditDualBothId);
            }
        }

        [Fact]
        public async Task DualRoleUser_GetAuditById_Returns403Forbidden_UnderV1ExclusiveQualityManagerGovernance()
        {
            var fixture = await SetupStage1AAuthorizationAuditsAsync();
            try
            {
                var dualClient = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(dualClient, "auditor.dual.test");

                var assignedResp = await dualClient.GetAsync($"/api/v1/audits/{fixture.auditDualAssignedId}");
                Assert.Equal(HttpStatusCode.Forbidden, assignedResp.StatusCode);

                var unitResp = await dualClient.GetAsync($"/api/v1/audits/{fixture.auditUnitOnlyId}");
                Assert.Equal(HttpStatusCode.Forbidden, unitResp.StatusCode);

                var foreignUnassignedResp = await dualClient.GetAsync($"/api/v1/audits/{fixture.auditForeignUnassignedId}");
                Assert.Equal(HttpStatusCode.Forbidden, foreignUnassignedResp.StatusCode);

                var foreignOtherResp = await dualClient.GetAsync($"/api/v1/audits/{fixture.auditLeadAssignedId}");
                Assert.Equal(HttpStatusCode.Forbidden, foreignOtherResp.StatusCode);
            }
            finally
            {
                await CleanupStage1AAuthorizationAuditsAsync(
                    fixture.auditLeadAssignedId, fixture.auditDualAssignedId,
                    fixture.auditUnitOnlyId, fixture.auditForeignUnassignedId,
                    fixture.auditBothId, fixture.auditDualBothId);
            }
        }

        [Fact]
        public async Task DualRoleUser_QueryFilters_Return403Forbidden_NeverGrantingAccess()
        {
            var fixture = await SetupStage1AAuthorizationAuditsAsync();
            try
            {
                var dualClient = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(dualClient, "auditor.dual.test");

                var filteredResp = await dualClient.GetAsync($"/api/v1/audits?unitId={FacultyOfPharmacyUnitId}");
                Assert.Equal(HttpStatusCode.Forbidden, filteredResp.StatusCode);

                var nonMatchingResp = await dualClient.GetAsync($"/api/v1/audits?unitId={Guid.NewGuid()}");
                Assert.Equal(HttpStatusCode.Forbidden, nonMatchingResp.StatusCode);
            }
            finally
            {
                await CleanupStage1AAuthorizationAuditsAsync(
                    fixture.auditLeadAssignedId, fixture.auditDualAssignedId,
                    fixture.auditUnitOnlyId, fixture.auditForeignUnassignedId,
                    fixture.auditBothId, fixture.auditDualBothId);
            }
        }

        [Fact]
        public async Task AuditFilter_ClientSuppliedTamperingFields_CannotOverrideServerDerivedAuthorization()
        {
            var fixture = await SetupStage1AAuthorizationAuditsAsync();
            try
            {
                var dualClient = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(dualClient, "auditor.dual.test");

                var tamperingQuery = $"/api/v1/audits?enforceOwnershipScope=false&authorizedLeadAuditorUserId={Guid.NewGuid()}&authorizedUnitId={FacultyOfPharmacyUnitId}";
                var response = await dualClient.GetAsync(tamperingQuery);
                Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            }
            finally
            {
                await CleanupStage1AAuthorizationAuditsAsync(
                    fixture.auditLeadAssignedId, fixture.auditDualAssignedId,
                    fixture.auditUnitOnlyId, fixture.auditForeignUnassignedId,
                    fixture.auditBothId, fixture.auditDualBothId);
            }
        }

        [Fact]
        public async Task QualityManager_HasGlobalAccess_ToListAndDetailEndpointsAcrossAllUnitsAndAuditors()
        {
            // T-17 & T-18: Quality Manager list returns all audits; detail endpoint accessible for all audits
            var fixture = await SetupStage1AAuthorizationAuditsAsync();
            try
            {
                var qmClient = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

                // T-17: List returns all institutional audits
                var listResp = await qmClient.GetAsync("/api/v1/audits");
                Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
                var audits = await listResp.Content.ReadFromJsonAsync<List<AuditItemDto>>();
                Assert.NotNull(audits);

                Assert.Contains(audits, a => a.Id == fixture.auditLeadAssignedId);
                Assert.Contains(audits, a => a.Id == fixture.auditDualAssignedId);
                Assert.Contains(audits, a => a.Id == fixture.auditUnitOnlyId);
                Assert.Contains(audits, a => a.Id == fixture.auditForeignUnassignedId);
                Assert.Contains(audits, a => a.Id == fixture.auditBothId);
                Assert.Contains(audits, a => a.Id == fixture.auditDualBothId);

                // T-18: Detail returns 200 OK for every audit across all units
                var d1 = await qmClient.GetAsync($"/api/v1/audits/{fixture.auditLeadAssignedId}");
                var d2 = await qmClient.GetAsync($"/api/v1/audits/{fixture.auditUnitOnlyId}");
                var d3 = await qmClient.GetAsync($"/api/v1/audits/{fixture.auditForeignUnassignedId}");
                Assert.Equal(HttpStatusCode.OK, d1.StatusCode);
                Assert.Equal(HttpStatusCode.OK, d2.StatusCode);
                Assert.Equal(HttpStatusCode.OK, d3.StatusCode);
            }
            finally
            {
                await CleanupStage1AAuthorizationAuditsAsync(
                    fixture.auditLeadAssignedId, fixture.auditDualAssignedId,
                    fixture.auditUnitOnlyId, fixture.auditForeignUnassignedId,
                    fixture.auditBothId, fixture.auditDualBothId);
            }
        }

        #endregion
    }
}
