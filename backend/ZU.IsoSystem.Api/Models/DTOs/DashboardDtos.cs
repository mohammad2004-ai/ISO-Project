using System;
using System.Collections.Generic;

namespace ZU.IsoSystem.Api.Models.DTOs
{
    public class DashboardMetricsDto
    {
        public int ActiveAudits { get; set; }
        public int CompletedAudits { get; set; }
        public int VerifiedEvidence { get; set; }
        public int OpenCars { get; set; }
        public int UrgentActions { get; set; }
        public double InstitutionalComplianceRate { get; set; }

        public AuditsByStatusDto AuditsByStatus { get; set; } = new();
        public List<RecentAuditSummaryDto> RecentAudits { get; set; } = new();
        public List<UrgentActionItemDto> UrgentActionItems { get; set; } = new();
        public DashboardSubmissionSummaryDto? Submissions { get; set; }
    }

    public class AuditsByStatusDto
    {
        public int Draft { get; set; }
        public int Ready { get; set; }
        public int EvidenceCollection { get; set; }
        public int Assessment { get; set; }
        public int QualityReview { get; set; }
        public int CorrectiveActions { get; set; }
        public int CapPlanRequired { get; set; }
        public int ReadyForClosure { get; set; }
        public int Closed { get; set; }
    }

    public class RecentAuditSummaryDto
    {
        public Guid Id { get; set; }
        public string OrganizationalUnitCode { get; set; } = string.Empty;
        public string OrganizationalUnitNameAr { get; set; } = string.Empty;
        public string OrganizationalUnitNameEn { get; set; } = string.Empty;
        public string StandardCode { get; set; } = string.Empty;
        public string CurrentStatus { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string? LeadAuditorNameAr { get; set; }
        public int EvidenceCount { get; set; }
        public int OpenFindingsCount { get; set; }
        public double CompletionPercentage { get; set; }
    }

    public class UrgentActionItemDto
    {
        public Guid AuditId { get; set; }
        public string UnitNameAr { get; set; } = string.Empty;
        public string ActionType { get; set; } = string.Empty; // 'ReviewSubmission', 'PendingClosure', 'OverdueFinding'
        public string DescriptionAr { get; set; } = string.Empty;
        public DateTime DueDate { get; set; }
        public string Severity { get; set; } = "High"; // 'High', 'Medium', 'Low'
    }

    public class V2InstitutionalOverviewDto
    {
        public int TotalSupportedEntities { get; set; }
        public int TotalColleges { get; set; }
        public int TotalAdminAndServiceEntities { get; set; }

        public int ActiveAudits { get; set; }
        public int DraftAudits { get; set; }
        public int AuditsAwaitingAction { get; set; }
        public int AuditsInProgress { get; set; }
        public int CompletedAudits { get; set; }
        public double InstitutionalComplianceRate { get; set; }

        public int PendingSubmissions { get; set; }
        public int IncomingSubmissions { get; set; }
        public int PendingReviews { get; set; }
        public int VerifiedEvidence { get; set; }
        public int MissingEvidence { get; set; }

        public int OpenFindings { get; set; }
        public int CorrectiveActionsInProgress { get; set; }
        public int OverdueCorrectiveActions { get; set; }
        public int PoliciesCount { get; set; }

        public AuditsByStatusDto AuditsByStatus { get; set; } = new();
        public DashboardSubmissionSummaryDto Submissions { get; set; } = new();
        public List<V2EntityOperationalSummaryDto> Entities { get; set; } = new();
        public List<V2RecentActivityDto> RecentlyCompletedActivities { get; set; } = new();
    }

    public class V2EntityOperationalSummaryDto
    {
        public Guid UnitId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string NameAr { get; set; } = string.Empty;
        public string NameEn { get; set; } = string.Empty;
        public string UnitType { get; set; } = string.Empty;
        public string ExperienceCode { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty; // "College" | "AdminService"
        public bool IsActive { get; set; }
        public string OperationalStatus { get; set; } = "Ready";

        public int ActiveAuditCount { get; set; }
        public int DraftAuditCount { get; set; }
        public int CompletedAuditCount { get; set; }
        public int TotalAuditCount { get; set; }
        public int PendingSubmissionCount { get; set; }
        public int IncomingSubmissionCount { get; set; }
        public int OpenFindingsCount { get; set; }
        public int OverdueFindingsCount { get; set; }
        public int OutstandingCapCount { get; set; }
        public int VerifiedEvidenceCount { get; set; }
        public int MissingEvidenceCount { get; set; }
        public int PoliciesCount { get; set; }

        public DateTime? LastActivityAtUtc { get; set; }
        public string? LastActivitySummaryAr { get; set; }
        public string? LastActivitySummaryEn { get; set; }
    }

    public class V2RecentActivityDto
    {
        public string ActivityType { get; set; } = string.Empty;
        public Guid EntityUnitId { get; set; }
        public string EntityCode { get; set; } = string.Empty;
        public string EntityNameAr { get; set; } = string.Empty;
        public string EntityNameEn { get; set; } = string.Empty;
        public Guid ReferenceId { get; set; }
        public string TitleAr { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime TimestampUtc { get; set; }
    }

    public class V2GlobalSearchResponseDto
    {
        public string Query { get; set; } = string.Empty;
        public int TotalCount { get; set; }
        public List<V2GlobalSearchItemDto> Items { get; set; } = new();
    }

    public class V2GlobalSearchItemDto
    {
        public string ItemType { get; set; } = string.Empty; // "Entity" | "Audit" | "Evidence" | "Submission" | "Finding" | "Report"
        public Guid Id { get; set; }
        public Guid? AuditId { get; set; }
        public Guid UnitId { get; set; }
        public string UnitCode { get; set; } = string.Empty;
        public string UnitNameAr { get; set; } = string.Empty;
        public string UnitNameEn { get; set; } = string.Empty;
        public string TitleAr { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public string? Subtitle { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime? TimestampUtc { get; set; }
    }

    public class V2CrossEntityFindingDto
    {
        public Guid FindingId { get; set; }
        public Guid AuditId { get; set; }
        public Guid UnitId { get; set; }
        public string UnitCode { get; set; } = string.Empty;
        public string UnitNameAr { get; set; } = string.Empty;
        public string UnitNameEn { get; set; } = string.Empty;
        public string StandardCode { get; set; } = string.Empty;
        public string AuditStatus { get; set; } = string.Empty;
        public string? ClauseReference { get; set; }
        public string Severity { get; set; } = string.Empty;
        public string DescriptionAr { get; set; } = string.Empty;
        public string? DescriptionEn { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime? ResponseDueDate { get; set; }
        public bool IsOverdue { get; set; }
        public string CapStatus { get; set; } = string.Empty;
        public int CapActionsCount { get; set; }
    }

    public class V2MissingEvidenceAuditItemDto
    {
        public Guid AuditId { get; set; }
        public Guid UnitId { get; set; }
        public string UnitCode { get; set; } = string.Empty;
        public string UnitNameAr { get; set; } = string.Empty;
        public string UnitNameEn { get; set; } = string.Empty;
        public string StandardCode { get; set; } = string.Empty;
        public string AuditStatus { get; set; } = string.Empty;
        public int TotalChecklistQuestions { get; set; }
        public int VerifiedMappedQuestions { get; set; }
        public int MissingQuestionsCount { get; set; }
    }

    public class V2CrossEntityEvidenceOverviewDto
    {
        public int TotalDocuments { get; set; }
        public int TotalVerifiedVersions { get; set; }
        public int TotalMissingQuestions { get; set; }
        public List<EvidenceDocumentDto> Documents { get; set; } = new();
        public List<V2MissingEvidenceAuditItemDto> MissingEvidenceAudits { get; set; } = new();
    }

    public class V2CrossEntityReportItemDto
    {
        public Guid AuditId { get; set; }
        public Guid UnitId { get; set; }
        public string UnitCode { get; set; } = string.Empty;
        public string UnitNameAr { get; set; } = string.Empty;
        public string UnitNameEn { get; set; } = string.Empty;
        public string StandardCode { get; set; } = string.Empty;
        public string AuditCycleNameAr { get; set; } = string.Empty;
        public string AuditStatus { get; set; } = string.Empty;
        public string? FinalComplianceRating { get; set; }
        public bool IsFinalized { get; set; }
        public DateTime? FinalizedAtUtc { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public int OpenFindingsCount { get; set; }
        public int EvidenceCount { get; set; }
    }
}
