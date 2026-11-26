using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class V2InstitutionalAuthorizationMatrixTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;
        private static readonly Guid Iso9001StandardId = Guid.Parse("99999999-9999-9999-9999-999999999999");

        private static readonly string[] All16Colleges =
        {
            "FAC_SHARIA", "FAC_ARTS", "FAC_ECON_ADMIN", "FAC_EDU",
            "FAC_LAW", "FAC_ARTS_DESIGN", "FAC_MEDIA", "FAC_DENTISTRY",
            "FAC_PHARMACY", "FAC_NURSING", "FAC_ALLIED_MEDICAL", "FAC_SCIENCE",
            "FAC_IT", "FAC_TECH_ENG", "FAC_GRADUATE_STUDIES", "FAC_TECHNICAL_COLLEGE"
        };

        public V2InstitutionalAuthorizationMatrixTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
        }

        private async Task<(Guid UserId, string Username)> CreateCandidateUserAsync()
        {
            var username = $"cand.v205b.{Guid.NewGuid():N}"[..22];
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var userId = Guid.NewGuid();
            db.Users.Add(new User
            {
                Id = userId,
                EmployeeNumber = $"E{Random.Shared.Next(10000, 99999)}",
                Username = username,
                Email = $"{username}@synthetic.test.zu.edu.jo",
                FullNameAr = $"مرشح اختباري {username}",
                FullNameEn = $"Test Candidate {username}",
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
            return (userId, username);
        }

        private async Task<(Guid UserId, string Username, HttpClient Client)> CreateAndAuthenticateRepAsync(Guid? unitId, string role = CallerAccessContext.UnitRepRole)
        {
            var username = $"rep.v205b.{Guid.NewGuid():N}"[..22];
            Guid userId;
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                userId = Guid.NewGuid();
                db.Users.Add(new User
                {
                    Id = userId,
                    EmployeeNumber = $"E{Random.Shared.Next(10000, 99999)}",
                    Username = username,
                    Email = $"{username}@synthetic.test.zu.edu.jo",
                    FullNameAr = $"ممثل اختباري {username}",
                    FullNameEn = $"Test Rep {username}",
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });
                if (unitId.HasValue)
                {
                    db.UserRoleAssignments.Add(new UserRoleAssignment
                    {
                        Id = Guid.NewGuid(),
                        UserId = userId,
                        RoleName = role,
                        OrganizationalUnitId = unitId.Value,
                        AssignedAtUtc = DateTime.UtcNow
                    });
                }
                await db.SaveChangesAsync();
            }

            var client = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(client, username);
            return (userId, username, client);
        }

        [Fact]
        public async Task Scenarios_A_B_C_D_E_And_All16Colleges_EnforceStrictSingleCollegeIsolation_AndPreventIdor()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            Assert.NotNull(overview);

            var unitByCode = overview!.Entities.ToDictionary(e => e.Code, e => e.UnitId);

            // Create audits & submission requests in FAC_ARTS and FAC_PHARMACY
            var artsAudit = await (await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = unitByCode["FAC_ARTS"],
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(1),
                EndDate = DateTime.UtcNow.AddDays(10),
                IdempotencyKey = $"V205B_ARTS_{Guid.NewGuid():N}"
            })).Content.ReadFromJsonAsync<AuditItemDto>();

            var pharmAudit = await (await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = unitByCode["FAC_PHARMACY"],
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(1),
                EndDate = DateTime.UtcNow.AddDays(10),
                IdempotencyKey = $"V205B_PHARM_{Guid.NewGuid():N}"
            })).Content.ReadFromJsonAsync<AuditItemDto>();

            var artsSub = await (await qmClient.PostAsJsonAsync("/api/v1/submissions", new CreateSubmissionRequestDto
            {
                AuditId = artsAudit!.Id,
                Title = "FAC_ARTS Evidence Package",
                Description = "Scoped to FAC_ARTS"
            })).Content.ReadFromJsonAsync<SubmissionRequestDetailDto>();

            var pharmSub = await (await qmClient.PostAsJsonAsync("/api/v1/submissions", new CreateSubmissionRequestDto
            {
                AuditId = pharmAudit!.Id,
                Title = "FAC_PHARMACY Secret Package",
                Description = "Scoped to FAC_PHARMACY"
            })).Content.ReadFromJsonAsync<SubmissionRequestDetailDto>();

            // Scenario A: FAC_ARTS rep accesses FAC_ARTS
            var (_, _, artsRep) = await CreateAndAuthenticateRepAsync(unitByCode["FAC_ARTS"]);
            Assert.Equal(HttpStatusCode.OK, (await artsRep.GetAsync("/api/v1/checklist/entities/FAC_ARTS/guide")).StatusCode);
            var artsList = await artsRep.GetFromJsonAsync<List<SubmissionRequestSummaryDto>>("/api/v1/submissions");
            Assert.NotNull(artsList);
            Assert.All(artsList!, r => Assert.Equal("FAC_ARTS", r.UnitCode));
            Assert.Contains(artsList!, r => r.Id == artsSub!.Request.Id);
            Assert.DoesNotContain(artsList!, r => r.Id == pharmSub!.Request.Id); // Scenario E: zero query leakage

            // Scenario B, C, D: FAC_ARTS rep blocked from FAC_PHARMACY, FAC_NURSING, FAC_IT, FAC_GRADUATE_STUDIES, FAC_TECHNICAL_COLLEGE, HEALTH_CENTER, LIBRARY
            foreach (var otherCode in All16Colleges.Where(c => c != "FAC_ARTS").Concat(new[] { "HEALTH_CENTER", "LIBRARY" }))
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await artsRep.GetAsync($"/api/v1/checklist/entities/{otherCode}/guide")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await artsRep.GetAsync($"/api/v1/submissions?unitId={unitByCode[otherCode]}")).StatusCode);
            }

            // Scenario D: Direct IDOR on FAC_PHARMACY submission ID & draft mutation
            Assert.Equal(HttpStatusCode.Forbidden, (await artsRep.GetAsync($"/api/v1/submissions/{pharmSub!.Request.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await artsRep.PutAsJsonAsync($"/api/v1/submissions/{pharmSub.Request.Id}/draft", new SaveSubmissionDraftDto
            {
                ExecutiveSummary = "IDOR attempt",
                ExpectedVersionToken = pharmSub.Request.LatestRevisionNumber
            })).StatusCode);

            // Scenario K: Unauthorized role escalation to QM endpoints
            Assert.Equal(HttpStatusCode.Forbidden, (await artsRep.GetAsync("/api/v1/dashboard/v2/overview")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await artsRep.GetAsync("/api/v1/unit-representatives")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await artsRep.PostAsJsonAsync("/api/v1/unit-representatives/assign", new AssignUnitRepresentativeRequest
            {
                UserId = Guid.NewGuid(),
                OrganizationalUnitId = unitByCode["FAC_PHARMACY"]
            })).StatusCode);
        }

        [Fact]
        public async Task Scenario_F_G_H_I_K_RepresentativeLifecycle_MultiAssignment_Replacement_Revocation_And_History()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var unitByCode = overview!.Entities.ToDictionary(e => e.Code, e => e.UnitId);

            // Create two active candidate users without assignments
            var (user1Id, user1Username) = await CreateCandidateUserAsync();
            var (user2Id, user2Username) = await CreateCandidateUserAsync();

            // QM assigns user1 to FAC_ARTS
            var assign1Resp = await qmClient.PostAsJsonAsync("/api/v1/unit-representatives/assign", new AssignUnitRepresentativeRequest
            {
                UserId = user1Id,
                OrganizationalUnitId = unitByCode["FAC_ARTS"]
            });
            Assert.Equal(HttpStatusCode.Created, assign1Resp.StatusCode);
            var assign1 = await assign1Resp.Content.ReadFromJsonAsync<UnitRepresentativeAssignmentDto>();

            var user1Client = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(user1Client, user1Username);

            // Duplicate active assignment must be rejected (409 Conflict)
            var dupResp = await qmClient.PostAsJsonAsync("/api/v1/unit-representatives/assign", new AssignUnitRepresentativeRequest
            {
                UserId = user1Id,
                OrganizationalUnitId = unitByCode["FAC_ARTS"]
            });
            Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

            // Scenario I: Non-operational unit (Presidency) assignment must be rejected (400)
            var presidencyId = Guid.Parse("11111111-1111-1111-1111-111111111111");
            Assert.Equal(HttpStatusCode.BadRequest, (await qmClient.PostAsJsonAsync("/api/v1/unit-representatives/assign", new AssignUnitRepresentativeRequest
            {
                UserId = user1Id,
                OrganizationalUnitId = presidencyId
            })).StatusCode);

            // Scenario F: Explicitly assign user1 to FAC_SCIENCE as well -> accesses both FAC_ARTS & FAC_SCIENCE, NOT FAC_IT
            var assignSciResp = await qmClient.PostAsJsonAsync("/api/v1/unit-representatives/assign", new AssignUnitRepresentativeRequest
            {
                UserId = user1Id,
                OrganizationalUnitId = unitByCode["FAC_SCIENCE"]
            });
            Assert.Equal(HttpStatusCode.Created, assignSciResp.StatusCode);
            var assignSci = await assignSciResp.Content.ReadFromJsonAsync<UnitRepresentativeAssignmentDto>();

            Assert.Equal(HttpStatusCode.OK, (await user1Client.GetAsync("/api/v1/checklist/entities/FAC_ARTS/guide")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await user1Client.GetAsync("/api/v1/checklist/entities/FAC_SCIENCE/guide")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await user1Client.GetAsync("/api/v1/checklist/entities/FAC_IT/guide")).StatusCode);

            // Scenario G: Revoke user1's FAC_SCIENCE assignment -> immediate loss of access even with existing JWT, history preserved
            var revokeSciResp = await qmClient.PostAsJsonAsync("/api/v1/unit-representatives/revoke", new RevokeUnitRepresentativeRequest
            {
                AssignmentId = assignSci!.Id
            });
            Assert.Equal(HttpStatusCode.OK, revokeSciResp.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await user1Client.GetAsync("/api/v1/checklist/entities/FAC_SCIENCE/guide")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await user1Client.GetAsync("/api/v1/checklist/entities/FAC_ARTS/guide")).StatusCode);

            // Scenario H: QM replaces user1 with user2 on FAC_ARTS -> user1 immediately loses access, user2 gains access, history preserved
            var replaceResp = await qmClient.PostAsJsonAsync("/api/v1/unit-representatives/replace", new AssignUnitRepresentativeRequest
            {
                UserId = user2Id,
                OrganizationalUnitId = unitByCode["FAC_ARTS"]
            });
            Assert.Equal(HttpStatusCode.OK, replaceResp.StatusCode);

            var user2Client = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(user2Client, user2Username);

            Assert.Equal(HttpStatusCode.Forbidden, (await user1Client.GetAsync("/api/v1/checklist/entities/FAC_ARTS/guide")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await user2Client.GetAsync("/api/v1/checklist/entities/FAC_ARTS/guide")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await user2Client.GetAsync("/api/v1/checklist/entities/FAC_PHARMACY/guide")).StatusCode);

            var history = await qmClient.GetFromJsonAsync<List<UnitRepresentativeAssignmentDto>>($"/api/v1/unit-representatives/history?unitId={unitByCode["FAC_ARTS"]}");
            Assert.NotNull(history);
            Assert.Contains(history!, h => h.Id == assign1!.Id && !h.IsActive && h.RevokedAtUtc != null);
            Assert.Contains(history!, h => h.UserId == user2Id && h.IsActive && h.RevokedAtUtc == null);
        }

        [Fact]
        public async Task Scenario_L_HealthCenterRep_RemainsExclusivelyScopedToHealthCenter()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var unitByCode = overview!.Entities.ToDictionary(e => e.Code, e => e.UnitId);

            var (_, _, hcRep) = await CreateAndAuthenticateRepAsync(unitByCode["HEALTH_CENTER"], CallerAccessContext.HealthCenterRepRole);
            Assert.Equal(HttpStatusCode.OK, (await hcRep.GetAsync("/api/v1/checklist/entities/HEALTH_CENTER/guide")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcRep.GetAsync("/api/v1/checklist/entities/LIBRARY/guide")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcRep.GetAsync("/api/v1/checklist/entities/FAC_ARTS/guide")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcRep.GetAsync($"/api/v1/submissions?unitId={unitByCode["LIBRARY"]}")).StatusCode);
        }

        [Fact]
        public async Task Scenario_M_Policies_AreUniversityWideForQm_AndStrictlyUnitScopedForRepresentatives()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var unitByCode = overview!.Entities.ToDictionary(e => e.Code, e => e.UnitId);

            var itCode = $"POL-IT-{Guid.NewGuid():N}"[..16];
            var libCode = $"POL-LIB-{Guid.NewGuid():N}"[..16];

            var createItResp = await qmClient.PostAsJsonAsync("/api/v1/policies", new SavePolicyRequest
            {
                PolicyCode = itCode,
                TitleAr = "سياسة كلية تكنولوجيا المعلومات",
                TitleEn = "IT Faculty Policy",
                Category = "QualityPolicy",
                UnitCode = "FAC_IT",
                Version = "1.0",
                Status = "Active",
                SummaryAr = "ملخص سياسة تكنولوجيا المعلومات",
                SummaryEn = "IT policy summary"
            });
            Assert.Equal(HttpStatusCode.Created, createItResp.StatusCode);

            var createLibResp = await qmClient.PostAsJsonAsync("/api/v1/policies", new SavePolicyRequest
            {
                PolicyCode = libCode,
                TitleAr = "سياسة المكتبة الجامعية",
                TitleEn = "Library Policy",
                Category = "Procedure",
                UnitCode = "LIBRARY",
                Version = "1.0",
                Status = "Active",
                SummaryAr = "ملخص سياسة المكتبة",
                SummaryEn = "Library policy summary"
            });
            Assert.Equal(HttpStatusCode.Created, createLibResp.StatusCode);

            var qmItFiltered = await qmClient.GetFromJsonAsync<List<PolicyDto>>("/api/v1/policies?unitCode=FAC_IT");
            Assert.NotNull(qmItFiltered);
            Assert.Contains(qmItFiltered!, p => p.PolicyCode == itCode && p.UnitCode == "FAC_IT");
            Assert.DoesNotContain(qmItFiltered!, p => p.PolicyCode == libCode);

            var qmLibFiltered = await qmClient.GetFromJsonAsync<List<PolicyDto>>("/api/v1/policies?unitCode=LIBRARY");
            Assert.NotNull(qmLibFiltered);
            Assert.Contains(qmLibFiltered!, p => p.PolicyCode == libCode && p.UnitCode == "LIBRARY");
            Assert.DoesNotContain(qmLibFiltered!, p => p.PolicyCode == itCode);

            // Unit submission representatives remain strictly scoped to submissions/guides and get 403 on /api/v1/policies
            var (_, _, itRep) = await CreateAndAuthenticateRepAsync(unitByCode["FAC_IT"]);
            Assert.Equal(HttpStatusCode.Forbidden, (await itRep.GetAsync("/api/v1/policies?unitCode=FAC_IT")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await itRep.GetAsync("/api/v1/policies?unitCode=LIBRARY")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await itRep.PostAsJsonAsync("/api/v1/policies", new SavePolicyRequest
            {
                PolicyCode = $"POL-UNAUTH-{Guid.NewGuid():N}"[..16],
                TitleAr = "محاولة غير مصرح بها",
                UnitCode = "FAC_IT",
                Version = "1.0",
                Status = "Active",
                SummaryAr = "غير مصرح"
            })).StatusCode);
        }

        [Fact]
        public async Task Scenario_N_CrossUnitPolicyToAuditLink_IsRejected_With403()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var unitByCode = overview!.Entities.ToDictionary(e => e.Code, e => e.UnitId);

            var itPolicyResp = await qmClient.PostAsJsonAsync("/api/v1/policies", new SavePolicyRequest
            {
                PolicyCode = $"POL-LINK-IT-{Guid.NewGuid():N}"[..16],
                TitleAr = "سياسة ربط كلية تكنولوجيا المعلومات",
                TitleEn = "IT Policy Link Scope",
                Category = "QualityPolicy",
                UnitCode = "FAC_IT",
                Version = "1.0",
                Status = "Active",
                SummaryAr = "ملخص"
            });
            Assert.Equal(HttpStatusCode.Created, itPolicyResp.StatusCode);
            var itPolicy = await itPolicyResp.Content.ReadFromJsonAsync<PolicyDetailDto>();

            var itAudit = await (await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = unitByCode["FAC_IT"],
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(1),
                EndDate = DateTime.UtcNow.AddDays(10),
                IdempotencyKey = $"V209_IT_{Guid.NewGuid():N}"
            })).Content.ReadFromJsonAsync<AuditItemDto>();

            var libAudit = await (await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = unitByCode["LIBRARY"],
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(1),
                EndDate = DateTime.UtcNow.AddDays(10),
                IdempotencyKey = $"V209_LIB_{Guid.NewGuid():N}"
            })).Content.ReadFromJsonAsync<AuditItemDto>();

            // Same-unit link succeeds
            var sameUnitLink = await qmClient.PostAsJsonAsync($"/api/v1/policies/{itPolicy!.Id}/links/audits", new LinkPolicyAuditRequest
            {
                AuditId = itAudit!.Id,
                Notes = "Same-unit link"
            });
            Assert.Equal(HttpStatusCode.OK, sameUnitLink.StatusCode);

            // Cross-unit link (FAC_IT policy -> LIBRARY audit) is rejected with 403 Forbidden
            var crossUnitLink = await qmClient.PostAsJsonAsync($"/api/v1/policies/{itPolicy.Id}/links/audits", new LinkPolicyAuditRequest
            {
                AuditId = libAudit!.Id,
                Notes = "Cross-unit attempt"
            });
            Assert.Equal(HttpStatusCode.Forbidden, crossUnitLink.StatusCode);
        }

        [Fact]
        public async Task Scenario_O_All23OperationalEntities_EnforceExactIdentityAndCrossEntityIsolation()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            Assert.NotNull(overview);
            Assert.Equal(23, overview!.Entities.Count);

            var allAdminService = new[]
            {
                "HEALTH_CENTER", "LIBRARY", "COMPUTER_CENTER", "ADMISSIONS_REGISTRATION",
                "PROCUREMENT", "SCIENTIFIC_RESEARCH", "PRESIDENCY_DIWAN"
            };
            var all23 = All16Colleges.Concat(allAdminService).ToArray();
            Assert.Equal(23, all23.Length);

            foreach (var code in all23)
            {
                var entity = overview.Entities.FirstOrDefault(e => e.Code == code);
                Assert.NotNull(entity);
                var guideResp = await qmClient.GetAsync($"/api/v1/checklist/entities/{code}/guide");
                Assert.Equal(HttpStatusCode.OK, guideResp.StatusCode);
            }

            // Explicitly verify LIBRARY vs PROCUREMENT and PROCUREMENT vs HEALTH_CENTER isolation
            var unitByCode = overview.Entities.ToDictionary(e => e.Code, e => e.UnitId);
            var (_, _, libRep) = await CreateAndAuthenticateRepAsync(unitByCode["LIBRARY"]);
            Assert.Equal(HttpStatusCode.OK, (await libRep.GetAsync("/api/v1/checklist/entities/LIBRARY/guide")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await libRep.GetAsync("/api/v1/checklist/entities/PROCUREMENT/guide")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await libRep.GetAsync($"/api/v1/submissions?unitId={unitByCode["PROCUREMENT"]}")).StatusCode);

            var (_, _, procRep) = await CreateAndAuthenticateRepAsync(unitByCode["PROCUREMENT"]);
            Assert.Equal(HttpStatusCode.OK, (await procRep.GetAsync("/api/v1/checklist/entities/PROCUREMENT/guide")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await procRep.GetAsync("/api/v1/checklist/entities/HEALTH_CENTER/guide")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await procRep.GetAsync($"/api/v1/submissions?unitId={unitByCode["HEALTH_CENTER"]}")).StatusCode);
        }

        private async Task<SubmissionRequestDetailDto> CreateUnitSubmissionRequestAsync(HttpClient qmClient, Guid unitId, string title)
        {
            var auditResp = await qmClient.PostAsJsonAsync("/api/v1/audits", new CreateAuditRequest
            {
                OrganizationalUnitId = unitId,
                IsoStandardId = Iso9001StandardId,
                StartDate = DateTime.UtcNow.AddDays(1),
                EndDate = DateTime.UtcNow.AddDays(10),
                IdempotencyKey = $"V2091_AUD_{Guid.NewGuid():N}"
            });
            Assert.Equal(HttpStatusCode.Created, auditResp.StatusCode);
            var audit = await auditResp.Content.ReadFromJsonAsync<AuditItemDto>();

            var subResp = await qmClient.PostAsJsonAsync("/api/v1/submissions", new CreateSubmissionRequestDto
            {
                AuditId = audit!.Id,
                Title = title,
                Description = $"Isolated submission request for {unitId}"
            });
            Assert.True(subResp.IsSuccessStatusCode);
            return (await subResp.Content.ReadFromJsonAsync<SubmissionRequestDetailDto>())!;
        }

        private static MultipartFormDataContent CreatePdfUploadContent(string fileName = "evidence.pdf")
        {
            var form = new MultipartFormDataContent();
            var bytes = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj\n<<>>\nendobj\ntrailer\n<<>>\n%%EOF");
            var fileContent = new ByteArrayContent(bytes);
            fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
            form.Add(fileContent, "file", fileName);
            form.Add(new StringContent("Test attachment"), "description");
            return form;
        }

        [Fact]
        public async Task Scenario_P_V1HealthCenterRep_SubmissionEventsRecordHealthCenterRepRole()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var hcUnitId = overview!.Entities.First(e => e.Code == "HEALTH_CENTER").UnitId;

            var sub = await CreateUnitSubmissionRequestAsync(qmClient, hcUnitId, "HC Actor Attribution");
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var activeHcReps = await db.UserRoleAssignments
                    .Where(a => a.RoleName == CallerAccessContext.HealthCenterRepRole && a.RevokedAtUtc == null)
                    .ToListAsync();
                foreach (var a in activeHcReps)
                {
                    a.RevokedAtUtc = DateTime.UtcNow;
                }
                await db.SaveChangesAsync();
            }
            var (hcUserId, _, hcRep) = await CreateAndAuthenticateRepAsync(hcUnitId, CallerAccessContext.HealthCenterRepRole);

            var draftResp = await hcRep.PutAsJsonAsync($"/api/v1/submissions/{sub.Request.Id}/draft", new
            {
                executiveSummary = "HC Draft Summary",
                expectedVersionToken = sub.Request.VersionToken
            });
            Assert.Equal(HttpStatusCode.OK, draftResp.StatusCode);

            using var uploadContent = CreatePdfUploadContent("hc-evidence.pdf");
            var uploadResp = await hcRep.PostAsync($"/api/v1/submissions/{sub.Request.Id}/attachments", uploadContent);
            Assert.True(uploadResp.IsSuccessStatusCode);

            var detailAfterUpload = await hcRep.GetFromJsonAsync<SubmissionRequestDetailDto>($"/api/v1/submissions/{sub.Request.Id}");
            var submitResp = await hcRep.PostAsJsonAsync($"/api/v1/submissions/{sub.Request.Id}/submit", new
            {
                executiveSummary = "HC Final Summary",
                expectedVersionToken = detailAfterUpload!.Request.VersionToken,
                idempotencyKey = $"HC_SUB_{Guid.NewGuid():N}"
            });
            Assert.Equal(HttpStatusCode.OK, submitResp.StatusCode);
            var submitted = await submitResp.Content.ReadFromJsonAsync<SubmissionRequestDetailDto>();

            var repEvents = submitted!.Events.Where(e => e.ActorUserId == hcUserId).ToList();
            Assert.Equal(3, repEvents.Count);
            Assert.All(repEvents, e =>
            {
                Assert.Equal(CallerAccessContext.HealthCenterRepRole, e.ActorRole);
                Assert.Equal(1, e.RevisionNumber);
            });
        }

        [Fact]
        public async Task Scenario_Q_V2UnitRep_SubmissionEventsRecordUnitRepresentativeRole()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var itUnitId = overview!.Entities.First(e => e.Code == "FAC_IT").UnitId;

            var sub = await CreateUnitSubmissionRequestAsync(qmClient, itUnitId, "FAC_IT Actor Attribution");
            var (itUserId, _, itRep) = await CreateAndAuthenticateRepAsync(itUnitId, CallerAccessContext.UnitRepRole);

            var draftResp = await itRep.PutAsJsonAsync($"/api/v1/submissions/{sub.Request.Id}/draft", new
            {
                executiveSummary = "FAC_IT Draft Summary",
                expectedVersionToken = sub.Request.VersionToken
            });
            Assert.Equal(HttpStatusCode.OK, draftResp.StatusCode);

            using var uploadContent = CreatePdfUploadContent("it-evidence.pdf");
            var uploadResp = await itRep.PostAsync($"/api/v1/submissions/{sub.Request.Id}/attachments", uploadContent);
            Assert.True(uploadResp.IsSuccessStatusCode);

            var detailAfterUpload = await itRep.GetFromJsonAsync<SubmissionRequestDetailDto>($"/api/v1/submissions/{sub.Request.Id}");
            var submitResp = await itRep.PostAsJsonAsync($"/api/v1/submissions/{sub.Request.Id}/submit", new
            {
                executiveSummary = "FAC_IT Final Summary",
                expectedVersionToken = detailAfterUpload!.Request.VersionToken,
                idempotencyKey = $"IT_SUB_{Guid.NewGuid():N}"
            });
            Assert.Equal(HttpStatusCode.OK, submitResp.StatusCode);
            var submitted = await submitResp.Content.ReadFromJsonAsync<SubmissionRequestDetailDto>();

            Assert.Equal(itUnitId, submitted!.Request.OrganizationalUnitId);
            var repEvents = submitted.Events.Where(e => e.ActorUserId == itUserId).ToList();
            Assert.Equal(3, repEvents.Count);
            Assert.All(repEvents, e =>
            {
                Assert.Equal(CallerAccessContext.UnitRepRole, e.ActorRole);
                Assert.NotEqual(CallerAccessContext.HealthCenterRepRole, e.ActorRole);
                Assert.Equal(1, e.RevisionNumber);
            });
        }

        [Fact]
        public async Task Scenario_R_CrossUnitSubmissionMutation_IsRejected_With403_AndWritesNoEvent()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var unitByCode = overview!.Entities.ToDictionary(e => e.Code, e => e.UnitId);

            var libSub = await CreateUnitSubmissionRequestAsync(qmClient, unitByCode["LIBRARY"], "LIBRARY Protected Request");
            var (_, _, itRep) = await CreateAndAuthenticateRepAsync(unitByCode["FAC_IT"], CallerAccessContext.UnitRepRole);

            Assert.Equal(HttpStatusCode.Forbidden, (await itRep.GetAsync($"/api/v1/submissions/{libSub.Request.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await itRep.PutAsJsonAsync($"/api/v1/submissions/{libSub.Request.Id}/draft", new
            {
                executiveSummary = "Cross-unit mutation attempt",
                expectedVersionToken = libSub.Request.VersionToken
            })).StatusCode);

            using var uploadContent = CreatePdfUploadContent("cross-unit.pdf");
            Assert.Equal(HttpStatusCode.Forbidden, (await itRep.PostAsync($"/api/v1/submissions/{libSub.Request.Id}/attachments", uploadContent)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await itRep.PostAsJsonAsync($"/api/v1/submissions/{libSub.Request.Id}/submit", new
            {
                executiveSummary = "Cross-unit submit attempt",
                expectedVersionToken = libSub.Request.VersionToken
            })).StatusCode);

            var libDetail = await qmClient.GetFromJsonAsync<SubmissionRequestDetailDto>($"/api/v1/submissions/{libSub.Request.Id}");
            Assert.Equal("Requested", libDetail!.Request.Status);
            Assert.Single(libDetail.Events);
        }

        [Fact]
        public async Task Scenario_S_InvalidOrAmbiguousRepAssignment_IsRejected_WithoutHealthCenterFallback()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var unitByCode = overview!.Entities.ToDictionary(e => e.Code, e => e.UnitId);

            var itSub = await CreateUnitSubmissionRequestAsync(qmClient, unitByCode["FAC_IT"], "Invalid Assignment Guard");
            var hcSub = await CreateUnitSubmissionRequestAsync(qmClient, unitByCode["HEALTH_CENTER"], "Ambiguous HC Guard");

            // 1. Storage integrity rejects ROLE_HEALTH_CENTER_REP assigned to non-HC unit (FAC_IT)
            await Assert.ThrowsAsync<ZU.IsoSystem.Api.Infrastructure.JsonStorage.JsonStorageConstraintException>(async () =>
            {
                await CreateAndAuthenticateRepAsync(unitByCode["FAC_IT"], CallerAccessContext.HealthCenterRepRole);
            });

            // 2. Revoked assignment -> rejected
            var (revokedUserId, _, revokedRep) = await CreateAndAuthenticateRepAsync(unitByCode["FAC_IT"], CallerAccessContext.UnitRepRole);
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var assignment = await db.UserRoleAssignments.FirstAsync(a => a.UserId == revokedUserId);
                assignment.RevokedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.Forbidden, (await revokedRep.PutAsJsonAsync($"/api/v1/submissions/{itSub.Request.Id}/draft", new
            {
                executiveSummary = "Revoked rep attempt",
                expectedVersionToken = itSub.Request.VersionToken
            })).StatusCode);

            // 3. Inactive user -> rejected
            var (inactiveUserId, _, inactiveRep) = await CreateAndAuthenticateRepAsync(unitByCode["FAC_IT"], CallerAccessContext.UnitRepRole);
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var user = await db.Users.FirstAsync(u => u.Id == inactiveUserId);
                user.IsActive = false;
                await db.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.Forbidden, (await inactiveRep.PutAsJsonAsync($"/api/v1/submissions/{itSub.Request.Id}/draft", new
            {
                executiveSummary = "Inactive user attempt",
                expectedVersionToken = itSub.Request.VersionToken
            })).StatusCode);

            // 4. Ambiguous dual rep assignment on HEALTH_CENTER -> rejected cleanly
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var activeHcReps = await db.UserRoleAssignments
                    .Where(a => a.RoleName == CallerAccessContext.HealthCenterRepRole && a.RevokedAtUtc == null)
                    .ToListAsync();
                foreach (var a in activeHcReps)
                {
                    a.RevokedAtUtc = DateTime.UtcNow;
                }
                await db.SaveChangesAsync();
            }
            var (ambUserId, _, ambRep) = await CreateAndAuthenticateRepAsync(unitByCode["HEALTH_CENTER"], CallerAccessContext.HealthCenterRepRole);
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = ambUserId,
                    RoleName = CallerAccessContext.UnitRepRole,
                    OrganizationalUnitId = unitByCode["HEALTH_CENTER"],
                    AssignedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.Forbidden, (await ambRep.PutAsJsonAsync($"/api/v1/submissions/{hcSub.Request.Id}/draft", new
            {
                executiveSummary = "Ambiguous dual-role attempt",
                expectedVersionToken = hcSub.Request.VersionToken
            })).StatusCode);
        }

        [Fact]
        public async Task Scenario_T_All23OperationalEntities_ExecuteSubmissionAndActorRoleMatrix()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            Assert.Equal(23, overview!.Entities.Count);

            var unitByCode = overview.Entities.ToDictionary(e => e.Code, e => e.UnitId);
            foreach (var entity in overview.Entities)
            {
                var expectedRole = string.Equals(entity.Code, "HEALTH_CENTER", StringComparison.OrdinalIgnoreCase)
                    ? CallerAccessContext.HealthCenterRepRole
                    : CallerAccessContext.UnitRepRole;

                if (expectedRole == CallerAccessContext.HealthCenterRepRole)
                {
                    using var scope = _factory.Services.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                    var activeHcReps = await db.UserRoleAssignments
                        .Where(a => a.RoleName == CallerAccessContext.HealthCenterRepRole && a.RevokedAtUtc == null)
                        .ToListAsync();
                    foreach (var a in activeHcReps)
                    {
                        a.RevokedAtUtc = DateTime.UtcNow;
                    }
                    await db.SaveChangesAsync();
                }

                var sub = await CreateUnitSubmissionRequestAsync(qmClient, entity.UnitId, $"Matrix-{entity.Code}");
                var (repUserId, _, repClient) = await CreateAndAuthenticateRepAsync(entity.UnitId, expectedRole);

                // Own guide & submissions list succeed
                Assert.Equal(HttpStatusCode.OK, (await repClient.GetAsync($"/api/v1/checklist/entities/{entity.Code}/guide")).StatusCode);
                var listResp = await repClient.GetAsync($"/api/v1/submissions?unitId={entity.UnitId}");
                Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);

                // Draft save + submit succeed and persist exact ActorRole
                var draftResp = await repClient.PutAsJsonAsync($"/api/v1/submissions/{sub.Request.Id}/draft", new
                {
                    executiveSummary = $"Draft for {entity.Code}",
                    expectedVersionToken = sub.Request.VersionToken
                });
                Assert.Equal(HttpStatusCode.OK, draftResp.StatusCode);
                var afterDraft = await draftResp.Content.ReadFromJsonAsync<SubmissionRequestDetailDto>();

                var submitResp = await repClient.PostAsJsonAsync($"/api/v1/submissions/{sub.Request.Id}/submit", new
                {
                    executiveSummary = $"Submit for {entity.Code}",
                    expectedVersionToken = afterDraft!.Request.VersionToken,
                    idempotencyKey = $"MTX_{entity.Code}_{Guid.NewGuid():N}"
                });
                Assert.Equal(HttpStatusCode.OK, submitResp.StatusCode);
                var submitted = await submitResp.Content.ReadFromJsonAsync<SubmissionRequestDetailDto>();

                var repEvents = submitted!.Events.Where(e => e.ActorUserId == repUserId).ToList();
                Assert.Equal(2, repEvents.Count);
                Assert.All(repEvents, e => Assert.Equal(expectedRole, e.ActorRole));

                // Cross-entity access rejected with 403
                var otherCode = entity.Code == "FAC_IT" ? "FAC_ARTS" : "FAC_IT";
                Assert.Equal(HttpStatusCode.Forbidden, (await repClient.GetAsync($"/api/v1/submissions?unitId={unitByCode[otherCode]}")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await repClient.GetAsync($"/api/v1/checklist/entities/{otherCode}/guide")).StatusCode);
            }
        }

        [Fact]
        public async Task Scenario_U_V1HealthCenterRep_AttachmentRemoval_RecordsHealthCenterRepRole()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var hcUnitId = overview!.Entities.First(e => e.Code == "HEALTH_CENTER").UnitId;

            var sub = await CreateUnitSubmissionRequestAsync(qmClient, hcUnitId, "HC Attachment Removal Attribution");
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var activeHcReps = await db.UserRoleAssignments
                    .Where(a => a.RoleName == CallerAccessContext.HealthCenterRepRole && a.RevokedAtUtc == null)
                    .ToListAsync();
                foreach (var a in activeHcReps)
                {
                    a.RevokedAtUtc = DateTime.UtcNow;
                }
                await db.SaveChangesAsync();
            }
            var (hcUserId, _, hcRep) = await CreateAndAuthenticateRepAsync(hcUnitId, CallerAccessContext.HealthCenterRepRole);

            var draftResp = await hcRep.PutAsJsonAsync($"/api/v1/submissions/{sub.Request.Id}/draft", new
            {
                executiveSummary = "HC Draft Before Removal",
                expectedVersionToken = sub.Request.VersionToken
            });
            Assert.Equal(HttpStatusCode.OK, draftResp.StatusCode);

            using var uploadContent = CreatePdfUploadContent("hc-removable.pdf");
            var uploadResp = await hcRep.PostAsync($"/api/v1/submissions/{sub.Request.Id}/attachments", uploadContent);
            Assert.True(uploadResp.IsSuccessStatusCode);
            var uploaded = await uploadResp.Content.ReadFromJsonAsync<SubmissionAttachmentDto>();
            Assert.NotNull(uploaded);

            var deleteResp = await hcRep.DeleteAsync($"/api/v1/submissions/{sub.Request.Id}/attachments/{uploaded!.Id}");
            Assert.Equal(HttpStatusCode.OK, deleteResp.StatusCode);

            var reloaded = await hcRep.GetFromJsonAsync<SubmissionRequestDetailDto>($"/api/v1/submissions/{sub.Request.Id}");
            Assert.NotNull(reloaded);

            var uploadEvent = reloaded!.Events.FirstOrDefault(e => e.EventType == "AttachmentUploaded" && e.ActorUserId == hcUserId);
            var removeEvent = reloaded.Events.FirstOrDefault(e => e.EventType == "AttachmentRemoved" && e.ActorUserId == hcUserId);
            Assert.NotNull(uploadEvent);
            Assert.NotNull(removeEvent);
            Assert.Equal(CallerAccessContext.HealthCenterRepRole, uploadEvent!.ActorRole);
            Assert.Equal(CallerAccessContext.HealthCenterRepRole, removeEvent!.ActorRole);
            Assert.Equal(1, removeEvent.RevisionNumber);
            Assert.All(reloaded.Revisions.SelectMany(r => r.Attachments).Where(a => a.Id == uploaded.Id), a => Assert.True(a.IsRemoved));
        }

        [Fact]
        public async Task Scenario_V_V2UnitRep_AttachmentRemoval_RecordsUnitRepresentativeRole()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var itUnitId = overview!.Entities.First(e => e.Code == "FAC_IT").UnitId;

            var sub = await CreateUnitSubmissionRequestAsync(qmClient, itUnitId, "FAC_IT Attachment Removal Attribution");
            var (itUserId, _, itRep) = await CreateAndAuthenticateRepAsync(itUnitId, CallerAccessContext.UnitRepRole);

            var draftResp = await itRep.PutAsJsonAsync($"/api/v1/submissions/{sub.Request.Id}/draft", new
            {
                executiveSummary = "FAC_IT Draft Before Removal",
                expectedVersionToken = sub.Request.VersionToken
            });
            Assert.Equal(HttpStatusCode.OK, draftResp.StatusCode);

            using var uploadContent = CreatePdfUploadContent("it-removable.pdf");
            var uploadResp = await itRep.PostAsync($"/api/v1/submissions/{sub.Request.Id}/attachments", uploadContent);
            Assert.True(uploadResp.IsSuccessStatusCode);
            var uploaded = await uploadResp.Content.ReadFromJsonAsync<SubmissionAttachmentDto>();
            Assert.NotNull(uploaded);

            var deleteResp = await itRep.DeleteAsync($"/api/v1/submissions/{sub.Request.Id}/attachments/{uploaded!.Id}");
            Assert.Equal(HttpStatusCode.OK, deleteResp.StatusCode);

            var reloaded = await itRep.GetFromJsonAsync<SubmissionRequestDetailDto>($"/api/v1/submissions/{sub.Request.Id}");
            Assert.NotNull(reloaded);
            Assert.Equal(itUnitId, reloaded!.Request.OrganizationalUnitId);

            var uploadEvent = reloaded.Events.FirstOrDefault(e => e.EventType == "AttachmentUploaded" && e.ActorUserId == itUserId);
            var removeEvent = reloaded.Events.FirstOrDefault(e => e.EventType == "AttachmentRemoved" && e.ActorUserId == itUserId);
            Assert.NotNull(uploadEvent);
            Assert.NotNull(removeEvent);
            Assert.Equal(CallerAccessContext.UnitRepRole, uploadEvent!.ActorRole);
            Assert.Equal(CallerAccessContext.UnitRepRole, removeEvent!.ActorRole);
            Assert.NotEqual(CallerAccessContext.HealthCenterRepRole, removeEvent.ActorRole);
            Assert.Equal(1, removeEvent.RevisionNumber);
            Assert.All(reloaded.Revisions.SelectMany(r => r.Attachments).Where(a => a.Id == uploaded.Id), a => Assert.True(a.IsRemoved));
        }

        [Fact]
        public async Task Scenario_W_CrossUnitAttachmentRemoval_IsRejected_With403_AndWritesNoEvent()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var unitByCode = overview!.Entities.ToDictionary(e => e.Code, e => e.UnitId);

            var libSub = await CreateUnitSubmissionRequestAsync(qmClient, unitByCode["LIBRARY"], "LIBRARY Protected Attachment");
            var (_, _, libRep) = await CreateAndAuthenticateRepAsync(unitByCode["LIBRARY"], CallerAccessContext.UnitRepRole);
            var (_, _, itRep) = await CreateAndAuthenticateRepAsync(unitByCode["FAC_IT"], CallerAccessContext.UnitRepRole);

            using var uploadContent = CreatePdfUploadContent("lib-protected.pdf");
            var uploadResp = await libRep.PostAsync($"/api/v1/submissions/{libSub.Request.Id}/attachments", uploadContent);
            Assert.True(uploadResp.IsSuccessStatusCode);
            var uploaded = await uploadResp.Content.ReadFromJsonAsync<SubmissionAttachmentDto>();

            var crossDelete = await itRep.DeleteAsync($"/api/v1/submissions/{libSub.Request.Id}/attachments/{uploaded!.Id}");
            Assert.Equal(HttpStatusCode.Forbidden, crossDelete.StatusCode);

            var reloaded = await qmClient.GetFromJsonAsync<SubmissionRequestDetailDto>($"/api/v1/submissions/{libSub.Request.Id}");
            Assert.DoesNotContain(reloaded!.Events, e => e.EventType == "AttachmentRemoved");
            var att = reloaded.Revisions.SelectMany(r => r.Attachments).First(a => a.Id == uploaded.Id);
            Assert.False(att.IsRemoved);
        }

        [Fact]
        public async Task Scenario_X_RevokedOrInvalidAssignment_CannotRemoveAttachment()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var itUnitId = overview!.Entities.First(e => e.Code == "FAC_IT").UnitId;

            var sub = await CreateUnitSubmissionRequestAsync(qmClient, itUnitId, "Revoked Attachment Removal Guard");
            var (itUserId, _, itRep) = await CreateAndAuthenticateRepAsync(itUnitId, CallerAccessContext.UnitRepRole);

            using var uploadContent = CreatePdfUploadContent("revoked-guard.pdf");
            var uploadResp = await itRep.PostAsync($"/api/v1/submissions/{sub.Request.Id}/attachments", uploadContent);
            Assert.True(uploadResp.IsSuccessStatusCode);
            var uploaded = await uploadResp.Content.ReadFromJsonAsync<SubmissionAttachmentDto>();

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var assignment = await db.UserRoleAssignments.FirstAsync(a => a.UserId == itUserId);
                assignment.RevokedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }

            var revokedDelete = await itRep.DeleteAsync($"/api/v1/submissions/{sub.Request.Id}/attachments/{uploaded!.Id}");
            Assert.Equal(HttpStatusCode.Forbidden, revokedDelete.StatusCode);

            var reloaded = await qmClient.GetFromJsonAsync<SubmissionRequestDetailDto>($"/api/v1/submissions/{sub.Request.Id}");
            Assert.DoesNotContain(reloaded!.Events, e => e.EventType == "AttachmentRemoved");
            var att = reloaded.Revisions.SelectMany(r => r.Attachments).First(a => a.Id == uploaded.Id);
            Assert.False(att.IsRemoved);
        }

        [Fact]
        public async Task Scenario_X2_InactiveUser_CannotRemoveAttachment()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var itUnitId = overview!.Entities.First(e => e.Code == "FAC_IT").UnitId;

            var sub = await CreateUnitSubmissionRequestAsync(qmClient, itUnitId, "Inactive User Attachment Removal Guard");
            var (itUserId, _, itRep) = await CreateAndAuthenticateRepAsync(itUnitId, CallerAccessContext.UnitRepRole);

            using var uploadContent = CreatePdfUploadContent("inactive-guard.pdf");
            var uploadResp = await itRep.PostAsync($"/api/v1/submissions/{sub.Request.Id}/attachments", uploadContent);
            Assert.True(uploadResp.IsSuccessStatusCode);
            var uploaded = await uploadResp.Content.ReadFromJsonAsync<SubmissionAttachmentDto>();
            Assert.NotNull(uploaded);
            Assert.False(uploaded!.IsRemoved);

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var user = await db.Users.FirstAsync(u => u.Id == itUserId);
                user.IsActive = false;
                await db.SaveChangesAsync();
            }

            var inactiveDelete = await itRep.DeleteAsync($"/api/v1/submissions/{sub.Request.Id}/attachments/{uploaded.Id}");
            Assert.Equal(HttpStatusCode.Forbidden, inactiveDelete.StatusCode);

            var reloaded = await qmClient.GetFromJsonAsync<SubmissionRequestDetailDto>($"/api/v1/submissions/{sub.Request.Id}");
            Assert.NotNull(reloaded);
            Assert.DoesNotContain(reloaded!.Events, e => e.EventType == "AttachmentRemoved");
            Assert.Contains(reloaded.Events, e => e.EventType == "AttachmentUploaded" && e.ActorUserId == itUserId);
            var att = reloaded.Revisions.SelectMany(r => r.Attachments).First(a => a.Id == uploaded.Id);
            Assert.False(att.IsRemoved);
        }

        [Fact]
        public async Task Scenario_Y_AmbiguousDualRoleAssignment_CannotRemoveAttachment()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            var hcUnitId = overview!.Entities.First(e => e.Code == "HEALTH_CENTER").UnitId;

            var hcSub = await CreateUnitSubmissionRequestAsync(qmClient, hcUnitId, "Ambiguous Dual-Role Attachment Removal Guard");

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var activeHcReps = await db.UserRoleAssignments
                    .Where(a => a.RoleName == CallerAccessContext.HealthCenterRepRole && a.RevokedAtUtc == null)
                    .ToListAsync();
                foreach (var a in activeHcReps)
                {
                    a.RevokedAtUtc = DateTime.UtcNow;
                }
                await db.SaveChangesAsync();
            }

            var (hcUserId, _, hcRep) = await CreateAndAuthenticateRepAsync(hcUnitId, CallerAccessContext.HealthCenterRepRole);

            var draftResp = await hcRep.PutAsJsonAsync($"/api/v1/submissions/{hcSub.Request.Id}/draft", new
            {
                executiveSummary = "HC Draft Before Ambiguous Role Conflict",
                expectedVersionToken = hcSub.Request.VersionToken
            });
            Assert.Equal(HttpStatusCode.OK, draftResp.StatusCode);

            using var uploadContent = CreatePdfUploadContent("hc-ambiguous-guard.pdf");
            var uploadResp = await hcRep.PostAsync($"/api/v1/submissions/{hcSub.Request.Id}/attachments", uploadContent);
            Assert.True(uploadResp.IsSuccessStatusCode);
            var uploaded = await uploadResp.Content.ReadFromJsonAsync<SubmissionAttachmentDto>();
            Assert.NotNull(uploaded);
            Assert.False(uploaded!.IsRemoved);

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = hcUserId,
                    RoleName = CallerAccessContext.UnitRepRole,
                    OrganizationalUnitId = hcUnitId,
                    AssignedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync();

                var activeRoles = await db.UserRoleAssignments
                    .Where(a => a.UserId == hcUserId && a.OrganizationalUnitId == hcUnitId && a.RevokedAtUtc == null)
                    .Select(a => a.RoleName)
                    .ToListAsync();
                Assert.Contains(CallerAccessContext.HealthCenterRepRole, activeRoles);
                Assert.Contains(CallerAccessContext.UnitRepRole, activeRoles);
            }

            var ambiguousDelete = await hcRep.DeleteAsync($"/api/v1/submissions/{hcSub.Request.Id}/attachments/{uploaded.Id}");
            Assert.Equal(HttpStatusCode.Forbidden, ambiguousDelete.StatusCode);

            var reloaded = await qmClient.GetFromJsonAsync<SubmissionRequestDetailDto>($"/api/v1/submissions/{hcSub.Request.Id}");
            Assert.NotNull(reloaded);
            Assert.Single(reloaded!.Revisions);
            Assert.DoesNotContain(reloaded.Events, e => e.EventType == "AttachmentRemoved");
            Assert.Contains(reloaded.Events, e => e.EventType == "AttachmentUploaded" && e.ActorUserId == hcUserId);
            var att = reloaded.Revisions.SelectMany(r => r.Attachments).First(a => a.Id == uploaded.Id);
            Assert.False(att.IsRemoved);
        }
    }
}
