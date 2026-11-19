using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ZU.IsoSystem.Api.Models.DTOs
{
    public class InstitutionalChecklistCatalogDto
    {
        public Guid ChecklistId { get; set; }
        public string ChecklistCode { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
        public string TitleAr { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public string SourceDocumentName { get; set; } = string.Empty;
        public string SourceFormCode { get; set; } = string.Empty;
        public string? SourceSha256 { get; set; }
        public string Status { get; set; } = string.Empty;
        public int TotalDomains { get; set; }
        public int SharedDomainsCount { get; set; }
        public int UnitSpecificDomainsCount { get; set; }
        public int TotalQuestions { get; set; }
        public int TotalRequiredEvidenceItems { get; set; }
        public List<InstitutionalDomainCatalogDto> Domains { get; set; } = new();
        public List<InstitutionalHistoricalRecordDto> HistoricalBaseline { get; set; } = new();
    }

    public class InstitutionalDomainCatalogDto
    {
        public Guid Id { get; set; }
        public string DomainCode { get; set; } = string.Empty;
        public string DomainScope { get; set; } = "Shared"; // Shared | UnitSpecific
        public string? ApplicableUnitCode { get; set; }
        public int SequenceOrder { get; set; }
        public string TitleAr { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public string OfficialSourceSection { get; set; } = string.Empty;
        public List<InstitutionalQuestionCatalogDto> Questions { get; set; } = new();
        public List<InstitutionalRequiredEvidenceCatalogDto> RequiredEvidenceItems { get; set; } = new();
    }

    public class InstitutionalQuestionCatalogDto
    {
        public Guid Id { get; set; }
        public Guid DomainId { get; set; }
        public string DomainCode { get; set; } = string.Empty;
        public string QuestionCode { get; set; } = string.Empty;
        public int SequenceInDomain { get; set; }
        public int SequenceGlobal { get; set; }
        public string QuestionTextAr { get; set; } = string.Empty;
        public string QuestionTextEn { get; set; } = string.Empty;
        public string? IsoClauseHint { get; set; }
        public bool IsMandatory { get; set; }
        public List<string> RequiredEvidenceCodes { get; set; } = new();
    }

    public class InstitutionalRequiredEvidenceCatalogDto
    {
        public Guid Id { get; set; }
        public Guid DomainId { get; set; }
        public string DomainCode { get; set; } = string.Empty;
        public string EvidenceCode { get; set; } = string.Empty;
        public int SequenceInDomain { get; set; }
        public string EvidenceNameAr { get; set; } = string.Empty;
        public string EvidenceNameEn { get; set; } = string.Empty;
        public string? IsoClauseHint { get; set; }
    }

    public class InstitutionalHistoricalRecordDto
    {
        public Guid Id { get; set; }
        public string RecordCode { get; set; } = string.Empty;
        public string UnitCode { get; set; } = string.Empty;
        public string DocumentTitleAr { get; set; } = string.Empty;
        public string DocumentTitleEn { get; set; } = string.Empty;
        public string RecordDate { get; set; } = string.Empty;
        public string? FormCode { get; set; }
        public string Classification { get; set; } = string.Empty;
        public string SignoffGapSummaryAr { get; set; } = string.Empty;
        public string SignoffGapSummaryEn { get; set; } = string.Empty;
        public string? HandwrittenNotesSummaryAr { get; set; }
        public string LinkedDomainCodes { get; set; } = string.Empty;
        public string EvidenceWeight { get; set; } = "HistoricalBaselineOnly";
        public string SourceArchivePath { get; set; } = string.Empty;
    }

    public class AuditAuthorizationGateDto
    {
        public Guid AuditId { get; set; }
        public string AuthorizationStatus { get; set; } = "PendingCurrentAuthorization";
        public string? ProgrammeReferenceCode { get; set; }
        public string? CycleLabel { get; set; }
        public string? Notes { get; set; }
        public string HistoricalReferenceCode { get; set; } = "TOP-0365";
        public Guid? AuthorizedByUserId { get; set; }
        public string? AuthorizedByNameAr { get; set; }
        public DateTime? AuthorizedAtUtc { get; set; }
        public DateTime UpdatedAtUtc { get; set; }

        // DEV-09 Authorization Provenance & Active Cycle Governance
        public string? IssuingAuthority { get; set; }
        public string? DocumentTitle { get; set; }
        public DateTime? IssueDate { get; set; }
        public string? ApplicableUnitCode { get; set; }
        public string? SourceDocumentId { get; set; }
        public string? SourceDocumentSha256 { get; set; }
        public string ProvenanceStatus { get; set; } = "Unverified";
        public Guid? AttestedByUserId { get; set; }
        public string? AttestedByNameAr { get; set; }
        public DateTime? AttestedAtUtc { get; set; }
        public string? AttestationStatement { get; set; }
        public int RevisionNumber { get; set; } = 1;
        public string ActiveAcademicCycle { get; set; } = "2026/2027";
        public bool ExternalVerificationSupported { get; set; } = false;
        public string VerificationDisclosureAr { get; set; } = "تنويه حوكمة: الاعتماد يستند إلى مرجع وثيقة مُقرّ من مدير الجودة (بيانات وصفية لأرشيف خارجي وإقرار مدير الجودة)؛ ولا يتوفر في الإصدار الأول استرجاع آلي للملف أو فحص بايتاته أو ربط تحقق خارجي مع سجل قرارات الجامعة.";
        public string VerificationDisclosureEn { get; set; } = "Governance Notice: Authorization relies on a QM-attested document reference (externally archived metadata + Quality Manager attestation); automated file retrieval, byte-hash checking, or external university registry verification is not available in V1.";
    }

    public class UpdateAuditAuthorizationGateRequest
    {
        [Required]
        [MaxLength(50)]
        public string AuthorizationStatus { get; set; } = "PendingCurrentAuthorization"; // PendingCurrentAuthorization | AuthorizedByReference | DiagnosticPreAuditOnly

        [MaxLength(150)]
        public string? ProgrammeReferenceCode { get; set; }

        [MaxLength(80)]
        public string? CycleLabel { get; set; }

        [MaxLength(1500)]
        public string? Notes { get; set; }

        // DEV-09 Supporting Institutional Provenance & Explicit QM Attestation
        [MaxLength(250)]
        public string? IssuingAuthority { get; set; }

        [MaxLength(300)]
        public string? DocumentTitle { get; set; }

        public DateTime? IssueDate { get; set; }

        [MaxLength(50)]
        public string? ApplicableUnitCode { get; set; }

        [MaxLength(150)]
        public string? SourceDocumentId { get; set; }

        [MaxLength(64)]
        public string? SourceDocumentSha256 { get; set; }

        public bool QmAttestationConfirmed { get; set; }

        [MaxLength(1500)]
        public string? AttestationStatement { get; set; }

        [MaxLength(1000)]
        public string? ChangeReason { get; set; }
    }

    public class AuditAuthorizationGateEventDto
    {
        public Guid Id { get; set; }
        public int RevisionNumber { get; set; }
        public string? PreviousAuthorizationStatus { get; set; }
        public string NewAuthorizationStatus { get; set; } = string.Empty;
        public string? PreviousProvenanceStatus { get; set; }
        public string NewProvenanceStatus { get; set; } = string.Empty;
        public string? ProgrammeReferenceCode { get; set; }
        public string? CycleLabel { get; set; }
        public string? ApplicableUnitCode { get; set; }
        public string? IssuingAuthority { get; set; }
        public string? DocumentTitle { get; set; }
        public DateTime? IssueDate { get; set; }
        public string? SourceDocumentId { get; set; }
        public string? SourceDocumentSha256 { get; set; }
        public string? AttestationStatement { get; set; }
        public string? ChangeReason { get; set; }
        public Guid ActorUserId { get; set; }
        public string? ActorNameAr { get; set; }
        public DateTime RecordedAtUtc { get; set; }
    }

    public class AuditChecklistWorkspaceDto
    {
        public Guid AuditId { get; set; }
        public string UnitCode { get; set; } = string.Empty;
        public string UnitNameAr { get; set; } = string.Empty;
        public string UnitNameEn { get; set; } = string.Empty;
        public string AuditStatus { get; set; } = string.Empty;
        public Guid ChecklistId { get; set; }
        public string ChecklistCode { get; set; } = string.Empty;
        public string ChecklistVersion { get; set; } = string.Empty;
        public string ChecklistTitleAr { get; set; } = string.Empty;
        public string ChecklistTitleEn { get; set; } = string.Empty;
        public string SourceFormCode { get; set; } = string.Empty;

        // Assessment counts — NotAssessed NEVER counts as compliant
        public int TotalDomains { get; set; }
        public int SharedDomainsCount { get; set; }
        public int UnitSpecificDomainsCount { get; set; }
        public int TotalQuestions { get; set; }
        public int AssessedCount { get; set; }
        public int CompliantCount { get; set; }
        public int NonCompliantCount { get; set; }
        public int NotAssessedCount { get; set; }
        public double AssessmentCompletionPercentage { get; set; }
        public double? AssessedComplianceRatePercentage { get; set; }
        public int TotalRequiredEvidenceItems { get; set; }
        public int CoveredRequiredEvidenceItems { get; set; }

        public AuditAuthorizationGateDto AuthorizationGate { get; set; } = new();
        public List<AuditChecklistDomainDto> Domains { get; set; } = new();
        public List<InstitutionalHistoricalRecordDto> HistoricalBaseline { get; set; } = new();
    }

    public class AuditChecklistDomainDto
    {
        public Guid DomainId { get; set; }
        public string DomainCode { get; set; } = string.Empty;
        public string DomainScope { get; set; } = "Shared"; // Shared | UnitSpecific
        public string? ApplicableUnitCode { get; set; }
        public int SequenceOrder { get; set; }
        public string TitleAr { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public string OfficialSourceSection { get; set; } = string.Empty;
        public int TotalQuestions { get; set; }
        public int AssessedQuestions { get; set; }
        public int CompliantQuestions { get; set; }
        public int NonCompliantQuestions { get; set; }
        public List<AuditChecklistQuestionStateDto> Questions { get; set; } = new();
        public List<AuditChecklistRequiredEvidenceSlotDto> RequiredEvidenceSlots { get; set; } = new();
    }

    public class AuditChecklistQuestionStateDto
    {
        public Guid QuestionId { get; set; }
        public Guid DomainId { get; set; }
        public string DomainCode { get; set; } = string.Empty;
        public string DomainScope { get; set; } = "Shared";
        public string QuestionCode { get; set; } = string.Empty;
        public int SequenceInDomain { get; set; }
        public int SequenceGlobal { get; set; }
        public string QuestionTextAr { get; set; } = string.Empty;
        public string QuestionTextEn { get; set; } = string.Empty;
        public string? IsoClauseHint { get; set; }
        public string AssessmentStatus { get; set; } = "NotAssessed"; // NotAssessed | مطابق | غير مطابق
        public string? AuditorObservation { get; set; }
        public Guid? AssessedByUserId { get; set; }
        public string? AssessedByNameAr { get; set; }
        public DateTime? AssessedAtUtc { get; set; }
        public string HumanVerificationStatus { get; set; } = "PendingHumanReview";
        public List<string> RequiredEvidenceCodes { get; set; } = new();
        public List<AuditChecklistLinkedFindingDto> LinkedFindings { get; set; } = new();
    }

    public class AuditChecklistRequiredEvidenceSlotDto
    {
        public Guid RequiredEvidenceItemId { get; set; }
        public Guid DomainId { get; set; }
        public string DomainCode { get; set; } = string.Empty;
        public string EvidenceCode { get; set; } = string.Empty;
        public int SequenceInDomain { get; set; }
        public string EvidenceNameAr { get; set; } = string.Empty;
        public string EvidenceNameEn { get; set; } = string.Empty;
        public string? IsoClauseHint { get; set; }
        public string SlotCondition { get; set; } = "NotSubmitted";
        public string? ObservationNote { get; set; }
        public DateTime? ObservationUpdatedAtUtc { get; set; }
        public List<AuditChecklistEvidenceLinkItemDto> LinkedEvidence { get; set; } = new();
    }

    public class AuditChecklistEvidenceLinkItemDto
    {
        public Guid LinkId { get; set; }
        public Guid EvidenceDocumentId { get; set; }
        public string DocumentCode { get; set; } = string.Empty;
        public string DocumentTitle { get; set; } = string.Empty;
        public Guid EvidenceVersionId { get; set; }
        public int VersionNumber { get; set; }
        public string FileName { get; set; } = string.Empty;
        public string LifecycleStatus { get; set; } = string.Empty;
        public string FileSecurityScanStatus { get; set; } = string.Empty;
        public string TechnicalValidationStatus { get; set; } = string.Empty;
        public string? ObservationNote { get; set; }
        public bool IsActive { get; set; }
        public DateTime LinkedAtUtc { get; set; }
        public string LinkedByNameAr { get; set; } = string.Empty;
    }

    public class AuditChecklistLinkedFindingDto
    {
        public Guid FindingId { get; set; }
        public string FindingType { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string FindingStatus { get; set; } = string.Empty;
        public string? CapActionState { get; set; }
        public DateTime LoggedAtUtc { get; set; }
    }

    public class UpdateChecklistQuestionAssessmentRequest
    {
        [Required(ErrorMessage = "حالة التقييم إلزامية (NotAssessed أو مطابق أو غير مطابق)")]
        [MaxLength(40)]
        public string AssessmentStatus { get; set; } = "NotAssessed";

        [MaxLength(2000)]
        public string? AuditorObservation { get; set; }
    }

    public class UpdateChecklistEvidenceObservationRequest
    {
        [Required]
        [MaxLength(40)]
        public string SlotCondition { get; set; } = "NotSubmitted"; // NotSubmitted | Submitted | Missing | Outdated | DraftUnsigned | Verified

        [MaxLength(2000)]
        public string? ObservationNote { get; set; }
    }

    public class LinkChecklistEvidenceRequest
    {
        [Required]
        public Guid EvidenceVersionId { get; set; }

        [MaxLength(1000)]
        public string? ObservationNote { get; set; }
    }

    public class CreateChecklistQuestionFindingRequest
    {
        [Required]
        [MaxLength(50)]
        public string FindingType { get; set; } = "NonConformance";

        [Required]
        [MinLength(10, ErrorMessage = "وصف الملاحظة يجب ألا يقل عن 10 أحرف")]
        public string Description { get; set; } = string.Empty;

        public Guid? OptionalIsoRequirementId { get; set; }

        public DateTime? ResponseDueDate { get; set; }

        [MaxLength(2000)]
        public string? CorrectiveActionResponse { get; set; }
    }

    public class LinkExistingFindingToChecklistQuestionRequest
    {
        [Required]
        public Guid FindingId { get; set; }

        [MaxLength(1000)]
        public string? Notes { get; set; }
    }

    public class CreateOfficialReportRecommendationRequest
    {
        [Required(ErrorMessage = "نص التوصية بالعربية إلزامي")]
        [MinLength(5, ErrorMessage = "نص التوصية يجب ألا يقل عن 5 أحرف")]
        public string RecommendationAr { get; set; } = string.Empty;

        [MaxLength(2000)]
        public string? RecommendationEn { get; set; }

        public Guid? ChecklistQuestionId { get; set; }

        [MaxLength(120)]
        public string? ActionTypeAr { get; set; }

        [MaxLength(120)]
        public string? ActionTypeEn { get; set; }

        [MaxLength(200)]
        public string? ResponsibleAr { get; set; }

        [MaxLength(200)]
        public string? ResponsibleEn { get; set; }

        [MaxLength(120)]
        public string? Timeline { get; set; }
    }
}

