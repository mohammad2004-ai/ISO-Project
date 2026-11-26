using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Tests.Infrastructure;

namespace ZU.IsoSystem.Api.Tests
{
    public class Rem05SecurityAndScopingTests
    {
        private static string MintJwt(Guid userId, params string[] roles)
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(InMemoryApiWebApplicationFactory.TestJwtSecret));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var claims = new List<Claim>
            {
                new(JwtRegisteredClaimNames.Sub, userId.ToString()),
                new(ClaimTypes.NameIdentifier, userId.ToString()),
                new(ClaimTypes.Name, $"user_{userId:N}")
            };
            foreach (var role in roles)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
            }

            var token = new JwtSecurityToken(
                issuer: "ZU.IsoSystem.Api",
                audience: "ZU.IsoSystem.Client",
                claims: claims,
                expires: DateTime.UtcNow.AddHours(1),
                signingCredentials: creds);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        private static Audit CreateBasicAuditEntity(Guid unitId, Guid stdId, Guid? leadAuditorId, string status = "Draft") => new()
        {
            Id = Guid.NewGuid(),
            OrganizationalUnitId = unitId,
            IsoStandardId = stdId,
            CurrentStatus = status,
            StartDate = DateTime.UtcNow.Date,
            EndDate = DateTime.UtcNow.Date.AddDays(5),
            LeadAuditorUserId = leadAuditorId,
            CreatedAtUtc = DateTime.UtcNow
        };

        // ---------------------------------------------------------------------
        // REM-05.2-A: QM-Exclusive Governance (No Lead Auditor Prerequisites)
        // ---------------------------------------------------------------------

        [Fact]
        public async Task Rem05_01_CreateAndTransition_SucceedsWithoutLeadAuditor_ForQualityManager()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out var req1Id, out var req2Id, out _);

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            // Create Draft audit with LeadAuditorUserId = null
            var createResp = await client.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.Date,
                EndDate = DateTime.UtcNow.Date.AddDays(5),
                LeadAuditorUserId = null
            });
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
            var created = await createResp.Content.ReadFromJsonAsync<AuditItemDto>();
            Assert.NotNull(created);
            Assert.Equal("Draft", created!.CurrentStatus);
            Assert.Null(created.LeadAuditorUserId);

            // T-01: Draft -> Ready without Lead Auditor
            var t1Resp = await client.PostAsJsonAsync($"/api/v1/audits/{created.Id}/transitions", new TransitionAuditRequest
            {
                ToStatus = "Ready",
                Reason = "اعتماد جاهزية التدقيق بسلطة مدير الجودة",
                IdempotencyKey = $"rem052-t1-{Guid.NewGuid()}"
            });
            Assert.Equal(HttpStatusCode.OK, t1Resp.StatusCode);
            var readyDetail = await t1Resp.Content.ReadFromJsonAsync<AuditDetailDto>();
            Assert.Equal("Ready", readyDetail!.CurrentStatus);
            Assert.Null(readyDetail.LeadAuditorUserId);

            // T-02: Ready -> EvidenceCollection without Lead Auditor
            var t2Resp = await client.PostAsJsonAsync($"/api/v1/audits/{created.Id}/transitions", new TransitionAuditRequest
            {
                ToStatus = "EvidenceCollection",
                Reason = "بدء جمع الأدلة بسلطة مدير الجودة",
                IdempotencyKey = $"rem052-t2-{Guid.NewGuid()}"
            });
            Assert.Equal(HttpStatusCode.OK, t2Resp.StatusCode);
            var evDetail = await t2Resp.Content.ReadFromJsonAsync<AuditDetailDto>();
            Assert.Equal("EvidenceCollection", evDetail!.CurrentStatus);
            Assert.Null(evDetail.LeadAuditorUserId);

            // Seed minimal scope classification so T-03 EvidenceCollection -> Assessment can proceed without Lead Auditor
            db.Store.AuditScopeClassifications.AddRange(new[]
            {
                new AuditScopeClassification
                {
                    Id = Guid.NewGuid(),
                    AuditId = created.Id,
                    IsoRequirementId = req1Id,
                    ApplicabilityStatus = "Applicable",
                    ClassifiedByUserId = qmId
                },
                new AuditScopeClassification
                {
                    Id = Guid.NewGuid(),
                    AuditId = created.Id,
                    IsoRequirementId = req2Id,
                    ApplicabilityStatus = "NotApplicable",
                    NonApplicabilityJustification = "تغطية تجريبية في V1",
                    ClassifiedByUserId = qmId
                }
            });
            db.Store.FixupNavigations();

            // T-03: EvidenceCollection -> Assessment without Lead Auditor
            var t3Resp = await client.PostAsJsonAsync($"/api/v1/audits/{created.Id}/transitions", new TransitionAuditRequest
            {
                ToStatus = "Assessment",
                Reason = "بدء التقييم بسلطة مدير الجودة بدون مدقق رئيس",
                IdempotencyKey = $"rem052-t3-{Guid.NewGuid()}"
            });
            Assert.Equal(HttpStatusCode.OK, t3Resp.StatusCode);
            var assessDetail = await t3Resp.Content.ReadFromJsonAsync<AuditDetailDto>();
            Assert.Equal("Assessment", assessDetail!.CurrentStatus);
            Assert.Null(assessDetail.LeadAuditorUserId);
        }

        [Fact]
        public async Task Rem05_02_OptionalLegacyLeadAuditorField_AllowsNonLeadActiveUser_AndRejectsEmptyOrInactive()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var inactiveUserId = Guid.NewGuid();
            db.Store.Users.Add(new User
            {
                Id = inactiveUserId,
                Username = "inactive.user",
                Email = "inactive@zu.edu.jo",
                FullNameAr = "مستخدم معطل",
                FullNameEn = "Inactive User",
                IsActive = false
            });
            var draftAudit = CreateBasicAuditEntity(hcUnitId, stdId, null, "Draft");
            db.Store.Audits.Add(draftAudit);
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            // V1 Final Operating Model: AssignLeadAuditor operational route is retired
            var retiredResp = await client.PatchAsJsonAsync($"/api/v1/audits/{draftAudit.Id}/lead-auditor", new AssignLeadAuditorRequest
            {
                LeadAuditorUserId = qmId
            });
            Assert.Equal(HttpStatusCode.BadRequest, retiredResp.StatusCode);
            var err = await retiredResp.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.Equal("LEAD_AUDITOR_ASSIGNMENT_RETIRED", err?.ErrorCode);

            // Bogus / inactive IDs are still rejected cleanly for FK integrity
            foreach (var badId in new[] { Guid.Empty, Guid.NewGuid(), inactiveUserId })
            {
                var createResp = await client.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
                {
                    OrganizationalUnitId = hcUnitId,
                    IsoStandardId = stdId,
                    StartDate = DateTime.UtcNow.Date,
                    EndDate = DateTime.UtcNow.Date.AddDays(5),
                    LeadAuditorUserId = badId
                });
                Assert.Equal(HttpStatusCode.BadRequest, createResp.StatusCode);
            }
        }

        // ---------------------------------------------------------------------
        // REM-05.2-C: Dedicated ActiveQualityOfficerUnitIds & No LeadAuditor Dashboard Scope
        // ---------------------------------------------------------------------

        [Fact]
        public async Task Rem05_03_CallerContext_ActiveQualityOfficerUnitIds_NeverDerivesOperationalUnitScopeInV1()
        {
            var db = new InMemoryIsoDbContext();
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out _, out _, out _, out _, out _);

            var itUnitId = Guid.NewGuid();
            db.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = itUnitId,
                Code = "FAC_IT",
                NameAr = "كلية تكنولوجيا المعلومات",
                NameEn = "Faculty of IT",
                UnitType = "Faculty",
                IsActive = true
            });

            var dualUserId = Guid.NewGuid();
            var hcRepOnlyId = Guid.NewGuid();
            db.Store.Users.AddRange(new[]
            {
                new User { Id = dualUserId, Username = "qo.it.hcrep", Email = "qoit.hc@zu.edu.jo", FullNameAr = "مزدوج الدور", FullNameEn = "Dual Role", IsActive = true },
                new User { Id = hcRepOnlyId, Username = "hcrep.only", Email = "hcreponly@zu.edu.jo", FullNameAr = "ممثل المركز", FullNameEn = "HC Rep Only", IsActive = true }
            });
            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = dualUserId, RoleName = "ROLE_QUALITY_OFFICER", OrganizationalUnitId = itUnitId, AssignedByUserId = qmId },
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = dualUserId, RoleName = CallerAccessContext.HealthCenterRepRole, OrganizationalUnitId = hcUnitId, AssignedByUserId = qmId },
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = hcRepOnlyId, RoleName = CallerAccessContext.HealthCenterRepRole, OrganizationalUnitId = hcUnitId, AssignedByUserId = qmId }
            });
            db.Store.QualityOfficerAppointments.Add(new QualityOfficerAppointment
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = itUnitId,
                NewOfficerUserId = dualUserId,
                AppointedByUserId = qmId,
                AppointmentStatus = "Active",
                EffectiveFromUtc = DateTime.UtcNow.AddDays(-1),
                Reason = "IT Quality Officer"
            });
            db.Store.FixupNavigations();

            var authz = new ResourceAuthorizationService(db);
            var dualCtx = await authz.GetCallerContextAsync(dualUserId);
            // In V1, QO roles do not derive operational unit scope or ActiveQualityOfficerUnitIds
            Assert.Empty(dualCtx.ActiveQualityOfficerUnitIds);
            Assert.Contains(hcUnitId, dualCtx.ActiveUnitIds);
            Assert.DoesNotContain(itUnitId, dualCtx.ActiveUnitIds);

            var hcRepCtx = await authz.GetCallerContextAsync(hcRepOnlyId);
            Assert.Empty(hcRepCtx.ActiveQualityOfficerUnitIds);
            Assert.Contains(hcUnitId, hcRepCtx.ActiveUnitIds);
        }

        [Fact]
        public async Task Rem05_04_DashboardAndAuditRead_QualityOfficer_DeniedOperationalAccessInV1()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out var req1Id, out _, out _);

            var itUnitId = Guid.NewGuid();
            db.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = itUnitId,
                Code = "FAC_IT",
                NameAr = "تكنولوجيا المعلومات",
                NameEn = "IT",
                UnitType = "Faculty",
                IsActive = true
            });

            var dualUserId = Guid.NewGuid();
            db.Store.Users.Add(new User { Id = dualUserId, Username = "qo.it.rep.hc", Email = "dual@zu.edu.jo", FullNameAr = "مزدوج", FullNameEn = "Dual", IsActive = true });
            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = dualUserId, RoleName = "ROLE_QUALITY_OFFICER", OrganizationalUnitId = itUnitId, AssignedByUserId = qmId },
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = dualUserId, RoleName = CallerAccessContext.HealthCenterRepRole, OrganizationalUnitId = hcUnitId, AssignedByUserId = qmId }
            });
            db.Store.QualityOfficerAppointments.Add(new QualityOfficerAppointment
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = itUnitId,
                NewOfficerUserId = dualUserId,
                AppointedByUserId = qmId,
                AppointmentStatus = "Active",
                EffectiveFromUtc = DateTime.UtcNow.AddDays(-1),
                Reason = "IT QO"
            });

            var itAudit = CreateBasicAuditEntity(itUnitId, stdId, null, "EvidenceCollection");
            var hcAudit = CreateBasicAuditEntity(hcUnitId, stdId, null, "QualityReview");
            db.Store.Audits.AddRange(itAudit, hcAudit);
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(dualUserId, "ROLE_QUALITY_OFFICER", CallerAccessContext.HealthCenterRepRole));

            // Dashboard is exclusively for Quality Manager; QO + HC Rep receives 403 Forbidden
            var resp = await client.GetAsync("/api/v1/dashboard/metrics");
            Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);

            // Audit read is exclusively for Quality Manager; non-QM receives IsAllowed = false
            var authz = new ResourceAuthorizationService(db);
            var hcReadAuth = await authz.AuthorizeAuditReadAsync(dualUserId, hcAudit.Id);
            Assert.False(hcReadAuth.IsAllowed);
            var itReadAuth = await authz.AuthorizeAuditReadAsync(dualUserId, itAudit.Id);
            Assert.False(itReadAuth.IsAllowed);
        }

        [Fact]
        public async Task Rem05_05_DashboardMetrics_LeadAuditor_DoesNotGrantOperationalDashboardScope()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var itUnitId = Guid.NewGuid();
            db.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = itUnitId,
                Code = "FAC_IT",
                NameAr = "تكنولوجيا المعلومات",
                NameEn = "IT",
                UnitType = "Faculty",
                IsActive = true
            });

            var laOnlyId = db.SeedLeadAuditorUser(qmId);
            var laAndQoUserId = db.SeedLeadAuditorUser(qmId);
            db.Store.UserRoleAssignments.Add(new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = laAndQoUserId,
                RoleName = "ROLE_QUALITY_OFFICER",
                OrganizationalUnitId = itUnitId,
                AssignedByUserId = qmId
            });
            db.Store.QualityOfficerAppointments.Add(new QualityOfficerAppointment
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = itUnitId,
                NewOfficerUserId = laAndQoUserId,
                AppointedByUserId = qmId,
                AppointmentStatus = "Active",
                EffectiveFromUtc = DateTime.UtcNow.AddDays(-1),
                Reason = "Dual LA+QO isolation"
            });

            var hcAssignedToLaOnly = CreateBasicAuditEntity(hcUnitId, stdId, laOnlyId, "QualityReview");
            var hcAssignedToDualUser = CreateBasicAuditEntity(hcUnitId, stdId, laAndQoUserId, "ReadyForClosure");
            var itUnitAudit = CreateBasicAuditEntity(itUnitId, stdId, null, "EvidenceCollection");
            db.Store.Audits.AddRange(hcAssignedToLaOnly, hcAssignedToDualUser, itUnitAudit);
            db.Store.FixupNavigations();

            // Lead Auditor only -> excluded from V1 operational dashboard (403 Forbidden)
            var laClient = factory.CreateClient();
            laClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(laOnlyId, "ROLE_LEAD_AUDITOR"));
            Assert.Equal(HttpStatusCode.Forbidden, (await laClient.GetAsync("/api/v1/dashboard/metrics")).StatusCode);

            // Dual LA + QO -> also excluded from V1 operational dashboard (403 Forbidden); only QM has dashboard access
            var dualClient = factory.CreateClient();
            dualClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(laAndQoUserId, "ROLE_LEAD_AUDITOR", "ROLE_QUALITY_OFFICER"));
            var dualResp = await dualClient.GetAsync("/api/v1/dashboard/metrics");
            Assert.Equal(HttpStatusCode.Forbidden, dualResp.StatusCode);
        }

        // ---------------------------------------------------------------------
        // REM-05.2-B: Quality Manager Strict Active HEALTH_CENTER Dashboard Scope
        // ---------------------------------------------------------------------

        [Fact]
        public async Task Rem05_06_DashboardMetrics_QualityManager_IsStrictlyScopedToActiveHealthCenterUnit()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out var req1Id, out _, out _);

            var itUnitId = Guid.NewGuid();
            var inactiveUnitId = Guid.NewGuid();
            db.Store.OrganizationalUnits.AddRange(new[]
            {
                new OrganizationalUnit { Id = itUnitId, Code = "FAC_IT", NameAr = "تكنولوجيا المعلومات", NameEn = "IT", UnitType = "Faculty", IsActive = true },
                new OrganizationalUnit { Id = inactiveUnitId, Code = "FAC_OLD", NameAr = "كلية غير مفعلة", NameEn = "Inactive Faculty", UnitType = "Faculty", IsActive = false }
            });

            // Active HEALTH_CENTER audits + historical Closed HEALTH_CENTER audit + historical cycle audit
            var hcActiveAudit = CreateBasicAuditEntity(hcUnitId, stdId, null, "QualityReview");
            var hcClosedAudit = CreateBasicAuditEntity(hcUnitId, stdId, null, "Closed");
            hcClosedAudit.FinalComplianceRating = "Compliant";

            // Non-pilot and inactive unit records that MUST be excluded from QM operational metrics
            var itActiveAudit = CreateBasicAuditEntity(itUnitId, stdId, null, "ReadyForClosure");
            var itClosedNonCompliant = CreateBasicAuditEntity(itUnitId, stdId, null, "Closed");
            itClosedNonCompliant.FinalComplianceRating = "NonCompliant";
            var inactiveUnitAudit = CreateBasicAuditEntity(inactiveUnitId, stdId, null, "QualityReview");

            db.Store.Audits.AddRange(hcActiveAudit, hcClosedAudit, itActiveAudit, itClosedNonCompliant, inactiveUnitAudit);

            var docHc = new EvidenceDocument { Id = Guid.NewGuid(), OrganizationalUnitId = hcUnitId, DocumentCode = "HC-EV-1", Title = "HC Evidence", Category = "SOP", IsActive = true };
            var docIt = new EvidenceDocument { Id = Guid.NewGuid(), OrganizationalUnitId = itUnitId, DocumentCode = "IT-EV-1", Title = "IT Evidence", Category = "SOP", IsActive = true };
            var docInactive = new EvidenceDocument { Id = Guid.NewGuid(), OrganizationalUnitId = inactiveUnitId, DocumentCode = "OLD-EV-1", Title = "Old Evidence", Category = "SOP", IsActive = true };
            db.Store.EvidenceDocuments.AddRange(docHc, docIt, docInactive);

            db.Store.EvidenceVersions.AddRange(new[]
            {
                new EvidenceVersion
                {
                    Id = Guid.NewGuid(), EvidenceDocumentId = docHc.Id, AuditId = hcActiveAudit.Id, VersionNumber = 1,
                    StoragePath = "/tmp/hc1.pdf", MimeType = "application/pdf", FileSizeBytes = 100, Sha256Hash = "h-hc1",
                    UploadedByUserId = qmId, LifecycleStatus = EvidenceLifecycleStatuses.Active,
                    TechnicalValidationStatus = TechnicalValidationStatuses.Validated, FileSecurityScanStatus = FileSecurityScanStatuses.Passed
                },
                new EvidenceVersion
                {
                    Id = Guid.NewGuid(), EvidenceDocumentId = docIt.Id, AuditId = itActiveAudit.Id, VersionNumber = 1,
                    StoragePath = "/tmp/it1.pdf", MimeType = "application/pdf", FileSizeBytes = 100, Sha256Hash = "h-it1",
                    UploadedByUserId = qmId, LifecycleStatus = EvidenceLifecycleStatuses.Active,
                    TechnicalValidationStatus = TechnicalValidationStatuses.Validated, FileSecurityScanStatus = FileSecurityScanStatuses.Passed
                },
                new EvidenceVersion
                {
                    Id = Guid.NewGuid(), EvidenceDocumentId = docInactive.Id, AuditId = inactiveUnitAudit.Id, VersionNumber = 1,
                    StoragePath = "/tmp/old1.pdf", MimeType = "application/pdf", FileSizeBytes = 100, Sha256Hash = "h-old1",
                    UploadedByUserId = qmId, LifecycleStatus = EvidenceLifecycleStatuses.Active,
                    TechnicalValidationStatus = TechnicalValidationStatuses.Validated, FileSecurityScanStatus = FileSecurityScanStatuses.Passed
                }
            });

            db.Store.AuditFindings.AddRange(new[]
            {
                new AuditFinding
                {
                    Id = Guid.NewGuid(), AuditId = hcActiveAudit.Id, IsoRequirementId = req1Id, FindingType = "MinorNonConformance",
                    Description = "HC overdue", LoggedByUserId = qmId, Status = "Open", ResponseDueDate = DateTime.UtcNow.AddDays(-2)
                },
                new AuditFinding
                {
                    Id = Guid.NewGuid(), AuditId = itActiveAudit.Id, IsoRequirementId = req1Id, FindingType = "MajorNonConformance",
                    Description = "IT overdue", LoggedByUserId = qmId, Status = "Open", ResponseDueDate = DateTime.UtcNow.AddDays(-2)
                }
            });

            db.Store.UnitSubmissionRequests.AddRange(new[]
            {
                new UnitSubmissionRequest
                {
                    Id = Guid.NewGuid(), AuditId = hcActiveAudit.Id, OrganizationalUnitId = hcUnitId, UnitCode = "HEALTH_CENTER",
                    Title = "HC Submission", Description = "Desc", Status = SubmissionRequestStatuses.Submitted, CreatedByUserId = qmId
                },
                new UnitSubmissionRequest
                {
                    Id = Guid.NewGuid(), AuditId = itActiveAudit.Id, OrganizationalUnitId = itUnitId, UnitCode = "HEALTH_CENTER",
                    Title = "Forged UnitCode Submission", Description = "Desc", Status = SubmissionRequestStatuses.Submitted, CreatedByUserId = qmId
                }
            });
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var resp = await client.GetAsync("/api/v1/dashboard/metrics");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var dto = await resp.Content.ReadFromJsonAsync<DashboardMetricsDto>();

            Assert.NotNull(dto);
            Assert.Equal(1, dto!.ActiveAudits); // Only hcActiveAudit
            Assert.Equal(1, dto.CompletedAudits); // Only hcClosedAudit
            Assert.Equal(100.0, dto.InstitutionalComplianceRate); // itClosedNonCompliant excluded
            Assert.Equal(1, dto.VerifiedEvidence);
            Assert.Equal(1, dto.OpenCars);
            Assert.Equal(2, dto.UrgentActions); // 1 HC QualityReview + 1 HC overdue finding
            Assert.Equal(1, dto.AuditsByStatus.QualityReview);
            Assert.Equal(0, dto.AuditsByStatus.ReadyForClosure);
            Assert.Equal(1, dto.AuditsByStatus.Closed);
            Assert.Equal(2, dto.RecentAudits.Count);
            Assert.All(dto.RecentAudits, r => Assert.Equal("HEALTH_CENTER", r.OrganizationalUnitCode));
            var recentActive = Assert.Single(dto.RecentAudits, r => r.Id == hcActiveAudit.Id);
            Assert.Equal(1, recentActive.EvidenceCount);
            Assert.Equal(1, recentActive.OpenFindingsCount);
            var urgent = Assert.Single(dto.UrgentActionItems);
            Assert.Equal(hcActiveAudit.Id, urgent.AuditId);
            Assert.NotNull(dto.Submissions);
            Assert.Equal(1, dto.Submissions!.TotalRequests);
            Assert.Equal(1, dto.Submissions.IncomingSubmittedForReview);
        }

        [Fact]
        public async Task Rem05_07_DashboardMetrics_QualityManager_PreservesHistoricalHealthCenterAuditsFromInactiveCycles()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var historicalCycleId = Guid.NewGuid();
            db.Store.AuditCycles.Add(new AuditCycle
            {
                Id = historicalCycleId,
                Code = "CYCLE-2023-2024",
                NameAr = "دورة سابقة",
                NameEn = "Historical Cycle",
                StartDate = new DateTime(2023, 10, 1, 0, 0, 0, DateTimeKind.Utc),
                EndDate = new DateTime(2024, 9, 30, 0, 0, 0, DateTimeKind.Utc),
                IsActive = false
            });

            var historicalHcAudit = CreateBasicAuditEntity(hcUnitId, stdId, null, "Closed");
            historicalHcAudit.AuditCycleId = historicalCycleId;
            historicalHcAudit.FinalComplianceRating = "Compliant";
            db.Store.Audits.Add(historicalHcAudit);
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var dto = await client.GetFromJsonAsync<DashboardMetricsDto>("/api/v1/dashboard/metrics");
            Assert.NotNull(dto);
            Assert.Equal(1, dto!.CompletedAudits);
            Assert.Equal(100.0, dto.InstitutionalComplianceRate);
            Assert.Single(dto.RecentAudits, r => r.Id == historicalHcAudit.Id);
        }

        [Fact]
        public async Task Rem05_08_DashboardMetrics_QualityManager_FailsClosedWhenActiveHealthCenterMissing()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var itUnitId = Guid.NewGuid();
            db.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = itUnitId,
                Code = "FAC_IT",
                NameAr = "تكنولوجيا المعلومات",
                NameEn = "IT",
                UnitType = "Faculty",
                IsActive = true
            });
            db.Store.Audits.Add(CreateBasicAuditEntity(itUnitId, stdId, null, "QualityReview"));
            db.Store.OrganizationalUnits.Single(u => u.Id == hcUnitId).IsActive = false;
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var resp = await client.GetAsync("/api/v1/dashboard/metrics");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var dto = await resp.Content.ReadFromJsonAsync<DashboardMetricsDto>();

            Assert.NotNull(dto);
            Assert.Equal(0, dto!.ActiveAudits);
            Assert.Equal(0, dto.CompletedAudits);
            Assert.Equal(0, dto.VerifiedEvidence);
            Assert.Equal(0, dto.OpenCars);
            Assert.Equal(0, dto.UrgentActions);
            Assert.Empty(dto.RecentAudits);
            Assert.Empty(dto.UrgentActionItems);
            Assert.NotNull(dto.Submissions);
            Assert.Equal(0, dto.Submissions!.TotalRequests);
        }

        [Fact]
        public async Task Rem05_09_DashboardMetrics_RevokedOrInactiveQualityOfficerWithStaleJwt_Returns403Forbidden()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out _, out _, out _, out _, out _, out _);

            var itUnitId = Guid.NewGuid();
            db.Store.OrganizationalUnits.Add(new OrganizationalUnit { Id = itUnitId, Code = "FAC_IT", NameAr = "IT", NameEn = "IT", UnitType = "Faculty", IsActive = true });

            var qoId = Guid.NewGuid();
            db.Store.Users.Add(new User { Id = qoId, Username = "qo.stale", Email = "qostale@zu.edu.jo", FullNameAr = "مسؤول جودة", FullNameEn = "QO Stale", IsActive = true });
            var role = new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qoId, RoleName = "ROLE_QUALITY_OFFICER", OrganizationalUnitId = itUnitId, AssignedByUserId = qmId };
            db.Store.UserRoleAssignments.Add(role);
            db.Store.QualityOfficerAppointments.Add(new QualityOfficerAppointment
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = itUnitId,
                NewOfficerUserId = qoId,
                AppointedByUserId = qmId,
                AppointmentStatus = "Active",
                EffectiveFromUtc = DateTime.UtcNow.AddDays(-1),
                Reason = "Test"
            });
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qoId, "ROLE_QUALITY_OFFICER"));

            // In V1, QO has no operational dashboard access (403 Forbidden)
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/dashboard/metrics")).StatusCode);

            // Revoke role in DB while keeping valid JWT -> still 403 Forbidden
            role.RevokedAtUtc = DateTime.UtcNow;
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/dashboard/metrics")).StatusCode);

            // Restore role, deactivate user -> still 403 Forbidden
            role.RevokedAtUtc = null;
            db.Store.Users.Single(u => u.Id == qoId).IsActive = false;
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/dashboard/metrics")).StatusCode);
        }

        [Fact]
        public async Task Rem05_10_OrganizationUnits_RemainUniversityWideMetadataForQualityManager()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out _, out _, out _, out _, out _, out _);

            db.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = Guid.NewGuid(),
                Code = "FAC_IT",
                NameAr = "كلية تكنولوجيا المعلومات",
                NameEn = "Faculty of IT",
                UnitType = "Faculty",
                IsActive = true
            });
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var units = await client.GetFromJsonAsync<List<OrganizationalUnitDto>>("/api/v1/organization/units");
            Assert.NotNull(units);
            Assert.Contains(units!, u => u.Code == "HEALTH_CENTER");
            Assert.Contains(units!, u => u.Code == "FAC_IT");
        }

        // ---------------------------------------------------------------------
        // REM-05-C: Health Center Submission Summary Isolation (Scenarios 12 - 17)
        // ---------------------------------------------------------------------

        [Fact]
        public async Task Rem05_12_SubmissionSummary_QualityManagerAndScopedHealthCenterRep_ReturnOkWithExactCounts()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var hcRepId = Guid.NewGuid();
            db.Store.Users.Add(new User { Id = hcRepId, Username = "hc.rep.summary", Email = "hcrep.sum@zu.edu.jo", FullNameAr = "ممثل المركز", FullNameEn = "HC Rep", IsActive = true });
            db.Store.UserRoleAssignments.Add(new UserRoleAssignment
            {
                Id = Guid.NewGuid(), UserId = hcRepId, RoleName = "ROLE_HEALTH_CENTER_REP", OrganizationalUnitId = hcUnitId, AssignedByUserId = qmId
            });

            var audit = CreateBasicAuditEntity(hcUnitId, stdId, db.SeedLeadAuditorUser(qmId), "EvidenceCollection");
            db.Store.Audits.Add(audit);
            db.Store.UnitSubmissionRequests.AddRange(new[]
            {
                new UnitSubmissionRequest { Id = Guid.NewGuid(), AuditId = audit.Id, OrganizationalUnitId = hcUnitId, UnitCode = "HEALTH_CENTER", Title = "R1", Description = "D1", Status = SubmissionRequestStatuses.Requested, CreatedByUserId = qmId },
                new UnitSubmissionRequest { Id = Guid.NewGuid(), AuditId = audit.Id, OrganizationalUnitId = hcUnitId, UnitCode = "HEALTH_CENTER", Title = "R2", Description = "D2", Status = SubmissionRequestStatuses.Submitted, CreatedByUserId = qmId },
                new UnitSubmissionRequest { Id = Guid.NewGuid(), AuditId = audit.Id, OrganizationalUnitId = hcUnitId, UnitCode = "HEALTH_CENTER", Title = "R3", Description = "D3", Status = SubmissionRequestStatuses.ReturnedForCorrection, CreatedByUserId = qmId },
                new UnitSubmissionRequest { Id = Guid.NewGuid(), AuditId = audit.Id, OrganizationalUnitId = hcUnitId, UnitCode = "HEALTH_CENTER", Title = "R4", Description = "D4", Status = SubmissionRequestStatuses.AcceptedForAuditReview, CreatedByUserId = qmId }
            });
            db.Store.FixupNavigations();

            var qmClient = factory.CreateClient();
            qmClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));
            var hcClient = factory.CreateClient();
            hcClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(hcRepId, "ROLE_HEALTH_CENTER_REP"));

            foreach (var client in new[] { qmClient, hcClient })
            {
                var resp = await client.GetAsync("/api/v1/submissions/summary");
                Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
                var sum = await resp.Content.ReadFromJsonAsync<DashboardSubmissionSummaryDto>();
                Assert.NotNull(sum);
                Assert.Equal(4, sum!.TotalRequests);
                Assert.Equal(1, sum.PendingUnitAction);
                Assert.Equal(1, sum.IncomingSubmittedForReview);
                Assert.Equal(0, sum.UnderReview);
                Assert.Equal(1, sum.ReturnedForCorrection);
                Assert.Equal(1, sum.AcceptedForAuditReview);
            }
        }

        [Fact]
        public async Task Rem05_13_SubmissionSummary_HealthCenterRepWrongUnitOrMissingUnitBinding_Returns403Forbidden()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out _, out _, out _, out _, out _, out _);

            var itUnitId = Guid.NewGuid();
            db.Store.OrganizationalUnits.Add(new OrganizationalUnit { Id = itUnitId, Code = "FAC_IT", NameAr = "IT", NameEn = "IT", UnitType = "Faculty", IsActive = true });

            var wrongUnitRepId = Guid.NewGuid();
            var nullUnitRepId = Guid.NewGuid();
            db.Store.Users.AddRange(new[]
            {
                new User { Id = wrongUnitRepId, Username = "rep.wrong", Email = "wrong@zu.edu.jo", FullNameAr = "ممثل وحدة أخرى", FullNameEn = "Wrong Unit Rep", IsActive = true },
                new User { Id = nullUnitRepId, Username = "rep.null", Email = "null@zu.edu.jo", FullNameAr = "ممثل بلا وحدة", FullNameEn = "Null Unit Rep", IsActive = true }
            });
            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = wrongUnitRepId, RoleName = "ROLE_HEALTH_CENTER_REP", OrganizationalUnitId = itUnitId, AssignedByUserId = qmId },
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = nullUnitRepId, RoleName = "ROLE_HEALTH_CENTER_REP", OrganizationalUnitId = null, AssignedByUserId = qmId }
            });
            db.Store.FixupNavigations();

            var wrongClient = factory.CreateClient();
            wrongClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(wrongUnitRepId, "ROLE_HEALTH_CENTER_REP"));
            Assert.Equal(HttpStatusCode.Forbidden, (await wrongClient.GetAsync("/api/v1/submissions/summary")).StatusCode);

            var nullClient = factory.CreateClient();
            nullClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(nullUnitRepId, "ROLE_HEALTH_CENTER_REP"));
            Assert.Equal(HttpStatusCode.Forbidden, (await nullClient.GetAsync("/api/v1/submissions/summary")).StatusCode);
        }

        [Fact]
        public async Task Rem05_14_SubmissionSummary_RevokedOrInactiveHealthCenterRep_Returns403Forbidden()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out _, out _, out _, out _, out _);

            var hcRepId = Guid.NewGuid();
            db.Store.Users.Add(new User { Id = hcRepId, Username = "rep.revoked", Email = "rev@zu.edu.jo", FullNameAr = "ممثل ملغى", FullNameEn = "Revoked Rep", IsActive = true });
            var role = new UserRoleAssignment
            {
                Id = Guid.NewGuid(), UserId = hcRepId, RoleName = "ROLE_HEALTH_CENTER_REP", OrganizationalUnitId = hcUnitId, AssignedByUserId = qmId
            };
            db.Store.UserRoleAssignments.Add(role);
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(hcRepId, "ROLE_HEALTH_CENTER_REP"));
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/submissions/summary")).StatusCode);

            role.RevokedAtUtc = DateTime.UtcNow;
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/submissions/summary")).StatusCode);

            role.RevokedAtUtc = null;
            db.Store.Users.Single(u => u.Id == hcRepId).IsActive = false;
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/submissions/summary")).StatusCode);
        }

        [Fact]
        public async Task Rem05_15_SubmissionSummary_LeadAuditorAndQualityOfficer_Return403AndDashboardOmitsSubmissions()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var laId = db.SeedLeadAuditorUser(qmId);
            var qoId = Guid.NewGuid();
            db.Store.Users.Add(new User { Id = qoId, Username = "qo.hc.sub", Email = "qohc@zu.edu.jo", FullNameAr = "مسؤول جودة", FullNameEn = "QO", IsActive = true });
            db.Store.UserRoleAssignments.Add(new UserRoleAssignment
            {
                Id = Guid.NewGuid(), UserId = qoId, RoleName = "ROLE_QUALITY_OFFICER", OrganizationalUnitId = hcUnitId, AssignedByUserId = qmId
            });
            db.Store.QualityOfficerAppointments.Add(new QualityOfficerAppointment
            {
                Id = Guid.NewGuid(), OrganizationalUnitId = hcUnitId, NewOfficerUserId = qoId, AppointedByUserId = qmId,
                AppointmentStatus = "Active", EffectiveFromUtc = DateTime.UtcNow.AddDays(-1), Reason = "Test QO"
            });

            var audit = CreateBasicAuditEntity(hcUnitId, stdId, laId, "EvidenceCollection");
            db.Store.Audits.Add(audit);
            db.Store.UnitSubmissionRequests.Add(new UnitSubmissionRequest
            {
                Id = Guid.NewGuid(), AuditId = audit.Id, OrganizationalUnitId = hcUnitId, UnitCode = "HEALTH_CENTER",
                Title = "Hidden Request", Description = "Hidden", Status = SubmissionRequestStatuses.Submitted, CreatedByUserId = qmId
            });
            db.Store.FixupNavigations();

            var laClient = factory.CreateClient();
            laClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(laId, "ROLE_LEAD_AUDITOR"));
            Assert.Equal(HttpStatusCode.Forbidden, (await laClient.GetAsync("/api/v1/submissions/summary")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laClient.GetAsync("/api/v1/dashboard/metrics")).StatusCode);

            var qoClient = factory.CreateClient();
            qoClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qoId, "ROLE_QUALITY_OFFICER"));
            Assert.Equal(HttpStatusCode.Forbidden, (await qoClient.GetAsync("/api/v1/submissions/summary")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoClient.GetAsync("/api/v1/dashboard/metrics")).StatusCode);
        }

        [Fact]
        public async Task Rem05_16_SubmissionSummary_ForeignUnitQueryParameterTampering_Returns403Forbidden()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out _, out _, out _, out _, out _, out _);

            var foreignUnitId = Guid.NewGuid();
            db.Store.OrganizationalUnits.Add(new OrganizationalUnit { Id = foreignUnitId, Code = "PRESIDENCY_EXEC", NameAr = "الرئاسة", NameEn = "Presidency Exec", UnitType = "Executive", IsActive = true });
            db.Store.FixupNavigations();

            var qmClient = factory.CreateClient();
            qmClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));

            var tamperResp = await qmClient.GetAsync($"/api/v1/submissions/summary?unitId={foreignUnitId}");
            Assert.Equal(HttpStatusCode.Forbidden, tamperResp.StatusCode);
        }

        [Fact]
        public async Task Rem05_17_SubmissionSummary_DirectServiceInvocationByUnauthorizedOrEmptyUser_ThrowsForbidden()
        {
            var db = new InMemoryIsoDbContext();
            db.SeedBasicHealthCenterScenario(out var qmId, out _, out _, out _, out _, out _, out _);
            var laId = db.SeedLeadAuditorUser(qmId);

            var authz = new ResourceAuthorizationService(db);
            var settings = Microsoft.Extensions.Options.Options.Create(new Models.Configuration.EvidenceSettings { EvidenceRootPath = System.IO.Path.GetTempPath(), MaxFileSizeBytes = 1024 * 1024 });
            var svc = new SubmissionService(
                db,
                authz,
                new Services.Validation.FileValidator(settings, Microsoft.Extensions.Logging.Abstractions.NullLogger<Services.Validation.FileValidator>.Instance),
                new Services.Storage.LocalFileSystemStorageProvider(settings, Microsoft.Extensions.Logging.Abstractions.NullLogger<Services.Storage.LocalFileSystemStorageProvider>.Instance),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<SubmissionService>.Instance);

            await Assert.ThrowsAsync<SubmissionForbiddenException>(() => svc.GetDashboardSubmissionSummaryAsync(Guid.Empty));
            await Assert.ThrowsAsync<SubmissionForbiddenException>(() => svc.GetDashboardSubmissionSummaryAsync(laId));
        }

        // ---------------------------------------------------------------------
        // REM-05.3: Strict V1 Two-Identity Model Negative Authorization Tests
        // ---------------------------------------------------------------------

        [Fact]
        public async Task Rem05_18_QualityOfficerOnly_DeniedOperationalAccessAcrossV1Features()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var itUnitId = Guid.NewGuid();
            db.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = itUnitId,
                Code = "FAC_IT",
                NameAr = "كلية تكنولوجيا المعلومات",
                NameEn = "Faculty of IT",
                UnitType = "Faculty",
                IsActive = true
            });

            var qoUserId = Guid.NewGuid();
            db.Store.Users.Add(new User { Id = qoUserId, Username = "qo.only", Email = "qo@zu.edu.jo", FullNameAr = "مسؤول جودة فقط", FullNameEn = "QO Only", IsActive = true });
            db.Store.UserRoleAssignments.Add(new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = qoUserId,
                RoleName = "ROLE_QUALITY_OFFICER",
                OrganizationalUnitId = itUnitId,
                AssignedByUserId = qmId
            });

            var hcAudit = CreateBasicAuditEntity(hcUnitId, stdId, null, "QualityReview");
            db.Store.Audits.Add(hcAudit);
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qoUserId, "ROLE_QUALITY_OFFICER"));

            // 1. Dashboard metrics returns 403 Forbidden
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/dashboard/metrics")).StatusCode);

            // 2. Audit details returns 403 Forbidden
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/audits/{hcAudit.Id}")).StatusCode);

            // 3. Submissions summary returns 403 Forbidden
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/submissions/summary")).StatusCode);

            // 4. Audit transitions returns 403 Forbidden
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/audits/{hcAudit.Id}/transitions")).StatusCode);
        }

        [Fact]
        public async Task Rem05_19_LeadAuditorOnly_DeniedOperationalAccessAcrossV1Features()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var laUserId = db.SeedLeadAuditorUser(qmId);
            var hcAudit = CreateBasicAuditEntity(hcUnitId, stdId, laUserId, "QualityReview");
            db.Store.Audits.Add(hcAudit);
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(laUserId, "ROLE_LEAD_AUDITOR"));

            // 1. Dashboard metrics returns 403 Forbidden
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/dashboard/metrics")).StatusCode);

            // 2. Audit details returns 403 Forbidden
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/audits/{hcAudit.Id}")).StatusCode);

            // 3. Submissions summary returns 403 Forbidden
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/submissions/summary")).StatusCode);

            // 4. Retired lead-auditor PATCH endpoint returns 400 Bad Request
            var retiredResp = await client.PatchAsJsonAsync($"/api/v1/audits/{hcAudit.Id}/lead-auditor", new AssignLeadAuditorRequest { LeadAuditorUserId = laUserId });
            Assert.Equal(HttpStatusCode.Forbidden, retiredResp.StatusCode); // Non-QM is 403 before reaching service
        }

        [Fact]
        public async Task Rem05_20_SubmissionOfficer_CannotOpenAuditManagementOrPerformTransitions()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var repUserId = Guid.NewGuid();
            db.Store.Users.Add(new User { Id = repUserId, Username = "hc.submission.officer", Email = "hcrep@zu.edu.jo", FullNameAr = "المكلّف برفع تقارير المركز الصحي", FullNameEn = "HC Officer", IsActive = true });
            db.Store.UserRoleAssignments.Add(new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = repUserId,
                RoleName = CallerAccessContext.HealthCenterRepRole,
                OrganizationalUnitId = hcUnitId,
                AssignedByUserId = qmId
            });

            var hcAudit = CreateBasicAuditEntity(hcUnitId, stdId, null, "EvidenceCollection");
            db.Store.Audits.Add(hcAudit);
            db.Store.FixupNavigations();

            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(repUserId, CallerAccessContext.HealthCenterRepRole));

            // 1. Cannot access operational QM dashboard
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/dashboard/metrics")).StatusCode);

            // 2. Cannot read or open official audits
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/audits/{hcAudit.Id}")).StatusCode);

            // 3. Cannot execute audit transitions
            var transResp = await client.PostAsJsonAsync($"/api/v1/audits/{hcAudit.Id}/transitions", new
            {
                TargetStatus = "EvidenceInReview",
                Reason = "Unauthorized submission officer transition attempt"
            });
            Assert.Equal(HttpStatusCode.Forbidden, transResp.StatusCode);

            // 4. Can access submission summary for HEALTH_CENTER
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/submissions/summary")).StatusCode);
        }
    }
}
