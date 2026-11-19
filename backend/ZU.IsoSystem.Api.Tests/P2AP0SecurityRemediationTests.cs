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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Infrastructure.Migrations;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Services.Storage;
using ZU.IsoSystem.Api.Services.Validation;
using ZU.IsoSystem.Api.Tests.Infrastructure;

namespace ZU.IsoSystem.Api.Tests
{
    public class P2AP0SecurityRemediationTests : IDisposable
    {
        private readonly string _tempRoot;

        public P2AP0SecurityRemediationTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "zu_iso_p2a_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempRoot))
                {
                    Directory.Delete(_tempRoot, true);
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
                new("username", "p2a.actor")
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

        private static IConfiguration BuildAuthConfig() =>
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["JwtSettings:SecretKey"] = InMemoryApiWebApplicationFactory.TestJwtSecret,
                    ["JwtSettings:Issuer"] = "ZU.IsoSystem.Api",
                    ["JwtSettings:Audience"] = "ZU.IsoSystem.Client",
                    ["JwtSettings:ExpirationMinutes"] = "60",
                    ["DevAuth:AllowDevLogin"] = "true",
                    ["DevAuth:Secret"] = "P2A_DEV_TEST_SECRET_9911"
                })
                .Build();

        [Fact]
        public void P2A_MigrationAndRollbackSql_ArePresent_Transactional_AndLexicallySafe()
        {
            var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var migrationPath = Path.Combine(repoRoot, "database", "migrations", "P2A_P0_SECURITY_REMEDIATION_MIGRATION.sql");
            var rollbackPath = Path.Combine(repoRoot, "database", "migrations", "P2A_P0_SECURITY_REMEDIATION_ROLLBACK.sql");

            Assert.True(File.Exists(migrationPath), $"Missing P2A migration script: {migrationPath}");
            Assert.True(File.Exists(rollbackPath), $"Missing P2A rollback script: {rollbackPath}");

            var migrationSql = File.ReadAllText(migrationPath, Encoding.UTF8);
            var rollbackSql = File.ReadAllText(rollbackPath, Encoding.UTF8);

            SqlPayloadLexicalScanner.ScanAndValidate(migrationSql);
            SqlPayloadLexicalScanner.ScanAndValidate(rollbackSql);

            Assert.Contains("BEGIN;", migrationSql);
            Assert.Contains("COMMIT;", migrationSql);
            Assert.Contains("P2A_DUPLICATE_ACTIVE_ROLE_ASSIGNMENTS", migrationSql);
            Assert.Contains("uq_user_role_assignments_active_unit", migrationSql);
            Assert.Contains("uq_user_role_assignments_active_global", migrationSql);
            Assert.Contains("trg_p2a_protect_finalized_official_audit_report", migrationSql);
            Assert.Contains("P2A_FINALIZED_REPORT_IMMUTABLE", migrationSql);
            Assert.Contains("SET search_path = pg_catalog, pg_temp", migrationSql);

            Assert.Contains("BEGIN;", rollbackSql);
            Assert.Contains("COMMIT;", rollbackSql);
            Assert.Contains("DROP TRIGGER IF EXISTS trg_p2a_protect_finalized_official_audit_report", rollbackSql);
            Assert.Contains("DROP INDEX IF EXISTS public.uq_user_role_assignments_active_unit", rollbackSql);
            Assert.Contains("DROP INDEX IF EXISTS public.uq_user_role_assignments_active_global", rollbackSql);
        }

        [Fact]
        public async Task P0A_ObjectLevelAuthorization_HardensChecklistCapPoliciesAndOrganizationEndpoints()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var residencyId = Guid.NewGuid();
            var facItId = Guid.NewGuid();
            var itSubUnitId = Guid.NewGuid();
            var hcSubUnitId = Guid.NewGuid();

            factory.Store.OrganizationalUnits.AddRange(new[]
            {
                new OrganizationalUnit
                {
                    Id = residencyId,
                    Code = "PRESIDENCY",
                    NameAr = "رئاسة الجامعة",
                    NameEn = "University Presidency",
                    UnitType = "Executive",
                    IsActive = true
                },
                new OrganizationalUnit
                {
                    Id = facItId,
                    Code = "FAC_IT",
                    NameAr = "كلية تكنولوجيا المعلومات",
                    NameEn = "Faculty of IT",
                    UnitType = "College",
                    ParentUnitId = residencyId,
                    IsActive = true
                },
                new OrganizationalUnit
                {
                    Id = itSubUnitId,
                    Code = "DEPT_CS",
                    NameAr = "قسم علم الحاسوب",
                    NameEn = "Computer Science Dept",
                    UnitType = "Department",
                    ParentUnitId = facItId,
                    IsActive = true
                },
                new OrganizationalUnit
                {
                    Id = hcSubUnitId,
                    Code = "HC_CLINIC",
                    NameAr = "عيادات المركز الصحي",
                    NameEn = "Health Center Clinics",
                    UnitType = "Department",
                    ParentUnitId = hcUnitId,
                    IsActive = true
                }
            });

            var laAssignedId = Guid.NewGuid();
            var laOtherId = Guid.NewGuid();
            var qoHcId = Guid.NewGuid();
            var qoItId = Guid.NewGuid();
            var unknownRoleId = Guid.NewGuid();

            factory.Store.Users.AddRange(new[]
            {
                new User { Id = laAssignedId, Username = "la.hc", Email = "la.hc@zu.edu.jo", FullNameAr = "مدقق المركز", FullNameEn = "LA HC", IsActive = true },
                new User { Id = laOtherId, Username = "la.it", Email = "la.it@zu.edu.jo", FullNameAr = "مدقق تكنولوجيا", FullNameEn = "LA IT", IsActive = true },
                new User { Id = qoHcId, Username = "qo.hc", Email = "qo.hc@zu.edu.jo", FullNameAr = "ضابط جودة المركز", FullNameEn = "QO HC", IsActive = true },
                new User { Id = qoItId, Username = "qo.it", Email = "qo.it@zu.edu.jo", FullNameAr = "ضابط جودة تكنولوجيا", FullNameEn = "QO IT", IsActive = true },
                new User { Id = unknownRoleId, Username = "future.role", Email = "future@zu.edu.jo", FullNameAr = "دور غير معروف", FullNameEn = "Unknown Role", IsActive = true }
            });

            factory.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment { UserId = laAssignedId, RoleName = "ROLE_LEAD_AUDITOR" },
                new UserRoleAssignment { UserId = laOtherId, RoleName = "ROLE_LEAD_AUDITOR" },
                new UserRoleAssignment { UserId = qoHcId, RoleName = "ROLE_QUALITY_OFFICER", OrganizationalUnitId = hcUnitId },
                new UserRoleAssignment { UserId = qoItId, RoleName = "ROLE_QUALITY_OFFICER", OrganizationalUnitId = facItId },
                new UserRoleAssignment { UserId = unknownRoleId, RoleName = "ROLE_FUTURE_UNGRANTED" }
            });

            factory.Store.QualityOfficerAppointments.AddRange(new[]
            {
                new QualityOfficerAppointment
                {
                    Id = Guid.NewGuid(),
                    OrganizationalUnitId = hcUnitId,
                    NewOfficerUserId = qoHcId,
                    AppointedByUserId = qmId,
                    AppointmentStatus = "Active",
                    Reason = "Active HC appointment"
                },
                new QualityOfficerAppointment
                {
                    Id = Guid.NewGuid(),
                    OrganizationalUnitId = facItId,
                    NewOfficerUserId = qoItId,
                    AppointedByUserId = qmId,
                    AppointmentStatus = "Active",
                    Reason = "Active IT appointment"
                }
            });

            var hcAuditId = Guid.NewGuid();
            var itAuditId = Guid.NewGuid();
            factory.Store.Audits.AddRange(new[]
            {
                new Audit
                {
                    Id = hcAuditId,
                    OrganizationalUnitId = hcUnitId,
                    IsoStandardId = stdId,
                    LeadAuditorUserId = laAssignedId,
                    CurrentStatus = "InExecution",
                    StartDate = DateTime.UtcNow.AddDays(-1),
                    EndDate = DateTime.UtcNow.AddDays(5)
                },
                new Audit
                {
                    Id = itAuditId,
                    OrganizationalUnitId = facItId,
                    IsoStandardId = stdId,
                    LeadAuditorUserId = laOtherId,
                    CurrentStatus = "InExecution",
                    StartDate = DateTime.UtcNow.AddDays(-1),
                    EndDate = DateTime.UtcNow.AddDays(5)
                }
            });

            var hcFindingId = Guid.NewGuid();
            var itFindingId = Guid.NewGuid();
            factory.Store.AuditFindings.AddRange(new[]
            {
                new AuditFinding { Id = hcFindingId, AuditId = hcAuditId, FindingType = "Observation", Description = "HC CAP test", LoggedByUserId = qmId },
                new AuditFinding { Id = itFindingId, AuditId = itAuditId, FindingType = "Observation", Description = "IT CAP test", LoggedByUserId = qmId }
            });
            factory.Store.AuditFindingActionProjections.AddRange(new[]
            {
                new AuditFindingActionProjection { FindingId = hcFindingId, AuditId = hcAuditId, CurrentActionState = "Assigned", AssignedToUserId = qmId, LatestSequenceNumber = 1, UpdatedAtUtc = DateTime.UtcNow },
                new AuditFindingActionProjection { FindingId = itFindingId, AuditId = itAuditId, CurrentActionState = "Assigned", AssignedToUserId = qmId, LatestSequenceNumber = 1, UpdatedAtUtc = DateTime.UtcNow }
            });

            var hcPolicyId = Guid.NewGuid();
            var itPolicyId = Guid.NewGuid();
            var hcPolicyVerId = Guid.NewGuid();
            var itPolicyVerId = Guid.NewGuid();
            factory.Store.QualityPolicies.AddRange(new[]
            {
                new QualityPolicy
                {
                    Id = hcPolicyId, PolicyCode = "POL-HC-01", OrganizationalUnitId = hcUnitId, UnitCode = "HEALTH_CENTER",
                    Status = "Published", OwnerNameAr = "المركز الصحي", OwnerNameEn = "HC", CreatedByUserId = qmId,
                    CurrentVersionNumber = 1, CurrentVersionId = hcPolicyVerId
                },
                new QualityPolicy
                {
                    Id = itPolicyId, PolicyCode = "POL-IT-01", OrganizationalUnitId = facItId, UnitCode = "FAC_IT",
                    Status = "Published", OwnerNameAr = "كلية تكنولوجيا المعلومات", OwnerNameEn = "IT", CreatedByUserId = qmId,
                    CurrentVersionNumber = 1, CurrentVersionId = itPolicyVerId
                }
            });
            factory.Store.QualityPolicyVersions.AddRange(new[]
            {
                new QualityPolicyVersion { Id = hcPolicyVerId, QualityPolicyId = hcPolicyId, VersionNumber = 1, TitleAr = "سياسة المركز", TitleEn = "HC Policy", CreatedByUserId = qmId },
                new QualityPolicyVersion { Id = itPolicyVerId, QualityPolicyId = itPolicyId, VersionNumber = 1, TitleAr = "سياسة تكنولوجيا المعلومات", TitleEn = "IT Policy", CreatedByUserId = qmId }
            });

            factory.Store.FixupNavigations();

            var unauthClient = factory.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await unauthClient.GetAsync($"/api/v1/audits/{hcAuditId}/checklist")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await unauthClient.GetAsync($"/api/v1/cap/findings/{hcFindingId}/projection?auditId={hcAuditId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await unauthClient.GetAsync("/api/v1/policies")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await unauthClient.GetAsync("/api/v1/organization/units")).StatusCode);

            var unknownClient = factory.CreateClient();
            unknownClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(unknownRoleId, "ROLE_FUTURE_UNGRANTED"));
            Assert.Equal(HttpStatusCode.Forbidden, (await unknownClient.GetAsync($"/api/v1/audits/{hcAuditId}/checklist")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await unknownClient.GetAsync($"/api/v1/cap/findings/{hcFindingId}/projection?auditId={hcAuditId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await unknownClient.GetAsync("/api/v1/policies")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await unknownClient.GetAsync("/api/v1/organization/units")).StatusCode);

            var laOtherClient = factory.CreateClient();
            laOtherClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(laOtherId, "ROLE_LEAD_AUDITOR"));
            Assert.Equal(HttpStatusCode.Forbidden, (await laOtherClient.GetAsync($"/api/v1/audits/{hcAuditId}/checklist")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laOtherClient.GetAsync($"/api/v1/audits/{hcAuditId}/checklist/authorization/history")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laOtherClient.GetAsync($"/api/v1/audits/{hcAuditId}/report/recommendations")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laOtherClient.GetAsync("/api/v1/checklist/catalog?unitCode=HEALTH_CENTER")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laOtherClient.GetAsync($"/api/v1/cap/findings/{hcFindingId}/projection?auditId={hcAuditId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laOtherClient.GetAsync($"/api/v1/cap/findings/{hcFindingId}/events?auditId={hcAuditId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laOtherClient.GetAsync($"/api/v1/policies/{hcPolicyId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laOtherClient.GetAsync($"/api/v1/policies/{hcPolicyId}/versions")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laOtherClient.GetAsync($"/api/v1/policies/{hcPolicyId}/versions/{hcPolicyVerId}/download")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laOtherClient.GetAsync($"/api/v1/organization/units/{hcUnitId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laOtherClient.GetAsync($"/api/v1/organization/units/{hcUnitId}/sub-units")).StatusCode);

            var qoHcClient = factory.CreateClient();
            qoHcClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qoHcId, "ROLE_QUALITY_OFFICER"));

            // In V1, QO is excluded from operations and denied access across operational endpoints (403 Forbidden)
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync($"/api/v1/audits/{hcAuditId}/checklist")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync($"/api/v1/audits/{hcAuditId}/checklist/authorization/history")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync($"/api/v1/audits/{hcAuditId}/report/recommendations")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync("/api/v1/checklist/catalog")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync($"/api/v1/cap/findings/{hcFindingId}/projection?auditId={hcAuditId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync($"/api/v1/cap/findings/{hcFindingId}/events?auditId={hcAuditId}")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await qoHcClient.GetAsync($"/api/v1/policies/{hcPolicyId}")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await qoHcClient.GetAsync($"/api/v1/organization/units/{hcUnitId}")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await qoHcClient.GetAsync("/api/v1/policies")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await qoHcClient.GetAsync("/api/v1/organization/units")).StatusCode);

            // QO HC manipulated query params or foreign IDs -> strictly 403
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync("/api/v1/checklist/catalog?unitCode=FAC_IT")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync("/api/v1/policies?unitCode=FAC_IT")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync($"/api/v1/policies/{itPolicyId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync($"/api/v1/policies/{itPolicyId}/versions")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync($"/api/v1/policies/{itPolicyId}/versions/{itPolicyVerId}/download")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync($"/api/v1/audits/{itAuditId}/checklist")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync($"/api/v1/cap/findings/{itFindingId}/projection?auditId={itAuditId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync($"/api/v1/cap/findings/{itFindingId}/projection?auditId={hcAuditId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync($"/api/v1/organization/units/{facItId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qoHcClient.GetAsync($"/api/v1/organization/units/{facItId}/sub-units")).StatusCode);

            // In V1, Lead Auditor is excluded from operational audit checklists and events (403 Forbidden)
            var laHcClient = factory.CreateClient();
            laHcClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(laAssignedId, "ROLE_LEAD_AUDITOR"));
            Assert.Equal(HttpStatusCode.Forbidden, (await laHcClient.GetAsync($"/api/v1/audits/{hcAuditId}/checklist")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await laHcClient.GetAsync($"/api/v1/cap/findings/{hcFindingId}/events?auditId={hcAuditId}")).StatusCode);

            // Quality Manager continues to see all units and audits
            var qmClient = factory.CreateClient();
            qmClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, "ROLE_QUALITY_MANAGER"));
            Assert.Equal(HttpStatusCode.OK, (await qmClient.GetAsync($"/api/v1/audits/{itAuditId}/checklist")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await qmClient.GetAsync($"/api/v1/policies/{itPolicyId}")).StatusCode);
            var qmUnits = await (await qmClient.GetAsync("/api/v1/organization/units")).Content.ReadFromJsonAsync<List<OrganizationalUnitDto>>();
            Assert.True(qmUnits!.Count >= 5);
        }

        [Fact]
        public async Task P0B_RevokedRoles_ActiveUnitResolution_AndStaleJwtEnforcement()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var facItId = Guid.NewGuid();
            factory.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = facItId, Code = "FAC_IT", NameAr = "كلية IT", NameEn = "FAC IT", UnitType = "College", IsActive = true
            });

            var scopedUserId = Guid.NewGuid();
            var tempQmId = Guid.NewGuid();
            factory.Store.Users.AddRange(new[]
            {
                new User { Id = scopedUserId, Username = "scoped.officer", Email = "scoped@zu.edu.jo", FullNameAr = "ضابط وحدة", FullNameEn = "Scoped Officer", IsActive = true },
                new User { Id = tempQmId, Username = "qm.revoked", Email = "qm.revoked@zu.edu.jo", FullNameAr = "مدير مسحوب", FullNameEn = "Revoked QM", IsActive = true }
            });

            var officerRoleRow = new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = scopedUserId,
                RoleName = "ROLE_QUALITY_OFFICER",
                OrganizationalUnitId = facItId,
                AssignedAtUtc = DateTime.UtcNow.AddDays(-2)
            };
            var revokedQmHistoricalRow = new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = tempQmId,
                RoleName = QualityManagerAuthorizationGuard.QualityManagerRole,
                AssignedAtUtc = DateTime.UtcNow.AddDays(-10),
                RevokedAtUtc = DateTime.UtcNow.AddDays(-5)
            };
            var activeTempQmRow = new UserRoleAssignment
            {
                Id = Guid.NewGuid(),
                UserId = tempQmId,
                RoleName = QualityManagerAuthorizationGuard.QualityManagerRole,
                AssignedAtUtc = DateTime.UtcNow.AddDays(-1)
            };

            factory.Store.UserRoleAssignments.AddRange(new[] { officerRoleRow, revokedQmHistoricalRow, activeTempQmRow });

            var auditId = Guid.NewGuid();
            factory.Store.Audits.Add(new Audit
            {
                Id = auditId,
                OrganizationalUnitId = facItId,
                IsoStandardId = stdId,
                LeadAuditorUserId = qmId,
                CurrentStatus = "InExecution",
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(5)
            });
            factory.Store.FixupNavigations();

            // 1. AuthService resolves active unit from user_role_assignments.organizational_unit_id even without QualityOfficerAppointments row
            var authSvc = new AuthService(db, BuildAuthConfig(), NullLogger<AuthService>.Instance);
            var devToken = await authSvc.AuthenticateDevUserAsync(
                new DevLoginRequestDto { Username = "scoped.officer", DevSecret = "P2A_DEV_TEST_SECRET_9911" },
                null);
            Assert.NotNull(devToken);
            Assert.Equal(facItId, devToken!.User.AssignedUnitId);

            // 2. QualityOfficerAppointments takes precedence over user_role_assignments.organizational_unit_id for ROLE_QUALITY_OFFICER
            factory.Store.QualityOfficerAppointments.Add(new QualityOfficerAppointment
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = hcUnitId,
                NewOfficerUserId = scopedUserId,
                AppointedByUserId = qmId,
                AppointmentStatus = "Active",
                EffectiveFromUtc = DateTime.UtcNow,
                Reason = "Precedence check"
            });
            var apptToken = await authSvc.AuthenticateDevUserAsync(
                new DevLoginRequestDto { Username = "scoped.officer", DevSecret = "P2A_DEV_TEST_SECRET_9911" },
                null);
            Assert.Equal(hcUnitId, apptToken!.User.AssignedUnitId);
            factory.Store.QualityOfficerAppointments.Clear();

            // 3. Mint valid JWT for tempQm & scopedOfficer BEFORE revocation, verify 200 OK
            var staleQmJwt = MintJwt(tempQmId, QualityManagerAuthorizationGuard.QualityManagerRole);
            var staleOfficerJwt = MintJwt(scopedUserId, "ROLE_QUALITY_OFFICER");

            var staleQmClient = factory.CreateClient();
            staleQmClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staleQmJwt);
            Assert.Equal(HttpStatusCode.OK, (await staleQmClient.GetAsync("/api/v1/organization/units")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await staleQmClient.GetAsync($"/api/v1/audits/{auditId}/checklist")).StatusCode);

            var staleOfficerClient = factory.CreateClient();
            staleOfficerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staleOfficerJwt);
            Assert.Equal(HttpStatusCode.OK, (await staleOfficerClient.GetAsync("/api/v1/auth/me")).StatusCode);

            // 4. Revoke both role assignments via revoked_at_utc -> STALE JWTs immediately fail with 403 Forbidden
            activeTempQmRow.RevokedAtUtc = DateTime.UtcNow;
            officerRoleRow.RevokedAtUtc = DateTime.UtcNow;

            Assert.Equal(HttpStatusCode.Forbidden, (await staleQmClient.GetAsync("/api/v1/auth/me")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await staleQmClient.GetAsync("/api/v1/organization/units")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await staleQmClient.GetAsync($"/api/v1/audits/{auditId}/checklist")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await staleQmClient.GetAsync("/api/v1/policies")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await staleQmClient.GetAsync("/api/v1/evidence/documents")).StatusCode);

            Assert.Equal(HttpStatusCode.Forbidden, (await staleOfficerClient.GetAsync("/api/v1/auth/me")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await staleOfficerClient.GetAsync($"/api/v1/audits/{auditId}/checklist")).StatusCode);

            // Guard also rejects revoked QM and AuthService rejects login when all roles are revoked
            await Assert.ThrowsAsync<QualityManagerAuthorizationException>(() =>
                QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(db, tempQmId));
            Assert.Null(await authSvc.AuthenticateDevUserAsync(
                new DevLoginRequestDto { Username = "qm.revoked", DevSecret = "P2A_DEV_TEST_SECRET_9911" },
                null));

            // 5. Deactivating a user with an active role and valid JWT also fails with 403
            var qmUser = factory.Store.Users.Single(u => u.Id == qmId);
            qmUser.IsActive = false;
            var activeQmClient = factory.CreateClient();
            activeQmClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, QualityManagerAuthorizationGuard.QualityManagerRole));
            Assert.Equal(HttpStatusCode.Forbidden, (await activeQmClient.GetAsync("/api/v1/organization/units")).StatusCode);
        }

        [Fact]
        public async Task P0C_EvidenceService_EnforcesStrictLeadAuditorDualRoleAndUnknownRoleAccess()
        {
            var db = new InMemoryIsoDbContext();
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out var r1, out _, out _);

            var itUnitId = Guid.NewGuid();
            db.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = itUnitId, Code = "FAC_IT", NameAr = "كلية IT", NameEn = "FAC IT", UnitType = "College", IsActive = true
            });

            var laAssignedId = Guid.NewGuid();
            var laUnassignedId = Guid.NewGuid();
            var dualRoleUserId = Guid.NewGuid();
            var unknownUserId = Guid.NewGuid();

            db.Store.Users.AddRange(new[]
            {
                new User { Id = laAssignedId, Username = "la.assigned", Email = "la1@zu.edu.jo", FullNameAr = "مدقق مكلف", FullNameEn = "LA1", IsActive = true },
                new User { Id = laUnassignedId, Username = "la.other", Email = "la2@zu.edu.jo", FullNameAr = "مدقق غير مكلف", FullNameEn = "LA2", IsActive = true },
                new User { Id = dualRoleUserId, Username = "dual.user", Email = "dual@zu.edu.jo", FullNameAr = "مزدوج الدور", FullNameEn = "Dual", IsActive = true },
                new User { Id = unknownUserId, Username = "unknown.user", Email = "u@zu.edu.jo", FullNameAr = "مجهول", FullNameEn = "Unknown", IsActive = true }
            });
            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment { UserId = laAssignedId, RoleName = "ROLE_LEAD_AUDITOR" },
                new UserRoleAssignment { UserId = laUnassignedId, RoleName = "ROLE_LEAD_AUDITOR" },
                new UserRoleAssignment { UserId = dualRoleUserId, RoleName = "ROLE_LEAD_AUDITOR" },
                new UserRoleAssignment { UserId = dualRoleUserId, RoleName = "ROLE_QUALITY_OFFICER", OrganizationalUnitId = hcUnitId },
                new UserRoleAssignment { UserId = unknownUserId, RoleName = "ROLE_UNKNOWN_FUTURE" }
            });
            db.Store.QualityOfficerAppointments.Add(new QualityOfficerAppointment
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = hcUnitId,
                NewOfficerUserId = dualRoleUserId,
                AppointedByUserId = qmId,
                AppointmentStatus = "Active",
                Reason = "HC QO"
            });

            var hcAuditId = Guid.NewGuid();
            var itAuditId = Guid.NewGuid();
            db.Store.Audits.AddRange(new[]
            {
                new Audit { Id = hcAuditId, OrganizationalUnitId = hcUnitId, IsoStandardId = stdId, LeadAuditorUserId = laAssignedId, CurrentStatus = "InExecution" },
                new Audit { Id = itAuditId, OrganizationalUnitId = itUnitId, IsoStandardId = stdId, LeadAuditorUserId = qmId, CurrentStatus = "InExecution" }
            });

            var filePath = Path.Combine(_tempRoot, "hc_ev.pdf");
            await File.WriteAllBytesAsync(filePath, Encoding.UTF8.GetBytes("%PDF-1.4\ntest\n"));
            var itDocId = Guid.NewGuid();
            var itVerId = Guid.NewGuid();
            var hcDocId = Guid.NewGuid();
            var hcVerId = Guid.NewGuid();

            db.Store.EvidenceDocuments.AddRange(new[]
            {
                new EvidenceDocument { Id = hcDocId, OrganizationalUnitId = hcUnitId, DocumentCode = "EV-HC-1", Title = "HC Evidence", Category = "Safety", IsActive = true },
                new EvidenceDocument { Id = itDocId, OrganizationalUnitId = itUnitId, DocumentCode = "EV-IT-1", Title = "IT Evidence", Category = "Lab", IsActive = true }
            });
            db.Store.EvidenceVersions.AddRange(new[]
            {
                new EvidenceVersion { Id = hcVerId, EvidenceDocumentId = hcDocId, AuditId = hcAuditId, VersionNumber = 1, StoragePath = filePath, MimeType = "application/pdf", UploadedByUserId = qmId, FileSecurityScanStatus = "Passed", TechnicalValidationStatus = "Validated", LifecycleStatus = "Active" },
                new EvidenceVersion { Id = itVerId, EvidenceDocumentId = itDocId, AuditId = itAuditId, VersionNumber = 1, StoragePath = filePath, MimeType = "application/pdf", UploadedByUserId = qmId, FileSecurityScanStatus = "Passed", TechnicalValidationStatus = "Validated", LifecycleStatus = "Active" }
            });
            db.Store.EvidenceRequirementMappings.Add(new EvidenceRequirementMapping
            {
                Id = Guid.NewGuid(),
                AuditId = hcAuditId,
                IsoRequirementId = r1,
                EvidenceVersionId = hcVerId,
                IsActive = true
            });
            db.Store.FixupNavigations();

            var authSvc = new AuthService(db, BuildAuthConfig(), NullLogger<AuthService>.Instance);
            var storage = new LocalFileSystemStorageProvider(Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot }), NullLogger<LocalFileSystemStorageProvider>.Instance);
            var validator = new FileValidator(Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot, MaxFileSizeBytes = 10 * 1024 * 1024 }), NullLogger<FileValidator>.Instance);
            var evSvc = new EvidenceService(db, storage, validator, authSvc, Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot }), NullLogger<EvidenceService>.Instance);

            // Assigned Lead Auditor succeeds on HC doc/version
            var okDoc = await evSvc.GetDocumentByIdAsync(hcDocId, laAssignedId, false, true, false);
            Assert.NotNull(okDoc);
            var okVers = await evSvc.GetDocumentVersionsAsync(hcDocId, laAssignedId, false, true, false);
            Assert.Single(okVers);
            var dl = await evSvc.DownloadVersionAsync(hcVerId, laAssignedId, false, true, false);
            using (dl.FileStream)
            {
                Assert.True(dl.FileStream.CanRead);
            }

            // Unassigned Lead Auditor blocked from IT document/versions/download/audit
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.GetDocumentByIdAsync(itDocId, laAssignedId, false, true, false));
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.GetDocumentVersionsAsync(itDocId, laAssignedId, false, true, false));
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.DownloadVersionAsync(itVerId, laAssignedId, false, true, false));
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.GetAuditEvidenceAsync(itAuditId, laAssignedId, false, true, false));
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.GetAuditVersionsAsync(itAuditId, laAssignedId, false, true, false));
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.GetDocumentsAsync(itUnitId, laAssignedId, false, true, false));

            // Dual-role (LA + QO on HC) MUST be denied on IT document/versions/download/audit
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.GetDocumentByIdAsync(itDocId, dualRoleUserId, false, true, true));
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.GetDocumentVersionsAsync(itDocId, dualRoleUserId, false, true, true));
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.DownloadVersionAsync(itVerId, dualRoleUserId, false, true, true));
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.GetAuditEvidenceAsync(itAuditId, dualRoleUserId, false, true, true));
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.GetDocumentsAsync(itUnitId, dualRoleUserId, false, true, true));

            // Unknown / no operational role blocked across ALL 6 read methods (zero fallthrough leak)
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.GetDocumentsAsync(null, unknownUserId, false, false, false));
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.GetDocumentByIdAsync(hcDocId, unknownUserId, false, false, false));
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.GetDocumentVersionsAsync(hcDocId, unknownUserId, false, false, false));
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.DownloadVersionAsync(hcVerId, unknownUserId, false, false, false));
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.GetAuditEvidenceAsync(hcAuditId, unknownUserId, false, false, false));
            await Assert.ThrowsAsync<EvidenceAccessDeniedException>(() => evSvc.GetAuditVersionsAsync(hcAuditId, unknownUserId, false, false, false));
        }

        [Fact]
        public async Task P0D_FinalizeOfficialReport_BlocksSecondFinalizationWithConflict()
        {
            var db = new InMemoryIsoDbContext();
            db.SeedBasicHealthCenterScenario(out var qmId, out var hcUnitId, out var stdId, out _, out _, out _, out _);

            var storage = new LocalFileSystemStorageProvider(Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot }), NullLogger<LocalFileSystemStorageProvider>.Instance);
            var validator = new FileValidator(Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot, MaxFileSizeBytes = 10 * 1024 * 1024 }), NullLogger<FileValidator>.Instance);
            var compliance = new InstitutionalCompliancePolicy(Options.Create(new InstitutionalCompliancePolicyOptions()));
            var auditSvc = new AuditService(db, compliance);
            var checklistSvc = new InstitutionalChecklistService(db);
            var policySvc = new PolicyService(db, storage, validator, NullLogger<PolicyService>.Instance);
            var aiSvc = new AiAdvisoryService(db, new StubAiClient(), storage, policySvc, Options.Create(new V1WorkspaceSettings { StorageRootPath = _tempRoot }));
            var reportSvc = new AuditReportService(db, auditSvc, policySvc, aiSvc, compliance, checklistSvc);

            var audit = await auditSvc.CreateAuditAsync(new CreateAuditRequest
            {
                OrganizationalUnitId = hcUnitId,
                IsoStandardId = stdId,
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(3),
                LeadAuditorUserId = db.SeedLeadAuditorUser(qmId)
            }, qmId);

            db.Store.AuditAuthorizationGates.Add(new AuditAuthorizationGate
            {
                Id = Guid.NewGuid(),
                AuditId = audit.Id,
                AuthorizationStatus = "AuthorizedByReference",
                ProvenanceStatus = "QmAttestedWithSupportingDocument",
                ProgrammeReferenceCode = "ZU-PRG-2026-P2A-01",
                CycleLabel = "2026/2027",
                ApplicableUnitCode = "HEALTH_CENTER",
                IssuingAuthority = "Quality Assurance Council",
                DocumentTitle = "HC Charter 2026/2027",
                IssueDate = new DateTime(2026, 10, 1),
                SourceDocumentId = "CHARTER-P2A-01",
                AttestedByUserId = qmId,
                AttestedAtUtc = DateTime.UtcNow,
                AttestationStatement = "QM attested CHARTER-P2A-01.",
                AuthorizedByUserId = qmId,
                AuthorizedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();

            var first = await reportSvc.FinalizeOfficialReportAsync(audit.Id, new FinalizeOfficialReportRequest { ConclusionSummaryAr = "اعتماد أول" }, qmId);
            Assert.Equal("Finalized", first.ReportStatus);

            var ex = await Assert.ThrowsAsync<TransitionValidationException>(() =>
                reportSvc.FinalizeOfficialReportAsync(audit.Id, new FinalizeOfficialReportRequest { ConclusionSummaryAr = "محاولة تعديل" }, qmId));
            Assert.Equal("REPORT_ALREADY_FINALIZED", ex.ErrorCode);
        }

        private sealed class StubAiClient : IAiAnalysisClient
        {
            public Task<AiServiceStatusDto> GetHealthAsync(CancellationToken cancellationToken = default)
                => Task.FromResult(new AiServiceStatusDto { Enabled = false, IsOnline = false });

            public Task<FastApiAnalyzeAuditResponse?> AnalyzeAuditAsync(FastApiAnalyzeAuditRequest request, CancellationToken cancellationToken = default)
                => Task.FromResult<FastApiAnalyzeAuditResponse?>(null);
        }
    }
}
