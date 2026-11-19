using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using ZU.IsoSystem.Api.Infrastructure.Migrations;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Services.Storage;
using ZU.IsoSystem.Api.Services.Validation;
using ZU.IsoSystem.Api.Tests.Infrastructure;

namespace ZU.IsoSystem.Api.Tests
{
    public class P2BAddendumHealthCenterRepTests : IDisposable
    {
        private readonly string _tempRoot;

        public P2BAddendumHealthCenterRepTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "zu_iso_p2b_add_unit_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempRoot))
                {
                    Directory.Delete(_tempRoot, recursive: true);
                }
            }
            catch
            {
            }
        }

        private static string MintJwt(Guid userId, params string[] roles)
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(InMemoryApiWebApplicationFactory.TestJwtSecret));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, userId.ToString()),
                new(ClaimTypes.Name, userId.ToString()),
                new("username", "p2b.add.actor")
            };
            foreach (var role in roles)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
                claims.Add(new Claim("role", role));
            }

            var token = new JwtSecurityToken(
                issuer: "ZU.IsoSystem.Api",
                audience: "ZU.IsoSystem.Client",
                claims: claims,
                expires: DateTime.UtcNow.AddHours(1),
                signingCredentials: creds);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        private static void SeedBaseUsersAndUnits(
            InMemoryIsoDbContext db,
            out Guid qmId,
            out Guid qoId,
            out Guid laId,
            out Guid emp1Id,
            out Guid emp2Id,
            out Guid inactiveEmpId,
            out Guid scannerEmpId,
            out Guid hcUnitId,
            out Guid itUnitId,
            out Guid hcAuditId)
        {
            qmId = Guid.NewGuid();
            qoId = Guid.NewGuid();
            laId = Guid.NewGuid();
            emp1Id = Guid.NewGuid();
            emp2Id = Guid.NewGuid();
            inactiveEmpId = Guid.NewGuid();
            scannerEmpId = Guid.NewGuid();
            hcUnitId = Guid.NewGuid();
            itUnitId = Guid.NewGuid();
            hcAuditId = Guid.NewGuid();

            var stdId = Guid.NewGuid();
            var clauseId = Guid.NewGuid();
            var reqId = Guid.NewGuid();

            db.Store.OrganizationalUnits.AddRange(new[]
            {
                new OrganizationalUnit { Id = hcUnitId, Code = "HEALTH_CENTER", NameAr = "المركز الصحي الجامعي", NameEn = "University Health Center", UnitType = "SupportUnit", IsActive = true },
                new OrganizationalUnit { Id = itUnitId, Code = "FAC_IT", NameAr = "كلية تكنولوجيا المعلومات", NameEn = "Faculty of IT", UnitType = "Faculty", IsActive = true }
            });

            db.Store.Users.AddRange(new[]
            {
                new User { Id = qmId, Username = "qm.zarqa", EmployeeNumber = "41082", Email = "qm@zu.edu.jo", FullNameAr = "أ.د. مدير الجودة", FullNameEn = "Dr. Quality Manager", IsActive = true },
                new User { Id = qoId, Username = "qo.it", EmployeeNumber = "43108", Email = "qo.it@zu.edu.jo", FullNameAr = "مسؤول جودة تكنولوجيا المعلومات", FullNameEn = "IT Quality Officer", IsActive = true },
                new User { Id = laId, Username = "auditor.lead", EmployeeNumber = "42015", Email = "la@zu.edu.jo", FullNameAr = "المدقق الرئيس", FullNameEn = "Lead Auditor", IsActive = true },
                new User { Id = emp1Id, Username = "emp.hc1", EmployeeNumber = "44521", Email = "emp1@zu.edu.jo", FullNameAr = "أ. ليان أحمد", FullNameEn = "Layan Ahmad", IsActive = true },
                new User { Id = emp2Id, Username = "emp.hc2", EmployeeNumber = "48920", Email = "emp2@zu.edu.jo", FullNameAr = "د. سامر خالد", FullNameEn = "Dr. Samer Khaled", IsActive = true },
                new User { Id = inactiveEmpId, Username = "emp.inactive", EmployeeNumber = "49999", Email = "inactive@zu.edu.jo", FullNameAr = "موظف معطل", FullNameEn = "Inactive User", IsActive = false },
                new User { Id = scannerEmpId, Username = "svc.scanner", EmployeeNumber = null, Email = "scanner@zu.edu.jo", FullNameAr = "خدمة الفحص الأمني", FullNameEn = "Security Scanner Service", IsActive = true }
            });

            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment { UserId = qmId, RoleName = QualityManagerAuthorizationGuard.QualityManagerRole },
                new UserRoleAssignment { UserId = qoId, RoleName = "ROLE_QUALITY_OFFICER", OrganizationalUnitId = itUnitId },
                new UserRoleAssignment { UserId = laId, RoleName = "ROLE_LEAD_AUDITOR" },
                new UserRoleAssignment { UserId = scannerEmpId, RoleName = AuthService.ReservedScannerServiceRole }
            });

            db.Store.QualityOfficerAppointments.Add(new QualityOfficerAppointment
            {
                OrganizationalUnitId = itUnitId,
                NewOfficerUserId = qoId,
                AppointedByUserId = qmId,
                AppointmentStatus = "Active",
                Reason = "تكليف أولي لكلية IT"
            });

            db.Store.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO-9001:2015", TitleAr = "الجودة", TitleEn = "Quality", IsActive = true });
            db.Store.IsoClauses.Add(new IsoClause { Id = clauseId, IsoStandardId = stdId, ClauseNumber = "8.1", TitleAr = "التشغيل", TitleEn = "Operation" });
            db.Store.IsoRequirements.Add(new IsoRequirement { Id = reqId, IsoClauseId = clauseId, RequirementCode = "8.1.1", DescriptionAr = "تخطيط العمليات" });

            db.Store.Audits.Add(new Audit
            {
                Id = hcAuditId,
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                CurrentStatus = "EvidenceCollection",
                StartDate = DateTime.UtcNow.Date,
                EndDate = DateTime.UtcNow.Date.AddDays(30)
            });

            db.Store.FixupNavigations();
        }

        private ISubmissionService CreateSubmissionService(InMemoryIsoDbContext db)
        {
            var authz = new ResourceAuthorizationService(db);
            var storage = new LocalFileSystemStorageProvider(
                Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot }),
                NullLogger<LocalFileSystemStorageProvider>.Instance);
            var validator = new FileValidator(
                Options.Create(new EvidenceSettings
                {
                    EvidenceRootPath = _tempRoot,
                    MaxFileSizeBytes = 10 * 1024 * 1024
                }),
                NullLogger<FileValidator>.Instance);
            return new SubmissionService(
                db,
                authz,
                validator,
                storage,
                NullLogger<SubmissionService>.Instance);
        }

        [Fact]
        public void P2B_Addendum_MigrationAndRollbackSql_ArePresent_Transactional_AndLexicallySafe()
        {
            var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var migrationPath = Path.Combine(repoRoot, "database", "migrations", "P2B_ADDENDUM_HC_REP_MANAGEMENT_MIGRATION.sql");
            var rollbackPath = Path.Combine(repoRoot, "database", "migrations", "P2B_ADDENDUM_HC_REP_MANAGEMENT_ROLLBACK.sql");
            var prodVerifyPath = Path.Combine(repoRoot, "database", "production", "03_PRODUCTION_POST_MIGRATION_GRANTS_AND_VERIFY.sql");

            Assert.True(File.Exists(migrationPath), $"Missing Addendum migration: {migrationPath}");
            Assert.True(File.Exists(rollbackPath), $"Missing Addendum rollback: {rollbackPath}");

            var migrationSql = File.ReadAllText(migrationPath, Encoding.UTF8);
            var rollbackSql = File.ReadAllText(rollbackPath, Encoding.UTF8);
            var prodVerifySql = File.ReadAllText(prodVerifyPath, Encoding.UTF8);

            SqlPayloadLexicalScanner.ScanAndValidate(migrationSql);
            SqlPayloadLexicalScanner.ScanAndValidate(rollbackSql);
            SqlPayloadLexicalScanner.ScanAndValidate(prodVerifySql);

            Assert.Contains("BEGIN;", migrationSql);
            Assert.Contains("COMMIT;", migrationSql);
            Assert.Contains("health_center_rep_assignments", migrationSql);
            Assert.Contains("uq_user_role_assignments_single_active_hc_rep", migrationSql);
            Assert.Contains("P2B_ADDENDUM_HC_REP_UNIT_MUST_BE_HEALTH_CENTER", migrationSql);
            Assert.Contains("P2B_ADDENDUM_HC_REP_HISTORY_IMMUTABLE", migrationSql);

            Assert.Contains("BEGIN;", rollbackSql);
            Assert.Contains("COMMIT;", rollbackSql);
            Assert.Contains("DROP TABLE IF EXISTS public.health_center_rep_assignments;", rollbackSql);
            Assert.Contains("Expected 52 base tables", prodVerifySql);
        }

        [Fact]
        public async Task P2B_Addendum_HttpGovernance_Authorization_Assign_Replace_Revoke_AndStaleJwtInvalidation()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            SeedBaseUsersAndUnits(
                db, out var qmId, out var qoId, out var laId,
                out var emp1Id, out var emp2Id, out var inactiveEmpId, out var scannerEmpId,
                out var hcUnitId, out var itUnitId, out var hcAuditId);

            // Seed a submission request created by QM BEFORE appointing emp1
            var subSvc = CreateSubmissionService(db);
            var submission = await subSvc.CreateRequestAsync(new CreateSubmissionRequestDto
            {
                AuditId = hcAuditId,
                Title = "تقرير الجاهزية الدورية",
                Description = "إعداد ورفع تقرير الجاهزية والمرفقات"
            }, qmId);

            using var anonClient = factory.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/v1/health-center-rep")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/v1/health-center-rep/candidates")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/v1/health-center-rep/history")).StatusCode);

            using var qmClient = factory.CreateClient();
            qmClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, QualityManagerAuthorizationGuard.QualityManagerRole));

            using var qoClient = factory.CreateClient();
            qoClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qoId, "ROLE_QUALITY_OFFICER"));

            using var laClient = factory.CreateClient();
            laClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(laId, "ROLE_LEAD_AUDITOR"));

            // Non-QM callers blocked (403)
            foreach (var nonQm in new[] { qoClient, laClient })
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await nonQm.GetAsync("/api/v1/health-center-rep")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await nonQm.GetAsync("/api/v1/health-center-rep/candidates")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await nonQm.GetAsync("/api/v1/health-center-rep/history")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await nonQm.PostAsJsonAsync("/api/v1/health-center-rep/assign", new { userId = emp1Id, reason = "Unauthorized attempt" })).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await nonQm.PostAsJsonAsync("/api/v1/health-center-rep/revoke", new { reason = "Unauthorized revoke attempt" })).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await nonQm.PostAsJsonAsync("/api/v1/health-center-rep/replace", new { newUserId = emp2Id, reason = "Unauthorized replace attempt" })).StatusCode);
            }

            // 1. Initial unassigned state + candidates exclusion check
            var initialCurrent = await qmClient.GetFromJsonAsync<HealthCenterRepCurrentDto>("/api/v1/health-center-rep");
            Assert.NotNull(initialCurrent);
            Assert.False(initialCurrent!.HasActiveRep);
            Assert.Equal("Unassigned", initialCurrent.AssignmentStatus);
            Assert.Equal("HEALTH_CENTER", initialCurrent.UnitCode);
            Assert.Equal(hcUnitId, initialCurrent.OrganizationalUnitId);

            var candidates = await qmClient.GetFromJsonAsync<List<HealthCenterRepCandidateDto>>("/api/v1/health-center-rep/candidates");
            Assert.NotNull(candidates);
            Assert.Contains(candidates!, c => c.Id == emp1Id);
            Assert.Contains(candidates!, c => c.Id == emp2Id);
            Assert.DoesNotContain(candidates!, c => c.Id == inactiveEmpId);
            Assert.DoesNotContain(candidates!, c => c.Id == scannerEmpId);

            // Reject non-HEALTH_CENTER unit spoofing
            var spoofUnitRes = await qmClient.PostAsJsonAsync("/api/v1/health-center-rep/assign", new
            {
                userId = emp1Id,
                reason = "محاولة تمرير وحدة غير المركز الصحي",
                organizationalUnitId = itUnitId,
                unitCode = "FAC_IT"
            });
            Assert.Equal(HttpStatusCode.BadRequest, spoofUnitRes.StatusCode);

            // Reject inactive employee and scanner account
            var inactiveAssign = await qmClient.PostAsJsonAsync("/api/v1/health-center-rep/assign", new
            {
                userId = inactiveEmpId,
                reason = "تكليف حساب معطل"
            });
            Assert.Equal(HttpStatusCode.BadRequest, inactiveAssign.StatusCode);

            var scannerAssign = await qmClient.PostAsJsonAsync("/api/v1/health-center-rep/assign", new
            {
                userId = scannerEmpId,
                reason = "تكليف حساب خدمة آلي"
            });
            Assert.Equal(HttpStatusCode.BadRequest, scannerAssign.StatusCode);

            // 2. QM assigns emp1 as ROLE_HEALTH_CENTER_REP -> HTTP 201 Created
            var assignRes = await qmClient.PostAsJsonAsync("/api/v1/health-center-rep/assign", new
            {
                userId = emp1Id,
                reason = "تكليف الموظفة ليان كممثلة رسمية للمركز الصحي"
            });
            Assert.Equal(HttpStatusCode.Created, assignRes.StatusCode);

            // Duplicate active assignment via /assign must return 409 Conflict
            var dupAssignRes = await qmClient.PostAsJsonAsync("/api/v1/health-center-rep/assign", new
            {
                userId = emp2Id,
                reason = "محاولة تكليف ممثل ثانٍ أثناء وجود ممثل نشط"
            });
            Assert.Equal(HttpStatusCode.Conflict, dupAssignRes.StatusCode);

            // emp1 can access submissions, MUST get 403 on HC Rep management endpoints!
            var emp1StaleJwt = MintJwt(emp1Id, CallerAccessContext.HealthCenterRepRole);
            using var emp1Client = factory.CreateClient();
            emp1Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", emp1StaleJwt);

            Assert.Equal(HttpStatusCode.OK, (await emp1Client.GetAsync("/api/v1/submissions")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await emp1Client.GetAsync("/api/v1/health-center-rep")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await emp1Client.PostAsJsonAsync("/api/v1/health-center-rep/revoke", new { reason = "Self revoke attempt" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await emp1Client.PostAsJsonAsync("/api/v1/health-center-rep/replace", new { newUserId = emp2Id, reason = "Self replace attempt" })).StatusCode);

            // emp1 saves a submission draft
            var draftRes = await emp1Client.PutAsJsonAsync($"/api/v1/submissions/{submission.Request.Id}/draft", new
            {
                executiveSummary = "مسودة التقرير الأولي من الممثلة الأولى"
            });
            Assert.Equal(HttpStatusCode.OK, draftRes.StatusCode);

            // Reject replacing with same user
            var sameUserReplace = await qmClient.PostAsJsonAsync("/api/v1/health-center-rep/replace", new
            {
                newUserId = emp1Id,
                reason = "محاولة استبدال الممثل بنفسه"
            });
            Assert.Equal(HttpStatusCode.BadRequest, sameUserReplace.StatusCode);

            // 3. QM replaces emp1 with emp2 transactionally
            var replaceRes = await qmClient.PostAsJsonAsync("/api/v1/health-center-rep/replace", new
            {
                newUserId = emp2Id,
                reason = "نقل التكليف الإداري إلى د. سامر خالد لمتابعة المركز الصحي"
            });
            Assert.Equal(HttpStatusCode.OK, replaceRes.StatusCode);
            var replacedHistoryDto = await replaceRes.Content.ReadFromJsonAsync<HealthCenterRepHistoryItemDto>();
            Assert.NotNull(replacedHistoryDto);
            Assert.Equal(emp2Id, replacedHistoryDto!.UserId);
            Assert.Equal(emp1Id, replacedHistoryDto.PreviousRepUserId);
            Assert.Equal("Active", replacedHistoryDto.AssignmentStatus);

            // CRITICAL: emp1 presenting previously valid STALE JWT is IMMEDIATELY denied!
            Assert.Equal(HttpStatusCode.Forbidden, (await emp1Client.GetAsync("/api/v1/submissions")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await emp1Client.GetAsync($"/api/v1/submissions/{submission.Request.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await emp1Client.PutAsJsonAsync($"/api/v1/submissions/{submission.Request.Id}/draft", new
            {
                executiveSummary = "محاولة تعديل بعد سحب الصلاحية"
            })).StatusCode);

            // emp2 gains immediate access AND sees emp1's existing submission & draft intact!
            var emp2Jwt = MintJwt(emp2Id, CallerAccessContext.HealthCenterRepRole);
            using var emp2Client = factory.CreateClient();
            emp2Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", emp2Jwt);

            var emp2Subs = await emp2Client.GetFromJsonAsync<List<SubmissionRequestSummaryDto>>("/api/v1/submissions");
            Assert.NotNull(emp2Subs);
            Assert.Contains(emp2Subs!, s => s.Id == submission.Request.Id);

            var emp2Detail = await emp2Client.GetFromJsonAsync<SubmissionRequestDetailDto>($"/api/v1/submissions/{submission.Request.Id}");
            Assert.NotNull(emp2Detail);
            Assert.Contains("مسودة التقرير الأولي", emp2Detail!.Revisions[0].ExecutiveSummary);

            // 4. History preserves both emp1 ('Replaced') and emp2 ('Active')
            var history = await qmClient.GetFromJsonAsync<List<HealthCenterRepHistoryItemDto>>("/api/v1/health-center-rep/history");
            Assert.NotNull(history);
            Assert.Equal(2, history!.Count);
            Assert.Contains(history, h => h.UserId == emp1Id && h.AssignmentStatus == "Replaced" && h.RevokedByUserId == qmId && !string.IsNullOrWhiteSpace(h.TerminationReason));
            Assert.Contains(history, h => h.UserId == emp2Id && h.AssignmentStatus == "Active" && h.PreviousRepUserId == emp1Id);

            // 5. QM revokes emp2 -> Unassigned, history shows Revoked, emp2 stale JWT immediately denied
            var revokeRes = await qmClient.PostAsJsonAsync("/api/v1/health-center-rep/revoke", new
            {
                reason = "إنهاء تكليف الممثل الثاني مؤقتاً لحين صدور التشكيل الجديد"
            });
            Assert.Equal(HttpStatusCode.OK, revokeRes.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await emp2Client.GetAsync("/api/v1/submissions")).StatusCode);

            // QM can still view all existing submissions after revocation
            var qmSubsAfterRevoke = await qmClient.GetFromJsonAsync<List<SubmissionRequestSummaryDto>>("/api/v1/submissions");
            Assert.Contains(qmSubsAfterRevoke!, s => s.Id == submission.Request.Id);

            // Current status is back to Unassigned; subsequent revoke returns 409 Conflict
            var currentAfterRevoke = await qmClient.GetFromJsonAsync<HealthCenterRepCurrentDto>("/api/v1/health-center-rep");
            Assert.False(currentAfterRevoke!.HasActiveRep);
            Assert.Equal("Unassigned", currentAfterRevoke.AssignmentStatus);

            var secondRevoke = await qmClient.PostAsJsonAsync("/api/v1/health-center-rep/revoke", new
            {
                reason = "محاولة سحب ثانية غير نشطة"
            });
            Assert.Equal(HttpStatusCode.Conflict, secondRevoke.StatusCode);

            // Outgoing/revoked User rows MUST still exist (non-destructive)
            Assert.Contains(db.Store.Users, u => u.Id == emp1Id);
            Assert.Contains(db.Store.Users, u => u.Id == emp2Id);
        }

        [Fact]
        public async Task P2B_Addendum_DualRoleIsolation_QualityOfficerAndHealthCenterRep_DoNotInterfere()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            SeedBaseUsersAndUnits(
                db, out var qmId, out var qoId, out _,
                out _, out _, out _, out _,
                out var hcUnitId, out var itUnitId, out var hcAuditId);

            var repSvc = new HealthCenterRepService(db);
            var qoSvc = new QualityOfficerService(db);

            // Assign qoId (already active ROLE_QUALITY_OFFICER for FAC_IT) ALSO as ROLE_HEALTH_CENTER_REP for HEALTH_CENTER
            await repSvc.AssignAsync(new AssignHealthCenterRepRequest
            {
                UserId = qoId,
                Reason = "تكليف مزدوج لاختبار عدم تداخل صلاحيات مسؤول الجودة مع ممثل المركز الصحي"
            }, qmId);

            using var dualClient = factory.CreateClient();
            dualClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qoId, "ROLE_QUALITY_OFFICER", CallerAccessContext.HealthCenterRepRole));

            // Both capabilities active
            Assert.Equal(HttpStatusCode.OK, (await dualClient.GetAsync("/api/v1/submissions")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await dualClient.GetAsync("/api/v1/quality-officers")).StatusCode);

            // Revoke ONLY ROLE_HEALTH_CENTER_REP
            await repSvc.RevokeAsync(new RevokeHealthCenterRepRequest
            {
                Reason = "سحب دور ممثل المركز الصحي فقط مع الإبقاء على دور مسؤول الجودة"
            }, qmId);

            // ROLE_QUALITY_OFFICER must STILL be active on FAC_IT, while submissions (ROLE_HEALTH_CENTER_REP) is immediately 403!
            Assert.Contains(db.Store.UserRoleAssignments, r => r.UserId == qoId && r.RoleName == "ROLE_QUALITY_OFFICER" && r.OrganizationalUnitId == itUnitId && r.RevokedAtUtc == null);
            Assert.Equal(HttpStatusCode.Forbidden, (await dualClient.GetAsync("/api/v1/submissions")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await dualClient.GetAsync("/api/v1/quality-officers")).StatusCode);

            // Now re-assign qoId as ROLE_HEALTH_CENTER_REP, and remove ROLE_QUALITY_OFFICER via QualityOfficerService
            await repSvc.AssignAsync(new AssignHealthCenterRepRequest
            {
                UserId = qoId,
                Reason = "إعادة تكليف ممثل المركز الصحي لاختبار عزل إزالة مسؤول الجودة"
            }, qmId);

            await qoSvc.RemoveOfficerAsync(new RemoveOfficerRequest
            {
                OrganizationalUnitId = itUnitId,
                Reason = "إنهاء تكليف مسؤول جودة كلية تكنولوجيا المعلومات فقط"
            }, qmId);

            // ROLE_HEALTH_CENTER_REP must REMAIN active for HEALTH_CENTER!
            Assert.Contains(db.Store.UserRoleAssignments, r => r.UserId == qoId && r.RoleName == CallerAccessContext.HealthCenterRepRole && r.OrganizationalUnitId == hcUnitId && r.RevokedAtUtc == null);
            Assert.Equal(HttpStatusCode.OK, (await dualClient.GetAsync("/api/v1/submissions")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await dualClient.GetAsync("/api/v1/quality-officers")).StatusCode);
        }
    }
}
