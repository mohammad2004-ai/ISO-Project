using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class AuditTransitionTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;
        private readonly HttpClient _client;

        private static readonly Guid FacultyOfItUnitId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly Guid HealthCenterUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        private static readonly Guid Iso9001StandardId = Guid.Parse("99999999-9999-9999-9999-999999999999");
        private static readonly Guid LeadAuditorUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly Guid QmUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

        public AuditTransitionTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
            _client = factory.CreateClient();
        }

        private async Task<Audit> CreateTestAuditAsync(
            string status = "Draft",
            Guid? leadAuditorId = null,
            DateTime? startDate = null,
            DateTime? endDate = null,
            Guid? unitId = null)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();

            var start = startDate ?? DateTime.UtcNow.AddDays(7);
            var end = endDate ?? DateTime.UtcNow.AddDays(14);

            var isInitialAllowed = string.Equals(status, "Draft", StringComparison.Ordinal) ||
                                   string.Equals(status, "Ready", StringComparison.Ordinal);
            var isClosingSeed = string.Equals(status, "Closed", StringComparison.Ordinal);
            var initialStatus = isInitialAllowed
                ? status
                : (leadAuditorId.HasValue ? "Ready" : "Draft");

            var audit = new Audit
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = unitId ?? HealthCenterUnitId,
                IsoStandardId = Iso9001StandardId,
                CurrentStatus = initialStatus,
                StartDate = start,
                EndDate = end,
                LeadAuditorUserId = leadAuditorId,
                CreatedAtUtc = DateTime.UtcNow
            };

            db.Audits.Add(audit);

            var initTransition = new WorkflowTransition
            {
                Id = Guid.NewGuid(),
                AuditId = audit.Id,
                FromStatus = "None",
                ToStatus = initialStatus,
                TriggeredByUserId = QmUserId,
                TransitionedAtUtc = DateTime.UtcNow,
                Reason = "إنشاء سجل التدقيق الأولي لأغراض الاختبار",
                IdempotencyKey = $"INIT_{audit.Id}"
            };

            db.WorkflowTransitions.Add(initTransition);
            await db.SaveChangesAsync();

            if (!isInitialAllowed && !isClosingSeed)
            {
                audit.CurrentStatus = status;
                db.WorkflowTransitions.Add(new WorkflowTransition
                {
                    Id = Guid.NewGuid(),
                    AuditId = audit.Id,
                    FromStatus = initialStatus,
                    ToStatus = status,
                    TriggeredByUserId = QmUserId,
                    TransitionedAtUtc = DateTime.UtcNow,
                    Reason = "تهيئة حالة التدقيق لأغراض الاختبار",
                    IdempotencyKey = $"SEED_{audit.Id}"
                });
                await db.SaveChangesAsync();
            }
            else if (isClosingSeed)
            {
                db.AuditAuthorizationGates.Add(new AuditAuthorizationGate
                {
                    Id = Guid.NewGuid(),
                    AuditId = audit.Id,
                    AuthorizationStatus = "AuthorizedByReference",
                    ProvenanceStatus = "QmAttestedWithSupportingDocument",
                    CycleLabel = "2026/2027",
                    ApplicableUnitCode = "HEALTH_CENTER",
                    ProgrammeReferenceCode = "TOP-2026-001",
                    HistoricalReferenceCode = "TOP-0365",
                    AuthorizedByUserId = QmUserId,
                    AuthorizedAtUtc = DateTime.UtcNow,
                    IssuingAuthority = "Presidency",
                    DocumentTitle = "Authorization Decree",
                    IssueDate = DateTime.UtcNow.AddDays(-1),
                    SourceDocumentId = "DOC-2026-1",
                    SourceDocumentSha256 = new string('f', 64),
                    AttestedByUserId = QmUserId,
                    AttestedAtUtc = DateTime.UtcNow,
                    AttestationStatement = "Verified by QM",
                    RevisionNumber = 1,
                    UpdatedAtUtc = DateTime.UtcNow
                });
                audit.CurrentStatus = "ReadyForClosure";
                db.WorkflowTransitions.Add(new WorkflowTransition
                {
                    Id = Guid.NewGuid(),
                    AuditId = audit.Id,
                    FromStatus = initialStatus,
                    ToStatus = "ReadyForClosure",
                    TriggeredByUserId = QmUserId,
                    TransitionedAtUtc = DateTime.UtcNow,
                    Reason = "تهيئة جاهزية الإغلاق لأغراض الاختبار",
                    IdempotencyKey = $"READY_CLOSE_{audit.Id}"
                });
                await db.SaveChangesAsync();

                audit.CurrentStatus = "Closed";
                db.WorkflowTransitions.Add(new WorkflowTransition
                {
                    Id = Guid.NewGuid(),
                    AuditId = audit.Id,
                    FromStatus = "ReadyForClosure",
                    ToStatus = "Closed",
                    TriggeredByUserId = QmUserId,
                    TransitionedAtUtc = DateTime.UtcNow,
                    Reason = "إغلاق سجل التدقيق لأغراض الاختبار",
                    IdempotencyKey = $"CLOSE_{audit.Id}"
                });
                await db.SaveChangesAsync();
            }

            return audit;
        }

        // 1. Quality Manager successfully executes T-01 (Draft -> Ready)
        [Fact]
        public async Task T01_QualityManager_SuccessfullyExecutes_Transition_Draft_To_Ready()
        {
            var audit = await CreateTestAuditAsync(status: "Draft", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var request = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "اعتماد وجاهزية التدقيق الميداني بعد تعيين المدقق الرئيس",
                IdempotencyKey = $"T01_SUCCESS_{Guid.NewGuid():N}"
            };

            var response = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var detail = await response.Content.ReadFromJsonAsync<AuditDetailDto>();
            Assert.NotNull(detail);
            Assert.Equal("Ready", detail.CurrentStatus);
            Assert.Equal(audit.Id, detail.Id);
            Assert.Equal(LeadAuditorUserId, detail.LeadAuditorUserId);

            // Verify in PostgreSQL test database directly
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var dbAudit = await db.Audits.FindAsync(audit.Id);
            Assert.NotNull(dbAudit);
            Assert.Equal("Ready", dbAudit.CurrentStatus);
            Assert.Equal(LeadAuditorUserId, dbAudit.LeadAuditorUserId);

            var transition = await db.WorkflowTransitions
                .FirstOrDefaultAsync(t => t.AuditId == audit.Id && t.ToStatus == "Ready");
            Assert.NotNull(transition);
            Assert.Equal("Draft", transition.FromStatus);
            Assert.Equal("Ready", transition.ToStatus);
            Assert.Equal(QmUserId, transition.TriggeredByUserId);
            Assert.Equal(request.Reason, transition.Reason);
            Assert.Equal(request.IdempotencyKey, transition.IdempotencyKey);
        }

        [Fact]
        public async Task Transition_OnNonPilotUnitAudit_Returns403Forbidden()
        {
            var audit = await CreateTestAuditAsync(status: "Draft", leadAuditorId: LeadAuditorUserId, unitId: Guid.Parse("11111111-1111-1111-1111-111111111111"));

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var request = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "محاولة تغيير حالة تدقيق خارج نطاق المركز الصحي التجريبي",
                IdempotencyKey = $"NON_PILOT_TRANS_{Guid.NewGuid():N}"
            };

            var response = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            var err = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal(AuditTransitionErrorCodes.ScopeViolation, err.ErrorCode);
        }

        // 2. Draft audit without Lead Auditor succeeds under QM-exclusive V1 governance
        [Fact]
        public async Task T01_DraftAudit_WithoutLeadAuditor_SucceedsAsQualityManager()
        {
            var audit = await CreateTestAuditAsync(status: "Draft", leadAuditorId: null);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var request = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "اعتماد جاهزية التدقيق بسلطة مدير الجودة بدون مدقق رئيس",
                IdempotencyKey = $"T01_NO_LEAD_{Guid.NewGuid():N}"
            };

            var response = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var detail = await response.Content.ReadFromJsonAsync<AuditDetailDto>();
            Assert.NotNull(detail);
            Assert.Equal("Ready", detail!.CurrentStatus);
            Assert.Null(detail.LeadAuditorUserId);

            // Verify status in DB updated to Ready
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var dbAudit = await db.Audits.FindAsync(audit.Id);
            Assert.NotNull(dbAudit);
            Assert.Equal("Ready", dbAudit!.CurrentStatus);
            Assert.Null(dbAudit.LeadAuditorUserId);
        }

        // 3. Invalid scheduling dates are rejected
        [Fact]
        public async Task T01_InvalidSchedulingDates_IsRejectedWith400()
        {
            // EndDate before StartDate
            var audit = await CreateTestAuditAsync(
                status: "Draft",
                leadAuditorId: LeadAuditorUserId,
                startDate: DateTime.UtcNow.AddDays(10),
                endDate: DateTime.UtcNow.AddDays(5));

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var request = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "محاولة ترقية بتواريخ غير صالحة",
                IdempotencyKey = $"T01_INVALID_DATES_{Guid.NewGuid():N}"
            };

            var response = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error);
            Assert.Equal(AuditTransitionErrorCodes.InvalidAuditScheduleDates, error.ErrorCode);

            // Verify status in DB remains Draft
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var dbAudit = await db.Audits.FindAsync(audit.Id);
            Assert.NotNull(dbAudit);
            Assert.Equal("Draft", dbAudit.CurrentStatus);
        }

        // 4. Lead Auditor and Quality Officer receive 403
        [Fact]
        public async Task T01_LeadAuditor_And_QualityOfficer_Receive403()
        {
            var audit = await CreateTestAuditAsync(status: "Draft", leadAuditorId: LeadAuditorUserId);

            var auditorClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(auditorClient, "auditor.lead");

            var qoClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qoClient, "qo.it");

            var request = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "محاولة غير مصرح بها",
                IdempotencyKey = $"T01_FORBIDDEN_{Guid.NewGuid():N}"
            };

            // Lead Auditor attempt
            var auditorResponse = await auditorClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);
            Assert.Equal(HttpStatusCode.Forbidden, auditorResponse.StatusCode);

            // Quality Officer attempt
            var qoResponse = await qoClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);
            Assert.Equal(HttpStatusCode.Forbidden, qoResponse.StatusCode);

            // Verify status in DB remains Draft
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var dbAudit = await db.Audits.FindAsync(audit.Id);
            Assert.NotNull(dbAudit);
            Assert.Equal("Draft", dbAudit.CurrentStatus);
        }

        // 5. Same key and same request returns replay
        [Fact]
        public async Task Idempotency_SameKey_SameRequest_ReturnsReplay()
        {
            var audit = await CreateTestAuditAsync(status: "Draft", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var idempotencyKey = $"REPLAY_TEST_{Guid.NewGuid():N}";
            var request = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "إجراء التدقيق الأولي للتكرار",
                IdempotencyKey = idempotencyKey
            };

            // First call
            var response1 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);
            Assert.Equal(HttpStatusCode.OK, response1.StatusCode);
            Assert.False(response1.Headers.Contains("Idempotency-Replayed"));

            // Second call with same key and identical payload
            var response2 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);
            Assert.Equal(HttpStatusCode.OK, response2.StatusCode);
            Assert.True(response2.Headers.Contains("Idempotency-Replayed"));
            Assert.Equal("true", response2.Headers.GetValues("Idempotency-Replayed").First());

            // Ensure only 1 transition record was created in PostgreSQL
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var count = await db.WorkflowTransitions
                .CountAsync(t => t.IdempotencyKey == idempotencyKey);
            Assert.Equal(1, count);
        }

        // 6. Same key with changed reason returns 409
        [Fact]
        public async Task Idempotency_SameKey_WithChangedReason_Returns409()
        {
            var audit = await CreateTestAuditAsync(status: "Draft", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var idempotencyKey = $"DIFF_REASON_{Guid.NewGuid():N}";
            var request1 = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "السبب الأول الأصلي",
                IdempotencyKey = idempotencyKey
            };

            var response1 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request1);
            Assert.Equal(HttpStatusCode.OK, response1.StatusCode);

            // Second call with changed reason
            var request2 = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "سبب مختلف تماماً لنفس المفتاح",
                IdempotencyKey = idempotencyKey
            };

            var response2 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request2);
            Assert.Equal(HttpStatusCode.Conflict, response2.StatusCode);
            var error = await response2.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error);
            Assert.Equal(AuditTransitionErrorCodes.IdempotencyKeyPayloadMismatch, error.ErrorCode);
        }

        // 7. Same key reused for another audit returns 409
        [Fact]
        public async Task Idempotency_SameKey_ReusedForAnotherAudit_Returns409()
        {
            var audit1 = await CreateTestAuditAsync(status: "Draft", leadAuditorId: LeadAuditorUserId);
            var audit2 = await CreateTestAuditAsync(status: "Draft", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var idempotencyKey = $"CROSS_AUDIT_{Guid.NewGuid():N}";
            var request1 = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "اعتماد التدقيق الأول",
                IdempotencyKey = idempotencyKey
            };

            var response1 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit1.Id}/transitions", request1);
            Assert.Equal(HttpStatusCode.OK, response1.StatusCode);

            // Reusing key for Audit 2
            var request2 = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "اعتماد التدقيق الثاني بنفس المفتاح",
                IdempotencyKey = idempotencyKey
            };

            var response2 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit2.Id}/transitions", request2);
            Assert.Equal(HttpStatusCode.Conflict, response2.StatusCode);
            var error = await response2.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error);
            Assert.Equal(AuditTransitionErrorCodes.IdempotencyKeyReusedAcrossEntities, error.ErrorCode);

            // Verify Audit 2 remains in Draft
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var dbAudit2 = await db.Audits.FindAsync(audit2.Id);
            Assert.NotNull(dbAudit2);
            Assert.Equal("Draft", dbAudit2.CurrentStatus);
        }

        // 8. Concurrent same-key requests do not create duplicate transitions
        [Fact]
        public async Task Concurrency_ConcurrentSameKeyRequests_DoNotCreateDuplicateTransitions()
        {
            var audit = await CreateTestAuditAsync(status: "Draft", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var idempotencyKey = $"CONCURRENT_SAME_{Guid.NewGuid():N}";
            var request = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "طلب تزامن متطابق",
                IdempotencyKey = idempotencyKey
            };

            // Fire 5 concurrent requests with identical payload
            var tasks = Enumerable.Range(0, 5)
                .Select(_ => qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request))
                .ToList();

            var responses = await Task.WhenAll(tasks);

            // All responses must be 200 OK (one initial, four replayed)
            foreach (var resp in responses)
            {
                Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            }

            // Exactly 1 transition record with this idempotency key in database
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var count = await db.WorkflowTransitions
                .CountAsync(t => t.IdempotencyKey == idempotencyKey);
            Assert.Equal(1, count);

            var dbAudit = await db.Audits.FindAsync(audit.Id);
            Assert.NotNull(dbAudit);
            Assert.Equal("Ready", dbAudit.CurrentStatus);
        }

        // 9. Concurrent same-key requests across different audits are handled correctly
        [Fact]
        public async Task Concurrency_ConcurrentSameKeyRequests_AcrossDifferentAudits_AreHandledCorrectly()
        {
            var auditA = await CreateTestAuditAsync(status: "Draft", leadAuditorId: LeadAuditorUserId);
            var auditB = await CreateTestAuditAsync(status: "Draft", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var sharedKey = $"RACE_DIFF_AUDITS_{Guid.NewGuid():N}";
            var requestA = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "طلب تدقيق أ",
                IdempotencyKey = sharedKey
            };
            var requestB = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "طلب تدقيق ب",
                IdempotencyKey = sharedKey
            };

            // Fire simultaneously across two different audits
            var taskA = qmClient.PostAsJsonAsync($"/api/v1/audits/{auditA.Id}/transitions", requestA);
            var taskB = qmClient.PostAsJsonAsync($"/api/v1/audits/{auditB.Id}/transitions", requestB);

            var responses = await Task.WhenAll(taskA, taskB);

            // Exactly one must succeed with 200 OK, the other must fail with 409 Conflict
            var okCount = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
            var conflictCount = responses.Count(r => r.StatusCode == HttpStatusCode.Conflict);

            Assert.Equal(1, okCount);
            Assert.Equal(1, conflictCount);

            // The conflicted response must contain IDEMPOTENCY_KEY_REUSED_ACROSS_ENTITIES
            var conflictResp = responses.First(r => r.StatusCode == HttpStatusCode.Conflict);
            var error = await conflictResp.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error);
            Assert.Equal(AuditTransitionErrorCodes.IdempotencyKeyReusedAcrossEntities, error.ErrorCode);

            // Exactly 1 transition record exists in DB
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var count = await db.WorkflowTransitions
                .CountAsync(t => t.IdempotencyKey == sharedKey);
            Assert.Equal(1, count);
        }

        // 10. Transaction failure rolls back both status and transition record
        [Fact]
        public async Task Transaction_Failure_RollsBack_BothStatusAndTransitionRecord()
        {
            // Create Draft audit with invalid date range (EndDate < StartDate)
            var audit = await CreateTestAuditAsync(
                status: "Draft",
                leadAuditorId: null,
                startDate: DateTime.UtcNow.AddDays(10),
                endDate: DateTime.UtcNow.AddDays(5));

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var failedKey = $"ROLLBACK_TEST_{Guid.NewGuid():N}";
            var request = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "محاولة ترقية فاشلة لاختبار التراجع",
                IdempotencyKey = failedKey
            };

            // Rejected because EndDate precedes StartDate
            var response = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

            // Verify in PostgreSQL test database that status remains Draft and transition was not saved
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var dbAudit = await db.Audits.FindAsync(audit.Id);
                Assert.NotNull(dbAudit);
                Assert.Equal("Draft", dbAudit.CurrentStatus);

                var transitionExists = await db.WorkflowTransitions
                    .AnyAsync(t => t.IdempotencyKey == failedKey);
                Assert.False(transitionExists);
            }

            // Retry after fixing invariant: fix audit end date in DB
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var dbAudit = await db.Audits.FindAsync(audit.Id);
                dbAudit!.EndDate = dbAudit.StartDate.AddDays(5);
                await db.SaveChangesAsync();
            }

            // Retry with the same key now that precondition is met
            var retryResponse = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);
            Assert.Equal(HttpStatusCode.OK, retryResponse.StatusCode);

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var dbAudit = await db.Audits.FindAsync(audit.Id);
                Assert.NotNull(dbAudit);
                Assert.Equal("Ready", dbAudit.CurrentStatus);

                var transitionExists = await db.WorkflowTransitions
                    .AnyAsync(t => t.IdempotencyKey == failedKey);
                Assert.True(transitionExists);
            }
        }

        // 11. Disabled V15 CAP transitions & T-05 remain rejected with documented 409 error codes;
        // un-prepared T-03/T-04/T-07 stubs without scope/evidence also remain rejected pending prerequisites.
        [Theory]
        [InlineData("EvidenceCollection", "Assessment", AuditTransitionErrorCodes.TransitionBlockedPendingModule)]
        [InlineData("Assessment", "QualityReview", AuditTransitionErrorCodes.TransitionBlockedPendingModule)]
        [InlineData("QualityReview", "Assessment", AuditTransitionErrorCodes.TransitionDisabledSemanticAmbiguity)]
        [InlineData("QualityReview", "CapPlanRequired", AuditTransitionErrorCodes.TransitionBlockedPendingModule)]
        [InlineData("CapPlanRequired", "CorrectiveActions", AuditTransitionErrorCodes.TransitionBlockedPendingModule)]
        [InlineData("CorrectiveActions", "ReadyForClosure", AuditTransitionErrorCodes.TransitionBlockedPendingModule)]
        public async Task DisabledTransitions_T03_Through_T09_AreRejectedWithDocumented409(
            string currentStatus, string targetStatus, string expectedErrorCode)
        {
            var audit = await CreateTestAuditAsync(status: currentStatus, leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var request = new TransitionAuditRequest
            {
                ToStatus = targetStatus,
                Reason = $"محاولة تنفيذ انتقال معطل {currentStatus} -> {targetStatus}",
                IdempotencyKey = $"DISABLED_TEST_{Guid.NewGuid():N}"
            };

            var response = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error);
            Assert.Equal(expectedErrorCode, error.ErrorCode);

            // Direct DB check: status must remain unchanged
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var dbAudit = await db.Audits.FindAsync(audit.Id);
            Assert.NotNull(dbAudit);
            Assert.Equal(currentStatus, dbAudit.CurrentStatus);
        }

        #region T-02 Transition Tests (Ready -> EvidenceCollection) & TECH-DEC-09

        [Fact]
        public async Task T02_QualityManager_SuccessfullyExecutes_Transition_Ready_To_EvidenceCollection()
        {
            var audit = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var request = new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "اعتماد بدء جمع الأدلة التشغيلية والمستندات الداعمة",
                IdempotencyKey = $"T02_SUCCESS_{Guid.NewGuid():N}"
            };

            var response = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var detail = await response.Content.ReadFromJsonAsync<AuditDetailDto>();
            Assert.NotNull(detail);
            Assert.Equal("EvidenceCollection", detail.CurrentStatus);
            Assert.Equal(audit.Id, detail.Id);

            // Verify in DB
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var dbAudit = await db.Audits.FindAsync(audit.Id);
            Assert.NotNull(dbAudit);
            Assert.Equal("EvidenceCollection", dbAudit.CurrentStatus);

            var transition = await db.WorkflowTransitions
                .FirstOrDefaultAsync(t => t.IdempotencyKey == request.IdempotencyKey);
            Assert.NotNull(transition);
            Assert.Equal("Ready", transition.FromStatus);
            Assert.Equal("EvidenceCollection", transition.ToStatus);
            Assert.Equal(QmUserId, transition.TriggeredByUserId);
        }

        [Fact]
        public async Task T02_LeadAuditor_And_QualityOfficer_Receive403()
        {
            var audit = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);

            var auditorClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(auditorClient, "auditor.lead");

            var qoClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qoClient, "qo.it");

            var request = new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "محاولة غير مصرح بها من غير مدير الجودة",
                IdempotencyKey = $"T02_FORBIDDEN_{Guid.NewGuid():N}"
            };

            // Lead Auditor attempt -> 403
            var auditorResponse = await auditorClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);
            Assert.Equal(HttpStatusCode.Forbidden, auditorResponse.StatusCode);

            // Quality Officer attempt -> 403
            var qoResponse = await qoClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);
            Assert.Equal(HttpStatusCode.Forbidden, qoResponse.StatusCode);

            // Verify status in DB remains Ready
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var dbAudit = await db.Audits.FindAsync(audit.Id);
            Assert.NotNull(dbAudit);
            Assert.Equal("Ready", dbAudit.CurrentStatus);
        }

        [Fact]
        public async Task T02_Anonymous_Receives401()
        {
            var audit = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);
            var anonClient = _factory.CreateClient();

            var request = new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "محاولة غير موثقة",
                IdempotencyKey = $"T02_ANON_{Guid.NewGuid():N}"
            };

            var response = await anonClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task T02_MissingLeadAuditor_SucceedsAsQualityManager()
        {
            // Audit in Ready without Lead Auditor succeeds under QM-exclusive V1 governance
            var audit = await CreateTestAuditAsync(status: "Ready", leadAuditorId: null);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var request = new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "بدء جمع الأدلة بسلطة مدير الجودة بدون مدقق رئيس",
                IdempotencyKey = $"T02_NO_LEAD_{Guid.NewGuid():N}"
            };

            var response = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var detail = await response.Content.ReadFromJsonAsync<AuditDetailDto>();
            Assert.NotNull(detail);
            Assert.Equal("EvidenceCollection", detail!.CurrentStatus);
            Assert.Null(detail.LeadAuditorUserId);
        }

        [Fact]
        public async Task T02_InvalidSourceStatus_FromDraft_Throws409()
        {
            // Audit in Draft attempting jump to EvidenceCollection
            var audit = await CreateTestAuditAsync(status: "Draft", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var request = new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "قفز غير قانوني من مسودة إلى جمع أدلة",
                IdempotencyKey = $"T02_INVALID_SRC_{Guid.NewGuid():N}"
            };

            var response = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

            var error = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error);
            Assert.Equal(AuditTransitionErrorCodes.InvalidTransitionSequence, error.ErrorCode);
        }

        [Fact]
        public async Task T02_Idempotency_SameKey_SameRequest_ReturnsReplay()
        {
            var audit = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var key = $"T02_REPLAY_{Guid.NewGuid():N}";
            var request = new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "اعتماد الانتقال وإعادة الإرسال المطابق",
                IdempotencyKey = key
            };

            // First execution
            var resp1 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);
            Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
            Assert.False(resp1.Headers.Contains("Idempotency-Replayed"));

            // Exact identical replay
            var resp2 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request);
            Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
            Assert.True(resp2.Headers.Contains("Idempotency-Replayed"));

            // Verify in DB exactly one transition record exists
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var count = await db.WorkflowTransitions.CountAsync(t => t.IdempotencyKey == key);
            Assert.Equal(1, count);
        }

        [Fact]
        public async Task T02_Idempotency_SameKey_DifferentPayload_Returns409()
        {
            var audit = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var key = $"T02_MISMATCH_{Guid.NewGuid():N}";
            var req1 = new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "السبب الأول الأصلي",
                IdempotencyKey = key
            };

            var resp1 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", req1);
            Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);

            // Re-use same key with different reason
            var req2 = new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "سبب مختلف تماماً يؤدي لتعارض البصمة",
                IdempotencyKey = key
            };

            var resp2 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", req2);
            Assert.Equal(HttpStatusCode.Conflict, resp2.StatusCode);

            var error = await resp2.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error);
            Assert.Equal(AuditTransitionErrorCodes.IdempotencyKeyPayloadMismatch, error.ErrorCode);
        }

        [Fact]
        public async Task T02_Idempotency_SameKey_DifferentAudit_Returns409()
        {
            var audit1 = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);
            var audit2 = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var sharedKey = $"T02_CROSS_AUDIT_{Guid.NewGuid():N}";
            var req1 = new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "انتقال التدقيق الأول",
                IdempotencyKey = sharedKey
            };

            var resp1 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit1.Id}/transitions", req1);
            Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);

            // Attempt using same key for audit2
            var req2 = new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "محاولة استخدام نفس المفتاح لتدقيق ثانٍ",
                IdempotencyKey = sharedKey
            };

            var resp2 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit2.Id}/transitions", req2);
            Assert.Equal(HttpStatusCode.Conflict, resp2.StatusCode);

            var error = await resp2.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error);
            Assert.Equal(AuditTransitionErrorCodes.IdempotencyKeyReusedAcrossEntities, error.ErrorCode);
        }

        [Fact]
        public async Task T02_TECH_DEC_09_HeaderBodyConflict_Returns400()
        {
            var audit = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var reqMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/audits/{audit.Id}/transitions")
            {
                Content = JsonContent.Create(new TransitionAuditRequest
                {
                    ToStatus = "EvidenceCollection",
                    Reason = "فحص التعارض بين الهيدر والبودي",
                    IdempotencyKey = $"BODY_KEY_{Guid.NewGuid():N}"
                })
            };
            reqMsg.Headers.Add("Idempotency-Key", $"HEADER_KEY_{Guid.NewGuid():N}");

            var response = await qmClient.SendAsync(reqMsg);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

            var error = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error);
            Assert.Equal(AuditTransitionErrorCodes.InvalidIdempotencyKey, error.ErrorCode);
        }

        [Fact]
        public async Task T02_TECH_DEC_09_WhitespaceBody_ValidHeaderFallback_Succeeds()
        {
            var audit = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var validHeaderKey = $"HEADER_FALLBACK_{Guid.NewGuid():N}";
            var reqMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/audits/{audit.Id}/transitions")
            {
                Content = JsonContent.Create(new TransitionAuditRequest
                {
                    ToStatus = "EvidenceCollection",
                    Reason = "فحص اعتماد الهيدر عند كون البودي مسافات بيضاء",
                    IdempotencyKey = "    "
                })
            };
            reqMsg.Headers.Add("Idempotency-Key", validHeaderKey);

            var response = await qmClient.SendAsync(reqMsg);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            // Verify in DB that the header key was used
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var transition = await db.WorkflowTransitions.FirstOrDefaultAsync(t => t.IdempotencyKey == validHeaderKey);
            Assert.NotNull(transition);
            Assert.Equal("EvidenceCollection", transition.ToStatus);
        }

        [Fact]
        public async Task T02_TECH_DEC_09_BothProvidedAndEqual_Succeeds()
        {
            var audit = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var key = $"MATCHING_KEY_{Guid.NewGuid():N}";
            var reqMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/audits/{audit.Id}/transitions")
            {
                Content = JsonContent.Create(new TransitionAuditRequest
                {
                    ToStatus = "EvidenceCollection",
                    Reason = "فحص تطابق الهيدر والبودي مع مسافات بيضاء يتم اقتطاعها",
                    IdempotencyKey = $"  {key}  "
                })
            };
            reqMsg.Headers.Add("Idempotency-Key", key);

            var response = await qmClient.SendAsync(reqMsg);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var transition = await db.WorkflowTransitions.FirstOrDefaultAsync(t => t.IdempotencyKey == key);
            Assert.NotNull(transition);
        }

        [Fact]
        public async Task T02_TECH_DEC_09_BothMissingOrWhitespace_Returns400()
        {
            var audit = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var reqMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/audits/{audit.Id}/transitions")
            {
                Content = JsonContent.Create(new TransitionAuditRequest
                {
                    ToStatus = "EvidenceCollection",
                    Reason = "بدون مفتاح",
                    IdempotencyKey = "   "
                })
            };
            reqMsg.Headers.Add("Idempotency-Key", "  ");

            var response = await qmClient.SendAsync(reqMsg);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

            var error = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error);
            Assert.Equal(AuditTransitionErrorCodes.InvalidIdempotencyKey, error.ErrorCode);
        }

        [Fact]
        public async Task T02_TECH_DEC_09_KeyExceeds100Chars_Returns400()
        {
            var audit = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var oversizedKey = new string('A', 101);
            var reqMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/audits/{audit.Id}/transitions")
            {
                Content = JsonContent.Create(new TransitionAuditRequest
                {
                    ToStatus = "EvidenceCollection",
                    Reason = "مفتاح يتجاوز 100 حرف"
                })
            };
            reqMsg.Headers.Add("Idempotency-Key", oversizedKey);

            var response = await qmClient.SendAsync(reqMsg);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

            var error = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error);
            Assert.Equal(AuditTransitionErrorCodes.InvalidIdempotencyKey, error.ErrorCode);
        }

        [Fact]
        public async Task T02_Concurrency_TwoParallelRequests_ExactlyOneSucceeds_OtherFailsWith409()
        {
            var audit = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);

            var key1 = $"CONCUR_T02_1_{Guid.NewGuid():N}";
            var key2 = $"CONCUR_T02_2_{Guid.NewGuid():N}";

            var task1 = Task.Run(async () =>
            {
                var client = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(client, "qm.dev");
                return await client.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", new TransitionAuditRequest
                {
                    ToStatus = "EvidenceCollection",
                    Reason = "طلب متوازي رقم 1",
                    IdempotencyKey = key1
                });
            });

            var task2 = Task.Run(async () =>
            {
                var client = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(client, "qm.dev");
                return await client.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", new TransitionAuditRequest
                {
                    ToStatus = "EvidenceCollection",
                    Reason = "طلب متوازي رقم 2",
                    IdempotencyKey = key2
                });
            });

            var responses = await Task.WhenAll(task1, task2);
            var statusCodes = responses.Select(r => r.StatusCode).ToList();

            // Under row-level lock serialization, exactly one must succeed with 200, one must fail with 409
            Assert.Contains(HttpStatusCode.OK, statusCodes);
            Assert.Contains(HttpStatusCode.Conflict, statusCodes);

            var conflictResp = responses.First(r => r.StatusCode == HttpStatusCode.Conflict);
            var error = await conflictResp.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error);
            Assert.Equal(AuditTransitionErrorCodes.InvalidTransitionSequence, error.ErrorCode);

            // Verify in DB that only 1 transition occurred
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var dbAudit = await db.Audits.FindAsync(audit.Id);
            Assert.NotNull(dbAudit);
            Assert.Equal("EvidenceCollection", dbAudit.CurrentStatus);
        }

        [Fact]
        public async Task T02_EvidenceUpload_GatedByStatus_BlockedBeforeT02_AllowedAfterT02()
        {
            var audit = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            // Create a test document for HealthCenterUnitId
            var docReq = new CreateEvidenceDocumentRequest
            {
                OrganizationalUnitId = HealthCenterUnitId,
                DocumentCode = $"DOC-GATE-{Guid.NewGuid():N}".Substring(0, 20),
                Title = "وثيقة فحص بوابة جمع الأدلة",
                Category = "Policies"
            };
            var createDocResp = await qmClient.PostAsJsonAsync("/api/v1/evidence/documents", docReq);
            Assert.Equal(HttpStatusCode.Created, createDocResp.StatusCode);
            var doc = await createDocResp.Content.ReadFromJsonAsync<EvidenceDocumentDto>();
            Assert.NotNull(doc);

            var pdfContent = "%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n" +
                             "2 0 obj<</Type/Pages/Count 1/Kids[3 0 R]>>endobj\n" +
                             "3 0 obj<</Type/Page/MediaBox[0 0 612 792]/Contents 4 0 R>>endobj\n" +
                             "4 0 obj<</Length 35>>stream\nBT /F1 12 Tf (Gate Check) Tj ET\nendstream\nendobj\n" +
                             "xref\n0 5\n0000000000 65535 f \n0000000009 00000 n \n0000000058 00000 n \n0000000115 00000 n \n0000000193 00000 n \n" +
                             "trailer<</Size 5/Root 1 0 R>>\nstartxref\n300\n%%EOF";
            var pdfBytes = Encoding.ASCII.GetBytes(pdfContent);

            // 1. Attempt upload BEFORE T-02 (Audit in Ready) -> 422 Unprocessable Entity (AuditNotInEvidenceCollection)
            var formBefore = new MultipartFormDataContent();
            formBefore.Add(new StringContent(audit.Id.ToString()), "AuditId");
            formBefore.Add(new StringContent(doc.Id.ToString()), "EvidenceDocumentId");
            formBefore.Add(new StringContent("محاولة قبل تفعيل T-02"), "RevisionReason");
            var fileContentBefore = new ByteArrayContent(pdfBytes);
            fileContentBefore.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            formBefore.Add(fileContentBefore, "file", "test.pdf");

            var respBefore = await qmClient.PostAsync("/api/v1/evidence/upload", formBefore);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, respBefore.StatusCode);
            var errBefore = await respBefore.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(errBefore);
            Assert.Equal(EvidenceErrorCodes.AuditNotInEvidenceCollection, errBefore.ErrorCode);

            // 2. Quality Manager executes T-02
            var transResp = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "اعتماد بدء جمع الأدلة لفتح بوابة الرفع",
                IdempotencyKey = $"T02_GATE_{Guid.NewGuid():N}"
            });
            Assert.Equal(HttpStatusCode.OK, transResp.StatusCode);

            // 3. Attempt upload AFTER T-02 -> 200 OK!
            var formAfter = new MultipartFormDataContent();
            formAfter.Add(new StringContent(audit.Id.ToString()), "AuditId");
            formAfter.Add(new StringContent(doc.Id.ToString()), "EvidenceDocumentId");
            formAfter.Add(new StringContent("محاولة ناجحة بعد تفعيل T-02"), "RevisionReason");
            var fileContentAfter = new ByteArrayContent(pdfBytes);
            fileContentAfter.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            formAfter.Add(fileContentAfter, "file", "test.pdf");

            var respAfter = await qmClient.PostAsync("/api/v1/evidence/upload", formAfter);
            Assert.Equal(HttpStatusCode.OK, respAfter.StatusCode);
            var version = await respAfter.Content.ReadFromJsonAsync<EvidenceVersionDto>();
            Assert.NotNull(version);
            Assert.Equal(audit.Id, version.AuditId);
            Assert.Equal(1, version.VersionNumber);
        }

        #endregion

        // 12. Unknown or unsupported target statuses are rejected safely
        [Fact]
        public async Task UnknownOrUnsupportedTargetStatuses_AreRejectedSafely()
        {
            var audit = await CreateTestAuditAsync(status: "Draft", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            // Test 1: Completely non-existent status name
            var request1 = new TransitionAuditRequest
            {
                ToStatus = "ArbitraryNonExistentStatus",
                Reason = "محاولة إرسال حالة مجهولة",
                IdempotencyKey = $"UNKNOWN_STATUS_{Guid.NewGuid():N}"
            };

            var response1 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request1);
            Assert.Equal(HttpStatusCode.BadRequest, response1.StatusCode);
            var error1 = await response1.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error1);
            Assert.Equal(AuditTransitionErrorCodes.UnsupportedTargetStatus, error1.ErrorCode);

            // Test 2: Closed audit attempting any transition
            var closedAudit = await CreateTestAuditAsync(status: "Closed", leadAuditorId: LeadAuditorUserId);
            var request2 = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "محاولة فتح تدقيق مغلق",
                IdempotencyKey = $"CLOSED_AUDIT_{Guid.NewGuid():N}"
            };

            var response2 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{closedAudit.Id}/transitions", request2);
            Assert.Equal(HttpStatusCode.Conflict, response2.StatusCode);
            var error2 = await response2.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error2);
            Assert.Equal(AuditTransitionErrorCodes.AuditAlreadyClosed, error2.ErrorCode);

            // Test 3: Missing idempotency key
            var request3 = new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "بدون مفتاح أصالة",
                IdempotencyKey = ""
            };

            var response3 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request3);
            Assert.Equal(HttpStatusCode.BadRequest, response3.StatusCode);
            var error3 = await response3.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error3);
            Assert.Equal(AuditTransitionErrorCodes.InvalidIdempotencyKey, error3.ErrorCode);

            // Test 4: Illegal sequence (e.g. Draft -> Closed)
            var request4 = new TransitionAuditRequest
            {
                ToStatus = "Closed",
                Reason = "قفز غير مسموح به من Draft إلى Closed",
                IdempotencyKey = $"ILLEGAL_SEQ_{Guid.NewGuid():N}"
            };

            var response4 = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", request4);
            Assert.Equal(HttpStatusCode.Conflict, response4.StatusCode);
            var error4 = await response4.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(error4);
            Assert.Equal(AuditTransitionErrorCodes.InvalidTransitionSequence, error4.ErrorCode);
        }

        // V1-PG-02 Regression Test: EnsureFrozenScopeSnapshotAsync must execute cleanly on PostgreSQL (no StringComparer.Ordinal EF Core translation 500)
        [Fact]
        public async Task V1_Pg02_ScopeRatify_ExecutesAgainstPostgresWithoutOrdinalTranslationError()
        {
            var audit = await CreateTestAuditAsync(status: "Ready", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var response = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/scope/ratify", new RatifyAuditScopeRequest
            {
                RatificationNotes = "V1-PG-02 regression check"
            });

            Assert.NotEqual(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.True(
                response.StatusCode == HttpStatusCode.OK || response.StatusCode == HttpStatusCode.BadRequest,
                $"Expected 200 or 400 from /scope/ratify, got {response.StatusCode}");

            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                var error = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
                Assert.NotNull(error);
                Assert.Contains(error.ErrorCode, new[]
                {
                    AuditTransitionErrorCodes.CatalogNotRatified,
                    AuditTransitionErrorCodes.CatalogEmptyOrMissing,
                    AuditTransitionErrorCodes.MissingRequirementClassification
                });
            }
        }

        [Fact]
        public async Task V1_Pg02_ScopeRatify_RatifiedSyntheticCatalogWithMultipleRequirements_MaterializesOrdinalSortedSnapshotOnPostgres()
        {
            var suffix = Guid.NewGuid().ToString("N")[..12];
            var stdId = Guid.NewGuid();
            var clauseId = Guid.NewGuid();
            var reqLowerA = Guid.NewGuid();
            var reqUpperB = Guid.NewGuid();
            var reqUpperA = Guid.NewGuid();
            var auditId = Guid.NewGuid();

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.IsoStandards.Add(new IsoStandard
                {
                    Id = stdId,
                    Code = $"SYNTH_PG02_{suffix}",
                    TitleAr = "معيار اختباري لترتيب اللقطة المرجعية",
                    TitleEn = "Synthetic PG02 Ordinal Sort Standard",
                    VersionYear = 2026,
                    IsActive = true
                });
                db.IsoClauses.Add(new IsoClause
                {
                    Id = clauseId,
                    IsoStandardId = stdId,
                    ClauseNumber = "4.1",
                    TitleAr = "بند اختباري",
                    TitleEn = "Synthetic Test Clause"
                });
                // Deliberately insert out-of-order and mixed-case codes so PostgreSQL cannot accidentally satisfy Ordinal order
                db.IsoRequirements.AddRange(
                    new IsoRequirement
                    {
                        Id = reqLowerA,
                        IsoClauseId = clauseId,
                        RequirementCode = "REQ-a-02",
                        DescriptionAr = "متطلب اختباري أول (a)",
                        DescriptionEn = "Synthetic req lowercase a",
                        IsMandatory = true
                    },
                    new IsoRequirement
                    {
                        Id = reqUpperB,
                        IsoClauseId = clauseId,
                        RequirementCode = "REQ-B-10",
                        DescriptionAr = "متطلب اختباري ثان (B)",
                        DescriptionEn = "Synthetic req uppercase B",
                        IsMandatory = false
                    },
                    new IsoRequirement
                    {
                        Id = reqUpperA,
                        IsoClauseId = clauseId,
                        RequirementCode = "REQ-A-01",
                        DescriptionAr = "متطلب اختباري ثالث (A)",
                        DescriptionEn = "Synthetic req uppercase A",
                        IsMandatory = true
                    });

                db.Audits.Add(new Audit
                {
                    Id = auditId,
                    OrganizationalUnitId = HealthCenterUnitId,
                    IsoStandardId = stdId,
                    CurrentStatus = "Ready",
                    StartDate = DateTime.UtcNow.AddDays(5),
                    EndDate = DateTime.UtcNow.AddDays(12),
                    LeadAuditorUserId = LeadAuditorUserId,
                    CreatedAtUtc = DateTime.UtcNow
                });
                db.WorkflowTransitions.Add(new WorkflowTransition
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    FromStatus = "None",
                    ToStatus = "Ready",
                    TriggeredByUserId = QmUserId,
                    TransitionedAtUtc = DateTime.UtcNow,
                    Reason = "Synthetic PG02 ordinal sorting verification audit",
                    IdempotencyKey = $"INIT_PG02_{auditId:N}"
                });
                await db.SaveChangesAsync();
            }

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var stdRatifyResponse = await qmClient.PostAsJsonAsync(
                $"/api/v1/standards/{stdId}/ratify",
                new RatifyStandardCatalogRequest { RatificationDecreeRef = $"DEC-SYNTH-PG02-{suffix}" });
            Assert.Equal(HttpStatusCode.OK, stdRatifyResponse.StatusCode);

            var classifyResponse = await qmClient.PutAsJsonAsync(
                $"/api/v1/audits/{auditId}/scope/classifications",
                new UpsertAuditScopeRequest
                {
                    Classifications = new List<ScopeClassificationEntryRequest>
                    {
                        new() { IsoRequirementId = reqLowerA, ApplicabilityStatus = "Applicable" },
                        new()
                        {
                            IsoRequirementId = reqUpperB,
                            ApplicabilityStatus = "NotApplicable",
                            NonApplicabilityJustification = "Excluded solely inside synthetic PG02 ordinal fixture."
                        },
                        new() { IsoRequirementId = reqUpperA, ApplicabilityStatus = "Applicable" }
                    }
                });
            Assert.Equal(HttpStatusCode.OK, classifyResponse.StatusCode);

            var ratifyScopeResponse = await qmClient.PostAsJsonAsync(
                $"/api/v1/audits/{auditId}/scope/ratify",
                new RatifyAuditScopeRequest { RatificationNotes = "Synthetic PG02 ordinal snapshot verification" });
            Assert.Equal(HttpStatusCode.OK, ratifyScopeResponse.StatusCode);

            var snapshot = await ratifyScopeResponse.Content.ReadFromJsonAsync<AuditScopeSnapshotDto>();
            Assert.NotNull(snapshot);
            Assert.Equal(3, snapshot.TotalRequirementsCount);
            Assert.Equal(2, snapshot.ApplicableCount);
            Assert.Equal(1, snapshot.NotApplicableCount);

            using var doc = JsonDocument.Parse(snapshot.SnapshotPayloadJson);
            var actualCodes = doc.RootElement
                .EnumerateArray()
                .Select(el => el.GetProperty("requirementCode").GetString())
                .ToList();

            // StringComparer.Ordinal places ASCII 'A' (65) < 'B' (66) < 'a' (97)
            Assert.Equal(new[] { "REQ-A-01", "REQ-B-10", "REQ-a-02" }, actualCodes);
        }

        // V1 T-07 Transition Test: QualityReview -> ReadyForClosure is enabled when quality review prerequisites are met
        [Fact]
        public async Task T07_QualityManager_Transitions_QualityReview_To_ReadyForClosure_WhenPrerequisitesMet()
        {
            var audit = await CreateTestAuditAsync(status: "QualityReview", leadAuditorId: LeadAuditorUserId);

            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var response = await qmClient.PostAsJsonAsync($"/api/v1/audits/{audit.Id}/transitions", new TransitionAuditRequest
            {
                ToStatus = "ReadyForClosure",
                Reason = "استكمال مراجعة الجودة والانتقال للجاهزية للإغلاق",
                IdempotencyKey = $"T07_SUCCESS_{Guid.NewGuid():N}"
            });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var detail = await response.Content.ReadFromJsonAsync<AuditDetailDto>();
            Assert.NotNull(detail);
            Assert.Equal("ReadyForClosure", detail.CurrentStatus);
        }
    }
}

