using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ZU.IsoSystem.Api.Models.Entities
{
    [Table("unit_submission_requests")]
    public class UnitSubmissionRequest
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("organizational_unit_id")]
        public Guid OrganizationalUnitId { get; set; }

        [ForeignKey(nameof(OrganizationalUnitId))]
        public OrganizationalUnit OrganizationalUnit { get; set; } = null!;

        [Column("unit_code")]
        [MaxLength(50)]
        public string UnitCode { get; set; } = "HEALTH_CENTER";

        [Column("title")]
        [MaxLength(300)]
        public string Title { get; set; } = string.Empty;

        [Column("description")]
        public string Description { get; set; } = string.Empty;

        [Column("required_report_fields_json", TypeName = "jsonb")]
        public string RequiredReportFieldsJson { get; set; } = "[]";

        [Column("required_evidence_descriptions_json", TypeName = "jsonb")]
        public string RequiredEvidenceDescriptionsJson { get; set; } = "[]";

        [Column("status")]
        [MaxLength(50)]
        public string Status { get; set; } = "Requested";

        [Column("due_date", TypeName = "date")]
        public DateTime? DueDate { get; set; }

        [Column("created_by_user_id")]
        public Guid CreatedByUserId { get; set; }

        [ForeignKey(nameof(CreatedByUserId))]
        public User CreatedByUser { get; set; } = null!;

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("updated_at_utc")]
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("latest_revision_id")]
        public Guid? LatestRevisionId { get; set; }

        [ForeignKey(nameof(LatestRevisionId))]
        public UnitSubmissionRevision? LatestRevision { get; set; }

        [Column("latest_revision_number")]
        public int LatestRevisionNumber { get; set; }

        [Column("accepted_at_utc")]
        public DateTime? AcceptedAtUtc { get; set; }

        [Column("accepted_by_user_id")]
        public Guid? AcceptedByUserId { get; set; }

        [ForeignKey(nameof(AcceptedByUserId))]
        public User? AcceptedByUser { get; set; }

        [Column("idempotency_key")]
        [MaxLength(128)]
        public string? IdempotencyKey { get; set; }

        [Column("version_token")]
        public int VersionToken { get; set; } = 1;

        public ICollection<UnitSubmissionRevision> Revisions { get; set; } = new List<UnitSubmissionRevision>();
        public ICollection<UnitSubmissionAttachment> Attachments { get; set; } = new List<UnitSubmissionAttachment>();
        public ICollection<UnitSubmissionEvent> Events { get; set; } = new List<UnitSubmissionEvent>();
    }

    [Table("unit_submission_revisions")]
    public class UnitSubmissionRevision
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("submission_request_id")]
        public Guid SubmissionRequestId { get; set; }

        [ForeignKey(nameof(SubmissionRequestId))]
        public UnitSubmissionRequest SubmissionRequest { get; set; } = null!;

        [Column("revision_number")]
        public int RevisionNumber { get; set; }

        [Column("parent_revision_id")]
        public Guid? ParentRevisionId { get; set; }

        [ForeignKey(nameof(ParentRevisionId))]
        public UnitSubmissionRevision? ParentRevision { get; set; }

        [Column("status")]
        [MaxLength(50)]
        public string Status { get; set; } = "Draft";

        [Column("executive_summary")]
        public string ExecutiveSummary { get; set; } = string.Empty;

        [Column("activities_completed")]
        public string ActivitiesCompleted { get; set; } = string.Empty;

        [Column("challenges_and_risks")]
        public string ChallengesAndRisks { get; set; } = string.Empty;

        [Column("corrective_actions_summary")]
        public string CorrectiveActionsSummary { get; set; } = string.Empty;

        [Column("additional_notes")]
        public string AdditionalNotes { get; set; } = string.Empty;

        [Column("response_payload_json", TypeName = "jsonb")]
        public string ResponsePayloadJson { get; set; } = "{}";

        [Column("package_sha256")]
        [MaxLength(64)]
        public string? PackageSha256 { get; set; }

        [Column("created_by_user_id")]
        public Guid CreatedByUserId { get; set; }

        [ForeignKey(nameof(CreatedByUserId))]
        public User CreatedByUser { get; set; } = null!;

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("updated_at_utc")]
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("submitted_by_user_id")]
        public Guid? SubmittedByUserId { get; set; }

        [ForeignKey(nameof(SubmittedByUserId))]
        public User? SubmittedByUser { get; set; }

        [Column("submitted_at_utc")]
        public DateTime? SubmittedAtUtc { get; set; }

        [Column("review_started_by_user_id")]
        public Guid? ReviewStartedByUserId { get; set; }

        [ForeignKey(nameof(ReviewStartedByUserId))]
        public User? ReviewStartedByUser { get; set; }

        [Column("review_started_at_utc")]
        public DateTime? ReviewStartedAtUtc { get; set; }

        [Column("reviewed_by_user_id")]
        public Guid? ReviewedByUserId { get; set; }

        [ForeignKey(nameof(ReviewedByUserId))]
        public User? ReviewedByUser { get; set; }

        [Column("reviewed_at_utc")]
        public DateTime? ReviewedAtUtc { get; set; }

        [Column("review_decision")]
        [MaxLength(50)]
        public string? ReviewDecision { get; set; }

        [Column("review_comment")]
        public string? ReviewComment { get; set; }

        [Column("submit_idempotency_key")]
        [MaxLength(128)]
        public string? SubmitIdempotencyKey { get; set; }

        public ICollection<UnitSubmissionAttachment> Attachments { get; set; } = new List<UnitSubmissionAttachment>();
    }

    [Table("unit_submission_attachments")]
    public class UnitSubmissionAttachment
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("submission_request_id")]
        public Guid SubmissionRequestId { get; set; }

        [ForeignKey(nameof(SubmissionRequestId))]
        public UnitSubmissionRequest SubmissionRequest { get; set; } = null!;

        [Column("submission_revision_id")]
        public Guid SubmissionRevisionId { get; set; }

        [ForeignKey(nameof(SubmissionRevisionId))]
        public UnitSubmissionRevision SubmissionRevision { get; set; } = null!;

        [Column("original_file_name")]
        [MaxLength(255)]
        public string OriginalFileName { get; set; } = string.Empty;

        [Column("sanitized_file_name")]
        [MaxLength(255)]
        public string SanitizedFileName { get; set; } = string.Empty;

        [Column("mime_type")]
        [MaxLength(150)]
        public string MimeType { get; set; } = string.Empty;

        [Column("file_size_bytes")]
        public long FileSizeBytes { get; set; }

        [Column("sha256_hash")]
        [MaxLength(64)]
        public string Sha256Hash { get; set; } = string.Empty;

        [Column("storage_path")]
        [MaxLength(500)]
        public string StoragePath { get; set; } = string.Empty;

        [Column("description")]
        [MaxLength(500)]
        public string? Description { get; set; }

        [Column("uploaded_by_user_id")]
        public Guid UploadedByUserId { get; set; }

        [ForeignKey(nameof(UploadedByUserId))]
        public User UploadedByUser { get; set; } = null!;

        [Column("uploaded_at_utc")]
        public DateTime UploadedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("is_removed")]
        public bool IsRemoved { get; set; }

        [Column("removed_at_utc")]
        public DateTime? RemovedAtUtc { get; set; }

        [Column("removed_by_user_id")]
        public Guid? RemovedByUserId { get; set; }

        [ForeignKey(nameof(RemovedByUserId))]
        public User? RemovedByUser { get; set; }

        [Column("file_security_scan_status")]
        [MaxLength(50)]
        public string FileSecurityScanStatus { get; set; } = "PendingScan";

        [Column("scanner_identity")]
        [MaxLength(150)]
        public string? ScannerIdentity { get; set; }

        [Column("scanner_name")]
        [MaxLength(100)]
        public string? ScannerName { get; set; }

        [Column("scanner_engine_version")]
        [MaxLength(50)]
        public string? ScannerEngineVersion { get; set; }

        [Column("scanner_definition_version")]
        [MaxLength(100)]
        public string? ScannerDefinitionVersion { get; set; }

        [Column("scanned_file_sha256")]
        [MaxLength(64)]
        public string? ScannedFileSha256 { get; set; }

        [Column("scan_report_correlation_id")]
        [MaxLength(120)]
        public string? ScanReportCorrelationId { get; set; }

        [Column("security_scanned_at_utc")]
        public DateTime? SecurityScannedAtUtc { get; set; }

        [Column("security_scan_received_at_utc")]
        public DateTime? SecurityScanReceivedAtUtc { get; set; }

        [Column("security_scan_notes")]
        public string? SecurityScanNotes { get; set; }

        [Column("promoted_evidence_document_id")]
        public Guid? PromotedEvidenceDocumentId { get; set; }

        [ForeignKey(nameof(PromotedEvidenceDocumentId))]
        public EvidenceDocument? PromotedEvidenceDocument { get; set; }

        [Column("promoted_evidence_version_id")]
        public Guid? PromotedEvidenceVersionId { get; set; }

        [ForeignKey(nameof(PromotedEvidenceVersionId))]
        public EvidenceVersion? PromotedEvidenceVersion { get; set; }

        [Column("promoted_by_user_id")]
        public Guid? PromotedByUserId { get; set; }

        [ForeignKey(nameof(PromotedByUserId))]
        public User? PromotedByUser { get; set; }

        [Column("promoted_at_utc")]
        public DateTime? PromotedAtUtc { get; set; }

        public ICollection<UnitSubmissionAttachmentScanEvent> ScanEvents { get; set; } = new List<UnitSubmissionAttachmentScanEvent>();
    }

    [Table("unit_submission_attachment_scan_events")]
    public class UnitSubmissionAttachmentScanEvent
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("attachment_id")]
        public Guid AttachmentId { get; set; }

        [ForeignKey(nameof(AttachmentId))]
        public UnitSubmissionAttachment Attachment { get; set; } = null!;

        [Column("scan_status")]
        [MaxLength(50)]
        public string ScanStatus { get; set; } = string.Empty;

        [Column("scanner_identity")]
        [MaxLength(150)]
        public string ScannerIdentity { get; set; } = string.Empty;

        [Column("scanner_name")]
        [MaxLength(100)]
        public string ScannerName { get; set; } = string.Empty;

        [Column("scanner_engine_version")]
        [MaxLength(50)]
        public string ScannerEngineVersion { get; set; } = string.Empty;

        [Column("scanner_definition_version")]
        [MaxLength(100)]
        public string? ScannerDefinitionVersion { get; set; }

        [Column("scanned_file_sha256")]
        [MaxLength(64)]
        public string ScannedFileSha256 { get; set; } = string.Empty;

        [Column("scan_report_correlation_id")]
        [MaxLength(120)]
        public string ScanReportCorrelationId { get; set; } = string.Empty;

        [Column("scanner_reported_at_utc")]
        public DateTime ScannerReportedAtUtc { get; set; }

        [Column("result_received_at_utc")]
        public DateTime ResultReceivedAtUtc { get; set; }

        [Column("event_ingested_at_utc")]
        public DateTime EventIngestedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("notes")]
        public string? Notes { get; set; }
    }

    [Table("unit_submission_events")]
    public class UnitSubmissionEvent
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("submission_request_id")]
        public Guid SubmissionRequestId { get; set; }

        [ForeignKey(nameof(SubmissionRequestId))]
        public UnitSubmissionRequest SubmissionRequest { get; set; } = null!;

        [Column("submission_revision_id")]
        public Guid? SubmissionRevisionId { get; set; }

        [ForeignKey(nameof(SubmissionRevisionId))]
        public UnitSubmissionRevision? SubmissionRevision { get; set; }

        [Column("attachment_id")]
        public Guid? AttachmentId { get; set; }

        [ForeignKey(nameof(AttachmentId))]
        public UnitSubmissionAttachment? Attachment { get; set; }

        [Column("event_type")]
        [MaxLength(80)]
        public string EventType { get; set; } = string.Empty;

        [Column("from_status")]
        [MaxLength(50)]
        public string? FromStatus { get; set; }

        [Column("to_status")]
        [MaxLength(50)]
        public string? ToStatus { get; set; }

        [Column("revision_number")]
        public int? RevisionNumber { get; set; }

        [Column("actor_user_id")]
        public Guid? ActorUserId { get; set; }

        [ForeignKey(nameof(ActorUserId))]
        public User? ActorUser { get; set; }

        [Column("actor_role")]
        [MaxLength(80)]
        public string ActorRole { get; set; } = string.Empty;

        [Column("comment_text")]
        public string? CommentText { get; set; }

        [Column("package_sha256")]
        [MaxLength(64)]
        public string? PackageSha256 { get; set; }

        [Column("metadata_json", TypeName = "jsonb")]
        public string? MetadataJson { get; set; }

        [Column("idempotency_key")]
        [MaxLength(128)]
        public string? IdempotencyKey { get; set; }

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}

