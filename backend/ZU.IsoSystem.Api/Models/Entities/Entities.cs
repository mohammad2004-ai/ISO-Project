using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ZU.IsoSystem.Api.Models.Entities
{
    [Table("organizational_units")]
    public class OrganizationalUnit
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("code")]
        [MaxLength(50)]
        public string Code { get; set; } = string.Empty;

        [Column("name_ar")]
        [MaxLength(255)]
        public string NameAr { get; set; } = string.Empty;

        [Column("name_en")]
        [MaxLength(255)]
        public string NameEn { get; set; } = string.Empty;

        [Column("unit_type")]
        [MaxLength(50)]
        public string UnitType { get; set; } = string.Empty;

        [Column("parent_unit_id")]
        public Guid? ParentUnitId { get; set; }

        [ForeignKey(nameof(ParentUnitId))]
        public OrganizationalUnit? ParentUnit { get; set; }

        [Column("head_user_id")]
        public Guid? HeadUserId { get; set; }

        [ForeignKey(nameof(HeadUserId))]
        public User? HeadUser { get; set; }

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public ICollection<OrganizationalUnit> SubUnits { get; set; } = new List<OrganizationalUnit>();
        public ICollection<Audit> Audits { get; set; } = new List<Audit>();
    }

    [Table("users")]
    public class User
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("username")]
        [MaxLength(100)]
        public string Username { get; set; } = string.Empty;

        [Column("employee_number")]
        [MaxLength(50)]
        public string? EmployeeNumber { get; set; }

        [Column("email")]
        [MaxLength(255)]
        public string Email { get; set; } = string.Empty;

        [Column("full_name_ar")]
        [MaxLength(255)]
        public string FullNameAr { get; set; } = string.Empty;

        [Column("full_name_en")]
        [MaxLength(255)]
        public string FullNameEn { get; set; } = string.Empty;

        [Column("password_hash")]
        [MaxLength(255)]
        public string? PasswordHash { get; set; }

        [Column("phone_number")]
        [MaxLength(50)]
        public string? PhoneNumber { get; set; }

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public ICollection<UserRoleAssignment> RoleAssignments { get; set; } = new List<UserRoleAssignment>();
    }

    [Table("user_role_assignments")]
    public class UserRoleAssignment
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("user_id")]
        public Guid UserId { get; set; }

        [ForeignKey(nameof(UserId))]
        public User User { get; set; } = null!;

        [Column("role_name")]
        [MaxLength(50)]
        public string RoleName { get; set; } = string.Empty;

        [Column("organizational_unit_id")]
        public Guid? OrganizationalUnitId { get; set; }

        [ForeignKey(nameof(OrganizationalUnitId))]
        public OrganizationalUnit? OrganizationalUnit { get; set; }

        [Column("assigned_at_utc")]
        public DateTime AssignedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("assigned_by_user_id")]
        public Guid? AssignedByUserId { get; set; }

        [Column("revoked_at_utc")]
        public DateTime? RevokedAtUtc { get; set; }
    }

    [Table("quality_officer_appointments")]
    public class QualityOfficerAppointment
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("organizational_unit_id")]
        public Guid OrganizationalUnitId { get; set; }

        [ForeignKey(nameof(OrganizationalUnitId))]
        public OrganizationalUnit OrganizationalUnit { get; set; } = null!;

        [Column("previous_officer_user_id")]
        public Guid? PreviousOfficerUserId { get; set; }

        [ForeignKey(nameof(PreviousOfficerUserId))]
        public User? PreviousOfficerUser { get; set; }

        [Column("new_officer_user_id")]
        public Guid NewOfficerUserId { get; set; }

        [ForeignKey(nameof(NewOfficerUserId))]
        public User NewOfficerUser { get; set; } = null!;

        [Column("appointed_by_user_id")]
        public Guid AppointedByUserId { get; set; }

        [ForeignKey(nameof(AppointedByUserId))]
        public User AppointedByUser { get; set; } = null!;

        [Column("appointment_status")]
        [MaxLength(20)]
        public string AppointmentStatus { get; set; } = "Active";

        [Column("effective_from_utc")]
        public DateTime EffectiveFromUtc { get; set; } = DateTime.UtcNow;

        [Column("effective_to_utc")]
        public DateTime? EffectiveToUtc { get; set; }

        [Column("reason")]
        public string Reason { get; set; } = string.Empty;

        [Column("termination_reason")]
        public string? TerminationReason { get; set; }

        [Column("task_handover_summary", TypeName = "jsonb")]
        public string? TaskHandoverSummary { get; set; }

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("iso_standards")]
    public class IsoStandard
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("code")]
        [MaxLength(50)]
        public string Code { get; set; } = string.Empty;

        [Column("title_ar")]
        [MaxLength(255)]
        public string TitleAr { get; set; } = string.Empty;

        [Column("title_en")]
        [MaxLength(255)]
        public string TitleEn { get; set; } = string.Empty;

        [Column("version_year")]
        public int VersionYear { get; set; }

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        public ICollection<IsoClause> Clauses { get; set; } = new List<IsoClause>();
    }

    [Table("iso_clauses")]
    public class IsoClause
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("iso_standard_id")]
        public Guid IsoStandardId { get; set; }

        [ForeignKey(nameof(IsoStandardId))]
        public IsoStandard IsoStandard { get; set; } = null!;

        [Column("clause_number")]
        [MaxLength(50)]
        public string ClauseNumber { get; set; } = string.Empty;

        [Column("title_ar")]
        [MaxLength(255)]
        public string TitleAr { get; set; } = string.Empty;

        [Column("title_en")]
        [MaxLength(255)]
        public string TitleEn { get; set; } = string.Empty;

        [Column("parent_clause_id")]
        public Guid? ParentClauseId { get; set; }

        public ICollection<IsoRequirement> Requirements { get; set; } = new List<IsoRequirement>();
    }

    [Table("iso_requirements")]
    public class IsoRequirement
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("iso_clause_id")]
        public Guid IsoClauseId { get; set; }

        [ForeignKey(nameof(IsoClauseId))]
        public IsoClause IsoClause { get; set; } = null!;

        [Column("requirement_code")]
        [MaxLength(50)]
        public string RequirementCode { get; set; } = string.Empty;

        [Column("description_ar")]
        public string DescriptionAr { get; set; } = string.Empty;

        [Column("description_en")]
        public string DescriptionEn { get; set; } = string.Empty;

        [Column("is_mandatory")]
        public bool IsMandatory { get; set; } = true;

        [Column("default_evidence_guidance")]
        public string? DefaultEvidenceGuidance { get; set; }
    }

    [Table("audit_cycles")]
    public class AuditCycle
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("code")]
        [MaxLength(50)]
        public string Code { get; set; } = string.Empty;

        [Column("name_ar")]
        [MaxLength(255)]
        public string NameAr { get; set; } = string.Empty;

        [Column("name_en")]
        [MaxLength(255)]
        public string NameEn { get; set; } = string.Empty;

        [Column("start_date")]
        public DateTime StartDate { get; set; }

        [Column("end_date")]
        public DateTime EndDate { get; set; }

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("audits")]
    public class Audit
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_cycle_id")]
        public Guid? AuditCycleId { get; set; }

        [ForeignKey(nameof(AuditCycleId))]
        public AuditCycle? AuditCycle { get; set; }

        [Column("organizational_unit_id")]
        public Guid OrganizationalUnitId { get; set; }

        [ForeignKey(nameof(OrganizationalUnitId))]
        public OrganizationalUnit OrganizationalUnit { get; set; } = null!;

        [Column("iso_standard_id")]
        public Guid IsoStandardId { get; set; }

        [ForeignKey(nameof(IsoStandardId))]
        public IsoStandard IsoStandard { get; set; } = null!;

        [Column("institutional_checklist_id")]
        public Guid? InstitutionalChecklistId { get; set; }

        [ForeignKey(nameof(InstitutionalChecklistId))]
        public InstitutionalChecklist? InstitutionalChecklist { get; set; }

        [Column("current_status")]
        [MaxLength(50)]
        public string CurrentStatus { get; set; } = "Draft";

        [Column("start_date")]
        public DateTime StartDate { get; set; }

        [Column("end_date")]
        public DateTime EndDate { get; set; }

        [Column("lead_auditor_user_id")]
        public Guid? LeadAuditorUserId { get; set; }

        [ForeignKey(nameof(LeadAuditorUserId))]
        public User? LeadAuditorUser { get; set; }

        [Column("previous_audit_id")]
        public Guid? PreviousAuditId { get; set; }

        [Column("closure_summary")]
        public string? ClosureSummary { get; set; }

        [Column("final_compliance_rating")]
        [MaxLength(50)]
        public string? FinalComplianceRating { get; set; }

        [Column("closed_at_utc")]
        public DateTime? ClosedAtUtc { get; set; }

        [Column("closed_by_user_id")]
        public Guid? ClosedByUserId { get; set; }

        [ForeignKey(nameof(ClosedByUserId))]
        public User? ClosedByUser { get; set; }

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public ICollection<WorkflowTransition> Transitions { get; set; } = new List<WorkflowTransition>();
        public ICollection<AuditFinding> Findings { get; set; } = new List<AuditFinding>();
        public ICollection<EvidenceRequirementMapping> RequirementMappings { get; set; } = new List<EvidenceRequirementMapping>();
        public ICollection<AuditScopeClassification> ScopeClassifications { get; set; } = new List<AuditScopeClassification>();
        public ICollection<AuditScopeExemption> ScopeExemptions { get; set; } = new List<AuditScopeExemption>();
        public AuditScopeSnapshot? ScopeSnapshot { get; set; }
        public OfficialAuditReport? OfficialReport { get; set; }
        public ICollection<QualityPolicyAuditLink> PolicyLinks { get; set; } = new List<QualityPolicyAuditLink>();
        public ICollection<AiAnalysisRun> AiAnalysisRuns { get; set; } = new List<AiAnalysisRun>();
    }

    [Table("workflow_transitions")]
    public class WorkflowTransition
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("from_status")]
        [MaxLength(50)]
        public string FromStatus { get; set; } = string.Empty;

        [Column("to_status")]
        [MaxLength(50)]
        public string ToStatus { get; set; } = string.Empty;

        [Column("triggered_by_user_id")]
        public Guid TriggeredByUserId { get; set; }

        [ForeignKey(nameof(TriggeredByUserId))]
        public User TriggeredByUser { get; set; } = null!;

        [Column("transitioned_at_utc")]
        public DateTime TransitionedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("reason")]
        public string Reason { get; set; } = string.Empty;

        [Column("idempotency_key")]
        [MaxLength(100)]
        public string IdempotencyKey { get; set; } = string.Empty;

        [Column("metadata", TypeName = "jsonb")]
        public string? Metadata { get; set; }
    }

    [Table("evidence_documents")]
    public class EvidenceDocument
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("organizational_unit_id")]
        public Guid OrganizationalUnitId { get; set; }

        [ForeignKey(nameof(OrganizationalUnitId))]
        public OrganizationalUnit OrganizationalUnit { get; set; } = null!;

        [Column("document_code")]
        [MaxLength(100)]
        public string DocumentCode { get; set; } = string.Empty;

        [Column("title")]
        [MaxLength(255)]
        public string Title { get; set; } = string.Empty;

        [Column("category")]
        [MaxLength(100)]
        public string Category { get; set; } = string.Empty;

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public ICollection<EvidenceVersion> Versions { get; set; } = new List<EvidenceVersion>();
    }

    [Table("evidence_versions")]
    public class EvidenceVersion
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("evidence_document_id")]
        public Guid EvidenceDocumentId { get; set; }

        [ForeignKey(nameof(EvidenceDocumentId))]
        public EvidenceDocument EvidenceDocument { get; set; } = null!;

        [Column("version_number")]
        public int VersionNumber { get; set; }

        [Column("sha256_hash")]
        [MaxLength(64)]
        public string Sha256Hash { get; set; } = string.Empty;

        [Column("storage_path")]
        [MaxLength(500)]
        public string StoragePath { get; set; } = string.Empty;

        [Column("file_size_bytes")]
        public long FileSizeBytes { get; set; }

        [Column("mime_type")]
        [MaxLength(100)]
        public string MimeType { get; set; } = string.Empty;

        [Column("uploaded_by_user_id")]
        public Guid UploadedByUserId { get; set; }

        [ForeignKey(nameof(UploadedByUserId))]
        public User UploadedByUser { get; set; } = null!;

        [Column("uploaded_at_utc")]
        public DateTime UploadedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("revision_reason")]
        public string RevisionReason { get; set; } = string.Empty;

        [Column("technical_validation_status")]
        [MaxLength(50)]
        public string TechnicalValidationStatus { get; set; } = "PendingValidation";

        [Column("file_security_scan_status")]
        [MaxLength(50)]
        public string FileSecurityScanStatus { get; set; } = "PendingScan";

        [Column("lifecycle_status")]
        [MaxLength(50)]
        public string LifecycleStatus { get; set; } = "Active";

        [Column("superseded_by_version_id")]
        public Guid? SupersededByVersionId { get; set; }

        [ForeignKey(nameof(SupersededByVersionId))]
        public EvidenceVersion? SupersededByVersion { get; set; }

        [Column("validation_scanned_at_utc")]
        public DateTime? ValidationScannedAtUtc { get; set; }

        [Column("security_scanned_at_utc")]
        public DateTime? SecurityScannedAtUtc { get; set; }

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

        [Column("validation_notes")]
        public string? ValidationNotes { get; set; }

        [Column("audit_id")]
        public Guid? AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit? Audit { get; set; }
    }

    [Table("evidence_requirement_mappings")]
    public class EvidenceRequirementMapping
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("iso_requirement_id")]
        public Guid IsoRequirementId { get; set; }

        [ForeignKey(nameof(IsoRequirementId))]
        public IsoRequirement IsoRequirement { get; set; } = null!;

        [Column("evidence_version_id")]
        public Guid EvidenceVersionId { get; set; }

        [ForeignKey(nameof(EvidenceVersionId))]
        public EvidenceVersion EvidenceVersion { get; set; } = null!;

        [Column("sufficiency_status")]
        [MaxLength(50)]
        public string SufficiencyStatus { get; set; } = "NotEvaluated";

        [Column("mapping_operational_status")]
        [MaxLength(50)]
        public string MappingOperationalStatus { get; set; } = "Active";

        [Column("status_reason")]
        [MaxLength(500)]
        public string? StatusReason { get; set; }

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        [Column("reviewed_by_user_id")]
        public Guid? ReviewedByUserId { get; set; }

        [ForeignKey(nameof(ReviewedByUserId))]
        public User? ReviewedByUser { get; set; }

        [Column("reviewed_at_utc")]
        public DateTime? ReviewedAtUtc { get; set; }

        [Column("auditor_comments")]
        public string? AuditorComments { get; set; }

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("audit_findings")]
    public class AuditFinding
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("iso_requirement_id")]
        public Guid? IsoRequirementId { get; set; }

        [ForeignKey(nameof(IsoRequirementId))]
        public IsoRequirement? IsoRequirement { get; set; }

        [Column("checklist_question_id")]
        public Guid? ChecklistQuestionId { get; set; }

        [ForeignKey(nameof(ChecklistQuestionId))]
        public InstitutionalChecklistQuestion? ChecklistQuestion { get; set; }

        [Column("finding_type")]
        [MaxLength(50)]
        public string FindingType { get; set; } = string.Empty;

        [Column("description")]
        public string Description { get; set; } = string.Empty;

        [Column("logged_by_user_id")]
        public Guid LoggedByUserId { get; set; }

        [ForeignKey(nameof(LoggedByUserId))]
        public User LoggedByUser { get; set; } = null!;

        [Column("logged_at_utc")]
        public DateTime LoggedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("status")]
        [MaxLength(50)]
        public string Status { get; set; } = "Open";

        [Column("response_due_date")]
        public DateTime ResponseDueDate { get; set; }

        [Column("corrective_action_response")]
        public string? CorrectiveActionResponse { get; set; }

        [Column("response_submitted_by")]
        public Guid? ResponseSubmittedBy { get; set; }

        [Column("response_submitted_at_utc")]
        public DateTime? ResponseSubmittedAtUtc { get; set; }

        [Column("closed_by_user_id")]
        public Guid? ClosedByUserId { get; set; }

        [Column("closed_at_utc")]
        public DateTime? ClosedAtUtc { get; set; }

        public ICollection<AuditFindingActionEvent> ActionEvents { get; set; } = new List<AuditFindingActionEvent>();
        public AuditFindingActionProjection? ActionProjection { get; set; }
    }

    [Table("audit_scope_classifications")]
    public class AuditScopeClassification
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("iso_requirement_id")]
        public Guid IsoRequirementId { get; set; }

        [ForeignKey(nameof(IsoRequirementId))]
        public IsoRequirement IsoRequirement { get; set; } = null!;

        [Column("requirement_code")]
        [MaxLength(50)]
        public string RequirementCode { get; set; } = string.Empty;

        [Column("applicability_status")]
        [MaxLength(50)]
        public string ApplicabilityStatus { get; set; } = "NotClassified";

        [Column("non_applicability_justification")]
        public string? NonApplicabilityJustification { get; set; }

        [Column("classified_by_user_id")]
        public Guid ClassifiedByUserId { get; set; }

        [ForeignKey(nameof(ClassifiedByUserId))]
        public User ClassifiedByUser { get; set; } = null!;

        [Column("classified_at_utc")]
        public DateTime ClassifiedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("audit_scope_exemptions")]
    public class AuditScopeExemption
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("decree_reference")]
        [MaxLength(200)]
        public string DecreeReference { get; set; } = string.Empty;

        [Column("justification")]
        public string Justification { get; set; } = string.Empty;

        [Column("authorized_by_user_id")]
        public Guid AuthorizedByUserId { get; set; }

        [ForeignKey(nameof(AuthorizedByUserId))]
        public User AuthorizedByUser { get; set; } = null!;

        [Column("authorized_at_utc")]
        public DateTime AuthorizedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("catalog_ratifications")]
    public class CatalogRatification
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("iso_standard_id")]
        public Guid IsoStandardId { get; set; }

        [ForeignKey(nameof(IsoStandardId))]
        public IsoStandard IsoStandard { get; set; } = null!;

        [Column("ratification_status")]
        [MaxLength(50)]
        public string RatificationStatus { get; set; } = "PendingRatification";

        [Column("ratification_decree_ref")]
        [MaxLength(200)]
        public string RatificationDecreeRef { get; set; } = string.Empty;

        [Column("catalog_sha256_fingerprint")]
        [MaxLength(64)]
        public string CatalogSha256Fingerprint { get; set; } = string.Empty;

        [Column("ratified_by_user_id")]
        public Guid RatifiedByUserId { get; set; }

        [ForeignKey(nameof(RatifiedByUserId))]
        public User RatifiedByUser { get; set; } = null!;

        [Column("ratified_at_utc")]
        public DateTime RatifiedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("audit_finding_action_events")]
    public class AuditFindingActionEvent
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("finding_id")]
        public Guid FindingId { get; set; }

        [ForeignKey(nameof(FindingId))]
        public AuditFinding Finding { get; set; } = null!;

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("sequence_number")]
        public int SequenceNumber { get; set; }

        [Column("event_type")]
        [MaxLength(100)]
        public string EventType { get; set; } = string.Empty;

        [Column("actor_user_id")]
        public Guid ActorUserId { get; set; }

        [ForeignKey(nameof(ActorUserId))]
        public User ActorUser { get; set; } = null!;

        [Column("occurred_at_utc")]
        public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;

        [Column("idempotency_key")]
        [MaxLength(100)]
        public string IdempotencyKey { get; set; } = string.Empty;

        [Column("payload", TypeName = "jsonb")]
        public string Payload { get; set; } = "{}";
    }

    [Table("audit_finding_action_projections")]
    public class AuditFindingActionProjection
    {
        [Key]
        [Column("finding_id")]
        public Guid FindingId { get; set; }

        [ForeignKey(nameof(FindingId))]
        public AuditFinding Finding { get; set; } = null!;

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("current_action_state")]
        [MaxLength(50)]
        public string CurrentActionState { get; set; } = "NotAssigned";

        [Column("assigned_to_user_id")]
        public Guid? AssignedToUserId { get; set; }

        [ForeignKey(nameof(AssignedToUserId))]
        public User? AssignedToUser { get; set; }

        [Column("latest_sequence_number")]
        public int LatestSequenceNumber { get; set; }

        [Column("last_event_id")]
        public Guid? LastEventId { get; set; }

        [Column("updated_at_utc")]
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("audit_scope_snapshots")]
    public class AuditScopeSnapshot
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("iso_standard_id")]
        public Guid IsoStandardId { get; set; }

        [ForeignKey(nameof(IsoStandardId))]
        public IsoStandard IsoStandard { get; set; } = null!;

        [Column("catalog_sha256_fingerprint")]
        [MaxLength(64)]
        public string CatalogSha256Fingerprint { get; set; } = string.Empty;

        [Column("scope_snapshot_sha256")]
        [MaxLength(64)]
        public string ScopeSnapshotSha256 { get; set; } = string.Empty;

        [Column("total_requirements_count")]
        public int TotalRequirementsCount { get; set; }

        [Column("applicable_count")]
        public int ApplicableCount { get; set; }

        [Column("not_applicable_count")]
        public int NotApplicableCount { get; set; }

        [Column("snapshot_payload", TypeName = "jsonb")]
        public string SnapshotPayloadJson { get; set; } = "[]";

        [Column("ratification_notes")]
        public string? RatificationNotes { get; set; }

        [Column("ratified_by_user_id")]
        public Guid RatifiedByUserId { get; set; }

        [ForeignKey(nameof(RatifiedByUserId))]
        public User RatifiedByUser { get; set; } = null!;

        [Column("ratified_at_utc")]
        public DateTime RatifiedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("quality_policies")]
    public class QualityPolicy
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("policy_code")]
        [MaxLength(100)]
        public string PolicyCode { get; set; } = string.Empty;

        [Column("organizational_unit_id")]
        public Guid OrganizationalUnitId { get; set; }

        [ForeignKey(nameof(OrganizationalUnitId))]
        public OrganizationalUnit OrganizationalUnit { get; set; } = null!;

        [Column("unit_code")]
        [MaxLength(50)]
        public string UnitCode { get; set; } = "HEALTH_CENTER";

        [Column("category")]
        [MaxLength(100)]
        public string Category { get; set; } = "QualityPolicy";

        [Column("status")]
        [MaxLength(50)]
        public string Status { get; set; } = "Draft";

        [Column("owner_name_ar")]
        [MaxLength(200)]
        public string OwnerNameAr { get; set; } = string.Empty;

        [Column("owner_name_en")]
        [MaxLength(200)]
        public string OwnerNameEn { get; set; } = string.Empty;

        [Column("current_version_number")]
        public int CurrentVersionNumber { get; set; } = 1;

        [Column("current_version_id")]
        public Guid? CurrentVersionId { get; set; }

        [Column("created_by_user_id")]
        public Guid CreatedByUserId { get; set; }

        [ForeignKey(nameof(CreatedByUserId))]
        public User CreatedByUser { get; set; } = null!;

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("updated_by_user_id")]
        public Guid? UpdatedByUserId { get; set; }

        [ForeignKey(nameof(UpdatedByUserId))]
        public User? UpdatedByUser { get; set; }

        [Column("updated_at_utc")]
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("archived_by_user_id")]
        public Guid? ArchivedByUserId { get; set; }

        [ForeignKey(nameof(ArchivedByUserId))]
        public User? ArchivedByUser { get; set; }

        [Column("archived_at_utc")]
        public DateTime? ArchivedAtUtc { get; set; }

        [Column("archive_reason")]
        [MaxLength(500)]
        public string? ArchiveReason { get; set; }

        public ICollection<QualityPolicyVersion> Versions { get; set; } = new List<QualityPolicyVersion>();
        public ICollection<QualityPolicyRequirementLink> RequirementLinks { get; set; } = new List<QualityPolicyRequirementLink>();
        public ICollection<QualityPolicyAuditLink> AuditLinks { get; set; } = new List<QualityPolicyAuditLink>();
    }

    [Table("quality_policy_versions")]
    public class QualityPolicyVersion
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("quality_policy_id")]
        public Guid QualityPolicyId { get; set; }

        [ForeignKey(nameof(QualityPolicyId))]
        public QualityPolicy QualityPolicy { get; set; } = null!;

        [Column("version_number")]
        public int VersionNumber { get; set; }

        [Column("version_label")]
        [MaxLength(50)]
        public string VersionLabel { get; set; } = "1.0";

        [Column("title_ar")]
        [MaxLength(300)]
        public string TitleAr { get; set; } = string.Empty;

        [Column("title_en")]
        [MaxLength(300)]
        public string TitleEn { get; set; } = string.Empty;

        [Column("summary_ar")]
        public string SummaryAr { get; set; } = string.Empty;

        [Column("summary_en")]
        public string SummaryEn { get; set; } = string.Empty;

        [Column("iso_clause_reference")]
        [MaxLength(150)]
        public string? IsoClauseReference { get; set; }

        [Column("lifecycle_status")]
        [MaxLength(50)]
        public string LifecycleStatus { get; set; } = "Draft";

        [Column("superseded_by_version_id")]
        public Guid? SupersededByVersionId { get; set; }

        [ForeignKey(nameof(SupersededByVersionId))]
        public QualityPolicyVersion? SupersededByVersion { get; set; }

        [Column("superseded_at_utc")]
        public DateTime? SupersededAtUtc { get; set; }

        [Column("effective_date")]
        public DateTime? EffectiveDate { get; set; }

        [Column("review_due_date")]
        public DateTime? ReviewDueDate { get; set; }

        [Column("document_reference")]
        [MaxLength(500)]
        public string? DocumentReference { get; set; }

        [Column("original_file_name")]
        [MaxLength(255)]
        public string? OriginalFileName { get; set; }

        [Column("mime_type")]
        [MaxLength(150)]
        public string? MimeType { get; set; }

        [Column("file_size_bytes")]
        public long? FileSizeBytes { get; set; }

        [Column("sha256_hash")]
        [MaxLength(64)]
        public string? Sha256Hash { get; set; }

        [Column("storage_path")]
        [MaxLength(500)]
        public string? StoragePath { get; set; }

        [Column("change_notes")]
        [MaxLength(500)]
        public string? ChangeNotes { get; set; }

        [Column("created_by_user_id")]
        public Guid CreatedByUserId { get; set; }

        [ForeignKey(nameof(CreatedByUserId))]
        public User CreatedByUser { get; set; } = null!;

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("quality_policy_requirement_links")]
    public class QualityPolicyRequirementLink
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("quality_policy_id")]
        public Guid QualityPolicyId { get; set; }

        [ForeignKey(nameof(QualityPolicyId))]
        public QualityPolicy QualityPolicy { get; set; } = null!;

        [Column("iso_requirement_id")]
        public Guid IsoRequirementId { get; set; }

        [ForeignKey(nameof(IsoRequirementId))]
        public IsoRequirement IsoRequirement { get; set; } = null!;

        [Column("notes")]
        [MaxLength(500)]
        public string? Notes { get; set; }

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        [Column("linked_by_user_id")]
        public Guid LinkedByUserId { get; set; }

        [ForeignKey(nameof(LinkedByUserId))]
        public User LinkedByUser { get; set; } = null!;

        [Column("linked_at_utc")]
        public DateTime LinkedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("quality_policy_audit_links")]
    public class QualityPolicyAuditLink
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("quality_policy_id")]
        public Guid QualityPolicyId { get; set; }

        [ForeignKey(nameof(QualityPolicyId))]
        public QualityPolicy QualityPolicy { get; set; } = null!;

        [Column("quality_policy_version_id")]
        public Guid? QualityPolicyVersionId { get; set; }

        [ForeignKey(nameof(QualityPolicyVersionId))]
        public QualityPolicyVersion? QualityPolicyVersion { get; set; }

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("notes")]
        [MaxLength(500)]
        public string? Notes { get; set; }

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        [Column("linked_by_user_id")]
        public Guid LinkedByUserId { get; set; }

        [ForeignKey(nameof(LinkedByUserId))]
        public User LinkedByUser { get; set; } = null!;

        [Column("linked_at_utc")]
        public DateTime LinkedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("official_audit_reports")]
    public class OfficialAuditReport
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("report_number")]
        [MaxLength(100)]
        public string ReportNumber { get; set; } = string.Empty;

        [Column("audit_type")]
        [MaxLength(50)]
        public string AuditType { get; set; } = "Periodic";

        [Column("report_status")]
        [MaxLength(50)]
        public string ReportStatus { get; set; } = "DraftPreview";

        [Column("compliance_level_ar")]
        [MaxLength(150)]
        public string ComplianceLevelAr { get; set; } = "غير محدد";

        [Column("compliance_level_en")]
        [MaxLength(150)]
        public string ComplianceLevelEn { get; set; } = "Unspecified";

        [Column("institutional_rating_ar")]
        [MaxLength(50)]
        public string? InstitutionalRatingAr { get; set; }

        [Column("institutional_rating_en")]
        [MaxLength(50)]
        public string? InstitutionalRatingEn { get; set; }

        [Column("checklist_id")]
        public Guid? ChecklistId { get; set; }

        [ForeignKey(nameof(ChecklistId))]
        public InstitutionalChecklist? Checklist { get; set; }

        [Column("checklist_version")]
        [MaxLength(50)]
        public string? ChecklistVersion { get; set; }

        [Column("compliance_percentage")]
        public double? CompliancePercentage { get; set; }

        [Column("risk_level_ar")]
        [MaxLength(150)]
        public string RiskLevelAr { get; set; } = "غير محدد";

        [Column("risk_level_en")]
        [MaxLength(150)]
        public string RiskLevelEn { get; set; } = "Unspecified";

        [Column("conclusion_summary_ar")]
        public string? ConclusionSummaryAr { get; set; }

        [Column("conclusion_summary_en")]
        public string? ConclusionSummaryEn { get; set; }

        [Column("auditor_signoff_name")]
        [MaxLength(200)]
        public string? AuditorSignOffName { get; set; }

        [Column("team_lead_signoff_name")]
        [MaxLength(200)]
        public string? TeamLeadSignOffName { get; set; }

        [Column("entity_representative_signoff_name")]
        [MaxLength(200)]
        public string? EntityRepresentativeSignOffName { get; set; }

        [Column("finalized_by_user_id")]
        public Guid? FinalizedByUserId { get; set; }

        [ForeignKey(nameof(FinalizedByUserId))]
        public User? FinalizedByUser { get; set; }

        [Column("finalized_at_utc")]
        public DateTime? FinalizedAtUtc { get; set; }

        [Column("content_sha256")]
        [MaxLength(64)]
        public string ContentSha256 { get; set; } = string.Empty;

        [Column("snapshot_payload", TypeName = "jsonb")]
        public string SnapshotPayloadJson { get; set; } = "{}";

        [Column("authorization_gate_id")]
        public Guid? AuthorizationGateId { get; set; }

        [Column("authorization_status_snapshot")]
        [MaxLength(50)]
        public string? AuthorizationStatusSnapshot { get; set; }

        [Column("authorization_ref_snapshot")]
        [MaxLength(150)]
        public string? AuthorizationRefSnapshot { get; set; }

        [Column("authorization_cycle_snapshot")]
        [MaxLength(80)]
        public string? AuthorizationCycleSnapshot { get; set; }

        [Column("authorization_unit_snapshot")]
        [MaxLength(50)]
        public string? AuthorizationUnitSnapshot { get; set; }

        [Column("authorization_provenance_snapshot")]
        [MaxLength(60)]
        public string? AuthorizationProvenanceSnapshot { get; set; }

        [Column("authorization_issuing_authority_snapshot")]
        [MaxLength(250)]
        public string? AuthorizationIssuingAuthoritySnapshot { get; set; }

        [Column("authorization_doc_title_snapshot")]
        [MaxLength(300)]
        public string? AuthorizationDocTitleSnapshot { get; set; }

        [Column("authorization_source_doc_id_snapshot")]
        [MaxLength(150)]
        public string? AuthorizationSourceDocIdSnapshot { get; set; }

        [Column("authorization_source_sha256_snapshot")]
        [MaxLength(64)]
        public string? AuthorizationSourceSha256Snapshot { get; set; }

        [Column("authorization_attested_at_snapshot")]
        public DateTime? AuthorizationAttestedAtSnapshot { get; set; }

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("updated_at_utc")]
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    // -------------------------------------------------------------------------
    // DEV-06: AI Advisory Traceability & Quality Manager Review Governance
    // -------------------------------------------------------------------------

    [Table("ai_analysis_runs")]
    public class AiAnalysisRun
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("run_number")]
        public int RunNumber { get; set; }

        [Column("session_id")]
        [MaxLength(120)]
        public string SessionId { get; set; } = string.Empty;

        [Column("correlation_id")]
        [MaxLength(128)]
        public string CorrelationId { get; set; } = string.Empty;

        [Column("requested_by_user_id")]
        public Guid RequestedByUserId { get; set; }

        [ForeignKey(nameof(RequestedByUserId))]
        public User RequestedByUser { get; set; } = null!;

        [Column("requested_at_utc")]
        public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;

        [Column("completed_at_utc")]
        public DateTime? CompletedAtUtc { get; set; }

        [Column("execution_status")]
        [MaxLength(60)]
        public string ExecutionStatus { get; set; } = "RUNNING";

        [Column("advisory_only")]
        public bool AdvisoryOnly { get; set; } = true;

        [Column("degraded_mode")]
        public bool DegradedMode { get; set; } = true;

        [Column("used_llm_inference")]
        public bool UsedLlmInference { get; set; }

        [Column("configured_model")]
        [MaxLength(120)]
        public string? ConfiguredModel { get; set; }

        [Column("used_model_names_json", TypeName = "jsonb")]
        public string UsedModelNamesJson { get; set; } = "[]";

        [Column("scope_snapshot_sha256")]
        [MaxLength(64)]
        public string? ScopeSnapshotSha256 { get; set; }

        [Column("policy_context_json", TypeName = "jsonb")]
        public string PolicyContextJson { get; set; } = "[]";

        [Column("evaluated_evidence_version_ids_json", TypeName = "jsonb")]
        public string EvaluatedEvidenceVersionIdsJson { get; set; } = "[]";

        [Column("epistemic_summary_json", TypeName = "jsonb")]
        public string? EpistemicSummaryJson { get; set; }

        [Column("summary_by_category_json", TypeName = "jsonb")]
        public string SummaryByCategoryJson { get; set; } = "{}";

        [Column("extraction_warnings_json", TypeName = "jsonb")]
        public string ExtractionWarningsJson { get; set; } = "[]";

        [Column("agent_errors_json", TypeName = "jsonb")]
        public string AgentErrorsJson { get; set; } = "[]";

        [Column("agent_errors_count")]
        public int AgentErrorsCount { get; set; }

        [Column("findings_count")]
        public int FindingsCount { get; set; }

        [Column("traces_count")]
        public int TracesCount { get; set; }

        [Column("advisory_notice")]
        public string AdvisoryNotice { get; set; } = string.Empty;

        [Column("error_code")]
        [MaxLength(80)]
        public string? ErrorCode { get; set; }

        [Column("error_message")]
        public string? ErrorMessage { get; set; }

        [Column("python_service_url")]
        [MaxLength(255)]
        public string PythonServiceUrl { get; set; } = string.Empty;

        [Column("duration_ms")]
        public double? DurationMs { get; set; }

        public ICollection<AiAnalysisRunEvidenceVersion> EvidenceVersions { get; set; } = new List<AiAnalysisRunEvidenceVersion>();
        public ICollection<AiFindingDraft> Drafts { get; set; } = new List<AiFindingDraft>();
        public ICollection<AiAgentTrace> Traces { get; set; } = new List<AiAgentTrace>();
        public ICollection<AiDraftReviewDecision> ReviewDecisions { get; set; } = new List<AiDraftReviewDecision>();
    }

    [Table("ai_analysis_run_evidence_versions")]
    public class AiAnalysisRunEvidenceVersion
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("run_id")]
        public Guid RunId { get; set; }

        [ForeignKey(nameof(RunId))]
        public AiAnalysisRun Run { get; set; } = null!;

        [Column("evidence_version_id")]
        public Guid EvidenceVersionId { get; set; }

        [ForeignKey(nameof(EvidenceVersionId))]
        public EvidenceVersion EvidenceVersion { get; set; } = null!;

        [Column("evidence_document_id")]
        public Guid EvidenceDocumentId { get; set; }

        [ForeignKey(nameof(EvidenceDocumentId))]
        public EvidenceDocument EvidenceDocument { get; set; } = null!;

        [Column("version_number")]
        public int VersionNumber { get; set; }

        [Column("document_code")]
        [MaxLength(100)]
        public string DocumentCode { get; set; } = string.Empty;

        [Column("original_file_name")]
        [MaxLength(255)]
        public string OriginalFileName { get; set; } = string.Empty;

        [Column("sha256_hash")]
        [MaxLength(64)]
        public string Sha256Hash { get; set; } = string.Empty;

        [Column("transmission_mode")]
        [MaxLength(50)]
        public string TransmissionMode { get; set; } = "MetadataOnly";

        [Column("extraction_note")]
        [MaxLength(500)]
        public string? ExtractionNote { get; set; }

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("ai_finding_drafts")]
    public class AiFindingDraft
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("run_id")]
        public Guid RunId { get; set; }

        [ForeignKey(nameof(RunId))]
        public AiAnalysisRun Run { get; set; } = null!;

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("iso_requirement_id")]
        public Guid? IsoRequirementId { get; set; }

        [ForeignKey(nameof(IsoRequirementId))]
        public IsoRequirement? IsoRequirement { get; set; }

        [Column("criterion_code")]
        [MaxLength(120)]
        public string CriterionCode { get; set; } = string.Empty;

        [Column("item_code")]
        [MaxLength(120)]
        public string ItemCode { get; set; } = string.Empty;

        [Column("clause_number")]
        [MaxLength(100)]
        public string ClauseNumber { get; set; } = string.Empty;

        [Column("criteria_text")]
        public string CriteriaText { get; set; } = string.Empty;

        [Column("advisory_only")]
        public bool AdvisoryOnly { get; set; } = true;

        [Column("ai_conclusion_category")]
        [MaxLength(80)]
        public string AiConclusionCategory { get; set; } = string.Empty;

        [Column("ai_summary_ar")]
        public string AiSummaryAr { get; set; } = string.Empty;

        [Column("ai_rationale_ar")]
        public string AiRationaleAr { get; set; } = string.Empty;

        [Column("adequacy_status")]
        [MaxLength(80)]
        public string? AdequacyStatus { get; set; }

        [Column("candidate_similarity_score")]
        public double CandidateSimilarityScore { get; set; }

        [Column("critic_verdict")]
        [MaxLength(80)]
        public string? CriticVerdict { get; set; }

        [Column("critic_notes")]
        public string? CriticNotes { get; set; }

        [Column("cited_locators_json", TypeName = "jsonb")]
        public string CitedLocatorsJson { get; set; } = "[]";

        [Column("absence_provenance_json", TypeName = "jsonb")]
        public string? AbsenceProvenanceJson { get; set; }

        [Column("epistemic_breakdown_json", TypeName = "jsonb")]
        public string? EpistemicBreakdownJson { get; set; }

        [Column("used_model_names_json", TypeName = "jsonb")]
        public string UsedModelNamesJson { get; set; } = "[]";

        [Column("review_state")]
        [MaxLength(60)]
        public string ReviewState { get; set; } = "ProposedByAi";

        [Column("qm_final_category")]
        [MaxLength(80)]
        public string? QmFinalCategory { get; set; }

        [Column("qm_edited_summary_ar")]
        public string? QmEditedSummaryAr { get; set; }

        [Column("qm_decision_reason")]
        public string? QmDecisionReason { get; set; }

        [Column("qm_decided_by_user_id")]
        public Guid? QmDecidedByUserId { get; set; }

        [ForeignKey(nameof(QmDecidedByUserId))]
        public User? QmDecidedByUser { get; set; }

        [Column("qm_decided_at_utc")]
        public DateTime? QmDecidedAtUtc { get; set; }

        [Column("promoted_finding_id")]
        public Guid? PromotedFindingId { get; set; }

        [ForeignKey(nameof(PromotedFindingId))]
        public AuditFinding? PromotedFinding { get; set; }

        [Column("promoted_at_utc")]
        public DateTime? PromotedAtUtc { get; set; }

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public ICollection<AiDraftReviewDecision> ReviewDecisions { get; set; } = new List<AiDraftReviewDecision>();
    }

    [Table("ai_agent_traces")]
    public class AiAgentTrace
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("run_id")]
        public Guid RunId { get; set; }

        [ForeignKey(nameof(RunId))]
        public AiAnalysisRun Run { get; set; } = null!;

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("sequence_number")]
        public int SequenceNumber { get; set; }

        [Column("trace_id")]
        [MaxLength(120)]
        public string TraceId { get; set; } = string.Empty;

        [Column("criterion_id")]
        [MaxLength(120)]
        public string CriterionId { get; set; } = string.Empty;

        [Column("agent_role")]
        [MaxLength(80)]
        public string AgentRole { get; set; } = string.Empty;

        [Column("agent_status")]
        [MaxLength(60)]
        public string AgentStatus { get; set; } = string.Empty;

        [Column("model_name")]
        [MaxLength(120)]
        public string? ModelName { get; set; }

        [Column("execution_time_ms")]
        public double ExecutionTimeMs { get; set; }

        [Column("input_summary")]
        public string InputSummary { get; set; } = string.Empty;

        [Column("output_summary")]
        public string OutputSummary { get; set; } = string.Empty;

        [Column("critic_verdict")]
        [MaxLength(80)]
        public string? CriticVerdict { get; set; }

        [Column("critic_notes")]
        public string? CriticNotes { get; set; }

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("ai_draft_review_decisions")]
    public class AiDraftReviewDecision
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("draft_id")]
        public Guid DraftId { get; set; }

        [ForeignKey(nameof(DraftId))]
        public AiFindingDraft Draft { get; set; } = null!;

        [Column("run_id")]
        public Guid RunId { get; set; }

        [ForeignKey(nameof(RunId))]
        public AiAnalysisRun Run { get; set; } = null!;

        [Column("audit_id")]
        public Guid AuditId { get; set; }

        [ForeignKey(nameof(AuditId))]
        public Audit Audit { get; set; } = null!;

        [Column("sequence_number")]
        public int SequenceNumber { get; set; }

        [Column("decision_action")]
        [MaxLength(60)]
        public string DecisionAction { get; set; } = string.Empty;

        [Column("previous_review_state")]
        [MaxLength(60)]
        public string PreviousReviewState { get; set; } = string.Empty;

        [Column("new_review_state")]
        [MaxLength(60)]
        public string NewReviewState { get; set; } = string.Empty;

        [Column("ai_original_category")]
        [MaxLength(80)]
        public string AiOriginalCategory { get; set; } = string.Empty;

        [Column("qm_selected_category")]
        [MaxLength(80)]
        public string? QmSelectedCategory { get; set; }

        [Column("edited_summary_ar")]
        public string? EditedSummaryAr { get; set; }

        [Column("decision_reason")]
        public string? DecisionReason { get; set; }

        [Column("promoted_finding_id")]
        public Guid? PromotedFindingId { get; set; }

        [ForeignKey(nameof(PromotedFindingId))]
        public AuditFinding? PromotedFinding { get; set; }

        [Column("correlation_id")]
        [MaxLength(128)]
        public string CorrelationId { get; set; } = string.Empty;

        [Column("decided_by_user_id")]
        public Guid DecidedByUserId { get; set; }

        [ForeignKey(nameof(DecidedByUserId))]
        public User DecidedByUser { get; set; } = null!;

        [Column("decided_at_utc")]
        public DateTime DecidedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("evidence_security_scan_events")]
    public class EvidenceSecurityScanEvent
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("evidence_version_id")]
        public Guid EvidenceVersionId { get; set; }

        [ForeignKey(nameof(EvidenceVersionId))]
        public EvidenceVersion EvidenceVersion { get; set; } = null!;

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

        [Column("scanned_at_utc")]
        public DateTime ScannedAtUtc { get; set; }

        [Column("result_received_at_utc")]
        public DateTime ResultReceivedAtUtc { get; set; }

        [Column("scanned_file_sha256")]
        [MaxLength(64)]
        public string ScannedFileSha256 { get; set; } = string.Empty;

        [Column("scan_result")]
        [MaxLength(50)]
        public string ScanResult { get; set; } = string.Empty;

        [Column("scan_report_correlation_id")]
        [MaxLength(120)]
        public string ScanReportCorrelationId { get; set; } = string.Empty;

        [Column("scanner_notes")]
        public string? ScannerNotes { get; set; }

        [Column("recorded_by_db_role")]
        [MaxLength(100)]
        public string RecordedByDbRole { get; set; } = "zu_iso_scanner_service";

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Table("trusted_security_scanner_identities")]
    public class TrustedSecurityScannerIdentity
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("scanner_identity")]
        [MaxLength(150)]
        public string ScannerIdentity { get; set; } = string.Empty;

        [Column("bound_db_role")]
        [MaxLength(100)]
        public string BoundDbRole { get; set; } = "zu_iso_scanner_service";

        [Column("approved_scanner_name")]
        [MaxLength(100)]
        public string ApprovedScannerName { get; set; } = string.Empty;

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        [Column("created_at_utc")]
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
