using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using ZU.IsoSystem.Api.Common;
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
    public class RequirementsVerificationExtraTests : IDisposable
    {
        private readonly string _tempRoot;

        public RequirementsVerificationExtraTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "zu_iso_req_extra_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempRoot))
                    Directory.Delete(_tempRoot, recursive: true);
            }
            catch
            {
            }
        }

        private SubmissionService CreateSubmissionService(InMemoryIsoDbContext db)
        {
            var authz = new ResourceAuthorizationService(db);
            var storage = new LocalFileSystemStorageProvider(
                Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot }),
                NullLogger<LocalFileSystemStorageProvider>.Instance);
            var validator = new FileValidator(
                Options.Create(new EvidenceSettings { EvidenceRootPath = _tempRoot }),
                NullLogger<FileValidator>.Instance);
            return new SubmissionService(
                db,
                authz,
                validator,
                storage,
                NullLogger<SubmissionService>.Instance);
        }

        private static IFormFile CreateFormFile(string fileName, byte[] bytes, string contentType)
        {
            var stream = new MemoryStream(bytes);
            return new FormFile(stream, 0, bytes.Length, "file", fileName)
            {
                Headers = new HeaderDictionary(),
                ContentType = contentType
            };
        }

        [Fact]
        public async Task TC_REQ_SEC_01_CrossEntity_UnitRep_Cannot_View_Or_Download_Another_Unit_Submission()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);

            var qmId = Guid.NewGuid();
            var laId = Guid.NewGuid();
            var itRepId = Guid.NewGuid();
            var libRepId = Guid.NewGuid();
            var itUnitId = Guid.NewGuid();
            var libUnitId = Guid.NewGuid();
            var stdId = Guid.NewGuid();
            var libAuditId = Guid.NewGuid();

            db.Store.OrganizationalUnits.AddRange(new[]
            {
                new OrganizationalUnit { Id = Guid.NewGuid(), Code = "HEALTH_CENTER", NameAr = "المركز الصحي", NameEn = "Health Center", UnitType = "Administrative", IsActive = true },
                new OrganizationalUnit { Id = itUnitId, Code = "FAC_IT", NameAr = "تكنولوجيا المعلومات", NameEn = "IT", UnitType = "Faculty", IsActive = true },
                new OrganizationalUnit { Id = libUnitId, Code = "LIBRARY", NameAr = "المكتبة المركزية", NameEn = "Library", UnitType = "Administrative", IsActive = true }
            });
            db.Store.Users.AddRange(new[]
            {
                new User { Id = qmId, Username = "qm", EmployeeNumber = "1", Email = "qm@zu.edu.jo", FullNameAr = "مدير", FullNameEn = "QM", IsActive = true },
                new User { Id = laId, Username = "la", EmployeeNumber = "2", Email = "la@zu.edu.jo", FullNameAr = "مدقق", FullNameEn = "LA", IsActive = true },
                new User { Id = itRepId, Username = "rep.it", EmployeeNumber = "3", Email = "it@zu.edu.jo", FullNameAr = "ممثل IT", FullNameEn = "IT Rep", IsActive = true },
                new User { Id = libRepId, Username = "rep.lib", EmployeeNumber = "4", Email = "lib@zu.edu.jo", FullNameAr = "ممثل المكتبة", FullNameEn = "Lib Rep", IsActive = true }
            });
            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qmId, RoleName = QualityManagerAuthorizationGuard.QualityManagerRole, AssignedAtUtc = DateTime.UtcNow },
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = laId, RoleName = "ROLE_LEAD_AUDITOR", AssignedAtUtc = DateTime.UtcNow },
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = itRepId, RoleName = "ROLE_UNIT_REPRESENTATIVE", OrganizationalUnitId = itUnitId, AssignedAtUtc = DateTime.UtcNow },
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = libRepId, RoleName = "ROLE_UNIT_REPRESENTATIVE", OrganizationalUnitId = libUnitId, AssignedAtUtc = DateTime.UtcNow }
            });
            db.Store.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "ISO 21001", TitleEn = "ISO 21001", VersionYear = 2025, IsActive = true });
            db.Store.Audits.Add(new Audit
            {
                Id = libAuditId,
                OrganizationalUnitId = libUnitId,
                IsoStandardId = stdId,
                LeadAuditorUserId = laId,
                CurrentStatus = "EvidenceCollection",
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(10)
            });
            db.Store.FixupNavigations();

            var svc = CreateSubmissionService(db);
            var req = await svc.CreateRequestAsync(new CreateSubmissionRequestDto
            {
                AuditId = libAuditId,
                Title = "تقرير المكتبة",
                Description = "رفع ملفات المكتبة"
            }, qmId);

            var pdfBytes = Encoding.UTF8.GetBytes("%PDF-1.4\n1 0 obj << /Type /Catalog >> endobj\n%%EOF\n");
            var att = await svc.UploadAttachmentAsync(req.Request.Id, CreateFormFile("library.pdf", pdfBytes, "application/pdf"), "تقرير", libRepId);

            // FAC_IT rep must be denied from viewing or downloading LIBRARY's submission/attachment
            await Assert.ThrowsAsync<SubmissionForbiddenException>(() => svc.GetSubmissionDetailAsync(req.Request.Id, itRepId));
            await Assert.ThrowsAsync<SubmissionForbiddenException>(() => svc.DownloadAttachmentAsync(req.Request.Id, att.Id, itRepId));
        }

        [Fact]
        public async Task TC_REQ_SEC_02_Closed_Audit_Blocks_New_SubmissionRequests_FailClosed()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);

            var qmId = Guid.NewGuid();
            var unitId = Guid.NewGuid();
            var stdId = Guid.NewGuid();
            var closedAuditId = Guid.NewGuid();

            db.Store.OrganizationalUnits.AddRange(new[]
            {
                new OrganizationalUnit { Id = Guid.NewGuid(), Code = "HEALTH_CENTER", NameAr = "المركز الصحي", NameEn = "Health Center", UnitType = "Administrative", IsActive = true },
                new OrganizationalUnit { Id = unitId, Code = "FAC_LAW", NameAr = "الحقوق", NameEn = "Law", UnitType = "Faculty", IsActive = true }
            });
            db.Store.Users.Add(new User { Id = qmId, Username = "qm", EmployeeNumber = "1", Email = "qm@zu.edu.jo", FullNameAr = "مدير", FullNameEn = "QM", IsActive = true });
            db.Store.UserRoleAssignments.Add(new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qmId, RoleName = QualityManagerAuthorizationGuard.QualityManagerRole, AssignedAtUtc = DateTime.UtcNow });
            db.Store.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "ISO", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
            db.Store.Audits.Add(new Audit
            {
                Id = closedAuditId,
                OrganizationalUnitId = unitId,
                IsoStandardId = stdId,
                CurrentStatus = "Closed",
                ClosedAtUtc = DateTime.UtcNow.AddDays(-1),
                ClosedByUserId = qmId,
                StartDate = DateTime.UtcNow.AddDays(-10),
                EndDate = DateTime.UtcNow.AddDays(-2)
            });
            db.Store.FixupNavigations();

            var svc = CreateSubmissionService(db);
            await Assert.ThrowsAsync<SubmissionConflictException>(() => svc.CreateRequestAsync(new CreateSubmissionRequestDto
            {
                AuditId = closedAuditId,
                Title = "محاولة بعد الإغلاق",
                Description = "يجب أن تُرفض"
            }, qmId));
        }

        [Fact]
        public async Task TC_REQ_SEC_03_Executable_MagicBytes_And_Empty_File_Are_Rejected_Without_Disk_Write()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);

            var qmId = Guid.NewGuid();
            var repId = Guid.NewGuid();
            var unitId = Guid.NewGuid();
            var stdId = Guid.NewGuid();
            var auditId = Guid.NewGuid();

            db.Store.OrganizationalUnits.AddRange(new[]
            {
                new OrganizationalUnit { Id = Guid.NewGuid(), Code = "HEALTH_CENTER", NameAr = "المركز الصحي", NameEn = "Health Center", UnitType = "Administrative", IsActive = true },
                new OrganizationalUnit { Id = unitId, Code = "FAC_IT", NameAr = "IT", NameEn = "IT", UnitType = "Faculty", IsActive = true }
            });
            db.Store.Users.AddRange(new[]
            {
                new User { Id = qmId, Username = "qm", EmployeeNumber = "1", Email = "qm@zu.edu.jo", FullNameAr = "مدير", FullNameEn = "QM", IsActive = true },
                new User { Id = repId, Username = "rep", EmployeeNumber = "2", Email = "rep@zu.edu.jo", FullNameAr = "ممثل", FullNameEn = "Rep", IsActive = true }
            });
            db.Store.UserRoleAssignments.AddRange(new[]
            {
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = qmId, RoleName = QualityManagerAuthorizationGuard.QualityManagerRole, AssignedAtUtc = DateTime.UtcNow },
                new UserRoleAssignment { Id = Guid.NewGuid(), UserId = repId, RoleName = "ROLE_UNIT_REPRESENTATIVE", OrganizationalUnitId = unitId, AssignedAtUtc = DateTime.UtcNow }
            });
            db.Store.IsoStandards.Add(new IsoStandard { Id = stdId, Code = "ISO_21001_2025", TitleAr = "ISO", TitleEn = "ISO", VersionYear = 2025, IsActive = true });
            db.Store.Audits.Add(new Audit { Id = auditId, OrganizationalUnitId = unitId, IsoStandardId = stdId, CurrentStatus = "EvidenceCollection", StartDate = DateTime.UtcNow.AddDays(-1), EndDate = DateTime.UtcNow.AddDays(5) });
            db.Store.FixupNavigations();

            var svc = CreateSubmissionService(db);
            var req = await svc.CreateRequestAsync(new CreateSubmissionRequestDto { AuditId = auditId, Title = "فحص ملفات", Description = "وصف" }, qmId);

            // Disguised PE executable with .pdf extension
            var exeBytes = Encoding.UTF8.GetBytes("MZ_FAKE_PDF_EXECUTABLE_PAYLOAD");
            await Assert.ThrowsAsync<SubmissionValidationException>(() =>
                svc.UploadAttachmentAsync(req.Request.Id, CreateFormFile("malicious.pdf", exeBytes, "application/pdf"), "bad", repId));

            // 0-byte empty file
            await Assert.ThrowsAsync<SubmissionValidationException>(() =>
                svc.UploadAttachmentAsync(req.Request.Id, CreateFormFile("empty.pdf", Array.Empty<byte>(), "application/pdf"), "empty", repId));

            Assert.Empty(Directory.GetFiles(_tempRoot, "*", SearchOption.AllDirectories));
        }

        [Fact]
        public async Task TC_REQ_FUNC_04_ProductionInstitutionalBootstrapper_Is_Idempotent_With_25_Units_And_31_Users()
        {
            using var factory = new InMemoryApiWebApplicationFactory();
            var db = new InMemoryIsoDbContext(factory.Store);
            var hasher = new PasswordHasher<User>();

            var first = await ProductionInstitutionalBootstrapper.BootstrapAsync(db, hasher, "Zu@2026!IsoProd", null);
            Assert.Equal(25, first.UnitsAdded);
            Assert.Equal(31, first.UsersAdded);

            var second = await ProductionInstitutionalBootstrapper.BootstrapAsync(db, hasher, "Zu@2026!IsoProd", null);
            Assert.Equal(0, second.UnitsAdded);
            Assert.Equal(0, second.UsersAdded);
            Assert.Equal(25, db.Store.OrganizationalUnits.Count);
            Assert.Equal(31, db.Store.Users.Count);
        }
    }
}
