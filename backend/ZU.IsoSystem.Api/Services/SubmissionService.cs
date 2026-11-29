using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Services.Storage;
using ZU.IsoSystem.Api.Services.Validation;

namespace ZU.IsoSystem.Api.Services
{
    public sealed class SubmissionService : ISubmissionService
    {
        private readonly IsoDbContext _db;
        private readonly IResourceAuthorizationService _authz;
        private readonly IFileValidator _fileValidator;
        private readonly IEvidenceStorageProvider _storageProvider;
        private readonly ISubmissionAttachmentSecurityScanGateway? _attachmentScanGateway;
        private readonly ILogger<SubmissionService> _logger;

        public SubmissionService(
            IsoDbContext db,
            IResourceAuthorizationService authz,
            IFileValidator fileValidator,
            IEvidenceStorageProvider storageProvider,
            ILogger<SubmissionService> logger,
            ISubmissionAttachmentSecurityScanGateway? attachmentScanGateway = null)
        {
            _db = db;
            _authz = authz;
            _fileValidator = fileValidator;
            _storageProvider = storageProvider;
            _logger = logger;
            _attachmentScanGateway = attachmentScanGateway;
        }

        public async Task<List<SubmissionRequestEligibleAuditDto>> GetEligibleAuditsAsync(
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            await EnsureActiveQualityManagerSubmissionAsync(callerUserId, cancellationToken);

            var audits = await _db.Audits
                .AsNoTracking()
                .Include(a => a.OrganizationalUnit)
                .Include(a => a.IsoStandard)
                .Include(a => a.AuditCycle)
                .Where(a => a.OrganizationalUnit != null
                    && a.OrganizationalUnit.IsActive
                    && a.CurrentStatus != "Closed")
                .OrderByDescending(a => a.CreatedAtUtc)
                .ToListAsync(cancellationToken);

            audits = audits
                .Where(a => ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(a.OrganizationalUnit))
                .ToList();

            return audits.Select(a => new SubmissionRequestEligibleAuditDto
            {
                AuditId = a.Id,
                CurrentStatus = a.CurrentStatus,
                UnitCode = a.OrganizationalUnit.Code,
                UnitNameAr = a.OrganizationalUnit.NameAr,
                UnitNameEn = a.OrganizationalUnit.NameEn,
                IsoStandardCode = a.IsoStandard?.Code ?? string.Empty,
                AuditCycleCode = a.AuditCycle?.Code,
                StartDate = a.StartDate,
                EndDate = a.EndDate
            }).ToList();
        }

        public async Task<List<SubmissionRequestSummaryDto>> GetSubmissionsAsync(
            Guid callerUserId,
            Guid? auditId = null,
            string? status = null,
            Guid? unitId = null,
            CancellationToken cancellationToken = default)
        {
            var (isAllowed, caller, resolvedUnitId) = await _authz.AuthorizeUnitSubmissionAsync(
                callerUserId,
                targetUnitId: unitId,
                allowQualityManager: true,
                allowUnitRep: true,
                cancellationToken);

            if (!isAllowed || (!caller.IsQualityManager && !resolvedUnitId.HasValue))
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenRole,
                    "الوصول إلى طلبات التسليم مقصور على مدير الجودة أو ممثل الوحدة التنظيمية المفعّل فقط.");
            }

            var query = _db.UnitSubmissionRequests
                .AsNoTracking()
                .Include(r => r.Audit)
                    .ThenInclude(a => a.IsoStandard)
                .Include(r => r.Audit)
                    .ThenInclude(a => a.AuditCycle)
                .Include(r => r.OrganizationalUnit)
                .Include(r => r.CreatedByUser)
                .Include(r => r.LatestRevision)
                .Include(r => r.Attachments)
                .AsQueryable();

            if (!caller.IsQualityManager)
            {
                if (unitId.HasValue)
                {
                    query = query.Where(r => r.OrganizationalUnitId == resolvedUnitId!.Value && r.OrganizationalUnit.IsActive);
                }
                else
                {
                    var allowedIds = caller.ActiveUnitIds.ToHashSet();
                    query = query.Where(r => allowedIds.Contains(r.OrganizationalUnitId) && r.OrganizationalUnit.IsActive);
                }
            }
            else if (unitId.HasValue)
            {
                query = query.Where(r => r.OrganizationalUnitId == unitId.Value);
            }

            if (auditId.HasValue)
            {
                query = query.Where(r => r.AuditId == auditId.Value);
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                var normalizedStatus = status.Trim();
                query = query.Where(r => r.Status == normalizedStatus);
            }

            var items = await query
                .OrderByDescending(r => r.UpdatedAtUtc)
                .ThenByDescending(r => r.CreatedAtUtc)
                .ToListAsync(cancellationToken);

            return items.Select(MapSummaryDto).ToList();
        }

        public async Task<SubmissionRequestDetailDto> GetSubmissionDetailAsync(
            Guid requestId,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            var (isAllowed, caller, resolvedUnitId) = await _authz.AuthorizeUnitSubmissionAsync(
                callerUserId,
                targetUnitId: null,
                allowQualityManager: true,
                allowUnitRep: true,
                cancellationToken);

            if (!isAllowed || (!caller.IsQualityManager && !resolvedUnitId.HasValue))
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenRole,
                    "الوصول إلى تفاصيل التسليم مقصور على مدير الجودة أو ممثل الوحدة التنظيمية المفعّل فقط.");
            }

            var request = await LoadSubmissionGraphAsync(requestId, cancellationToken);
            if (request == null)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.RequestNotFound,
                    "طلب التسليم المطلوب غير موجود.");
            }

            if (!caller.IsQualityManager &&
                (!caller.ActiveUnitIds.Contains(request.OrganizationalUnitId) || !request.OrganizationalUnit.IsActive))
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenUnitAccess,
                    "لا يُسمح بالوصول إلى طلب تسليم خارج نطاق الوحدة التنظيمية المفوّضة.");
            }

            return MapDetailDto(request);
        }

        public async Task<SubmissionRequestDetailDto> CreateRequestAsync(
            CreateSubmissionRequestDto dto,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            if (dto == null) throw new ArgumentNullException(nameof(dto));

            await EnsureActiveQualityManagerSubmissionAsync(callerUserId, cancellationToken);

            var cleanTitle = (dto.Title ?? string.Empty).Trim();
            var cleanDesc = (dto.Description ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleanTitle) || string.IsNullOrWhiteSpace(cleanDesc))
            {
                throw new SubmissionValidationException(
                    SubmissionErrorCodes.ValidationFailed,
                    "عنوان الطلب ووصفه إلزاميان ولا يمكن تركهما فارغين.");
            }

            var cleanIdempotencyKey = NormalizeOptionalKey(dto.IdempotencyKey);
            if (cleanIdempotencyKey != null)
            {
                var existing = await _db.UnitSubmissionRequests
                    .AsNoTracking()
                    .FirstOrDefaultAsync(r => r.IdempotencyKey == cleanIdempotencyKey, cancellationToken);

                if (existing != null)
                {
                    if (existing.AuditId != dto.AuditId ||
                        !string.Equals(existing.Title, cleanTitle, StringComparison.Ordinal) ||
                        !string.Equals(existing.Description, cleanDesc, StringComparison.Ordinal))
                    {
                        throw new SubmissionConflictException(
                            SubmissionErrorCodes.IdempotencyConflict,
                            "تم استخدام مفتاح عدم التكرار مسبقاً لطلب تسليم ببيانات مختلفة.");
                    }

                    return await GetSubmissionDetailAsync(existing.Id, callerUserId, cancellationToken);
                }
            }

            var audit = await _db.Audits
                .Include(a => a.OrganizationalUnit)
                .FirstOrDefaultAsync(a => a.Id == dto.AuditId, cancellationToken);

            if (audit == null)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.AuditNotFound,
                    "عملية التدقيق المحددة غير موجودة.");
            }

            if (!ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(audit.OrganizationalUnit))
            {
                throw new SubmissionValidationException(
                    SubmissionErrorCodes.UnitNotHealthCenter,
                    $"الوحدة التنظيمية المرتبطة بالتدقيق ('{audit.OrganizationalUnit?.Code ?? "UNKNOWN"}') غير مشمولة في النطاق التشغيلي المعتمد للتسليمات.");
            }

            if (string.Equals(audit.CurrentStatus, "Closed", StringComparison.OrdinalIgnoreCase))
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.AuditClosed,
                    "لا يمكن إنشاء طلب تسليم جديد على عملية تدقيق مغلقة.");
            }

            var reqFields = CleanStringList(dto.RequiredReportFields);
            var reqEvidence = CleanStringList(dto.RequiredEvidenceDescriptions);
            var now = DateTime.UtcNow;

            var newRequest = new UnitSubmissionRequest
            {
                Id = Guid.NewGuid(),
                AuditId = audit.Id,
                OrganizationalUnitId = audit.OrganizationalUnitId,
                UnitCode = audit.OrganizationalUnit!.Code,
                Title = cleanTitle,
                Description = cleanDesc,
                RequiredReportFieldsJson = JsonSerializer.Serialize(reqFields),
                RequiredEvidenceDescriptionsJson = JsonSerializer.Serialize(reqEvidence),
                Status = SubmissionRequestStatuses.Requested,
                DueDate = dto.DueDate?.Date,
                CreatedByUserId = callerUserId,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                LatestRevisionId = null,
                LatestRevisionNumber = 0,
                IdempotencyKey = cleanIdempotencyKey,
                VersionToken = 1
            };

            var ev = new UnitSubmissionEvent
            {
                Id = Guid.NewGuid(),
                SubmissionRequestId = newRequest.Id,
                EventType = SubmissionEventTypes.RequestCreated,
                FromStatus = null,
                ToStatus = SubmissionRequestStatuses.Requested,
                ActorUserId = callerUserId,
                ActorRole = QualityManagerAuthorizationGuard.QualityManagerRole,
                CommentText = cleanTitle,
                IdempotencyKey = cleanIdempotencyKey,
                CreatedAtUtc = now
            };

            await using var tx = await _db.BeginStorageTransactionAsync(cancellationToken);

            _db.UnitSubmissionRequests.Add(newRequest);
            _db.UnitSubmissionEvents.Add(ev);
            await _db.SaveChangesAsync(cancellationToken);

            if (tx != null)
            {
                await tx.CommitAsync(cancellationToken);
            }

            return await GetSubmissionDetailAsync(newRequest.Id, callerUserId, cancellationToken);
        }

        public async Task<SubmissionRequestDetailDto> SaveDraftAsync(
            Guid requestId,
            SaveSubmissionDraftDto dto,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            if (dto == null) throw new ArgumentNullException(nameof(dto));

            var hcUnitId = await EnsureActiveHealthCenterRepAsync(callerUserId, cancellationToken);

            await using var tx = await _db.BeginStorageTransactionAsync(cancellationToken);

            var request = await _db.UnitSubmissionRequests
                .Include(r => r.Revisions)
                .FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);

            if (request == null)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.RequestNotFound,
                    "طلب التسليم المطلوب غير موجود.");
            }

            if (request.OrganizationalUnitId != hcUnitId)
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenUnitAccess,
                    "لا يملك ممثل المركز الصحي صلاحية تعديل طلب خارج وحدته.");
            }

            EnsureExpectedVersion(request, dto.ExpectedVersionToken);

            if (request.Status != SubmissionRequestStatuses.Requested &&
                request.Status != SubmissionRequestStatuses.DraftInProgress &&
                request.Status != SubmissionRequestStatuses.ReturnedForCorrection)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.InvalidStateTransition,
                    $"لا يمكن حفظ المسودة بينما حالة الطلب الحالية هي '{request.Status}'.");
            }

            var now = DateTime.UtcNow;
            var draft = GetOrCreateActiveDraftRevision(request, callerUserId, now);

            if (dto.ExecutiveSummary != null) draft.ExecutiveSummary = dto.ExecutiveSummary.Trim();
            if (dto.ActivitiesCompleted != null) draft.ActivitiesCompleted = dto.ActivitiesCompleted.Trim();
            if (dto.ChallengesAndRisks != null) draft.ChallengesAndRisks = dto.ChallengesAndRisks.Trim();
            if (dto.CorrectiveActionsSummary != null) draft.CorrectiveActionsSummary = dto.CorrectiveActionsSummary.Trim();
            if (dto.AdditionalNotes != null) draft.AdditionalNotes = dto.AdditionalNotes.Trim();
            if (dto.StructuredResponses != null)
            {
                var cleanedResponses = dto.StructuredResponses
                    .Where(kv => !string.IsNullOrWhiteSpace(kv.Key))
                    .ToDictionary(kv => kv.Key.Trim(), kv => (kv.Value ?? string.Empty).Trim());
                draft.ResponsePayloadJson = JsonSerializer.Serialize(cleanedResponses);
            }
            draft.UpdatedAtUtc = now;

            var previousStatus = request.Status;
            request.Status = SubmissionRequestStatuses.DraftInProgress;
            request.UpdatedAtUtc = now;
            request.VersionToken++;

            var actorRole = await ResolveSubmissionActorRoleAsync(callerUserId, request.OrganizationalUnitId, cancellationToken);
            _db.UnitSubmissionEvents.Add(new UnitSubmissionEvent
            {
                Id = Guid.NewGuid(),
                SubmissionRequestId = request.Id,
                SubmissionRevisionId = draft.Id,
                EventType = SubmissionEventTypes.DraftSaved,
                FromStatus = previousStatus,
                ToStatus = request.Status,
                RevisionNumber = draft.RevisionNumber,
                ActorUserId = callerUserId,
                ActorRole = actorRole,
                CreatedAtUtc = now
            });

            await _db.SaveChangesAsync(cancellationToken);

            if (tx != null)
            {
                await tx.CommitAsync(cancellationToken);
            }

            return await GetSubmissionDetailAsync(request.Id, callerUserId, cancellationToken);
        }

        public async Task<SubmissionAttachmentDto> UploadAttachmentAsync(
            Guid requestId,
            IFormFile file,
            string? description,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            var hcUnitId = await EnsureActiveHealthCenterRepAsync(callerUserId, cancellationToken);

            var validation = await _fileValidator.ValidateFileAsync(file, cancellationToken);
            if (!validation.IsValid)
            {
                throw new SubmissionValidationException(
                    validation.ErrorCode ?? SubmissionErrorCodes.ValidationFailed,
                    validation.ErrorMessage ?? "الملف المرفق غير صالح أو مرفوض أمنياً.");
            }

            var request = await _db.UnitSubmissionRequests
                .Include(r => r.Revisions)
                .FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);

            if (request == null)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.RequestNotFound,
                    "طلب التسليم المطلوب غير موجود.");
            }

            if (request.OrganizationalUnitId != hcUnitId)
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenUnitAccess,
                    "لا يملك ممثل المركز الصحي صلاحية رفع مرفقات لطلب خارج وحدته.");
            }

            if (request.Status != SubmissionRequestStatuses.Requested &&
                request.Status != SubmissionRequestStatuses.DraftInProgress &&
                request.Status != SubmissionRequestStatuses.ReturnedForCorrection)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.SubmittedRevisionImmutable,
                    $"لا يمكن رفع مرفقات جديدة بينما حالة الطلب '{request.Status}'.");
            }

            var attachmentId = Guid.NewGuid();
            var now = DateTime.UtcNow;

            await using var memoryStream = new MemoryStream();
            await file.CopyToAsync(memoryStream, cancellationToken);
            memoryStream.Position = 0;

            await using var tx = await _db.BeginStorageTransactionAsync(cancellationToken);

            var draft = GetOrCreateActiveDraftRevision(request, callerUserId, now);
            var relativeStoragePath = Path.Combine("submissions", request.Id.ToString("N"), draft.Id.ToString("N"), $"{attachmentId:N}.bin");

            string? savedPath = null;
            try
            {
                savedPath = await _storageProvider.SaveAsync(memoryStream, relativeStoragePath, cancellationToken);

                var previousStatus = request.Status;
                request.Status = SubmissionRequestStatuses.DraftInProgress;
                request.UpdatedAtUtc = now;
                request.VersionToken++;
                draft.UpdatedAtUtc = now;

                var attachment = new UnitSubmissionAttachment
                {
                    Id = attachmentId,
                    SubmissionRequestId = request.Id,
                    SubmissionRevisionId = draft.Id,
                    OriginalFileName = file.FileName ?? validation.SanitizedFileName,
                    SanitizedFileName = validation.SanitizedFileName,
                    MimeType = validation.DetectedMimeType,
                    FileSizeBytes = validation.FileSizeBytes,
                    Sha256Hash = validation.Sha256Hash.ToLowerInvariant(),
                    StoragePath = relativeStoragePath,
                    Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                    UploadedByUserId = callerUserId,
                    UploadedAtUtc = now,
                    IsRemoved = false,
                    FileSecurityScanStatus = FileSecurityScanStatuses.PendingScan
                };

                var actorRole = await ResolveSubmissionActorRoleAsync(callerUserId, request.OrganizationalUnitId, cancellationToken);
                _db.UnitSubmissionAttachments.Add(attachment);
                _db.UnitSubmissionEvents.Add(new UnitSubmissionEvent
                {
                    Id = Guid.NewGuid(),
                    SubmissionRequestId = request.Id,
                    SubmissionRevisionId = draft.Id,
                    AttachmentId = attachment.Id,
                    EventType = SubmissionEventTypes.AttachmentUploaded,
                    FromStatus = previousStatus,
                    ToStatus = request.Status,
                    RevisionNumber = draft.RevisionNumber,
                    ActorUserId = callerUserId,
                    ActorRole = actorRole,
                    CommentText = attachment.SanitizedFileName,
                    CreatedAtUtc = now
                });

                await _db.SaveChangesAsync(cancellationToken);

                if (tx != null)
                {
                    await tx.CommitAsync(cancellationToken);
                }

                var actor = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId, cancellationToken);
                return MapAttachmentDto(attachment, actor);
            }
            catch (Exception ex) when (ex is not SubmissionException)
            {
                if (tx != null)
                {
                    await tx.RollbackAsync(cancellationToken);
                }
                if (savedPath != null)
                {
                    try { await _storageProvider.DeleteAsync(relativeStoragePath, cancellationToken); } catch { }
                }
                _logger.LogError(ex, "Failed to persist submission attachment '{AttachmentId}' for request '{RequestId}'.", attachmentId, requestId);
                throw new SubmissionValidationException(
                    SubmissionErrorCodes.StorageWriteFailed,
                    "تعذر حفظ ملف المرفق وتوثيقه في قاعدة البيانات.");
            }
            catch
            {
                if (tx != null)
                {
                    await tx.RollbackAsync(cancellationToken);
                }
                if (savedPath != null)
                {
                    try { await _storageProvider.DeleteAsync(relativeStoragePath, cancellationToken); } catch { }
                }
                throw;
            }
        }

        public async Task<SubmissionRequestDetailDto> RemoveAttachmentAsync(
            Guid requestId,
            Guid attachmentId,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            var hcUnitId = await EnsureActiveHealthCenterRepAsync(callerUserId, cancellationToken);

            await using var tx = await _db.BeginStorageTransactionAsync(cancellationToken);

            var request = await _db.UnitSubmissionRequests
                .Include(r => r.Revisions)
                .Include(r => r.Attachments)
                .FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);

            if (request == null)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.RequestNotFound,
                    "طلب التسليم المطلوب غير موجود.");
            }

            if (request.OrganizationalUnitId != hcUnitId)
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenUnitAccess,
                    "لا يملك ممثل المركز الصحي صلاحية حذف مرفق خارج وحدته.");
            }

            var attachment = request.Attachments.FirstOrDefault(a => a.Id == attachmentId);
            if (attachment == null)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.AttachmentNotFound,
                    "المرفق المطلوب غير موجود ضمن هذا الطلب.");
            }

            if (attachment.IsRemoved)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.AttachmentNotFound,
                    "المرفق محذوف مسبقاً من مسودة المراجعة.");
            }

            var revision = request.Revisions.FirstOrDefault(rev => rev.Id == attachment.SubmissionRevisionId);
            if (revision == null ||
                revision.Status != SubmissionRevisionStatuses.Draft ||
                revision.SubmittedAtUtc.HasValue)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.SubmittedRevisionImmutable,
                    "لا يمكن حذف المرفق بعد تقديم المراجعة للمدير.");
            }

            var now = DateTime.UtcNow;
            attachment.IsRemoved = true;
            attachment.RemovedAtUtc = now;
            attachment.RemovedByUserId = callerUserId;

            request.UpdatedAtUtc = now;
            request.VersionToken++;
            revision.UpdatedAtUtc = now;

            var actorRole = await ResolveSubmissionActorRoleAsync(callerUserId, request.OrganizationalUnitId, cancellationToken);
            _db.UnitSubmissionEvents.Add(new UnitSubmissionEvent
            {
                Id = Guid.NewGuid(),
                SubmissionRequestId = request.Id,
                SubmissionRevisionId = revision.Id,
                AttachmentId = attachment.Id,
                EventType = SubmissionEventTypes.AttachmentRemoved,
                FromStatus = request.Status,
                ToStatus = request.Status,
                RevisionNumber = revision.RevisionNumber,
                ActorUserId = callerUserId,
                ActorRole = actorRole,
                CommentText = attachment.SanitizedFileName,
                CreatedAtUtc = now
            });

            await _db.SaveChangesAsync(cancellationToken);

            if (tx != null)
            {
                await tx.CommitAsync(cancellationToken);
            }

            return await GetSubmissionDetailAsync(request.Id, callerUserId, cancellationToken);
        }

        public async Task<SubmissionRequestDetailDto> SubmitPackageAsync(
            Guid requestId,
            SubmitSubmissionPackageDto dto,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            if (dto == null) throw new ArgumentNullException(nameof(dto));

            var hcUnitId = await EnsureActiveHealthCenterRepAsync(callerUserId, cancellationToken);
            var cleanIdempotencyKey = NormalizeOptionalKey(dto.IdempotencyKey);

            await using var tx = await _db.BeginStorageTransactionAsync(cancellationToken);

            var request = await _db.UnitSubmissionRequests
                .Include(r => r.Revisions)
                .Include(r => r.Attachments)
                .FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);

            if (request == null)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.RequestNotFound,
                    "طلب التسليم المطلوب غير موجود.");
            }

            if (request.OrganizationalUnitId != hcUnitId)
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenUnitAccess,
                    "لا يملك ممثل المركز الصحي صلاحية تقديم طلب خارج وحدته.");
            }

            if (cleanIdempotencyKey != null)
            {
                var idempRev = request.Revisions.FirstOrDefault(rev => rev.SubmitIdempotencyKey == cleanIdempotencyKey);
                if (idempRev != null)
                {
                    if (tx != null) await tx.RollbackAsync(cancellationToken);
                    return await GetSubmissionDetailAsync(request.Id, callerUserId, cancellationToken);
                }
            }

            EnsureExpectedVersion(request, dto.ExpectedVersionToken);

            if (request.Status != SubmissionRequestStatuses.Requested &&
                request.Status != SubmissionRequestStatuses.DraftInProgress &&
                request.Status != SubmissionRequestStatuses.ReturnedForCorrection)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.InvalidStateTransition,
                    $"لا يمكن تقديم الطلب بينما حالته الحالية هي '{request.Status}'.");
            }

            var now = DateTime.UtcNow;
            var wasEverSubmittedOrReturned = request.Revisions.Any(r =>
                r.Status != SubmissionRevisionStatuses.Draft || r.SubmittedAtUtc.HasValue);

            var draft = GetOrCreateActiveDraftRevision(request, callerUserId, now);

            if (dto.ExecutiveSummary != null) draft.ExecutiveSummary = dto.ExecutiveSummary.Trim();
            if (dto.ActivitiesCompleted != null) draft.ActivitiesCompleted = dto.ActivitiesCompleted.Trim();
            if (dto.ChallengesAndRisks != null) draft.ChallengesAndRisks = dto.ChallengesAndRisks.Trim();
            if (dto.CorrectiveActionsSummary != null) draft.CorrectiveActionsSummary = dto.CorrectiveActionsSummary.Trim();
            if (dto.AdditionalNotes != null) draft.AdditionalNotes = dto.AdditionalNotes.Trim();
            if (dto.StructuredResponses != null)
            {
                var cleanedResponses = dto.StructuredResponses
                    .Where(kv => !string.IsNullOrWhiteSpace(kv.Key))
                    .ToDictionary(kv => kv.Key.Trim(), kv => (kv.Value ?? string.Empty).Trim());
                draft.ResponsePayloadJson = JsonSerializer.Serialize(cleanedResponses);
            }

            var activeAttachments = request.Attachments
                .Where(a => a.SubmissionRevisionId == draft.Id && !a.IsRemoved)
                .OrderBy(a => a.UploadedAtUtc)
                .ThenBy(a => a.Id)
                .ToList();

            var unsafeAttachment = activeAttachments.FirstOrDefault(a =>
                a.FileSecurityScanStatus == FileSecurityScanStatuses.Failed ||
                a.FileSecurityScanStatus == FileSecurityScanStatuses.Quarantined);
            if (unsafeAttachment != null)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.AttachmentScanRequired,
                    $"يجب إزالة المرفق المرفوض أمنياً '{unsafeAttachment.SanitizedFileName}' ({unsafeAttachment.FileSecurityScanStatus}) قبل التقديم.");
            }

            var structuredDict = ParseStructuredResponses(draft.ResponsePayloadJson);
            var hasNarrativeContent =
                !string.IsNullOrWhiteSpace(draft.ExecutiveSummary) ||
                !string.IsNullOrWhiteSpace(draft.ActivitiesCompleted) ||
                !string.IsNullOrWhiteSpace(draft.ChallengesAndRisks) ||
                !string.IsNullOrWhiteSpace(draft.CorrectiveActionsSummary) ||
                !string.IsNullOrWhiteSpace(draft.AdditionalNotes) ||
                structuredDict.Values.Any(v => !string.IsNullOrWhiteSpace(v));

            if (!hasNarrativeContent && activeAttachments.Count == 0)
            {
                throw new SubmissionValidationException(
                    SubmissionErrorCodes.EmptyPackage,
                    "لا يمكن تقديم حزمة فارغة؛ يُشترط إدخال محتوى التقرير أو إرفاق ملف واحد على الأقل.");
            }

            var packageHash = ComputePackageSha256(request.Id, draft, activeAttachments);

            draft.PackageSha256 = packageHash;
            draft.Status = SubmissionRevisionStatuses.Submitted;
            draft.SubmittedByUserId = callerUserId;
            draft.SubmittedAtUtc = now;
            draft.UpdatedAtUtc = now;
            draft.SubmitIdempotencyKey = cleanIdempotencyKey;

            var previousStatus = request.Status;
            var targetRequestStatus = wasEverSubmittedOrReturned || draft.RevisionNumber > 1
                ? SubmissionRequestStatuses.Resubmitted
                : SubmissionRequestStatuses.Submitted;
            var eventType = targetRequestStatus == SubmissionRequestStatuses.Resubmitted
                ? SubmissionEventTypes.Resubmitted
                : SubmissionEventTypes.Submitted;

            request.Status = targetRequestStatus;
            request.UpdatedAtUtc = now;
            request.VersionToken++;

            var actorRole = await ResolveSubmissionActorRoleAsync(callerUserId, request.OrganizationalUnitId, cancellationToken);
            _db.UnitSubmissionEvents.Add(new UnitSubmissionEvent
            {
                Id = Guid.NewGuid(),
                SubmissionRequestId = request.Id,
                SubmissionRevisionId = draft.Id,
                EventType = eventType,
                FromStatus = previousStatus,
                ToStatus = targetRequestStatus,
                RevisionNumber = draft.RevisionNumber,
                ActorUserId = callerUserId,
                ActorRole = actorRole,
                PackageSha256 = packageHash,
                IdempotencyKey = cleanIdempotencyKey,
                CreatedAtUtc = now
            });

            await _db.SaveChangesAsync(cancellationToken);

            if (tx != null)
            {
                await tx.CommitAsync(cancellationToken);
            }

            return await GetSubmissionDetailAsync(request.Id, callerUserId, cancellationToken);
        }

        public async Task<SubmissionRequestDetailDto> StartReviewAsync(
            Guid requestId,
            StartSubmissionReviewDto? dto,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            await EnsureActiveQualityManagerSubmissionAsync(callerUserId, cancellationToken);

            await using var tx = await _db.BeginStorageTransactionAsync(cancellationToken);

            var request = await _db.UnitSubmissionRequests
                .Include(r => r.Revisions)
                .FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);

            if (request == null)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.RequestNotFound,
                    "طلب التسليم المطلوب غير موجود.");
            }

            EnsureExpectedVersion(request, dto?.ExpectedVersionToken);

            if (request.Status == SubmissionRequestStatuses.UnderReview)
            {
                if (tx != null) await tx.RollbackAsync(cancellationToken);
                return await GetSubmissionDetailAsync(request.Id, callerUserId, cancellationToken);
            }

            if (request.Status != SubmissionRequestStatuses.Submitted &&
                request.Status != SubmissionRequestStatuses.Resubmitted)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.InvalidStateTransition,
                    $"لا يمكن بدء المراجعة عندما تكون حالة الطلب '{request.Status}' (يجب أن تكون Submitted أو Resubmitted).");
            }

            var latestRev = request.Revisions
                .OrderByDescending(r => r.RevisionNumber)
                .FirstOrDefault();

            if (latestRev == null || latestRev.Status != SubmissionRevisionStatuses.Submitted)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.InvalidStateTransition,
                    "لا توجد نسخة مقدّمة جاهزة للمراجعة.");
            }

            var now = DateTime.UtcNow;
            var previousStatus = request.Status;

            latestRev.Status = SubmissionRevisionStatuses.UnderReview;
            latestRev.ReviewStartedByUserId = callerUserId;
            latestRev.ReviewStartedAtUtc = now;
            latestRev.UpdatedAtUtc = now;

            request.Status = SubmissionRequestStatuses.UnderReview;
            request.UpdatedAtUtc = now;
            request.VersionToken++;

            _db.UnitSubmissionEvents.Add(new UnitSubmissionEvent
            {
                Id = Guid.NewGuid(),
                SubmissionRequestId = request.Id,
                SubmissionRevisionId = latestRev.Id,
                EventType = SubmissionEventTypes.ReviewStarted,
                FromStatus = previousStatus,
                ToStatus = SubmissionRequestStatuses.UnderReview,
                RevisionNumber = latestRev.RevisionNumber,
                ActorUserId = callerUserId,
                ActorRole = QualityManagerAuthorizationGuard.QualityManagerRole,
                CreatedAtUtc = now
            });

            await _db.SaveChangesAsync(cancellationToken);

            if (tx != null)
            {
                await tx.CommitAsync(cancellationToken);
            }

            return await GetSubmissionDetailAsync(request.Id, callerUserId, cancellationToken);
        }

        public async Task<SubmissionRequestDetailDto> ReturnForCorrectionAsync(
            Guid requestId,
            ReturnSubmissionDto dto,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            if (dto == null) throw new ArgumentNullException(nameof(dto));

            await EnsureActiveQualityManagerSubmissionAsync(callerUserId, cancellationToken);

            var cleanComment = (dto.ReviewComment ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleanComment))
            {
                throw new SubmissionValidationException(
                    SubmissionErrorCodes.ReturnCommentRequired,
                    "إعادة التسليم للتصحيح تتطلب إدخال تعليق وملاحظات واضحة لمدير الجودة.");
            }

            var cleanIdempotencyKey = NormalizeOptionalKey(dto.IdempotencyKey);

            await using var tx = await _db.BeginStorageTransactionAsync(cancellationToken);

            var request = await _db.UnitSubmissionRequests
                .Include(r => r.Revisions)
                .Include(r => r.Events)
                .FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);

            if (request == null)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.RequestNotFound,
                    "طلب التسليم المطلوب غير موجود.");
            }

            if (cleanIdempotencyKey != null &&
                request.Events.Any(e => e.EventType == SubmissionEventTypes.ReturnedForCorrection && e.IdempotencyKey == cleanIdempotencyKey))
            {
                if (tx != null) await tx.RollbackAsync(cancellationToken);
                return await GetSubmissionDetailAsync(request.Id, callerUserId, cancellationToken);
            }

            EnsureExpectedVersion(request, dto.ExpectedVersionToken);

            if (request.Status != SubmissionRequestStatuses.UnderReview)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.InvalidStateTransition,
                    $"لا يمكن إعادة التسليم للتصحيح إلا من حالة قيد المراجعة (UnderReview)؛ الحالة الحالية '{request.Status}'.");
            }

            var latestRev = request.Revisions
                .OrderByDescending(r => r.RevisionNumber)
                .FirstOrDefault();

            if (latestRev == null || latestRev.Status != SubmissionRevisionStatuses.UnderReview)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.InvalidStateTransition,
                    "النسخة الحالية ليست في حالة قيد المراجعة.");
            }

            var now = DateTime.UtcNow;

            latestRev.Status = SubmissionRevisionStatuses.ReturnedForCorrection;
            latestRev.ReviewDecision = SubmissionRevisionStatuses.ReturnedForCorrection;
            latestRev.ReviewComment = cleanComment;
            latestRev.ReviewedByUserId = callerUserId;
            latestRev.ReviewedAtUtc = now;
            latestRev.UpdatedAtUtc = now;

            request.Status = SubmissionRequestStatuses.ReturnedForCorrection;
            request.UpdatedAtUtc = now;
            request.VersionToken++;

            _db.UnitSubmissionEvents.Add(new UnitSubmissionEvent
            {
                Id = Guid.NewGuid(),
                SubmissionRequestId = request.Id,
                SubmissionRevisionId = latestRev.Id,
                EventType = SubmissionEventTypes.ReturnedForCorrection,
                FromStatus = SubmissionRequestStatuses.UnderReview,
                ToStatus = SubmissionRequestStatuses.ReturnedForCorrection,
                RevisionNumber = latestRev.RevisionNumber,
                ActorUserId = callerUserId,
                ActorRole = QualityManagerAuthorizationGuard.QualityManagerRole,
                CommentText = cleanComment,
                IdempotencyKey = cleanIdempotencyKey,
                CreatedAtUtc = now
            });

            await _db.SaveChangesAsync(cancellationToken);

            if (tx != null)
            {
                await tx.CommitAsync(cancellationToken);
            }

            return await GetSubmissionDetailAsync(request.Id, callerUserId, cancellationToken);
        }

        public async Task<SubmissionRequestDetailDto> AcceptForAuditReviewAsync(
            Guid requestId,
            AcceptSubmissionDto? dto,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            await EnsureActiveQualityManagerSubmissionAsync(callerUserId, cancellationToken);

            var cleanComment = string.IsNullOrWhiteSpace(dto?.ReviewComment) ? null : dto!.ReviewComment!.Trim();
            var cleanIdempotencyKey = NormalizeOptionalKey(dto?.IdempotencyKey);

            await using var tx = await _db.BeginStorageTransactionAsync(cancellationToken);

            var request = await _db.UnitSubmissionRequests
                .Include(r => r.Revisions)
                .Include(r => r.Events)
                .FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);

            if (request == null)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.RequestNotFound,
                    "طلب التسليم المطلوب غير موجود.");
            }

            if (cleanIdempotencyKey != null &&
                request.Events.Any(e => e.EventType == SubmissionEventTypes.AcceptedForAuditReview && e.IdempotencyKey == cleanIdempotencyKey))
            {
                if (tx != null) await tx.RollbackAsync(cancellationToken);
                return await GetSubmissionDetailAsync(request.Id, callerUserId, cancellationToken);
            }

            EnsureExpectedVersion(request, dto?.ExpectedVersionToken);

            if (request.Status != SubmissionRequestStatuses.UnderReview)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.InvalidStateTransition,
                    $"لا يمكن اعتماد حزمة التسليم للمراجعة التدقيقية إلا من حالة قيد المراجعة (UnderReview)؛ الحالة الحالية '{request.Status}'.");
            }

            var latestRev = request.Revisions
                .OrderByDescending(r => r.RevisionNumber)
                .FirstOrDefault();

            if (latestRev == null || latestRev.Status != SubmissionRevisionStatuses.UnderReview)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.InvalidStateTransition,
                    "النسخة الحالية ليست في حالة قيد المراجعة.");
            }

            var now = DateTime.UtcNow;

            latestRev.Status = SubmissionRevisionStatuses.AcceptedForAuditReview;
            latestRev.ReviewDecision = SubmissionRevisionStatuses.AcceptedForAuditReview;
            latestRev.ReviewComment = cleanComment;
            latestRev.ReviewedByUserId = callerUserId;
            latestRev.ReviewedAtUtc = now;
            latestRev.UpdatedAtUtc = now;

            request.Status = SubmissionRequestStatuses.AcceptedForAuditReview;
            request.AcceptedAtUtc = now;
            request.AcceptedByUserId = callerUserId;
            request.UpdatedAtUtc = now;
            request.VersionToken++;

            _db.UnitSubmissionEvents.Add(new UnitSubmissionEvent
            {
                Id = Guid.NewGuid(),
                SubmissionRequestId = request.Id,
                SubmissionRevisionId = latestRev.Id,
                EventType = SubmissionEventTypes.AcceptedForAuditReview,
                FromStatus = SubmissionRequestStatuses.UnderReview,
                ToStatus = SubmissionRequestStatuses.AcceptedForAuditReview,
                RevisionNumber = latestRev.RevisionNumber,
                ActorUserId = callerUserId,
                ActorRole = QualityManagerAuthorizationGuard.QualityManagerRole,
                CommentText = cleanComment,
                PackageSha256 = latestRev.PackageSha256,
                IdempotencyKey = cleanIdempotencyKey,
                CreatedAtUtc = now
            });

            await _db.SaveChangesAsync(cancellationToken);

            if (tx != null)
            {
                await tx.CommitAsync(cancellationToken);
            }

            return await GetSubmissionDetailAsync(request.Id, callerUserId, cancellationToken);
        }

        public async Task<SubmissionAttachmentDto> RecordAuthoritativeAttachmentScanAsync(
            Guid attachmentId,
            RecordSecurityScanResultRequest request,
            string scannerIdentity,
            bool isAuthorizedScannerService,
            CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));

            if (!isAuthorizedScannerService || string.IsNullOrWhiteSpace(scannerIdentity))
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenRole,
                    "تسجيل نتائج الفحص الأمني للمرفقات مقصور على خدمة الماسح الأمني المعتمدة (ROLE_SECURITY_SCANNER_SERVICE) فقط.");
            }

            if (_attachmentScanGateway == null)
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.AttachmentScanRequired,
                    "بوابة قاعدة البيانات المخصصة للماسح الأمني غير مهيأة؛ يُحظر تعديل حالة الفحص عبر اتصال التطبيق الاعتيادي.");
            }

            var attachment = await _db.UnitSubmissionAttachments
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == attachmentId, cancellationToken);

            if (attachment == null)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.AttachmentNotFound,
                    "المرفق المطلوب غير موجود.");
            }

            var cleanStatus = (request.ScanStatus ?? string.Empty).Trim();
            if (cleanStatus != FileSecurityScanStatuses.Passed &&
                cleanStatus != FileSecurityScanStatuses.Failed &&
                cleanStatus != FileSecurityScanStatuses.Quarantined)
            {
                throw new SubmissionValidationException(
                    SubmissionErrorCodes.ValidationFailed,
                    "حالة الفحص الأمني المعتمدة يجب أن تكون Passed أو Failed أو Quarantined فقط.");
            }

            if (!request.ScannedAtUtc.HasValue)
            {
                throw new SubmissionValidationException(
                    SubmissionErrorCodes.ValidationFailed,
                    "طابع وقت إتمام الفحص الأمني (ScannedAtUtc) إلزامي.");
            }

            var scannedAt = request.ScannedAtUtc.Value;
            var scannedAtUtc = scannedAt.Kind == DateTimeKind.Utc ? scannedAt : scannedAt.ToUniversalTime();

            var command = new SubmissionAttachmentSecurityScanCommand(
                AttachmentId: attachmentId,
                ScanStatus: cleanStatus,
                ScannerIdentity: scannerIdentity.Trim(),
                ScannerName: (request.ScannerName ?? string.Empty).Trim(),
                EngineVersion: (request.EngineVersion ?? string.Empty).Trim(),
                DefinitionVersion: string.IsNullOrWhiteSpace(request.DefinitionVersion) ? null : request.DefinitionVersion.Trim(),
                ExpectedFileSha256: attachment.Sha256Hash,
                ScanReportCorrelationId: (request.ScanReportId ?? string.Empty).Trim(),
                ScannerReportedAtUtc: scannedAtUtc,
                ResultReceivedAtUtc: DateTime.UtcNow,
                Notes: string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim());

            await _attachmentScanGateway.ExecuteAttachmentSecurityScanAsync(command, cancellationToken);

            if (_db.IsRealRelationalDatabase)
            {
                var trackedEntry = _db.ChangeTracker.Entries<UnitSubmissionAttachment>()
                    .FirstOrDefault(e => e.Entity.Id == attachmentId);
                if (trackedEntry != null)
                {
                    await trackedEntry.ReloadAsync(cancellationToken);
                }
            }

            var updated = await _db.UnitSubmissionAttachments
                .AsNoTracking()
                .Include(a => a.UploadedByUser)
                .FirstAsync(a => a.Id == attachmentId, cancellationToken);

            return MapAttachmentDto(updated);
        }

        public async Task<EvidenceVersionDto> PromoteAttachmentToEvidenceAsync(
            Guid requestId,
            Guid attachmentId,
            PromoteSubmissionAttachmentDto dto,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            await EnsureActiveQualityManagerSubmissionAsync(callerUserId, cancellationToken);

            var request = await _db.UnitSubmissionRequests
                .Include(r => r.Revisions)
                .Include(r => r.Attachments)
                .FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);

            if (request == null)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.RequestNotFound,
                    "طلب التسليم المطلوب غير موجود.");
            }

            if (request.Status != SubmissionRequestStatuses.AcceptedForAuditReview)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.AttachmentNotPromotable,
                    "يُسمح بترحيل المرفق إلى الأدلة الرسمية فقط بعد اعتماد حزمة التسليم (AcceptedForAuditReview).");
            }

            var attachment = request.Attachments.FirstOrDefault(a => a.Id == attachmentId);
            if (attachment == null || attachment.IsRemoved)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.AttachmentNotFound,
                    "المرفق المطلوب غير موجود أو تم حذفه.");
            }

            if (_db.IsRealRelationalDatabase)
            {
                await _db.Entry(attachment).ReloadAsync(cancellationToken);
            }
            else if (_db.IsJsonStorage)
            {
                attachment = await _db.UnitSubmissionAttachments
                    .Include(a => a.ScanEvents)
                    .FirstOrDefaultAsync(a => a.Id == attachmentId, cancellationToken)
                    ?? attachment;
            }

            if (attachment.PromotedEvidenceVersionId.HasValue)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.AttachmentAlreadyPromoted,
                    "تم ترحيل هذا المرفق إلى مستودع الأدلة الرسمي مسبقاً.");
            }

            if (!string.Equals(attachment.FileSecurityScanStatus, FileSecurityScanStatuses.Passed, StringComparison.Ordinal))
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.AttachmentScanRequired,
                    $"يُحظر ترحيل المرفق إلى الأدلة الرسمية قبل اجتياز الفحص الأمني (الحالة الحالية: {attachment.FileSecurityScanStatus}).");
            }

            var sourceRevision = request.Revisions.FirstOrDefault(rev => rev.Id == attachment.SubmissionRevisionId);
            var revNumber = sourceRevision?.RevisionNumber ?? request.LatestRevisionNumber;

            byte[] fileBytes;
            try
            {
                await using var sourceStream = await _storageProvider.OpenReadAsync(attachment.StoragePath, cancellationToken);
                using var ms = new MemoryStream();
                await sourceStream.CopyToAsync(ms, cancellationToken);
                fileBytes = ms.ToArray();
            }
            catch (FileNotFoundException)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.FileNotFound,
                    "ملف المرفق الفعلي غير موجود في وحدة التخزين.");
            }

            var actualSha = Convert.ToHexString(SHA256.HashData(fileBytes)).ToLowerInvariant();
            if (!string.Equals(actualSha, attachment.Sha256Hash, StringComparison.OrdinalIgnoreCase))
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.ConcurrencyConflict,
                    "تطابق بصمة SHA-256 للملف الفعلي مع السجل غير متحقق؛ تم إيقاف الترحيل.");
            }

            var now = DateTime.UtcNow;
            var docCode = string.IsNullOrWhiteSpace(dto?.DocumentCode)
                ? $"HC-SUB-{revNumber}-{attachment.Id.ToString("N")[..8].ToUpperInvariant()}"
                : dto!.DocumentCode!.Trim();
            var docTitle = string.IsNullOrWhiteSpace(dto?.DocumentTitle)
                ? Path.GetFileNameWithoutExtension(attachment.SanitizedFileName)
                : dto!.DocumentTitle!.Trim();
            var docCategory = string.IsNullOrWhiteSpace(dto?.Category)
                ? "HealthCenterSubmission"
                : dto!.Category!.Trim();
            var revReason = string.IsNullOrWhiteSpace(dto?.RevisionReason)
                ? $"Promoted from submission request {request.Id} revision #{revNumber} (attachment {attachment.Id})"
                : dto!.RevisionReason!.Trim();

            var newVersionId = Guid.NewGuid();
            var evidenceRelPath = Path.Combine(
                request.OrganizationalUnitId.ToString("N"),
                now.Year.ToString(),
                $"{newVersionId:N}.bin");

            string? writtenEvidencePath = null;
            await using var tx = await _db.BeginStorageTransactionAsync(cancellationToken);

            try
            {
                await using (var copyStream = new MemoryStream(fileBytes))
                {
                    writtenEvidencePath = await _storageProvider.SaveAsync(copyStream, evidenceRelPath, cancellationToken);
                }

                var doc = await _db.EvidenceDocuments
                    .Include(d => d.Versions)
                    .FirstOrDefaultAsync(d =>
                        d.OrganizationalUnitId == request.OrganizationalUnitId &&
                        d.DocumentCode == docCode, cancellationToken);

                if (doc == null)
                {
                    doc = new EvidenceDocument
                    {
                        Id = Guid.NewGuid(),
                        OrganizationalUnitId = request.OrganizationalUnitId,
                        DocumentCode = docCode,
                        Title = docTitle.Length > 255 ? docTitle[..255] : docTitle,
                        Category = docCategory.Length > 100 ? docCategory[..100] : docCategory,
                        IsActive = true,
                        CreatedAtUtc = now
                    };
                    _db.EvidenceDocuments.Add(doc);
                }

                var nextVersionNumber = (await _db.EvidenceVersions
                    .Where(v => v.EvidenceDocumentId == doc.Id)
                    .Select(v => (int?)v.VersionNumber)
                    .MaxAsync(cancellationToken)) ?? 0;

                var resolvedAttachmentName = !string.IsNullOrWhiteSpace(attachment.SanitizedFileName)
                    ? attachment.SanitizedFileName
                    : attachment.OriginalFileName;
                var provenanceJson = JsonSerializer.Serialize(new
                {
                    originalFileName = resolvedAttachmentName,
                    detectedMime = attachment.MimeType,
                    sha256 = attachment.Sha256Hash,
                    promotedFromSubmissionRequestId = request.Id,
                    submissionRevisionId = attachment.SubmissionRevisionId,
                    revisionNumber = revNumber,
                    submissionAttachmentId = attachment.Id,
                    sourceSha256 = attachment.Sha256Hash,
                    submissionScanCorrelationId = attachment.ScanReportCorrelationId,
                    submissionScannerIdentity = attachment.ScannerIdentity,
                    promotedByUserId = callerUserId,
                    promotedAtUtc = now
                });

                // Strictly obeys V14.1 security scan trigger (starts in PendingScan; never self-attests Passed on evidence_versions)
                var evidenceVersion = new EvidenceVersion
                {
                    Id = newVersionId,
                    AuditId = request.AuditId,
                    EvidenceDocumentId = doc.Id,
                    VersionNumber = nextVersionNumber + 1,
                    Sha256Hash = attachment.Sha256Hash,
                    StoragePath = evidenceRelPath,
                    FileSizeBytes = attachment.FileSizeBytes,
                    MimeType = attachment.MimeType,
                    UploadedByUserId = callerUserId,
                    UploadedAtUtc = now,
                    RevisionReason = revReason,
                    TechnicalValidationStatus = TechnicalValidationStatuses.PendingValidation,
                    FileSecurityScanStatus = FileSecurityScanStatuses.PendingScan,
                    LifecycleStatus = EvidenceLifecycleStatuses.Active,
                    ValidationNotes = provenanceJson
                };

                _db.EvidenceVersions.Add(evidenceVersion);

                attachment.PromotedEvidenceDocumentId = doc.Id;
                attachment.PromotedEvidenceVersionId = evidenceVersion.Id;
                attachment.PromotedByUserId = callerUserId;
                attachment.PromotedAtUtc = now;

                request.UpdatedAtUtc = now;
                request.VersionToken++;

                _db.UnitSubmissionEvents.Add(new UnitSubmissionEvent
                {
                    Id = Guid.NewGuid(),
                    SubmissionRequestId = request.Id,
                    SubmissionRevisionId = attachment.SubmissionRevisionId,
                    AttachmentId = attachment.Id,
                    EventType = SubmissionEventTypes.AttachmentPromotedToEvidence,
                    FromStatus = request.Status,
                    ToStatus = request.Status,
                    RevisionNumber = revNumber,
                    ActorUserId = callerUserId,
                    ActorRole = QualityManagerAuthorizationGuard.QualityManagerRole,
                    CommentText = docCode,
                    MetadataJson = provenanceJson,
                    CreatedAtUtc = now
                });

                await _db.SaveChangesAsync(cancellationToken);

                if (tx != null)
                {
                    await tx.CommitAsync(cancellationToken);
                }

                var promoter = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId, cancellationToken);

                return new EvidenceVersionDto
                {
                    Id = evidenceVersion.Id,
                    AuditId = evidenceVersion.AuditId,
                    EvidenceDocumentId = doc.Id,
                    DocumentCode = doc.DocumentCode,
                    DocumentTitle = doc.Title,
                    VersionNumber = evidenceVersion.VersionNumber,
                    Sha256Hash = evidenceVersion.Sha256Hash,
                    FileSizeBytes = evidenceVersion.FileSizeBytes,
                    MimeType = evidenceVersion.MimeType,
                    OriginalFileName = attachment.OriginalFileName,
                    UploadedByUserId = evidenceVersion.UploadedByUserId,
                    UploadedByNameAr = promoter?.FullNameAr ?? string.Empty,
                    UploadedAtUtc = evidenceVersion.UploadedAtUtc,
                    RevisionReason = evidenceVersion.RevisionReason,
                    TechnicalValidationStatus = evidenceVersion.TechnicalValidationStatus,
                    FileSecurityScanStatus = evidenceVersion.FileSecurityScanStatus,
                    LifecycleStatus = evidenceVersion.LifecycleStatus,
                    ValidationNotes = evidenceVersion.ValidationNotes
                };
            }
            catch (Exception ex) when (ex is not SubmissionException)
            {
                if (tx != null) await tx.RollbackAsync(cancellationToken);
                if (writtenEvidencePath != null)
                {
                    try { await _storageProvider.DeleteAsync(evidenceRelPath, cancellationToken); } catch { }
                }
                _logger.LogError(ex, "Failed to promote attachment '{AttachmentId}' from submission request '{RequestId}'.", attachmentId, requestId);
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.StorageWriteFailed,
                    "تعذر ترحيل المرفق إلى مستودع الأدلة الرسمي.");
            }
            catch
            {
                if (tx != null) await tx.RollbackAsync(cancellationToken);
                if (writtenEvidencePath != null)
                {
                    try { await _storageProvider.DeleteAsync(evidenceRelPath, cancellationToken); } catch { }
                }
                throw;
            }
        }

        public async Task<SubmissionAttachmentDownloadResult> DownloadAttachmentAsync(
            Guid requestId,
            Guid attachmentId,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            var request = await _db.UnitSubmissionRequests
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);

            if (request == null)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.RequestNotFound,
                    "طلب التسليم المطلوب غير موجود.");
            }

            var (isAllowed, caller, resolvedUnitId) = await _authz.AuthorizeUnitSubmissionAsync(
                callerUserId,
                request.OrganizationalUnitId,
                allowQualityManager: true,
                allowUnitRep: true,
                cancellationToken);

            if (!isAllowed)
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenRole,
                    "تنزيل مرفقات التسليم مقصور على مدير الجودة وممثل الجهة التنظيمية المعنية فقط.");
            }

            if (!caller.IsQualityManager && (!resolvedUnitId.HasValue || request.OrganizationalUnitId != resolvedUnitId.Value))
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenUnitAccess,
                    "لا يُسمح بتنزيل مرفق خارج نطاق الجهة التنظيمية المكلف بها.");
            }

            var attachment = await _db.UnitSubmissionAttachments
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == attachmentId && a.SubmissionRequestId == requestId, cancellationToken);

            if (attachment == null)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.AttachmentNotFound,
                    "المرفق المطلوب غير موجود.");
            }

            try
            {
                await using var stream = await _storageProvider.OpenReadAsync(attachment.StoragePath, cancellationToken);
                using var ms = new MemoryStream();
                await stream.CopyToAsync(ms, cancellationToken);
                return new SubmissionAttachmentDownloadResult(ms.ToArray(), attachment.MimeType, attachment.SanitizedFileName);
            }
            catch (FileNotFoundException)
            {
                throw new SubmissionNotFoundException(
                    SubmissionErrorCodes.FileNotFound,
                    "ملف المرفق الفعلي غير متوفر في وحدة التخزين.");
            }
        }

        public async Task<DashboardSubmissionSummaryDto> GetDashboardSubmissionSummaryAsync(
            Guid callerUserId,
            Guid? requestedUnitId = null,
            CancellationToken cancellationToken = default)
        {
            var (isAllowed, caller, resolvedUnitId) = await _authz.AuthorizeUnitSubmissionAsync(
                callerUserId,
                targetUnitId: requestedUnitId,
                allowQualityManager: true,
                allowUnitRep: true,
                cancellationToken);

            if (!isAllowed || (!caller.IsQualityManager && !resolvedUnitId.HasValue))
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenRole,
                    "ملخص التسليمات مقصور على مدير الجودة أو ممثل الوحدة التنظيمية المفعّل فقط.");
            }

            if (requestedUnitId.HasValue && resolvedUnitId.HasValue && requestedUnitId.Value != resolvedUnitId.Value)
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenUnitAccess,
                    "لا يُسمح بالوصول إلى ملخص تسليمات وحدة تنظيمية أخرى.");
            }

            var summaryQuery = _db.UnitSubmissionRequests.AsNoTracking().AsQueryable();
            if (!caller.IsQualityManager)
            {
                if (requestedUnitId.HasValue && resolvedUnitId.HasValue)
                {
                    summaryQuery = summaryQuery.Where(r => r.OrganizationalUnitId == resolvedUnitId.Value && r.OrganizationalUnit.IsActive);
                }
                else
                {
                    var allowedIds = caller.ActiveUnitIds.ToHashSet();
                    summaryQuery = summaryQuery.Where(r => allowedIds.Contains(r.OrganizationalUnitId) && r.OrganizationalUnit.IsActive);
                }
            }
            else if (resolvedUnitId.HasValue)
            {
                summaryQuery = summaryQuery.Where(r => r.OrganizationalUnitId == resolvedUnitId.Value);
            }

            var statuses = await summaryQuery
                .Select(r => r.Status)
                .ToListAsync(cancellationToken);

            return new DashboardSubmissionSummaryDto
            {
                TotalRequests = statuses.Count,
                PendingUnitAction = statuses.Count(s => s == SubmissionRequestStatuses.Requested || s == SubmissionRequestStatuses.DraftInProgress),
                IncomingSubmittedForReview = statuses.Count(s => s == SubmissionRequestStatuses.Submitted || s == SubmissionRequestStatuses.Resubmitted),
                UnderReview = statuses.Count(s => s == SubmissionRequestStatuses.UnderReview),
                ReturnedForCorrection = statuses.Count(s => s == SubmissionRequestStatuses.ReturnedForCorrection),
                AcceptedForAuditReview = statuses.Count(s => s == SubmissionRequestStatuses.AcceptedForAuditReview)
            };
        }

        // ---------------------------------------------------------------------
        // Internal Helpers
        // ---------------------------------------------------------------------
        private async Task EnsureActiveQualityManagerSubmissionAsync(Guid callerUserId, CancellationToken cancellationToken)
        {
            var (isAllowed, _, _) = await _authz.AuthorizeHealthCenterSubmissionAsync(
                callerUserId,
                allowQualityManager: true,
                allowHealthCenterRep: false,
                cancellationToken);

            if (!isAllowed)
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenRole,
                    "العملية مقصورة حصراً على مدير الجودة المفعّل (ROLE_QUALITY_MANAGER).");
            }
        }

        private async Task<Guid> EnsureActiveHealthCenterRepAsync(Guid callerUserId, CancellationToken cancellationToken)
        {
            var (isAllowed, _, resolvedUnitId) = await _authz.AuthorizeUnitSubmissionAsync(
                callerUserId,
                targetUnitId: null,
                allowQualityManager: false,
                allowUnitRep: true,
                cancellationToken);

            if (!isAllowed || !resolvedUnitId.HasValue)
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenRole,
                    "العملية مقصورة حصراً على ممثل الوحدة التنظيمية المفعّل والمقيد بوحدته التشغيلية.");
            }

            return resolvedUnitId.Value;
        }

        private async Task<string> ResolveSubmissionActorRoleAsync(
            Guid callerUserId,
            Guid organizationalUnitId,
            CancellationToken cancellationToken)
        {
            var user = await _db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == callerUserId && u.IsActive, cancellationToken);

            if (user == null)
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenRole,
                    "حساب المستخدم غير نشط أو غير مخول لتنفيذ إجراءات التسليم.");
            }

            var unit = await _db.OrganizationalUnits
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == organizationalUnitId && u.IsActive, cancellationToken);

            if (unit == null || !ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(unit))
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenUnitAccess,
                    "الوحدة التنظيمية المرتبطة بطلب التسليم غير نشطة أو خارج النطاق التشغيلي.");
            }

            var matchingRoles = await _db.UserRoleAssignments
                .AsNoTracking()
                .Where(r => r.UserId == callerUserId
                    && r.RevokedAtUtc == null
                    && r.OrganizationalUnitId == organizationalUnitId
                    && (r.RoleName == CallerAccessContext.HealthCenterRepRole || r.RoleName == CallerAccessContext.UnitRepRole))
                .Select(r => r.RoleName)
                .Distinct()
                .ToListAsync(cancellationToken);

            var isHealthCenterUnit = string.Equals(
                unit.Code,
                QualityManagerAuthorizationGuard.V1PilotUnitCode,
                StringComparison.OrdinalIgnoreCase);

            // Preserve V1 boundary: ROLE_HEALTH_CENTER_REP is exclusively valid for HEALTH_CENTER
            if (!isHealthCenterUnit && matchingRoles.Any(r =>
                string.Equals(r, CallerAccessContext.HealthCenterRepRole, StringComparison.OrdinalIgnoreCase)))
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenRole,
                    "دور ممثل المركز الصحي مقصور حصراً على المركز الصحي الجامعي.");
            }

            if (matchingRoles.Count != 1)
            {
                throw new SubmissionForbiddenException(
                    SubmissionErrorCodes.ForbiddenRole,
                    "تعذر تحديد دور ممثل وحدة صالح وغير متعارض لهذه الوحدة التنظيمية.");
            }

            return matchingRoles[0];
        }

        private UnitSubmissionRevision GetOrCreateActiveDraftRevision(
            UnitSubmissionRequest request,
            Guid callerUserId,
            DateTime now)
        {
            var existingDraft = request.Revisions
                .OrderByDescending(r => r.RevisionNumber)
                .FirstOrDefault(r => r.Status == SubmissionRevisionStatuses.Draft && !r.SubmittedAtUtc.HasValue);

            if (existingDraft != null)
            {
                return existingDraft;
            }

            var priorLatest = request.Revisions
                .OrderByDescending(r => r.RevisionNumber)
                .FirstOrDefault();

            var nextNumber = (priorLatest?.RevisionNumber ?? 0) + 1;
            var newDraft = new UnitSubmissionRevision
            {
                Id = Guid.NewGuid(),
                SubmissionRequestId = request.Id,
                RevisionNumber = nextNumber,
                ParentRevisionId = priorLatest?.Id,
                Status = SubmissionRevisionStatuses.Draft,
                ExecutiveSummary = priorLatest?.ExecutiveSummary ?? string.Empty,
                ActivitiesCompleted = priorLatest?.ActivitiesCompleted ?? string.Empty,
                ChallengesAndRisks = priorLatest?.ChallengesAndRisks ?? string.Empty,
                CorrectiveActionsSummary = priorLatest?.CorrectiveActionsSummary ?? string.Empty,
                AdditionalNotes = priorLatest?.AdditionalNotes ?? string.Empty,
                ResponsePayloadJson = priorLatest?.ResponsePayloadJson ?? "{}",
                CreatedByUserId = callerUserId,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            _db.UnitSubmissionRevisions.Add(newDraft);
            request.Revisions.Add(newDraft);
            request.LatestRevisionId = newDraft.Id;
            request.LatestRevisionNumber = newDraft.RevisionNumber;

            return newDraft;
        }

        private static void EnsureExpectedVersion(UnitSubmissionRequest request, int? expectedVersionToken)
        {
            if (expectedVersionToken.HasValue && request.VersionToken != expectedVersionToken.Value)
            {
                throw new SubmissionConflictException(
                    SubmissionErrorCodes.ConcurrencyConflict,
                    "تم تحديث حالة طلب التسليم من مستخدم آخر؛ يرجى تحديث البيانات والمحاولة مجدداً.");
            }
        }

        private async Task<UnitSubmissionRequest?> LoadSubmissionGraphAsync(Guid requestId, CancellationToken cancellationToken)
        {
            return await _db.UnitSubmissionRequests
                .AsNoTracking()
                .Include(r => r.Audit)
                    .ThenInclude(a => a.IsoStandard)
                .Include(r => r.Audit)
                    .ThenInclude(a => a.AuditCycle)
                .Include(r => r.OrganizationalUnit)
                .Include(r => r.CreatedByUser)
                .Include(r => r.LatestRevision)
                .Include(r => r.Revisions)
                    .ThenInclude(rev => rev.SubmittedByUser)
                .Include(r => r.Revisions)
                    .ThenInclude(rev => rev.ReviewedByUser)
                .Include(r => r.Attachments)
                    .ThenInclude(att => att.UploadedByUser)
                .Include(r => r.Events)
                    .ThenInclude(ev => ev.ActorUser)
                .FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);
        }

        private static SubmissionRequestSummaryDto MapSummaryDto(UnitSubmissionRequest r)
        {
            var latestRev = r.LatestRevision ?? r.Revisions.OrderByDescending(x => x.RevisionNumber).FirstOrDefault();
            var latestCommentRev = r.Revisions
                .Where(x => !string.IsNullOrWhiteSpace(x.ReviewComment))
                .OrderByDescending(x => x.RevisionNumber)
                .FirstOrDefault();

            return new SubmissionRequestSummaryDto
            {
                Id = r.Id,
                AuditId = r.AuditId,
                AuditStatus = r.Audit?.CurrentStatus ?? string.Empty,
                AuditCycleCode = r.Audit?.AuditCycle?.Code,
                IsoStandardCode = r.Audit?.IsoStandard?.Code,
                OrganizationalUnitId = r.OrganizationalUnitId,
                UnitCode = r.UnitCode,
                UnitNameAr = r.OrganizationalUnit?.NameAr ?? string.Empty,
                UnitNameEn = r.OrganizationalUnit?.NameEn ?? string.Empty,
                Title = r.Title,
                Description = r.Description,
                RequiredReportFields = ParseStringList(r.RequiredReportFieldsJson),
                RequiredEvidenceDescriptions = ParseStringList(r.RequiredEvidenceDescriptionsJson),
                Status = r.Status,
                DueDate = r.DueDate,
                CreatedByUserId = r.CreatedByUserId,
                CreatedByNameAr = r.CreatedByUser?.FullNameAr ?? string.Empty,
                CreatedByNameEn = r.CreatedByUser?.FullNameEn ?? string.Empty,
                CreatedAtUtc = r.CreatedAtUtc,
                UpdatedAtUtc = r.UpdatedAtUtc,
                LatestRevisionId = r.LatestRevisionId,
                LatestRevisionNumber = r.LatestRevisionNumber,
                LastSubmittedAtUtc = latestRev?.SubmittedAtUtc,
                LatestReviewComment = latestCommentRev?.ReviewComment,
                AcceptedAtUtc = r.AcceptedAtUtc,
                ActiveAttachmentsCount = r.Attachments.Count(a => !a.IsRemoved),
                VersionToken = r.VersionToken
            };
        }

        private static SubmissionRequestDetailDto MapDetailDto(UnitSubmissionRequest r)
        {
            var attachmentsByRevision = r.Attachments
                .OrderBy(a => a.UploadedAtUtc)
                .ThenBy(a => a.Id)
                .GroupBy(a => a.SubmissionRevisionId)
                .ToDictionary(g => g.Key, g => g.Select(MapAttachmentDto).ToList());

            return new SubmissionRequestDetailDto
            {
                Request = MapSummaryDto(r),
                Revisions = r.Revisions
                    .OrderByDescending(rev => rev.RevisionNumber)
                    .Select(rev => new SubmissionRevisionDto
                    {
                        Id = rev.Id,
                        SubmissionRequestId = rev.SubmissionRequestId,
                        RevisionNumber = rev.RevisionNumber,
                        ParentRevisionId = rev.ParentRevisionId,
                        Status = rev.Status,
                        ExecutiveSummary = rev.ExecutiveSummary,
                        ActivitiesCompleted = rev.ActivitiesCompleted,
                        ChallengesAndRisks = rev.ChallengesAndRisks,
                        CorrectiveActionsSummary = rev.CorrectiveActionsSummary,
                        AdditionalNotes = rev.AdditionalNotes,
                        StructuredResponses = ParseStructuredResponses(rev.ResponsePayloadJson),
                        PackageSha256 = rev.PackageSha256,
                        CreatedAtUtc = rev.CreatedAtUtc,
                        UpdatedAtUtc = rev.UpdatedAtUtc,
                        SubmittedByUserId = rev.SubmittedByUserId,
                        SubmittedByNameAr = rev.SubmittedByUser?.FullNameAr,
                        SubmittedByNameEn = rev.SubmittedByUser?.FullNameEn,
                        SubmittedAtUtc = rev.SubmittedAtUtc,
                        ReviewStartedByUserId = rev.ReviewStartedByUserId,
                        ReviewStartedAtUtc = rev.ReviewStartedAtUtc,
                        ReviewedByUserId = rev.ReviewedByUserId,
                        ReviewedByNameAr = rev.ReviewedByUser?.FullNameAr,
                        ReviewedByNameEn = rev.ReviewedByUser?.FullNameEn,
                        ReviewedAtUtc = rev.ReviewedAtUtc,
                        ReviewDecision = rev.ReviewDecision,
                        ReviewComment = rev.ReviewComment,
                        Attachments = attachmentsByRevision.TryGetValue(rev.Id, out var revAtts)
                            ? revAtts
                            : new List<SubmissionAttachmentDto>()
                    })
                    .ToList(),
                Events = r.Events
                    .OrderBy(e => e.CreatedAtUtc)
                    .ThenBy(e => e.Id)
                    .Select(e => new SubmissionEventDto
                    {
                        Id = e.Id,
                        SubmissionRequestId = e.SubmissionRequestId,
                        SubmissionRevisionId = e.SubmissionRevisionId,
                        AttachmentId = e.AttachmentId,
                        EventType = e.EventType,
                        FromStatus = e.FromStatus,
                        ToStatus = e.ToStatus,
                        RevisionNumber = e.RevisionNumber,
                        ActorUserId = e.ActorUserId,
                        ActorNameAr = e.ActorUser?.FullNameAr,
                        ActorNameEn = e.ActorUser?.FullNameEn,
                        ActorRole = e.ActorRole,
                        CommentText = e.CommentText,
                        PackageSha256 = e.PackageSha256,
                        CreatedAtUtc = e.CreatedAtUtc
                    })
                    .ToList()
            };
        }

        private static SubmissionAttachmentDto MapAttachmentDto(UnitSubmissionAttachment a)
            => MapAttachmentDto(a, null);

        private static SubmissionAttachmentDto MapAttachmentDto(UnitSubmissionAttachment a, User? uploadedByOverride) => new()
        {
            Id = a.Id,
            SubmissionRequestId = a.SubmissionRequestId,
            SubmissionRevisionId = a.SubmissionRevisionId,
            OriginalFileName = a.OriginalFileName,
            SanitizedFileName = a.SanitizedFileName,
            MimeType = a.MimeType,
            FileSizeBytes = a.FileSizeBytes,
            Sha256Hash = a.Sha256Hash,
            Description = a.Description,
            UploadedByUserId = a.UploadedByUserId,
            UploadedByNameAr = uploadedByOverride?.FullNameAr ?? a.UploadedByUser?.FullNameAr ?? string.Empty,
            UploadedByNameEn = uploadedByOverride?.FullNameEn ?? a.UploadedByUser?.FullNameEn ?? string.Empty,
            UploadedAtUtc = a.UploadedAtUtc,
            IsRemoved = a.IsRemoved,
            FileSecurityScanStatus = a.FileSecurityScanStatus,
            ScannerIdentity = a.ScannerIdentity,
            ScannerName = a.ScannerName,
            SecurityScannedAtUtc = a.SecurityScannedAtUtc,
            SecurityScanNotes = a.SecurityScanNotes,
            PromotedEvidenceDocumentId = a.PromotedEvidenceDocumentId,
            PromotedEvidenceVersionId = a.PromotedEvidenceVersionId,
            PromotedByUserId = a.PromotedByUserId,
            PromotedAtUtc = a.PromotedAtUtc
        };

        private static string ComputePackageSha256(
            Guid requestId,
            UnitSubmissionRevision revision,
            IReadOnlyList<UnitSubmissionAttachment> activeAttachments)
        {
            var payload = new
            {
                requestId,
                revisionNumber = revision.RevisionNumber,
                executiveSummary = revision.ExecutiveSummary ?? string.Empty,
                activitiesCompleted = revision.ActivitiesCompleted ?? string.Empty,
                challengesAndRisks = revision.ChallengesAndRisks ?? string.Empty,
                correctiveActionsSummary = revision.CorrectiveActionsSummary ?? string.Empty,
                additionalNotes = revision.AdditionalNotes ?? string.Empty,
                structuredResponses = ParseStructuredResponses(revision.ResponsePayloadJson)
                    .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                    .ToList(),
                attachments = activeAttachments
                    .OrderBy(a => a.Sha256Hash, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(a => a.SanitizedFileName, StringComparer.Ordinal)
                    .Select(a => new { a.Id, a.Sha256Hash, a.FileSizeBytes })
                    .ToList()
            };

            var canonicalJson = JsonSerializer.Serialize(payload);
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalJson))).ToLowerInvariant();
        }

        private static List<string> CleanStringList(IEnumerable<string>? items) =>
            (items ?? Array.Empty<string>())
                .Select(x => (x ?? string.Empty).Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        private static string? NormalizeOptionalKey(string? raw) =>
            string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();

        private static List<string> ParseStringList(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<string>();
            try
            {
                return JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
            }
            catch
            {
                return new List<string>();
            }
        }

        private static Dictionary<string, string> ParseStructuredResponses(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, string>();
            try
            {
                return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new Dictionary<string, string>();
            }
            catch
            {
                return new Dictionary<string, string>();
            }
        }
    }
}
