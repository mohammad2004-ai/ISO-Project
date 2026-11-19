using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ZU.IsoSystem.Api.Models.DTOs
{
    public class OfficialAuditReportDto
    {
        public string ReportNumber { get; set; } = string.Empty;
        public string ReportStatus { get; set; } = "DraftPreview"; // DraftPreview | Finalized
        public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;
        public string GeneratedByNameAr { get; set; } = string.Empty;
        public string GeneratedByNameEn { get; set; } = string.Empty;

        // Core Audit Summary (Backwards-compatible top-level summary fields)
        public AuditDetailDto Audit { get; set; } = null!;
        public int TotalCatalogRequirements { get; set; }
        public int ClassifiedRequirementsCount { get; set; }
        public int ApplicableRequirementsCount { get; set; }
        public int NotApplicableRequirementsCount { get; set; }
        public int TotalEvidenceDocuments { get; set; }
        public int ActivePassedEvidenceVersions { get; set; }
        public int PendingScanEvidenceVersions { get; set; }
        public int FailedOrQuarantinedVersions { get; set; }
        public int SufficientMappingsCount { get; set; }
        public List<PolicyDto> ApplicablePolicies { get; set; } = new();
        public List<OfficialFindingReportItemDto> OfficialFindings { get; set; } = new();
        public List<AiFindingDraftDto> ReviewedAiDrafts { get; set; } = new();
        public double EvidenceCoveragePercentage { get; set; }
        public string OverallStatementAr { get; set; } = string.Empty;
        public string OverallStatementEn { get; set; } = string.Empty;

        // =====================================================================
        // Authoritative 10-Section Zarqa University Internal Audit Report Model
        // =====================================================================
        public ReportSectionDescriptor[] SectionsCatalog { get; set; } = Array.Empty<ReportSectionDescriptor>();
        public ReportSection1GeneralInfoDto Section1GeneralInfo { get; set; } = new();
        public ReportSection2AuditScopeDto Section2AuditScope { get; set; } = new();
        public ReportSection3MethodologyDto Section3Methodology { get; set; } = new();
        public List<ReportStrengthItemDto> Section4Strengths { get; set; } = new();
        public List<ReportNonConformityItemDto> Section5NonConformities { get; set; } = new();
        public List<ReportOpportunityItemDto> Section6OpportunitiesForImprovement { get; set; } = new();
        public List<ReportRecommendationItemDto> Section7Recommendations { get; set; } = new();
        public ReportSection8OverallAssessmentDto Section8OverallAssessment { get; set; } = new();
        public ReportSection9ConclusionDto Section9Conclusion { get; set; } = new();
        public ReportSection10ApprovalsDto Section10Approvals { get; set; } = new();
        public ReportChecklistAppendixDto? ChecklistAppendix { get; set; }
    }

    public class ReportSectionDescriptor
    {
        public int SectionNumber { get; set; }
        public string Key { get; set; } = string.Empty;
        public string TitleAr { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
    }

    public class ReportSection1GeneralInfoDto
    {
        public string AuditedEntityAr { get; set; } = string.Empty;
        public string AuditedEntityEn { get; set; } = string.Empty;
        public string AuditedEntityCode { get; set; } = string.Empty;
        public string AuditTypeCode { get; set; } = "Periodic"; // Periodic | FollowUp | Special
        public string AuditTypeAr { get; set; } = "دوري";
        public string AuditTypeEn { get; set; } = "Periodic";
        public DateTime AuditStartDate { get; set; }
        public DateTime AuditEndDate { get; set; }
        public string AuditorNameAr { get; set; } = string.Empty;
        public string AuditorNameEn { get; set; } = string.Empty;
        public string ReferenceStandardAr { get; set; } = string.Empty;
        public string ReferenceStandardEn { get; set; } = string.Empty;
        public string ManualReferenceNoteAr { get; set; } = "وفق نموذج تقرير التدقيق الداخلي المعتمد في جامعة الزرقاء (ISO 21001:2025 / ISO 21001:2018)";
        public string ManualReferenceNoteEn { get; set; } = "Aligned with Zarqa University Internal Audit Manual Template (ISO 21001:2025 / ISO 21001:2018)";
        public string ReportNumber { get; set; } = string.Empty;
        public string AuditCycleCode { get; set; } = string.Empty;
        public string CurrentAuditStatus { get; set; } = string.Empty;
        public string AuthorizationGateStatus { get; set; } = "PendingCurrentAuthorization";
        public string? AuthorizationProgrammeRef { get; set; }
        public string? AuthorizationCycleLabel { get; set; }
        public string? AuthorizationProvenanceStatus { get; set; }
        public string? AuthorizationIssuingAuthority { get; set; }
        public string? AuthorizationDocumentTitle { get; set; }
        public string? AuthorizationSourceDocumentId { get; set; }
    }

    public class ReportSection2AuditScopeDto
    {
        public string ScopeNarrativeAr { get; set; } = string.Empty;
        public string ScopeNarrativeEn { get; set; } = string.Empty;
        public bool IsScopeRatified { get; set; }
        public DateTime? ScopeRatifiedAtUtc { get; set; }
        public string? CatalogSha256Fingerprint { get; set; }
        public string? ScopeSnapshotSha256 { get; set; }
        public int TotalRequirementsCount { get; set; }
        public int ClassifiedRequirementsCount { get; set; }
        public int ApplicableRequirementsCount { get; set; }
        public int NotApplicableRequirementsCount { get; set; }
        public int UnclassifiedRequirementsCount { get; set; }
        public string? ExemptionDecreeReference { get; set; }
        public string? ExemptionJustification { get; set; }
        public List<ReportScopeRequirementItemDto> Requirements { get; set; } = new();
        public List<ReportLinkedPolicyCitationDto> LinkedPolicies { get; set; } = new();
    }

    public class ReportScopeRequirementItemDto
    {
        public string ClauseNumber { get; set; } = string.Empty;
        public string RequirementCode { get; set; } = string.Empty;
        public string DescriptionAr { get; set; } = string.Empty;
        public string DescriptionEn { get; set; } = string.Empty;
        public string ApplicabilityStatus { get; set; } = "NotClassified";
        public string? NonApplicabilityJustification { get; set; }
        public string EvidenceStateAr { get; set; } = string.Empty;
        public string EvidenceStateEn { get; set; } = string.Empty;
    }

    public class ReportLinkedPolicyCitationDto
    {
        public string PolicyCode { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
        public string TitleAr { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string? IsoClauseReference { get; set; }
        public string? Sha256Hash { get; set; }
        public string? DocumentReference { get; set; }
    }

    public class ReportSection3MethodologyDto
    {
        public string StandardMethodologyAr { get; set; } = "مراجعة الوثائق، المقابلات، الملاحظة، التحقق من التطبيق";
        public string StandardMethodologyEn { get; set; } = "Document Review, Interviews, Observation, Implementation Verification";
        public string ExecutionTraceSummaryAr { get; set; } = string.Empty;
        public string ExecutionTraceSummaryEn { get; set; } = string.Empty;
        public int EvidenceDocumentsCount { get; set; }
        public int ActivePassedVersionsCount { get; set; }
        public int PendingScanVersionsCount { get; set; }
        public int FailedOrQuarantinedVersionsCount { get; set; }
        public List<AuditTransitionHistoryDto> WorkflowHistory { get; set; } = new();
    }

    public class ReportStrengthItemDto
    {
        public int Index { get; set; }
        public string ClauseNumber { get; set; } = string.Empty;
        public string RequirementCode { get; set; } = string.Empty;
        public string DescriptionAr { get; set; } = string.Empty;
        public string DescriptionEn { get; set; } = string.Empty;
        public string EvidenceCitation { get; set; } = string.Empty;
    }

    public class ReportNonConformityItemDto
    {
        public int Index { get; set; }
        public Guid FindingId { get; set; }
        public string ClauseNumber { get; set; } = string.Empty;
        public string RequirementCode { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Reference { get; set; } = string.Empty;
        public string EvidenceCitation { get; set; } = string.Empty;
        public string Severity { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string LoggedByNameAr { get; set; } = string.Empty;
        public DateTime LoggedAtUtc { get; set; }
    }

    public class ReportOpportunityItemDto
    {
        public int Index { get; set; }
        public string AreaAr { get; set; } = string.Empty;
        public string AreaEn { get; set; } = string.Empty;
        public string Observation { get; set; } = string.Empty;
        public string ImpactAr { get; set; } = string.Empty;
        public string ImpactEn { get; set; } = string.Empty;
        public string SourceCitation { get; set; } = string.Empty;
    }

    public class ReportRecommendationItemDto
    {
        public int Index { get; set; }
        public Guid? RecommendationId { get; set; }
        public string? ChecklistQuestionCode { get; set; }
        public string RecommendationAr { get; set; } = string.Empty;
        public string RecommendationEn { get; set; } = string.Empty;
        public string ActionTypeAr { get; set; } = string.Empty;
        public string ActionTypeEn { get; set; } = string.Empty;
        public string ResponsibleAr { get; set; } = string.Empty;
        public string ResponsibleEn { get; set; } = string.Empty;
        public string Timeline { get; set; } = string.Empty;
        public string Provenance { get; set; } = "AuthoritativeDb"; // AuthoritativeDb | ReviewedAiAdvisory
    }

    public class ReportSection8OverallAssessmentDto
    {
        public string ComplianceLevelAr { get; set; } = string.Empty;
        public string ComplianceLevelEn { get; set; } = string.Empty;
        public string InstitutionalRatingAr { get; set; } = string.Empty;
        public string InstitutionalRatingEn { get; set; } = string.Empty;
        public string WorkflowClosureStatusAr { get; set; } = string.Empty;
        public string WorkflowClosureStatusEn { get; set; } = string.Empty;
        public double? CompliancePercentage { get; set; }
        public string CompliancePercentageDisplayAr { get; set; } = string.Empty;
        public string CompliancePercentageDisplayEn { get; set; } = string.Empty;
        public string RiskLevelAr { get; set; } = string.Empty;
        public string RiskLevelEn { get; set; } = string.Empty;
        public string ThresholdPolicyNoteAr { get; set; } = string.Empty;
        public string ThresholdPolicyNoteEn { get; set; } = string.Empty;
        public bool HasIncompleteData { get; set; }
        public string DataCompletenessNoteAr { get; set; } = string.Empty;
        public string DataCompletenessNoteEn { get; set; } = string.Empty;
    }

    public class ReportSection9ConclusionDto
    {
        public string ConclusionAr { get; set; } = string.Empty;
        public string ConclusionEn { get; set; } = string.Empty;
        public string MissingDataNoticeAr { get; set; } = string.Empty;
        public string MissingDataNoticeEn { get; set; } = string.Empty;
    }

    public class ReportSection10ApprovalsDto
    {
        public List<ReportSignatureRowDto> Signatures { get; set; } = new();
        public string? FinalizedByNameAr { get; set; }
        public string? FinalizedByNameEn { get; set; }
        public DateTime? FinalizedAtUtc { get; set; }
        public string? ContentSha256 { get; set; }
        public string? AuthorizationProvenanceStatus { get; set; }
        public string? AuthorizationSourceDocumentId { get; set; }
        public string? AuthorizationIssuingAuthority { get; set; }
        public DateTime? AuthorizationAttestedAtUtc { get; set; }
        public string ExternalVerificationNoticeAr { get; set; } = "إقرار تفويض داخلي: يعتمد التفويض على مرجع وثيقة مُقرّ من مدير الجودة (بيانات وصفية لأرشيف خارجي وإقرار مدير الجودة)؛ ولا يتوفر استرجاع آلي للملف أو ربط تحقق آلي خارجي مع سجل قرارات الجامعة.";
        public string ExternalVerificationNoticeEn { get; set; } = "Internal Authorization Disclosure: Authorization relies on a QM-attested document reference (externally archived metadata and QM attestation); automated document retrieval, byte-hash verification, or external university registry lookup is not available.";
        public string AdvisoryBoundaryNoticeAr { get; set; } = "تنويه حوكمة: المخرجات الذكية استشارية فقط ولا تملك صلاحية اعتماد أو إغلاق التقرير؛ السلطة النهائية لمدير الجودة حصراً.";
        public string AdvisoryBoundaryNoticeEn { get; set; } = "Governance Notice: AI outputs are strictly advisory and hold zero approval authority; final sign-off rests solely with the Quality Manager.";
    }

    public class ReportSignatureRowDto
    {
        public string RoleAr { get; set; } = string.Empty;
        public string RoleEn { get; set; } = string.Empty;
        public string NameAr { get; set; } = string.Empty;
        public string NameEn { get; set; } = string.Empty;
        public string SignOffStatusAr { get; set; } = string.Empty;
        public string SignOffStatusEn { get; set; } = string.Empty;
        public DateTime? SignedAtUtc { get; set; }
    }

    public class OfficialFindingReportItemDto
    {
        public Guid FindingId { get; set; }
        public string RequirementCode { get; set; } = string.Empty;
        public string ClauseNumber { get; set; } = string.Empty;
        public string FindingType { get; set; } = string.Empty;
        public string Severity { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string EvidenceCitation { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
    }

    public class FinalizeOfficialReportRequest
    {
        [MaxLength(50)]
        public string? AuditType { get; set; } // Periodic | FollowUp | Special

        [MaxLength(50)]
        public string? ComplianceLevel { get; set; } // Compliant | VeryGood | PartiallyCompliant | NonCompliant

        [MaxLength(50)]
        public string? InstitutionalRating { get; set; } // ممتاز | جيد جداً | جيد | مقبول | ضعيف | Excellent | VeryGood | Good | Acceptable | Weak

        [MaxLength(50)]
        public string? RiskLevel { get; set; } // Low | Medium | High

        [MaxLength(3000)]
        public string? ConclusionSummaryAr { get; set; }

        [MaxLength(3000)]
        public string? ConclusionSummaryEn { get; set; }

        [MaxLength(200)]
        public string? EntityRepresentativeName { get; set; }

        [MaxLength(200)]
        public string? AuditorNameOverride { get; set; }
    }

    public enum ReportExportLanguage
    {
        Ar,
        En,
        Bilingual
    }

    public class ReportChecklistAppendixDto
    {
        public Guid ChecklistId { get; set; }
        public string ChecklistCode { get; set; } = string.Empty;
        public string ChecklistVersion { get; set; } = string.Empty;
        public string TitleAr { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public int TotalDomains { get; set; }
        public int SharedDomainsCount { get; set; }
        public int UnitSpecificDomainsCount { get; set; }
        public int TotalQuestions { get; set; }
        public int AssessedCount { get; set; }
        public int CompliantCount { get; set; }
        public int NonCompliantCount { get; set; }
        public int NotAssessedCount { get; set; }
        public int TotalRequiredEvidenceItems { get; set; }
        public int CoveredRequiredEvidenceItems { get; set; }
        public string AuthorizationGateStatus { get; set; } = "PendingCurrentAuthorization";
        public string? AuthorizationProgrammeRef { get; set; }
        public string HistoricalReferenceCode { get; set; } = "TOP-0365";
        public string? AuthorizationCycleLabel { get; set; }
        public string? AuthorizationUnitCode { get; set; }
        public string? AuthorizationProvenanceStatus { get; set; }
        public string? AuthorizationIssuingAuthority { get; set; }
        public string? AuthorizationDocumentTitle { get; set; }
        public DateTime? AuthorizationIssueDate { get; set; }
        public string? AuthorizationSourceDocumentId { get; set; }
        public string? AuthorizationSourceDocumentSha256 { get; set; }
        public DateTime? AuthorizationAttestedAtUtc { get; set; }
        public string VerificationDisclosureAr { get; set; } = string.Empty;
        public string VerificationDisclosureEn { get; set; } = string.Empty;
        public string CompletenessNoticeAr { get; set; } = string.Empty;
        public string CompletenessNoticeEn { get; set; } = string.Empty;
        public List<ReportChecklistAppendixItemDto> Items { get; set; } = new();
    }

    public class ReportChecklistAppendixItemDto
    {
        public int SequenceGlobal { get; set; }
        public string DomainCode { get; set; } = string.Empty;
        public string DomainScope { get; set; } = "Shared";
        public string DomainTitleAr { get; set; } = string.Empty;
        public string DomainTitleEn { get; set; } = string.Empty;
        public string QuestionCode { get; set; } = string.Empty;
        public string QuestionTextAr { get; set; } = string.Empty;
        public string QuestionTextEn { get; set; } = string.Empty;
        public string AssessmentStatus { get; set; } = "NotAssessed";
        public string? AuditorObservation { get; set; }
        public string EvidenceSummary { get; set; } = string.Empty;
        public string FindingsSummary { get; set; } = string.Empty;
    }
}
