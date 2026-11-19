using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Services
{
    public class DashboardService : IDashboardService
    {
        private readonly IsoDbContext _db;
        private readonly IResourceAuthorizationService _authz;

        public DashboardService(IsoDbContext db, IResourceAuthorizationService? authz = null)
        {
            _db = db;
            _authz = authz ?? new ResourceAuthorizationService(db);
        }

        public async Task<DashboardMetricsDto> GetMetricsAsync(Guid callerUserId, CancellationToken cancellationToken = default)
        {
            var caller = await _authz.GetCallerContextAsync(callerUserId, cancellationToken);

            // V1 Final Operating Model: ONLY Quality Manager receives operational dashboard metrics.
            // Non-QM accounts (Lead Auditor, Quality Officer, Submission Officer, unassigned) are denied (403 FORBIDDEN_ROLE).
            if (!caller.IsActiveUser || !caller.IsQualityManager)
            {
                throw new QualityManagerAuthorizationException(
                    "FORBIDDEN_ROLE",
                    "الوصول إلى لوحة المؤشرات التشغيلية محصور بمدير الجودة فقط.");
            }

            var resolvedHcUnitId = await _db.OrganizationalUnits
                .AsNoTracking()
                .Where(u => u.Code == QualityManagerAuthorizationGuard.V1PilotUnitCode && u.IsActive)
                .Select(u => (Guid?)u.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (!resolvedHcUnitId.HasValue)
            {
                // Fail closed if active HEALTH_CENTER pilot unit cannot be resolved
                return new DashboardMetricsDto
                {
                    Submissions = new DashboardSubmissionSummaryDto()
                };
            }

            var hcUnitId = resolvedHcUnitId.Value;
            var activeScopedUnitIds = new List<Guid> { hcUnitId };

            var auditQuery = _db.Audits
                .AsNoTracking()
                .Where(a => activeScopedUnitIds.Contains(a.OrganizationalUnitId));

            var scopedAuditIds = await auditQuery
                .Select(a => a.Id)
                .ToListAsync(cancellationToken);

            var findingQuery = _db.AuditFindings
                .AsNoTracking()
                .Where(f => scopedAuditIds.Contains(f.AuditId));

            var scopedDocumentIds = activeScopedUnitIds.Count == 0
                ? new List<Guid>()
                : await _db.EvidenceDocuments
                    .AsNoTracking()
                    .Where(d => activeScopedUnitIds.Contains(d.OrganizationalUnitId) && d.IsActive)
                    .Select(d => d.Id)
                    .ToListAsync(cancellationToken);

            var mappedVersionIds = scopedAuditIds.Count == 0
                ? new List<Guid>()
                : await _db.EvidenceRequirementMappings
                    .AsNoTracking()
                    .Where(m => scopedAuditIds.Contains(m.AuditId))
                    .Select(m => m.EvidenceVersionId)
                    .Distinct()
                    .ToListAsync(cancellationToken);

            var verifiedEvidenceQuery = _db.EvidenceVersions
                .AsNoTracking()
                .Where(v =>
                    (!v.AuditId.HasValue && scopedDocumentIds.Contains(v.EvidenceDocumentId))
                    || (v.AuditId.HasValue && scopedAuditIds.Contains(v.AuditId.Value))
                    || mappedVersionIds.Contains(v.Id));

            // 1. Calculate active audits: audits that are in flight (not closed and not draft)
            var activeAuditsCount = await auditQuery
                .CountAsync(a => a.CurrentStatus != "Closed" && a.CurrentStatus != "Draft", cancellationToken);

            // 2. Completed audits
            var completedAuditsCount = await auditQuery
                .CountAsync(a => a.CurrentStatus == "Closed", cancellationToken);

            // 3. Verified evidence versions: active, passed technical validation, and passed file security scan
            var verifiedEvidenceCount = await verifiedEvidenceQuery
                .CountAsync(v => v.LifecycleStatus == EvidenceLifecycleStatuses.Active &&
                                 (v.TechnicalValidationStatus == TechnicalValidationStatuses.Validated || v.TechnicalValidationStatus == "Passed") &&
                                 v.FileSecurityScanStatus == FileSecurityScanStatuses.Passed,
                                 cancellationToken);

            // 4. Open CARs / findings
            var openCarsCount = await findingQuery
                .CountAsync(f => f.Status == "Open");

            // 5. Urgent actions count: audits waiting in QualityReview or ReadyForClosure, plus overdue findings
            var urgentAuditsCount = await auditQuery
                .CountAsync(a => a.CurrentStatus == "QualityReview" || a.CurrentStatus == "ReadyForClosure");
            var now = DateTime.UtcNow.Date;
            var overdueFindingsCount = await findingQuery
                .CountAsync(f => f.Status == "Open" && f.ResponseDueDate < now);
            var urgentActionsCount = urgentAuditsCount + overdueFindingsCount;

            // 6. Overall compliance rate: 0.0 when no audits are closed
            double institutionalComplianceRate = 0.0;
            if (completedAuditsCount > 0)
            {
                var compliantAuditsCount = await auditQuery
                    .CountAsync(a => a.CurrentStatus == "Closed" && a.FinalComplianceRating == "Compliant");
                institutionalComplianceRate = Math.Round((double)compliantAuditsCount / completedAuditsCount * 100.0, 1);
            }

            // 7. Audits grouped by status
            var statusCounts = await auditQuery
                .GroupBy(a => a.CurrentStatus)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Status, x => x.Count);

            var auditsByStatus = new AuditsByStatusDto
            {
                Draft = statusCounts.GetValueOrDefault("Draft", 0),
                Ready = statusCounts.GetValueOrDefault("Ready", 0),
                EvidenceCollection = statusCounts.GetValueOrDefault("EvidenceCollection", 0),
                Assessment = statusCounts.GetValueOrDefault("Assessment", 0),
                QualityReview = statusCounts.GetValueOrDefault("QualityReview", 0),
                CorrectiveActions = statusCounts.GetValueOrDefault("CorrectiveActions", 0),
                CapPlanRequired = statusCounts.GetValueOrDefault("CapPlanRequired", 0),
                ReadyForClosure = statusCounts.GetValueOrDefault("ReadyForClosure", 0),
                Closed = statusCounts.GetValueOrDefault("Closed", 0)
            };

            // 8. Recent audits (from actual database)
            var recentAudits = await auditQuery
                .Include(a => a.OrganizationalUnit)
                .Include(a => a.IsoStandard)
                .Include(a => a.LeadAuditorUser)
                .OrderByDescending(a => a.CreatedAtUtc)
                .Take(10)
                .Select(a => new RecentAuditSummaryDto
                {
                    Id = a.Id,
                    OrganizationalUnitCode = a.OrganizationalUnit.Code,
                    OrganizationalUnitNameAr = a.OrganizationalUnit.NameAr,
                    OrganizationalUnitNameEn = a.OrganizationalUnit.NameEn,
                    StandardCode = a.IsoStandard.Code,
                    CurrentStatus = a.CurrentStatus,
                    StartDate = a.StartDate,
                    EndDate = a.EndDate,
                    LeadAuditorNameAr = a.LeadAuditorUser != null ? a.LeadAuditorUser.FullNameAr : null,
                    EvidenceCount = 0,
                    OpenFindingsCount = 0,
                    // Objective completion rate: 100.0 only upon formal closure; interim percentages remain frozen pending institutional formula ratification
                    CompletionPercentage = a.CurrentStatus == "Closed" ? 100.0 : 0.0
                })
                .ToListAsync();

            if (recentAudits.Count > 0)
            {
                var recentAuditIds = recentAudits.Select(a => a.Id).ToList();

                var directVersions = await _db.EvidenceVersions
                    .AsNoTracking()
                    .Where(v => v.AuditId.HasValue && recentAuditIds.Contains(v.AuditId.Value))
                    .Select(v => new { AuditId = v.AuditId!.Value, VersionId = v.Id })
                    .ToListAsync();

                var mappedVersions = await _db.EvidenceRequirementMappings
                    .AsNoTracking()
                    .Where(m => recentAuditIds.Contains(m.AuditId))
                    .Select(m => new { m.AuditId, VersionId = m.EvidenceVersionId })
                    .ToListAsync();

                var openFindings = await _db.AuditFindings
                    .AsNoTracking()
                    .Where(f => recentAuditIds.Contains(f.AuditId) && f.Status == "Open")
                    .Select(f => f.AuditId)
                    .ToListAsync();

                var evidenceByAudit = directVersions
                    .Concat(mappedVersions)
                    .GroupBy(x => x.AuditId)
                    .ToDictionary(g => g.Key, g => g.Select(x => x.VersionId).Distinct().Count());

                var findingsByAudit = openFindings
                    .GroupBy(id => id)
                    .ToDictionary(g => g.Key, g => g.Count());

                foreach (var item in recentAudits)
                {
                    item.EvidenceCount = evidenceByAudit.GetValueOrDefault(item.Id, 0);
                    item.OpenFindingsCount = findingsByAudit.GetValueOrDefault(item.Id, 0);
                }
            }

            // 9. Urgent action items (from actual database records)
            var urgentItems = new List<UrgentActionItemDto>();

            var reviewAudits = await auditQuery
                .Include(a => a.OrganizationalUnit)
                .Where(a => a.CurrentStatus == "QualityReview")
                .Take(5)
                .ToListAsync();

            foreach (var a in reviewAudits)
            {
                urgentItems.Add(new UrgentActionItemDto
                {
                    AuditId = a.Id,
                    UnitNameAr = a.OrganizationalUnit.NameAr,
                    ActionType = "ReviewSubmission",
                    DescriptionAr = $"تقرير تدقيق بانتظار مراجعة وقبول مدير الجودة ({a.OrganizationalUnit.NameAr})",
                    DueDate = a.EndDate,
                    Severity = "High"
                });
            }

            var readyAudits = await auditQuery
                .Include(a => a.OrganizationalUnit)
                .Where(a => a.CurrentStatus == "ReadyForClosure")
                .Take(5)
                .ToListAsync();

            foreach (var a in readyAudits)
            {
                urgentItems.Add(new UrgentActionItemDto
                {
                    AuditId = a.Id,
                    UnitNameAr = a.OrganizationalUnit.NameAr,
                    ActionType = "PendingClosure",
                    DescriptionAr = $"اكتمال مسار التدقيق ومراجعة الإغلاق النهائي مطلوبة ({a.OrganizationalUnit.NameAr})",
                    DueDate = a.EndDate,
                    Severity = "High"
                });
            }

            var submissionStatuses = await _db.UnitSubmissionRequests
                .AsNoTracking()
                .Where(r => r.OrganizationalUnitId == hcUnitId
                    && r.UnitCode == QualityManagerAuthorizationGuard.V1PilotUnitCode)
                .Select(r => r.Status)
                .ToListAsync(cancellationToken);

            var submissionSummary = new DashboardSubmissionSummaryDto
            {
                TotalRequests = submissionStatuses.Count,
                PendingUnitAction = submissionStatuses.Count(s => s == SubmissionRequestStatuses.Requested || s == SubmissionRequestStatuses.DraftInProgress),
                IncomingSubmittedForReview = submissionStatuses.Count(s => s == SubmissionRequestStatuses.Submitted || s == SubmissionRequestStatuses.Resubmitted),
                UnderReview = submissionStatuses.Count(s => s == SubmissionRequestStatuses.UnderReview),
                ReturnedForCorrection = submissionStatuses.Count(s => s == SubmissionRequestStatuses.ReturnedForCorrection),
                AcceptedForAuditReview = submissionStatuses.Count(s => s == SubmissionRequestStatuses.AcceptedForAuditReview)
            };

            return new DashboardMetricsDto
            {
                ActiveAudits = activeAuditsCount,
                CompletedAudits = completedAuditsCount,
                VerifiedEvidence = verifiedEvidenceCount,
                OpenCars = openCarsCount,
                UrgentActions = urgentActionsCount,
                InstitutionalComplianceRate = institutionalComplianceRate,
                AuditsByStatus = auditsByStatus,
                RecentAudits = recentAudits,
                UrgentActionItems = urgentItems,
                Submissions = submissionSummary
            };
        }
    }
}
