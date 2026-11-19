using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ZU.IsoSystem.Api.Models.DTOs
{
    public class CreateAuditRequest : IValidatableObject
    {
        [Required(ErrorMessage = "يجب تحديد الوحدة التنظيمية المراد تدقيقها")]
        public Guid OrganizationalUnitId { get; set; }

        [Required(ErrorMessage = "يجب تحديد المعيار المرجعي للتدقيق")]
        public Guid IsoStandardId { get; set; }

        public Guid? AuditCycleId { get; set; }

        [Required(ErrorMessage = "تاريخ بدء فترة التدقيق إلزامي")]
        public DateTime StartDate { get; set; }

        [Required(ErrorMessage = "تاريخ نهاية فترة التدقيق إلزامي")]
        public DateTime EndDate { get; set; }

        public Guid? LeadAuditorUserId { get; set; }

        [MaxLength(100)]
        public string? IdempotencyKey { get; set; }

        public string? ScopeDescription { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (EndDate.Date < StartDate.Date)
            {
                yield return new ValidationResult("تاريخ نهاية التدقيق لا يمكن أن يسبق تاريخ البدء", new[] { nameof(EndDate) });
            }
        }
    }

    public class AuditItemDto
    {
        public Guid Id { get; set; }
        public Guid? AuditCycleId { get; set; }
        public string? AuditCycleCode { get; set; }
        public Guid OrganizationalUnitId { get; set; }
        public string OrganizationalUnitCode { get; set; } = string.Empty;
        public string OrganizationalUnitNameAr { get; set; } = string.Empty;
        public string OrganizationalUnitNameEn { get; set; } = string.Empty;
        public string UnitType { get; set; } = string.Empty;
        public Guid IsoStandardId { get; set; }
        public string StandardCode { get; set; } = string.Empty;
        public string StandardTitleAr { get; set; } = string.Empty;
        public string CurrentStatus { get; set; } = "Draft";
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public Guid? LeadAuditorUserId { get; set; }
        public string? LeadAuditorNameAr { get; set; }
        public string? LeadAuditorEmail { get; set; }
        public string? ClosureSummary { get; set; }
        public string? FinalComplianceRating { get; set; }
        public DateTime? ClosedAtUtc { get; set; }
        public DateTime CreatedAtUtc { get; set; }
    }

    public class AuditDetailDto : AuditItemDto
    {
        public List<AuditTransitionHistoryDto> Transitions { get; set; } = new();
        public bool IsScopeRatified { get; set; }
        public DateTime? ScopeRatifiedAtUtc { get; set; }
        public string? ScopeSnapshotSha256 { get; set; }
        public bool IsOfficialReportFinalized { get; set; }
        public string? OfficialReportNumber { get; set; }
    }

    public class AuditTransitionHistoryDto
    {
        public Guid Id { get; set; }
        public string FromStatus { get; set; } = string.Empty;
        public string ToStatus { get; set; } = string.Empty;
        public string TriggeredByNameAr { get; set; } = string.Empty;
        public DateTime TransitionedAtUtc { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string IdempotencyKey { get; set; } = string.Empty;
    }

    public class AuditFilterDto
    {
        public string? Status { get; set; }
        public Guid? UnitId { get; set; }
        public Guid? StandardId { get; set; }

        // Server-Enforced Internal Fields (Protected against Client Binding)
        [BindNever]
        public bool EnforceOwnershipScope { get; internal set; }

        [BindNever]
        public Guid? AuthorizedLeadAuditorUserId { get; internal set; }

        [BindNever]
        public Guid? AuthorizedUnitId { get; internal set; }
    }

    public class AuditCycleDto
    {
        public Guid Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string NameAr { get; set; } = string.Empty;
        public string NameEn { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public bool IsActive { get; set; }
    }

    public class TransitionAuditRequest : IValidatableObject
    {
        [Required(ErrorMessage = "يجب تحديد حالة التدقيق المستهدفة")]
        [MaxLength(50, ErrorMessage = "حالة التدقيق المستهدفة يجب ألا تتجاوز 50 حرف")]
        public string ToStatus { get; set; } = string.Empty;

        [MaxLength(500, ErrorMessage = "سبب الانتقال يجب ألا يتجاوز 500 حرف")]
        public string? Reason { get; set; }

        [MaxLength(100, ErrorMessage = "مفتاح الأصالة يجب ألا يتجاوز 100 حرف")]
        public string? IdempotencyKey { get; set; }

        [MaxLength(2000, ErrorMessage = "ملخص الإغلاق يجب ألا يتجاوز 2000 حرف")]
        public string? ClosureSummary { get; set; }

        [MaxLength(50, ErrorMessage = "تصنيف الامتثال النهائي يجب ألا يتجاوز 50 حرف")]
        public string? FinalComplianceRating { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (string.IsNullOrWhiteSpace(ToStatus))
            {
                yield return new ValidationResult("حالة التدقيق المستهدفة لا يمكن أن تكون فارغة", new[] { nameof(ToStatus) });
            }
        }
    }

    public class TransitionResult
    {
        public AuditDetailDto Audit { get; set; } = null!;
        public bool IsReplay { get; set; }
    }

    public static class AuditTransitionErrorCodes
    {
        public const string LeadAuditorRequired = "LEAD_AUDITOR_REQUIRED";
        public const string InvalidAuditScheduleDates = "INVALID_AUDIT_SCHEDULE_DATES";
        public const string UnsupportedTargetStatus = "UNSUPPORTED_TARGET_STATUS";
        public const string InvalidIdempotencyKey = "INVALID_IDEMPOTENCY_KEY";
        public const string IdempotencyKeyPayloadMismatch = "IDEMPOTENCY_KEY_PAYLOAD_MISMATCH";
        public const string IdempotencyKeyReusedAcrossEntities = "IDEMPOTENCY_KEY_REUSED_ACROSS_ENTITIES";
        public const string InvalidTransitionSequence = "INVALID_TRANSITION_SEQUENCE";
        public const string AuditAlreadyClosed = "AUDIT_ALREADY_CLOSED";
        public const string AuditNotFound = "AUDIT_NOT_FOUND";
        public const string ForbiddenTransitionRole = "FORBIDDEN_TRANSITION_ROLE";
        public const string ScopeViolation = "AUDIT_SCOPE_VIOLATION";

        // Domain Guards for T-02 through T-10
        public const string TransitionDisabledUnresolvedGovernance = "TRANSITION_DISABLED_UNRESOLVED_GOVERNANCE";
        public const string TransitionBlockedPendingModule = "TRANSITION_BLOCKED_PENDING_MODULE";
        public const string TransitionDisabledSemanticAmbiguity = "TRANSITION_DISABLED_SEMANTIC_AMBIGUITY";
        public const string TransitionBlockedPendingInstitutionalDecision = "TRANSITION_BLOCKED_PENDING_INSTITUTIONAL_DECISION";

        // T-04 Scope, Catalog, Evidence & Finding Validation Error Codes
        public const string CatalogNotRatified = "T04_CATALOG_NOT_RATIFIED";
        public const string CatalogEmptyOrMissing = "T04_CATALOG_EMPTY_OR_MISSING";
        public const string CatalogFingerprintMismatch = "T04_CATALOG_FINGERPRINT_MISMATCH";
        public const string NullOrInvalidRequirementIdentifier = "T04_NULL_OR_INVALID_REQUIREMENT_IDENTIFIER";
        public const string DuplicateScopeClassification = "T04_DUPLICATE_SCOPE_CLASSIFICATION";
        public const string MissingRequirementClassification = "T04_MISSING_REQUIREMENT_CLASSIFICATION";
        public const string UnexpectedRequirementClassification = "T04_UNEXPECTED_REQUIREMENT_CLASSIFICATION";
        public const string UnknownOrEmptyApplicability = "T04_UNKNOWN_OR_EMPTY_APPLICABILITY";
        public const string RequirementNotClassified = "T04_REQUIREMENT_NOT_CLASSIFIED";
        public const string MissingNonApplicabilityJustification = "T04_MISSING_NON_APPLICABILITY_JUSTIFICATION";
        public const string ApplicableRequirementUncovered = "T04_APPLICABLE_REQUIREMENT_UNCOVERED";
        public const string ZeroApplicabilityMissingExemption = "T04_ZERO_APPLICABILITY_MISSING_EXEMPTION";
        public const string InvalidFindingRelationship = "T04_INVALID_FINDING_RELATIONSHIP";

        // DEV-04 Scope Management, Snapshot Freeze & Finding Governance Error Codes
        public const string ScopeAlreadyRatifiedOrLocked = "AUDIT_SCOPE_LOCKED_AFTER_RATIFICATION";
        public const string AuditNotEditable = "AUDIT_CLOSED_READ_ONLY";
        public const string ScopeExemptionInvalid = "AUDIT_SCOPE_EXEMPTION_INVALID";
        public const string QualityReviewIncomplete = "QUALITY_REVIEW_PREREQUISITES_INCOMPLETE";
        public const string AuditAuthorizationRequired = "AUDIT_AUTHORIZATION_REQUIRED";
    }

    public class TransitionValidationException : Exception
    {
        public string ErrorCode { get; }
        public TransitionValidationException(string errorCode, string message) : base(message)
        {
            ErrorCode = errorCode;
        }
    }

    public class AuditScopeException : Exception
    {
        public string ErrorCode { get; } = AuditTransitionErrorCodes.ScopeViolation;
        public AuditScopeException(string message) : base(message) { }
    }

    public class TransitionDisabledException : Exception
    {
        public string ErrorCode { get; }
        public TransitionDisabledException(string errorCode, string message) : base(message)
        {
            ErrorCode = errorCode;
        }
    }

    public class TransitionIdempotencyException : Exception
    {
        public string ErrorCode { get; }
        public TransitionIdempotencyException(string errorCode, string message) : base(message)
        {
            ErrorCode = errorCode;
        }
    }

    public class AuditNotFoundException : Exception
    {
        public AuditNotFoundException(string message) : base(message) { }
    }

    // =========================================================================
    // Scope B: ISO Standard Catalog & Audit Scope Management DTOs
    // =========================================================================

    public class IsoStandardCatalogDto
    {
        public Guid StandardId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string TitleAr { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public int VersionYear { get; set; }
        public string CatalogSha256Fingerprint { get; set; } = string.Empty;
        public int ClausesCount { get; set; }
        public int RequirementsCount { get; set; }
        public CatalogRatificationDto? Ratification { get; set; }
        public List<IsoClauseCatalogDto> Clauses { get; set; } = new();
    }

    public class IsoClauseCatalogDto
    {
        public Guid ClauseId { get; set; }
        public string ClauseNumber { get; set; } = string.Empty;
        public string TitleAr { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public Guid? ParentClauseId { get; set; }
        public List<IsoRequirementCatalogDto> Requirements { get; set; } = new();
    }

    public class IsoRequirementCatalogDto
    {
        public Guid RequirementId { get; set; }
        public Guid ClauseId { get; set; }
        public string ClauseNumber { get; set; } = string.Empty;
        public string RequirementCode { get; set; } = string.Empty;
        public string DescriptionAr { get; set; } = string.Empty;
        public string DescriptionEn { get; set; } = string.Empty;
        public bool IsMandatory { get; set; }
        public string? DefaultEvidenceGuidance { get; set; }
    }

    public class CatalogRatificationDto
    {
        public Guid Id { get; set; }
        public string RatificationStatus { get; set; } = "PendingRatification";
        public string RatificationDecreeRef { get; set; } = string.Empty;
        public string CatalogSha256Fingerprint { get; set; } = string.Empty;
        public bool MatchesCurrentCatalog { get; set; }
        public Guid RatifiedByUserId { get; set; }
        public string RatifiedByNameAr { get; set; } = string.Empty;
        public DateTime RatifiedAtUtc { get; set; }
    }

    public class RatifyStandardCatalogRequest
    {
        [Required(ErrorMessage = "مرجع قرار اعتماد الكتالوج المعياري إلزامي")]
        [MaxLength(200)]
        public string RatificationDecreeRef { get; set; } = string.Empty;
    }

    public class AuditScopeDto
    {
        public Guid AuditId { get; set; }
        public Guid IsoStandardId { get; set; }
        public string StandardCode { get; set; } = string.Empty;
        public string CurrentStatus { get; set; } = string.Empty;
        public bool IsScopeLocked { get; set; }
        public bool IsScopeRatified { get; set; }
        public bool IsComplete { get; set; }
        public int TotalRequirementsCount { get; set; }
        public int ClassifiedCount { get; set; }
        public int ApplicableCount { get; set; }
        public int NotApplicableCount { get; set; }
        public int UnclassifiedCount { get; set; }
        public List<string> MissingRequirementCodes { get; set; } = new();
        public CatalogRatificationDto? CatalogRatification { get; set; }
        public AuditScopeExemptionDto? Exemption { get; set; }
        public AuditScopeSnapshotDto? Snapshot { get; set; }
        public List<AuditScopeClassificationItemDto> Classifications { get; set; } = new();
    }

    public class AuditScopeClassificationItemDto
    {
        public Guid? ClassificationId { get; set; }
        public Guid IsoRequirementId { get; set; }
        public string ClauseNumber { get; set; } = string.Empty;
        public string ClauseTitleAr { get; set; } = string.Empty;
        public string RequirementCode { get; set; } = string.Empty;
        public string DescriptionAr { get; set; } = string.Empty;
        public string DescriptionEn { get; set; } = string.Empty;
        public bool IsMandatory { get; set; }
        public string ApplicabilityStatus { get; set; } = "NotClassified";
        public string? NonApplicabilityJustification { get; set; }
        public Guid? ClassifiedByUserId { get; set; }
        public string? ClassifiedByNameAr { get; set; }
        public DateTime? ClassifiedAtUtc { get; set; }
    }

    public class UpsertAuditScopeRequest
    {
        [Required(ErrorMessage = "قائمة تصنيفات النطاق إلزامية")]
        public List<ScopeClassificationEntryRequest> Classifications { get; set; } = new();
    }

    public class ScopeClassificationEntryRequest
    {
        [Required]
        public Guid IsoRequirementId { get; set; }

        [Required(ErrorMessage = "حالة الانطباق إلزامية (Applicable أو NotApplicable)")]
        [MaxLength(50)]
        public string ApplicabilityStatus { get; set; } = string.Empty;

        [MaxLength(1500)]
        public string? NonApplicabilityJustification { get; set; }
    }

    public class AuthorizeScopeExemptionRequest
    {
        [Required(ErrorMessage = "مرجع قرار الاستثناء إلزامي")]
        [MaxLength(200)]
        public string DecreeReference { get; set; } = string.Empty;

        [Required(ErrorMessage = "مبرر استثناء النطاق إلزامي")]
        [MinLength(10, ErrorMessage = "مبرر استثناء النطاق يجب أن يكون واضحاً ومفصلاً (10 أحرف على الأقل)")]
        public string Justification { get; set; } = string.Empty;
    }

    public class AuditScopeExemptionDto
    {
        public Guid Id { get; set; }
        public Guid AuditId { get; set; }
        public string DecreeReference { get; set; } = string.Empty;
        public string Justification { get; set; } = string.Empty;
        public Guid AuthorizedByUserId { get; set; }
        public string AuthorizedByNameAr { get; set; } = string.Empty;
        public DateTime AuthorizedAtUtc { get; set; }
    }

    public class RatifyAuditScopeRequest
    {
        [MaxLength(1000)]
        public string? RatificationNotes { get; set; }
    }

    public class AuditScopeSnapshotDto
    {
        public Guid Id { get; set; }
        public Guid AuditId { get; set; }
        public string CatalogSha256Fingerprint { get; set; } = string.Empty;
        public string ScopeSnapshotSha256 { get; set; } = string.Empty;
        public int TotalRequirementsCount { get; set; }
        public int ApplicableCount { get; set; }
        public int NotApplicableCount { get; set; }
        public string? RatificationNotes { get; set; }
        public Guid RatifiedByUserId { get; set; }
        public string RatifiedByNameAr { get; set; } = string.Empty;
        public DateTime RatifiedAtUtc { get; set; }
        public string SnapshotPayloadJson { get; set; } = "[]";
    }

    public class LogAuditFindingRequest : IValidatableObject
    {
        public Guid? IsoRequirementId { get; set; }

        public Guid? ChecklistQuestionId { get; set; }

        [Required(ErrorMessage = "نوع الملاحظة إلزامي")]
        [MaxLength(50)]
        public string FindingType { get; set; } = string.Empty; // MajorNonConformance | MinorNonConformance | NonConformance | Observation | OpportunityForImprovement

        [Required(ErrorMessage = "وصف الملاحظة إلزامي")]
        [MinLength(10, ErrorMessage = "وصف الملاحظة يجب ألا يقل عن 10 أحرف")]
        public string Description { get; set; } = string.Empty;

        public DateTime? ResponseDueDate { get; set; }

        [MaxLength(2000)]
        public string? CorrectiveActionResponse { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if ((!IsoRequirementId.HasValue || IsoRequirementId.Value == Guid.Empty) &&
                (!ChecklistQuestionId.HasValue || ChecklistQuestionId.Value == Guid.Empty))
            {
                yield return new ValidationResult(
                    "يجب ربط الملاحظة بمتطلب معياري (IsoRequirementId) أو بسؤال قائمة تدقيق رسمي (ChecklistQuestionId).",
                    new[] { nameof(IsoRequirementId), nameof(ChecklistQuestionId) });
            }
        }
    }

    public class AssignLeadAuditorRequest
    {
        [Required(ErrorMessage = "معرف المدقق الرئيس إلزامي")]
        public Guid LeadAuditorUserId { get; set; }

        [MaxLength(500)]
        public string? Reason { get; set; }
    }

    public class AuditFindingItemDto
    {
        public Guid Id { get; set; }
        public Guid AuditId { get; set; }
        public Guid? IsoRequirementId { get; set; }
        public Guid? ChecklistQuestionId { get; set; }
        public string? ChecklistQuestionCode { get; set; }
        public string RequirementCode { get; set; } = string.Empty;
        public string ClauseNumber { get; set; } = string.Empty;
        public string FindingType { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public Guid LoggedByUserId { get; set; }
        public string LoggedByNameAr { get; set; } = string.Empty;
        public DateTime LoggedAtUtc { get; set; }
        public DateTime ResponseDueDate { get; set; }
        public string? CorrectiveActionResponse { get; set; }
    }
}
