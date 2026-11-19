using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ZU.IsoSystem.Api.Models.Entities
{
    // =========================================================================
    // DEV-07: Official University Institutional Audit Checklist & Reporting
    // Strictly separate from IsoStandard / IsoClause / IsoRequirement.
    // =========================================================================

    [Table("institutional_checklists")]
    public class InstitutionalChecklist
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("checklist_code")]
        [MaxLength(100)]
        public string ChecklistCode { get; set; } = string.Empty;

        [Column("version")]
        [MaxLength(50)]
        public string Version { get; set; } = string.Empty;

        [Column("title_ar")]
        [MaxLength(300)]
        public string TitleAr { get; set; } = string.Empty;

        [Column("title_en")]
        [MaxLength(300)]
        public string TitleEn { get; set; } = string.Empty;

        [Column("source_document_name")]
        [MaxLength(300)]
        public string SourceDocumentName { get; set; } = string.Empty;

        [Column("source_form_code")]
        [MaxLength(120)]
        public string SourceFormCode { get; set; } = string.Empty;

        [Column("source_sha256")]
        [MaxLength(64)]
        public string? SourceSha256 { get; set; }

        [Column("status")]
        [MaxLength(50)]
        public string Status { get; set; } = "Approved";

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        [Column("published_at_utc")]
        public DateTime PublishedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public ICollection<InstitutionalAuditDomain> Domains { get; set; } = new List<InstitutionalAuditDomain>();
    }

    [Table("institutional_audit_domains")]
    public class InstitutionalAuditDomain
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("checklist_id")]
        public Guid ChecklistId { get; set; }

        [ForeignKey(nameof(ChecklistId))]
        public InstitutionalChecklist Checklist { get; set; } = null!;

        [Column("domain_code")]
        [MaxLength(20)]
        public string DomainCode { get; set; } = string.Empty;

        [Column("domain_scope")]
        [MaxLength(40)]
        public string DomainScope { get; set; } = "Shared"; // Shared | UnitSpecific

        [Column("applicable_unit_code")]
        [MaxLength(50)]
        public string? ApplicableUnitCode { get; set; }

        [Column("sequence_order")]
        public int SequenceOrder { get; set; }

        [Column("title_ar")]
        [MaxLength(300)]
        public string TitleAr { get; set; } = string.Empty;

        [Column("title_en")]
        [MaxLength(300)]
        public string TitleEn { get; set; } = string.Empty;

        [Column("official_source_section")]
        [MaxLength(200)]
        public string OfficialSourceSection { get; set; } = string.Empty;

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public ICollection<InstitutionalChecklistQuestion> Questions { get; set; } = new List<InstitutionalChecklistQuestion>();
        public ICollection<InstitutionalRequiredEvidenceItem> RequiredEvidenceItems { get; set; } = new List<InstitutionalRequiredEvidenceItem>();
    }

    [Table("institutional_checklist_questions")]
    public class InstitutionalChecklistQuestion
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("domain_id")]
        public Guid DomainId { get; set; }

        [ForeignKey(nameof(DomainId))]
        public InstitutionalAuditDomain Domain { get; set; } = null!;

        [Column("question_code")]
        [MaxLength(30)]
        public string QuestionCode { get; set; } = string.Empty;

        [Column("sequence_in_domain")]
        public int SequenceInDomain { get; set; }

        [Column("sequence_global")]
        public int SequenceGlobal { get; set; }

        [Column("question_text_ar")]
        public string QuestionTextAr { get; set; } = string.Empty;

        [Column("question_text_en")]
        public string QuestionTextEn { get; set; } = string.Empty;

        /// <summary>
        /// Advisory-only cross-reference hint; NEVER treated as a ratified ISO normative requirement.
        /// </summary>
        [Column("iso_clause_hint")]
        [MaxLength(150)]
        public string? IsoClauseHint { get; set; }

        [Column("is_mandatory")]
        public bool IsMandatory { get; set; } = true;

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public ICollection<InstitutionalQuestionRequiredEvidence> RequiredEvidenceLinks { get; set; } = new List<InstitutionalQuestionRequiredEvidence>();
    }

    [Table("institutional_required_evidence_items")]
    public class InstitutionalRequiredEvidenceItem
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("domain_id")]
        public Guid DomainId { get; set; }

        [ForeignKey(nameof(DomainId))]
        public InstitutionalAuditDomain Domain { get; set; } = null!;

        [Column("evidence_code")]
        [MaxLength(30)]
        public string EvidenceCode { get; set; } = string.Empty;

        [Column("sequence_in_domain")]
        public int SequenceInDomain { get; set; }

        [Column("evidence_name_ar")]
        [MaxLength(300)]
        public string EvidenceNameAr { get; set; } = string.Empty;

        [Column("evidence_name_en")]
        [MaxLength(300)]
        public string EvidenceNameEn { get; set; } = string.Empty;

        /// <summary>
        /// Advisory-only cross-reference hint; NEVER treated as a ratified ISO normative requirement.
        /// </summary>
        [Column("iso_clause_hint")]
        [MaxLength(150)]
        public string? IsoClauseHint { get; set; }

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public ICollection<InstitutionalQuestionRequiredEvidence> QuestionLinks { get; set; } = new List<InstitutionalQuestionRequiredEvidence>();
    }

    [Table("institutional_question_required_evidence")]
    public class InstitutionalQuestionRequiredEvidence
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("question_id")]
        public Guid QuestionId { get; set; }

        [ForeignKey(nameof(QuestionId))]
        public InstitutionalChecklistQuestion Question { get; set; } = null!;

        [Column("required_evidence_item_id")]
        public Guid RequiredEvidenceItemId { get; set; }

        [ForeignKey(nameof(RequiredEvidenceItemId))]
        public InstitutionalRequiredEvidenceItem RequiredEvidenceItem { get; set; } = null!;

        [Column("display_order")]
        public int DisplayOrder { get; set; } = 1;
    }

    [Table("audit_checklist_assessments")]
    public class AuditChecklistAssessment
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("checklist_id")]
        public Guid ChecklistId { get; set; }

        [ForeignKey(nameof(ChecklistId))]
        public InstitutionalChecklist Checklist { get; set; } = null!;

        [Column("checklist_version")]
        [MaxLength(50)]
        public string ChecklistVersion { get; set; } = "1.0";

        [Column("question_id")]
        public Guid QuestionId { get; set; }

        [ForeignKey(nameof(QuestionId))]
        public InstitutionalChecklistQuestion Question { get; set; } = null!;

        /// <summary>
        /// Initial default is "NotAssessed"; valid assessed values per official book are strictly "مطابق" or "غير مطابق".
        /// </summary>
        [Column("assessment_status")]
        [MaxLength(40)]
        public string AssessmentStatus { get; set; } = "NotAssessed";

        [Column("auditor_observation")]
        public string? AuditorObservation { get; set; }

        [Column("assessed_by_user_id")]
        public Guid? AssessedByUserId { get; set; }

        [ForeignKey(nameof(AssessedByUserId))]
        public User? AssessedByUser { get; set; }

        [Column("assessed_at_utc")]
        public DateTime? AssessedAtUtc { get; set; }

        [Column("human_verification_status")]
        [MaxLength(40)]
        public string HumanVerificationStatus { get; set; } = "PendingHumanReview";

        [Column("updated_at_utc")]
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("audit_checklist_evidence_slot_observations")]
    public class AuditChecklistEvidenceSlotObservation
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("required_evidence_item_id")]
        public Guid RequiredEvidenceItemId { get; set; }

        [ForeignKey(nameof(RequiredEvidenceItemId))]
        public InstitutionalRequiredEvidenceItem RequiredEvidenceItem { get; set; } = null!;

        /// <summary>
        /// NotSubmitted | Submitted | Missing | Outdated | DraftUnsigned | Verified
        /// </summary>
        [Column("slot_condition")]
        [MaxLength(40)]
        public string SlotCondition { get; set; } = "NotSubmitted";

        [Column("observation_note")]
        public string? ObservationNote { get; set; }

        [Column("updated_by_user_id")]
        public Guid? UpdatedByUserId { get; set; }

        [ForeignKey(nameof(UpdatedByUserId))]
        public User? UpdatedByUser { get; set; }

        [Column("updated_at_utc")]
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("audit_checklist_evidence_links")]
    public class AuditChecklistEvidenceLink
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("required_evidence_item_id")]
        public Guid RequiredEvidenceItemId { get; set; }

        [ForeignKey(nameof(RequiredEvidenceItemId))]
        public InstitutionalRequiredEvidenceItem RequiredEvidenceItem { get; set; } = null!;

        [Column("evidence_document_id")]
        public Guid EvidenceDocumentId { get; set; }

        [ForeignKey(nameof(EvidenceDocumentId))]
        public EvidenceDocument EvidenceDocument { get; set; } = null!;

        [Column("evidence_version_id")]
        public Guid EvidenceVersionId { get; set; }

        [ForeignKey(nameof(EvidenceVersionId))]
        public EvidenceVersion EvidenceVersion { get; set; } = null!;

        [Column("observation_note")]
        public string? ObservationNote { get; set; }

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        [Column("linked_by_user_id")]
        public Guid LinkedByUserId { get; set; }

        [ForeignKey(nameof(LinkedByUserId))]
        public User LinkedByUser { get; set; } = null!;

        [Column("linked_at_utc")]
        public DateTime LinkedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("audit_checklist_finding_links")]
    public class AuditChecklistFindingLink
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("question_id")]
        public Guid QuestionId { get; set; }

        [ForeignKey(nameof(QuestionId))]
        public InstitutionalChecklistQuestion Question { get; set; } = null!;

        [Column("audit_finding_id")]
        public Guid AuditFindingId { get; set; }

        [ForeignKey(nameof(AuditFindingId))]
        public AuditFinding AuditFinding { get; set; } = null!;

        [Column("notes")]
        public string? Notes { get; set; }

        [Column("linked_by_user_id")]
        public Guid LinkedByUserId { get; set; }

        [ForeignKey(nameof(LinkedByUserId))]
        public User LinkedByUser { get; set; } = null!;

        [Column("linked_at_utc")]
        public DateTime LinkedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("institutional_historical_records")]
    public class InstitutionalHistoricalRecord
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("record_code")]
        [MaxLength(50)]
        public string RecordCode { get; set; } = string.Empty;

        [Column("unit_code")]
        [MaxLength(50)]
        public string UnitCode { get; set; } = string.Empty;

        [Column("document_title_ar")]
        [MaxLength(300)]
        public string DocumentTitleAr { get; set; } = string.Empty;

        [Column("document_title_en")]
        [MaxLength(300)]
        public string DocumentTitleEn { get; set; } = string.Empty;

        [Column("record_date")]
        [MaxLength(40)]
        public string RecordDate { get; set; } = string.Empty;

        [Column("form_code")]
        [MaxLength(100)]
        public string? FormCode { get; set; }

        [Column("classification")]
        [MaxLength(120)]
        public string Classification { get; set; } = string.Empty;

        [Column("signoff_gap_summary_ar")]
        public string SignoffGapSummaryAr { get; set; } = string.Empty;

        [Column("signoff_gap_summary_en")]
        public string SignoffGapSummaryEn { get; set; } = string.Empty;

        [Column("handwritten_notes_summary_ar")]
        public string? HandwrittenNotesSummaryAr { get; set; }

        [Column("linked_domain_codes")]
        [MaxLength(200)]
        public string LinkedDomainCodes { get; set; } = string.Empty;

        [Column("evidence_weight")]
        [MaxLength(60)]
        public string EvidenceWeight { get; set; } = "HistoricalBaselineOnly";

        [Column("source_archive_path")]
        [MaxLength(500)]
        public string SourceArchivePath { get; set; } = string.Empty;

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("audit_authorization_gates")]
    public class AuditAuthorizationGate
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        /// <summary>
        /// PendingCurrentAuthorization | AuthorizedByReference | DiagnosticPreAuditOnly
        /// </summary>
        [Column("authorization_status")]
        [MaxLength(50)]
        public string AuthorizationStatus { get; set; } = "PendingCurrentAuthorization";

        [Column("programme_reference_code")]
        [MaxLength(150)]
        public string? ProgrammeReferenceCode { get; set; }

        [Column("cycle_label")]
        [MaxLength(80)]
        public string? CycleLabel { get; set; }

        [Column("notes")]
        public string? Notes { get; set; }

        [Column("historical_reference_code")]
        [MaxLength(50)]
        public string HistoricalReferenceCode { get; set; } = "TOP-0365";

        [Column("authorized_by_user_id")]
        public Guid? AuthorizedByUserId { get; set; }

        [ForeignKey(nameof(AuthorizedByUserId))]
        public User? AuthorizedByUser { get; set; }

        [Column("authorized_at_utc")]
        public DateTime? AuthorizedAtUtc { get; set; }

        [Column("issuing_authority")]
        [MaxLength(250)]
        public string? IssuingAuthority { get; set; }

        [Column("document_title")]
        [MaxLength(300)]
        public string? DocumentTitle { get; set; }

        [Column("issue_date", TypeName = "date")]
        public DateTime? IssueDate { get; set; }

        [Column("applicable_unit_code")]
        [MaxLength(50)]
        public string? ApplicableUnitCode { get; set; }

        [Column("source_document_id")]
        [MaxLength(150)]
        public string? SourceDocumentId { get; set; }

        [Column("source_document_sha256")]
        [MaxLength(64)]
        public string? SourceDocumentSha256 { get; set; }

        /// <summary>
        /// Unverified | ReferenceEnteredPendingEvidence | SupportingDocumentRecordedPendingAttestation | DiagnosticPreAuditOnly | QmAttestedWithSupportingDocument | ExternallyVerified
        /// </summary>
        [Column("provenance_status")]
        [MaxLength(60)]
        public string ProvenanceStatus { get; set; } = "Unverified";

        [Column("attested_by_user_id")]
        public Guid? AttestedByUserId { get; set; }

        [ForeignKey(nameof(AttestedByUserId))]
        public User? AttestedByUser { get; set; }

        [Column("attested_at_utc")]
        public DateTime? AttestedAtUtc { get; set; }

        [Column("attestation_statement")]
        public string? AttestationStatement { get; set; }

        [Column("revision_number")]
        public int RevisionNumber { get; set; } = 1;

        [Column("updated_at_utc")]
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("audit_authorization_gate_events")]
    public class AuditAuthorizationGateEvent
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_authorization_gate_id")]
        public Guid AuditAuthorizationGateId { get; set; }

        [ForeignKey(nameof(AuditAuthorizationGateId))]
        public AuditAuthorizationGate AuditAuthorizationGate { get; set; } = null!;

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("revision_number")]
        public int RevisionNumber { get; set; }

        [Column("previous_authorization_status")]
        [MaxLength(50)]
        public string? PreviousAuthorizationStatus { get; set; }

        [Column("new_authorization_status")]
        [MaxLength(50)]
        public string NewAuthorizationStatus { get; set; } = string.Empty;

        [Column("previous_provenance_status")]
        [MaxLength(60)]
        public string? PreviousProvenanceStatus { get; set; }

        [Column("new_provenance_status")]
        [MaxLength(60)]
        public string NewProvenanceStatus { get; set; } = string.Empty;

        [Column("programme_reference_code")]
        [MaxLength(150)]
        public string? ProgrammeReferenceCode { get; set; }

        [Column("cycle_label")]
        [MaxLength(80)]
        public string? CycleLabel { get; set; }

        [Column("applicable_unit_code")]
        [MaxLength(50)]
        public string? ApplicableUnitCode { get; set; }

        [Column("issuing_authority")]
        [MaxLength(250)]
        public string? IssuingAuthority { get; set; }

        [Column("document_title")]
        [MaxLength(300)]
        public string? DocumentTitle { get; set; }

        [Column("issue_date", TypeName = "date")]
        public DateTime? IssueDate { get; set; }

        [Column("source_document_id")]
        [MaxLength(150)]
        public string? SourceDocumentId { get; set; }

        [Column("source_document_sha256")]
        [MaxLength(64)]
        public string? SourceDocumentSha256 { get; set; }

        [Column("attestation_statement")]
        public string? AttestationStatement { get; set; }

        [Column("change_reason")]
        public string? ChangeReason { get; set; }

        [Column("actor_user_id")]
        public Guid ActorUserId { get; set; }

        [ForeignKey(nameof(ActorUserId))]
        public User ActorUser { get; set; } = null!;

        [Column("recorded_at_utc")]
        public DateTime RecordedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("institutional_cycle_config")]
    public class InstitutionalCycleConfig
    {
        [Key]
        [Column("config_key")]
        [MaxLength(80)]
        public string ConfigKey { get; set; } = "ACTIVE_ACADEMIC_CYCLE";

        [Column("config_value")]
        [MaxLength(80)]
        public string ConfigValue { get; set; } = "2026/2027";

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        [Column("updated_by_user_id")]
        public Guid? UpdatedByUserId { get; set; }

        [Column("updated_at_utc")]
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("official_audit_report_recommendations")]
    public class OfficialAuditReportRecommendation
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("checklist_question_id")]
        public Guid? ChecklistQuestionId { get; set; }

        [ForeignKey(nameof(ChecklistQuestionId))]
        public InstitutionalChecklistQuestion? ChecklistQuestion { get; set; }

        [Column("recommendation_ar")]
        public string RecommendationAr { get; set; } = string.Empty;

        [Column("recommendation_en")]
        public string? RecommendationEn { get; set; }

        [Column("action_type_ar")]
        [MaxLength(120)]
        public string ActionTypeAr { get; set; } = "تحسينية / وقائية";

        [Column("action_type_en")]
        [MaxLength(120)]
        public string ActionTypeEn { get; set; } = "Preventive / Improvement";

        [Column("responsible_ar")]
        [MaxLength(200)]
        public string ResponsibleAr { get; set; } = "الجهة المعنية / المركز الصحي";

        [Column("responsible_en")]
        [MaxLength(200)]
        public string ResponsibleEn { get; set; } = "Health Center / Audited Unit";

        [Column("timeline")]
        [MaxLength(120)]
        public string Timeline { get; set; } = "90 يوم";

        [Column("provenance")]
        [MaxLength(50)]
        public string Provenance { get; set; } = "ManualStandalone";

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        [Column("created_by_user_id")]
        public Guid CreatedByUserId { get; set; }

        [ForeignKey(nameof(CreatedByUserId))]
        public User CreatedByUser { get; set; } = null!;

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}

