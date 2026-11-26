using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Services
{
    public enum AuditChecklistResolutionOutcome
    {
        ALREADY_BOUND,
        RESOLVABLE_FROM_ARTIFACTS,
        RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE,
        CONFLICTING_REFERENCES,
        MISSING_CHILD,
        MANUAL_REVIEW_REQUIRED,
        NO_CATALOGUE_APPLICABLE
    }

    public sealed record AuditChecklistResolutionResult(
        AuditChecklistResolutionOutcome Outcome,
        InstitutionalChecklist? Checklist,
        string? ErrorCode,
        string? Reason);
    /// <summary>
    /// First-class institutional checklist execution, required evidence tracking,
    /// finding/CAP traceability, historical baseline reference, and current-cycle authorization gate service.
    /// Strictly separate from ISO normative catalog tables (IsoStandard/IsoClause/IsoRequirement).
    /// </summary>
    public class InstitutionalChecklistService : IInstitutionalChecklistService
    {
        private readonly IsoDbContext _db;
        private readonly InstitutionalAuthorizationSettings? _authSettings;

        private static readonly HashSet<string> ValidAssessmentStatuses = new(StringComparer.Ordinal)
        {
            "NotAssessed",
            "مطابق",
            "غير مطابق"
        };

        private static readonly HashSet<string> ValidSlotConditions = new(StringComparer.Ordinal)
        {
            "NotSubmitted",
            "Submitted",
            "Missing",
            "Outdated",
            "DraftUnsigned",
            "Verified"
        };

        private static readonly HashSet<string> ValidAuthorizationStatuses = new(StringComparer.Ordinal)
        {
            "PendingCurrentAuthorization",
            "AuthorizedByReference",
            "DiagnosticPreAuditOnly"
        };

        private static readonly HashSet<string> AllowedFindingTypes = new(StringComparer.Ordinal)
        {
            "MajorNonConformance",
            "MinorNonConformance",
            "NonConformance",
            "Observation",
            "OpportunityForImprovement"
        };

        public InstitutionalChecklistService(
            IsoDbContext db,
            IOptions<InstitutionalAuthorizationSettings>? authOptions = null)
        {
            _db = db;
            _authSettings = authOptions?.Value;
        }

        public async Task<InstitutionalChecklistCatalogDto> GetActiveCatalogAsync(string? unitCode = null)
        {
            var effectiveUnitCode = string.IsNullOrWhiteSpace(unitCode)
                ? QualityManagerAuthorizationGuard.V1PilotUnitCode
                : (ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.ResolveCatalogueProfileCode(unitCode) ?? unitCode.Trim().ToUpperInvariant());

            var checklist = await LoadActiveChecklistHeaderAsync();
            var domains = await LoadApplicableDomainsAsync(checklist.Id, effectiveUnitCode);
            var questionIds = domains.SelectMany(d => d.Questions).Select(q => q.Id).ToHashSet();

            var qLinks = await _db.InstitutionalQuestionRequiredEvidences
                .Include(l => l.RequiredEvidenceItem)
                .AsNoTracking()
                .Where(l => questionIds.Contains(l.QuestionId))
                .OrderBy(l => l.DisplayOrder)
                .ToListAsync();

            var evCodesByQ = qLinks
                .GroupBy(l => l.QuestionId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.RequiredEvidenceItem.EvidenceCode).ToList());

            var historical = await LoadHistoricalRecordsAsync(effectiveUnitCode);

            var domainDtos = domains.Select(d => new InstitutionalDomainCatalogDto
            {
                Id = d.Id,
                DomainCode = d.DomainCode,
                DomainScope = d.DomainScope,
                ApplicableUnitCode = d.ApplicableUnitCode,
                SequenceOrder = d.SequenceOrder,
                TitleAr = d.TitleAr,
                TitleEn = d.TitleEn,
                OfficialSourceSection = d.OfficialSourceSection,
                Questions = d.Questions
                    .OrderBy(q => q.SequenceInDomain)
                    .Select(q => new InstitutionalQuestionCatalogDto
                    {
                        Id = q.Id,
                        DomainId = q.DomainId,
                        DomainCode = d.DomainCode,
                        QuestionCode = q.QuestionCode,
                        SequenceInDomain = q.SequenceInDomain,
                        SequenceGlobal = q.SequenceGlobal,
                        QuestionTextAr = q.QuestionTextAr,
                        QuestionTextEn = q.QuestionTextEn,
                        IsoClauseHint = q.IsoClauseHint,
                        IsMandatory = q.IsMandatory,
                        RequiredEvidenceCodes = evCodesByQ.TryGetValue(q.Id, out var codes) ? codes : new List<string>()
                    })
                    .ToList(),
                RequiredEvidenceItems = d.RequiredEvidenceItems
                    .OrderBy(e => e.SequenceInDomain)
                    .Select(e => new InstitutionalRequiredEvidenceCatalogDto
                    {
                        Id = e.Id,
                        DomainId = e.DomainId,
                        DomainCode = d.DomainCode,
                        EvidenceCode = e.EvidenceCode,
                        SequenceInDomain = e.SequenceInDomain,
                        EvidenceNameAr = e.EvidenceNameAr,
                        EvidenceNameEn = e.EvidenceNameEn,
                        IsoClauseHint = e.IsoClauseHint
                    })
                    .ToList()
            }).ToList();

            return new InstitutionalChecklistCatalogDto
            {
                ChecklistId = checklist.Id,
                ChecklistCode = checklist.ChecklistCode,
                Version = checklist.Version,
                TitleAr = checklist.TitleAr,
                TitleEn = checklist.TitleEn,
                SourceDocumentName = checklist.SourceDocumentName,
                SourceFormCode = checklist.SourceFormCode,
                SourceSha256 = checklist.SourceSha256,
                Status = checklist.Status,
                TotalDomains = domainDtos.Count,
                SharedDomainsCount = domainDtos.Count(d => string.Equals(d.DomainScope, "Shared", StringComparison.Ordinal)),
                UnitSpecificDomainsCount = domainDtos.Count(d => string.Equals(d.DomainScope, "UnitSpecific", StringComparison.Ordinal)),
                TotalQuestions = domainDtos.Sum(d => d.Questions.Count),
                TotalRequiredEvidenceItems = domainDtos.Sum(d => d.RequiredEvidenceItems.Count),
                Domains = domainDtos,
                HistoricalBaseline = historical
            };
        }

        public async Task<AuditChecklistWorkspaceDto> GetAuditChecklistWorkspaceAsync(Guid auditId)
        {
            var audit = await LoadAuditWithUnitAsync(auditId);
            var unitCode = ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.ResolveCatalogueProfileCode(audit.OrganizationalUnit)
                ?? throw new AuditScopeException($"الوحدة التنظيمية للتدقيق ('{audit.OrganizationalUnit?.Code ?? "UNKNOWN"}') غير مشمولة في النطاق التشغيلي المعتمد.");
            var checklist = await ResolveRequiredAuditBoundChecklistAsync(audit);
            var domains = await LoadApplicableDomainsAsync(checklist.Id, unitCode);
            var domainIds = domains.Select(d => d.Id).ToHashSet();
            var questions = domains.SelectMany(d => d.Questions).OrderBy(q => q.SequenceGlobal).ToList();
            var questionIds = questions.Select(q => q.Id).ToHashSet();
            var evItems = domains.SelectMany(d => d.RequiredEvidenceItems).ToList();
            var evItemIds = evItems.Select(e => e.Id).ToHashSet();

            var qEvLinks = await _db.InstitutionalQuestionRequiredEvidences
                .Include(l => l.RequiredEvidenceItem)
                .AsNoTracking()
                .Where(l => questionIds.Contains(l.QuestionId))
                .OrderBy(l => l.DisplayOrder)
                .ToListAsync();
            var evCodesByQuestion = qEvLinks
                .GroupBy(l => l.QuestionId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.RequiredEvidenceItem.EvidenceCode).ToList());

            var assessments = await _db.AuditChecklistAssessments
                .Include(a => a.AssessedByUser)
                .AsNoTracking()
                .Where(a => a.AuditId == auditId && a.ChecklistId == checklist.Id)
                .ToListAsync();
            var assessmentByQuestion = assessments.ToDictionary(a => a.QuestionId);

            var slotObservations = await _db.AuditChecklistEvidenceSlotObservations
                .AsNoTracking()
                .Where(o => o.AuditId == auditId && evItemIds.Contains(o.RequiredEvidenceItemId))
                .ToListAsync();
            var obsByEvItem = slotObservations.ToDictionary(o => o.RequiredEvidenceItemId);

            var evLinks = await _db.AuditChecklistEvidenceLinks
                .Include(l => l.EvidenceDocument)
                .Include(l => l.EvidenceVersion)
                .Include(l => l.LinkedByUser)
                .AsNoTracking()
                .Where(l => l.AuditId == auditId && l.IsActive && evItemIds.Contains(l.RequiredEvidenceItemId))
                .OrderByDescending(l => l.LinkedAtUtc)
                .ToListAsync();
            var linksByEvItem = evLinks.GroupBy(l => l.RequiredEvidenceItemId).ToDictionary(g => g.Key, g => g.ToList());

            var auditFindings = await _db.AuditFindings
                .Include(f => f.ActionProjection)
                .AsNoTracking()
                .Where(f => f.AuditId == auditId)
                .OrderByDescending(f => f.LoggedAtUtc)
                .ToListAsync();
            var findingById = auditFindings.ToDictionary(f => f.Id);

            var findingLinks = await _db.AuditChecklistFindingLinks
                .AsNoTracking()
                .Where(fl => fl.AuditId == auditId && questionIds.Contains(fl.QuestionId))
                .ToListAsync();

            var findingsByQuestion = BuildFindingsByQuestionLookup(auditFindings, findingLinks, findingById);
            var gateDto = await BuildAuthorizationGateDtoAsync(auditId);
            var historical = await LoadHistoricalRecordsAsync(unitCode);

            var domainDtos = new List<AuditChecklistDomainDto>(domains.Count);
            foreach (var d in domains.OrderBy(d => d.SequenceOrder))
            {
                var qDtos = d.Questions.OrderBy(q => q.SequenceInDomain).Select(q =>
                {
                    assessmentByQuestion.TryGetValue(q.Id, out var ass);
                    var status = ass?.AssessmentStatus ?? "NotAssessed";
                    return new AuditChecklistQuestionStateDto
                    {
                        QuestionId = q.Id,
                        DomainId = d.Id,
                        DomainCode = d.DomainCode,
                        DomainScope = d.DomainScope,
                        QuestionCode = q.QuestionCode,
                        SequenceInDomain = q.SequenceInDomain,
                        SequenceGlobal = q.SequenceGlobal,
                        QuestionTextAr = q.QuestionTextAr,
                        QuestionTextEn = q.QuestionTextEn,
                        IsoClauseHint = q.IsoClauseHint,
                        AssessmentStatus = status,
                        AuditorObservation = ass?.AuditorObservation,
                        AssessedByUserId = ass?.AssessedByUserId,
                        AssessedByNameAr = ass?.AssessedByUser?.FullNameAr,
                        AssessedAtUtc = ass?.AssessedAtUtc,
                        HumanVerificationStatus = ass?.HumanVerificationStatus ?? "PendingHumanReview",
                        RequiredEvidenceCodes = evCodesByQuestion.TryGetValue(q.Id, out var codes) ? codes : new List<string>(),
                        LinkedFindings = findingsByQuestion.TryGetValue(q.Id, out var qFindings) ? qFindings : new List<AuditChecklistLinkedFindingDto>()
                    };
                }).ToList();

                var slotDtos = d.RequiredEvidenceItems.OrderBy(e => e.SequenceInDomain).Select(e =>
                {
                    obsByEvItem.TryGetValue(e.Id, out var obs);
                    var activeLinks = linksByEvItem.TryGetValue(e.Id, out var list) ? list : new List<AuditChecklistEvidenceLink>();
                    var effectiveCondition = obs?.SlotCondition
                        ?? (activeLinks.Count > 0 ? "Submitted" : "NotSubmitted");

                    return new AuditChecklistRequiredEvidenceSlotDto
                    {
                        RequiredEvidenceItemId = e.Id,
                        DomainId = d.Id,
                        DomainCode = d.DomainCode,
                        EvidenceCode = e.EvidenceCode,
                        SequenceInDomain = e.SequenceInDomain,
                        EvidenceNameAr = e.EvidenceNameAr,
                        EvidenceNameEn = e.EvidenceNameEn,
                        IsoClauseHint = e.IsoClauseHint,
                        SlotCondition = effectiveCondition,
                        ObservationNote = obs?.ObservationNote,
                        ObservationUpdatedAtUtc = obs?.UpdatedAtUtc,
                        LinkedEvidence = activeLinks.Select(l => new AuditChecklistEvidenceLinkItemDto
                        {
                            LinkId = l.Id,
                            EvidenceDocumentId = l.EvidenceDocumentId,
                            DocumentCode = l.EvidenceDocument?.DocumentCode ?? string.Empty,
                            DocumentTitle = l.EvidenceDocument?.Title ?? string.Empty,
                            EvidenceVersionId = l.EvidenceVersionId,
                            VersionNumber = l.EvidenceVersion?.VersionNumber ?? 0,
                            FileName = System.IO.Path.GetFileName(l.EvidenceVersion?.StoragePath) ?? string.Empty,
                            LifecycleStatus = l.EvidenceVersion?.LifecycleStatus ?? string.Empty,
                            FileSecurityScanStatus = l.EvidenceVersion?.FileSecurityScanStatus ?? string.Empty,
                            TechnicalValidationStatus = l.EvidenceVersion?.TechnicalValidationStatus ?? string.Empty,
                            ObservationNote = l.ObservationNote,
                            IsActive = l.IsActive,
                            LinkedAtUtc = l.LinkedAtUtc,
                            LinkedByNameAr = l.LinkedByUser?.FullNameAr ?? "مدير الجودة"
                        }).ToList()
                    };
                }).ToList();

                domainDtos.Add(new AuditChecklistDomainDto
                {
                    DomainId = d.Id,
                    DomainCode = d.DomainCode,
                    DomainScope = d.DomainScope,
                    ApplicableUnitCode = d.ApplicableUnitCode,
                    SequenceOrder = d.SequenceOrder,
                    TitleAr = d.TitleAr,
                    TitleEn = d.TitleEn,
                    OfficialSourceSection = d.OfficialSourceSection,
                    TotalQuestions = qDtos.Count,
                    AssessedQuestions = qDtos.Count(q => q.AssessmentStatus != "NotAssessed"),
                    CompliantQuestions = qDtos.Count(q => q.AssessmentStatus == "مطابق"),
                    NonCompliantQuestions = qDtos.Count(q => q.AssessmentStatus == "غير مطابق"),
                    Questions = qDtos,
                    RequiredEvidenceSlots = slotDtos
                });
            }

            int totalQ = domainDtos.Sum(d => d.TotalQuestions);
            int assessedQ = domainDtos.Sum(d => d.AssessedQuestions);
            int compliantQ = domainDtos.Sum(d => d.CompliantQuestions);
            int nonCompliantQ = domainDtos.Sum(d => d.NonCompliantQuestions);
            int notAssessedQ = totalQ - assessedQ;

            return new AuditChecklistWorkspaceDto
            {
                AuditId = audit.Id,
                UnitCode = audit.OrganizationalUnit?.Code ?? string.Empty,
                UnitNameAr = audit.OrganizationalUnit?.NameAr ?? string.Empty,
                UnitNameEn = audit.OrganizationalUnit?.NameEn ?? string.Empty,
                AuditStatus = audit.CurrentStatus,
                ChecklistId = checklist.Id,
                ChecklistCode = checklist.ChecklistCode,
                ChecklistVersion = checklist.Version,
                ChecklistTitleAr = checklist.TitleAr,
                ChecklistTitleEn = checklist.TitleEn,
                SourceFormCode = checklist.SourceFormCode,
                TotalDomains = domainDtos.Count,
                SharedDomainsCount = domainDtos.Count(d => d.DomainScope == "Shared"),
                UnitSpecificDomainsCount = domainDtos.Count(d => d.DomainScope == "UnitSpecific"),
                TotalQuestions = totalQ,
                AssessedCount = assessedQ,
                CompliantCount = compliantQ,
                NonCompliantCount = nonCompliantQ,
                NotAssessedCount = notAssessedQ,
                AssessmentCompletionPercentage = totalQ > 0 ? Math.Round(assessedQ * 100.0 / totalQ, 1) : 0,
                AssessedComplianceRatePercentage = assessedQ > 0 ? Math.Round(compliantQ * 100.0 / assessedQ, 1) : null,
                TotalRequiredEvidenceItems = domainDtos.Sum(d => d.RequiredEvidenceSlots.Count),
                CoveredRequiredEvidenceItems = domainDtos.SelectMany(d => d.RequiredEvidenceSlots).Count(s => s.LinkedEvidence.Count > 0),
                AuthorizationGate = gateDto,
                Domains = domainDtos,
                HistoricalBaseline = historical
            };
        }

        public async Task<AuditChecklistQuestionStateDto> UpdateQuestionAssessmentAsync(
            Guid auditId,
            Guid questionId,
            UpdateChecklistQuestionAssessmentRequest request,
            Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            var audit = await EnsureEditablePilotAuditAsync(auditId);
            var boundChecklist = await ResolveRequiredAuditBoundChecklistAsync(audit);

            var cleanStatus = (request.AssessmentStatus ?? string.Empty).Trim();
            if (!ValidAssessmentStatuses.Contains(cleanStatus))
            {
                throw new ArgumentException(
                    $"حالة تقييم السؤال '{cleanStatus}' غير صالحة. القيم المعتمدة حسب كتاب التعليمات هي: 'مطابق' أو 'غير مطابق' أو 'NotAssessed'. يمنع استخدام 'NotApplicable' هنا.");
            }

            var question = await _db.InstitutionalChecklistQuestions
                .Include(q => q.Domain)
                    .ThenInclude(d => d.Checklist)
                .FirstOrDefaultAsync(q => q.Id == questionId);

            if (question == null)
            {
                throw new KeyNotFoundException($"سؤال قائمة التدقيق '{questionId}' غير موجود.");
            }
            if (question.Domain == null || question.Domain.Checklist == null)
            {
                throw new TransitionValidationException(
                    "CHECKLIST_CHILD_MISSING",
                    $"المجال أو القائمة المرتبطة بسؤال التدقيق '{questionId}' غير موجودة.");
            }
            if (question.Domain.ChecklistId != boundChecklist.Id)
            {
                throw new TransitionValidationException(
                    "CHECKLIST_CROSS_VERSION_ARTIFACT",
                    $"سؤال قائمة التدقيق '{questionId}' لا ينتمي إلى إصدار القائمة المرتبط بهذا التدقيق.");
            }

            EnsureQuestionApplicableToAuditUnit(question, ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.ResolveCatalogueProfileCode(audit.OrganizationalUnit) ?? audit.OrganizationalUnit!.Code);

            var existing = await _db.AuditChecklistAssessments
                .FirstOrDefaultAsync(a => a.AuditId == auditId && a.QuestionId == questionId);

            var now = DateTime.UtcNow;
            var isAssessed = !string.Equals(cleanStatus, "NotAssessed", StringComparison.Ordinal);

            if (existing == null)
            {
                existing = new AuditChecklistAssessment
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    ChecklistId = boundChecklist.Id,
                    ChecklistVersion = boundChecklist.Version,
                    QuestionId = question.Id,
                    AssessmentStatus = cleanStatus,
                    AuditorObservation = string.IsNullOrWhiteSpace(request.AuditorObservation) ? null : request.AuditorObservation.Trim(),
                    AssessedByUserId = isAssessed ? callerUserId : null,
                    AssessedAtUtc = isAssessed ? now : null,
                    HumanVerificationStatus = isAssessed ? "HumanVerified" : "PendingHumanReview",
                    UpdatedAtUtc = now
                };
                _db.AuditChecklistAssessments.Add(existing);
            }
            else
            {
                existing.ChecklistId = boundChecklist.Id;
                existing.ChecklistVersion = boundChecklist.Version;
                existing.AssessmentStatus = cleanStatus;
                existing.AuditorObservation = string.IsNullOrWhiteSpace(request.AuditorObservation) ? null : request.AuditorObservation.Trim();
                existing.AssessedByUserId = isAssessed ? callerUserId : null;
                existing.AssessedAtUtc = isAssessed ? now : null;
                existing.HumanVerificationStatus = isAssessed ? "HumanVerified" : "PendingHumanReview";
                existing.UpdatedAtUtc = now;
            }

            await _db.SaveChangesAsync();

            var workspace = await GetAuditChecklistWorkspaceAsync(auditId);
            return workspace.Domains.SelectMany(d => d.Questions).First(q => q.QuestionId == questionId);
        }

        public async Task<AuditChecklistRequiredEvidenceSlotDto> UpdateEvidenceSlotObservationAsync(
            Guid auditId,
            Guid requiredEvidenceItemId,
            UpdateChecklistEvidenceObservationRequest request,
            Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            var audit = await EnsureEditablePilotAuditAsync(auditId);
            var boundChecklist = await ResolveRequiredAuditBoundChecklistAsync(audit);

            var cleanCondition = (request.SlotCondition ?? string.Empty).Trim();
            if (!ValidSlotConditions.Contains(cleanCondition))
            {
                throw new ArgumentException($"حالة الدليل '{cleanCondition}' غير مدعومة.");
            }

            var item = await _db.InstitutionalRequiredEvidenceItems
                .Include(e => e.Domain)
                .FirstOrDefaultAsync(e => e.Id == requiredEvidenceItemId);

            if (item == null)
            {
                throw new KeyNotFoundException($"عنصر الدليل المطلوب '{requiredEvidenceItemId}' غير موجود.");
            }
            if (item.Domain == null)
            {
                throw new TransitionValidationException(
                    "CHECKLIST_CHILD_MISSING",
                    $"المجال المرتبط بعنصر الدليل '{requiredEvidenceItemId}' غير موجود.");
            }
            if (item.Domain.ChecklistId != boundChecklist.Id)
            {
                throw new TransitionValidationException(
                    "CHECKLIST_CROSS_VERSION_ARTIFACT",
                    $"عنصر الدليل المطلوب '{requiredEvidenceItemId}' لا ينتمي إلى إصدار القائمة المرتبط بهذا التدقيق.");
            }

            EnsureDomainApplicableToUnit(item.Domain, ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.ResolveCatalogueProfileCode(audit.OrganizationalUnit) ?? audit.OrganizationalUnit!.Code);

            var existing = await _db.AuditChecklistEvidenceSlotObservations
                .FirstOrDefaultAsync(o => o.AuditId == auditId && o.RequiredEvidenceItemId == requiredEvidenceItemId);

            var now = DateTime.UtcNow;
            if (existing == null)
            {
                existing = new AuditChecklistEvidenceSlotObservation
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    RequiredEvidenceItemId = requiredEvidenceItemId,
                    SlotCondition = cleanCondition,
                    ObservationNote = string.IsNullOrWhiteSpace(request.ObservationNote) ? null : request.ObservationNote.Trim(),
                    UpdatedByUserId = callerUserId,
                    UpdatedAtUtc = now
                };
                _db.AuditChecklistEvidenceSlotObservations.Add(existing);
            }
            else
            {
                existing.SlotCondition = cleanCondition;
                existing.ObservationNote = string.IsNullOrWhiteSpace(request.ObservationNote) ? null : request.ObservationNote.Trim();
                existing.UpdatedByUserId = callerUserId;
                existing.UpdatedAtUtc = now;
            }

            await _db.SaveChangesAsync();

            var workspace = await GetAuditChecklistWorkspaceAsync(auditId);
            return workspace.Domains.SelectMany(d => d.RequiredEvidenceSlots).First(s => s.RequiredEvidenceItemId == requiredEvidenceItemId);
        }

        public async Task<AuditChecklistRequiredEvidenceSlotDto> LinkEvidenceToSlotAsync(
            Guid auditId,
            Guid requiredEvidenceItemId,
            LinkChecklistEvidenceRequest request,
            Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            var audit = await EnsureEditablePilotAuditAsync(auditId);
            var boundChecklist = await ResolveRequiredAuditBoundChecklistAsync(audit);

            var item = await _db.InstitutionalRequiredEvidenceItems
                .Include(e => e.Domain)
                .FirstOrDefaultAsync(e => e.Id == requiredEvidenceItemId);
            if (item == null)
            {
                throw new KeyNotFoundException($"عنصر الدليل المطلوب '{requiredEvidenceItemId}' غير موجود.");
            }
            if (item.Domain == null)
            {
                throw new TransitionValidationException(
                    "CHECKLIST_CHILD_MISSING",
                    $"المجال المرتبط بعنصر الدليل '{requiredEvidenceItemId}' غير موجود.");
            }
            if (item.Domain.ChecklistId != boundChecklist.Id)
            {
                throw new TransitionValidationException(
                    "CHECKLIST_CROSS_VERSION_ARTIFACT",
                    $"عنصر الدليل المطلوب '{requiredEvidenceItemId}' لا ينتمي إلى إصدار القائمة المرتبط بهذا التدقيق.");
            }
            EnsureDomainApplicableToUnit(item.Domain, ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.ResolveCatalogueProfileCode(audit.OrganizationalUnit) ?? audit.OrganizationalUnit!.Code);

            var evVersion = await _db.EvidenceVersions
                .Include(v => v.EvidenceDocument)
                    .ThenInclude(d => d.OrganizationalUnit)
                .FirstOrDefaultAsync(v => v.Id == request.EvidenceVersionId);

            if (evVersion == null)
            {
                throw new KeyNotFoundException($"إصدار الدليل '{request.EvidenceVersionId}' غير موجود.");
            }

            if (evVersion.EvidenceDocument == null || evVersion.EvidenceDocument.OrganizationalUnitId != audit.OrganizationalUnitId)
            {
                throw new AuditScopeException("يمنع ربط دليل يتبع لوحدة تنظيمية أخرى غير وحدة التدقيق.");
            }

            if (evVersion.AuditId.HasValue && evVersion.AuditId.Value != auditId)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.InvalidFindingRelationship,
                    "إصدار الدليل المحدد ينتمي لعملية تدقيق أخرى ولا يمكن ربطه بهذا التدقيق.");
            }

            if (!string.Equals(evVersion.LifecycleStatus, "Active", StringComparison.OrdinalIgnoreCase) ||
                evVersion.SupersededByVersionId.HasValue)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.QualityReviewIncomplete,
                    "لا يمكن ربط إصدار دليل غير نشط أو مستبدل/مؤرشف (Superseded/Revoked).");
            }

            var existingActiveLink = await _db.AuditChecklistEvidenceLinks
                .FirstOrDefaultAsync(l =>
                    l.AuditId == auditId &&
                    l.RequiredEvidenceItemId == requiredEvidenceItemId &&
                    l.EvidenceVersionId == evVersion.Id &&
                    l.IsActive);

            if (existingActiveLink == null)
            {
                _db.AuditChecklistEvidenceLinks.Add(new AuditChecklistEvidenceLink
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    RequiredEvidenceItemId = requiredEvidenceItemId,
                    EvidenceDocumentId = evVersion.EvidenceDocumentId,
                    EvidenceVersionId = evVersion.Id,
                    ObservationNote = string.IsNullOrWhiteSpace(request.ObservationNote) ? null : request.ObservationNote.Trim(),
                    IsActive = true,
                    LinkedByUserId = callerUserId,
                    LinkedAtUtc = DateTime.UtcNow
                });
            }
            else if (!string.IsNullOrWhiteSpace(request.ObservationNote))
            {
                existingActiveLink.ObservationNote = request.ObservationNote.Trim();
            }

            var slotObs = await _db.AuditChecklistEvidenceSlotObservations
                .FirstOrDefaultAsync(o => o.AuditId == auditId && o.RequiredEvidenceItemId == requiredEvidenceItemId);
            if (slotObs == null)
            {
                _db.AuditChecklistEvidenceSlotObservations.Add(new AuditChecklistEvidenceSlotObservation
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    RequiredEvidenceItemId = requiredEvidenceItemId,
                    SlotCondition = "Submitted",
                    ObservationNote = string.IsNullOrWhiteSpace(request.ObservationNote) ? null : request.ObservationNote.Trim(),
                    UpdatedByUserId = callerUserId,
                    UpdatedAtUtc = DateTime.UtcNow
                });
            }
            else if (slotObs.SlotCondition == "NotSubmitted" || slotObs.SlotCondition == "Missing")
            {
                slotObs.SlotCondition = "Submitted";
                slotObs.UpdatedByUserId = callerUserId;
                slotObs.UpdatedAtUtc = DateTime.UtcNow;
            }

            await _db.SaveChangesAsync();

            var workspace = await GetAuditChecklistWorkspaceAsync(auditId);
            return workspace.Domains.SelectMany(d => d.RequiredEvidenceSlots).First(s => s.RequiredEvidenceItemId == requiredEvidenceItemId);
        }

        public async Task DeactivateEvidenceLinkAsync(Guid auditId, Guid linkId, Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            var audit = await EnsureEditablePilotAuditAsync(auditId);

            var link = await _db.AuditChecklistEvidenceLinks
                .Include(l => l.RequiredEvidenceItem)
                    .ThenInclude(e => e.Domain)
                .FirstOrDefaultAsync(l => l.Id == linkId && l.AuditId == auditId);

            if (link == null)
            {
                throw new KeyNotFoundException($"رابط الدليل '{linkId}' غير موجود ضمن هذا التدقيق.");
            }

            var item = link.RequiredEvidenceItem ?? await _db.InstitutionalRequiredEvidenceItems
                .Include(e => e.Domain)
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == link.RequiredEvidenceItemId);
            if (item == null || item.Domain == null)
            {
                throw new TransitionValidationException(
                    "CHECKLIST_CHILD_MISSING",
                    $"عنصر الدليل المطلوب '{link.RequiredEvidenceItemId}' أو مجاله غير موجود.");
            }

            if (audit.InstitutionalChecklistId.HasValue && item.Domain.ChecklistId != audit.InstitutionalChecklistId.Value)
            {
                throw new TransitionValidationException(
                    "CHECKLIST_CROSS_VERSION_ARTIFACT",
                    $"رابط الدليل '{linkId}' لا ينتمي إلى إصدار القائمة المرتبط بهذا التدقيق.");
            }

            var boundChecklist = await ResolveRequiredAuditBoundChecklistAsync(audit);
            if (item.Domain.ChecklistId != boundChecklist.Id)
            {
                throw new TransitionValidationException(
                    "CHECKLIST_CROSS_VERSION_ARTIFACT",
                    $"رابط الدليل '{linkId}' لا ينتمي إلى إصدار القائمة المرتبط بهذا التدقيق.");
            }

            link.IsActive = false;
            await _db.SaveChangesAsync();
        }

        public async Task<AuditChecklistLinkedFindingDto> CreateFindingForQuestionAsync(
            Guid auditId,
            Guid questionId,
            CreateChecklistQuestionFindingRequest request,
            Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            var audit = await EnsureEditablePilotAuditAsync(auditId);
            var boundChecklist = await ResolveRequiredAuditBoundChecklistAsync(audit);

            var cleanType = (request.FindingType ?? string.Empty).Trim();
            if (!AllowedFindingTypes.Contains(cleanType))
            {
                throw new ArgumentException($"نوع الملاحظة '{cleanType}' غير مدعوم.");
            }

            if (string.IsNullOrWhiteSpace(request.Description) || request.Description.Trim().Length < 10)
            {
                throw new ArgumentException("وصف الملاحظة يجب أن يكون 10 أحرف على الأقل.");
            }

            var question = await _db.InstitutionalChecklistQuestions
                .Include(q => q.Domain)
                .FirstOrDefaultAsync(q => q.Id == questionId);

            if (question == null)
            {
                throw new KeyNotFoundException($"سؤال قائمة التدقيق '{questionId}' غير موجود.");
            }
            if (question.Domain == null)
            {
                throw new TransitionValidationException(
                    "CHECKLIST_CHILD_MISSING",
                    $"المجال المرتبط بسؤال التدقيق '{questionId}' غير موجود.");
            }
            if (question.Domain.ChecklistId != boundChecklist.Id)
            {
                throw new TransitionValidationException(
                    "CHECKLIST_CROSS_VERSION_ARTIFACT",
                    $"سؤال قائمة التدقيق '{questionId}' لا ينتمي إلى إصدار القائمة المرتبط بهذا التدقيق.");
            }

            EnsureQuestionApplicableToAuditUnit(question, ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.ResolveCatalogueProfileCode(audit.OrganizationalUnit) ?? audit.OrganizationalUnit!.Code);

            Guid? verifiedIsoReqId = null;
            if (request.OptionalIsoRequirementId.HasValue && request.OptionalIsoRequirementId.Value != Guid.Empty)
            {
                throw new ArgumentException(
                    "الملاحظة المنشأة من قائمة التحقق المؤسسية ترتبط حصراً بسؤال قائمة التحقق (ChecklistQuestionId) ولا يُسمح بإسنادها إلى متطلب أيزو في سجل الملاحظة نفسه منعاً للالتباس.");
            }

            var finding = new AuditFinding
            {
                Id = Guid.NewGuid(),
                AuditId = auditId,
                IsoRequirementId = verifiedIsoReqId,
                ChecklistQuestionId = question.Id,
                FindingType = cleanType,
                Description = request.Description.Trim(),
                Status = "Open",
                LoggedByUserId = callerUserId,
                LoggedAtUtc = DateTime.UtcNow,
                ResponseDueDate = DateTime.SpecifyKind((request.ResponseDueDate ?? DateTime.UtcNow.AddDays(30)).Date, DateTimeKind.Utc),
                CorrectiveActionResponse = string.IsNullOrWhiteSpace(request.CorrectiveActionResponse)
                    ? null
                    : request.CorrectiveActionResponse.Trim()
            };

            _db.AuditFindings.Add(finding);
            _db.AuditChecklistFindingLinks.Add(new AuditChecklistFindingLink
            {
                Id = Guid.NewGuid(),
                AuditId = auditId,
                QuestionId = question.Id,
                AuditFindingId = finding.Id,
                LinkedByUserId = callerUserId,
                LinkedAtUtc = DateTime.UtcNow
            });

            await _db.SaveChangesAsync();

            return new AuditChecklistLinkedFindingDto
            {
                FindingId = finding.Id,
                FindingType = finding.FindingType,
                Description = finding.Description,
                FindingStatus = finding.Status,
                CapActionState = "NotAssigned",
                LoggedAtUtc = finding.LoggedAtUtc
            };
        }

        public async Task<AuditChecklistLinkedFindingDto> LinkExistingFindingToQuestionAsync(
            Guid auditId,
            Guid questionId,
            LinkExistingFindingToChecklistQuestionRequest request,
            Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            var audit = await EnsureEditablePilotAuditAsync(auditId);
            var boundChecklist = await ResolveRequiredAuditBoundChecklistAsync(audit);

            var question = await _db.InstitutionalChecklistQuestions
                .Include(q => q.Domain)
                .FirstOrDefaultAsync(q => q.Id == questionId);
            if (question == null)
            {
                throw new KeyNotFoundException($"سؤال قائمة التدقيق '{questionId}' غير موجود.");
            }
            if (question.Domain == null)
            {
                throw new TransitionValidationException(
                    "CHECKLIST_CHILD_MISSING",
                    $"المجال المرتبط بسؤال التدقيق '{questionId}' غير موجود.");
            }
            if (question.Domain.ChecklistId != boundChecklist.Id)
            {
                throw new TransitionValidationException(
                    "CHECKLIST_CROSS_VERSION_ARTIFACT",
                    $"سؤال قائمة التدقيق '{questionId}' لا ينتمي إلى إصدار القائمة المرتبط بهذا التدقيق.");
            }
            EnsureQuestionApplicableToAuditUnit(question, ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.ResolveCatalogueProfileCode(audit.OrganizationalUnit) ?? audit.OrganizationalUnit!.Code);

            var finding = await _db.AuditFindings
                .Include(f => f.ActionProjection)
                .FirstOrDefaultAsync(f => f.Id == request.FindingId && f.AuditId == auditId);

            if (finding == null)
            {
                throw new KeyNotFoundException($"الملاحظة '{request.FindingId}' غير موجودة ضمن هذا التدقيق.");
            }

            if (!finding.IsoRequirementId.HasValue && !finding.ChecklistQuestionId.HasValue)
            {
                finding.ChecklistQuestionId = question.Id;
            }

            var existingLink = await _db.AuditChecklistFindingLinks
                .FirstOrDefaultAsync(l => l.AuditId == auditId && l.QuestionId == questionId && l.AuditFindingId == finding.Id);
            if (existingLink == null)
            {
                _db.AuditChecklistFindingLinks.Add(new AuditChecklistFindingLink
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    QuestionId = questionId,
                    AuditFindingId = finding.Id,
                    Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                    LinkedByUserId = callerUserId,
                    LinkedAtUtc = DateTime.UtcNow
                });
            }

            await _db.SaveChangesAsync();

            return new AuditChecklistLinkedFindingDto
            {
                FindingId = finding.Id,
                FindingType = finding.FindingType,
                Description = finding.Description,
                FindingStatus = finding.Status,
                CapActionState = finding.ActionProjection?.CurrentActionState ?? "NotAssigned",
                LoggedAtUtc = finding.LoggedAtUtc
            };
        }

        public async Task<AuditAuthorizationGateDto> UpdateAuthorizationGateAsync(
            Guid auditId,
            UpdateAuditAuthorizationGateRequest request,
            Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            var audit = await EnsureEditablePilotAuditAsync(auditId);

            var cleanStatus = (request.AuthorizationStatus ?? string.Empty).Trim();
            if (!ValidAuthorizationStatuses.Contains(cleanStatus))
            {
                throw new ArgumentException($"حالة تفويض التدقيق '{cleanStatus}' غير صالحة.");
            }

            var activeCycle = await AuditAuthorizationGatePolicy.ResolveValidatedActiveAcademicCycleAsync(_db, _authSettings);
            var unitCode = ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.ResolveCatalogueProfileCode(audit.OrganizationalUnit)
                ?? throw new AuditScopeException($"الوحدة التنظيمية للتدقيق ('{audit.OrganizationalUnit?.Code ?? "UNKNOWN"}') غير مشمولة في النطاق التشغيلي المعتمد.");
            var outcome = AuditAuthorizationGatePolicy.EvaluateAndValidateGateUpdate(request, unitCode, activeCycle);

            var gate = await _db.AuditAuthorizationGates.FirstOrDefaultAsync(g => g.AuditId == auditId);
            if (gate != null &&
                string.Equals(gate.AuthorizationStatus, AuditAuthorizationGatePolicy.StatusDiagnostic, StringComparison.Ordinal) &&
                !string.Equals(outcome.AuthorizationStatus, AuditAuthorizationGatePolicy.StatusDiagnostic, StringComparison.Ordinal))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    "لا يمكن تحويل مسار الفحص التشخيصي التمهيدي (DiagnosticPreAuditOnly) بصمت إلى تدقيق رسمي مفوّض؛ يجب إنشاء عملية تدقيق رسمية جديدة بمرجع برنامج معتمد.");
            }

            var now = DateTime.UtcNow;
            var prevStatus = gate?.AuthorizationStatus;
            var prevProvenance = gate?.ProvenanceStatus;
            bool isAuthorizing = string.Equals(outcome.AuthorizationStatus, AuditAuthorizationGatePolicy.StatusAuthorized, StringComparison.Ordinal);

            if (gate == null)
            {
                gate = new AuditAuthorizationGate
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    AuthorizationStatus = outcome.AuthorizationStatus,
                    ProvenanceStatus = outcome.ProvenanceStatus,
                    ProgrammeReferenceCode = outcome.ProgrammeReferenceCode,
                    CycleLabel = outcome.CycleLabel,
                    ApplicableUnitCode = outcome.ApplicableUnitCode,
                    IssuingAuthority = outcome.IssuingAuthority,
                    DocumentTitle = outcome.DocumentTitle,
                    IssueDate = outcome.IssueDate,
                    SourceDocumentId = outcome.SourceDocumentId,
                    SourceDocumentSha256 = outcome.SourceDocumentSha256,
                    Notes = outcome.Notes,
                    HistoricalReferenceCode = AuditAuthorizationGatePolicy.HistoricalReferenceCode,
                    AuthorizedByUserId = isAuthorizing ? callerUserId : null,
                    AuthorizedAtUtc = isAuthorizing ? now : null,
                    AttestedByUserId = isAuthorizing ? callerUserId : null,
                    AttestedAtUtc = isAuthorizing ? now : null,
                    AttestationStatement = outcome.AttestationStatement,
                    RevisionNumber = 1,
                    UpdatedAtUtc = now
                };
                _db.AuditAuthorizationGates.Add(gate);
            }
            else
            {
                if (string.Equals(gate.AuthorizationStatus, AuditAuthorizationGatePolicy.StatusAuthorized, StringComparison.Ordinal) &&
                    !string.Equals(gate.ProgrammeReferenceCode, outcome.ProgrammeReferenceCode, StringComparison.Ordinal) &&
                    string.IsNullOrWhiteSpace(request.ChangeReason))
                {
                    throw new ArgumentException("تعديل مرجع التفويض بعد التفعيل يتطلب إدخال سبب التغيير (ChangeReason).");
                }

                gate.AuthorizationStatus = outcome.AuthorizationStatus;
                gate.ProvenanceStatus = outcome.ProvenanceStatus;
                gate.ProgrammeReferenceCode = outcome.ProgrammeReferenceCode;
                gate.CycleLabel = outcome.CycleLabel;
                gate.ApplicableUnitCode = outcome.ApplicableUnitCode;
                gate.IssuingAuthority = outcome.IssuingAuthority;
                gate.DocumentTitle = outcome.DocumentTitle;
                gate.IssueDate = outcome.IssueDate;
                gate.SourceDocumentId = outcome.SourceDocumentId;
                gate.SourceDocumentSha256 = outcome.SourceDocumentSha256;
                gate.Notes = outcome.Notes;
                gate.AuthorizedByUserId = isAuthorizing ? callerUserId : null;
                gate.AuthorizedAtUtc = isAuthorizing ? now : null;
                gate.AttestedByUserId = isAuthorizing ? callerUserId : null;
                gate.AttestedAtUtc = isAuthorizing ? now : null;
                gate.AttestationStatement = outcome.AttestationStatement;
                gate.RevisionNumber += 1;
                gate.UpdatedAtUtc = now;
            }

            _db.AuditAuthorizationGateEvents.Add(new AuditAuthorizationGateEvent
            {
                Id = Guid.NewGuid(),
                AuditAuthorizationGateId = gate.Id,
                AuditId = auditId,
                RevisionNumber = gate.RevisionNumber,
                PreviousAuthorizationStatus = prevStatus,
                NewAuthorizationStatus = gate.AuthorizationStatus,
                PreviousProvenanceStatus = prevProvenance,
                NewProvenanceStatus = gate.ProvenanceStatus,
                ProgrammeReferenceCode = gate.ProgrammeReferenceCode,
                CycleLabel = gate.CycleLabel,
                ApplicableUnitCode = gate.ApplicableUnitCode,
                IssuingAuthority = gate.IssuingAuthority,
                DocumentTitle = gate.DocumentTitle,
                IssueDate = gate.IssueDate,
                SourceDocumentId = gate.SourceDocumentId,
                SourceDocumentSha256 = gate.SourceDocumentSha256,
                AttestationStatement = gate.AttestationStatement,
                ChangeReason = string.IsNullOrWhiteSpace(request.ChangeReason) ? outcome.Notes : request.ChangeReason.Trim(),
                ActorUserId = callerUserId,
                RecordedAtUtc = now
            });

            await _db.SaveChangesAsync();
            return await BuildAuthorizationGateDtoAsync(auditId);
        }

        public async Task<List<AuditAuthorizationGateEventDto>> GetAuthorizationGateHistoryAsync(Guid auditId)
        {
            var exists = await _db.Audits.AsNoTracking().AnyAsync(a => a.Id == auditId);
            if (!exists)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            var events = await _db.AuditAuthorizationGateEvents
                .Include(e => e.ActorUser)
                .AsNoTracking()
                .Where(e => e.AuditId == auditId)
                .OrderByDescending(e => e.RevisionNumber)
                .ThenByDescending(e => e.RecordedAtUtc)
                .ToListAsync();

            return events.Select(e => new AuditAuthorizationGateEventDto
            {
                Id = e.Id,
                RevisionNumber = e.RevisionNumber,
                PreviousAuthorizationStatus = e.PreviousAuthorizationStatus,
                NewAuthorizationStatus = e.NewAuthorizationStatus,
                PreviousProvenanceStatus = e.PreviousProvenanceStatus,
                NewProvenanceStatus = e.NewProvenanceStatus,
                ProgrammeReferenceCode = e.ProgrammeReferenceCode,
                CycleLabel = e.CycleLabel,
                ApplicableUnitCode = e.ApplicableUnitCode,
                IssuingAuthority = e.IssuingAuthority,
                DocumentTitle = e.DocumentTitle,
                IssueDate = e.IssueDate,
                SourceDocumentId = e.SourceDocumentId,
                SourceDocumentSha256 = e.SourceDocumentSha256,
                AttestationStatement = e.AttestationStatement,
                ChangeReason = e.ChangeReason,
                ActorUserId = e.ActorUserId,
                ActorNameAr = e.ActorUser?.FullNameAr,
                RecordedAtUtc = e.RecordedAtUtc
            }).ToList();
        }

        public async Task<List<ReportRecommendationItemDto>> GetReportRecommendationsAsync(Guid auditId)
        {
            var audit = await LoadAuditWithUnitAsync(auditId);

            var hasAnyLinkedRecommendation = await _db.OfficialAuditReportRecommendations
                .AsNoTracking()
                .AnyAsync(r => r.AuditId == auditId && r.ChecklistQuestionId.HasValue);

            if (hasAnyLinkedRecommendation)
            {
                await ResolveRequiredAuditBoundChecklistAsync(audit);
            }

            var rows = await _db.OfficialAuditReportRecommendations
                .Include(r => r.ChecklistQuestion)
                .AsNoTracking()
                .Where(r => r.AuditId == auditId && r.IsActive)
                .OrderBy(r => r.CreatedAtUtc)
                .ToListAsync();

            return rows.Select((r, idx) => new ReportRecommendationItemDto
            {
                Index = idx + 1,
                RecommendationId = r.Id,
                ChecklistQuestionCode = r.ChecklistQuestion?.QuestionCode,
                RecommendationAr = r.RecommendationAr,
                RecommendationEn = string.IsNullOrWhiteSpace(r.RecommendationEn) ? r.RecommendationAr : r.RecommendationEn,
                ActionTypeAr = r.ActionTypeAr,
                ActionTypeEn = r.ActionTypeEn,
                ResponsibleAr = r.ResponsibleAr,
                ResponsibleEn = r.ResponsibleEn,
                Timeline = r.Timeline,
                Provenance = r.Provenance
            }).ToList();
        }

        public async Task<ReportRecommendationItemDto> AddReportRecommendationAsync(
            Guid auditId,
            CreateOfficialReportRecommendationRequest request,
            Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            var audit = await EnsureEditablePilotAuditAsync(auditId);

            if (string.IsNullOrWhiteSpace(request.RecommendationAr) || request.RecommendationAr.Trim().Length < 5)
            {
                throw new ArgumentException("نص التوصية يجب ألا يقل عن 5 أحرف.");
            }

            InstitutionalChecklistQuestion? linkedQ = null;
            if (request.ChecklistQuestionId.HasValue && request.ChecklistQuestionId.Value != Guid.Empty)
            {
                var boundChecklist = await ResolveRequiredAuditBoundChecklistAsync(audit);
                linkedQ = await _db.InstitutionalChecklistQuestions
                    .Include(q => q.Domain)
                    .FirstOrDefaultAsync(q => q.Id == request.ChecklistQuestionId.Value);
                if (linkedQ == null)
                {
                    throw new KeyNotFoundException($"سؤال قائمة التدقيق '{request.ChecklistQuestionId}' غير موجود.");
                }
                if (linkedQ.Domain == null)
                {
                    throw new TransitionValidationException(
                        "CHECKLIST_CHILD_MISSING",
                        $"المجال المرتبط بسؤال التدقيق '{request.ChecklistQuestionId}' غير موجود.");
                }
                if (linkedQ.Domain.ChecklistId != boundChecklist.Id)
                {
                    throw new TransitionValidationException(
                        "CHECKLIST_CROSS_VERSION_ARTIFACT",
                        $"سؤال قائمة التدقيق '{request.ChecklistQuestionId}' لا ينتمي إلى إصدار القائمة المرتبط بهذا التدقيق.");
                }
                EnsureQuestionApplicableToAuditUnit(linkedQ, ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.ResolveCatalogueProfileCode(audit.OrganizationalUnit) ?? audit.OrganizationalUnit!.Code);
            }

            var entity = new OfficialAuditReportRecommendation
            {
                Id = Guid.NewGuid(),
                AuditId = auditId,
                ChecklistQuestionId = linkedQ?.Id,
                RecommendationAr = request.RecommendationAr.Trim(),
                RecommendationEn = string.IsNullOrWhiteSpace(request.RecommendationEn) ? null : request.RecommendationEn.Trim(),
                ActionTypeAr = string.IsNullOrWhiteSpace(request.ActionTypeAr) ? "تحسينية / وقائية" : request.ActionTypeAr.Trim(),
                ActionTypeEn = string.IsNullOrWhiteSpace(request.ActionTypeEn) ? "Preventive / Improvement" : request.ActionTypeEn.Trim(),
                ResponsibleAr = string.IsNullOrWhiteSpace(request.ResponsibleAr) ? "الجهة المعنية / المركز الصحي" : request.ResponsibleAr.Trim(),
                ResponsibleEn = string.IsNullOrWhiteSpace(request.ResponsibleEn) ? "Health Center / Audited Unit" : request.ResponsibleEn.Trim(),
                Timeline = string.IsNullOrWhiteSpace(request.Timeline) ? "90 يوم" : request.Timeline.Trim(),
                Provenance = linkedQ != null ? "ChecklistLinked" : "ManualStandalone",
                IsActive = true,
                CreatedByUserId = callerUserId,
                CreatedAtUtc = DateTime.UtcNow
            };

            _db.OfficialAuditReportRecommendations.Add(entity);
            await _db.SaveChangesAsync();

            var all = await GetReportRecommendationsAsync(auditId);
            return all.First(r => r.RecommendationId == entity.Id);
        }

        public async Task DeactivateReportRecommendationAsync(Guid auditId, Guid recommendationId, Guid callerUserId)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);
            await EnsureEditablePilotAuditAsync(auditId);

            var entity = await _db.OfficialAuditReportRecommendations
                .FirstOrDefaultAsync(r => r.Id == recommendationId && r.AuditId == auditId && r.IsActive);

            if (entity == null)
            {
                throw new KeyNotFoundException($"التوصية '{recommendationId}' غير موجودة أو ملغاة مسبقاً.");
            }

            entity.IsActive = false;
            await _db.SaveChangesAsync();
        }

        public async Task<ReportChecklistAppendixDto?> BuildReportAppendixAsync(Guid auditId)
        {
            var audit = await LoadAuditWithUnitAsync(auditId);
            var resolution = await EvaluateAuditChecklistResolutionAsync(audit);
            if (resolution.Outcome == AuditChecklistResolutionOutcome.NO_CATALOGUE_APPLICABLE)
            {
                return null;
            }

            var ws = await GetAuditChecklistWorkspaceAsync(auditId);
            var items = new List<ReportChecklistAppendixItemDto>(ws.TotalQuestions);

            foreach (var d in ws.Domains)
            {
                var slotByCode = d.RequiredEvidenceSlots.ToDictionary(s => s.EvidenceCode, s => s);
                foreach (var q in d.Questions)
                {
                    var evParts = new List<string>();
                    foreach (var code in q.RequiredEvidenceCodes)
                    {
                        if (slotByCode.TryGetValue(code, out var slot))
                        {
                            if (slot.LinkedEvidence.Count > 0)
                            {
                                var files = string.Join(", ", slot.LinkedEvidence.Select(le => $"{le.DocumentCode} v{le.VersionNumber} [{le.FileSecurityScanStatus}]"));
                                evParts.Add($"{code}: {files}");
                            }
                            else
                            {
                                evParts.Add($"{code}: {slot.SlotCondition}");
                            }
                        }
                    }

                    var findingsText = q.LinkedFindings.Count == 0
                        ? "-"
                        : string.Join("; ", q.LinkedFindings.Select(f => $"{f.FindingType} ({f.FindingStatus}/{f.CapActionState ?? "NotAssigned"})"));

                    items.Add(new ReportChecklistAppendixItemDto
                    {
                        SequenceGlobal = q.SequenceGlobal,
                        DomainCode = d.DomainCode,
                        DomainScope = d.DomainScope,
                        DomainTitleAr = d.TitleAr,
                        DomainTitleEn = d.TitleEn,
                        QuestionCode = q.QuestionCode,
                        QuestionTextAr = q.QuestionTextAr,
                        QuestionTextEn = q.QuestionTextEn,
                        AssessmentStatus = q.AssessmentStatus,
                        AuditorObservation = q.AuditorObservation,
                        EvidenceSummary = evParts.Count > 0 ? string.Join(" | ", evParts) : "-",
                        FindingsSummary = findingsText
                    });
                }
            }

            var completenessAr = ws.NotAssessedCount > 0
                ? $"تنويه اكتمال: تبقى {ws.NotAssessedCount} من أصل {ws.TotalQuestions} سؤالاً بحالة (NotAssessed) لم تُقيّم بعد ولا تُحتسب كمطابقة تلقائياً."
                : $"مكتمل: تم تقييم جميع الأسئلة ({ws.TotalQuestions}/{ws.TotalQuestions}) — مطابق: {ws.CompliantCount} | غير مطابق: {ws.NonCompliantCount}.";

            var completenessEn = ws.NotAssessedCount > 0
                ? $"Completeness notice: {ws.NotAssessedCount} of {ws.TotalQuestions} questions remain NotAssessed and are NEVER counted as compliant."
                : $"Complete: All {ws.TotalQuestions}/{ws.TotalQuestions} questions assessed — Compliant: {ws.CompliantCount} | Non-Compliant: {ws.NonCompliantCount}.";

            return new ReportChecklistAppendixDto
            {
                ChecklistId = ws.ChecklistId,
                ChecklistCode = ws.ChecklistCode,
                ChecklistVersion = ws.ChecklistVersion,
                TitleAr = ws.ChecklistTitleAr,
                TitleEn = ws.ChecklistTitleEn,
                TotalDomains = ws.TotalDomains,
                SharedDomainsCount = ws.SharedDomainsCount,
                UnitSpecificDomainsCount = ws.UnitSpecificDomainsCount,
                TotalQuestions = ws.TotalQuestions,
                AssessedCount = ws.AssessedCount,
                CompliantCount = ws.CompliantCount,
                NonCompliantCount = ws.NonCompliantCount,
                NotAssessedCount = ws.NotAssessedCount,
                TotalRequiredEvidenceItems = ws.TotalRequiredEvidenceItems,
                CoveredRequiredEvidenceItems = ws.CoveredRequiredEvidenceItems,
                AuthorizationGateStatus = ws.AuthorizationGate.AuthorizationStatus,
                AuthorizationProgrammeRef = ws.AuthorizationGate.ProgrammeReferenceCode,
                HistoricalReferenceCode = ws.AuthorizationGate.HistoricalReferenceCode,
                AuthorizationCycleLabel = ws.AuthorizationGate.CycleLabel,
                AuthorizationUnitCode = ws.AuthorizationGate.ApplicableUnitCode,
                AuthorizationProvenanceStatus = ws.AuthorizationGate.ProvenanceStatus,
                AuthorizationIssuingAuthority = ws.AuthorizationGate.IssuingAuthority,
                AuthorizationDocumentTitle = ws.AuthorizationGate.DocumentTitle,
                AuthorizationIssueDate = ws.AuthorizationGate.IssueDate,
                AuthorizationSourceDocumentId = ws.AuthorizationGate.SourceDocumentId,
                AuthorizationSourceDocumentSha256 = ws.AuthorizationGate.SourceDocumentSha256,
                AuthorizationAttestedAtUtc = ws.AuthorizationGate.AttestedAtUtc,
                VerificationDisclosureAr = ws.AuthorizationGate.VerificationDisclosureAr,
                VerificationDisclosureEn = ws.AuthorizationGate.VerificationDisclosureEn,
                CompletenessNoticeAr = completenessAr,
                CompletenessNoticeEn = completenessEn,
                Items = items.OrderBy(i => i.SequenceGlobal).ToList()
            };
        }

        // ---------------------------------------------------------------------
        // Private Helpers
        // ---------------------------------------------------------------------

        public async Task<AuditChecklistResolutionResult> EvaluateAuditChecklistResolutionAsync(Guid auditId)
        {
            var audit = await LoadAuditWithUnitAsync(auditId);
            return await EvaluateAuditChecklistResolutionAsync(audit);
        }

        private async Task<InstitutionalChecklist> ResolveRequiredAuditBoundChecklistAsync(Audit audit)
        {
            var resolution = await EvaluateAuditChecklistResolutionAsync(audit);
            if (resolution.Checklist == null)
            {
                throw new TransitionValidationException(
                    resolution.ErrorCode ?? "NO_CATALOGUE_APPLICABLE",
                    resolution.Reason ?? "تعذر تحديد قائمة التدقيق المرتبطة بهذا التدقيق.");
            }

            return resolution.Checklist;
        }

        private async Task<AuditChecklistResolutionResult> EvaluateAuditChecklistResolutionAsync(Audit audit)
        {
            var checklistsById = (await _db.InstitutionalChecklists.AsNoTracking().ToListAsync())
                .ToDictionary(c => c.Id);
            var domainsById = (await _db.InstitutionalAuditDomains.AsNoTracking().ToListAsync())
                .ToDictionary(d => d.Id);
            var questionsById = (await _db.InstitutionalChecklistQuestions.AsNoTracking().ToListAsync())
                .ToDictionary(q => q.Id);
            var evItemsById = (await _db.InstitutionalRequiredEvidenceItems.AsNoTracking().ToListAsync())
                .ToDictionary(e => e.Id);

            var assessments = await _db.AuditChecklistAssessments
                .AsNoTracking()
                .Where(a => a.AuditId == audit.Id)
                .ToListAsync();
            var slotObservations = await _db.AuditChecklistEvidenceSlotObservations
                .AsNoTracking()
                .Where(o => o.AuditId == audit.Id)
                .ToListAsync();
            var evLinks = await _db.AuditChecklistEvidenceLinks
                .AsNoTracking()
                .Where(l => l.AuditId == audit.Id)
                .ToListAsync();
            var findingLinks = await _db.AuditChecklistFindingLinks
                .AsNoTracking()
                .Where(fl => fl.AuditId == audit.Id)
                .ToListAsync();
            var auditFindings = await _db.AuditFindings
                .AsNoTracking()
                .Where(f => f.AuditId == audit.Id)
                .ToListAsync();
            var recommendations = await _db.OfficialAuditReportRecommendations
                .AsNoTracking()
                .Where(r => r.AuditId == audit.Id)
                .ToListAsync();
            var finalizedReports = await _db.OfficialAuditReports
                .AsNoTracking()
                .Where(r => r.AuditId == audit.Id && r.ReportStatus == "Finalized")
                .ToListAsync();

            var discoveredChecklistIds = new HashSet<Guid>();

            if (audit.InstitutionalChecklistId.HasValue)
            {
                if (!checklistsById.ContainsKey(audit.InstitutionalChecklistId.Value))
                {
                    return new AuditChecklistResolutionResult(
                        AuditChecklistResolutionOutcome.MISSING_CHILD,
                        null,
                        "CHECKLIST_CHILD_MISSING",
                        $"قائمة التدقيق المرتبطة '{audit.InstitutionalChecklistId.Value}' غير موجودة في قاعدة البيانات.");
                }
                discoveredChecklistIds.Add(audit.InstitutionalChecklistId.Value);
            }

            foreach (var ass in assessments)
            {
                if (!checklistsById.TryGetValue(ass.ChecklistId, out var assChk))
                {
                    return new AuditChecklistResolutionResult(
                        AuditChecklistResolutionOutcome.MISSING_CHILD,
                        null,
                        "CHECKLIST_CHILD_MISSING",
                        $"قائمة التدقيق '{ass.ChecklistId}' المشار إليها في التقييم '{ass.Id}' غير موجودة.");
                }
                if (!questionsById.TryGetValue(ass.QuestionId, out var q) ||
                    !domainsById.TryGetValue(q.DomainId, out var qDom) ||
                    !checklistsById.ContainsKey(qDom.ChecklistId))
                {
                    return new AuditChecklistResolutionResult(
                        AuditChecklistResolutionOutcome.MISSING_CHILD,
                        null,
                        "CHECKLIST_CHILD_MISSING",
                        $"سؤال قائمة التدقيق '{ass.QuestionId}' أو مجاله المشار إليه في التقييم '{ass.Id}' غير موجود.");
                }
                if (!string.Equals(ass.ChecklistVersion, assChk.Version, StringComparison.Ordinal))
                {
                    return new AuditChecklistResolutionResult(
                        AuditChecklistResolutionOutcome.CONFLICTING_REFERENCES,
                        null,
                        "CHECKLIST_VERSION_MISMATCH",
                        $"إصدار القائمة في التقييم '{ass.Id}' ('{ass.ChecklistVersion}') لا يطابق إصدار القائمة الفعلي ('{assChk.Version}').");
                }

                discoveredChecklistIds.Add(ass.ChecklistId);
                discoveredChecklistIds.Add(qDom.ChecklistId);
            }

            foreach (var obs in slotObservations)
            {
                if (!evItemsById.TryGetValue(obs.RequiredEvidenceItemId, out var item) ||
                    !domainsById.TryGetValue(item.DomainId, out var dom) ||
                    !checklistsById.ContainsKey(dom.ChecklistId))
                {
                    return new AuditChecklistResolutionResult(
                        AuditChecklistResolutionOutcome.MISSING_CHILD,
                        null,
                        "CHECKLIST_CHILD_MISSING",
                        $"عنصر الدليل المطلوب '{obs.RequiredEvidenceItemId}' أو مجاله المشار إليه في الملاحظة '{obs.Id}' غير موجود.");
                }
                discoveredChecklistIds.Add(dom.ChecklistId);
            }

            foreach (var link in evLinks)
            {
                if (!evItemsById.TryGetValue(link.RequiredEvidenceItemId, out var item) ||
                    !domainsById.TryGetValue(item.DomainId, out var dom) ||
                    !checklistsById.ContainsKey(dom.ChecklistId))
                {
                    return new AuditChecklistResolutionResult(
                        AuditChecklistResolutionOutcome.MISSING_CHILD,
                        null,
                        "CHECKLIST_CHILD_MISSING",
                        $"عنصر الدليل المطلوب '{link.RequiredEvidenceItemId}' أو مجاله المشار إليه في رابط الدليل '{link.Id}' غير موجود.");
                }
                discoveredChecklistIds.Add(dom.ChecklistId);
            }

            foreach (var fl in findingLinks)
            {
                if (!questionsById.TryGetValue(fl.QuestionId, out var q) ||
                    !domainsById.TryGetValue(q.DomainId, out var dom) ||
                    !checklistsById.ContainsKey(dom.ChecklistId))
                {
                    return new AuditChecklistResolutionResult(
                        AuditChecklistResolutionOutcome.MISSING_CHILD,
                        null,
                        "CHECKLIST_CHILD_MISSING",
                        $"سؤال قائمة التدقيق '{fl.QuestionId}' أو مجاله المشار إليه في رابط الملاحظة '{fl.Id}' غير موجود.");
                }
                discoveredChecklistIds.Add(dom.ChecklistId);
            }

            foreach (var f in auditFindings)
            {
                if (!f.ChecklistQuestionId.HasValue) continue;
                if (!questionsById.TryGetValue(f.ChecklistQuestionId.Value, out var q) ||
                    !domainsById.TryGetValue(q.DomainId, out var dom) ||
                    !checklistsById.ContainsKey(dom.ChecklistId))
                {
                    return new AuditChecklistResolutionResult(
                        AuditChecklistResolutionOutcome.MISSING_CHILD,
                        null,
                        "CHECKLIST_CHILD_MISSING",
                        $"سؤال قائمة التدقيق '{f.ChecklistQuestionId.Value}' المشار إليه في الملاحظة '{f.Id}' غير موجود.");
                }
                discoveredChecklistIds.Add(dom.ChecklistId);
            }

            var recommendationChecklistIds = new HashSet<Guid>();
            foreach (var rec in recommendations)
            {
                if (!rec.ChecklistQuestionId.HasValue) continue;
                if (!questionsById.TryGetValue(rec.ChecklistQuestionId.Value, out var q) ||
                    !domainsById.TryGetValue(q.DomainId, out var dom) ||
                    !checklistsById.ContainsKey(dom.ChecklistId))
                {
                    return new AuditChecklistResolutionResult(
                        AuditChecklistResolutionOutcome.MISSING_CHILD,
                        null,
                        "CHECKLIST_CHILD_MISSING",
                        $"سؤال قائمة التدقيق '{rec.ChecklistQuestionId.Value}' المشار إليه في التوصية '{rec.Id}' غير موجود.");
                }
                recommendationChecklistIds.Add(dom.ChecklistId);
            }

            foreach (var rpt in finalizedReports)
            {
                if (rpt.ChecklistId.HasValue)
                {
                    if (!checklistsById.TryGetValue(rpt.ChecklistId.Value, out var rptChk))
                    {
                        return new AuditChecklistResolutionResult(
                            AuditChecklistResolutionOutcome.MISSING_CHILD,
                            null,
                            "CHECKLIST_CHILD_MISSING",
                            $"قائمة التدقيق '{rpt.ChecklistId.Value}' المشار إليها في التقرير الرسمي المعتمد '{rpt.Id}' غير موجودة.");
                    }
                    if (!string.IsNullOrWhiteSpace(rpt.ChecklistVersion) &&
                        !string.Equals(rpt.ChecklistVersion, rptChk.Version, StringComparison.Ordinal))
                    {
                        return new AuditChecklistResolutionResult(
                            AuditChecklistResolutionOutcome.CONFLICTING_REFERENCES,
                            null,
                            "CHECKLIST_VERSION_MISMATCH",
                            $"إصدار القائمة في التقرير المعتمد '{rpt.Id}' ('{rpt.ChecklistVersion}') لا يطابق إصدار القائمة الفعلي ('{rptChk.Version}').");
                    }
                    discoveredChecklistIds.Add(rpt.ChecklistId.Value);
                }

                if (!string.IsNullOrWhiteSpace(rpt.SnapshotPayloadJson))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(rpt.SnapshotPayloadJson);
                        if (TryGetJsonPropertyIgnoreCase(doc.RootElement, "checklistAppendix", out var appEl) &&
                            appEl.ValueKind == JsonValueKind.Object)
                        {
                            if (!TryGetJsonPropertyIgnoreCase(appEl, "checklistId", out var chkIdEl) ||
                                chkIdEl.ValueKind != JsonValueKind.String ||
                                !Guid.TryParse(chkIdEl.GetString(), out var appChkId) ||
                                !checklistsById.TryGetValue(appChkId, out var appChk))
                            {
                                return new AuditChecklistResolutionResult(
                                    AuditChecklistResolutionOutcome.MISSING_CHILD,
                                    null,
                                    "CHECKLIST_CHILD_MISSING",
                                    $"قائمة التدقيق المشار إليها في ملحق التقرير المعتمد '{rpt.Id}' غير موجودة أو غير صالحة.");
                            }

                            if (TryGetJsonPropertyIgnoreCase(appEl, "checklistVersion", out var appVerEl) &&
                                appVerEl.ValueKind == JsonValueKind.String)
                            {
                                var appVer = appVerEl.GetString();
                                if (!string.IsNullOrWhiteSpace(appVer) &&
                                    !string.Equals(appVer, appChk.Version, StringComparison.Ordinal))
                                {
                                    return new AuditChecklistResolutionResult(
                                        AuditChecklistResolutionOutcome.CONFLICTING_REFERENCES,
                                        null,
                                        "CHECKLIST_VERSION_MISMATCH",
                                        $"إصدار القائمة في ملحق التقرير المعتمد '{rpt.Id}' ('{appVer}') لا يطابق إصدار القائمة الفعلي ('{appChk.Version}').");
                                }
                            }

                            discoveredChecklistIds.Add(appChkId);
                        }
                    }
                    catch (JsonException)
                    {
                        // Snapshot JSON syntax integrity is checked by AuditReportService / JsonIntegrityValidator.
                    }
                }
            }

            if (discoveredChecklistIds.Count > 1)
            {
                return new AuditChecklistResolutionResult(
                    AuditChecklistResolutionOutcome.CONFLICTING_REFERENCES,
                    null,
                    "CHECKLIST_BINDING_CONFLICT",
                    "تعارض في مراجع قائمة التدقيق المؤسسية المرتبطة بعملية التدقيق.");
            }

            if (discoveredChecklistIds.Count == 1)
            {
                var resolved = checklistsById[discoveredChecklistIds.Single()];
                if (recommendationChecklistIds.Any(id => id != resolved.Id))
                {
                    return new AuditChecklistResolutionResult(
                        AuditChecklistResolutionOutcome.CONFLICTING_REFERENCES,
                        null,
                        "CHECKLIST_BINDING_CONFLICT",
                        "تعارض في مراجع قائمة التدقيق المؤسسية بين التوصيات والمرجع المعتمد لعملية التدقيق.");
                }
                var outcome = audit.InstitutionalChecklistId.HasValue
                    ? AuditChecklistResolutionOutcome.ALREADY_BOUND
                    : AuditChecklistResolutionOutcome.RESOLVABLE_FROM_ARTIFACTS;
                return new AuditChecklistResolutionResult(outcome, resolved, null, null);
            }

            if (finalizedReports.Count > 0)
            {
                return new AuditChecklistResolutionResult(
                    AuditChecklistResolutionOutcome.MANUAL_REVIEW_REQUIRED,
                    null,
                    "FINALIZED_REPORT_CHECKLIST_UNBOUND",
                    "يوجد تقرير رسمي معتمد لعملية التدقيق دون مرجع قائمة تدقيق موثق؛ يُمنع الاستنتاج التاريخي التلقائي ويتطلب مراجعة يدوية.");
            }

            if (checklistsById.Count == 0)
            {
                return new AuditChecklistResolutionResult(
                    AuditChecklistResolutionOutcome.NO_CATALOGUE_APPLICABLE,
                    null,
                    "NO_CATALOGUE_APPLICABLE",
                    "لا توجد قائمة تدقيق مؤسسية معتمدة في قاعدة البيانات.");
            }

            if (checklistsById.Count == 1)
            {
                var sole = checklistsById.Values.Single();
                if (string.Equals(sole.ChecklistCode, "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK", StringComparison.Ordinal) &&
                    string.Equals(sole.Version, "1.0", StringComparison.Ordinal))
                {
                    if (recommendationChecklistIds.Any(id => id != sole.Id))
                    {
                        return new AuditChecklistResolutionResult(
                            AuditChecklistResolutionOutcome.CONFLICTING_REFERENCES,
                            null,
                            "CHECKLIST_BINDING_CONFLICT",
                            "تعارض في مراجع قائمة التدقيق المؤسسية بين التوصيات وقائمة التدقيق الوحيدة المعتمدة.");
                    }
                    return new AuditChecklistResolutionResult(
                        AuditChecklistResolutionOutcome.RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE,
                        sole,
                        null,
                        null);
                }
            }

            return new AuditChecklistResolutionResult(
                AuditChecklistResolutionOutcome.MANUAL_REVIEW_REQUIRED,
                null,
                "LEGACY_AUDIT_UNBOUND_IN_MULTI_CATALOGUE_STORE",
                "عملية التدقيق التاريخية غير مرتبطة بقائمة تدقيق محددة ولا تحتوي على سجلات مرجعية في متجر متعدد الإصدارات.");
        }

        private static bool TryGetJsonPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
        {
            if (obj.ValueKind == JsonValueKind.Object)
            {
                if (obj.TryGetProperty(name, out value))
                {
                    return true;
                }
                foreach (var prop in obj.EnumerateObject())
                {
                    if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        value = prop.Value;
                        return true;
                    }
                }
            }
            value = default;
            return false;
        }

        private async Task<InstitutionalChecklist> LoadActiveChecklistHeaderAsync()
        {
            var checklist = await _db.InstitutionalChecklists
                .AsNoTracking()
                .Where(c => c.IsActive)
                .OrderByDescending(c => c.PublishedAtUtc)
                .FirstOrDefaultAsync();

            if (checklist == null)
            {
                throw new InvalidOperationException("لا توجد قائمة تدقيق مؤسسية معتمدة ونشطة في قاعدة البيانات (تأكد من تطبيق ترحيل DEV-07).");
            }

            return checklist;
        }

        private async Task<List<InstitutionalAuditDomain>> LoadApplicableDomainsAsync(Guid checklistId, string unitCode)
        {
            return await _db.InstitutionalAuditDomains
                .Include(d => d.Questions)
                .Include(d => d.RequiredEvidenceItems)
                .AsNoTracking()
                .Where(d => d.ChecklistId == checklistId &&
                    (d.DomainScope == "Shared" ||
                     (d.DomainScope == "UnitSpecific" && d.ApplicableUnitCode == unitCode)))
                .OrderBy(d => d.SequenceOrder)
                .ToListAsync();
        }

        private async Task<List<InstitutionalHistoricalRecordDto>> LoadHistoricalRecordsAsync(string unitCode)
        {
            var rows = await _db.InstitutionalHistoricalRecords
                .AsNoTracking()
                .Where(h => h.UnitCode == unitCode)
                .OrderBy(h => h.RecordCode)
                .ToListAsync();

            return rows.Select(h => new InstitutionalHistoricalRecordDto
            {
                Id = h.Id,
                RecordCode = h.RecordCode,
                UnitCode = h.UnitCode,
                DocumentTitleAr = h.DocumentTitleAr,
                DocumentTitleEn = h.DocumentTitleEn,
                RecordDate = h.RecordDate,
                FormCode = h.FormCode,
                Classification = h.Classification,
                SignoffGapSummaryAr = h.SignoffGapSummaryAr,
                SignoffGapSummaryEn = h.SignoffGapSummaryEn,
                HandwrittenNotesSummaryAr = h.HandwrittenNotesSummaryAr,
                LinkedDomainCodes = h.LinkedDomainCodes,
                EvidenceWeight = h.EvidenceWeight,
                SourceArchivePath = h.SourceArchivePath
            }).ToList();
        }

        private async Task<Audit> LoadAuditWithUnitAsync(Guid auditId)
        {
            var audit = await _db.Audits
                .Include(a => a.OrganizationalUnit)
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == auditId);

            if (audit == null)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            return audit;
        }

        private async Task<Audit> EnsureEditablePilotAuditAsync(Guid auditId)
        {
            var audit = await _db.Audits
                .Include(a => a.OrganizationalUnit)
                .FirstOrDefaultAsync(a => a.Id == auditId);

            if (audit == null)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            if (!ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(audit.OrganizationalUnit))
            {
                throw new AuditScopeException($"الوحدة التنظيمية للتدقيق ('{audit.OrganizationalUnit?.Code ?? "UNKNOWN"}') غير مشمولة في النطاق التشغيلي المعتمد.");
            }

            if (string.Equals(audit.CurrentStatus, "Closed", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionValidationException(
                    "AUDIT_CLOSED_CHECKLIST_IMMUTABLE",
                    "لا يمكن تعديل قائمة التدقيق أو الملاحظات أو بوابة التفويض أو التوصيات بعد الإغلاق النهائي للتدقيق.");
            }

            var hasFinalizedReport = await _db.OfficialAuditReports
                .AsNoTracking()
                .AnyAsync(r => r.AuditId == auditId && r.ReportStatus == "Finalized");
            if (hasFinalizedReport)
            {
                throw new TransitionValidationException(
                    "POST_FINALIZATION_CHECKLIST_IMMUTABLE",
                    "لا يمكن تعديل قائمة التدقيق أو الأدلة أو الملاحظات أو بوابة التفويض أو التوصيات بعد اعتماد التقرير الرسمي النهائي.");
            }

            return audit;
        }

        private static void EnsureQuestionApplicableToAuditUnit(InstitutionalChecklistQuestion question, string unitCode)
            => EnsureDomainApplicableToUnit(question.Domain, ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.ResolveCatalogueProfileCode(unitCode) ?? unitCode);

        private static void EnsureDomainApplicableToUnit(InstitutionalAuditDomain domain, string unitCode)
        {
            if (string.Equals(domain.DomainScope, "Shared", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (!string.Equals(domain.ApplicableUnitCode, unitCode, StringComparison.OrdinalIgnoreCase))
            {
                throw new AuditScopeException($"المجال '{domain.DomainCode}' مخصص للوحدة '{domain.ApplicableUnitCode}' ولا ينطبق على '{unitCode}'.");
            }
        }

        private async Task<AuditAuthorizationGateDto> BuildAuthorizationGateDtoAsync(Guid auditId)
        {
            string activeCycleDisplay;
            try
            {
                activeCycleDisplay = await AuditAuthorizationGatePolicy.ResolveValidatedActiveAcademicCycleAsync(_db, _authSettings);
            }
            catch
            {
                activeCycleDisplay = _authSettings?.ActiveAcademicCycle ?? "UNCONFIGURED";
            }

            var gate = await _db.AuditAuthorizationGates
                .Include(g => g.AuthorizedByUser)
                .Include(g => g.AttestedByUser)
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.AuditId == auditId);

            if (gate == null)
            {
                return new AuditAuthorizationGateDto
                {
                    AuditId = auditId,
                    AuthorizationStatus = AuditAuthorizationGatePolicy.StatusPending,
                    ProvenanceStatus = AuditAuthorizationGatePolicy.ProvenanceUnverified,
                    ProgrammeReferenceCode = null,
                    CycleLabel = null,
                    ApplicableUnitCode = null,
                    Notes = "الخطة التاريخية TOP-0365 تخص دورة 2025/2026 فقط؛ بانتظار إدخال مرجع برنامج التدقيق السنوي الحالي مع الوثيقة الداعمة وإقرار مدير الجودة، أو تحديد التدقيق كفحص تشخيصي تمهيدي.",
                    HistoricalReferenceCode = AuditAuthorizationGatePolicy.HistoricalReferenceCode,
                    ActiveAcademicCycle = activeCycleDisplay,
                    ExternalVerificationSupported = false,
                    VerificationDisclosureAr = AuditAuthorizationGatePolicy.ExternalVerificationDisclosureAr,
                    VerificationDisclosureEn = AuditAuthorizationGatePolicy.ExternalVerificationDisclosureEn,
                    RevisionNumber = 0,
                    UpdatedAtUtc = DateTime.UtcNow
                };
            }

            return new AuditAuthorizationGateDto
            {
                AuditId = gate.AuditId,
                AuthorizationStatus = gate.AuthorizationStatus,
                ProgrammeReferenceCode = gate.ProgrammeReferenceCode,
                CycleLabel = gate.CycleLabel,
                Notes = gate.Notes,
                HistoricalReferenceCode = gate.HistoricalReferenceCode,
                AuthorizedByUserId = gate.AuthorizedByUserId,
                AuthorizedByNameAr = gate.AuthorizedByUser?.FullNameAr,
                AuthorizedAtUtc = gate.AuthorizedAtUtc,
                IssuingAuthority = gate.IssuingAuthority,
                DocumentTitle = gate.DocumentTitle,
                IssueDate = gate.IssueDate,
                ApplicableUnitCode = gate.ApplicableUnitCode,
                SourceDocumentId = gate.SourceDocumentId,
                SourceDocumentSha256 = gate.SourceDocumentSha256,
                ProvenanceStatus = gate.ProvenanceStatus,
                AttestedByUserId = gate.AttestedByUserId,
                AttestedByNameAr = gate.AttestedByUser?.FullNameAr,
                AttestedAtUtc = gate.AttestedAtUtc,
                AttestationStatement = gate.AttestationStatement,
                RevisionNumber = gate.RevisionNumber,
                ActiveAcademicCycle = activeCycleDisplay,
                ExternalVerificationSupported = false,
                VerificationDisclosureAr = AuditAuthorizationGatePolicy.ExternalVerificationDisclosureAr,
                VerificationDisclosureEn = AuditAuthorizationGatePolicy.ExternalVerificationDisclosureEn,
                UpdatedAtUtc = gate.UpdatedAtUtc
            };
        }

        private static Dictionary<Guid, List<AuditChecklistLinkedFindingDto>> BuildFindingsByQuestionLookup(
            List<AuditFinding> auditFindings,
            List<AuditChecklistFindingLink> findingLinks,
            Dictionary<Guid, AuditFinding> findingById)
        {
            var result = new Dictionary<Guid, List<AuditChecklistLinkedFindingDto>>();

            void AddPair(Guid qId, AuditFinding f)
            {
                if (!result.TryGetValue(qId, out var list))
                {
                    list = new List<AuditChecklistLinkedFindingDto>();
                    result[qId] = list;
                }
                if (list.Any(x => x.FindingId == f.Id)) return;

                list.Add(new AuditChecklistLinkedFindingDto
                {
                    FindingId = f.Id,
                    FindingType = f.FindingType,
                    Description = f.Description,
                    FindingStatus = f.Status,
                    CapActionState = f.ActionProjection?.CurrentActionState ?? "NotAssigned",
                    LoggedAtUtc = f.LoggedAtUtc
                });
            }

            foreach (var link in findingLinks)
            {
                if (findingById.TryGetValue(link.AuditFindingId, out var f))
                {
                    AddPair(link.QuestionId, f);
                }
            }

            foreach (var f in auditFindings)
            {
                if (f.ChecklistQuestionId.HasValue)
                {
                    AddPair(f.ChecklistQuestionId.Value, f);
                }
            }

            return result;
        }
    }
}
