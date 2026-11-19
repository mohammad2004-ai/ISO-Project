using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Services.Storage;
using ZU.IsoSystem.Api.Services.Validation;

namespace ZU.IsoSystem.Api.Services
{
    public class EvidenceService : IEvidenceService
    {
        private readonly IsoDbContext _db;
        private readonly IEvidenceStorageProvider _storageProvider;
        private readonly IFileValidator _fileValidator;
        private readonly IAuthService _authService;
        private readonly EvidenceSettings _settings;
        private readonly ILogger<EvidenceService> _logger;
        private readonly IAuthoritativeSecurityScanGateway? _scanGateway;

        public EvidenceService(
            IsoDbContext db,
            IEvidenceStorageProvider storageProvider,
            IFileValidator fileValidator,
            IAuthService authService,
            IOptions<EvidenceSettings> settings,
            ILogger<EvidenceService> logger,
            IAuthoritativeSecurityScanGateway? scanGateway = null)
        {
            _db = db;
            _storageProvider = storageProvider;
            _fileValidator = fileValidator;
            _authService = authService;
            _settings = settings.Value;
            _logger = logger;
            _scanGateway = scanGateway;
        }

        public async Task<EvidenceDocumentDto> CreateDocumentAsync(CreateEvidenceDocumentRequest request, Guid callerUserId, bool isQualityManager)
        {
            var unit = await _db.OrganizationalUnits.AsNoTracking().FirstOrDefaultAsync(u => u.Id == request.OrganizationalUnitId);
            if (unit == null)
            {
                throw new EvidenceNotFoundException(EvidenceErrorCodes.DocumentNotFound, "الوحدة التنظيمية المحددة غير موجودة.");
            }

            // V1 Operational Rule: Strict Quality Manager
            if (!isQualityManager)
            {
                throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenRole, "فقط مدير الجودة يملك صلاحية تعريف وثائق الأدلة في الإصدار الأول.");
            }

            // V1 Pilot Scope Rule: HEALTH_CENTER only
            const string V1PilotUnitCode = "HEALTH_CENTER";
            if (!string.Equals(unit.Code, V1PilotUnitCode, StringComparison.OrdinalIgnoreCase))
            {
                throw new EvidenceAccessDeniedException(
                    EvidenceErrorCodes.ScopeViolation,
                    $"نطاق العمليات التشغيلية في النسخة V1 مقصور حصراً على المركز الصحي ({V1PilotUnitCode}). الوحدة المحددة: '{unit.Code}'.");
            }

            var cleanCode = request.DocumentCode.Trim();
            var duplicate = await _db.EvidenceDocuments
                .AsNoTracking()
                .AnyAsync(d => d.OrganizationalUnitId == request.OrganizationalUnitId && d.DocumentCode == cleanCode);

            if (duplicate)
            {
                throw new EvidenceConflictException(EvidenceErrorCodes.DuplicateDocumentCode, $"رمز الوثيقة '{cleanCode}' مستخدم مسبقاً لهذه الوحدة التنظيمية.");
            }

            var document = new EvidenceDocument
            {
                Id = Guid.NewGuid(),
                OrganizationalUnitId = request.OrganizationalUnitId,
                DocumentCode = cleanCode,
                Title = request.Title.Trim(),
                Category = request.Category.Trim(),
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };

            _db.EvidenceDocuments.Add(document);
            await _db.SaveChangesAsync();

            _logger.LogInformation("Evidence document created successfully with code '{Code}' for unit '{UnitCode}'", document.DocumentCode, unit.Code);

            return new EvidenceDocumentDto
            {
                Id = document.Id,
                OrganizationalUnitId = document.OrganizationalUnitId,
                OrganizationalUnitCode = unit.Code,
                OrganizationalUnitNameAr = unit.NameAr,
                DocumentCode = document.DocumentCode,
                Title = document.Title,
                Category = document.Category,
                IsActive = document.IsActive,
                CreatedAtUtc = document.CreatedAtUtc,
                LatestVersionNumber = 0,
                TotalVersionsCount = 0
            };
        }

        private async Task<(bool EffectiveQm, bool EffectiveLa, bool EffectiveQo, Guid? OfficerUnitId)> ResolveEffectiveReadAccessAsync(
            Guid callerUserId,
            bool isQualityManager,
            bool isLeadAuditor,
            bool isQualityOfficer)
        {
            var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId);
            if (user != null)
            {
                if (!user.IsActive)
                {
                    throw new EvidenceAccessDeniedException(
                        EvidenceErrorCodes.ForbiddenRole,
                        "حساب المستخدم غير نشط ولا يملك صلاحية الوصول للأدلة.");
                }

                var hasAnyDbRoles = await _db.UserRoleAssignments
                    .AsNoTracking()
                    .AnyAsync(r => r.UserId == callerUserId);

                if (hasAnyDbRoles)
                {
                    var activeRoles = (await _db.UserRoleAssignments
                        .AsNoTracking()
                        .Where(r => r.UserId == callerUserId && r.RevokedAtUtc == null)
                        .Select(r => r.RoleName)
                        .ToListAsync())
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);

                    isQualityManager = isQualityManager && activeRoles.Contains(Security.QualityManagerAuthorizationGuard.QualityManagerRole);
                    isLeadAuditor = isLeadAuditor && activeRoles.Contains("ROLE_LEAD_AUDITOR");
                    isQualityOfficer = isQualityOfficer && activeRoles.Contains("ROLE_QUALITY_OFFICER");
                }
            }

            if (!isQualityManager && !isLeadAuditor && !isQualityOfficer)
            {
                throw new EvidenceAccessDeniedException(
                    EvidenceErrorCodes.ForbiddenRole,
                    "ليس لديك صلاحية استعراض أو تنزيل وثائق الأدلة.");
            }

            Guid? officerUnitId = null;
            if (isQualityOfficer && !isQualityManager)
            {
                if (_authService != null)
                {
                    officerUnitId = await _authService.GetActiveOfficerUnitIdAsync(callerUserId);
                }
                else
                {
                    var appt = await _db.QualityOfficerAppointments
                        .AsNoTracking()
                        .OrderByDescending(q => q.EffectiveFromUtc)
                        .FirstOrDefaultAsync(q => q.NewOfficerUserId == callerUserId
                            && q.AppointmentStatus == "Active"
                            && q.EffectiveToUtc == null);
                    officerUnitId = appt?.OrganizationalUnitId ?? await _db.UserRoleAssignments
                        .AsNoTracking()
                        .Where(r => r.UserId == callerUserId
                            && r.RevokedAtUtc == null
                            && r.OrganizationalUnitId.HasValue
                            && r.RoleName == "ROLE_QUALITY_OFFICER")
                        .OrderByDescending(r => r.AssignedAtUtc)
                        .Select(r => r.OrganizationalUnitId)
                        .FirstOrDefaultAsync();
                }
            }

            return (isQualityManager, isLeadAuditor, isQualityOfficer, officerUnitId);
        }

        private async Task<List<Guid>> GetLeadAuditorAuditIdsAsync(Guid callerUserId)
        {
            return await _db.Audits
                .AsNoTracking()
                .Where(a => a.LeadAuditorUserId == callerUserId)
                .Select(a => a.Id)
                .ToListAsync();
        }

        private async Task<bool> IsLeadAuditorAssignedToDocumentAsync(Guid documentId, Guid callerUserId)
        {
            var ledAuditIds = await GetLeadAuditorAuditIdsAsync(callerUserId);
            if (ledAuditIds.Count == 0)
            {
                return false;
            }

            if (await _db.EvidenceVersions
                .AsNoTracking()
                .AnyAsync(v => v.EvidenceDocumentId == documentId && v.AuditId.HasValue && ledAuditIds.Contains(v.AuditId.Value)))
            {
                return true;
            }

            var docVersionIds = await _db.EvidenceVersions
                .AsNoTracking()
                .Where(v => v.EvidenceDocumentId == documentId)
                .Select(v => v.Id)
                .ToListAsync();

            if (docVersionIds.Count > 0 && await _db.EvidenceRequirementMappings
                .AsNoTracking()
                .AnyAsync(m => docVersionIds.Contains(m.EvidenceVersionId) && ledAuditIds.Contains(m.AuditId)))
            {
                return true;
            }

            return await _db.AuditChecklistEvidenceLinks
                .AsNoTracking()
                .AnyAsync(l => l.EvidenceDocumentId == documentId && ledAuditIds.Contains(l.AuditId));
        }

        private async Task<bool> IsLeadAuditorAssignedToVersionAsync(EvidenceVersion version, Guid callerUserId)
        {
            var ledAuditIds = await GetLeadAuditorAuditIdsAsync(callerUserId);
            if (ledAuditIds.Count == 0)
            {
                return false;
            }

            if (version.AuditId.HasValue && ledAuditIds.Contains(version.AuditId.Value))
            {
                return true;
            }

            if (await _db.EvidenceRequirementMappings
                .AsNoTracking()
                .AnyAsync(m => m.EvidenceVersionId == version.Id && ledAuditIds.Contains(m.AuditId)))
            {
                return true;
            }

            return await _db.AuditChecklistEvidenceLinks
                .AsNoTracking()
                .AnyAsync(l => l.EvidenceVersionId == version.Id && ledAuditIds.Contains(l.AuditId));
        }

        private async Task<Audit> LoadAndAuthorizeAuditReadAsync(
            Guid auditId,
            Guid callerUserId,
            bool isQualityManager,
            bool isLeadAuditor,
            bool isQualityOfficer,
            string deniedMessage)
        {
            var (effectiveQm, effectiveLa, effectiveQo, officerUnitId) =
                await ResolveEffectiveReadAccessAsync(callerUserId, isQualityManager, isLeadAuditor, isQualityOfficer);

            var audit = await _db.Audits
                .Include(a => a.OrganizationalUnit)
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == auditId);

            if (audit == null)
            {
                if (!effectiveQm)
                {
                    throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenAuditAccess, deniedMessage);
                }
                throw new EvidenceNotFoundException(EvidenceErrorCodes.AuditNotFound, "عملية التدقيق المحددة غير موجودة.");
            }

            var allowed = effectiveQm
                || (effectiveQo && officerUnitId.HasValue && officerUnitId.Value == audit.OrganizationalUnitId)
                || (effectiveLa && audit.LeadAuditorUserId == callerUserId);

            if (!allowed)
            {
                var errorCode = effectiveQo && !effectiveLa
                    ? EvidenceErrorCodes.ForbiddenUnitAccess
                    : EvidenceErrorCodes.ForbiddenAuditAccess;
                throw new EvidenceAccessDeniedException(errorCode, deniedMessage);
            }

            return audit;
        }

        public async Task<List<EvidenceDocumentDto>> GetDocumentsAsync(Guid? organizationalUnitId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
        {
            var (effectiveQm, effectiveLa, effectiveQo, officerUnitId) =
                await ResolveEffectiveReadAccessAsync(callerUserId, isQualityManager, isLeadAuditor, isQualityOfficer);

            var query = _db.EvidenceDocuments
                .Include(d => d.OrganizationalUnit)
                .Include(d => d.Versions)
                .AsNoTracking();

            if (!effectiveQm)
            {
                var allowedUnits = new HashSet<Guid>();
                if (effectiveQo && officerUnitId.HasValue)
                {
                    allowedUnits.Add(officerUnitId.Value);
                }
                if (effectiveLa)
                {
                    var ledUnits = await _db.Audits
                        .AsNoTracking()
                        .Where(a => a.LeadAuditorUserId == callerUserId)
                        .Select(a => a.OrganizationalUnitId)
                        .Distinct()
                        .ToListAsync();
                    foreach (var u in ledUnits)
                    {
                        allowedUnits.Add(u);
                    }
                }

                if (allowedUnits.Count == 0)
                {
                    if (organizationalUnitId.HasValue)
                    {
                        throw new EvidenceAccessDeniedException(
                            effectiveQo && !effectiveLa ? EvidenceErrorCodes.ForbiddenUnitAccess : EvidenceErrorCodes.ForbiddenAuditAccess,
                            "ليس لديك صلاحية استعراض وثائق هذه الوحدة التنظيمية.");
                    }
                    return new List<EvidenceDocumentDto>();
                }

                if (organizationalUnitId.HasValue)
                {
                    if (!allowedUnits.Contains(organizationalUnitId.Value))
                    {
                        throw new EvidenceAccessDeniedException(
                            effectiveQo && !effectiveLa ? EvidenceErrorCodes.ForbiddenUnitAccess : EvidenceErrorCodes.ForbiddenAuditAccess,
                            "ليس لديك صلاحية استعراض وثائق خارج وحدتك التنظيمية أو عمليات التدقيق المكلف بها.");
                    }
                    query = query.Where(d => d.OrganizationalUnitId == organizationalUnitId.Value);
                }
                else
                {
                    query = query.Where(d => allowedUnits.Contains(d.OrganizationalUnitId));
                }
            }
            else if (organizationalUnitId.HasValue)
            {
                query = query.Where(d => d.OrganizationalUnitId == organizationalUnitId.Value);
            }

            var documents = await query
                .OrderBy(d => d.DocumentCode)
                .ToListAsync();

            return documents.Select(d => new EvidenceDocumentDto
            {
                Id = d.Id,
                OrganizationalUnitId = d.OrganizationalUnitId,
                OrganizationalUnitCode = d.OrganizationalUnit.Code,
                OrganizationalUnitNameAr = d.OrganizationalUnit.NameAr,
                DocumentCode = d.DocumentCode,
                Title = d.Title,
                Category = d.Category,
                IsActive = d.IsActive,
                CreatedAtUtc = d.CreatedAtUtc,
                LatestVersionNumber = d.Versions.Count > 0 ? d.Versions.Max(v => v.VersionNumber) : 0,
                TotalVersionsCount = d.Versions.Count
            }).ToList();
        }

        public async Task<EvidenceDocumentDto?> GetDocumentByIdAsync(Guid documentId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
        {
            var (effectiveQm, effectiveLa, effectiveQo, officerUnitId) =
                await ResolveEffectiveReadAccessAsync(callerUserId, isQualityManager, isLeadAuditor, isQualityOfficer);

            var document = await _db.EvidenceDocuments
                .Include(d => d.OrganizationalUnit)
                .Include(d => d.Versions)
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.Id == documentId);

            if (document == null)
            {
                if (!effectiveQm)
                {
                    throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenAuditAccess, "ليس لديك صلاحية استعراض هذه الوثيقة.");
                }
                return null;
            }

            var allowed = effectiveQm
                || (effectiveQo && officerUnitId.HasValue && officerUnitId.Value == document.OrganizationalUnitId)
                || (effectiveLa && await IsLeadAuditorAssignedToDocumentAsync(documentId, callerUserId));

            if (!allowed)
            {
                var errorCode = effectiveQo && !effectiveLa
                    ? EvidenceErrorCodes.ForbiddenUnitAccess
                    : EvidenceErrorCodes.ForbiddenAuditAccess;
                throw new EvidenceAccessDeniedException(errorCode, "ليس لديك صلاحية استعراض هذه الوثيقة.");
            }

            return new EvidenceDocumentDto
            {
                Id = document.Id,
                OrganizationalUnitId = document.OrganizationalUnitId,
                OrganizationalUnitCode = document.OrganizationalUnit.Code,
                OrganizationalUnitNameAr = document.OrganizationalUnit.NameAr,
                DocumentCode = document.DocumentCode,
                Title = document.Title,
                Category = document.Category,
                IsActive = document.IsActive,
                CreatedAtUtc = document.CreatedAtUtc,
                LatestVersionNumber = document.Versions.Count > 0 ? document.Versions.Max(v => v.VersionNumber) : 0,
                TotalVersionsCount = document.Versions.Count
            };
        }

        public async Task<EvidenceVersionDto> UploadVersionAsync(UploadEvidenceVersionRequest request, IFormFile file, Guid callerUserId, bool isQualityManager, bool isQualityOfficer)
        {
            // 1. Layered File Security & Format Validation
            var validation = await _fileValidator.ValidateFileAsync(file);
            if (!validation.IsValid)
            {
                throw new EvidenceValidationException(validation.ErrorCode ?? EvidenceErrorCodes.InvalidFileSignature, validation.ErrorMessage ?? "فشل التحقق من الملف.");
            }

            // 2. Audit Existence and Lifecycle State Invariant Guard
            var audit = await _db.Audits.Include(a => a.OrganizationalUnit).FirstOrDefaultAsync(a => a.Id == request.AuditId);
            if (audit == null)
            {
                throw new EvidenceNotFoundException(EvidenceErrorCodes.AuditNotFound, "عملية التدقيق المحددة غير موجودة.");
            }

            // Invariant: Uploads strictly permitted only during EvidenceCollection
            if (!string.Equals(audit.CurrentStatus, "EvidenceCollection", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Upload blocked: Audit '{AuditId}' is in status '{Status}', not 'EvidenceCollection'", audit.Id, audit.CurrentStatus);
                throw new EvidenceValidationException(EvidenceErrorCodes.AuditNotInEvidenceCollection,
                    $"لا يمكن رفع أدلة لعملية التدقيق في حالتها الحالية ({audit.CurrentStatus}). يجب أن تكون عملية التدقيق في حالة جمع الأدلة (EvidenceCollection).");
            }

            // 3. User Role Authorization: Strict Quality Manager in V1
            if (!isQualityManager)
            {
                throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenRole, "فقط مدير الجودة يملك صلاحية رفع الأدلة في الإصدار الأول.");
            }

            // V1 Pilot Scope Rule: HEALTH_CENTER only
            const string V1PilotUnitCode = "HEALTH_CENTER";
            if (audit.OrganizationalUnit == null ||
                !string.Equals(audit.OrganizationalUnit.Code, V1PilotUnitCode, StringComparison.OrdinalIgnoreCase))
            {
                throw new EvidenceAccessDeniedException(
                    EvidenceErrorCodes.ScopeViolation,
                    $"نطاق العمليات التشغيلية في النسخة V1 مقصور حصراً على المركز الصحي ({V1PilotUnitCode}).");
            }

            // 4. Document Verification
            var document = await _db.EvidenceDocuments.FirstOrDefaultAsync(d => d.Id == request.EvidenceDocumentId);
            if (document == null)
            {
                throw new EvidenceNotFoundException(EvidenceErrorCodes.DocumentNotFound, "وثيقة الدليل المحددة غير موجودة.");
            }

            if (document.OrganizationalUnitId != audit.OrganizationalUnitId)
            {
                throw new EvidenceValidationException(EvidenceErrorCodes.DocumentUnitMismatch, "وثيقة الدليل لا تنتمي لنفس الوحدة الخاضعة لهذا التدقيق.");
            }

            // Concurrency Hardening: Begin explicit transaction and lock Audit and Document rows in deterministic order
            await using var transaction = await _db.BeginStorageTransactionAsync();
            string? relativeStoragePath = null;
            var versionId = Guid.NewGuid();

            try
            {
                if (_db.IsRealRelationalDatabase)
                {
                    // Lock Audit row FOR UPDATE to serialize cumulative budget checks
                    await _db.Database.ExecuteSqlRawAsync(
                        "SELECT id FROM audits WHERE id = {0} FOR UPDATE", audit.Id);

                    // Lock Document row FOR UPDATE to serialize version numbering
                    await _db.Database.ExecuteSqlRawAsync(
                        "SELECT id FROM evidence_documents WHERE id = {0} FOR UPDATE", document.Id);
                }

                // 5. Cumulative Audit Storage Limit Guard (Accurate distinct version accounting)
                var currentUsage = await _db.EvidenceVersions
                    .Where(v => v.AuditId == audit.Id || _db.EvidenceRequirementMappings.Any(m => m.AuditId == audit.Id && m.EvidenceVersionId == v.Id))
                    .Select(v => v.FileSizeBytes)
                    .SumAsync();

                if (currentUsage + validation.FileSizeBytes > _settings.MaxAuditCumulativeSizeBytes)
                {
                    _logger.LogWarning("Audit cumulative storage limit exceeded for audit '{AuditId}'. Current: {Current}, Attempted: {Attempted}, Max: {Max}",
                        audit.Id, currentUsage, validation.FileSizeBytes, _settings.MaxAuditCumulativeSizeBytes);
                    throw new EvidenceValidationException(EvidenceErrorCodes.AuditCumulativeSizeExceeded,
                        $"تم تجاوز السقف التراكمي المسموح به لحجم أدلة هذا التدقيق ({_settings.MaxAuditCumulativeSizeBytes / (1024 * 1024)} ميجابايت).");
                }

                // 6. Duplicate Content Check (Same hash uploaded for same document)
                var duplicateContent = await _db.EvidenceVersions
                    .AnyAsync(v => v.EvidenceDocumentId == document.Id && v.Sha256Hash == validation.Sha256Hash);

                if (duplicateContent)
                {
                    throw new EvidenceConflictException(EvidenceErrorCodes.DuplicateVersionContent, "تم رفع نسخة سابقة مطابقة تماماً لمحتوى هذا الملف ضمن نفس الوثيقة.");
                }

                // 7. Concurrency-safe Version Number Calculation (Deterministic under document row lock)
                var maxVersion = await _db.EvidenceVersions
                    .Where(v => v.EvidenceDocumentId == document.Id)
                    .MaxAsync(v => (int?)v.VersionNumber) ?? 0;

                var nextVersionNumber = maxVersion + 1;

                // 8. Generate Storage Filename and Write to Disk
                relativeStoragePath = $"{audit.OrganizationalUnitId:N}/{DateTime.UtcNow.Year}/{versionId:N}.bin";

                using var memoryStream = new MemoryStream((int)file.Length);
                await file.CopyToAsync(memoryStream);
                memoryStream.Position = 0;

                await _storageProvider.SaveAsync(memoryStream, relativeStoragePath);

                // 9. Persist Metadata & Requirement Mapping in Database Transaction
                var metadata = new
                {
                    originalFileName = validation.SanitizedFileName,
                    detectedMime = validation.DetectedMimeType,
                    sha256 = validation.Sha256Hash
                };

                var version = new EvidenceVersion
                {
                    Id = versionId,
                    AuditId = audit.Id,
                    EvidenceDocumentId = document.Id,
                    VersionNumber = nextVersionNumber,
                    Sha256Hash = validation.Sha256Hash,
                    StoragePath = relativeStoragePath,
                    FileSizeBytes = validation.FileSizeBytes,
                    MimeType = validation.DetectedMimeType,
                    UploadedByUserId = callerUserId,
                    UploadedAtUtc = DateTime.UtcNow,
                    RevisionReason = request.RevisionReason.Trim(),
                    TechnicalValidationStatus = "Validated",
                    FileSecurityScanStatus = "PendingScan",
                    LifecycleStatus = "Active",
                    SupersededByVersionId = null,
                    ValidationScannedAtUtc = DateTime.UtcNow,
                    ValidationNotes = JsonSerializer.Serialize(metadata)
                };

                _db.EvidenceVersions.Add(version);

                // If requirement ID specified, create immediate mapping
                if (request.IsoRequirementId.HasValue)
                {
                    var reqExists = await _db.IsoRequirements.AnyAsync(r => r.Id == request.IsoRequirementId.Value);
                    if (!reqExists)
                    {
                        throw new EvidenceNotFoundException(EvidenceErrorCodes.IsoRequirementNotFound, "متطلب الأيزو المحدد غير موجود.");
                    }

                    var mappingPendingScan = !string.Equals(
                        version.FileSecurityScanStatus,
                        FileSecurityScanStatuses.Passed,
                        StringComparison.Ordinal);

                    var mapping = new EvidenceRequirementMapping
                    {
                        Id = Guid.NewGuid(),
                        AuditId = audit.Id,
                        IsoRequirementId = request.IsoRequirementId.Value,
                        EvidenceVersionId = version.Id,
                        SufficiencyStatus = "NotEvaluated",
                        MappingOperationalStatus = mappingPendingScan
                            ? MappingOperationalStatuses.PendingScan
                            : MappingOperationalStatuses.Active,
                        StatusReason = mappingPendingScan
                            ? "بانتظار إتمام الفحص الأمني للملف قبل تفعيل الربط للتقييم."
                            : null,
                        IsActive = !mappingPendingScan,
                        CreatedAtUtc = DateTime.UtcNow
                    };
                    _db.EvidenceRequirementMappings.Add(mapping);
                }

                await _db.SaveChangesAsync();
                if (transaction != null) await transaction.CommitAsync();

                var uploader = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId);

                return MapVersionToDto(version, document, uploader?.FullNameAr, validation.SanitizedFileName);
            }
            catch (Exception ex)
            {
                if (transaction != null) await transaction.RollbackAsync();
                _logger.LogError(ex, "Database persistence failed for version '{VersionId}'. Rolling back physical file at '{StoragePath}'", versionId, relativeStoragePath);
                if (relativeStoragePath != null)
                {
                    await _storageProvider.DeleteAsync(relativeStoragePath);
                }
                throw;
            }
        }

        public async Task<AuditEvidenceSummaryDto> GetAuditEvidenceAsync(Guid auditId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
        {
            var audit = await LoadAndAuthorizeAuditReadAsync(
                auditId,
                callerUserId,
                isQualityManager,
                isLeadAuditor,
                isQualityOfficer,
                "ليس لديك صلاحية استعراض أدلة هذا التدقيق.");

            var mappings = await _db.EvidenceRequirementMappings
                .Include(m => m.IsoRequirement)
                .Include(m => m.EvidenceVersion)
                    .ThenInclude(v => v.EvidenceDocument)
                .Include(m => m.ReviewedByUser)
                .Where(m => m.AuditId == auditId)
                .OrderBy(m => m.IsoRequirement.RequirementCode)
                .AsNoTracking()
                .ToListAsync();

            var mappingDtos = mappings.Select(m =>
            {
                var originalName = ExtractOriginalFileName(m.EvidenceVersion.ValidationNotes, m.EvidenceVersion.EvidenceDocument.Title);
                return new EvidenceRequirementMappingDto
                {
                    Id = m.Id,
                    AuditId = m.AuditId,
                    IsoRequirementId = m.IsoRequirementId,
                    RequirementCode = m.IsoRequirement.RequirementCode,
                    RequirementDescriptionAr = m.IsoRequirement.DescriptionAr,
                    EvidenceVersionId = m.EvidenceVersionId,
                    EvidenceDocumentId = m.EvidenceVersion.EvidenceDocumentId,
                    DocumentCode = m.EvidenceVersion.EvidenceDocument.DocumentCode,
                    DocumentTitle = m.EvidenceVersion.EvidenceDocument.Title,
                    VersionNumber = m.EvidenceVersion.VersionNumber,
                    OriginalFileName = originalName,
                    FileSizeBytes = m.EvidenceVersion.FileSizeBytes,
                    MimeType = m.EvidenceVersion.MimeType,
                    Sha256Hash = m.EvidenceVersion.Sha256Hash,
                    SufficiencyStatus = m.SufficiencyStatus,
                    MappingOperationalStatus = m.MappingOperationalStatus,
                    StatusReason = m.StatusReason,
                    IsActive = m.IsActive,
                    ReviewedByUserId = m.ReviewedByUserId,
                    ReviewedByNameAr = m.ReviewedByUser?.FullNameAr,
                    ReviewedAtUtc = m.ReviewedAtUtc,
                    AuditorComments = m.AuditorComments,
                    CreatedAtUtc = m.CreatedAtUtc
                };
            }).ToList();

            // Calculate distinct audit versions for accurate cumulative storage and evidence counts
            var distinctAuditVersions = await _db.EvidenceVersions
                .Where(v => v.AuditId == auditId || _db.EvidenceRequirementMappings.Any(m => m.AuditId == auditId && m.EvidenceVersionId == v.Id))
                .Select(v => new { v.Id, v.FileSizeBytes })
                .Distinct()
                .ToListAsync();

            return new AuditEvidenceSummaryDto
            {
                AuditId = audit.Id,
                CurrentStatus = audit.CurrentStatus,
                OrganizationalUnitId = audit.OrganizationalUnitId,
                OrganizationalUnitNameAr = audit.OrganizationalUnit.NameAr,
                TotalEvidenceCount = distinctAuditVersions.Count,
                TotalFileSizeBytes = distinctAuditVersions.Sum(v => v.FileSizeBytes),
                Mappings = mappingDtos
            };
        }

        public async Task<(Stream FileStream, string MimeType, string OriginalFileName)> DownloadVersionAsync(Guid versionId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
        {
            var (effectiveQm, effectiveLa, effectiveQo, officerUnitId) =
                await ResolveEffectiveReadAccessAsync(callerUserId, isQualityManager, isLeadAuditor, isQualityOfficer);

            var version = await _db.EvidenceVersions
                .Include(v => v.EvidenceDocument)
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.Id == versionId);

            if (version == null)
            {
                if (!effectiveQm)
                {
                    throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenAuditAccess, "ليس لديك صلاحية تنزيل هذا الدليل.");
                }
                throw new EvidenceNotFoundException(EvidenceErrorCodes.VersionNotFound, "نسخة الدليل المحددة غير موجودة.");
            }

            var allowed = effectiveQm
                || (effectiveQo && officerUnitId.HasValue && officerUnitId.Value == version.EvidenceDocument.OrganizationalUnitId)
                || (effectiveLa && await IsLeadAuditorAssignedToVersionAsync(version, callerUserId));

            if (!allowed)
            {
                var errorCode = effectiveQo && !effectiveLa
                    ? EvidenceErrorCodes.ForbiddenUnitAccess
                    : EvidenceErrorCodes.ForbiddenAuditAccess;
                throw new EvidenceAccessDeniedException(errorCode, "ليس لديك صلاحية تنزيل هذا الدليل.");
            }

            var originalFileName = ExtractOriginalFileName(version.ValidationNotes, version.EvidenceDocument.Title);
            var stream = await _storageProvider.OpenReadAsync(version.StoragePath);

            return (stream, version.MimeType, originalFileName);
        }

        public async Task<EvidenceRequirementMappingDto> MapRequirementAsync(CreateEvidenceRequirementMappingRequest request, Guid callerUserId, bool isQualityManager, bool isQualityOfficer)
        {
            var audit = await _db.Audits.Include(a => a.OrganizationalUnit).AsNoTracking().FirstOrDefaultAsync(a => a.Id == request.AuditId);
            if (audit == null)
            {
                throw new EvidenceNotFoundException(EvidenceErrorCodes.AuditNotFound, "عملية التدقيق المحددة غير موجودة.");
            }

            // V1 Pilot Scope Rule: HEALTH_CENTER only
            const string V1PilotUnitCode = "HEALTH_CENTER";
            if (audit.OrganizationalUnit == null ||
                !string.Equals(audit.OrganizationalUnit.Code, V1PilotUnitCode, StringComparison.OrdinalIgnoreCase))
            {
                throw new EvidenceAccessDeniedException(
                    EvidenceErrorCodes.ScopeViolation,
                    $"نطاق العمليات التشغيلية في النسخة V1 مقصور حصراً على المركز الصحي ({V1PilotUnitCode}).");
            }

            if (!string.Equals(audit.CurrentStatus, "EvidenceCollection", StringComparison.OrdinalIgnoreCase))
            {
                throw new EvidenceValidationException(EvidenceErrorCodes.AuditNotInEvidenceCollection, "لا يمكن ربط الأدلة إلا أثناء مرحلة جمع الأدلة (EvidenceCollection).");
            }

            // V1 Operational Rule: Strict Quality Manager
            if (!isQualityManager)
            {
                throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenRole, "فقط مدير الجودة يملك صلاحية ربط الأدلة بالمتطلبات في الإصدار الأول.");
            }

            var requirement = await _db.IsoRequirements.AsNoTracking().FirstOrDefaultAsync(r => r.Id == request.IsoRequirementId);
            if (requirement == null)
            {
                throw new EvidenceNotFoundException(EvidenceErrorCodes.IsoRequirementNotFound, "متطلب الأيزو المحدد غير موجود.");
            }

            var version = await _db.EvidenceVersions.Include(v => v.EvidenceDocument).AsNoTracking().FirstOrDefaultAsync(v => v.Id == request.EvidenceVersionId);
            if (version == null)
            {
                throw new EvidenceNotFoundException(EvidenceErrorCodes.VersionNotFound, "نسخة الدليل المحددة غير موجودة.");
            }

            if (version.EvidenceDocument.OrganizationalUnitId != audit.OrganizationalUnitId)
            {
                throw new EvidenceValidationException(EvidenceErrorCodes.DocumentUnitMismatch, "وثيقة الدليل لا تنتمي لنفس وحدة التدقيق.");
            }

            // Stage D — Prevent mapping to superseded, revoked, or cross-audit versions
            if (!string.Equals(version.LifecycleStatus, "Active", StringComparison.Ordinal) ||
                version.SupersededByVersionId.HasValue)
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.InactiveOrUnscannedVersionMappingForbidden,
                    "لا يمكن ربط متطلب بنسخة دليل مستبدلة (Superseded) أو ملغاة (Revoked).");
            }

            // Stage D & Option B — Reject failed/quarantined versions; keep PendingScan mappings inactive until scan passes
            if (string.Equals(version.FileSecurityScanStatus, FileSecurityScanStatuses.Failed, StringComparison.Ordinal) ||
                string.Equals(version.FileSecurityScanStatus, FileSecurityScanStatuses.Quarantined, StringComparison.Ordinal))
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.InactiveOrUnscannedVersionMappingForbidden,
                    $"لا يمكن ربط متطلب بنسخة دليل فشلت في الفحص الأمني أو حُجرت ({version.FileSecurityScanStatus}).");
            }

            if (version.AuditId.HasValue && version.AuditId.Value != request.AuditId)
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.SupersessionCrossAuditForbidden,
                    "لا يمكن ربط نسخة دليل تنتمي لعملية تدقيق أخرى مختلفة.");
            }

            var duplicate = await _db.EvidenceRequirementMappings
                .AnyAsync(m => m.AuditId == request.AuditId && m.IsoRequirementId == request.IsoRequirementId && m.EvidenceVersionId == request.EvidenceVersionId);

            if (duplicate)
            {
                throw new EvidenceConflictException(EvidenceErrorCodes.DuplicateRequirementMapping, "تم ربط هذه النسخة بهذا المتطلب مسبقاً لهذا التدقيق.");
            }

            var isScanPassed = string.Equals(version.FileSecurityScanStatus, FileSecurityScanStatuses.Passed, StringComparison.Ordinal);

            var mapping = new EvidenceRequirementMapping
            {
                Id = Guid.NewGuid(),
                AuditId = request.AuditId,
                IsoRequirementId = request.IsoRequirementId,
                EvidenceVersionId = request.EvidenceVersionId,
                SufficiencyStatus = "NotEvaluated",
                MappingOperationalStatus = isScanPassed
                    ? MappingOperationalStatuses.Active
                    : MappingOperationalStatuses.PendingScan,
                StatusReason = isScanPassed
                    ? null
                    : "بانتظار إتمام الفحص الأمني للملف قبل تفعيل الربط للتقييم.",
                IsActive = isScanPassed,
                CreatedAtUtc = DateTime.UtcNow
            };

            _db.EvidenceRequirementMappings.Add(mapping);
            await _db.SaveChangesAsync();

            var originalName = ExtractOriginalFileName(version.ValidationNotes, version.EvidenceDocument.Title);

            return new EvidenceRequirementMappingDto
            {
                Id = mapping.Id,
                AuditId = mapping.AuditId,
                IsoRequirementId = mapping.IsoRequirementId,
                RequirementCode = requirement.RequirementCode,
                RequirementDescriptionAr = requirement.DescriptionAr,
                EvidenceVersionId = mapping.EvidenceVersionId,
                EvidenceDocumentId = version.EvidenceDocumentId,
                DocumentCode = version.EvidenceDocument.DocumentCode,
                DocumentTitle = version.EvidenceDocument.Title,
                VersionNumber = version.VersionNumber,
                OriginalFileName = originalName,
                FileSizeBytes = version.FileSizeBytes,
                MimeType = version.MimeType,
                Sha256Hash = version.Sha256Hash,
                SufficiencyStatus = mapping.SufficiencyStatus,
                MappingOperationalStatus = mapping.MappingOperationalStatus,
                StatusReason = mapping.StatusReason,
                IsActive = mapping.IsActive,
                CreatedAtUtc = mapping.CreatedAtUtc
            };
        }

        public async Task<EvidenceRequirementMappingDto> EvaluateSufficiencyAsync(Guid mappingId, EvaluateEvidenceSufficiencyRequest request, Guid callerUserId, bool isQualityManager)
        {
            // Mandatory Governance Rule: Quality Manager performs technical evidence sufficiency evaluation in V1
            if (!isQualityManager)
            {
                _logger.LogWarning("Sufficiency evaluation rejected: Caller '{CallerId}' does not have ROLE_QUALITY_MANAGER", callerUserId);
                throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenRole,
                    "فقط مدير الجودة يملك صلاحية تقييم كفاية الأدلة في الإصدار الأول.");
            }

            var mapping = await _db.EvidenceRequirementMappings
                .Include(m => m.Audit)
                    .ThenInclude(a => a.OrganizationalUnit)
                .Include(m => m.IsoRequirement)
                .Include(m => m.EvidenceVersion)
                    .ThenInclude(v => v.EvidenceDocument)
                .FirstOrDefaultAsync(m => m.Id == mappingId);

            if (mapping == null)
            {
                throw new EvidenceNotFoundException(EvidenceErrorCodes.MappingNotFound, "سجل ربط متطلب الدليل غير موجود.");
            }

            // 1. Authoritative V1 pilot scope enforcement: Health Center only
            const string V1PilotUnitCode = "HEALTH_CENTER";
            if (mapping.Audit.OrganizationalUnit == null ||
                !string.Equals(mapping.Audit.OrganizationalUnit.Code, V1PilotUnitCode, StringComparison.OrdinalIgnoreCase))
            {
                throw new EvidenceAccessDeniedException(
                    EvidenceErrorCodes.ScopeViolation,
                    $"نطاق العمليات التشغيلية في النسخة V1 مقصور حصراً على المركز الصحي ({V1PilotUnitCode}).");
            }

            // 2. DEF-FLASH-04: Audit Lifecycle Invariant Guard
            if (string.Equals(mapping.Audit.CurrentStatus, "Closed", StringComparison.OrdinalIgnoreCase))
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.AuditClosedEvaluationForbidden,
                    "لا يمكن تقييم كفاية الدليل لعملية تدقيق مغلقة (Audit is Closed).");
            }

            var allowedAuditStates = new[] { "EvidenceCollection", "Assessment" };
            if (!allowedAuditStates.Contains(mapping.Audit.CurrentStatus, StringComparer.OrdinalIgnoreCase))
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.AuditNotInEvaluationState,
                    $"لا يمكن تقييم كفاية الدليل في حالة التدقيق الحالية ({mapping.Audit.CurrentStatus}). التقييم مسموح فقط أثناء مرحلتي جمع الأدلة (EvidenceCollection) والتقييم (Assessment).");
            }

            // 3. Option B Security Gate: Reject inactive mappings or unscanned/revoked/superseded versions
            var useExplicitTx = _db.SupportsTransactions && !_db.HasActiveStorageTransaction;
            await using var tx = useExplicitTx ? await _db.BeginStorageTransactionAsync() : null;

            if (_db.IsRealRelationalDatabase)
            {
                var freshVersion = await _db.EvidenceVersions
                    .FromSqlRaw("SELECT * FROM public.evidence_versions WHERE id = {0} FOR SHARE", mapping.EvidenceVersionId)
                    .AsNoTracking()
                    .FirstOrDefaultAsync();

                if (freshVersion != null)
                {
                    mapping.EvidenceVersion.FileSecurityScanStatus = freshVersion.FileSecurityScanStatus;
                    mapping.EvidenceVersion.LifecycleStatus = freshVersion.LifecycleStatus;
                    mapping.EvidenceVersion.SupersededByVersionId = freshVersion.SupersededByVersionId;
                }
            }

            if (!mapping.IsActive || !string.Equals(mapping.MappingOperationalStatus, MappingOperationalStatuses.Active, StringComparison.Ordinal))
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.InactiveOrUnscannedVersionMappingForbidden,
                    $"لا يمكن تقييم كفاية ربط غير نشط ({mapping.MappingOperationalStatus}). يجب أن يكون الفحص الأمني مكتملاً (Passed) والربط مفعلاً.");
            }

            if (!string.Equals(mapping.EvidenceVersion.LifecycleStatus, EvidenceLifecycleStatuses.Active, StringComparison.Ordinal) ||
                mapping.EvidenceVersion.SupersededByVersionId.HasValue ||
                !string.Equals(mapping.EvidenceVersion.FileSecurityScanStatus, FileSecurityScanStatuses.Passed, StringComparison.Ordinal))
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.InactiveOrUnscannedVersionMappingForbidden,
                    $"لا يمكن تقييم كفاية نسخة دليل قبل اجتياز الفحص الأمني أو بعد إلغائها/استبدالها (Lifecycle={mapping.EvidenceVersion.LifecycleStatus}, Scan={mapping.EvidenceVersion.FileSecurityScanStatus}).");
            }

            // Valid status values check
            var validStatuses = new[] { "Sufficient", "PartiallySufficient", "Insufficient" };
            if (!validStatuses.Contains(request.SufficiencyStatus, StringComparer.OrdinalIgnoreCase))
            {
                throw new EvidenceValidationException(EvidenceErrorCodes.InvalidSufficiencyStatus,
                    "حالة كفاية الدليل غير صالحة. الحالات المقبولة فقط: Sufficient (مستوفٍ)، PartiallySufficient (مستوفٍ جزئياً)، Insufficient (غير مستوفٍ).");
            }

            mapping.SufficiencyStatus = request.SufficiencyStatus;
            mapping.ReviewedByUserId = callerUserId;
            mapping.ReviewedAtUtc = DateTime.UtcNow;
            mapping.AuditorComments = request.AuditorComments?.Trim();

            await _db.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();

            var reviewer = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId);
            var originalName = ExtractOriginalFileName(mapping.EvidenceVersion.ValidationNotes, mapping.EvidenceVersion.EvidenceDocument.Title);

            _logger.LogInformation("Evidence sufficiency evaluated for mapping '{MappingId}' as '{Status}' by Quality Manager '{ReviewerName}'",
                mapping.Id, mapping.SufficiencyStatus, reviewer?.FullNameAr);

            return new EvidenceRequirementMappingDto
            {
                Id = mapping.Id,
                AuditId = mapping.AuditId,
                IsoRequirementId = mapping.IsoRequirementId,
                RequirementCode = mapping.IsoRequirement.RequirementCode,
                RequirementDescriptionAr = mapping.IsoRequirement.DescriptionAr,
                EvidenceVersionId = mapping.EvidenceVersionId,
                EvidenceDocumentId = mapping.EvidenceVersion.EvidenceDocumentId,
                DocumentCode = mapping.EvidenceVersion.EvidenceDocument.DocumentCode,
                DocumentTitle = mapping.EvidenceVersion.EvidenceDocument.Title,
                VersionNumber = mapping.EvidenceVersion.VersionNumber,
                OriginalFileName = originalName,
                FileSizeBytes = mapping.EvidenceVersion.FileSizeBytes,
                MimeType = mapping.EvidenceVersion.MimeType,
                Sha256Hash = mapping.EvidenceVersion.Sha256Hash,
                SufficiencyStatus = mapping.SufficiencyStatus,
                ReviewedByUserId = mapping.ReviewedByUserId,
                ReviewedByNameAr = reviewer?.FullNameAr,
                ReviewedAtUtc = mapping.ReviewedAtUtc,
                AuditorComments = mapping.AuditorComments,
                CreatedAtUtc = mapping.CreatedAtUtc
            };
        }

        private static string ExtractOriginalFileName(string? validationNotes, string fallbackTitle)
        {
            if (!string.IsNullOrWhiteSpace(validationNotes))
            {
                try
                {
                    using var doc = JsonDocument.Parse(validationNotes);
                    if (doc.RootElement.TryGetProperty("originalFileName", out var prop))
                    {
                        var name = prop.GetString();
                        if (!string.IsNullOrWhiteSpace(name))
                        {
                            return name;
                        }
                    }
                }
                catch
                {
                    // Ignore JSON parse errors and fallback
                }
            }

            return $"{fallbackTitle}.bin";
        }

        public async Task<EvidenceVersionDto> SupersedeVersionAsync(
            SupersedeEvidenceVersionRequest request,
            Guid callerUserId,
            bool isQualityManager,
            bool isQualityOfficer)
        {
            if (request == null || request.OldVersionId == Guid.Empty || request.NewVersionId == Guid.Empty)
            {
                throw new EvidenceValidationException(EvidenceErrorCodes.VersionNotFound, "يجب تحديد معرف النسخة القديمة والنسخة البديلة الجديدة.");
            }

            if (request.OldVersionId == request.NewVersionId)
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.SelfSupersessionForbidden,
                    "لا يمكن لنسخة الدليل أن تستبدل نفسها (Self-Supersession Forbidden).");
            }

            // Deterministic lock ordering across (OldVersionId, NewVersionId)
            var (firstLockId, secondLockId) = ZU.IsoSystem.Api.Infrastructure.Concurrency.DeterministicLockKeyProvider
                .OrderPairDeterministically(request.OldVersionId, request.NewVersionId);

            await using var tx = await _db.BeginStorageTransactionAsync();

            try
            {
                if (_db.IsRealRelationalDatabase)
                {
                    await _db.Database.ExecuteSqlRawAsync(
                        "SELECT id FROM evidence_versions WHERE id = {0} FOR UPDATE", firstLockId);
                    await _db.Database.ExecuteSqlRawAsync(
                        "SELECT id FROM evidence_versions WHERE id = {0} FOR UPDATE", secondLockId);
                }

                var oldVersion = await _db.EvidenceVersions
                    .Include(v => v.EvidenceDocument)
                        .ThenInclude(d => d.OrganizationalUnit)
                    .FirstOrDefaultAsync(v => v.Id == request.OldVersionId);

                var newVersion = await _db.EvidenceVersions
                    .Include(v => v.EvidenceDocument)
                        .ThenInclude(d => d.OrganizationalUnit)
                    .FirstOrDefaultAsync(v => v.Id == request.NewVersionId);

                if (oldVersion == null || newVersion == null)
                {
                    throw new EvidenceNotFoundException(
                        EvidenceErrorCodes.VersionNotFound,
                        "إحدى نسختي الدليل (القديمة أو الجديدة) غير موجودة.");
                }

                // Authoritative V1 pilot scope enforcement: Health Center only
                const string V1PilotUnitCode = "HEALTH_CENTER";
                if (oldVersion.EvidenceDocument.OrganizationalUnit == null ||
                    !string.Equals(oldVersion.EvidenceDocument.OrganizationalUnit.Code, V1PilotUnitCode, StringComparison.OrdinalIgnoreCase))
                {
                    throw new EvidenceAccessDeniedException(
                        EvidenceErrorCodes.ScopeViolation,
                        $"نطاق العمليات التشغيلية في النسخة V1 مقصور حصراً على المركز الصحي ({V1PilotUnitCode}).");
                }

                // 1. Same EvidenceDocument constraint
                if (oldVersion.EvidenceDocumentId != newVersion.EvidenceDocumentId)
                {
                    throw new EvidenceValidationException(
                        EvidenceErrorCodes.SupersessionCrossDocumentForbidden,
                        "لا يمكن استبدال نسخة دليل بنسخة تنتمي لوثيقة دليل أخرى مختلفة (Cross-Document Supersession Forbidden).");
                }

                // 2. Same Audit constraint
                if (oldVersion.AuditId != newVersion.AuditId)
                {
                    throw new EvidenceValidationException(
                        EvidenceErrorCodes.SupersessionCrossAuditForbidden,
                        "لا يمكن استبدال نسخة دليل بنسخة تنتمي لعملية تدقيق أخرى مختلفة (Cross-Audit Supersession Forbidden).");
                }

                // 3. User Role Authorization: Strict Quality Manager in V1
                if (!isQualityManager)
                {
                    throw new EvidenceAccessDeniedException(
                        EvidenceErrorCodes.ForbiddenRole,
                        "فقط مدير الجودة يملك صلاحية استبدال نسخ الأدلة في الإصدار الأول.");
                }

                // 4. Old version must currently be Active and not already superseded/revoked
                if (!string.Equals(oldVersion.LifecycleStatus, "Active", StringComparison.Ordinal) ||
                    oldVersion.SupersededByVersionId.HasValue)
                {
                    throw new EvidenceConflictException(
                        EvidenceErrorCodes.VersionAlreadySupersededOrRevoked,
                        "النسخة القديمة تم استبدالها أو إلغاؤها مسبقاً ولا يمكن تعديل حالتها النهائية.");
                }

                // 5. Target newVersion must be Active and not superseded/revoked
                if (!string.Equals(newVersion.LifecycleStatus, "Active", StringComparison.Ordinal) ||
                    newVersion.SupersededByVersionId.HasValue)
                {
                    throw new EvidenceValidationException(
                        EvidenceErrorCodes.SupersessionTargetNotActive,
                        "النسخة البديلة الجديدة يجب أن تكون نشطة (Active) وغير مستبدلة أو ملغاة.");
                }

                // 6. Cycle detection walk along SupersededByVersionId chain
                var visited = new HashSet<Guid> { oldVersion.Id, newVersion.Id };
                var cursorId = newVersion.SupersededByVersionId;
                while (cursorId.HasValue)
                {
                    if (!visited.Add(cursorId.Value))
                    {
                        throw new EvidenceValidationException(
                            EvidenceErrorCodes.SupersessionCycleDetected,
                            "تم اكتشاف حلقة مفرغة في سلسلة استبدال نسخ الأدلة (Supersession Cycle Detected).");
                    }

                    var nextInChain = await _db.EvidenceVersions
                        .AsNoTracking()
                        .FirstOrDefaultAsync(v => v.Id == cursorId.Value);

                    cursorId = nextInChain?.SupersededByVersionId;
                }

                // 7. Apply supersession state transition and cascade to active requirement mappings
                oldVersion.LifecycleStatus = "Superseded";
                oldVersion.SupersededByVersionId = newVersion.Id;

                var activeMappings = await _db.EvidenceRequirementMappings
                    .Where(m => m.EvidenceVersionId == oldVersion.Id && (m.IsActive || m.MappingOperationalStatus == "Active"))
                    .ToListAsync();

                foreach (var mapping in activeMappings)
                {
                    mapping.MappingOperationalStatus = "SupersededByRevision";
                    mapping.StatusReason = $"تم استبدال النسخة بالنسخة الأحدث رقم {newVersion.VersionNumber}: {request.Reason?.Trim()}";
                    mapping.IsActive = false;
                }

                await _db.SaveChangesAsync();
                if (tx != null) await tx.CommitAsync();

                var uploader = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == oldVersion.UploadedByUserId);
                return MapVersionToDto(oldVersion, oldVersion.EvidenceDocument, uploader?.FullNameAr);
            }
            catch
            {
                if (tx != null) await tx.RollbackAsync();
                throw;
            }
        }

        public async Task<EvidenceVersionDto> RevokeVersionAsync(
            RevokeEvidenceVersionRequest request,
            Guid callerUserId,
            bool isQualityManager)
        {
            if (!isQualityManager)
            {
                throw new EvidenceAccessDeniedException(
                    EvidenceErrorCodes.ForbiddenRole,
                    "إلغاء نسخ الأدلة (Revocation) مقصور على مدير الجودة حصراً.");
            }

            if (request == null || request.VersionId == Guid.Empty || string.IsNullOrWhiteSpace(request.Reason))
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.VersionNotFound,
                    "يجب تحديد معرف النسخة ومبرر الإلغاء.");
            }

            await using var tx = await _db.BeginStorageTransactionAsync();

            try
            {
                if (_db.IsRealRelationalDatabase)
                {
                    await _db.Database.ExecuteSqlRawAsync(
                        "SELECT id FROM evidence_versions WHERE id = {0} FOR UPDATE", request.VersionId);
                }

                var version = await _db.EvidenceVersions
                    .Include(v => v.EvidenceDocument)
                        .ThenInclude(d => d.OrganizationalUnit)
                    .FirstOrDefaultAsync(v => v.Id == request.VersionId);

                if (version == null)
                {
                    throw new EvidenceNotFoundException(EvidenceErrorCodes.VersionNotFound, "نسخة الدليل غير موجودة.");
                }

                // Authoritative V1 pilot scope enforcement: Health Center only
                const string V1PilotUnitCode = "HEALTH_CENTER";
                if (version.EvidenceDocument.OrganizationalUnit == null ||
                    !string.Equals(version.EvidenceDocument.OrganizationalUnit.Code, V1PilotUnitCode, StringComparison.OrdinalIgnoreCase))
                {
                    throw new EvidenceAccessDeniedException(
                        EvidenceErrorCodes.ScopeViolation,
                        $"نطاق العمليات التشغيلية في النسخة V1 مقصور حصراً على المركز الصحي ({V1PilotUnitCode}).");
                }

                if (string.Equals(version.LifecycleStatus, "Revoked", StringComparison.Ordinal))
                {
                    throw new EvidenceConflictException(
                        EvidenceErrorCodes.VersionAlreadySupersededOrRevoked,
                        "نسخة الدليل ملغاة مسبقاً.");
                }

                version.LifecycleStatus = "Revoked";

                var activeMappings = await _db.EvidenceRequirementMappings
                    .Where(m => m.EvidenceVersionId == version.Id && (m.IsActive || m.MappingOperationalStatus == "Active"))
                    .ToListAsync();

                foreach (var mapping in activeMappings)
                {
                    mapping.MappingOperationalStatus = "RevokedByRemediation";
                    mapping.StatusReason = $"تم إلغاء النسخة: {request.Reason.Trim()}";
                    mapping.IsActive = false;
                }

                await _db.SaveChangesAsync();
                if (tx != null) await tx.CommitAsync();

                var uploader = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == version.UploadedByUserId);
                return MapVersionToDto(version, version.EvidenceDocument, uploader?.FullNameAr);
            }
            catch
            {
                if (tx != null) await tx.RollbackAsync();
                throw;
            }
        }

        public Task<EvidenceVersionDto> RecordSecurityScanResultAsync(
            Guid versionId,
            string scanStatus,
            string? notes,
            Guid callerUserId,
            bool isQualityManager)
        {
            // Security Boundary Rule: Neither Quality Manager nor human operators may self-attest security scan results.
            _logger.LogWarning(
                "Blocked legacy self-attestation call to RecordSecurityScanResultAsync for version '{VersionId}' by user '{UserId}'.",
                versionId, callerUserId);
            throw new EvidenceAccessDeniedException(
                EvidenceErrorCodes.ScannerAuthorizationRequired,
                "تسجيل نتائج الفحص الأمني مقصور حصراً على خدمة الماسح الأمني المعتمدة للجامعة عبر نقطة الاتصال الموثوقة، ولا يُسمح لمدير الجودة باعتماد الفحص الأمني ذاتياً.");
        }

        public async Task<EvidenceVersionDto> RecordAuthoritativeSecurityScanResultAsync(
            Guid versionId,
            RecordSecurityScanResultRequest request,
            string scannerIdentity,
            bool isAuthorizedScannerService)
        {
            var normalizedIdentity = (scannerIdentity ?? string.Empty).Trim();
            if (!isAuthorizedScannerService ||
                string.IsNullOrWhiteSpace(normalizedIdentity) ||
                string.Equals(normalizedIdentity, "trusted-university-scanner", StringComparison.OrdinalIgnoreCase))
            {
                throw new EvidenceAccessDeniedException(
                    EvidenceErrorCodes.ScannerAuthorizationRequired,
                    "تسجيل نتيجة الفحص الأمني يتطلب خدمة الماسح الأمني المعتمدة وهوية مصدر موثقة (ROLE_SECURITY_SCANNER_SERVICE).");
            }

            if (request == null ||
                string.IsNullOrWhiteSpace(request.ScannerName) ||
                string.IsNullOrWhiteSpace(request.EngineVersion) ||
                string.IsNullOrWhiteSpace(request.ExpectedFileSha256) ||
                string.IsNullOrWhiteSpace(request.ScanReportId) ||
                !request.ScannedAtUtc.HasValue)
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.ScannerProvenanceInvalid,
                    "بيانات مصدر الفحص الأمني غير مكتملة (ScannerName, EngineVersion, ExpectedFileSha256, ScanReportId, ScannedAtUtc إلزامية).");
            }

            // Distinguish application result-receipt clock (appResultReceivedAtUtc) from the actual
            // scanner-reported completion time (request.ScannedAtUtc). Never default missing scan time to UtcNow.
            var appResultReceivedAtUtc = DateTime.UtcNow;
            var rawScannedAt = request.ScannedAtUtc.Value;
            if (rawScannedAt == default || rawScannedAt.Kind == DateTimeKind.Unspecified)
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.ScannerProvenanceInvalid,
                    "وقت إتمام الفحص المبلّغ من الماسح الأمني (ScannedAtUtc) يجب أن يحمل منطقة زمنية صريحة (UTC أو Offset).");
            }

            var actualScannerReportedAtUtc = rawScannedAt.Kind == DateTimeKind.Utc
                ? rawScannedAt
                : rawScannedAt.ToUniversalTime();

            if (actualScannerReportedAtUtc < new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc) ||
                actualScannerReportedAtUtc > appResultReceivedAtUtc.AddMinutes(5))
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.ScannerProvenanceInvalid,
                    "وقت إتمام الفحص المبلّغ من الماسح الأمني (ScannedAtUtc) خارج النطاق الزمني المنطقي.");
            }

            var normalizedExpectedHash = request.ExpectedFileSha256.Trim().ToLowerInvariant();
            if (!Regex.IsMatch(normalizedExpectedHash, "^[0-9a-f]{64}$"))
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.ScannerProvenanceInvalid,
                    "بصمة SHA-256 المتوقعة يجب أن تتكون من 64 محرفاً سداسي عشري.");
            }

            var allowedStatuses = new[]
            {
                FileSecurityScanStatuses.Passed,
                FileSecurityScanStatuses.Failed,
                FileSecurityScanStatuses.Quarantined
            };
            var cleanStatus = (request.ScanStatus ?? string.Empty).Trim();
            if (!allowedStatuses.Contains(cleanStatus, StringComparer.Ordinal))
            {
                throw new EvidenceValidationException(
                    EvidenceErrorCodes.InvalidSecurityScanStatus,
                    $"حالة الفحص الأمني '{cleanStatus}' غير صالحة لاعتماد الماسح. القيم المسموحة: Passed, Failed, Quarantined.");
            }

            if (_scanGateway == null)
            {
                // Fail closed: ordinary _db (zu_iso_user / zu_iso_test_user) is strictly forbidden
                // from updating security scan columns directly.
                throw new EvidenceAccessDeniedException(
                    EvidenceErrorCodes.ScannerConnectionNotConfigured,
                    "بوابة قاعدة البيانات المخصصة للماسح الأمني غير مهيأة (IAuthoritativeSecurityScanGateway). يُحظر الكتابة المباشرة عبر اتصال التطبيق.");
            }

            var command = new AuthoritativeSecurityScanCommand(
                EvidenceVersionId: versionId,
                ScanStatus: cleanStatus,
                ScannerIdentity: normalizedIdentity,
                ScannerName: request.ScannerName.Trim(),
                EngineVersion: request.EngineVersion.Trim(),
                DefinitionVersion: string.IsNullOrWhiteSpace(request.DefinitionVersion) ? null : request.DefinitionVersion.Trim(),
                ExpectedFileSha256: normalizedExpectedHash,
                ScanReportCorrelationId: request.ScanReportId.Trim(),
                ScannerReportedAtUtc: actualScannerReportedAtUtc,
                ResultReceivedAtUtc: appResultReceivedAtUtc,
                Notes: string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim());

            // Authoritative persistence runs strictly inside the dedicated scanner connection/transaction
            // calling public.fn_record_authoritative_security_scan(...). Human sufficiency approval remains separate.
            var procResult = await _scanGateway.ExecuteAuthoritativeSecurityScanAsync(command);

            var connStr = _db != null && _db.IsRealRelationalDatabase
                ? _db.Database.GetConnectionString()
                : null;
            var canQueryRealDb = (_db != null && _db.IsJsonStorage) ||
                                 (_db != null &&
                                  !string.IsNullOrWhiteSpace(connStr) &&
                                  !connStr.Contains("model_inspection_only", StringComparison.OrdinalIgnoreCase));

            if (canQueryRealDb)
            {
                var updatedVersion = await _db!.EvidenceVersions
                    .AsNoTracking()
                    .Include(v => v.EvidenceDocument)
                    .FirstOrDefaultAsync(v => v.Id == procResult.VersionId);

                if (updatedVersion != null)
                {
                    var uploader = await _db.Users.AsNoTracking()
                        .FirstOrDefaultAsync(u => u.Id == updatedVersion.UploadedByUserId);
                    var mappedDto = MapVersionToDto(updatedVersion, updatedVersion.EvidenceDocument, uploader?.FullNameAr);
                    mappedDto.ScanResultReceivedAtUtc = procResult.ResultReceivedAtUtc;
                    mappedDto.ScanEventIngestedAtUtc = procResult.EventIngestedAtUtc;
                    return mappedDto;
                }
            }

            return new EvidenceVersionDto
            {
                Id = procResult.VersionId,
                Sha256Hash = normalizedExpectedHash,
                FileSecurityScanStatus = procResult.ResultingScanStatus,
                LifecycleStatus = procResult.ResultingLifecycleStatus,
                SecurityScannedAtUtc = procResult.ScannerReportedAtUtc,
                ScanResultReceivedAtUtc = procResult.ResultReceivedAtUtc,
                ScanEventIngestedAtUtc = procResult.EventIngestedAtUtc
            };
        }

        public async Task<List<EvidenceVersionDto>> GetDocumentVersionsAsync(Guid documentId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
        {
            var (effectiveQm, effectiveLa, effectiveQo, officerUnitId) =
                await ResolveEffectiveReadAccessAsync(callerUserId, isQualityManager, isLeadAuditor, isQualityOfficer);

            var document = await _db.EvidenceDocuments
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.Id == documentId);

            if (document == null)
            {
                if (!effectiveQm)
                {
                    throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenAuditAccess, "ليس لديك صلاحية استعراض نسخ هذه الوثيقة.");
                }
                throw new EvidenceNotFoundException(EvidenceErrorCodes.DocumentNotFound, "وثيقة الدليل المحددة غير موجودة.");
            }

            var allowed = effectiveQm
                || (effectiveQo && officerUnitId.HasValue && officerUnitId.Value == document.OrganizationalUnitId)
                || (effectiveLa && await IsLeadAuditorAssignedToDocumentAsync(documentId, callerUserId));

            if (!allowed)
            {
                var errorCode = effectiveQo && !effectiveLa
                    ? EvidenceErrorCodes.ForbiddenUnitAccess
                    : EvidenceErrorCodes.ForbiddenAuditAccess;
                throw new EvidenceAccessDeniedException(errorCode, "ليس لديك صلاحية استعراض نسخ هذه الوثيقة.");
            }

            var versions = await _db.EvidenceVersions
                .Include(v => v.EvidenceDocument)
                .Include(v => v.UploadedByUser)
                .Where(v => v.EvidenceDocumentId == documentId)
                .OrderByDescending(v => v.VersionNumber)
                .AsNoTracking()
                .ToListAsync();

            return versions
                .Select(v => MapVersionToDto(v, v.EvidenceDocument, v.UploadedByUser?.FullNameAr))
                .ToList();
        }

        public async Task<List<EvidenceVersionDto>> GetAuditVersionsAsync(Guid auditId, Guid callerUserId, bool isQualityManager, bool isLeadAuditor, bool isQualityOfficer)
        {
            await LoadAndAuthorizeAuditReadAsync(
                auditId,
                callerUserId,
                isQualityManager,
                isLeadAuditor,
                isQualityOfficer,
                "ليس لديك صلاحية استعراض نسخ أدلة هذا التدقيق.");

            var mappedVersionIds = await _db.EvidenceRequirementMappings
                .AsNoTracking()
                .Where(m => m.AuditId == auditId)
                .Select(m => m.EvidenceVersionId)
                .Distinct()
                .ToListAsync();

            var versions = await _db.EvidenceVersions
                .Include(v => v.EvidenceDocument)
                .Include(v => v.UploadedByUser)
                .Where(v => v.AuditId == auditId || mappedVersionIds.Contains(v.Id))
                .OrderByDescending(v => v.UploadedAtUtc)
                .AsNoTracking()
                .ToListAsync();

            return versions
                .Select(v => MapVersionToDto(v, v.EvidenceDocument, v.UploadedByUser?.FullNameAr))
                .ToList();
        }

        private static EvidenceVersionDto MapVersionToDto(
            EvidenceVersion version,
            EvidenceDocument document,
            string? uploadedByNameAr,
            string? originalFileNameOverride = null)
        {
            return new EvidenceVersionDto
            {
                Id = version.Id,
                AuditId = version.AuditId,
                EvidenceDocumentId = version.EvidenceDocumentId,
                DocumentCode = document.DocumentCode,
                DocumentTitle = document.Title,
                VersionNumber = version.VersionNumber,
                Sha256Hash = version.Sha256Hash,
                FileSizeBytes = version.FileSizeBytes,
                MimeType = version.MimeType,
                OriginalFileName = originalFileNameOverride ?? ExtractOriginalFileName(version.ValidationNotes, document.Title),
                UploadedByUserId = version.UploadedByUserId,
                UploadedByNameAr = uploadedByNameAr ?? string.Empty,
                UploadedAtUtc = version.UploadedAtUtc,
                RevisionReason = version.RevisionReason,
                TechnicalValidationStatus = version.TechnicalValidationStatus,
                FileSecurityScanStatus = version.FileSecurityScanStatus,
                LifecycleStatus = version.LifecycleStatus,
                SupersededByVersionId = version.SupersededByVersionId,
                ValidationScannedAtUtc = version.ValidationScannedAtUtc,
                SecurityScannedAtUtc = version.SecurityScannedAtUtc,
                ValidationNotes = version.ValidationNotes
            };
        }
    }
}

