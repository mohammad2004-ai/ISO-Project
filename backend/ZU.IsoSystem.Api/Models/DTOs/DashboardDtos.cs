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
}
