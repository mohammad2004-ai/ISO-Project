using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ZU.IsoSystem.Api.Models.DTOs
{
    public class CreateSubmissionRequestDto
    {
        [Required(ErrorMessage = "معرف عملية التدقيق إلزامي")]
        public Guid AuditId { get; set; }

        [Required(ErrorMessage = "عنوان الطلب إلزامي")]
        [MaxLength(300, ErrorMessage = "عنوان الطلب لا يجب أن يتجاوز 300 حرف")]
        public string Title { get; set; } = string.Empty;

        [Required(ErrorMessage = "وصف الطلب إلزامي")]
        public string Description { get; set; } = string.Empty;

        public List<string> RequiredReportFields { get; set; } = new();
        public List<string> RequiredEvidenceDescriptions { get; set; } = new();
        public DateTime? DueDate { get; set; }
        public string? IdempotencyKey { get; set; }
    }

    public class SaveSubmissionDraftDto
    {
        public string? ExecutiveSummary { get; set; }
        public string? ActivitiesCompleted { get; set; }
        public string? ChallengesAndRisks { get; set; }
        public string? CorrectiveActionsSummary { get; set; }
        public string? AdditionalNotes { get; set; }
        public Dictionary<string, string>? StructuredResponses { get; set; }
        public int? ExpectedVersionToken { get; set; }
    }

    public class SubmitSubmissionPackageDto
    {
        public string? ExecutiveSummary { get; set; }
        public string? ActivitiesCompleted { get; set; }
        public string? ChallengesAndRisks { get; set; }
        public string? CorrectiveActionsSummary { get; set; }
        public string? AdditionalNotes { get; set; }
        public Dictionary<string, string>? StructuredResponses { get; set; }
        public string? IdempotencyKey { get; set; }
        public int? ExpectedVersionToken { get; set; }
    }

    public class StartSubmissionReviewDto
    {
        public int? ExpectedVersionToken { get; set; }
    }

    public class ReturnSubmissionDto
    {
        [Required(ErrorMessage = "سبب وملاحظات الإعادة للتصحيح إلزامية")]
        public string ReviewComment { get; set; } = string.Empty;

        public int? ExpectedVersionToken { get; set; }
        public string? IdempotencyKey { get; set; }
    }

    public class AcceptSubmissionDto
    {
        public string? ReviewComment { get; set; }
        public int? ExpectedVersionToken { get; set; }
        public string? IdempotencyKey { get; set; }
    }

    public class PromoteSubmissionAttachmentDto
    {
        [MaxLength(100)]
        public string? DocumentCode { get; set; }

        [MaxLength(255)]
        public string? DocumentTitle { get; set; }

        [MaxLength(100)]
        public string? Category { get; set; }

        [MaxLength(500)]
        public string? RevisionReason { get; set; }
    }

    public class SubmissionAttachmentDto
    {
        public Guid Id { get; set; }
        public Guid SubmissionRequestId { get; set; }
        public Guid SubmissionRevisionId { get; set; }
        public string OriginalFileName { get; set; } = string.Empty;
        public string SanitizedFileName { get; set; } = string.Empty;
        public string MimeType { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
        public string Sha256Hash { get; set; } = string.Empty;
        public string? Description { get; set; }
        public Guid UploadedByUserId { get; set; }
        public string UploadedByNameAr { get; set; } = string.Empty;
        public string UploadedByNameEn { get; set; } = string.Empty;
        public DateTime UploadedAtUtc { get; set; }
        public bool IsRemoved { get; set; }
        public string FileSecurityScanStatus { get; set; } = "PendingScan";
        public string? ScannerIdentity { get; set; }
        public string? ScannerName { get; set; }
        public DateTime? SecurityScannedAtUtc { get; set; }
        public string? SecurityScanNotes { get; set; }
        public Guid? PromotedEvidenceDocumentId { get; set; }
        public Guid? PromotedEvidenceVersionId { get; set; }
        public Guid? PromotedByUserId { get; set; }
        public DateTime? PromotedAtUtc { get; set; }
    }

    public class SubmissionRevisionDto
    {
        public Guid Id { get; set; }
        public Guid SubmissionRequestId { get; set; }
        public int RevisionNumber { get; set; }
        public Guid? ParentRevisionId { get; set; }
        public string Status { get; set; } = "Draft";
        public string ExecutiveSummary { get; set; } = string.Empty;
        public string ActivitiesCompleted { get; set; } = string.Empty;
        public string ChallengesAndRisks { get; set; } = string.Empty;
        public string CorrectiveActionsSummary { get; set; } = string.Empty;
        public string AdditionalNotes { get; set; } = string.Empty;
        public Dictionary<string, string> StructuredResponses { get; set; } = new();
        public string? PackageSha256 { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
        public Guid? SubmittedByUserId { get; set; }
        public string? SubmittedByNameAr { get; set; }
        public string? SubmittedByNameEn { get; set; }
        public DateTime? SubmittedAtUtc { get; set; }
        public Guid? ReviewStartedByUserId { get; set; }
        public DateTime? ReviewStartedAtUtc { get; set; }
        public Guid? ReviewedByUserId { get; set; }
        public string? ReviewedByNameAr { get; set; }
        public string? ReviewedByNameEn { get; set; }
        public DateTime? ReviewedAtUtc { get; set; }
        public string? ReviewDecision { get; set; }
        public string? ReviewComment { get; set; }
        public List<SubmissionAttachmentDto> Attachments { get; set; } = new();
    }

    public class SubmissionEventDto
    {
        public Guid Id { get; set; }
        public Guid SubmissionRequestId { get; set; }
        public Guid? SubmissionRevisionId { get; set; }
        public Guid? AttachmentId { get; set; }
        public string EventType { get; set; } = string.Empty;
        public string? FromStatus { get; set; }
        public string? ToStatus { get; set; }
        public int? RevisionNumber { get; set; }
        public Guid? ActorUserId { get; set; }
        public string? ActorNameAr { get; set; }
        public string? ActorNameEn { get; set; }
        public string ActorRole { get; set; } = string.Empty;
        public string? CommentText { get; set; }
        public string? PackageSha256 { get; set; }
        public DateTime CreatedAtUtc { get; set; }
    }

    public class SubmissionRequestSummaryDto
    {
        public Guid Id { get; set; }
        public Guid AuditId { get; set; }
        public string AuditStatus { get; set; } = string.Empty;
        public string? AuditCycleCode { get; set; }
        public string? IsoStandardCode { get; set; }
        public Guid OrganizationalUnitId { get; set; }
        public string UnitCode { get; set; } = "HEALTH_CENTER";
        public string UnitNameAr { get; set; } = string.Empty;
        public string UnitNameEn { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<string> RequiredReportFields { get; set; } = new();
        public List<string> RequiredEvidenceDescriptions { get; set; } = new();
        public string Status { get; set; } = "Requested";
        public DateTime? DueDate { get; set; }
        public Guid CreatedByUserId { get; set; }
        public string CreatedByNameAr { get; set; } = string.Empty;
        public string CreatedByNameEn { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
        public Guid? LatestRevisionId { get; set; }
        public int LatestRevisionNumber { get; set; }
        public DateTime? LastSubmittedAtUtc { get; set; }
        public string? LatestReviewComment { get; set; }
        public DateTime? AcceptedAtUtc { get; set; }
        public int ActiveAttachmentsCount { get; set; }
        public int VersionToken { get; set; }
    }

    public class SubmissionRequestDetailDto
    {
        public SubmissionRequestSummaryDto Request { get; set; } = new();
        public List<SubmissionRevisionDto> Revisions { get; set; } = new();
        public List<SubmissionEventDto> Events { get; set; } = new();
    }

    public class SubmissionRequestEligibleAuditDto
    {
        public Guid AuditId { get; set; }
        public string CurrentStatus { get; set; } = string.Empty;
        public string UnitCode { get; set; } = "HEALTH_CENTER";
        public string UnitNameAr { get; set; } = string.Empty;
        public string UnitNameEn { get; set; } = string.Empty;
        public string IsoStandardCode { get; set; } = string.Empty;
        public string? AuditCycleCode { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
    }

    public class DashboardSubmissionSummaryDto
    {
        public int TotalRequests { get; set; }
        public int PendingUnitAction { get; set; }
        public int IncomingSubmittedForReview { get; set; }
        public int UnderReview { get; set; }
        public int ReturnedForCorrection { get; set; }
        public int AcceptedForAuditReview { get; set; }
    }
}

