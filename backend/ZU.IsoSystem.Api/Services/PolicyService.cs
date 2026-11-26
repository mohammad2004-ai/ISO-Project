using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Services.Storage;
using ZU.IsoSystem.Api.Services.Validation;

namespace ZU.IsoSystem.Api.Services
{
    public interface IPolicyService
    {
        Task<List<PolicyDto>> GetPoliciesAsync(string? unitCode = null, string? status = null, string? category = null, string? search = null);
        Task<PolicyDetailDto?> GetPolicyByIdAsync(Guid id);
        Task<List<PolicyVersionDto>> GetPolicyVersionsAsync(Guid policyId);
        Task<PolicyDetailDto> CreatePolicyAsync(SavePolicyRequest request, Guid callerUserId);
        Task<PolicyDetailDto?> UpdatePolicyAsync(Guid id, SavePolicyRequest request, Guid callerUserId);
        Task<PolicyVersionDto> CreatePolicyVersionAsync(Guid policyId, CreatePolicyVersionRequest request, Guid callerUserId);
        Task<PolicyVersionDto> UploadPolicyDocumentAsync(Guid policyId, Guid? targetVersionId, IFormFile file, string? changeNotes, Guid callerUserId);
        Task<(Stream FileStream, string MimeType, string OriginalFileName, string Sha256Hash)> DownloadPolicyVersionDocumentAsync(Guid policyId, Guid versionId);
        Task<PolicyDetailDto> LinkPolicyRequirementsAsync(Guid policyId, LinkPolicyRequirementsRequest request, Guid callerUserId);
        Task<PolicyDetailDto> LinkPolicyAuditAsync(Guid policyId, LinkPolicyAuditRequest request, Guid callerUserId);
        Task<PolicyDetailDto?> ArchivePolicyAsync(Guid id, ArchivePolicyRequest request, Guid callerUserId);
    }

    public sealed class PolicyDomainException : Exception
    {
        public string ErrorCode { get; }
        public int HttpStatusCode { get; }

        public PolicyDomainException(string errorCode, int httpStatusCode, string message) : base(message)
        {
            ErrorCode = errorCode;
            HttpStatusCode = httpStatusCode;
        }
    }

    public class PolicyService : IPolicyService
    {
        private static readonly HashSet<string> AllowedCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            "QualityPolicy", "Procedure", "HealthCenterProtocol", "Guideline", "Form"
        };

        private static readonly HashSet<string> AllowedPolicyStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            "Draft", "Active", "UnderReview", "Archived"
        };

        private static readonly HashSet<string> AllowedVersionStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            "Draft", "Active", "UnderReview"
        };

        private readonly IsoDbContext _db;
        private readonly IEvidenceStorageProvider _storageProvider;
        private readonly IFileValidator _fileValidator;
        private readonly ILogger<PolicyService> _logger;

        public PolicyService(
            IsoDbContext db,
            IEvidenceStorageProvider storageProvider,
            IFileValidator fileValidator,
            ILogger<PolicyService> logger)
        {
            _db = db;
            _storageProvider = storageProvider;
            _fileValidator = fileValidator;
            _logger = logger;
        }

        public async Task<List<PolicyDto>> GetPoliciesAsync(string? unitCode = null, string? status = null, string? category = null, string? search = null)
        {
            var policies = await _db.QualityPolicies
                .Include(p => p.Versions)
                .Include(p => p.RequirementLinks)
                .Include(p => p.AuditLinks)
                .AsNoTracking()
                .ToListAsync();

            IEnumerable<QualityPolicy> query = policies;

            if (!string.IsNullOrWhiteSpace(unitCode))
            {
                var u = unitCode.Trim();
                query = query.Where(p => string.Equals(p.UnitCode, u, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                var s = status.Trim();
                query = query.Where(p => string.Equals(p.Status, s, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(category))
            {
                var c = category.Trim();
                query = query.Where(p => string.Equals(p.Category, c, StringComparison.OrdinalIgnoreCase));
            }

            var dtos = query.Select(MapToPolicyDto).ToList();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                dtos = dtos.Where(p =>
                    p.PolicyCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    p.TitleAr.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    p.TitleEn.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    p.SummaryAr.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    p.SummaryEn.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (p.IsoClauseReference?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false))
                    .ToList();
            }

            return dtos.OrderByDescending(p => p.UpdatedAtUtc).ToList();
        }

        public async Task<PolicyDetailDto?> GetPolicyByIdAsync(Guid id)
        {
            var policy = await _db.QualityPolicies
                .Include(p => p.Versions)
                    .ThenInclude(v => v.CreatedByUser)
                .Include(p => p.RequirementLinks)
                    .ThenInclude(l => l.IsoRequirement)
                        .ThenInclude(r => r.IsoClause)
                .Include(p => p.AuditLinks)
                    .ThenInclude(l => l.Audit)
                .Include(p => p.AuditLinks)
                    .ThenInclude(l => l.QualityPolicyVersion)
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == id);

            return policy == null ? null : await MapToDetailDtoAsync(policy);
        }

        public async Task<List<PolicyVersionDto>> GetPolicyVersionsAsync(Guid policyId)
        {
            var exists = await _db.QualityPolicies.AsNoTracking().AnyAsync(p => p.Id == policyId);
            if (!exists)
            {
                throw new PolicyDomainException(PolicyErrorCodes.NotFound, 404, "السياسة المحددة غير موجودة.");
            }

            var versions = await _db.QualityPolicyVersions
                .Include(v => v.CreatedByUser)
                .AsNoTracking()
                .Where(v => v.QualityPolicyId == policyId)
                .OrderByDescending(v => v.VersionNumber)
                .ToListAsync();

            return versions.Select(MapToVersionDto).ToList();
        }

        public async Task<PolicyDetailDto> CreatePolicyAsync(SavePolicyRequest request, Guid callerUserId)
        {
            await EnsureQualityManagerAsync(callerUserId);
            ValidatePolicyRequest(request);

            var cleanCode = request.PolicyCode.Trim();
            var exists = await _db.QualityPolicies
                .AsNoTracking()
                .AnyAsync(p => p.PolicyCode.ToLower() == cleanCode.ToLower());

            if (exists)
            {
                throw new PolicyDomainException(PolicyErrorCodes.CodeConflict, 409, $"رمز السياسة '{cleanCode}' موجود مسبقاً.");
            }

            var unit = await ResolvePilotUnitAsync(request.UnitCode);
            var now = DateTime.UtcNow;
            var policyId = Guid.NewGuid();
            var versionId = Guid.NewGuid();

            var canonicalCategory = AllowedCategories.First(c => c.Equals(request.Category.Trim(), StringComparison.OrdinalIgnoreCase));
            var canonicalStatus = AllowedPolicyStatuses.First(s => s.Equals(request.Status.Trim(), StringComparison.OrdinalIgnoreCase));
            if (string.Equals(canonicalStatus, "Archived", StringComparison.Ordinal))
            {
                throw new PolicyDomainException(PolicyErrorCodes.ValidationError, 400, "لا يمكن إنشاء سياسة جديدة بحالة مؤرشفة مباشرة؛ أنشئها بحالة Draft أو Active.");
            }

            var policy = new QualityPolicy
            {
                Id = policyId,
                PolicyCode = cleanCode,
                OrganizationalUnitId = unit.Id,
                UnitCode = unit.Code,
                Category = canonicalCategory,
                Status = canonicalStatus,
                OwnerNameAr = (request.OwnerNameAr ?? string.Empty).Trim(),
                OwnerNameEn = (request.OwnerNameEn ?? string.Empty).Trim(),
                CurrentVersionNumber = 1,
                CurrentVersionId = versionId,
                CreatedByUserId = callerUserId,
                CreatedAtUtc = now,
                UpdatedByUserId = callerUserId,
                UpdatedAtUtc = now
            };

            var initialVersion = new QualityPolicyVersion
            {
                Id = versionId,
                QualityPolicyId = policyId,
                VersionNumber = 1,
                VersionLabel = request.Version.Trim(),
                TitleAr = request.TitleAr.Trim(),
                TitleEn = (request.TitleEn ?? string.Empty).Trim(),
                SummaryAr = (request.SummaryAr ?? string.Empty).Trim(),
                SummaryEn = (request.SummaryEn ?? string.Empty).Trim(),
                IsoClauseReference = string.IsNullOrWhiteSpace(request.IsoClauseReference) ? null : request.IsoClauseReference.Trim(),
                LifecycleStatus = canonicalStatus,
                EffectiveDate = NormalizeNullableUtc(request.EffectiveDate),
                ReviewDueDate = NormalizeNullableUtc(request.ReviewDueDate),
                DocumentReference = string.IsNullOrWhiteSpace(request.DocumentReference) ? null : request.DocumentReference.Trim(),
                ChangeNotes = string.IsNullOrWhiteSpace(request.ChangeNotes) ? "الإصدار التأسيسي الأول" : request.ChangeNotes.Trim(),
                CreatedByUserId = callerUserId,
                CreatedAtUtc = now
            };

            _db.QualityPolicies.Add(policy);
            _db.QualityPolicyVersions.Add(initialVersion);
            await _db.SaveChangesAsync();

            _logger.LogInformation("Quality policy '{PolicyCode}' (v{Version}) created by QM '{UserId}'", policy.PolicyCode, initialVersion.VersionLabel, callerUserId);
            return (await GetPolicyByIdAsync(policy.Id))!;
        }

        public async Task<PolicyDetailDto?> UpdatePolicyAsync(Guid id, SavePolicyRequest request, Guid callerUserId)
        {
            await EnsureQualityManagerAsync(callerUserId);
            ValidatePolicyRequest(request);

            var policy = await _db.QualityPolicies
                .Include(p => p.Versions)
                .FirstOrDefaultAsync(p => p.Id == id);

            if (policy == null)
            {
                return null;
            }

            if (string.Equals(policy.Status, "Archived", StringComparison.OrdinalIgnoreCase))
            {
                throw new PolicyDomainException(
                    PolicyErrorCodes.PolicyArchived,
                    409,
                    "السياسة مؤرشفة ولا يمكن تعديلها؛ يرجى إنشاء سياسة جديدة أو مراجعة السجل التاريخي.");
            }

            var cleanCode = request.PolicyCode.Trim();
            var codeUsedElsewhere = await _db.QualityPolicies
                .AsNoTracking()
                .AnyAsync(p => p.Id != id && p.PolicyCode.ToLower() == cleanCode.ToLower());

            if (codeUsedElsewhere)
            {
                throw new PolicyDomainException(PolicyErrorCodes.CodeConflict, 409, $"رمز السياسة '{cleanCode}' مستخدم في وثيقة أخرى.");
            }

            var unit = await ResolvePilotUnitAsync(request.UnitCode);
            var canonicalCategory = AllowedCategories.First(c => c.Equals(request.Category.Trim(), StringComparison.OrdinalIgnoreCase));
            var canonicalStatus = AllowedPolicyStatuses.First(s => s.Equals(request.Status.Trim(), StringComparison.OrdinalIgnoreCase));
            if (string.Equals(canonicalStatus, "Archived", StringComparison.Ordinal))
            {
                throw new PolicyDomainException(PolicyErrorCodes.ValidationError, 400, "استخدم إجراء الأرشفة المخصص (Archive) بدلاً من تعديل الحالة إلى Archived.");
            }

            var now = DateTime.UtcNow;
            var latestVersion = policy.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
            var nextVersionNumber = (latestVersion?.VersionNumber ?? 0) + 1;
            var newVersionId = Guid.NewGuid();

            // Non-destructive versioning: preserve every prior version and mark previous non-superseded version Superseded
            foreach (var oldVer in policy.Versions.Where(v => v.LifecycleStatus != "Superseded" && v.LifecycleStatus != "Archived"))
            {
                oldVer.LifecycleStatus = "Superseded";
                oldVer.SupersededByVersionId = newVersionId;
                oldVer.SupersededAtUtc = now;
            }

            var newVersion = new QualityPolicyVersion
            {
                Id = newVersionId,
                QualityPolicyId = policy.Id,
                VersionNumber = nextVersionNumber,
                VersionLabel = request.Version.Trim(),
                TitleAr = request.TitleAr.Trim(),
                TitleEn = (request.TitleEn ?? string.Empty).Trim(),
                SummaryAr = (request.SummaryAr ?? string.Empty).Trim(),
                SummaryEn = (request.SummaryEn ?? string.Empty).Trim(),
                IsoClauseReference = string.IsNullOrWhiteSpace(request.IsoClauseReference) ? null : request.IsoClauseReference.Trim(),
                LifecycleStatus = canonicalStatus,
                EffectiveDate = NormalizeNullableUtc(request.EffectiveDate),
                ReviewDueDate = NormalizeNullableUtc(request.ReviewDueDate),
                DocumentReference = string.IsNullOrWhiteSpace(request.DocumentReference)
                    ? latestVersion?.DocumentReference
                    : request.DocumentReference.Trim(),
                OriginalFileName = latestVersion?.OriginalFileName,
                MimeType = latestVersion?.MimeType,
                FileSizeBytes = latestVersion?.FileSizeBytes,
                Sha256Hash = latestVersion?.Sha256Hash,
                StoragePath = latestVersion?.StoragePath,
                ChangeNotes = string.IsNullOrWhiteSpace(request.ChangeNotes) ? $"تحديث السياسة إلى الإصدار {request.Version.Trim()}" : request.ChangeNotes.Trim(),
                CreatedByUserId = callerUserId,
                CreatedAtUtc = now
            };

            policy.PolicyCode = cleanCode;
            policy.OrganizationalUnitId = unit.Id;
            policy.UnitCode = unit.Code;
            policy.Category = canonicalCategory;
            policy.Status = canonicalStatus;
            policy.OwnerNameAr = (request.OwnerNameAr ?? string.Empty).Trim();
            policy.OwnerNameEn = (request.OwnerNameEn ?? string.Empty).Trim();
            policy.CurrentVersionNumber = nextVersionNumber;
            policy.CurrentVersionId = newVersionId;
            policy.UpdatedByUserId = callerUserId;
            policy.UpdatedAtUtc = now;

            _db.QualityPolicyVersions.Add(newVersion);
            await _db.SaveChangesAsync();

            return await GetPolicyByIdAsync(policy.Id);
        }

        public async Task<PolicyVersionDto> CreatePolicyVersionAsync(Guid policyId, CreatePolicyVersionRequest request, Guid callerUserId)
        {
            await EnsureQualityManagerAsync(callerUserId);

            if (request == null || string.IsNullOrWhiteSpace(request.VersionLabel) || string.IsNullOrWhiteSpace(request.TitleAr))
            {
                throw new PolicyDomainException(PolicyErrorCodes.ValidationError, 400, "رمز الإصدار والعنوان العربي حقول إلزامية.");
            }

            if (!AllowedVersionStatuses.Contains(request.LifecycleStatus.Trim()))
            {
                throw new PolicyDomainException(PolicyErrorCodes.ValidationError, 400, $"حالة الإصدار '{request.LifecycleStatus}' غير مدعومة.");
            }

            var policy = await _db.QualityPolicies
                .Include(p => p.Versions)
                .FirstOrDefaultAsync(p => p.Id == policyId)
                ?? throw new PolicyDomainException(PolicyErrorCodes.NotFound, 404, "السياسة المحددة غير موجودة.");

            if (string.Equals(policy.Status, "Archived", StringComparison.OrdinalIgnoreCase))
            {
                throw new PolicyDomainException(PolicyErrorCodes.PolicyArchived, 409, "لا يمكن إضافة إصدار جديد لسياسة مؤرشفة.");
            }

            var canonicalLifecycle = AllowedVersionStatuses.First(s => s.Equals(request.LifecycleStatus.Trim(), StringComparison.OrdinalIgnoreCase));
            var now = DateTime.UtcNow;
            var latestVersion = policy.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
            var nextNum = (latestVersion?.VersionNumber ?? 0) + 1;
            var newVersionId = Guid.NewGuid();

            foreach (var oldVer in policy.Versions.Where(v => v.LifecycleStatus != "Superseded" && v.LifecycleStatus != "Archived"))
            {
                oldVer.LifecycleStatus = "Superseded";
                oldVer.SupersededByVersionId = newVersionId;
                oldVer.SupersededAtUtc = now;
            }

            var version = new QualityPolicyVersion
            {
                Id = newVersionId,
                QualityPolicyId = policy.Id,
                VersionNumber = nextNum,
                VersionLabel = request.VersionLabel.Trim(),
                TitleAr = request.TitleAr.Trim(),
                TitleEn = (request.TitleEn ?? string.Empty).Trim(),
                SummaryAr = (request.SummaryAr ?? string.Empty).Trim(),
                SummaryEn = (request.SummaryEn ?? string.Empty).Trim(),
                IsoClauseReference = string.IsNullOrWhiteSpace(request.IsoClauseReference)
                    ? latestVersion?.IsoClauseReference
                    : request.IsoClauseReference.Trim(),
                LifecycleStatus = canonicalLifecycle,
                EffectiveDate = NormalizeNullableUtc(request.EffectiveDate),
                ReviewDueDate = NormalizeNullableUtc(request.ReviewDueDate),
                DocumentReference = string.IsNullOrWhiteSpace(request.DocumentReference)
                    ? latestVersion?.DocumentReference
                    : request.DocumentReference.Trim(),
                OriginalFileName = latestVersion?.OriginalFileName,
                MimeType = latestVersion?.MimeType,
                FileSizeBytes = latestVersion?.FileSizeBytes,
                Sha256Hash = latestVersion?.Sha256Hash,
                StoragePath = latestVersion?.StoragePath,
                ChangeNotes = string.IsNullOrWhiteSpace(request.ChangeNotes) ? null : request.ChangeNotes.Trim(),
                CreatedByUserId = callerUserId,
                CreatedAtUtc = now
            };

            policy.CurrentVersionNumber = nextNum;
            policy.CurrentVersionId = newVersionId;
            policy.Status = canonicalLifecycle;
            policy.UpdatedByUserId = callerUserId;
            policy.UpdatedAtUtc = now;

            _db.QualityPolicyVersions.Add(version);
            await _db.SaveChangesAsync();

            var actor = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId);
            version.CreatedByUser = actor!;
            return MapToVersionDto(version);
        }

        public async Task<PolicyVersionDto> UploadPolicyDocumentAsync(
            Guid policyId,
            Guid? targetVersionId,
            IFormFile file,
            string? changeNotes,
            Guid callerUserId)
        {
            await EnsureQualityManagerAsync(callerUserId);

            if (file == null || file.Length == 0)
            {
                throw new PolicyDomainException(PolicyErrorCodes.FileValidationFailed, 400, "ملف وثيقة السياسة فارغ أو غير موجود.");
            }

            var policy = await _db.QualityPolicies
                .Include(p => p.Versions)
                .FirstOrDefaultAsync(p => p.Id == policyId)
                ?? throw new PolicyDomainException(PolicyErrorCodes.NotFound, 404, "السياسة المحددة غير موجودة.");

            if (string.Equals(policy.Status, "Archived", StringComparison.OrdinalIgnoreCase))
            {
                throw new PolicyDomainException(PolicyErrorCodes.PolicyArchived, 409, "لا يمكن رفع ملف لسياسة مؤرشفة.");
            }

            // Security boundary reuse: validate magic bytes, extension whitelist, max size, active content / zip bomb
            var validation = await _fileValidator.ValidateFileAsync(file);
            if (!validation.IsValid)
            {
                throw new PolicyDomainException(
                    PolicyErrorCodes.FileValidationFailed,
                    400,
                    validation.ErrorMessage ?? "فشل التحقق الأمني من ملف وثيقة السياسة.");
            }

            QualityPolicyVersion? targetVersion = null;
            if (targetVersionId.HasValue)
            {
                targetVersion = policy.Versions.FirstOrDefault(v => v.Id == targetVersionId.Value)
                    ?? throw new PolicyDomainException(PolicyErrorCodes.VersionNotFound, 404, "إصدار السياسة المحدد غير موجود.");

                if (string.Equals(targetVersion.LifecycleStatus, "Superseded", StringComparison.OrdinalIgnoreCase) ||
                    !string.IsNullOrWhiteSpace(targetVersion.StoragePath))
                {
                    throw new PolicyDomainException(
                        PolicyErrorCodes.ValidationError,
                        409,
                        "لا يمكن استبدال ملف إصدار تاريخي أو إصدار مرتبط مسبقاً بملف؛ يجب إنشاء إصدار جديد للحفاظ على سجل الوثائق.");
                }
            }
            else
            {
                var current = policy.Versions.FirstOrDefault(v => v.Id == policy.CurrentVersionId)
                              ?? policy.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();

                if (current != null && string.IsNullOrWhiteSpace(current.StoragePath) && current.LifecycleStatus == "Draft")
                {
                    targetVersion = current;
                }
            }

            var now = DateTime.UtcNow;
            var nextNum = targetVersion?.VersionNumber ?? ((policy.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault()?.VersionNumber ?? 0) + 1);
            var safeExt = Path.GetExtension(validation.SanitizedFileName);
            if (string.IsNullOrWhiteSpace(safeExt))
            {
                safeExt = Path.GetExtension(file.FileName);
            }
            if (string.IsNullOrWhiteSpace(safeExt))
            {
                safeExt = ".bin";
            }
            var relativePath = $"policies/{policy.Id:N}/v{nextNum}_{Guid.NewGuid():N}{safeExt}";

            string sha256;
            await using (var rawStream = file.OpenReadStream())
            using (var ms = new MemoryStream())
            {
                await rawStream.CopyToAsync(ms);
                ms.Position = 0;
                sha256 = Convert.ToHexString(SHA256.HashData(ms)).ToLowerInvariant();
                ms.Position = 0;
                await _storageProvider.SaveAsync(ms, relativePath);
            }

            if (targetVersion == null)
            {
                var latest = policy.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
                var newVersionId = Guid.NewGuid();

                foreach (var oldVer in policy.Versions.Where(v => v.LifecycleStatus != "Superseded" && v.LifecycleStatus != "Archived"))
                {
                    oldVer.LifecycleStatus = "Superseded";
                    oldVer.SupersededByVersionId = newVersionId;
                    oldVer.SupersededAtUtc = now;
                }

                targetVersion = new QualityPolicyVersion
                {
                    Id = newVersionId,
                    QualityPolicyId = policy.Id,
                    VersionNumber = nextNum,
                    VersionLabel = $"{nextNum}.0",
                    TitleAr = latest?.TitleAr ?? policy.PolicyCode,
                    TitleEn = latest?.TitleEn ?? string.Empty,
                    SummaryAr = latest?.SummaryAr ?? string.Empty,
                    SummaryEn = latest?.SummaryEn ?? string.Empty,
                    IsoClauseReference = latest?.IsoClauseReference,
                    LifecycleStatus = policy.Status == "Draft" ? "Draft" : "Active",
                    EffectiveDate = latest?.EffectiveDate,
                    ReviewDueDate = latest?.ReviewDueDate,
                    DocumentReference = relativePath,
                    OriginalFileName = Path.GetFileName(file.FileName).Trim(),
                    MimeType = validation.DetectedMimeType,
                    FileSizeBytes = file.Length,
                    Sha256Hash = sha256,
                    StoragePath = relativePath,
                    ChangeNotes = string.IsNullOrWhiteSpace(changeNotes) ? $"رفع ملف وثيقة رسمي (الإصدار {nextNum}.0)" : changeNotes.Trim(),
                    CreatedByUserId = callerUserId,
                    CreatedAtUtc = now
                };

                policy.CurrentVersionNumber = nextNum;
                policy.CurrentVersionId = newVersionId;
                _db.QualityPolicyVersions.Add(targetVersion);
            }
            else
            {
                targetVersion.OriginalFileName = Path.GetFileName(file.FileName).Trim();
                targetVersion.MimeType = validation.DetectedMimeType;
                targetVersion.FileSizeBytes = file.Length;
                targetVersion.Sha256Hash = sha256;
                targetVersion.StoragePath = relativePath;
                targetVersion.DocumentReference = relativePath;
                if (!string.IsNullOrWhiteSpace(changeNotes))
                {
                    targetVersion.ChangeNotes = changeNotes.Trim();
                }
            }

            policy.UpdatedByUserId = callerUserId;
            policy.UpdatedAtUtc = now;
            try
            {
                await _db.SaveChangesAsync();
            }
            catch
            {
                await _storageProvider.DeleteAsync(relativePath);
                throw;
            }

            var actor = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId);
            targetVersion.CreatedByUser = actor!;
            return MapToVersionDto(targetVersion);
        }

        public async Task<(Stream FileStream, string MimeType, string OriginalFileName, string Sha256Hash)> DownloadPolicyVersionDocumentAsync(
            Guid policyId,
            Guid versionId)
        {
            var version = await _db.QualityPolicyVersions
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.QualityPolicyId == policyId && v.Id == versionId);

            if (version == null || string.IsNullOrWhiteSpace(version.StoragePath))
            {
                throw new PolicyDomainException(PolicyErrorCodes.VersionNotFound, 404, "ملف إصدار السياسة غير موجود.");
            }

            var stream = await _storageProvider.OpenReadAsync(version.StoragePath);
            return (
                stream,
                string.IsNullOrWhiteSpace(version.MimeType) ? "application/octet-stream" : version.MimeType,
                string.IsNullOrWhiteSpace(version.OriginalFileName) ? $"policy-v{version.VersionLabel}" : version.OriginalFileName,
                version.Sha256Hash ?? string.Empty);
        }

        public async Task<PolicyDetailDto> LinkPolicyRequirementsAsync(Guid policyId, LinkPolicyRequirementsRequest request, Guid callerUserId)
        {
            await EnsureQualityManagerAsync(callerUserId);

            if (request?.IsoRequirementIds == null || request.IsoRequirementIds.Count == 0)
            {
                throw new PolicyDomainException(PolicyErrorCodes.ValidationError, 400, "يجب تحديد متطلب أيزو واحد على الأقل.");
            }

            var policy = await _db.QualityPolicies
                .Include(p => p.RequirementLinks)
                .FirstOrDefaultAsync(p => p.Id == policyId)
                ?? throw new PolicyDomainException(PolicyErrorCodes.NotFound, 404, "السياسة المحددة غير موجودة.");

            var distinctIds = request.IsoRequirementIds.Where(x => x != Guid.Empty).Distinct().ToList();
            var validReqs = await _db.IsoRequirements
                .AsNoTracking()
                .Where(r => distinctIds.Contains(r.Id))
                .Select(r => r.Id)
                .ToListAsync();

            var validSet = validReqs.ToHashSet();
            var missing = distinctIds.Where(id => !validSet.Contains(id)).ToList();
            if (missing.Count > 0)
            {
                throw new PolicyDomainException(PolicyErrorCodes.ValidationError, 400, $"متطلبات الأيزو المحددة غير موجودة في الكتالوج: {string.Join(", ", missing)}.");
            }

            var now = DateTime.UtcNow;
            var existingByReq = policy.RequirementLinks.ToDictionary(l => l.IsoRequirementId);
            foreach (var reqId in distinctIds)
            {
                if (existingByReq.TryGetValue(reqId, out var existingLink))
                {
                    existingLink.IsActive = true;
                    existingLink.Notes = string.IsNullOrWhiteSpace(request.Notes) ? existingLink.Notes : request.Notes.Trim();
                    existingLink.LinkedByUserId = callerUserId;
                    existingLink.LinkedAtUtc = now;
                }
                else
                {
                    _db.QualityPolicyRequirementLinks.Add(new QualityPolicyRequirementLink
                    {
                        Id = Guid.NewGuid(),
                        QualityPolicyId = policyId,
                        IsoRequirementId = reqId,
                        Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                        IsActive = true,
                        LinkedByUserId = callerUserId,
                        LinkedAtUtc = now
                    });
                }
            }

            policy.UpdatedByUserId = callerUserId;
            policy.UpdatedAtUtc = now;
            await _db.SaveChangesAsync();

            return (await GetPolicyByIdAsync(policyId))!;
        }

        public async Task<PolicyDetailDto> LinkPolicyAuditAsync(Guid policyId, LinkPolicyAuditRequest request, Guid callerUserId)
        {
            await EnsureQualityManagerAsync(callerUserId);

            var policy = await _db.QualityPolicies
                .Include(p => p.AuditLinks)
                .FirstOrDefaultAsync(p => p.Id == policyId)
                ?? throw new PolicyDomainException(PolicyErrorCodes.NotFound, 404, "السياسة المحددة غير موجودة.");

            var audit = await _db.Audits
                .Include(a => a.OrganizationalUnit)
                .FirstOrDefaultAsync(a => a.Id == request.AuditId)
                ?? throw new PolicyDomainException(PolicyErrorCodes.ValidationError, 404, "عملية التدقيق المحددة غير موجودة.");

            if (!ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(audit.OrganizationalUnit))
            {
                throw new PolicyDomainException(PolicyErrorCodes.ScopeViolation, 403, $"الوحدة التنظيمية للتدقيق ('{audit.OrganizationalUnit?.Code ?? "UNKNOWN"}') غير مشمولة في النطاق التشغيلي للسياسات.");
            }

            if (audit.OrganizationalUnitId != policy.OrganizationalUnitId)
            {
                throw new PolicyDomainException(
                    PolicyErrorCodes.ScopeViolation,
                    403,
                    $"لا يمكن ربط سياسة الوحدة '{policy.UnitCode}' بتدقيق تابع لوحدة مختلفة ('{audit.OrganizationalUnit?.Code ?? "UNKNOWN"}').");
            }

            if (string.Equals(audit.CurrentStatus, "Closed", StringComparison.OrdinalIgnoreCase))
            {
                throw new PolicyDomainException(PolicyErrorCodes.ValidationError, 409, "لا يمكن تعديل روابط السياسات لتدقيق مغلق نهائياً.");
            }

            var now = DateTime.UtcNow;
            var existing = policy.AuditLinks.FirstOrDefault(l => l.AuditId == request.AuditId);
            if (existing != null)
            {
                existing.QualityPolicyVersionId = policy.CurrentVersionId;
                existing.IsActive = true;
                existing.Notes = string.IsNullOrWhiteSpace(request.Notes) ? existing.Notes : request.Notes.Trim();
                existing.LinkedByUserId = callerUserId;
                existing.LinkedAtUtc = now;
            }
            else
            {
                _db.QualityPolicyAuditLinks.Add(new QualityPolicyAuditLink
                {
                    Id = Guid.NewGuid(),
                    QualityPolicyId = policyId,
                    QualityPolicyVersionId = policy.CurrentVersionId,
                    AuditId = request.AuditId,
                    Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                    IsActive = true,
                    LinkedByUserId = callerUserId,
                    LinkedAtUtc = now
                });
            }

            policy.UpdatedByUserId = callerUserId;
            policy.UpdatedAtUtc = now;
            await _db.SaveChangesAsync();

            return (await GetPolicyByIdAsync(policyId))!;
        }

        public async Task<PolicyDetailDto?> ArchivePolicyAsync(Guid id, ArchivePolicyRequest request, Guid callerUserId)
        {
            await EnsureQualityManagerAsync(callerUserId);

            if (request == null || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 5)
            {
                throw new PolicyDomainException(PolicyErrorCodes.ValidationError, 400, "سبب الأرشفة إلزامي (5 أحرف على الأقل).");
            }

            var policy = await _db.QualityPolicies
                .Include(p => p.Versions)
                .FirstOrDefaultAsync(p => p.Id == id);

            if (policy == null)
            {
                return null;
            }

            if (string.Equals(policy.Status, "Archived", StringComparison.OrdinalIgnoreCase))
            {
                throw new PolicyDomainException(PolicyErrorCodes.PolicyArchived, 409, "السياسة مؤرشفة مسبقاً.");
            }

            var now = DateTime.UtcNow;
            policy.Status = "Archived";
            policy.ArchivedByUserId = callerUserId;
            policy.ArchivedAtUtc = now;
            policy.ArchiveReason = request.Reason.Trim();
            policy.UpdatedByUserId = callerUserId;
            policy.UpdatedAtUtc = now;

            // Preserve all Superseded historical versions untouched; mark only active/current version Archived
            var currentVer = policy.Versions.FirstOrDefault(v => v.Id == policy.CurrentVersionId);
            if (currentVer != null && currentVer.LifecycleStatus != "Superseded")
            {
                currentVer.LifecycleStatus = "Archived";
            }

            await _db.SaveChangesAsync();
            return await GetPolicyByIdAsync(policy.Id);
        }

        private async Task EnsureQualityManagerAsync(Guid callerUserId)
        {
            try
            {
                await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            }
            catch (QualityManagerAuthorizationException ex)
            {
                throw new PolicyDomainException(PolicyErrorCodes.ForbiddenRole, 403, ex.Message);
            }
        }

        private async Task<OrganizationalUnit> ResolvePilotUnitAsync(string? rawUnitCode)
        {
            if (string.IsNullOrWhiteSpace(rawUnitCode))
            {
                throw new PolicyDomainException(
                    PolicyErrorCodes.ValidationError,
                    400,
                    "يجب تحديد رمز الوحدة التنظيمية (UnitCode) بشكل صريح للسياسة.");
            }

            var requestedCode = rawUnitCode.Trim().ToUpperInvariant();
            var unit = await _db.OrganizationalUnits
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Code.ToUpper() == requestedCode);

            if (unit == null)
            {
                throw new PolicyDomainException(PolicyErrorCodes.ValidationError, 400, $"الوحدة التنظيمية '{requestedCode}' غير معرفة في قاعدة البيانات.");
            }

            if (!ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(unit))
            {
                throw new PolicyDomainException(
                    PolicyErrorCodes.ScopeViolation,
                    403,
                    $"الوحدة التنظيمية '{unit.Code}' غير مشمولة في النطاق التشغيلي للسياسات.");
            }

            return unit;
        }

        private static void ValidatePolicyRequest(SavePolicyRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.PolicyCode) || string.IsNullOrWhiteSpace(request.TitleAr))
            {
                throw new PolicyDomainException(PolicyErrorCodes.ValidationError, 400, "رمز السياسة وعنوانها العربي حقول إلزامية.");
            }

            if (string.IsNullOrWhiteSpace(request.Version))
            {
                throw new PolicyDomainException(PolicyErrorCodes.ValidationError, 400, "رقم/تسمية الإصدار حقل إلزامي.");
            }

            if (!AllowedCategories.Contains((request.Category ?? string.Empty).Trim()))
            {
                throw new PolicyDomainException(PolicyErrorCodes.ValidationError, 400, $"تصنيف السياسة '{request.Category}' غير مدعوم.");
            }

            if (!AllowedPolicyStatuses.Contains((request.Status ?? string.Empty).Trim()))
            {
                throw new PolicyDomainException(PolicyErrorCodes.ValidationError, 400, $"حالة السياسة '{request.Status}' غير مدعومة.");
            }
        }

        private static PolicyDto MapToPolicyDto(QualityPolicy p)
        {
            var currentVer = p.Versions.FirstOrDefault(v => v.Id == p.CurrentVersionId)
                             ?? p.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();

            return new PolicyDto
            {
                Id = p.Id,
                PolicyCode = p.PolicyCode,
                TitleAr = currentVer?.TitleAr ?? string.Empty,
                TitleEn = currentVer?.TitleEn ?? string.Empty,
                Category = p.Category,
                UnitCode = p.UnitCode,
                IsoClauseReference = currentVer?.IsoClauseReference,
                Version = currentVer?.VersionLabel ?? $"{p.CurrentVersionNumber}.0",
                VersionNumber = p.CurrentVersionNumber,
                CurrentVersionId = p.CurrentVersionId,
                Status = p.Status,
                EffectiveDate = currentVer?.EffectiveDate,
                ReviewDueDate = currentVer?.ReviewDueDate,
                OwnerNameAr = p.OwnerNameAr,
                OwnerNameEn = p.OwnerNameEn,
                SummaryAr = currentVer?.SummaryAr ?? string.Empty,
                SummaryEn = currentVer?.SummaryEn ?? string.Empty,
                DocumentReference = currentVer?.DocumentReference,
                OriginalFileName = currentVer?.OriginalFileName,
                MimeType = currentVer?.MimeType,
                FileSizeBytes = currentVer?.FileSizeBytes,
                Sha256Hash = currentVer?.Sha256Hash,
                VersionsCount = p.Versions.Count,
                LinkedRequirementsCount = p.RequirementLinks.Count(l => l.IsActive),
                LinkedAuditsCount = p.AuditLinks.Count(l => l.IsActive),
                ArchivedAtUtc = p.ArchivedAtUtc,
                ArchiveReason = p.ArchiveReason,
                CreatedAtUtc = p.CreatedAtUtc,
                UpdatedAtUtc = p.UpdatedAtUtc
            };
        }

        private async Task<PolicyDetailDto> MapToDetailDtoAsync(QualityPolicy p)
        {
            var summary = MapToPolicyDto(p);
            var detail = new PolicyDetailDto
            {
                Id = summary.Id,
                PolicyCode = summary.PolicyCode,
                TitleAr = summary.TitleAr,
                TitleEn = summary.TitleEn,
                Category = summary.Category,
                UnitCode = summary.UnitCode,
                IsoClauseReference = summary.IsoClauseReference,
                Version = summary.Version,
                VersionNumber = summary.VersionNumber,
                CurrentVersionId = summary.CurrentVersionId,
                Status = summary.Status,
                EffectiveDate = summary.EffectiveDate,
                ReviewDueDate = summary.ReviewDueDate,
                OwnerNameAr = summary.OwnerNameAr,
                OwnerNameEn = summary.OwnerNameEn,
                SummaryAr = summary.SummaryAr,
                SummaryEn = summary.SummaryEn,
                DocumentReference = summary.DocumentReference,
                OriginalFileName = summary.OriginalFileName,
                MimeType = summary.MimeType,
                FileSizeBytes = summary.FileSizeBytes,
                Sha256Hash = summary.Sha256Hash,
                VersionsCount = summary.VersionsCount,
                LinkedRequirementsCount = summary.LinkedRequirementsCount,
                LinkedAuditsCount = summary.LinkedAuditsCount,
                ArchivedAtUtc = summary.ArchivedAtUtc,
                ArchiveReason = summary.ArchiveReason,
                CreatedAtUtc = summary.CreatedAtUtc,
                UpdatedAtUtc = summary.UpdatedAtUtc,
                Versions = p.Versions
                    .OrderByDescending(v => v.VersionNumber)
                    .Select(MapToVersionDto)
                    .ToList(),
                LinkedRequirements = p.RequirementLinks
                    .Where(l => l.IsActive)
                    .OrderBy(l => l.IsoRequirement?.RequirementCode, StringComparer.Ordinal)
                    .Select(l => new PolicyRequirementLinkDto
                    {
                        LinkId = l.Id,
                        IsoRequirementId = l.IsoRequirementId,
                        ClauseNumber = l.IsoRequirement?.IsoClause?.ClauseNumber ?? string.Empty,
                        RequirementCode = l.IsoRequirement?.RequirementCode ?? string.Empty,
                        DescriptionAr = l.IsoRequirement?.DescriptionAr ?? string.Empty,
                        Notes = l.Notes,
                        IsActive = l.IsActive,
                        LinkedAtUtc = l.LinkedAtUtc
                    }).ToList(),
                LinkedAudits = p.AuditLinks
                    .Where(l => l.IsActive)
                    .OrderByDescending(l => l.LinkedAtUtc)
                    .Select(l => new PolicyAuditLinkDto
                    {
                        LinkId = l.Id,
                        AuditId = l.AuditId,
                        PinnedVersionId = l.QualityPolicyVersionId,
                        PinnedVersionLabel = l.QualityPolicyVersion?.VersionLabel,
                        AuditStatus = l.Audit?.CurrentStatus ?? string.Empty,
                        Notes = l.Notes,
                        IsActive = l.IsActive,
                        LinkedAtUtc = l.LinkedAtUtc
                    }).ToList()
            };

            return await Task.FromResult(detail);
        }

        private static PolicyVersionDto MapToVersionDto(QualityPolicyVersion v) => new()
        {
            Id = v.Id,
            QualityPolicyId = v.QualityPolicyId,
            VersionNumber = v.VersionNumber,
            VersionLabel = v.VersionLabel,
            TitleAr = v.TitleAr,
            TitleEn = v.TitleEn,
            SummaryAr = v.SummaryAr,
            SummaryEn = v.SummaryEn,
            IsoClauseReference = v.IsoClauseReference,
            LifecycleStatus = v.LifecycleStatus,
            SupersededByVersionId = v.SupersededByVersionId,
            SupersededAtUtc = v.SupersededAtUtc,
            EffectiveDate = v.EffectiveDate,
            ReviewDueDate = v.ReviewDueDate,
            DocumentReference = v.DocumentReference,
            OriginalFileName = v.OriginalFileName,
            MimeType = v.MimeType,
            FileSizeBytes = v.FileSizeBytes,
            Sha256Hash = v.Sha256Hash,
            ChangeNotes = v.ChangeNotes,
            CreatedByUserId = v.CreatedByUserId,
            CreatedByNameAr = v.CreatedByUser?.FullNameAr ?? "مدير الجودة",
            CreatedAtUtc = v.CreatedAtUtc
        };

        private static DateTime? NormalizeNullableUtc(DateTime? value)
        {
            if (!value.HasValue)
            {
                return null;
            }

            return value.Value.Kind switch
            {
                DateTimeKind.Utc => value.Value,
                DateTimeKind.Local => value.Value.ToUniversalTime(),
                _ => DateTime.SpecifyKind(value.Value, DateTimeKind.Utc)
            };
        }
    }
}
