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
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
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
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Services.Storage;
using ZU.IsoSystem.Api.Services.Validation;
using ZU.IsoSystem.Api.Tests.Infrastructure;

namespace ZU.IsoSystem.Api.Tests
{
    public class P2BSubmissionWorkflowTests : IDisposable
    {
        private readonly string _tempRoot;

        public P2BSubmissionWorkflowTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "zu_iso_p2b_unit_" + Guid.NewGuid().ToString("N"));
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
                new("username", "p2b.actor")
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

        private static IFormFile CreatePdfFormFile(string fileName = "hc-evidence.pdf", string body = "Sample health center SOP content")
        {
            var bytes = Encoding.UTF8.GetBytes($"%PDF-1.4\n1 0 obj\n<< /Type /Catalog /Note ({body}) >>\nendobj\n%%EOF\n");
            var stream = new MemoryStream(bytes);
            return new FormFile(stream, 0, bytes.Length, "file", fileName)
            {
                Headers = new HeaderDictionary(),
                ContentType = "application/pdf"
            };
        }

        private static IFormFile CreateBadFileFormFile(string fileName = "payload.exe")
        {
            var bytes = Encoding.UTF8.GetBytes("MZ_NOT_A_VALID_PDF");
            var stream = new MemoryStream(bytes);
            return new FormFile(stream, 0, bytes.Length, "file", fileName)
            {
                Headers = new HeaderDictionary(),
                ContentType = "application/octet-stream"
            };
        }

        private SubmissionService CreateService(InMemoryIsoDbContext db, ISubmissionAttachmentSecurityScanGateway? scanGateway = null)
        {
            var authz = new ResourceAuthorizationService(db);
            var storage = new LocalFileSystemStorageProvider(
                Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot }),
                NullLogger<LocalFileSystemStorageProvider>.Instance);
            var validator = new FileValidator(
                Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot, MaxFileSizeBytes = 10 * 1024 * 1024 }),
                NullLogger<FileValidator>.Instance);

            return new SubmissionService(
                db,
                authz,
                validator,
                storage,
                NullLogger<SubmissionService>.Instance,
                scanGateway);
        }

        private static void SeedScenarioWithActors(
            InMemoryIsoDbContext db,
            out Guid qmId,
            out Guid hcRepId,
            out Guid qoId,
            out Guid laId,
            out Guid hcUnitId,
            out Guid itUnitId,
            out Guid hcAuditId,
            out Guid itAuditId,
            out Guid closedHcAuditId)
        {
            db.SeedBasicHealthCenterScenario(out qmId, out hcUnitId, out var stdId, out _, out _, out _, out _);

            itUnitId = Guid.NewGuid();
            db.Store.OrganizationalUnits.Add(new OrganizationalUnit
            {
                Id = itUnitId,
                Code = "FAC_IT",
                NameAr = "كلية تكنولوجيا المعلومات",
                NameEn = "Faculty of IT",
                UnitType = "College",
                IsActive = true
            });

            hcRepId = Guid.NewGuid();
            qoId = Guid.NewGuid();
            laId = Guid.NewGuid();

            db.Store.Users.AddRange(new[]
            {
                new User { Id = hcRepId, Username = "hc.rep", Email = "hc.rep@zu.edu.jo", FullNameAr = "ممثل المركز الصحي", FullNameEn = "HC Representative", IsActive = true },
                new User { Id = qoId, Username = "hc.qo", Email = "hc.qo@zu.edu.jo", FullNameAr = "ضابط جودة", FullNameEn = "Quality Officer", IsActive = true },
                new User { Id = laId, Username = "hc.la", Email = "hc.la@zu.edu.jo", FullNameAr = "مدقق رئيس", FullNameEn = "Lead Auditor", IsActive = true }
            });

            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment { UserId = hcRepId, RoleName = CallerAccessContext.HealthCenterRepRole, OrganizationalUnitId = hcUnitId },
                new UserRoleAssignment { UserId = qoId, RoleName = "ROLE_QUALITY_OFFICER", OrganizationalUnitId = hcUnitId },
                new UserRoleAssignment { UserId = laId, RoleName = "ROLE_LEAD_AUDITOR" }
            });

            db.Store.QualityOfficerAppointments.Add(new QualityOfficerAppointment
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = hcUnitId,
                NewOfficerUserId = qoId,
                AppointedByUserId = qmId,
                AppointmentStatus = "Active",
                Reason = "Phase 2B test QO"
            });

            hcAuditId = Guid.NewGuid();
            itAuditId = Guid.NewGuid();
            closedHcAuditId = Guid.NewGuid();

            db.Store.Audits.AddRange(new[]
            {
                new Audit
                {
                    Id = hcAuditId,
                    OrganizationalUnitId = hcUnitId,
                    IsoStandardId = stdId,
                    CurrentStatus = "EvidenceCollection",
                    LeadAuditorUserId = laId,
                    StartDate = DateTime.UtcNow.AddDays(-5),
                    EndDate = DateTime.UtcNow.AddDays(30)
                },
                new Audit
                {
                    Id = itAuditId,
                    OrganizationalUnitId = itUnitId,
                    IsoStandardId = stdId,
                    CurrentStatus = "EvidenceCollection",
                    LeadAuditorUserId = laId,
                    StartDate = DateTime.UtcNow.AddDays(-5),
                    EndDate = DateTime.UtcNow.AddDays(30)
                },
                new Audit
                {
                    Id = closedHcAuditId,
                    OrganizationalUnitId = hcUnitId,
                    IsoStandardId = stdId,
                    CurrentStatus = "Closed",
                    LeadAuditorUserId = laId,
                    ClosedByUserId = qmId,
                    ClosedAtUtc = DateTime.UtcNow.AddDays(-2),
                    StartDate = DateTime.UtcNow.AddDays(-60),
                    EndDate = DateTime.UtcNow.AddDays(-2)
                }
            });

            db.Store.OfficialAuditReports.Add(new OfficialAuditReport
            {
                Id = Guid.NewGuid(),
                AuditId = hcAuditId,
                ReportNumber = "RPT-P2B-001",
                ReportStatus = "DraftPreview"
            });

            db.Store.FixupNavigations();
        }

        [Fact]
        public void P2B_MigrationAndRollbackSql_ArePresent_Transactional_AndLexicallySafe()
        {
            var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var migrationPath = Path.Combine(repoRoot, "database", "migrations", "P2B_HEALTH_CENTER_SUBMISSION_MIGRATION.sql");
            var rollbackPath = Path.Combine(repoRoot, "database", "migrations", "P2B_HEALTH_CENTER_SUBMISSION_ROLLBACK.sql");
            var prodVerifyPath = Path.Combine(repoRoot, "database", "production", "03_PRODUCTION_POST_MIGRATION_GRANTS_AND_VERIFY.sql");

            Assert.True(File.Exists(migrationPath), $"Missing P2B migration: {migrationPath}");
            Assert.True(File.Exists(rollbackPath), $"Missing P2B rollback: {rollbackPath}");
            Assert.True(File.Exists(prodVerifyPath), $"Missing production post-migration verify: {prodVerifyPath}");

            var migrationSql = File.ReadAllText(migrationPath, Encoding.UTF8);
            var rollbackSql = File.ReadAllText(rollbackPath, Encoding.UTF8);
            var prodVerifySql = File.ReadAllText(prodVerifyPath, Encoding.UTF8);

            SqlPayloadLexicalScanner.ScanAndValidate(migrationSql);
            SqlPayloadLexicalScanner.ScanAndValidate(rollbackSql);
            SqlPayloadLexicalScanner.ScanAndValidate(prodVerifySql);

            Assert.Contains("BEGIN;", migrationSql);
            Assert.Contains("COMMIT;", migrationSql);
            Assert.Contains("unit_submission_requests", migrationSql);
            Assert.Contains("unit_submission_revisions", migrationSql);
            Assert.Contains("unit_submission_attachments", migrationSql);
            Assert.Contains("unit_submission_attachment_scan_events", migrationSql);
            Assert.Contains("unit_submission_events", migrationSql);
            Assert.Contains("fn_record_submission_attachment_security_scan", migrationSql);
            Assert.Contains("P2B_HEALTH_CENTER_UNIT_REQUIRED", migrationSql);
            Assert.Contains("P2B_SUBMITTED_REVISION_IMMUTABLE", migrationSql);

            Assert.Contains("BEGIN;", rollbackSql);
            Assert.Contains("COMMIT;", rollbackSql);
            Assert.Contains("DROP TABLE IF EXISTS public.unit_submission_events;", rollbackSql);
            Assert.Contains("DROP TABLE IF EXISTS public.unit_submission_requests;", rollbackSql);

            Assert.Contains("Expected 52 base tables", prodVerifySql);
            Assert.Contains("unit_submission_requests", prodVerifySql);
            Assert.Contains("health_center_rep_assignments", prodVerifySql);
        }

        [Fact]
        public async Task P2B_HttpAuthorization_EnforcesStrictRoleSeparation_Revocation_Deactivation_AndStaleJwt()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            SeedScenarioWithActors(
                db, out var qmId, out var hcRepId, out var qoId, out var laId,
                out var hcUnitId, out var itUnitId, out var hcAuditId, out _, out _);

            var revokedRepId = Guid.NewGuid();
            var inactiveRepId = Guid.NewGuid();
            var wrongUnitRepId = Guid.NewGuid();

            db.Store.Users.AddRange(new[]
            {
                new User { Id = revokedRepId, Username = "rep.revoked", Email = "rev@zu.edu.jo", FullNameAr = "مسحوب", FullNameEn = "Revoked", IsActive = true },
                new User { Id = inactiveRepId, Username = "rep.inactive", Email = "inact@zu.edu.jo", FullNameAr = "معطل", FullNameEn = "Inactive", IsActive = false },
                new User { Id = wrongUnitRepId, Username = "rep.wrongunit", Email = "wrong@zu.edu.jo", FullNameAr = "وحدة خاطئة", FullNameEn = "WrongUnit", IsActive = true }
            });
            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment { UserId = revokedRepId, RoleName = CallerAccessContext.HealthCenterRepRole, OrganizationalUnitId = hcUnitId, RevokedAtUtc = DateTime.UtcNow.AddMinutes(-5) },
                new UserRoleAssignment { UserId = inactiveRepId, RoleName = CallerAccessContext.HealthCenterRepRole, OrganizationalUnitId = hcUnitId },
                new UserRoleAssignment { UserId = wrongUnitRepId, RoleName = CallerAccessContext.HealthCenterRepRole, OrganizationalUnitId = itUnitId }
            });
            db.Store.FixupNavigations();

            var subSvc = CreateService(db);
            var created = await subSvc.CreateRequestAsync(new CreateSubmissionRequestDto
            {
                AuditId = hcAuditId,
                Title = "تقرير الجاهزية الشهري",
                Description = "رفع خطة الجاهزية الشهرية للمركز الصحي"
            }, qmId);

            // Anonymous -> 401
            using var anonClient = factory.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/v1/submissions")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync($"/api/v1/submissions/{created.Request.Id}")).StatusCode);

            // Active HC Rep -> allowed on submission read/draft, BLOCKED on all QM/V1 operational endpoints
            using var hcClient = factory.CreateClient();
            hcClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(hcRepId, CallerAccessContext.HealthCenterRepRole));

            Assert.Equal(HttpStatusCode.OK, (await hcClient.GetAsync("/api/v1/submissions")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await hcClient.GetAsync($"/api/v1/submissions/{created.Request.Id}")).StatusCode);

            Assert.Equal(HttpStatusCode.Forbidden, (await hcClient.GetAsync("/api/v1/dashboard/metrics")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcClient.GetAsync("/api/v1/audits")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcClient.GetAsync($"/api/v1/audits/{hcAuditId}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcClient.GetAsync("/api/v1/quality-officers")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcClient.GetAsync("/api/v1/organization/units")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcClient.GetAsync("/api/v1/policies")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcClient.GetAsync($"/api/v1/audits/{hcAuditId}/report")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcClient.GetAsync($"/api/v1/audits/{hcAuditId}/checklist")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcClient.GetAsync("/api/v1/evidence/documents")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcClient.GetAsync("/api/v1/submissions/eligible-audits")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcClient.PostAsJsonAsync("/api/v1/submissions", new { auditId = hcAuditId, title = "x", description = "y" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await hcClient.PostAsJsonAsync($"/api/v1/submissions/{created.Request.Id}/accept", new { })).StatusCode);

            // QM blocked from HC Rep-only draft/submit actions via HTTP & service
            using var qmClient = factory.CreateClient();
            qmClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qmId, QualityManagerAuthorizationGuard.QualityManagerRole));
            Assert.Equal(HttpStatusCode.OK, (await qmClient.GetAsync("/api/v1/submissions")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qmClient.PutAsJsonAsync($"/api/v1/submissions/{created.Request.Id}/draft", new { executiveSummary = "forged" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await qmClient.PostAsJsonAsync($"/api/v1/submissions/{created.Request.Id}/submit", new { executiveSummary = "forged" })).StatusCode);

            // Quality Officer & Lead Auditor -> 403 on submissions
            using var qoClient = factory.CreateClient();
            qoClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(qoId, "ROLE_QUALITY_OFFICER"));
            Assert.Equal(HttpStatusCode.Forbidden, (await qoClient.GetAsync("/api/v1/submissions")).StatusCode);

            using var laClient = factory.CreateClient();
            laClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(laId, "ROLE_LEAD_AUDITOR"));
            Assert.Equal(HttpStatusCode.Forbidden, (await laClient.GetAsync("/api/v1/submissions")).StatusCode);

            // Revoked / Inactive / Wrong-unit HC Rep (even with stale JWT role claim!) -> 401/403
            using var staleRevokedClient = factory.CreateClient();
            staleRevokedClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(revokedRepId, CallerAccessContext.HealthCenterRepRole));
            Assert.Equal(HttpStatusCode.Forbidden, (await staleRevokedClient.GetAsync("/api/v1/submissions")).StatusCode);

            using var inactiveClient = factory.CreateClient();
            inactiveClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(inactiveRepId, CallerAccessContext.HealthCenterRepRole));
            var inactiveResp = await inactiveClient.GetAsync("/api/v1/submissions");
            Assert.True(inactiveResp.StatusCode == HttpStatusCode.Unauthorized || inactiveResp.StatusCode == HttpStatusCode.Forbidden);

            using var wrongUnitClient = factory.CreateClient();
            wrongUnitClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintJwt(wrongUnitRepId, CallerAccessContext.HealthCenterRepRole));
            Assert.Equal(HttpStatusCode.Forbidden, (await wrongUnitClient.GetAsync("/api/v1/submissions")).StatusCode);

            // Authoritative attachment security-scan endpoint rejects ordinary JWT callers
            var scanReject = await hcClient.PostAsJsonAsync($"/api/v1/submissions/attachments/{Guid.NewGuid()}/security-scan", new RecordSecurityScanResultRequest
            {
                ScanStatus = FileSecurityScanStatuses.Passed,
                ScannerName = "ClamAV",
                EngineVersion = "1.4.0",
                ExpectedFileSha256 = new string('a', 64),
                ScanReportId = "FORGED-SCAN-001",
                ScannedAtUtc = DateTime.UtcNow
            });
            Assert.True(scanReject.StatusCode == HttpStatusCode.Unauthorized || scanReject.StatusCode == HttpStatusCode.Forbidden);
        }

        [Fact]
        public async Task P2B_FullSevenStateWorkflow_Revisions_ReturnComment_ImmutablePackages_AndNonFinalization()
        {
            var db = new InMemoryIsoDbContext();
            SeedScenarioWithActors(
                db, out var qmId, out var hcRepId, out _, out _,
                out _, out _, out var hcAuditId, out var itAuditId, out var closedHcAuditId);

            var fakeGateway = new InMemoryAttachmentScanGateway(db);
            var svc = CreateService(db, fakeGateway);

            // Disallow non-operational unit or Closed audit
            var unsupportedUnit = new OrganizationalUnit { Id = Guid.NewGuid(), Code = "PRESIDENCY", NameAr = "رئاسة الجامعة", NameEn = "Presidency", UnitType = "Presidency", IsActive = true };
            var unsupportedAudit = new Audit { Id = Guid.NewGuid(), OrganizationalUnitId = unsupportedUnit.Id, IsoStandardId = db.Store.Audits.First(a => a.Id == hcAuditId).IsoStandardId, CurrentStatus = "EvidenceCollection", StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(7), CreatedAtUtc = DateTime.UtcNow };
            db.Store.OrganizationalUnits.Add(unsupportedUnit);
            db.Store.Audits.Add(unsupportedAudit);
            db.Store.FixupNavigations();

            var nonHcEx = await Assert.ThrowsAsync<SubmissionValidationException>(() => svc.CreateRequestAsync(new CreateSubmissionRequestDto
            {
                AuditId = unsupportedAudit.Id,
                Title = "غير مسموح",
                Description = "وحدة غير تشغيلية"
            }, qmId));
            Assert.Equal(SubmissionErrorCodes.UnitNotHealthCenter, nonHcEx.ErrorCode);

            var closedEx = await Assert.ThrowsAsync<SubmissionConflictException>(() => svc.CreateRequestAsync(new CreateSubmissionRequestDto
            {
                AuditId = closedHcAuditId,
                Title = "مغلق",
                Description = "تدقيق مغلق"
            }, qmId));
            Assert.Equal(SubmissionErrorCodes.AuditClosed, closedEx.ErrorCode);

            // 1. Requested (idempotent)
            var createKey = "create-req-1";
            var req1 = await svc.CreateRequestAsync(new CreateSubmissionRequestDto
            {
                AuditId = hcAuditId,
                Title = "خطة مكافحة العدوى",
                Description = "تزويد إدارة الجودة بالملخص والمرفقات المعتمدة",
                RequiredReportFields = new List<string> { "executiveSummary", "activitiesCompleted" },
                RequiredEvidenceDescriptions = new List<string> { "محضر التدريب الطبي" },
                IdempotencyKey = createKey
            }, qmId);
            Assert.Equal(SubmissionRequestStatuses.Requested, req1.Request.Status);
            var replay = await svc.CreateRequestAsync(new CreateSubmissionRequestDto
            {
                AuditId = hcAuditId,
                Title = "خطة مكافحة العدوى",
                Description = "تزويد إدارة الجودة بالملخص والمرفقات المعتمدة",
                IdempotencyKey = createKey
            }, qmId);
            Assert.Equal(req1.Request.Id, replay.Request.Id);

            // Cannot submit empty package
            await Assert.ThrowsAsync<SubmissionValidationException>(() => svc.SubmitPackageAsync(req1.Request.Id, new SubmitSubmissionPackageDto(), hcRepId));

            // 2. DraftInProgress + bad file rejection + attachment upload & remove
            await Assert.ThrowsAsync<SubmissionValidationException>(() => svc.UploadAttachmentAsync(req1.Request.Id, CreateBadFileFormFile(), "bad", hcRepId));

            var draft1 = await svc.SaveDraftAsync(req1.Request.Id, new SaveSubmissionDraftDto
            {
                ExecutiveSummary = "ملخص تنفيذي أولي",
                ActivitiesCompleted = "تنفيذ جولة السلامة الحيوية",
                ExpectedVersionToken = req1.Request.VersionToken
            }, hcRepId);
            Assert.Equal(SubmissionRequestStatuses.DraftInProgress, draft1.Request.Status);
            Assert.Single(draft1.Revisions);

            // Optimistic concurrency check
            await Assert.ThrowsAsync<SubmissionConflictException>(() => svc.SaveDraftAsync(req1.Request.Id, new SaveSubmissionDraftDto
            {
                ExecutiveSummary = "تضارب",
                ExpectedVersionToken = 1 // stale
            }, hcRepId));

            var attToRemove = await svc.UploadAttachmentAsync(req1.Request.Id, CreatePdfFormFile("temp.pdf", "remove me"), "temp", hcRepId);
            var afterRemove = await svc.RemoveAttachmentAsync(req1.Request.Id, attToRemove.Id, hcRepId);
            Assert.Equal(0, afterRemove.Request.ActiveAttachmentsCount);

            var att1 = await svc.UploadAttachmentAsync(req1.Request.Id, CreatePdfFormFile("infection-log-v1.pdf", "rev1 body"), "سجل مكافحة العدوى", hcRepId);
            Assert.Equal(FileSecurityScanStatuses.PendingScan, att1.FileSecurityScanStatus);

            // QM cannot start review or accept while still in Draft
            await Assert.ThrowsAsync<SubmissionConflictException>(() => svc.StartReviewAsync(req1.Request.Id, null, qmId));
            await Assert.ThrowsAsync<SubmissionConflictException>(() => svc.AcceptForAuditReviewAsync(req1.Request.Id, null, qmId));

            // 3. Submit Rev 1 -> Submitted (with idempotency)
            var sub1 = await svc.SubmitPackageAsync(req1.Request.Id, new SubmitSubmissionPackageDto
            {
                AdditionalNotes = "جاهز لمراجعة الجودة",
                IdempotencyKey = "submit-rev-1"
            }, hcRepId);
            Assert.Equal(SubmissionRequestStatuses.Submitted, sub1.Request.Status);
            var rev1Id = sub1.Revisions[0].Id;
            var rev1Hash = sub1.Revisions[0].PackageSha256;
            Assert.False(string.IsNullOrWhiteSpace(rev1Hash));

            var sub1Replay = await svc.SubmitPackageAsync(req1.Request.Id, new SubmitSubmissionPackageDto { IdempotencyKey = "submit-rev-1" }, hcRepId);
            Assert.Equal(rev1Hash, sub1Replay.Revisions[0].PackageSha256);

            // Once submitted, HC Rep cannot edit draft, upload, or delete Rev 1 attachment
            await Assert.ThrowsAsync<SubmissionConflictException>(() => svc.SaveDraftAsync(req1.Request.Id, new SaveSubmissionDraftDto { ExecutiveSummary = "hack" }, hcRepId));
            await Assert.ThrowsAsync<SubmissionConflictException>(() => svc.RemoveAttachmentAsync(req1.Request.Id, att1.Id, hcRepId));

            // QM cannot Return or Accept before StartReview -> 409
            await Assert.ThrowsAsync<SubmissionConflictException>(() => svc.ReturnForCorrectionAsync(req1.Request.Id, new ReturnSubmissionDto { ReviewComment = "ملاحظة" }, qmId));
            await Assert.ThrowsAsync<SubmissionConflictException>(() => svc.AcceptForAuditReviewAsync(req1.Request.Id, null, qmId));

            // 4. StartReview -> UnderReview
            var review1 = await svc.StartReviewAsync(req1.Request.Id, new StartSubmissionReviewDto { ExpectedVersionToken = sub1.Request.VersionToken }, qmId);
            Assert.Equal(SubmissionRequestStatuses.UnderReview, review1.Request.Status);

            // Return requires non-blank comment
            await Assert.ThrowsAsync<SubmissionValidationException>(() => svc.ReturnForCorrectionAsync(req1.Request.Id, new ReturnSubmissionDto { ReviewComment = "   " }, qmId));

            // 5. ReturnForCorrection -> ReturnedForCorrection
            var returned = await svc.ReturnForCorrectionAsync(req1.Request.Id, new ReturnSubmissionDto
            {
                ReviewComment = "يرجى إرفاق محضر التدريب الموقّع وتحديث نسبة التغطية."
            }, qmId);
            Assert.Equal(SubmissionRequestStatuses.ReturnedForCorrection, returned.Request.Status);
            Assert.Equal("يرجى إرفاق محضر التدريب الموقّع وتحديث نسبة التغطية.", returned.Request.LatestReviewComment);

            // 6. HC Rep creates Rev 2 (Draft) -> Resubmits (Rev 1 stays immutable!)
            var draft2 = await svc.SaveDraftAsync(req1.Request.Id, new SaveSubmissionDraftDto
            {
                ExecutiveSummary = "ملخص تنفيذي محدّث بعد الملاحظات - النسخة الثانية"
            }, hcRepId);
            Assert.Equal(SubmissionRequestStatuses.DraftInProgress, draft2.Request.Status);
            Assert.Equal(2, draft2.Request.LatestRevisionNumber);
            Assert.Equal(2, draft2.Revisions.Count);

            var att2 = await svc.UploadAttachmentAsync(req1.Request.Id, CreatePdfFormFile("signed-training-v2.pdf", "signed v2 training"), "محضر التدريب الموقع", hcRepId);
            var resubmitted = await svc.SubmitPackageAsync(req1.Request.Id, new SubmitSubmissionPackageDto
            {
                IdempotencyKey = "submit-rev-2"
            }, hcRepId);
            Assert.Equal(SubmissionRequestStatuses.Resubmitted, resubmitted.Request.Status);

            // Verify Revision #1 stayed untouched!
            var persistedRev1 = resubmitted.Revisions.Single(r => r.Id == rev1Id);
            Assert.Equal("ملخص تنفيذي أولي", persistedRev1.ExecutiveSummary);
            Assert.Equal(rev1Hash, persistedRev1.PackageSha256);

            // 7. QM StartReview -> AcceptedForAuditReview
            await svc.StartReviewAsync(req1.Request.Id, null, qmId);

            // Cannot promote BEFORE acceptance or while PendingScan
            await Assert.ThrowsAsync<SubmissionConflictException>(() => svc.PromoteAttachmentToEvidenceAsync(req1.Request.Id, att2.Id, new PromoteSubmissionAttachmentDto(), qmId));

            var accepted = await svc.AcceptForAuditReviewAsync(req1.Request.Id, new AcceptSubmissionDto
            {
                ReviewComment = "الحزمة مكتملة ومقبولة للمراجعة التدقيقية."
            }, qmId);
            Assert.Equal(SubmissionRequestStatuses.AcceptedForAuditReview, accepted.Request.Status);
            Assert.NotNull(accepted.Request.AcceptedAtUtc);

            // Post-acceptance: HC Rep cannot edit/submit
            await Assert.ThrowsAsync<SubmissionConflictException>(() => svc.SaveDraftAsync(req1.Request.Id, new SaveSubmissionDraftDto { ExecutiveSummary = "late" }, hcRepId));
            await Assert.ThrowsAsync<SubmissionConflictException>(() => svc.SubmitPackageAsync(req1.Request.Id, new SubmitSubmissionPackageDto { ExecutiveSummary = "late" }, hcRepId));

            // Critical Governance Invariant: Audit & Official Report & Gates remain UNTOUCHED!
            var auditAfter = db.Store.Audits.Single(a => a.Id == hcAuditId);
            var reportAfter = db.Store.OfficialAuditReports.Single(r => r.AuditId == hcAuditId);
            Assert.Equal("EvidenceCollection", auditAfter.CurrentStatus);
            Assert.Null(auditAfter.ClosedAtUtc);
            Assert.Equal("DraftPreview", reportAfter.ReportStatus);
            Assert.Empty(db.Store.EvidenceRequirementMappings);

            // Cannot promote while att2 is STILL PendingScan
            await Assert.ThrowsAsync<SubmissionConflictException>(() => svc.PromoteAttachmentToEvidenceAsync(req1.Request.Id, att2.Id, new PromoteSubmissionAttachmentDto(), qmId));

            // Authoritative scanner scans att2 as Passed
            var scannedAtt2 = await svc.RecordAuthoritativeAttachmentScanAsync(att2.Id, new RecordSecurityScanResultRequest
            {
                ScanStatus = "Passed",
                ScannerName = "ClamAV",
                EngineVersion = "1.4.0",
                DefinitionVersion = "27400",
                ExpectedFileSha256 = att2.Sha256Hash,
                ScanReportId = "SCAN-P2B-002",
                ScannedAtUtc = DateTime.UtcNow.AddSeconds(-2)
            }, "zu-clamav-daemon", isAuthorizedScannerService: true);
            Assert.Equal(FileSecurityScanStatuses.Passed, scannedAtt2.FileSecurityScanStatus);

            // Separate QM-only action promotes Passed attachment into Official Evidence (starting in PendingScan per V14.1!)
            var promotedEv = await svc.PromoteAttachmentToEvidenceAsync(req1.Request.Id, att2.Id, new PromoteSubmissionAttachmentDto
            {
                DocumentCode = "HC-TRN-2026-01",
                DocumentTitle = "محضر التدريب الصحي المعتمد",
                Category = "TrainingRecord"
            }, qmId);
            Assert.Equal("PendingScan", promotedEv.FileSecurityScanStatus);
            Assert.Equal("HC-TRN-2026-01", promotedEv.DocumentCode);
            Assert.Contains(att2.Id.ToString(), promotedEv.ValidationNotes);

            // Second promotion attempt rejected idempotently with Conflict
            await Assert.ThrowsAsync<SubmissionConflictException>(() => svc.PromoteAttachmentToEvidenceAsync(req1.Request.Id, att2.Id, new PromoteSubmissionAttachmentDto(), qmId));

            // Dashboard KPIs reflect real DB submission counts cleanly for Quality Manager
            var dashSvc = new DashboardService(db);
            var metrics = await dashSvc.GetMetricsAsync(qmId);
            Assert.NotNull(metrics.Submissions);
            Assert.Equal(1, metrics.Submissions!.TotalRequests);
            Assert.Equal(1, metrics.Submissions.AcceptedForAuditReview);
        }

        private sealed class InMemoryAttachmentScanGateway : ISubmissionAttachmentSecurityScanGateway
        {
            private readonly InMemoryIsoDbContext _db;
            public InMemoryAttachmentScanGateway(InMemoryIsoDbContext db) => _db = db;

            public async Task<SubmissionAttachmentSecurityScanProcedureResult> ExecuteAttachmentSecurityScanAsync(
                SubmissionAttachmentSecurityScanCommand command,
                CancellationToken cancellationToken = default)
            {
                var att = _db.Store.UnitSubmissionAttachments.First(a => a.Id == command.AttachmentId);
                att.FileSecurityScanStatus = command.ScanStatus;
                att.ScannerIdentity = command.ScannerIdentity;
                att.ScannerName = command.ScannerName;
                att.ScannerEngineVersion = command.EngineVersion;
                att.ScannerDefinitionVersion = command.DefinitionVersion;
                att.ScannedFileSha256 = command.ExpectedFileSha256;
                att.ScanReportCorrelationId = command.ScanReportCorrelationId;
                att.SecurityScannedAtUtc = command.ScannerReportedAtUtc;
                att.SecurityScanReceivedAtUtc = command.ResultReceivedAtUtc;
                att.SecurityScanNotes = command.Notes;

                var ingested = DateTime.UtcNow;
                _db.Store.UnitSubmissionAttachmentScanEvents.Add(new UnitSubmissionAttachmentScanEvent
                {
                    Id = Guid.NewGuid(),
                    AttachmentId = att.Id,
                    ScanStatus = command.ScanStatus,
                    ScannerIdentity = command.ScannerIdentity,
                    ScannerName = command.ScannerName,
                    ScannerEngineVersion = command.EngineVersion,
                    ScannerDefinitionVersion = command.DefinitionVersion,
                    ScannedFileSha256 = command.ExpectedFileSha256,
                    ScanReportCorrelationId = command.ScanReportCorrelationId,
                    ScannerReportedAtUtc = command.ScannerReportedAtUtc,
                    ResultReceivedAtUtc = command.ResultReceivedAtUtc,
                    EventIngestedAtUtc = ingested,
                    Notes = command.Notes
                });
                await _db.SaveChangesAsync(cancellationToken);

                return new SubmissionAttachmentSecurityScanProcedureResult(
                    att.Id,
                    command.ScanStatus,
                    command.ScannerReportedAtUtc,
                    command.ResultReceivedAtUtc,
                    ingested);
            }
        }
    }
}
