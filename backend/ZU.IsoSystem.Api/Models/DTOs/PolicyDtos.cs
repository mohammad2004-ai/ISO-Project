using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ZU.IsoSystem.Api.Models.DTOs
{
    public class PolicyDto
    {
        public Guid Id { get; set; }
        public string PolicyCode { get; set; } = string.Empty;
        public string TitleAr { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public string Category { get; set; } = "QualityPolicy"; // QualityPolicy | Procedure | HealthCenterProtocol | Guideline | Form
        public string UnitCode { get; set; } = "HEALTH_CENTER";
        public string? IsoClauseReference { get; set; }
        public string Version { get; set; } = "1.0";
        public int VersionNumber { get; set; } = 1;
        public Guid? CurrentVersionId { get; set; }
        public string Status { get; set; } = "Draft"; // Draft | Active | UnderReview | Archived
        public DateTime? EffectiveDate { get; set; }
        public DateTime? ReviewDueDate { get; set; }
        public string OwnerNameAr { get; set; } = string.Empty;
        public string OwnerNameEn { get; set; } = string.Empty;
        public string SummaryAr { get; set; } = string.Empty;
        public string SummaryEn { get; set; } = string.Empty;
        public string? DocumentReference { get; set; }
        public string? OriginalFileName { get; set; }
        public string? MimeType { get; set; }
        public long? FileSizeBytes { get; set; }
        public string? Sha256Hash { get; set; }
        public int VersionsCount { get; set; }
        public int LinkedRequirementsCount { get; set; }
        public int LinkedAuditsCount { get; set; }
        public DateTime? ArchivedAtUtc { get; set; }
        public string? ArchiveReason { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    public class PolicyDetailDto : PolicyDto
    {
        public List<PolicyVersionDto> Versions { get; set; } = new();
        public List<PolicyRequirementLinkDto> LinkedRequirements { get; set; } = new();
        public List<PolicyAuditLinkDto> LinkedAudits { get; set; } = new();
    }

    public class PolicyVersionDto
    {
        public Guid Id { get; set; }
        public Guid QualityPolicyId { get; set; }
        public int VersionNumber { get; set; }
        public string VersionLabel { get; set; } = "1.0";
        public string TitleAr { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public string SummaryAr { get; set; } = string.Empty;
        public string SummaryEn { get; set; } = string.Empty;
        public string? IsoClauseReference { get; set; }
        public string LifecycleStatus { get; set; } = "Draft";
        public Guid? SupersededByVersionId { get; set; }
        public DateTime? SupersededAtUtc { get; set; }
        public DateTime? EffectiveDate { get; set; }
        public DateTime? ReviewDueDate { get; set; }
        public string? DocumentReference { get; set; }
        public string? OriginalFileName { get; set; }
        public string? MimeType { get; set; }
        public long? FileSizeBytes { get; set; }
        public string? Sha256Hash { get; set; }
        public string? ChangeNotes { get; set; }
        public Guid CreatedByUserId { get; set; }
        public string CreatedByNameAr { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
    }

    public class PolicyRequirementLinkDto
    {
        public Guid LinkId { get; set; }
        public Guid IsoRequirementId { get; set; }
        public string ClauseNumber { get; set; } = string.Empty;
        public string RequirementCode { get; set; } = string.Empty;
        public string DescriptionAr { get; set; } = string.Empty;
        public string? Notes { get; set; }
        public bool IsActive { get; set; }
        public DateTime LinkedAtUtc { get; set; }
    }

    public class PolicyAuditLinkDto
    {
        public Guid LinkId { get; set; }
        public Guid AuditId { get; set; }
        public Guid? PinnedVersionId { get; set; }
        public string? PinnedVersionLabel { get; set; }
        public string AuditStatus { get; set; } = string.Empty;
        public string? Notes { get; set; }
        public bool IsActive { get; set; }
        public DateTime LinkedAtUtc { get; set; }
    }

    public class SavePolicyRequest
    {
        [Required(ErrorMessage = "رمز السياسة مطلوب")]
        [MaxLength(60)]
        public string PolicyCode { get; set; } = string.Empty;

        [Required(ErrorMessage = "عنوان السياسة بالعربية مطلوب")]
        [MaxLength(255)]
        public string TitleAr { get; set; } = string.Empty;

        [MaxLength(255)]
        public string TitleEn { get; set; } = string.Empty;

        [Required]
        [MaxLength(60)]
        public string Category { get; set; } = "QualityPolicy";

        [Required]
        [MaxLength(50)]
        public string UnitCode { get; set; } = "HEALTH_CENTER";

        [MaxLength(100)]
        public string? IsoClauseReference { get; set; }

        [Required]
        [MaxLength(30)]
        public string Version { get; set; } = "1.0";

        [Required]
        [MaxLength(40)]
        public string Status { get; set; } = "Draft";

        public DateTime? EffectiveDate { get; set; }
        public DateTime? ReviewDueDate { get; set; }

        [MaxLength(200)]
        public string OwnerNameAr { get; set; } = string.Empty;

        [MaxLength(200)]
        public string OwnerNameEn { get; set; } = string.Empty;

        [MaxLength(3000)]
        public string SummaryAr { get; set; } = string.Empty;

        [MaxLength(3000)]
        public string SummaryEn { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? DocumentReference { get; set; }

        [MaxLength(500)]
        public string? ChangeNotes { get; set; }
    }

    public class CreatePolicyVersionRequest
    {
        [Required(ErrorMessage = "رمز الإصدار الجديد مطلوب")]
        [MaxLength(30)]
        public string VersionLabel { get; set; } = string.Empty;

        [Required(ErrorMessage = "عنوان السياسة بالعربية مطلوب")]
        [MaxLength(300)]
        public string TitleAr { get; set; } = string.Empty;

        [MaxLength(300)]
        public string TitleEn { get; set; } = string.Empty;

        [MaxLength(3000)]
        public string SummaryAr { get; set; } = string.Empty;

        [MaxLength(3000)]
        public string SummaryEn { get; set; } = string.Empty;

        [MaxLength(150)]
        public string? IsoClauseReference { get; set; }

        [Required]
        [MaxLength(40)]
        public string LifecycleStatus { get; set; } = "Active"; // Draft | Active | UnderReview

        public DateTime? EffectiveDate { get; set; }
        public DateTime? ReviewDueDate { get; set; }

        [MaxLength(500)]
        public string? DocumentReference { get; set; }

        [MaxLength(500)]
        public string? ChangeNotes { get; set; }
    }

    public class LinkPolicyRequirementsRequest
    {
        [Required(ErrorMessage = "يجب تحديد متطلب أيزو واحد على الأقل")]
        public List<Guid> IsoRequirementIds { get; set; } = new();

        [MaxLength(500)]
        public string? Notes { get; set; }
    }

    public class LinkPolicyAuditRequest
    {
        [Required(ErrorMessage = "معرف عملية التدقيق إلزامي")]
        public Guid AuditId { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }
    }

    public class ArchivePolicyRequest
    {
        [Required(ErrorMessage = "سبب الأرشفة إلزامي")]
        [MinLength(5, ErrorMessage = "يجب أن يكون سبب الأرشفة 5 أحرف على الأقل")]
        [MaxLength(500)]
        public string Reason { get; set; } = string.Empty;
    }

    public static class PolicyErrorCodes
    {
        public const string ValidationError = "POLICY_VALIDATION_ERROR";
        public const string CodeConflict = "POLICY_CODE_CONFLICT";
        public const string NotFound = "POLICY_NOT_FOUND";
        public const string VersionNotFound = "POLICY_VERSION_NOT_FOUND";
        public const string DestructiveDeleteForbidden = "POLICY_DESTRUCTIVE_DELETE_FORBIDDEN";
        public const string PolicyArchived = "POLICY_ALREADY_ARCHIVED";
        public const string ScopeViolation = "POLICY_SCOPE_VIOLATION";
        public const string ForbiddenRole = "POLICY_FORBIDDEN_ROLE";
        public const string FileValidationFailed = "POLICY_FILE_VALIDATION_FAILED";
    }
}
