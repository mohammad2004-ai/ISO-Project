using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class QualityOfficerTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;
        private readonly HttpClient _client;
        private static readonly Guid FacultyOfItUnitId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly Guid LeadAuditorUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

        public QualityOfficerTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
            _client = factory.CreateClient();
        }

        [Fact]
        public async Task GetOfficers_WithoutToken_Returns401Unauthorized()
        {
            var response = await _client.GetAsync("/api/v1/quality-officers");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task GetOfficers_WithAuthenticatedToken_ReturnsOverviewWithUnits()
        {
            // Arrange
            var authClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(authClient, "qm.dev");

            // Act
            var response = await authClient.GetAsync("/api/v1/quality-officers");

            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var officers = await response.Content.ReadFromJsonAsync<List<QualityOfficerItemDto>>();
            Assert.NotNull(officers);
            Assert.True(officers.Count >= 6);

            var itUnit = officers.Find(o => o.OrganizationalUnitId == FacultyOfItUnitId);
            Assert.NotNull(itUnit);
            Assert.Equal("Active", itUnit.AppointmentStatus);
            Assert.False(string.IsNullOrEmpty(itUnit.OfficerFullNameAr));
        }

        [Fact]
        public async Task GetCandidates_WithoutToken_Returns401Unauthorized()
        {
            var response = await _client.GetAsync($"/api/v1/quality-officers/candidates?unitId={FacultyOfItUnitId}");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task GetCandidates_AsQualityOfficer_Returns403Forbidden()
        {
            // Quality Officer should NOT be able to view candidate personnel data
            var qoClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qoClient, "qo.it");

            var response = await qoClient.GetAsync($"/api/v1/quality-officers/candidates?unitId={FacultyOfItUnitId}");
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        [Fact]
        public async Task GetCandidates_AsQualityManager_Returns200OK()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var missingUnitResponse = await qmClient.GetAsync("/api/v1/quality-officers/candidates");
            Assert.Equal(HttpStatusCode.BadRequest, missingUnitResponse.StatusCode);

            var response = await qmClient.GetAsync($"/api/v1/quality-officers/candidates?unitId={FacultyOfItUnitId}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var candidates = await response.Content.ReadFromJsonAsync<List<CandidateUserDto>>();
            Assert.NotNull(candidates);
            Assert.NotEmpty(candidates);
        }

        [Fact]
        public async Task AppointOfficer_WithoutToken_Returns401Unauthorized()
        {
            var request = new AppointOfficerRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                NewOfficerUserId = LeadAuditorUserId,
                Reason = "محاولة تعيين بدون مصادقة"
            };

            var response = await _client.PostAsJsonAsync("/api/v1/quality-officers/appoint", request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task AppointOfficer_AsQualityOfficer_Returns403Forbidden()
        {
            // Quality Officer does NOT have appointment authority
            var qoClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qoClient, "qo.it");

            var request = new AppointOfficerRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                NewOfficerUserId = LeadAuditorUserId,
                Reason = "محاولة تعيين غير مصرح بها من قبل مسؤول الجودة"
            };

            var response = await qoClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", request);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        [Fact]
        public async Task AppointOfficer_AsQualityManager_SucceedsAndMaintainsHistory()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            // Ensure IT unit has an active officer prior to replacement test
            await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                NewOfficerUserId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
                Reason = "تجهيز التكليف السابق للاختبار"
            });

            var request = new AppointOfficerRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                NewOfficerUserId = LeadAuditorUserId,
                Reason = "تكليف رسمي جديد بموجب قرار مجلس العمداء ونقل المهام",
                TaskHandovers = new List<TaskHandoverItemDto>
                {
                    new()
                    {
                        TaskId = "TASK-IT-001",
                        TaskDescription = "استكمال مراجعة وثائق توصيف المواد الدراسية",
                        Disposition = "Reassign",
                        Notes = "تحويل المتابعة للمسؤول الجديد"
                    },
                    new()
                    {
                        TaskId = "TASK-IT-002",
                        TaskDescription = "تقرير التدقيق الداخلي للدورة السابقة",
                        Disposition = "Archive",
                        Notes = "حفظ في الأرشيف المعتمد"
                    }
                }
            };

            // Act
            var response = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", request);

            // Assert: 201 Created or 200 OK
            Assert.True(response.StatusCode == HttpStatusCode.OK || response.StatusCode == HttpStatusCode.Created);
            var result = await response.Content.ReadFromJsonAsync<AppointmentHistoryDto>();
            Assert.NotNull(result);
            Assert.Equal("Active", result.AppointmentStatus);
            Assert.Equal(FacultyOfItUnitId, result.OrganizationalUnitId);
            Assert.NotNull(result.PreviousOfficerNameAr);
            Assert.NotNull(result.TaskHandoverSummary);
            Assert.Equal(2, result.TaskHandoverSummary.Count);

            // Verify historical lineage from DB via history endpoint
            var historyResponse = await qmClient.GetAsync($"/api/v1/quality-officers/history/{FacultyOfItUnitId}");
            Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
            var history = await historyResponse.Content.ReadFromJsonAsync<List<AppointmentHistoryDto>>();
            Assert.NotNull(history);
            Assert.True(history.Count >= 2, "History should retain previous superceded appointment and new active appointment");
            
            Assert.Equal("Active", history[0].AppointmentStatus);
            Assert.Equal("Superceded", history[1].AppointmentStatus);
            Assert.NotNull(history[1].EffectiveToUtc);
        }

        [Fact]
        public async Task RemoveOfficer_AsQualityManager_Succeeds_UpdatesStatusToTerminated_AndPreservesLineageAndHandovers()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            try
            {
                // Appoint an officer with initial Reason and TaskHandovers
                var initialHandovers = new List<TaskHandoverItemDto>
                {
                    new TaskHandoverItemDto
                    {
                        TaskId = "TASK-IT-001",
                        TaskDescription = "مراجعة إجراءات النسخ الاحتياطي لخوادم الكلية",
                        Disposition = "Reassign",
                        Notes = "مهمة حرجة قيد المتابعة"
                    }
                };

                await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    NewOfficerUserId = LeadAuditorUserId,
                    Reason = "تكليف مبدئي لفحص مسار الإزالة وحفظ المهام",
                    TaskHandovers = initialHandovers
                });

                var removalReason = "إنهاء التكليف بموجب الهيكلة الإدارية الجديدة للقسم";
                var removeRequest = new RemoveOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    Reason = removalReason
                };

                // Act: Execute removal
                var removeResponse = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", removeRequest);

                // Assert
                Assert.Equal(HttpStatusCode.OK, removeResponse.StatusCode);
                var result = await removeResponse.Content.ReadFromJsonAsync<AppointmentHistoryDto>();
                Assert.NotNull(result);
                Assert.Equal("Terminated", result.AppointmentStatus);
                Assert.Equal(FacultyOfItUnitId, result.OrganizationalUnitId);
                Assert.NotNull(result.EffectiveToUtc);
                Assert.Equal(removalReason, result.TerminationReason);
                Assert.Equal("تكليف مبدئي لفحص مسار الإزالة وحفظ المهام", result.Reason); // Original reason preserved!
                
                // Assert TaskHandoverSummary preserved
                Assert.NotNull(result.TaskHandoverSummary);
                Assert.Single(result.TaskHandoverSummary);
                Assert.Equal("TASK-IT-001", result.TaskHandoverSummary[0].TaskId);

                // 1. Verify Unit Overview shows Unassigned
                var overviewRes = await qmClient.GetAsync("/api/v1/quality-officers");
                Assert.Equal(HttpStatusCode.OK, overviewRes.StatusCode);
                var officers = await overviewRes.Content.ReadFromJsonAsync<List<QualityOfficerItemDto>>();
                Assert.NotNull(officers);
                var itUnit = officers.Find(o => o.OrganizationalUnitId == FacultyOfItUnitId);
                Assert.NotNull(itUnit);
                Assert.Equal("Unassigned", itUnit.AppointmentStatus);
                Assert.Equal(Guid.Empty, itUnit.OfficerUserId);

                // 2. Verify Historical Lineage from DB retains Terminated appointment
                var historyRes = await qmClient.GetAsync($"/api/v1/quality-officers/history/{FacultyOfItUnitId}");
                Assert.Equal(HttpStatusCode.OK, historyRes.StatusCode);
                var history = await historyRes.Content.ReadFromJsonAsync<List<AppointmentHistoryDto>>();
                Assert.NotNull(history);
                var latestHistory = history[0];
                Assert.Equal("Terminated", latestHistory.AppointmentStatus);
                Assert.Equal(removalReason, latestHistory.TerminationReason);
                Assert.NotNull(latestHistory.EffectiveToUtc);
                Assert.Equal("تكليف مبدئي لفحص مسار الإزالة وحفظ المهام", latestHistory.Reason);
                Assert.NotNull(latestHistory.TaskHandoverSummary);
                Assert.Single(latestHistory.TaskHandoverSummary);
                Assert.Equal("TASK-IT-001", latestHistory.TaskHandoverSummary[0].TaskId);

                // 3. Verify that user still exists and retains other roles (LeadAuditorUserId still has ROLE_LEAD_AUDITOR)
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ZU.IsoSystem.Api.Data.IsoDbContext>();
                var userRoles = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                    System.Linq.Queryable.Where(db.UserRoleAssignments, r => r.UserId == LeadAuditorUserId));
                
                // ROLE_LEAD_AUDITOR must still exist and remain active!
                Assert.Contains(userRoles, r => r.RoleName == "ROLE_LEAD_AUDITOR" && r.RevokedAtUtc == null);
                // ROLE_QUALITY_OFFICER for FacultyOfItUnitId must be soft-revoked (preserved in history, not active)!
                Assert.DoesNotContain(userRoles, r => r.RoleName == "ROLE_QUALITY_OFFICER" && r.OrganizationalUnitId == FacultyOfItUnitId && r.RevokedAtUtc == null);
                Assert.Contains(userRoles, r => r.RoleName == "ROLE_QUALITY_OFFICER" && r.OrganizationalUnitId == FacultyOfItUnitId && r.RevokedAtUtc != null);
            }
            finally
            {
                await RestoreItOfficerAsync(qmClient);
            }
        }

        [Fact]
        public async Task RemoveOfficer_PreservesOfficerRolesAndAppointmentsInOtherUnits()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var nursingUnitId = Guid.Parse("44444444-4444-4444-4444-444444444444");

            try
            {
                // Assign a secondary scoped role for LeadAuditor in Nursing Unit
                using (var setupScope = _factory.Services.CreateScope())
                {
                    var db = setupScope.ServiceProvider.GetRequiredService<ZU.IsoSystem.Api.Data.IsoDbContext>();
                    var existingNursingRole = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                        System.Linq.Queryable.Where(db.UserRoleAssignments, r => r.UserId == LeadAuditorUserId && r.OrganizationalUnitId == nursingUnitId));
                    
                    if (existingNursingRole == null)
                    {
                        db.UserRoleAssignments.Add(new ZU.IsoSystem.Api.Models.Entities.UserRoleAssignment
                        {
                            UserId = LeadAuditorUserId,
                            RoleName = "ROLE_QUALITY_OFFICER",
                            OrganizationalUnitId = nursingUnitId,
                            AssignedByUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                            AssignedAtUtc = DateTime.UtcNow
                        });
                        await db.SaveChangesAsync();
                    }
                }

                // Appoint officer to IT Unit
                await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    NewOfficerUserId = LeadAuditorUserId,
                    Reason = "تكليف كلية IT لاختبار استقلال الوحدات"
                });

                // Remove officer from IT Unit
                var removeResponse = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    Reason = "إنهاء تكليف IT فقط دون المساس بتمريض"
                });
                Assert.Equal(HttpStatusCode.OK, removeResponse.StatusCode);

                // Verify Nursing unit role remains completely intact
                using (var verifyScope = _factory.Services.CreateScope())
                {
                    var db = verifyScope.ServiceProvider.GetRequiredService<ZU.IsoSystem.Api.Data.IsoDbContext>();
                    var roles = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                        System.Linq.Queryable.Where(db.UserRoleAssignments, r => r.UserId == LeadAuditorUserId));

                    Assert.Contains(roles, r => r.RoleName == "ROLE_QUALITY_OFFICER" && r.OrganizationalUnitId == nursingUnitId && r.RevokedAtUtc == null);
                    Assert.DoesNotContain(roles, r => r.RoleName == "ROLE_QUALITY_OFFICER" && r.OrganizationalUnitId == FacultyOfItUnitId && r.RevokedAtUtc == null);
                    Assert.Contains(roles, r => r.RoleName == "ROLE_QUALITY_OFFICER" && r.OrganizationalUnitId == FacultyOfItUnitId && r.RevokedAtUtc != null);
                }
            }
            finally
            {
                // Clean up nursing role
                using (var cleanupScope = _factory.Services.CreateScope())
                {
                    var db = cleanupScope.ServiceProvider.GetRequiredService<ZU.IsoSystem.Api.Data.IsoDbContext>();
                    var nursingRole = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                        System.Linq.Queryable.Where(db.UserRoleAssignments, r => r.UserId == LeadAuditorUserId && r.OrganizationalUnitId == nursingUnitId));
                    if (nursingRole != null)
                    {
                        db.UserRoleAssignments.Remove(nursingRole);
                        await db.SaveChangesAsync();
                    }
                }

                await RestoreItOfficerAsync(qmClient);
            }
        }

        [Fact]
        public async Task RemoveOfficer_WhenAlreadyUnassigned_Returns409Conflict()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            try
            {
                // Appoint and then remove to ensure unit is unassigned
                await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    NewOfficerUserId = LeadAuditorUserId,
                    Reason = "تكليف مؤقت"
                });

                var removeRequest = new RemoveOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    Reason = "إنهاء أول"
                };

                var firstRemove = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", removeRequest);
                Assert.Equal(HttpStatusCode.OK, firstRemove.StatusCode);

                // Second removal on the now Unassigned unit must return 409 Conflict
                var secondRemove = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", removeRequest);
                Assert.Equal(HttpStatusCode.Conflict, secondRemove.StatusCode);
                var err = await secondRemove.Content.ReadFromJsonAsync<ErrorResponseDto>();
                Assert.NotNull(err);
                Assert.Equal("OFFICER_ALREADY_REMOVED_OR_UNASSIGNED", err.ErrorCode);
            }
            finally
            {
                await RestoreItOfficerAsync(qmClient);
            }
        }

        [Fact]
        public async Task RemoveOfficer_ConcurrentRequests_OneSucceedsAndOneReturns409()
        {
            var qmClient1 = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient1, "qm.dev");
            var qmClient2 = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient2, "qm.dev");

            try
            {
                // Appoint officer
                await qmClient1.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    NewOfficerUserId = LeadAuditorUserId,
                    Reason = "تكليف لاختبار التزامن"
                });

                var removeReq = new RemoveOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    Reason = "إنهاء متزامن للتكليف"
                };

                // Execute two concurrent removal requests in parallel
                var task1 = qmClient1.PostAsJsonAsync("/api/v1/quality-officers/remove", removeReq);
                var task2 = qmClient2.PostAsJsonAsync("/api/v1/quality-officers/remove", removeReq);

                var responses = await Task.WhenAll(task1, task2);
                var statusCodes = responses.Select(r => r.StatusCode).ToList();

                // Exactly one must succeed (200 OK) and the concurrent one must fail with Conflict (409)
                Assert.Contains(HttpStatusCode.OK, statusCodes);
                Assert.Contains(HttpStatusCode.Conflict, statusCodes);
            }
            finally
            {
                await RestoreItOfficerAsync(qmClient1);
            }
        }

        [Fact]
        public async Task RemoveOfficer_AsNonQualityManager_Returns403Forbidden()
        {
            var auditorClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(auditorClient, "auditor.lead");

            var removeRequest = new RemoveOfficerRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                Reason = "محاولة غير مصرح بها لإنهاء التكليف"
            };

            var response = await auditorClient.PostAsJsonAsync("/api/v1/quality-officers/remove", removeRequest);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        [Fact]
        public async Task RemoveOfficer_WithShortOrWhitespaceReason_Returns400BadRequest()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            // 1. Short reason (< 5 characters)
            var shortRequest = new RemoveOfficerRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                Reason = "قصير"
            };
            var shortResponse = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", shortRequest);
            Assert.Equal(HttpStatusCode.BadRequest, shortResponse.StatusCode);

            // 2. Whitespace-only reason (5 spaces)
            var whitespaceRequest = new RemoveOfficerRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                Reason = "     "
            };
            var whitespaceResponse = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", whitespaceRequest);
            Assert.Equal(HttpStatusCode.BadRequest, whitespaceResponse.StatusCode);
        }

        [Fact]
        public async Task RemoveOfficer_WhenFailureOccursAfterModifyingData_ExecutesFullRollback_PreservingActiveStatusAndRoles()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var qmUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

            try
            {
                // 1. Arrange: Ensure an active appointment and associated ROLE_QUALITY_OFFICER exists
                var appointResponse = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    NewOfficerUserId = LeadAuditorUserId,
                    Reason = "تكليف مبدئي لاختبار التراجع الفعلي بعد التعديل"
                });
                Assert.Equal(HttpStatusCode.Created, appointResponse.StatusCode);

                // Verify active baseline state in DB before attempting removal
                using (var baselineScope = _factory.Services.CreateScope())
                {
                    var db = baselineScope.ServiceProvider.GetRequiredService<ZU.IsoSystem.Api.Data.IsoDbContext>();
                    var baselineAppt = await db.QualityOfficerAppointments
                        .FirstOrDefaultAsync(q => q.OrganizationalUnitId == FacultyOfItUnitId && q.AppointmentStatus == "Active");
                    Assert.NotNull(baselineAppt);
                    Assert.Equal("Active", baselineAppt.AppointmentStatus);
                    Assert.Null(baselineAppt.EffectiveToUtc);
                    Assert.Null(baselineAppt.TerminationReason);

                    var hasRole = await db.UserRoleAssignments
                        .AnyAsync(r => r.UserId == LeadAuditorUserId
                            && r.RoleName == "ROLE_QUALITY_OFFICER"
                            && r.OrganizationalUnitId == FacultyOfItUnitId
                            && r.RevokedAtUtc == null);
                    Assert.True(hasRole);
                }

                var removeRequest = new RemoveOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    Reason = "سبب إزالة تجريبي يجب أن يتراجع عنه النظام بالكامل"
                };

                // 2. Act: Execute RemoveOfficerAsync using JsonIsoDbContext instrumented to fail on persist before commit
                using (var failScope = _factory.Services.CreateScope())
                {
                    var failingDb = Assert.IsType<ZU.IsoSystem.Api.Infrastructure.JsonStorage.JsonIsoDbContext>(
                        failScope.ServiceProvider.GetRequiredService<ZU.IsoSystem.Api.Data.IsoDbContext>());
                    failingDb.OnBeforePersistAsync = _ =>
                        throw new InvalidOperationException("SIMULATED_FAILURE_AFTER_MODIFICATION_BEFORE_COMMIT");

                    try
                    {
                        var service = new ZU.IsoSystem.Api.Services.QualityOfficerService(failingDb);
                        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => service.RemoveOfficerAsync(removeRequest, qmUserId));
                        Assert.Equal("SIMULATED_FAILURE_AFTER_MODIFICATION_BEFORE_COMMIT", ex.Message);
                    }
                    finally
                    {
                        failingDb.OnBeforePersistAsync = null;
                    }
                }

                // 3. Assert: Verify complete rollback in PostgreSQL using a fresh, completely separate DbContext scope
                using (var verifyScope = _factory.Services.CreateScope())
                {
                    var db = verifyScope.ServiceProvider.GetRequiredService<ZU.IsoSystem.Api.Data.IsoDbContext>();

                    // Appointment must remain completely Active with EffectiveToUtc=NULL and TerminationReason=NULL
                    var apptAfterRollback = await db.QualityOfficerAppointments
                        .FirstOrDefaultAsync(q => q.OrganizationalUnitId == FacultyOfItUnitId && q.AppointmentStatus == "Active");
                    Assert.NotNull(apptAfterRollback);
                    Assert.Equal("Active", apptAfterRollback.AppointmentStatus);
                    Assert.Null(apptAfterRollback.EffectiveToUtc);
                    Assert.Null(apptAfterRollback.TerminationReason);
                    Assert.Equal("تكليف مبدئي لاختبار التراجع الفعلي بعد التعديل", apptAfterRollback.Reason);

                    // ROLE_QUALITY_OFFICER for FacultyOfItUnitId must STILL be active (not revoked)
                    var qoRole = await db.UserRoleAssignments
                        .FirstOrDefaultAsync(r => r.UserId == LeadAuditorUserId
                            && r.RoleName == "ROLE_QUALITY_OFFICER"
                            && r.OrganizationalUnitId == FacultyOfItUnitId
                            && r.RevokedAtUtc == null);
                    Assert.NotNull(qoRole);

                    // Other roles (e.g. ROLE_LEAD_AUDITOR) must be completely untouched
                    var otherRole = await db.UserRoleAssignments
                        .FirstOrDefaultAsync(r => r.UserId == LeadAuditorUserId && r.RoleName == "ROLE_LEAD_AUDITOR");
                    Assert.NotNull(otherRole);
                }
            }
            finally
            {
                // 4. Cleanup: restore standard IT officer state so no test residue remains
                await RestoreItOfficerAsync(qmClient);
            }
        }

        [Fact]
        public async Task RemoveOfficer_DeniesSubsequentUnitScopedAccess_ForRemovedOfficerSession()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            try
            {
                // 1. Appoint qo.it (who only has QO role on FacultyOfItUnitId)
                var qoItId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
                await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    NewOfficerUserId = qoItId,
                    Reason = "تكليف لفحص الجلسة المفتوحة"
                });

                // 2. Open session for qo.it before removal
                var qoClient = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(qoClient, "qo.it");

                // Access to unit history should be allowed while active
                var accessBefore = await qoClient.GetAsync($"/api/v1/quality-officers/history/{FacultyOfItUnitId}");
                Assert.Equal(HttpStatusCode.OK, accessBefore.StatusCode);

                // 3. QM executes removal
                var removeResponse = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    Reason = "إنهاء تكليف مسؤول الجودة واختبار سقوط الصلاحية"
                });
                Assert.Equal(HttpStatusCode.OK, removeResponse.StatusCode);

                // 4. Officer attempting to access unit history with existing session token must now be Forbidden!
                var accessAfter = await qoClient.GetAsync($"/api/v1/quality-officers/history/{FacultyOfItUnitId}");
                Assert.Equal(HttpStatusCode.Forbidden, accessAfter.StatusCode);
            }
            finally
            {
                await RestoreItOfficerAsync(qmClient);
            }
        }

        [Fact]
        public async Task RemoveOfficer_NewLoginAfterRemoval_OmitsQualityOfficerRole_WithoutDeactivatingUser()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            try
            {
                // 1. Appoint LeadAuditor as Quality Officer on IT Unit
                await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    NewOfficerUserId = LeadAuditorUserId,
                    Reason = "تكليف مؤقت لفحص تسجيل الدخول اللاحق"
                });

                // 2. Execute removal
                var removeResponse = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    Reason = "إنهاء التكليف واختبار إعادة تسجيل الدخول"
                });
                Assert.Equal(HttpStatusCode.OK, removeResponse.StatusCode);

                // 3. Perform fresh authentication login as auditor.lead (Employee Number: 42015)
                var unauthClient = _factory.CreateClient();
                var loginResponse = await unauthClient.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto
                {
                    EmployeeNumber = "42015",
                    Password = "ZuIso@2026!"
                });

                // Assert login succeeds (user is NOT deactivated!)
                Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
                var tokenDto = await loginResponse.Content.ReadFromJsonAsync<AuthTokenResponseDto>();
                Assert.NotNull(tokenDto);
                Assert.False(string.IsNullOrEmpty(tokenDto.AccessToken));

                // 4. Inspect user profile via /api/v1/auth/me with newly issued token
                unauthClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", tokenDto.AccessToken);
                var meResponse = await unauthClient.GetAsync("/api/v1/auth/me");
                Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);

                var meJson = await meResponse.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
                var roles = meJson.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).ToList();

                // User still has ROLE_LEAD_AUDITOR
                Assert.Contains("ROLE_LEAD_AUDITOR", roles);
                // User NO LONGER has ROLE_QUALITY_OFFICER!
                Assert.DoesNotContain("ROLE_QUALITY_OFFICER", roles);
            }
            finally
            {
                await RestoreItOfficerAsync(qmClient);
            }
        }

        [Fact]
        public async Task AppointOfficer_ConcurrentRequests_NoDuplicateActiveAppointments()
        {
            var qmClient1 = _factory.CreateClient();
            var qmClient2 = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient1, "qm.dev");
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient2, "qm.dev");

            var qoItId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

            try
            {
                // Ensure FacultyOfItUnitId starts unassigned so neither concurrent candidate
                // (LeadAuditorUserId nor qoItId) triggers duplicate-same-unit 409 Conflict.
                await qmClient1.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    Reason = "تفريغ الوحدة قبل اختبار التكليف المتزامن لمرشحين مختلفين"
                });

                var task1 = qmClient1.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    NewOfficerUserId = LeadAuditorUserId,
                    Reason = "تكليف متزامن أول للتحقق من سلامة السباق على PostgreSQL"
                });

                var task2 = qmClient2.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    NewOfficerUserId = qoItId,
                    Reason = "تكليف متزامن ثانٍ للتحقق من سلامة السباق على PostgreSQL"
                });

                var responses = await Task.WhenAll(task1, task2);
                Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));

                using var verifyScope = _factory.Services.CreateScope();
                var db = verifyScope.ServiceProvider.GetRequiredService<ZU.IsoSystem.Api.Data.IsoDbContext>();

                var activeAppts = await db.QualityOfficerAppointments
                    .Where(a => a.OrganizationalUnitId == FacultyOfItUnitId && a.AppointmentStatus == "Active" && a.EffectiveToUtc == null)
                    .ToListAsync();
                Assert.Single(activeAppts);

                var activeUnitQoRoles = await db.UserRoleAssignments
                    .Where(r => r.OrganizationalUnitId == FacultyOfItUnitId && r.RoleName == "ROLE_QUALITY_OFFICER" && r.RevokedAtUtc == null)
                    .ToListAsync();
                Assert.Single(activeUnitQoRoles);
                Assert.Equal(activeAppts[0].NewOfficerUserId, activeUnitQoRoles[0].UserId);
            }
            finally
            {
                await RestoreItOfficerAsync(qmClient1);
            }
        }

        [Fact]
        public async Task Rem032_MultiUnitCandidateEligibilityAndDuplicateSameUnitGuard_PostgreSql()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            await RestoreItOfficerAsync(qmClient);
            var qoItId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
            var nursingUnitId = Guid.Parse("44444444-4444-4444-4444-444444444444");

            try
            {
                var itCandidatesResp = await qmClient.GetAsync($"/api/v1/quality-officers/candidates?unitId={FacultyOfItUnitId}");
                Assert.Equal(HttpStatusCode.OK, itCandidatesResp.StatusCode);
                var itCandidates = await itCandidatesResp.Content.ReadFromJsonAsync<List<CandidateUserDto>>();
                Assert.DoesNotContain(itCandidates!, c => c.Id == qoItId);

                var nursingCandidatesResp = await qmClient.GetAsync($"/api/v1/quality-officers/candidates?unitId={nursingUnitId}");
                Assert.Equal(HttpStatusCode.OK, nursingCandidatesResp.StatusCode);
                var nursingCandidates = await nursingCandidatesResp.Content.ReadFromJsonAsync<List<CandidateUserDto>>();
                Assert.Contains(nursingCandidates!, c => c.Id == qoItId);

                var duplicateResp = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
                {
                    OrganizationalUnitId = FacultyOfItUnitId,
                    NewOfficerUserId = qoItId,
                    Reason = "محاولة تكليف مكررة لنفس مسؤول الجودة في نفس الوحدة"
                });
                Assert.Equal(HttpStatusCode.Conflict, duplicateResp.StatusCode);

                var multiUnitResp = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
                {
                    OrganizationalUnitId = nursingUnitId,
                    NewOfficerUserId = qoItId,
                    Reason = "تكليف متعدد الوحدات لمسؤول جودة كلية تكنولوجيا المعلومات في التمريض"
                });
                Assert.Equal(HttpStatusCode.Created, multiUnitResp.StatusCode);

                using var verifyScope = _factory.Services.CreateScope();
                var db = verifyScope.ServiceProvider.GetRequiredService<ZU.IsoSystem.Api.Data.IsoDbContext>();
                Assert.True(await db.QualityOfficerAppointments.AnyAsync(a => a.OrganizationalUnitId == FacultyOfItUnitId && a.NewOfficerUserId == qoItId && a.AppointmentStatus == "Active" && a.EffectiveToUtc == null));
                Assert.True(await db.QualityOfficerAppointments.AnyAsync(a => a.OrganizationalUnitId == nursingUnitId && a.NewOfficerUserId == qoItId && a.AppointmentStatus == "Active" && a.EffectiveToUtc == null));
                Assert.True(await db.UserRoleAssignments.AnyAsync(r => r.OrganizationalUnitId == FacultyOfItUnitId && r.UserId == qoItId && r.RoleName == "ROLE_QUALITY_OFFICER" && r.RevokedAtUtc == null));
                Assert.True(await db.UserRoleAssignments.AnyAsync(r => r.OrganizationalUnitId == nursingUnitId && r.UserId == qoItId && r.RoleName == "ROLE_QUALITY_OFFICER" && r.RevokedAtUtc == null));

                var nursingCandidatesAfterResp = await qmClient.GetAsync($"/api/v1/quality-officers/candidates?unitId={nursingUnitId}");
                var nursingCandidatesAfter = await nursingCandidatesAfterResp.Content.ReadFromJsonAsync<List<CandidateUserDto>>();
                Assert.DoesNotContain(nursingCandidatesAfter!, c => c.Id == qoItId);
            }
            finally
            {
                await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
                {
                    OrganizationalUnitId = nursingUnitId,
                    Reason = "تنظيف التكليف التجريبي المتعدد الوحدات في التمريض بعد الاختبار"
                });
                await RestoreItOfficerAsync(qmClient);
            }
        }

        [Fact]
        public async Task AppointOfficer_WithShortOrWhitespaceReason_Returns400BadRequest_AndNonQmRolesReceive403Forbidden()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var shortResp = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                NewOfficerUserId = LeadAuditorUserId,
                Reason = "قصير"
            });
            Assert.Equal(HttpStatusCode.BadRequest, shortResp.StatusCode);

            var whitespaceResp = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                NewOfficerUserId = LeadAuditorUserId,
                Reason = "     "
            });
            Assert.Equal(HttpStatusCode.BadRequest, whitespaceResp.StatusCode);

            var laClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(laClient, "auditor.lead");

            Assert.Equal(HttpStatusCode.Forbidden, (await laClient.GetAsync($"/api/v1/quality-officers/candidates?unitId={FacultyOfItUnitId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                NewOfficerUserId = LeadAuditorUserId,
                Reason = "محاولة تكليف من غير مدير الجودة"
            })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                Reason = "محاولة إزالة من غير مدير الجودة"
            })).StatusCode);

            var qoClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qoClient, "qo.it");
            var healthCenterUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");
            Assert.Equal(HttpStatusCode.Forbidden, (await qoClient.GetAsync($"/api/v1/quality-officers/history/{healthCenterUnitId}")).StatusCode);
        }

        [Fact]
        public async Task FullQualityOfficerLifecycle_Appoint_Replace_Remove_PreservesEmployeeReferencesAndHistory()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var qoItId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
            var nursingUnitId = Guid.Parse("44444444-4444-4444-4444-444444444444");

            try
            {
                // Ensure starting clean Unassigned state for isolated unit
                await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
                {
                    OrganizationalUnitId = nursingUnitId,
                    Reason = "تفريغ الوحدة قبل بدء اختبار دورة التكليف الكاملة"
                });

                // 1. Appoint 42015
                var appointResp = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
                {
                    OrganizationalUnitId = nursingUnitId,
                    NewOfficerUserId = LeadAuditorUserId,
                    Reason = "تكليف أولي لدورة التمريض بالرقم الوظيفي"
                });
                Assert.Equal(HttpStatusCode.Created, appointResp.StatusCode);
                var appointedDto = await appointResp.Content.ReadFromJsonAsync<AppointmentHistoryDto>();
                Assert.NotNull(appointedDto);
                Assert.Equal("Active", appointedDto.AppointmentStatus);
                Assert.Equal(LeadAuditorUserId, appointedDto.NewOfficerUserId);
                Assert.False(string.IsNullOrWhiteSpace(appointedDto.NewOfficerEmployeeNumber));

                var overview1 = await (await qmClient.GetAsync("/api/v1/quality-officers")).Content.ReadFromJsonAsync<List<QualityOfficerItemDto>>();
                var activeItem1 = Assert.Single(overview1!, o => o.OrganizationalUnitId == nursingUnitId);
                Assert.Equal("Active", activeItem1.AppointmentStatus);
                Assert.Equal(LeadAuditorUserId, activeItem1.OfficerUserId);
                Assert.Equal(appointedDto.NewOfficerEmployeeNumber, activeItem1.OfficerEmployeeNumber);

                // 2. Replace with qoIt (43108)
                var replaceResp = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
                {
                    OrganizationalUnitId = nursingUnitId,
                    NewOfficerUserId = qoItId,
                    Reason = "استبدال إداري مع الحفاظ على سجل المسؤول السابق"
                });
                Assert.Equal(HttpStatusCode.Created, replaceResp.StatusCode);
                var replacedDto = await replaceResp.Content.ReadFromJsonAsync<AppointmentHistoryDto>();
                Assert.NotNull(replacedDto);
                Assert.Equal("Active", replacedDto.AppointmentStatus);
                Assert.Equal(LeadAuditorUserId, replacedDto.PreviousOfficerUserId);
                Assert.Equal(appointedDto.NewOfficerEmployeeNumber, replacedDto.PreviousOfficerEmployeeNumber);
                Assert.Equal(qoItId, replacedDto.NewOfficerUserId);
                Assert.False(string.IsNullOrWhiteSpace(replacedDto.NewOfficerEmployeeNumber));

                // Confirm only 1 active appointment exists for unit
                using (var scope = _factory.Services.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<ZU.IsoSystem.Api.Data.IsoDbContext>();
                    var activeCount = await db.QualityOfficerAppointments
                        .CountAsync(q => q.OrganizationalUnitId == nursingUnitId && q.AppointmentStatus == "Active" && q.EffectiveToUtc == null);
                    Assert.Equal(1, activeCount);
                }

                // 3. Remove active appointment with mandatory reason
                var revokeReason = "إنهاء التكليف والتحقق من بقاء الأرشيف الكامل";
                var removeResp = await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
                {
                    OrganizationalUnitId = nursingUnitId,
                    Reason = revokeReason
                });
                Assert.Equal(HttpStatusCode.OK, removeResp.StatusCode);
                var terminatedDto = await removeResp.Content.ReadFromJsonAsync<AppointmentHistoryDto>();
                Assert.NotNull(terminatedDto);
                Assert.Equal("Terminated", terminatedDto.AppointmentStatus);
                Assert.Equal(revokeReason, terminatedDto.TerminationReason);
                Assert.Equal(qoItId, terminatedDto.NewOfficerUserId);
                Assert.Equal(replacedDto.NewOfficerEmployeeNumber, terminatedDto.NewOfficerEmployeeNumber);

                // Overview now Unassigned
                var overviewAfter = await (await qmClient.GetAsync("/api/v1/quality-officers")).Content.ReadFromJsonAsync<List<QualityOfficerItemDto>>();
                var unassignedItem = Assert.Single(overviewAfter!, o => o.OrganizationalUnitId == nursingUnitId);
                Assert.Equal("Unassigned", unassignedItem.AppointmentStatus);
                Assert.Equal(Guid.Empty, unassignedItem.OfficerUserId);

                // Full history retains Terminated + Superceded entries with employee references
                var history = await (await qmClient.GetAsync($"/api/v1/quality-officers/history/{nursingUnitId}")).Content.ReadFromJsonAsync<List<AppointmentHistoryDto>>();
                Assert.NotNull(history);
                Assert.Contains(history!, h => h.Id == terminatedDto.Id && h.AppointmentStatus == "Terminated" && h.TerminationReason == revokeReason);
                Assert.Contains(history!, h => h.Id == appointedDto.Id && h.AppointmentStatus == "Superceded" && h.EffectiveToUtc != null);
            }
            finally
            {
                await qmClient.PostAsJsonAsync("/api/v1/quality-officers/remove", new RemoveOfficerRequest
                {
                    OrganizationalUnitId = nursingUnitId,
                    Reason = "تنظيف وحدة التمريض بعد إتمام اختبار دورة التكليف"
                });
            }
        }

        private async Task RestoreItOfficerAsync(HttpClient qmClient)
        {
            var qoItId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
            await qmClient.PostAsJsonAsync("/api/v1/quality-officers/appoint", new AppointOfficerRequest
            {
                OrganizationalUnitId = FacultyOfItUnitId,
                NewOfficerUserId = qoItId,
                Reason = "استعادة مسؤول جودة كلية تكنولوجيا المعلومات بعد انتهاء الاختبار"
            });
        }
    }
}
