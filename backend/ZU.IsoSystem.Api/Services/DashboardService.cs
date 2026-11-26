using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Services.Compliance;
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

        private async Task<CallerAccessContext> RequireQualityManagerAsync(Guid callerUserId, CancellationToken cancellationToken)
        {
            var caller = await _authz.GetCallerContextAsync(callerUserId, cancellationToken);
            if (!caller.IsActiveUser || !caller.IsQualityManager)
            {
                throw new QualityManagerAuthorizationException(
                    "FORBIDDEN_ROLE",
                    "الوصول إلى مركز قيادة مدير الجودة الجامعي محصور بمدير الجودة فقط.");
            }
            return caller;
        }

        public async Task<V2InstitutionalOverviewDto> GetV2InstitutionalOverviewAsync(
            Guid callerUserId,
            Guid? unitId = null,
            string? category = null,
            string? search = null,
            CancellationToken cancellationToken = default)
        {
            await RequireQualityManagerAsync(callerUserId, cancellationToken);

            var allActiveUnits = await _db.OrganizationalUnits
                .AsNoTracking()
                .Where(u => u.IsActive)
                .OrderBy(u => u.Code)
                .ToListAsync(cancellationToken);

            var operationalUnits = allActiveUnits
                .Where(u => EntityScopeResolver.IsOperationalUnit(u))
                .ToList();

            var filteredUnits = operationalUnits.AsEnumerable();
            if (unitId.HasValue)
            {
                filteredUnits = filteredUnits.Where(u => u.Id == unitId.Value);
            }
            if (!string.IsNullOrWhiteSpace(category) && !string.Equals(category, "all", StringComparison.OrdinalIgnoreCase))
            {
                var normalizedCategory = category.Trim();
                filteredUnits = filteredUnits.Where(u =>
                {
                    var isCollege = string.Equals(EntityScopeResolver.ResolveCatalogueProfileCode(u.Code, u.UnitType), EntityScopeResolver.CollegesProfileCode, StringComparison.OrdinalIgnoreCase);
                    return string.Equals(normalizedCategory, "College", StringComparison.OrdinalIgnoreCase)
                        ? isCollege
                        : !isCollege;
                });
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim();
                filteredUnits = filteredUnits.Where(u =>
                    u.Code.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    u.NameAr.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(u.NameEn) && u.NameEn.Contains(q, StringComparison.OrdinalIgnoreCase)));
            }

            var scopedUnits = filteredUnits.ToList();
            var scopedUnitIds = scopedUnits.Select(u => u.Id).ToHashSet();
            var scopedUnitCodes = scopedUnits.Select(u => u.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);

            var audits = await _db.Audits
                .AsNoTracking()
                .Include(a => a.OrganizationalUnit)
                .Include(a => a.IsoStandard)
                .Where(a => scopedUnitIds.Contains(a.OrganizationalUnitId))
                .ToListAsync(cancellationToken);

            var scopedAuditIds = audits.Select(a => a.Id).ToHashSet();

            var findings = await _db.AuditFindings
                .AsNoTracking()
                .Where(f => scopedAuditIds.Contains(f.AuditId))
                .ToListAsync(cancellationToken);

            var capProjections = await _db.AuditFindingActionProjections
                .AsNoTracking()
                .Where(p => scopedAuditIds.Contains(p.AuditId))
                .ToListAsync(cancellationToken);

            var submissions = await _db.UnitSubmissionRequests
                .AsNoTracking()
                .Include(r => r.OrganizationalUnit)
                .Where(r => scopedUnitIds.Contains(r.OrganizationalUnitId))
                .ToListAsync(cancellationToken);

            var evidenceDocs = await _db.EvidenceDocuments
                .AsNoTracking()
                .Where(d => scopedUnitIds.Contains(d.OrganizationalUnitId) && d.IsActive)
                .ToListAsync(cancellationToken);
            var docUnitMap = evidenceDocs.ToDictionary(d => d.Id, d => d.OrganizationalUnitId);

            var evidenceVersions = await _db.EvidenceVersions
                .AsNoTracking()
                .Where(v => (v.AuditId.HasValue && scopedAuditIds.Contains(v.AuditId.Value))
                         || docUnitMap.Keys.Contains(v.EvidenceDocumentId))
                .ToListAsync(cancellationToken);

            var policies = await _db.QualityPolicies
                .AsNoTracking()
                .Where(p => p.Status != "Archived")
                .ToListAsync(cancellationToken);

            var activeChecklists = await _db.InstitutionalChecklists
                .AsNoTracking()
                .Where(c => c.IsActive)
                .ToListAsync(cancellationToken);

            var checklistQuestions = await _db.InstitutionalChecklistQuestions
                .AsNoTracking()
                .Include(q => q.Domain)
                .ToListAsync(cancellationToken);

            var evidenceMappings = await _db.EvidenceRequirementMappings
                .AsNoTracking()
                .Where(m => scopedAuditIds.Contains(m.AuditId))
                .ToListAsync(cancellationToken);

            var nowDate = DateTime.UtcNow.Date;
            var totalCollegesAll = operationalUnits.Count(u => string.Equals(EntityScopeResolver.ResolveCatalogueProfileCode(u.Code, u.UnitType), EntityScopeResolver.CollegesProfileCode, StringComparison.OrdinalIgnoreCase));

            var capByFindingId = capProjections.ToDictionary(p => p.FindingId, p => p);
            var auditById = audits.ToDictionary(a => a.Id, a => a);

            // Compute missing evidence questions per audit in EvidenceCollection / Assessment
            var missingByAuditId = new Dictionary<Guid, int>();
            var activeVersionIds = evidenceVersions
                .Where(v => v.LifecycleStatus == EvidenceLifecycleStatuses.Active
                         && (v.TechnicalValidationStatus == TechnicalValidationStatuses.Validated || v.TechnicalValidationStatus == "Passed")
                         && v.FileSecurityScanStatus == FileSecurityScanStatuses.Passed)
                .Select(v => v.Id)
                .ToHashSet();

            var defaultChecklist = activeChecklists.FirstOrDefault();
            foreach (var audit in audits.Where(a => a.CurrentStatus == "EvidenceCollection" || a.CurrentStatus == "Assessment"))
            {
                if (defaultChecklist == null) continue;
                var unitExpCode = EntityScopeResolver.ResolveCatalogueProfileCode(audit.OrganizationalUnit.Code, audit.OrganizationalUnit.UnitType)
                    ?? QualityManagerAuthorizationGuard.V1PilotUnitCode;
                var totalQ = checklistQuestions.Count(q => q.Domain != null && (q.Domain.DomainScope == "Shared" || string.Equals(q.Domain.ApplicableUnitCode, unitExpCode, StringComparison.OrdinalIgnoreCase)));
                var coveredReqIds = evidenceMappings
                    .Where(m => m.AuditId == audit.Id && activeVersionIds.Contains(m.EvidenceVersionId))
                    .Select(m => m.IsoRequirementId)
                    .Distinct()
                    .Count();
                var missing = Math.Max(0, totalQ - coveredReqIds);
                if (missing > 0) missingByAuditId[audit.Id] = missing;
            }

            var entitySummaries = new List<V2EntityOperationalSummaryDto>();
            foreach (var u in scopedUnits)
            {
                var expCode = EntityScopeResolver.ResolveCatalogueProfileCode(u.Code, u.UnitType) ?? u.Code;
                var isCollege = string.Equals(expCode, "COLLEGES", StringComparison.OrdinalIgnoreCase);

                var uAudits = audits.Where(a => a.OrganizationalUnitId == u.Id).ToList();
                var uAuditIds = uAudits.Select(a => a.Id).ToHashSet();
                var uFindings = findings.Where(f => uAuditIds.Contains(f.AuditId)).ToList();
                var uSubmissions = submissions.Where(s => s.OrganizationalUnitId == u.Id).ToList();
                var uVerifiedEvidence = evidenceVersions.Count(v =>
                    v.LifecycleStatus == EvidenceLifecycleStatuses.Active
                    && (v.TechnicalValidationStatus == TechnicalValidationStatuses.Validated || v.TechnicalValidationStatus == "Passed")
                    && v.FileSecurityScanStatus == FileSecurityScanStatuses.Passed
                    && ((v.AuditId.HasValue && uAuditIds.Contains(v.AuditId.Value)) || (docUnitMap.TryGetValue(v.EvidenceDocumentId, out var du) && du == u.Id)));

                var uPoliciesCount = policies.Count(p =>
                    string.Equals(p.UnitCode, u.Code, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p.UnitCode, expCode, StringComparison.OrdinalIgnoreCase));

                var uActiveAudits = uAudits.Count(a => a.CurrentStatus != "Closed" && a.CurrentStatus != "Draft");
                var uDraftAudits = uAudits.Count(a => a.CurrentStatus == "Draft");
                var uCompletedAudits = uAudits.Count(a => a.CurrentStatus == "Closed");
                var uPendingSubs = uSubmissions.Count(s =>
                    s.Status == SubmissionRequestStatuses.Requested
                    || s.Status == SubmissionRequestStatuses.DraftInProgress
                    || s.Status == SubmissionRequestStatuses.Submitted
                    || s.Status == SubmissionRequestStatuses.Resubmitted
                    || s.Status == SubmissionRequestStatuses.UnderReview);
                var uIncomingSubs = uSubmissions.Count(s =>
                    s.Status == SubmissionRequestStatuses.Submitted
                    || s.Status == SubmissionRequestStatuses.Resubmitted);
                var uOpenFindings = uFindings.Count(f => f.Status == "Open");
                var uOverdueFindings = uFindings.Count(f => f.Status == "Open" && f.ResponseDueDate < nowDate);
                var uOutstandingCap = uFindings.Count(f =>
                    f.Status == "Open"
                    || (capByFindingId.TryGetValue(f.Id, out var proj) && proj.CurrentActionState != "Closed" && proj.CurrentActionState != "Verified"));
                var uMissingEvidence = uAudits.Sum(a => missingByAuditId.GetValueOrDefault(a.Id, 0));

                var latestAudit = uAudits.OrderByDescending(a => a.CreatedAtUtc).FirstOrDefault();
                var latestSub = uSubmissions.OrderByDescending(s => s.UpdatedAtUtc).FirstOrDefault();

                DateTime? lastActivityAt = null;
                string? lastAr = null;
                string? lastEn = null;

                if (latestAudit != null && (latestSub == null || latestAudit.CreatedAtUtc >= latestSub.UpdatedAtUtc))
                {
                    lastActivityAt = latestAudit.CreatedAtUtc;
                    lastAr = $"تدقيق {latestAudit.IsoStandard?.Code ?? "ISO"} ({latestAudit.CurrentStatus})";
                    lastEn = $"{latestAudit.IsoStandard?.Code ?? "ISO"} Audit ({latestAudit.CurrentStatus})";
                }
                else if (latestSub != null)
                {
                    lastActivityAt = latestSub.UpdatedAtUtc;
                    lastAr = $"طلب تسليم: {latestSub.Title} ({latestSub.Status})";
                    lastEn = $"Submission: {latestSub.Title} ({latestSub.Status})";
                }

                entitySummaries.Add(new V2EntityOperationalSummaryDto
                {
                    UnitId = u.Id,
                    Code = u.Code,
                    NameAr = u.NameAr,
                    NameEn = u.NameEn ?? u.NameAr,
                    UnitType = u.UnitType,
                    ExperienceCode = expCode,
                    Category = isCollege ? "College" : "AdminService",
                    IsActive = u.IsActive,
                    OperationalStatus = uActiveAudits > 0 ? "ActiveAudit" : (uPendingSubs > 0 ? "PendingSubmission" : "Ready"),
                    ActiveAuditCount = uActiveAudits,
                    DraftAuditCount = uDraftAudits,
                    CompletedAuditCount = uCompletedAudits,
                    TotalAuditCount = uAudits.Count,
                    PendingSubmissionCount = uPendingSubs,
                    IncomingSubmissionCount = uIncomingSubs,
                    OpenFindingsCount = uOpenFindings,
                    OverdueFindingsCount = uOverdueFindings,
                    OutstandingCapCount = uOutstandingCap,
                    VerifiedEvidenceCount = uVerifiedEvidence,
                    MissingEvidenceCount = uMissingEvidence,
                    PoliciesCount = uPoliciesCount,
                    LastActivityAtUtc = lastActivityAt,
                    LastActivitySummaryAr = lastAr,
                    LastActivitySummaryEn = lastEn
                });
            }

            var statusGroups = audits
                .GroupBy(a => a.CurrentStatus)
                .ToDictionary(g => g.Key, g => g.Count());

            var completedAuditsCount = audits.Count(a => a.CurrentStatus == "Closed");
            var compliantAuditsCount = audits.Count(a => a.CurrentStatus == "Closed" && a.FinalComplianceRating == "Compliant");
            var complianceRate = completedAuditsCount > 0
                ? Math.Round((double)compliantAuditsCount / completedAuditsCount * 100.0, 1)
                : 0.0;

            var openFindingsTotal = findings.Count(f => f.Status == "Open");
            var overdueFindingsTotal = findings.Count(f => f.Status == "Open" && f.ResponseDueDate < nowDate);
            var capInProgressTotal = findings.Count(f =>
                f.Status == "Open"
                && capByFindingId.TryGetValue(f.Id, out var proj)
                && proj.CurrentActionState != "NotAssigned"
                && proj.CurrentActionState != "Closed");

            var incomingSubsTotal = submissions.Count(s => s.Status == SubmissionRequestStatuses.Submitted || s.Status == SubmissionRequestStatuses.Resubmitted);
            var underReviewSubsTotal = submissions.Count(s => s.Status == SubmissionRequestStatuses.UnderReview);
            var pendingSubsTotal = submissions.Count(s =>
                s.Status == SubmissionRequestStatuses.Requested
                || s.Status == SubmissionRequestStatuses.DraftInProgress
                || s.Status == SubmissionRequestStatuses.Submitted
                || s.Status == SubmissionRequestStatuses.Resubmitted
                || s.Status == SubmissionRequestStatuses.UnderReview);

            var recentActivities = new List<V2RecentActivityDto>();
            foreach (var a in audits.OrderByDescending(a => a.ClosedAtUtc ?? a.CreatedAtUtc).Take(8))
            {
                recentActivities.Add(new V2RecentActivityDto
                {
                    ActivityType = a.CurrentStatus == "Closed" ? "CompletedAudit" : "Audit",
                    EntityUnitId = a.OrganizationalUnitId,
                    EntityCode = a.OrganizationalUnit.Code,
                    EntityNameAr = a.OrganizationalUnit.NameAr,
                    EntityNameEn = a.OrganizationalUnit.NameEn ?? a.OrganizationalUnit.NameAr,
                    ReferenceId = a.Id,
                    TitleAr = $"تدقيق {a.IsoStandard?.Code ?? "ISO"} - {a.OrganizationalUnit.NameAr}",
                    TitleEn = $"{a.IsoStandard?.Code ?? "ISO"} Audit - {a.OrganizationalUnit.NameEn ?? a.OrganizationalUnit.NameAr}",
                    Status = a.CurrentStatus,
                    TimestampUtc = a.ClosedAtUtc ?? a.CreatedAtUtc
                });
            }
            foreach (var s in submissions.OrderByDescending(s => s.UpdatedAtUtc).Take(5))
            {
                recentActivities.Add(new V2RecentActivityDto
                {
                    ActivityType = "Submission",
                    EntityUnitId = s.OrganizationalUnitId,
                    EntityCode = s.OrganizationalUnit.Code,
                    EntityNameAr = s.OrganizationalUnit.NameAr,
                    EntityNameEn = s.OrganizationalUnit.NameEn ?? s.OrganizationalUnit.NameAr,
                    ReferenceId = s.Id,
                    TitleAr = s.Title,
                    TitleEn = s.Title,
                    Status = s.Status,
                    TimestampUtc = s.UpdatedAtUtc
                });
            }

            return new V2InstitutionalOverviewDto
            {
                TotalSupportedEntities = operationalUnits.Count,
                TotalColleges = totalCollegesAll,
                TotalAdminAndServiceEntities = operationalUnits.Count - totalCollegesAll,
                ActiveAudits = audits.Count(a => a.CurrentStatus != "Closed" && a.CurrentStatus != "Draft"),
                DraftAudits = audits.Count(a => a.CurrentStatus == "Draft"),
                AuditsAwaitingAction = audits.Count(a => a.CurrentStatus == "QualityReview" || a.CurrentStatus == "ReadyForClosure" || a.CurrentStatus == "CapPlanRequired"),
                AuditsInProgress = audits.Count(a => a.CurrentStatus == "Ready" || a.CurrentStatus == "EvidenceCollection" || a.CurrentStatus == "Assessment" || a.CurrentStatus == "CorrectiveActions"),
                CompletedAudits = completedAuditsCount,
                InstitutionalComplianceRate = complianceRate,
                PendingSubmissions = pendingSubsTotal,
                IncomingSubmissions = incomingSubsTotal,
                PendingReviews = audits.Count(a => a.CurrentStatus == "QualityReview") + incomingSubsTotal + underReviewSubsTotal,
                VerifiedEvidence = activeVersionIds.Count(id =>
                {
                    var v = evidenceVersions.First(x => x.Id == id);
                    return (v.AuditId.HasValue && scopedAuditIds.Contains(v.AuditId.Value))
                        || (docUnitMap.TryGetValue(v.EvidenceDocumentId, out var du) && scopedUnitIds.Contains(du));
                }),
                MissingEvidence = missingByAuditId.Values.Sum(),
                OpenFindings = openFindingsTotal,
                CorrectiveActionsInProgress = capInProgressTotal,
                OverdueCorrectiveActions = overdueFindingsTotal,
                PoliciesCount = policies.Count(p => scopedUnitCodes.Contains(p.UnitCode) || string.Equals(p.UnitCode, "COLLEGES", StringComparison.OrdinalIgnoreCase)),
                AuditsByStatus = new AuditsByStatusDto
                {
                    Draft = statusGroups.GetValueOrDefault("Draft", 0),
                    Ready = statusGroups.GetValueOrDefault("Ready", 0),
                    EvidenceCollection = statusGroups.GetValueOrDefault("EvidenceCollection", 0),
                    Assessment = statusGroups.GetValueOrDefault("Assessment", 0),
                    QualityReview = statusGroups.GetValueOrDefault("QualityReview", 0),
                    CorrectiveActions = statusGroups.GetValueOrDefault("CorrectiveActions", 0),
                    CapPlanRequired = statusGroups.GetValueOrDefault("CapPlanRequired", 0),
                    ReadyForClosure = statusGroups.GetValueOrDefault("ReadyForClosure", 0),
                    Closed = statusGroups.GetValueOrDefault("Closed", 0)
                },
                Submissions = new DashboardSubmissionSummaryDto
                {
                    TotalRequests = submissions.Count,
                    PendingUnitAction = submissions.Count(s => s.Status == SubmissionRequestStatuses.Requested || s.Status == SubmissionRequestStatuses.DraftInProgress),
                    IncomingSubmittedForReview = incomingSubsTotal,
                    UnderReview = underReviewSubsTotal,
                    ReturnedForCorrection = submissions.Count(s => s.Status == SubmissionRequestStatuses.ReturnedForCorrection),
                    AcceptedForAuditReview = submissions.Count(s => s.Status == SubmissionRequestStatuses.AcceptedForAuditReview)
                },
                Entities = entitySummaries,
                RecentlyCompletedActivities = recentActivities
                    .OrderByDescending(x => x.TimestampUtc)
                    .Take(12)
                    .ToList()
            };
        }

        public async Task<V2GlobalSearchResponseDto> SearchV2Async(
            Guid callerUserId,
            string? query,
            Guid? unitId = null,
            string? type = null,
            CancellationToken cancellationToken = default)
        {
            await RequireQualityManagerAsync(callerUserId, cancellationToken);

            var q = (query ?? string.Empty).Trim();
            var items = new List<V2GlobalSearchItemDto>();
            var operationalUnits = (await _db.OrganizationalUnits
                .AsNoTracking()
                .Where(u => u.IsActive)
                .ToListAsync(cancellationToken))
                .Where(u => EntityScopeResolver.IsOperationalUnit(u))
                .Where(u => !unitId.HasValue || u.Id == unitId.Value)
                .ToList();

            var unitIds = operationalUnits.Select(u => u.Id).ToHashSet();
            var filterType = string.IsNullOrWhiteSpace(type) ? "all" : type.Trim().ToLowerInvariant();
            bool Matches(string? text) => string.IsNullOrEmpty(q) || (!string.IsNullOrEmpty(text) && text.Contains(q, StringComparison.OrdinalIgnoreCase));

            if (filterType == "all" || filterType == "entities")
            {
                foreach (var u in operationalUnits.Where(u => Matches(u.Code) || Matches(u.NameAr) || Matches(u.NameEn)))
                {
                    items.Add(new V2GlobalSearchItemDto
                    {
                        ItemType = "Entity",
                        Id = u.Id,
                        UnitId = u.Id,
                        UnitCode = u.Code,
                        UnitNameAr = u.NameAr,
                        UnitNameEn = u.NameEn ?? u.NameAr,
                        TitleAr = u.NameAr,
                        TitleEn = u.NameEn ?? u.NameAr,
                        Subtitle = u.Code,
                        Status = u.UnitType
                    });
                }
            }

            var audits = await _db.Audits
                .AsNoTracking()
                .Include(a => a.OrganizationalUnit)
                .Include(a => a.IsoStandard)
                .Where(a => unitIds.Contains(a.OrganizationalUnitId))
                .OrderByDescending(a => a.CreatedAtUtc)
                .ToListAsync(cancellationToken);

            if (filterType == "all" || filterType == "audits")
            {
                foreach (var a in audits.Where(a => Matches(a.OrganizationalUnit.NameAr) || Matches(a.OrganizationalUnit.NameEn) || Matches(a.OrganizationalUnit.Code) || Matches(a.CurrentStatus) || Matches(a.IsoStandard?.Code)))
                {
                    items.Add(new V2GlobalSearchItemDto
                    {
                        ItemType = "Audit",
                        Id = a.Id,
                        AuditId = a.Id,
                        UnitId = a.OrganizationalUnitId,
                        UnitCode = a.OrganizationalUnit.Code,
                        UnitNameAr = a.OrganizationalUnit.NameAr,
                        UnitNameEn = a.OrganizationalUnit.NameEn ?? a.OrganizationalUnit.NameAr,
                        TitleAr = $"تدقيق {a.IsoStandard?.Code ?? "ISO"} — {a.OrganizationalUnit.NameAr}",
                        TitleEn = $"{a.IsoStandard?.Code ?? "ISO"} Audit — {a.OrganizationalUnit.NameEn ?? a.OrganizationalUnit.NameAr}",
                        Subtitle = a.IsoStandard?.Code,
                        Status = a.CurrentStatus,
                        TimestampUtc = a.CreatedAtUtc
                    });
                }
            }

            if (filterType == "all" || filterType == "submissions")
            {
                var subs = await _db.UnitSubmissionRequests
                    .AsNoTracking()
                    .Include(s => s.OrganizationalUnit)
                    .Where(s => unitIds.Contains(s.OrganizationalUnitId))
                    .OrderByDescending(s => s.UpdatedAtUtc)
                    .ToListAsync(cancellationToken);

                foreach (var s in subs.Where(s => Matches(s.Title) || Matches(s.Description) || Matches(s.OrganizationalUnit.NameAr) || Matches(s.OrganizationalUnit.Code)))
                {
                    items.Add(new V2GlobalSearchItemDto
                    {
                        ItemType = "Submission",
                        Id = s.Id,
                        AuditId = s.AuditId,
                        UnitId = s.OrganizationalUnitId,
                        UnitCode = s.OrganizationalUnit.Code,
                        UnitNameAr = s.OrganizationalUnit.NameAr,
                        UnitNameEn = s.OrganizationalUnit.NameEn ?? s.OrganizationalUnit.NameAr,
                        TitleAr = s.Title,
                        TitleEn = s.Title,
                        Subtitle = s.Status,
                        Status = s.Status,
                        TimestampUtc = s.UpdatedAtUtc
                    });
                }
            }

            if (filterType == "all" || filterType == "evidence")
            {
                var docs = await _db.EvidenceDocuments
                    .AsNoTracking()
                    .Include(d => d.OrganizationalUnit)
                    .Where(d => unitIds.Contains(d.OrganizationalUnitId) && d.IsActive)
                    .ToListAsync(cancellationToken);

                foreach (var d in docs.Where(d => Matches(d.Title) || Matches(d.Category) || Matches(d.DocumentCode) || Matches(d.OrganizationalUnit.NameAr)))
                {
                    items.Add(new V2GlobalSearchItemDto
                    {
                        ItemType = "Evidence",
                        Id = d.Id,
                        UnitId = d.OrganizationalUnitId,
                        UnitCode = d.OrganizationalUnit.Code,
                        UnitNameAr = d.OrganizationalUnit.NameAr,
                        UnitNameEn = d.OrganizationalUnit.NameEn ?? d.OrganizationalUnit.NameAr,
                        TitleAr = d.Title,
                        TitleEn = d.Title,
                        Subtitle = d.DocumentCode,
                        Status = d.Category
                    });
                }
            }

            if (filterType == "all" || filterType == "findings")
            {
                var auditIds = audits.Select(a => a.Id).ToHashSet();
                var findingsList = await _db.AuditFindings
                    .AsNoTracking()
                    .Include(f => f.Audit)
                        .ThenInclude(a => a.OrganizationalUnit)
                    .Where(f => auditIds.Contains(f.AuditId))
                    .ToListAsync(cancellationToken);

                foreach (var f in findingsList.Where(f => Matches(f.Description) || Matches(f.FindingType) || Matches(f.Audit.OrganizationalUnit.NameAr)))
                {
                    items.Add(new V2GlobalSearchItemDto
                    {
                        ItemType = "Finding",
                        Id = f.Id,
                        AuditId = f.AuditId,
                        UnitId = f.Audit.OrganizationalUnitId,
                        UnitCode = f.Audit.OrganizationalUnit.Code,
                        UnitNameAr = f.Audit.OrganizationalUnit.NameAr,
                        UnitNameEn = f.Audit.OrganizationalUnit.NameEn ?? f.Audit.OrganizationalUnit.NameAr,
                        TitleAr = f.Description,
                        TitleEn = f.Description,
                        Subtitle = f.FindingType,
                        Status = f.Status,
                        TimestampUtc = f.LoggedAtUtc
                    });
                }
            }

            if (filterType == "all" || filterType == "reports")
            {
                var auditIds = audits.Select(a => a.Id).ToHashSet();
                var reports = await _db.OfficialAuditReports
                    .AsNoTracking()
                    .Include(r => r.Audit)
                        .ThenInclude(a => a.OrganizationalUnit)
                    .Where(r => auditIds.Contains(r.AuditId))
                    .ToListAsync(cancellationToken);

                foreach (var r in reports.Where(r => Matches(r.ReportNumber) || Matches(r.Audit.OrganizationalUnit.NameAr) || Matches(r.Audit.OrganizationalUnit.Code)))
                {
                    items.Add(new V2GlobalSearchItemDto
                    {
                        ItemType = "Report",
                        Id = r.Id,
                        AuditId = r.AuditId,
                        UnitId = r.Audit.OrganizationalUnitId,
                        UnitCode = r.Audit.OrganizationalUnit.Code,
                        UnitNameAr = r.Audit.OrganizationalUnit.NameAr,
                        UnitNameEn = r.Audit.OrganizationalUnit.NameEn ?? r.Audit.OrganizationalUnit.NameAr,
                        TitleAr = $"تقرير تدقيق {r.ReportNumber} — {r.Audit.OrganizationalUnit.NameAr}",
                        TitleEn = $"Audit Report {r.ReportNumber} — {r.Audit.OrganizationalUnit.NameEn ?? r.Audit.OrganizationalUnit.NameAr}",
                        Subtitle = r.ComplianceLevelEn,
                        Status = r.ReportStatus
                    });
                }
            }

            return new V2GlobalSearchResponseDto
            {
                Query = q,
                TotalCount = items.Count,
                Items = items.Take(60).ToList()
            };
        }

        public async Task<List<V2CrossEntityFindingDto>> GetV2FindingsAsync(
            Guid callerUserId,
            Guid? unitId = null,
            string? status = null,
            string? severity = null,
            bool? overdueOnly = null,
            CancellationToken cancellationToken = default)
        {
            await RequireQualityManagerAsync(callerUserId, cancellationToken);

            var query = _db.AuditFindings
                .AsNoTracking()
                .Include(f => f.Audit)
                    .ThenInclude(a => a.OrganizationalUnit)
                .Include(f => f.Audit)
                    .ThenInclude(a => a.IsoStandard)
                .Include(f => f.ChecklistQuestion)
                .Include(f => f.ActionEvents)
                .AsQueryable();

            if (unitId.HasValue)
            {
                query = query.Where(f => f.Audit.OrganizationalUnitId == unitId.Value);
            }
            if (!string.IsNullOrWhiteSpace(status))
            {
                var s = status.Trim();
                query = query.Where(f => f.Status == s);
            }
            if (!string.IsNullOrWhiteSpace(severity))
            {
                var sev = severity.Trim();
                query = query.Where(f => f.FindingType == sev);
            }

            var findings = await query
                .OrderByDescending(f => f.LoggedAtUtc)
                .ToListAsync(cancellationToken);

            var findingIds = findings.Select(f => f.Id).ToHashSet();
            var projections = await _db.AuditFindingActionProjections
                .AsNoTracking()
                .Where(p => findingIds.Contains(p.FindingId))
                .ToDictionaryAsync(p => p.FindingId, cancellationToken);

            var nowDate = DateTime.UtcNow.Date;
            var results = findings
                .Where(f => EntityScopeResolver.IsOperationalUnit(f.Audit.OrganizationalUnit))
                .Select(f =>
                {
                    var isOverdue = f.Status == "Open" && f.ResponseDueDate < nowDate;
                    projections.TryGetValue(f.Id, out var proj);
                    return new V2CrossEntityFindingDto
                    {
                        FindingId = f.Id,
                        AuditId = f.AuditId,
                        UnitId = f.Audit.OrganizationalUnitId,
                        UnitCode = f.Audit.OrganizationalUnit.Code,
                        UnitNameAr = f.Audit.OrganizationalUnit.NameAr,
                        UnitNameEn = f.Audit.OrganizationalUnit.NameEn ?? f.Audit.OrganizationalUnit.NameAr,
                        StandardCode = f.Audit.IsoStandard?.Code ?? "ISO",
                        AuditStatus = f.Audit.CurrentStatus,
                        ClauseReference = f.ChecklistQuestion?.QuestionCode,
                        Severity = f.FindingType,
                        DescriptionAr = f.Description,
                        DescriptionEn = f.Description,
                        Status = f.Status,
                        ResponseDueDate = f.ResponseDueDate,
                        IsOverdue = isOverdue,
                        CapStatus = proj?.CurrentActionState ?? "NotAssigned",
                        CapActionsCount = f.ActionEvents.Count
                    };
                });

            if (overdueOnly == true)
            {
                results = results.Where(r => r.IsOverdue);
            }

            return results.ToList();
        }

        public async Task<V2CrossEntityEvidenceOverviewDto> GetV2EvidenceOverviewAsync(
            Guid callerUserId,
            Guid? unitId = null,
            Guid? auditId = null,
            string? search = null,
            CancellationToken cancellationToken = default)
        {
            await RequireQualityManagerAsync(callerUserId, cancellationToken);

            var docQuery = _db.EvidenceDocuments
                .AsNoTracking()
                .Include(d => d.OrganizationalUnit)
                .Include(d => d.Versions)
                .Where(d => d.IsActive)
                .AsQueryable();

            if (unitId.HasValue)
            {
                docQuery = docQuery.Where(d => d.OrganizationalUnitId == unitId.Value);
            }

            var docs = (await docQuery.OrderByDescending(d => d.CreatedAtUtc).ToListAsync(cancellationToken))
                .Where(d => EntityScopeResolver.IsOperationalUnit(d.OrganizationalUnit))
                .Where(d => !auditId.HasValue || d.Versions.Any(v => v.AuditId == auditId.Value))
                .Where(d => string.IsNullOrWhiteSpace(search)
                    || d.Title.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)
                    || d.Category.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)
                    || d.DocumentCode.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)
                    || d.OrganizationalUnit.NameAr.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();

            var activeAudits = (await _db.Audits
                .AsNoTracking()
                .Include(a => a.OrganizationalUnit)
                .Include(a => a.IsoStandard)
                .Where(a => (a.CurrentStatus == "EvidenceCollection" || a.CurrentStatus == "Assessment")
                         && (!unitId.HasValue || a.OrganizationalUnitId == unitId.Value)
                         && (!auditId.HasValue || a.Id == auditId.Value))
                .ToListAsync(cancellationToken))
                .Where(a => EntityScopeResolver.IsOperationalUnit(a.OrganizationalUnit))
                .ToList();

            var questions = await _db.InstitutionalChecklistQuestions.AsNoTracking().Include(q => q.Domain).ToListAsync(cancellationToken);
            var activeAuditIds = activeAudits.Select(a => a.Id).ToHashSet();
            var mappings = await _db.EvidenceRequirementMappings
                .AsNoTracking()
                .Include(m => m.EvidenceVersion)
                .Where(m => activeAuditIds.Contains(m.AuditId))
                .ToListAsync(cancellationToken);

            var missingItems = new List<V2MissingEvidenceAuditItemDto>();
            foreach (var a in activeAudits)
            {
                var expCode = EntityScopeResolver.ResolveCatalogueProfileCode(a.OrganizationalUnit.Code, a.OrganizationalUnit.UnitType)
                    ?? QualityManagerAuthorizationGuard.V1PilotUnitCode;
                var totalQ = questions.Count(q => q.Domain != null && (q.Domain.DomainScope == "Shared" || string.Equals(q.Domain.ApplicableUnitCode, expCode, StringComparison.OrdinalIgnoreCase)));
                var verifiedMapped = mappings
                    .Where(m => m.AuditId == a.Id
                             && m.EvidenceVersion != null
                             && m.EvidenceVersion.LifecycleStatus == EvidenceLifecycleStatuses.Active
                             && m.EvidenceVersion.FileSecurityScanStatus == FileSecurityScanStatuses.Passed)
                    .Select(m => m.IsoRequirementId)
                    .Distinct()
                    .Count();
                var missing = Math.Max(0, totalQ - verifiedMapped);
                if (missing > 0)
                {
                    missingItems.Add(new V2MissingEvidenceAuditItemDto
                    {
                        AuditId = a.Id,
                        UnitId = a.OrganizationalUnitId,
                        UnitCode = a.OrganizationalUnit.Code,
                        UnitNameAr = a.OrganizationalUnit.NameAr,
                        UnitNameEn = a.OrganizationalUnit.NameEn ?? a.OrganizationalUnit.NameAr,
                        StandardCode = a.IsoStandard?.Code ?? "ISO",
                        AuditStatus = a.CurrentStatus,
                        TotalChecklistQuestions = totalQ,
                        VerifiedMappedQuestions = verifiedMapped,
                        MissingQuestionsCount = missing
                    });
                }
            }

            var docDtos = docs.Select(d => new EvidenceDocumentDto
            {
                Id = d.Id,
                OrganizationalUnitId = d.OrganizationalUnitId,
                OrganizationalUnitCode = d.OrganizationalUnit.Code,
                OrganizationalUnitNameAr = d.OrganizationalUnit.NameAr,
                DocumentCode = d.DocumentCode,
                Title = d.Title,
                Category = d.Category,
                IsActive = d.IsActive,
                CreatedAtUtc = d.CreatedAtUtc,
                LatestVersionNumber = d.Versions.Count == 0 ? 0 : d.Versions.Max(v => v.VersionNumber),
                TotalVersionsCount = d.Versions.Count
            }).ToList();

            return new V2CrossEntityEvidenceOverviewDto
            {
                TotalDocuments = docDtos.Count,
                TotalVerifiedVersions = docs.Sum(d => d.Versions.Count(v =>
                    v.LifecycleStatus == EvidenceLifecycleStatuses.Active
                    && (v.TechnicalValidationStatus == TechnicalValidationStatuses.Validated || v.TechnicalValidationStatus == "Passed")
                    && v.FileSecurityScanStatus == FileSecurityScanStatuses.Passed)),
                TotalMissingQuestions = missingItems.Sum(m => m.MissingQuestionsCount),
                Documents = docDtos,
                MissingEvidenceAudits = missingItems
            };
        }

        public async Task<List<V2CrossEntityReportItemDto>> GetV2ReportsAsync(
            Guid callerUserId,
            Guid? unitId = null,
            DateTime? fromUtc = null,
            DateTime? toUtc = null,
            CancellationToken cancellationToken = default)
        {
            await RequireQualityManagerAsync(callerUserId, cancellationToken);

            var auditsQuery = _db.Audits
                .AsNoTracking()
                .Include(a => a.OrganizationalUnit)
                .Include(a => a.IsoStandard)
                .Include(a => a.AuditCycle)
                .AsQueryable();

            if (unitId.HasValue)
            {
                auditsQuery = auditsQuery.Where(a => a.OrganizationalUnitId == unitId.Value);
            }
            if (fromUtc.HasValue)
            {
                auditsQuery = auditsQuery.Where(a => a.StartDate >= fromUtc.Value);
            }
            if (toUtc.HasValue)
            {
                auditsQuery = auditsQuery.Where(a => a.EndDate <= toUtc.Value);
            }

            var audits = (await auditsQuery.OrderByDescending(a => a.StartDate).ToListAsync(cancellationToken))
                .Where(a => EntityScopeResolver.IsOperationalUnit(a.OrganizationalUnit))
                .ToList();

            var auditIds = audits.Select(a => a.Id).ToHashSet();
            var officialReports = await _db.OfficialAuditReports
                .AsNoTracking()
                .Where(r => auditIds.Contains(r.AuditId))
                .ToDictionaryAsync(r => r.AuditId, cancellationToken);

            var openFindingsByAudit = await _db.AuditFindings
                .AsNoTracking()
                .Where(f => auditIds.Contains(f.AuditId) && f.Status == "Open")
                .GroupBy(f => f.AuditId)
                .Select(g => new { AuditId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.AuditId, x => x.Count, cancellationToken);

            var evidenceByAudit = await _db.EvidenceRequirementMappings
                .AsNoTracking()
                .Where(m => auditIds.Contains(m.AuditId))
                .GroupBy(m => m.AuditId)
                .Select(g => new { AuditId = g.Key, Count = g.Select(x => x.EvidenceVersionId).Distinct().Count() })
                .ToDictionaryAsync(x => x.AuditId, x => x.Count, cancellationToken);

            return audits.Select(a =>
            {
                officialReports.TryGetValue(a.Id, out var rep);
                return new V2CrossEntityReportItemDto
                {
                    AuditId = a.Id,
                    UnitId = a.OrganizationalUnitId,
                    UnitCode = a.OrganizationalUnit.Code,
                    UnitNameAr = a.OrganizationalUnit.NameAr,
                    UnitNameEn = a.OrganizationalUnit.NameEn ?? a.OrganizationalUnit.NameAr,
                    StandardCode = a.IsoStandard?.Code ?? "ISO",
                    AuditCycleNameAr = a.AuditCycle?.NameAr ?? string.Empty,
                    AuditStatus = a.CurrentStatus,
                    FinalComplianceRating = a.FinalComplianceRating ?? rep?.ComplianceLevelEn,
                    IsFinalized = rep != null && rep.ReportStatus == "Finalized",
                    FinalizedAtUtc = a.ClosedAtUtc,
                    StartDate = a.StartDate,
                    EndDate = a.EndDate,
                    OpenFindingsCount = openFindingsByAudit.GetValueOrDefault(a.Id, 0),
                    EvidenceCount = evidenceByAudit.GetValueOrDefault(a.Id, 0)
                };
            }).ToList();
        }
    }
}
