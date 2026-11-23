using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Reporting;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Services
{
    public interface IAuditReportService
    {
        Task<OfficialAuditReportDto> BuildOfficialReportAsync(Guid auditId, Guid callerUserId);
        Task<OfficialAuditReportDto> PreviewOfficialReportAsync(Guid auditId, FinalizeOfficialReportRequest? overrides, Guid callerUserId);
        Task<OfficialAuditReportDto> FinalizeOfficialReportAsync(Guid auditId, FinalizeOfficialReportRequest request, Guid callerUserId);
        Task<(byte[] Content, string ContentType, string FileName, string Sha256)> ExportOfficialReportAsync(
            Guid auditId, string format, ReportExportLanguage language, Guid callerUserId);
    }

    public class AuditReportService : IAuditReportService
    {
        private readonly IsoDbContext _db;
        private readonly IAuditService _auditService;
        private readonly IPolicyService _policyService;
        private readonly IAiAdvisoryService _aiAdvisoryService;
        private readonly IInstitutionalCompliancePolicy _compliancePolicy;
        private readonly IInstitutionalChecklistService? _checklistService;
        private readonly InstitutionalAuthorizationSettings? _authSettings;

        private static readonly ReportSectionDescriptor[] OfficialManualSections =
        {
            new() { SectionNumber = 1, Key = "GeneralInfo", TitleAr = "البيانات العامة", TitleEn = "General Information" },
            new() { SectionNumber = 2, Key = "AuditScope", TitleAr = "نطاق التدقيق", TitleEn = "Audit Scope" },
            new() { SectionNumber = 3, Key = "Methodology", TitleAr = "منهجية التدقيق", TitleEn = "Audit Methodology" },
            new() { SectionNumber = 4, Key = "Strengths", TitleAr = "نقاط القوة", TitleEn = "Strengths" },
            new() { SectionNumber = 5, Key = "NonConformities", TitleAr = "حالات عدم المطابقة", TitleEn = "Non-Conformities" },
            new() { SectionNumber = 6, Key = "OpportunitiesForImprovement", TitleAr = "فرص التحسين", TitleEn = "Opportunities for Improvement" },
            new() { SectionNumber = 7, Key = "Recommendations", TitleAr = "التوصيات", TitleEn = "Recommendations" },
            new() { SectionNumber = 8, Key = "OverallAssessment", TitleAr = "التقييم العام", TitleEn = "Overall Assessment" },
            new() { SectionNumber = 9, Key = "Conclusion", TitleAr = "الخلاصة", TitleEn = "Conclusion" },
            new() { SectionNumber = 10, Key = "Approvals", TitleAr = "الاعتماد", TitleEn = "Approvals & Sign-Off" }
        };

        public AuditReportService(
            IsoDbContext db,
            IAuditService auditService,
            IPolicyService policyService,
            IAiAdvisoryService aiAdvisoryService,
            IInstitutionalCompliancePolicy compliancePolicy,
            IInstitutionalChecklistService? checklistService = null,
            IOptions<InstitutionalAuthorizationSettings>? authOptions = null)
        {
            _db = db;
            _auditService = auditService;
            _policyService = policyService;
            _aiAdvisoryService = aiAdvisoryService;
            _compliancePolicy = compliancePolicy;
            _authSettings = authOptions?.Value;
            _checklistService = checklistService ?? new InstitutionalChecklistService(db, authOptions);
        }

        public Task<OfficialAuditReportDto> BuildOfficialReportAsync(Guid auditId, Guid callerUserId)
            => AssembleReportAsync(auditId, overrides: null, isFinalizing: false, callerUserId: callerUserId);

        public Task<OfficialAuditReportDto> PreviewOfficialReportAsync(Guid auditId, FinalizeOfficialReportRequest? overrides, Guid callerUserId)
            => AssembleReportAsync(auditId, overrides: overrides, isFinalizing: false, callerUserId: callerUserId);

        public async Task<OfficialAuditReportDto> FinalizeOfficialReportAsync(Guid auditId, FinalizeOfficialReportRequest request, Guid callerUserId)
        {
            ArgumentNullException.ThrowIfNull(request);
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            var auditEntity = await _db.Audits.FirstOrDefaultAsync(a => a.Id == auditId);
            if (auditEntity == null)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            if (string.Equals(auditEntity.CurrentStatus, "Closed", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditNotEditable,
                    "لا يمكن تعديل أو إعادة اعتماد التقرير الرسمي بعد إغلاق عملية التدقيق (Closed Read-Only).");
            }

            var verifiedGate = await AuditAuthorizationGatePolicy.EnsureAuthorizedForFormalCompletionAsync(
                _db,
                auditId,
                "اعتماد وتثبيت التقرير الرسمي النهائي",
                "finalize the official compliance report",
                _authSettings);

            var reportDto = await AssembleReportAsync(auditId, overrides: request, isFinalizing: true, callerUserId: callerUserId);
            var now = DateTime.UtcNow;

            reportDto.ReportStatus = "Finalized";
            reportDto.Section10Approvals.FinalizedAtUtc = now;
            if (reportDto.Section10Approvals.Signatures.Count > 1)
            {
                reportDto.Section10Approvals.Signatures[1].SignedAtUtc = now;
            }
            reportDto.Audit.IsOfficialReportFinalized = true;
            reportDto.Audit.OfficialReportNumber = reportDto.ReportNumber;

            if (reportDto.ChecklistAppendix == null)
            {
                reportDto.Section1GeneralInfo.AuthorizationGateStatus = verifiedGate.AuthorizationStatus;
                reportDto.Section1GeneralInfo.AuthorizationProgrammeRef = verifiedGate.ProgrammeReferenceCode;
                reportDto.Section1GeneralInfo.AuthorizationCycleLabel = verifiedGate.CycleLabel;
                reportDto.Section1GeneralInfo.AuthorizationProvenanceStatus = verifiedGate.ProvenanceStatus;
                reportDto.Section1GeneralInfo.AuthorizationIssuingAuthority = verifiedGate.IssuingAuthority;
                reportDto.Section1GeneralInfo.AuthorizationDocumentTitle = verifiedGate.DocumentTitle;
                reportDto.Section1GeneralInfo.AuthorizationSourceDocumentId = verifiedGate.SourceDocumentId;
            }
            else
            {
                var s1 = reportDto.Section1GeneralInfo;
                var app = reportDto.ChecklistAppendix;
                if (!string.Equals(s1.AuthorizationGateStatus, app.AuthorizationGateStatus, StringComparison.Ordinal) ||
                    !string.Equals(s1.AuthorizationProgrammeRef, app.AuthorizationProgrammeRef, StringComparison.Ordinal) ||
                    !string.Equals(s1.AuthorizationCycleLabel, app.AuthorizationCycleLabel, StringComparison.Ordinal) ||
                    !string.Equals(s1.AuthorizationProvenanceStatus, app.AuthorizationProvenanceStatus, StringComparison.Ordinal) ||
                    !string.Equals(s1.AuthorizationIssuingAuthority, app.AuthorizationIssuingAuthority, StringComparison.Ordinal) ||
                    !string.Equals(s1.AuthorizationDocumentTitle, app.AuthorizationDocumentTitle, StringComparison.Ordinal) ||
                    !string.Equals(s1.AuthorizationSourceDocumentId, app.AuthorizationSourceDocumentId, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationGateStatus, verifiedGate.AuthorizationStatus, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationProgrammeRef, verifiedGate.ProgrammeReferenceCode, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationCycleLabel, verifiedGate.CycleLabel, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationUnitCode, verifiedGate.ApplicableUnitCode, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationProvenanceStatus, verifiedGate.ProvenanceStatus, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationIssuingAuthority, verifiedGate.IssuingAuthority, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationDocumentTitle, verifiedGate.DocumentTitle, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationSourceDocumentId, verifiedGate.SourceDocumentId, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationSourceDocumentSha256, verifiedGate.SourceDocumentSha256, StringComparison.Ordinal) ||
                    !string.Equals(app.HistoricalReferenceCode, verifiedGate.HistoricalReferenceCode, StringComparison.Ordinal) ||
                    !AreNullableUtcTimestampsEqual(app.AuthorizationIssueDate, verifiedGate.IssueDate) ||
                    !AreNullableUtcTimestampsEqual(app.AuthorizationAttestedAtUtc, verifiedGate.AttestedAtUtc))
                {
                    throw new TransitionValidationException(
                        "FINALIZED_REPORT_METADATA_MISMATCH",
                        "بيانات بوابة التفويض في ملحق القائمة المؤسسية تتعارض مع بوابة التفويض المعتمدة أثناء اعتماد التقرير.");
                }
            }

            var sha256 = ComputeCanonicalContentSha256(reportDto, callerUserId);
            reportDto.Section10Approvals.ContentSha256 = sha256;
            var frozenSnapshotJson = JsonSerializer.Serialize(reportDto);

            var existing = await _db.OfficialAuditReports.FirstOrDefaultAsync(r => r.AuditId == auditId);
            if (existing != null && string.Equals(existing.ReportStatus, "Finalized", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionValidationException(
                    "REPORT_ALREADY_FINALIZED",
                    "تم اعتماد التقرير الرسمي مسبقاً ولا يمكن تعديله أو إعادة اعتماده.");
            }

            if (existing == null)
            {
                existing = new OfficialAuditReport
                {
                    AuditId = auditId,
                    CreatedAtUtc = now
                };
                _db.OfficialAuditReports.Add(existing);
            }

            var ratingArForDb = ValidDbInstitutionalRatings.Contains(reportDto.Section8OverallAssessment.InstitutionalRatingAr)
                ? reportDto.Section8OverallAssessment.InstitutionalRatingAr
                : null;
            var ratingEnForDb = ratingArForDb != null ? reportDto.Section8OverallAssessment.InstitutionalRatingEn : null;

            existing.ReportNumber = reportDto.ReportNumber;
            existing.AuditType = reportDto.Section1GeneralInfo.AuditTypeCode;
            existing.ReportStatus = "Finalized";
            existing.ComplianceLevelAr = reportDto.Section8OverallAssessment.ComplianceLevelAr;
            existing.ComplianceLevelEn = reportDto.Section8OverallAssessment.ComplianceLevelEn;
            existing.InstitutionalRatingAr = ratingArForDb;
            existing.InstitutionalRatingEn = ratingEnForDb;
            existing.ChecklistId = reportDto.ChecklistAppendix?.ChecklistId;
            existing.ChecklistVersion = reportDto.ChecklistAppendix?.ChecklistVersion;
            existing.CompliancePercentage = reportDto.Section8OverallAssessment.CompliancePercentage;
            existing.RiskLevelAr = reportDto.Section8OverallAssessment.RiskLevelAr;
            existing.RiskLevelEn = reportDto.Section8OverallAssessment.RiskLevelEn;
            existing.ConclusionSummaryAr = reportDto.Section9Conclusion.ConclusionAr;
            existing.ConclusionSummaryEn = reportDto.Section9Conclusion.ConclusionEn;
            existing.AuditorSignOffName = reportDto.Section1GeneralInfo.AuditorNameAr;
            existing.TeamLeadSignOffName = reportDto.Section10Approvals.FinalizedByNameAr;
            existing.EntityRepresentativeSignOffName = request.EntityRepresentativeName;
            existing.FinalizedByUserId = callerUserId;
            existing.FinalizedAtUtc = now;
            existing.ContentSha256 = sha256;
            existing.SnapshotPayloadJson = frozenSnapshotJson;
            existing.AuthorizationGateId = verifiedGate.Id;
            existing.AuthorizationStatusSnapshot = verifiedGate.AuthorizationStatus;
            existing.AuthorizationRefSnapshot = verifiedGate.ProgrammeReferenceCode;
            existing.AuthorizationCycleSnapshot = verifiedGate.CycleLabel;
            existing.AuthorizationUnitSnapshot = verifiedGate.ApplicableUnitCode;
            existing.AuthorizationProvenanceSnapshot = verifiedGate.ProvenanceStatus;
            existing.AuthorizationIssuingAuthoritySnapshot = verifiedGate.IssuingAuthority;
            existing.AuthorizationDocTitleSnapshot = verifiedGate.DocumentTitle;
            existing.AuthorizationSourceDocIdSnapshot = verifiedGate.SourceDocumentId;
            existing.AuthorizationSourceSha256Snapshot = verifiedGate.SourceDocumentSha256;
            existing.AuthorizationAttestedAtSnapshot = verifiedGate.AttestedAtUtc;
            existing.UpdatedAtUtc = now;

            await _db.SaveChangesAsync();
            return reportDto;
        }

        public async Task<(byte[] Content, string ContentType, string FileName, string Sha256)> ExportOfficialReportAsync(
            Guid auditId, string format, ReportExportLanguage language, Guid callerUserId)
        {
            var normalizedFormat = (format ?? "pdf").Trim().ToLowerInvariant();
            if (normalizedFormat != "pdf" && normalizedFormat != "docx")
            {
                throw new ArgumentException("صيغة التصدير غير مدعومة؛ الصيغ المعتمدة هي: pdf أو docx.", nameof(format));
            }

            var report = await BuildOfficialReportAsync(auditId, callerUserId);

            byte[] bytes;
            string contentType;
            string ext;
            if (normalizedFormat == "docx")
            {
                bytes = OfficialAuditReportDocxExporter.Export(report, language);
                contentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
                ext = "docx";
            }
            else
            {
                bytes = OfficialAuditReportPdfExporter.Generate(report, language);
                contentType = "application/pdf";
                ext = "pdf";
            }

            var sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            var langSuffix = language.ToString().ToLowerInvariant();
            var safeReportNo = string.Concat(report.ReportNumber.Select(ch => char.IsLetterOrDigit(ch) || ch == '-' ? ch : '_'));
            var fileName = $"{safeReportNo}-{langSuffix}.{ext}";

            return (bytes, contentType, fileName, sha256);
        }

        private async Task<OfficialAuditReportDto> AssembleReportAsync(
            Guid auditId,
            FinalizeOfficialReportRequest? overrides,
            bool isFinalizing,
            Guid callerUserId)
        {
            var audit = await _auditService.GetAuditByIdAsync(auditId);
            if (audit == null)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            var caller = await EnsureAuthorizedReportReaderAsync(audit, callerUserId);
            var persistedReport = await _db.OfficialAuditReports
                .Include(r => r.FinalizedByUser)
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.AuditId == auditId);

            // Serve frozen finalized report snapshot (fail closed — never fall back to live assembly)
            if (persistedReport != null &&
                string.Equals(persistedReport.ReportStatus, "Finalized", StringComparison.OrdinalIgnoreCase))
            {
                if (isFinalizing || overrides != null)
                {
                    throw new TransitionValidationException(
                        "REPORT_ALREADY_FINALIZED",
                        "تم اعتماد التقرير الرسمي مسبقاً ولا يمكن تعديله أو معاينته بتعديلات حية.");
                }

                return DeserializeAndValidateFinalizedSnapshot(auditId, persistedReport);
            }

            var requirements = await _db.IsoRequirements
                .Include(r => r.IsoClause)
                .AsNoTracking()
                .Where(r => r.IsoClause.IsoStandardId == audit.IsoStandardId)
                .OrderBy(r => r.IsoClause.ClauseNumber)
                .ThenBy(r => r.RequirementCode)
                .ToListAsync();

            var scopeCls = await _db.AuditScopeClassifications
                .AsNoTracking()
                .Where(s => s.AuditId == auditId)
                .ToListAsync();
            var clsByReq = scopeCls.ToDictionary(s => s.IsoRequirementId, s => s);

            var ratification = await _db.CatalogRatifications
                .AsNoTracking()
                .Where(c => c.IsoStandardId == audit.IsoStandardId && c.RatificationStatus == "Ratified")
                .OrderByDescending(c => c.RatifiedAtUtc)
                .FirstOrDefaultAsync();

            var scopeSnapshot = await _db.AuditScopeSnapshots
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.AuditId == auditId);

            var exemption = await _db.AuditScopeExemptions
                .AsNoTracking()
                .Where(e => e.AuditId == auditId)
                .OrderByDescending(e => e.AuthorizedAtUtc)
                .FirstOrDefaultAsync();

            var mappings = await _db.EvidenceRequirementMappings
                .Include(m => m.EvidenceVersion)
                    .ThenInclude(v => v.EvidenceDocument)
                .AsNoTracking()
                .Where(m => m.AuditId == auditId)
                .ToListAsync();

            var versions = await _db.EvidenceVersions
                .Include(v => v.EvidenceDocument)
                .AsNoTracking()
                .Where(v => v.AuditId == auditId)
                .ToListAsync();

            var findings = await _db.AuditFindings
                .Include(f => f.IsoRequirement)
                    .ThenInclude(r => r!.IsoClause)
                .Include(f => f.ChecklistQuestion)
                    .ThenInclude(q => q!.Domain)
                .Include(f => f.LoggedByUser)
                .AsNoTracking()
                .Where(f => f.AuditId == auditId)
                .OrderBy(f => f.LoggedAtUtc)
                .ToListAsync();

            var officialFindings = findings.Select(f => new OfficialFindingReportItemDto
            {
                FindingId = f.Id,
                RequirementCode = f.IsoRequirement?.RequirementCode ?? f.ChecklistQuestion?.QuestionCode ?? "CHECKLIST",
                ClauseNumber = f.IsoRequirement?.IsoClause?.ClauseNumber ?? f.ChecklistQuestion?.Domain?.DomainCode ?? "ZU-BOOK",
                FindingType = f.FindingType,
                Severity = string.Equals(f.FindingType, "MajorNonConformance", StringComparison.OrdinalIgnoreCase)
                    ? "Major"
                    : (string.Equals(f.FindingType, "Observation", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(f.FindingType, "OpportunityForImprovement", StringComparison.OrdinalIgnoreCase)
                        ? "Observation"
                        : "Minor"),
                Status = f.Status,
                Description = f.Description,
                EvidenceCitation = FormatEvidenceCitationForFinding(f, mappings),
                CreatedAtUtc = f.LoggedAtUtc
            }).ToList();

            var totalReqs = requirements.Count;
            var applicableReqs = requirements.Where(r =>
                clsByReq.TryGetValue(r.Id, out var c) &&
                string.Equals(c.ApplicabilityStatus, "Applicable", StringComparison.OrdinalIgnoreCase)).ToList();
            var applicableCount = applicableReqs.Count;
            var notApplicableCount = scopeCls.Count(s => string.Equals(s.ApplicabilityStatus, "NotApplicable", StringComparison.OrdinalIgnoreCase));
            var unclassifiedCount = Math.Max(0, totalReqs - scopeCls.Count(s =>
                string.Equals(s.ApplicabilityStatus, "Applicable", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s.ApplicabilityStatus, "NotApplicable", StringComparison.OrdinalIgnoreCase)));

            var docCount = versions.Select(v => v.EvidenceDocumentId).Distinct().Count();
            var activePassedCount = versions.Count(v => v.LifecycleStatus == "Active" && v.FileSecurityScanStatus == "Passed");
            var pendingScanCount = versions.Count(v => v.FileSecurityScanStatus == "PendingScan");
            var failedScanCount = versions.Count(v => v.FileSecurityScanStatus == "Failed" || v.FileSecurityScanStatus == "Quarantined");

            var validSufficientMappings = mappings.Where(m =>
                m.IsActive &&
                m.MappingOperationalStatus == "Active" &&
                m.SufficiencyStatus == "Sufficient" &&
                m.EvidenceVersion.LifecycleStatus == "Active" &&
                m.EvidenceVersion.FileSecurityScanStatus == "Passed").ToList();

            var sufficientCount = validSufficientMappings.Count;
            var applicableReqIds = applicableReqs.Select(r => r.Id).ToHashSet();
            var coveredApplicableIds = validSufficientMappings
                .Where(m => applicableReqIds.Contains(m.IsoRequirementId))
                .Select(m => m.IsoRequirementId)
                .Distinct()
                .ToHashSet();

            double? compliancePct = null;
            double legacyCoveragePct = 0.0;
            if (applicableCount > 0)
            {
                compliancePct = Math.Round((coveredApplicableIds.Count * 100.0) / applicableCount, 1);
                legacyCoveragePct = compliancePct.Value;
            }
            else if (totalReqs > 0 && unclassifiedCount == 0 && exemption != null)
            {
                compliancePct = null; // Explicitly null for Zero-Applicability exemption
                legacyCoveragePct = 0.0;
            }

            // Linked policies from explicit QualityPolicyAuditLinks + unit active policies
            var auditPolicyLinks = await _db.QualityPolicyAuditLinks
                .Include(l => l.QualityPolicy)
                    .ThenInclude(p => p.Versions)
                .Include(l => l.QualityPolicyVersion)
                .AsNoTracking()
                .Where(l => l.AuditId == auditId && l.IsActive)
                .ToListAsync();

            var unitPolicies = await _policyService.GetPoliciesAsync(unitCode: audit.OrganizationalUnitCode);
            var activePolicies = unitPolicies.Where(p => p.Status == "Active" || p.Status == "UnderReview").ToList();

            var linkedPolicyCitations = new List<ReportLinkedPolicyCitationDto>();
            var citedPolicyIds = new HashSet<Guid>();
            foreach (var link in auditPolicyLinks)
            {
                citedPolicyIds.Add(link.QualityPolicyId);
                var ver = link.QualityPolicyVersion
                          ?? link.QualityPolicy.Versions.FirstOrDefault(v => v.Id == link.QualityPolicy.CurrentVersionId)
                          ?? link.QualityPolicy.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();

                linkedPolicyCitations.Add(new ReportLinkedPolicyCitationDto
                {
                    PolicyCode = link.QualityPolicy.PolicyCode,
                    Version = ver?.VersionLabel ?? $"{link.QualityPolicy.CurrentVersionNumber}.0",
                    TitleAr = ver?.TitleAr ?? link.QualityPolicy.PolicyCode,
                    TitleEn = ver?.TitleEn ?? link.QualityPolicy.PolicyCode,
                    Status = link.QualityPolicy.Status,
                    IsoClauseReference = ver?.IsoClauseReference,
                    Sha256Hash = ver?.Sha256Hash,
                    DocumentReference = ver?.DocumentReference
                });
            }
            foreach (var pol in activePolicies)
            {
                if (citedPolicyIds.Add(pol.Id))
                {
                    linkedPolicyCitations.Add(new ReportLinkedPolicyCitationDto
                    {
                        PolicyCode = pol.PolicyCode,
                        Version = pol.Version,
                        TitleAr = pol.TitleAr,
                        TitleEn = pol.TitleEn,
                        Status = pol.Status,
                        IsoClauseReference = pol.IsoClauseReference,
                        Sha256Hash = pol.Sha256Hash,
                        DocumentReference = pol.DocumentReference
                    });
                }
            }

            var aiBundle = await _aiAdvisoryService.GetDraftBundleAsync(auditId);
            var reviewedAi = aiBundle.Drafts
                .Where(d => d.QmDecisionStatus == "Accepted" || d.QmDecisionStatus == "EditedAndAccepted" || d.QmDecisionStatus == "Overridden")
                .ToList();

            var reportNumber = persistedReport?.ReportNumber
                ?? $"ZU-ISO-RPT-{audit.CreatedAtUtc:yyyyMMdd}-{audit.Id.ToString("N")[..6].ToUpperInvariant()}";

            var auditTypeCode = NormalizeAuditType(overrides?.AuditType ?? persistedReport?.AuditType);
            var (auditTypeAr, auditTypeEn) = auditTypeCode switch
            {
                "FollowUp" => ("متابعة", "Follow-Up"),
                "Special" => ("استثنائي / خاص", "Special"),
                _ => ("دوري", "Periodic")
            };

            var auditorNameAr = overrides?.AuditorNameOverride
                ?? persistedReport?.AuditorSignOffName
                ?? audit.LeadAuditorNameAr
                ?? caller.FullNameAr;

            // Section 2: Scope Requirement Items
            var scopeItems = requirements.Select(req =>
            {
                clsByReq.TryGetValue(req.Id, out var cls);
                var appStatus = cls?.ApplicabilityStatus ?? "NotClassified";
                var reqMappings = mappings.Where(m => m.IsoRequirementId == req.Id && m.IsActive).ToList();
                var (evStateAr, evStateEn) = SummarizeRequirementEvidenceState(appStatus, reqMappings);

                return new ReportScopeRequirementItemDto
                {
                    ClauseNumber = req.IsoClause.ClauseNumber,
                    RequirementCode = req.RequirementCode,
                    DescriptionAr = req.DescriptionAr,
                    DescriptionEn = req.DescriptionEn,
                    ApplicabilityStatus = appStatus,
                    NonApplicabilityJustification = cls?.NonApplicabilityJustification,
                    EvidenceStateAr = evStateAr,
                    EvidenceStateEn = evStateEn
                };
            }).ToList();

            // Section 4: Strengths (Applicable + sufficient Passed Active evidence + zero open NC finding)
            var ncReqIds = findings
                .Where(f => f.IsoRequirementId.HasValue
                            && !string.Equals(f.FindingType, "Observation", StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(f.FindingType, "OpportunityForImprovement", StringComparison.OrdinalIgnoreCase))
                .Select(f => f.IsoRequirementId!.Value)
                .ToHashSet();

            var strengths = new List<ReportStrengthItemDto>();
            int sIdx = 1;
            foreach (var req in applicableReqs)
            {
                if (ncReqIds.Contains(req.Id)) continue;
                if (!coveredApplicableIds.Contains(req.Id)) continue;

                strengths.Add(new ReportStrengthItemDto
                {
                    Index = sIdx++,
                    ClauseNumber = req.IsoClause.ClauseNumber,
                    RequirementCode = req.RequirementCode,
                    DescriptionAr = $"استيفاء المتطلب {req.RequirementCode} ({req.DescriptionAr}) بأدلة موثقة ومفحوصة.",
                    DescriptionEn = $"Requirement {req.RequirementCode} ({req.DescriptionEn}) satisfied with verified and scanned evidence.",
                    EvidenceCitation = FormatEvidenceCitationForRequirement(req.Id, validSufficientMappings)
                });
            }

            // Section 5: Non-Conformities (strictly from real AuditFindings)
            var nonConformities = new List<ReportNonConformityItemDto>();
            int ncIdx = 1;
            foreach (var f in findings.Where(f =>
                string.Equals(f.FindingType, "NonConformance", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(f.FindingType, "MajorNonConformance", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(f.FindingType, "MinorNonConformance", StringComparison.OrdinalIgnoreCase)))
            {
                var clauseNum = f.IsoRequirement?.IsoClause?.ClauseNumber ?? f.ChecklistQuestion?.Domain?.DomainCode ?? "ZU-BOOK";
                var reqCode = f.IsoRequirement?.RequirementCode ?? f.ChecklistQuestion?.QuestionCode ?? "CHECKLIST";
                var refLabel = f.IsoRequirement != null
                    ? $"{audit.StandardCode} Clause {clauseNum} ({reqCode})"
                    : $"ZU Checklist Domain {clauseNum} ({reqCode})";

                nonConformities.Add(new ReportNonConformityItemDto
                {
                    Index = ncIdx++,
                    FindingId = f.Id,
                    ClauseNumber = clauseNum,
                    RequirementCode = reqCode,
                    Description = f.Description,
                    Reference = refLabel,
                    EvidenceCitation = FormatEvidenceCitationForFinding(f, mappings),
                    Severity = string.Equals(f.FindingType, "MajorNonConformance", StringComparison.OrdinalIgnoreCase) ? "Major" : "Minor",
                    Status = f.Status,
                    LoggedByNameAr = f.LoggedByUser?.FullNameAr ?? "مدير الجودة",
                    LoggedAtUtc = f.LoggedAtUtc
                });
            }

            // Section 6: Opportunities for Improvement (real observations + partial/missing evidence gaps + accepted AI advisory)
            var opportunities = new List<ReportOpportunityItemDto>();
            int opIdx = 1;
            foreach (var f in findings.Where(f =>
                string.Equals(f.FindingType, "Observation", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(f.FindingType, "OpportunityForImprovement", StringComparison.OrdinalIgnoreCase)))
            {
                var clauseNum = f.IsoRequirement?.IsoClause?.ClauseNumber ?? f.ChecklistQuestion?.Domain?.DomainCode ?? "ZU-BOOK";
                var reqCode = f.IsoRequirement?.RequirementCode ?? f.ChecklistQuestion?.QuestionCode ?? "CHECKLIST";
                opportunities.Add(new ReportOpportunityItemDto
                {
                    Index = opIdx++,
                    AreaAr = f.IsoRequirement != null ? $"البند {clauseNum} ({reqCode})" : $"المجال {clauseNum} ({reqCode})",
                    AreaEn = f.IsoRequirement != null ? $"Clause {clauseNum} ({reqCode})" : $"Domain {clauseNum} ({reqCode})",
                    Observation = f.Description,
                    ImpactAr = "تحسين اتساق التطبيق وتقليل احتمالية تحوله إلى عدم مطابقة.",
                    ImpactEn = "Strengthen implementation consistency and prevent recurrence or escalation.",
                    SourceCitation = $"Authoritative Observation ({f.Id.ToString("N")[..8]})"
                });
            }

            foreach (var req in applicableReqs.Where(r => !coveredApplicableIds.Contains(r.Id)))
            {
                var hasPartial = mappings.Any(m => m.IsoRequirementId == req.Id && m.IsActive && m.MappingOperationalStatus == "Active");
                opportunities.Add(new ReportOpportunityItemDto
                {
                    Index = opIdx++,
                    AreaAr = $"تغطية البند {req.IsoClause.ClauseNumber} ({req.RequirementCode})",
                    AreaEn = $"Coverage for Clause {req.IsoClause.ClauseNumber} ({req.RequirementCode})",
                    Observation = hasPartial
                        ? $"الأدلة المرفوعة للمتطلب {req.RequirementCode} قيد الاستكمال أو لم تستوفِ حالة Sufficient + Active/Passed بعد."
                        : $"لم يتم ربط دليل فعّال ومفحوص وكافٍ للمتطلب المنطبق {req.RequirementCode}.",
                    ImpactAr = "استكمال حوكمة التوثيق ورفع الجاهزية للاعتماد.",
                    ImpactEn = "Complete evidence traceability and strengthen audit readiness.",
                    SourceCitation = FormatEvidenceCitationForRequirement(req.Id, mappings)
                });
            }

            foreach (var ai in reviewedAi.Where(d => !string.Equals(d.QmFinalCategory ?? d.AiConclusionCategory, "Compliant", StringComparison.OrdinalIgnoreCase)))
            {
                opportunities.Add(new ReportOpportunityItemDto
                {
                    Index = opIdx++,
                    AreaAr = $"مقترح استشاري مراجَع — {ai.ItemCode}",
                    AreaEn = $"Reviewed AI Advisory — {ai.ItemCode}",
                    Observation = ai.SummaryAr,
                    ImpactAr = $"ملاحظة استشارية اعتمدها مدير الجودة ({ai.QmDecisionStatus}).",
                    ImpactEn = $"Advisory observation reviewed by Quality Manager ({ai.QmDecisionStatus}).",
                    SourceCitation = $"AI Advisory Draft {ai.DraftId} (Advisory Only)"
                });
            }

            // Section 7: Recommendations (authoritative findings + standalone report recommendations + reviewed AI)
            var recommendations = new List<ReportRecommendationItemDto>();
            int rIdx = 1;
            foreach (var f in findings)
            {
                bool isNc = f.FindingType.Contains("NonConformance", StringComparison.OrdinalIgnoreCase);
                var targetCode = f.IsoRequirement?.RequirementCode ?? f.ChecklistQuestion?.QuestionCode ?? "CHECKLIST";
                recommendations.Add(new ReportRecommendationItemDto
                {
                    Index = rIdx++,
                    RecommendationAr = !string.IsNullOrWhiteSpace(f.CorrectiveActionResponse)
                        ? f.CorrectiveActionResponse!
                        : $"معالجة الملاحظة المسجلة على {targetCode}: {f.Description}",
                    RecommendationEn = !string.IsNullOrWhiteSpace(f.CorrectiveActionResponse)
                        ? f.CorrectiveActionResponse!
                        : $"Address logged finding under {targetCode}: {f.Description}",
                    ActionTypeAr = isNc ? "تصحيحية" : "تحسينية / وقائية",
                    ActionTypeEn = isNc ? "Corrective" : "Preventive / Improvement",
                    ResponsibleAr = audit.OrganizationalUnitNameAr,
                    ResponsibleEn = audit.OrganizationalUnitNameEn,
                    Timeline = f.ResponseDueDate.ToString("yyyy-MM-dd"),
                    Provenance = "AuthoritativeDb"
                });
            }

            var standaloneRecs = await _db.OfficialAuditReportRecommendations
                .Include(r => r.ChecklistQuestion)
                .AsNoTracking()
                .Where(r => r.AuditId == auditId && r.IsActive)
                .OrderBy(r => r.CreatedAtUtc)
                .ToListAsync();

            foreach (var sr in standaloneRecs)
            {
                recommendations.Add(new ReportRecommendationItemDto
                {
                    Index = rIdx++,
                    RecommendationId = sr.Id,
                    ChecklistQuestionCode = sr.ChecklistQuestion?.QuestionCode,
                    RecommendationAr = sr.RecommendationAr,
                    RecommendationEn = string.IsNullOrWhiteSpace(sr.RecommendationEn) ? sr.RecommendationAr : sr.RecommendationEn,
                    ActionTypeAr = sr.ActionTypeAr,
                    ActionTypeEn = sr.ActionTypeEn,
                    ResponsibleAr = sr.ResponsibleAr,
                    ResponsibleEn = sr.ResponsibleEn,
                    Timeline = sr.Timeline,
                    Provenance = sr.Provenance
                });
            }

            foreach (var ai in reviewedAi.Where(d => d.PromotedFindingId == null))
            {
                recommendations.Add(new ReportRecommendationItemDto
                {
                    Index = rIdx++,
                    RecommendationAr = $"[استشاري مراجَع] متابعة المتطلب {ai.ItemCode}: {ai.SummaryAr}",
                    RecommendationEn = $"[Reviewed Advisory] Follow up on {ai.ItemCode}: {ai.SummaryAr}",
                    ActionTypeAr = "استشارية مراجَعة",
                    ActionTypeEn = "Reviewed Advisory",
                    ResponsibleAr = audit.OrganizationalUnitNameAr,
                    ResponsibleEn = audit.OrganizationalUnitNameEn,
                    Timeline = audit.EndDate.ToString("yyyy-MM-dd"),
                    Provenance = "ReviewedAiAdvisory"
                });
            }

            // Section 8: Overall Assessment via isolated institutional policy
            var majorNcCount = nonConformities.Count(n => n.Severity == "Major");
            var minorOrObsCount = nonConformities.Count(n => n.Severity != "Major") +
                findings.Count(f => string.Equals(f.FindingType, "Observation", StringComparison.OrdinalIgnoreCase));

            var explicitRating = overrides?.ComplianceLevel ?? persistedReport?.ComplianceLevelEn ?? audit.FinalComplianceRating;
            if (!isFinalizing && string.IsNullOrWhiteSpace(overrides?.ComplianceLevel) && persistedReport == null)
            {
                explicitRating = audit.FinalComplianceRating;
            }
            var explicitRisk = overrides?.RiskLevel ?? persistedReport?.RiskLevelEn;

            var assessmentEval = _compliancePolicy.EvaluateAssessmentLabels(
                explicitRating,
                explicitRisk,
                compliancePct,
                majorNcCount,
                minorOrObsCount,
                unclassifiedCount,
                pendingScanCount);

            var explicitInstitutionalRating = overrides?.InstitutionalRating ?? persistedReport?.InstitutionalRatingAr;
            var (institutionalRatingAr, institutionalRatingEn) = _compliancePolicy.ResolveOfficialInstitutionalRating(
                explicitInstitutionalRating,
                audit.FinalComplianceRating);

            var (closureStatusAr, closureStatusEn) = audit.FinalComplianceRating?.Trim() switch
            {
                "Compliant" => ("ممتثل (إغلاق التدقيق)", "Compliant (Audit Closure)"),
                "PartiallyCompliant" => ("امتثال جزئي (إغلاق التدقيق)", "Partially Compliant (Audit Closure)"),
                "NonCompliant" => ("غير ممتثل (إغلاق التدقيق)", "Non-Compliant (Audit Closure)"),
                _ => ("لم يُغلق التدقيق بعد", "Audit Not Closed Yet")
            };

            var checklistAppendix = _checklistService != null
                ? await _checklistService.BuildReportAppendixAsync(auditId)
                : null;

            var hasIncompleteData = unclassifiedCount > 0 || pendingScanCount > 0 || failedScanCount > 0 ||
                                    !string.Equals(audit.CurrentStatus, "Closed", StringComparison.OrdinalIgnoreCase);

            var dataNotesAr = new List<string>();
            var dataNotesEn = new List<string>();
            if (unclassifiedCount > 0)
            {
                dataNotesAr.Add($"يوجد {unclassifiedCount} متطلب غير مصنف في النطاق حتى الآن.");
                dataNotesEn.Add($"{unclassifiedCount} catalog requirements remain unclassified.");
            }
            if (pendingScanCount > 0)
            {
                dataNotesAr.Add($"يوجد {pendingScanCount} نسخة دليل بانتظار نتائج الفحص الأمني.");
                dataNotesEn.Add($"{pendingScanCount} evidence version(s) are pending security scan.");
            }
            if (failedScanCount > 0)
            {
                dataNotesAr.Add($"يوجد {failedScanCount} نسخة دليل مرفوضة أو محجورة أمنياً (Failed/Quarantined).");
                dataNotesEn.Add($"{failedScanCount} evidence version(s) failed security scan or are quarantined.");
            }
            if (exemption != null)
            {
                dataNotesAr.Add($"تم تسجيل إعفاء صلاحية صفرية بموجب القرار {exemption.DecreeReference}.");
                dataNotesEn.Add($"Zero-applicability exemption authorized under decree {exemption.DecreeReference}.");
            }

            var pctDisplayAr = compliancePct.HasValue
                ? $"{compliancePct.Value:0.0}% ({coveredApplicableIds.Count} من أصل {applicableCount} متطلب منطبق)"
                : (exemption != null
                    ? "غير منطبق — إعفاء صلاحية صفرية بقرار رسمي"
                    : "غير محتسبة — النطاق غير مصنف بالمتطلبات المنطبقة");
            var pctDisplayEn = compliancePct.HasValue
                ? $"{compliancePct.Value:0.0}% ({coveredApplicableIds.Count}/{applicableCount} applicable requirements)"
                : (exemption != null
                    ? "Not Applicable — Authorized Zero-Applicability Exemption"
                    : "Not Computed — No Applicable Requirements Classified Yet");

            // Section 9: Conclusion
            var defaultConclusionAr = string.Equals(audit.CurrentStatus, "Closed", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(audit.ClosureSummary)
                ? audit.ClosureSummary!
                : $"تم فحص نطاق تدقيق {audit.OrganizationalUnitNameAr} وفق المعيار {audit.StandardCode}. تغطية المتطلبات المنطبقة بالأدلة المفحوصة والكافية: {pctDisplayAr}. الملاحظات الرسمية المسجلة: {findings.Count} (منها {nonConformities.Count} عدم مطابقة).";
            var defaultConclusionEn = string.Equals(audit.CurrentStatus, "Closed", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(audit.ClosureSummary)
                ? audit.ClosureSummary!
                : $"Audit of {audit.OrganizationalUnitNameEn} against {audit.StandardCode}. Evidence coverage for applicable requirements: {pctDisplayEn}. Total official findings logged: {findings.Count} ({nonConformities.Count} non-conformities).";

            var conclusionAr = overrides?.ConclusionSummaryAr ?? persistedReport?.ConclusionSummaryAr ?? defaultConclusionAr;
            var conclusionEn = overrides?.ConclusionSummaryEn ?? persistedReport?.ConclusionSummaryEn ?? defaultConclusionEn;

            // Section 10: Approvals
            var activeUnitQoUserIds = (await _db.UserRoleAssignments
                .AsNoTracking()
                .Where(r => r.RoleName == "ROLE_QUALITY_OFFICER"
                    && r.OrganizationalUnitId == audit.OrganizationalUnitId
                    && r.RevokedAtUtc == null)
                .Select(r => r.UserId)
                .ToListAsync())
                .ToHashSet();

            var assignedUnitOfficer = await _db.QualityOfficerAppointments
                .Include(a => a.NewOfficerUser)
                .AsNoTracking()
                .Where(a => a.OrganizationalUnitId == audit.OrganizationalUnitId
                    && a.AppointmentStatus == "Active"
                    && a.EffectiveToUtc == null
                    && a.NewOfficerUser != null
                    && a.NewOfficerUser.IsActive
                    && activeUnitQoUserIds.Contains(a.NewOfficerUserId))
                .OrderByDescending(a => a.EffectiveFromUtc)
                .FirstOrDefaultAsync();

            var entityRepName = overrides?.EntityRepresentativeName
                ?? persistedReport?.EntityRepresentativeSignOffName
                ?? assignedUnitOfficer?.NewOfficerUser?.FullNameAr
                ?? "غير محدد (الجهة الخاضعة للتدقيق)";

            var finalizedByNameAr = isFinalizing
                ? caller.FullNameAr
                : persistedReport?.FinalizedByUser?.FullNameAr;
            var finalizedByNameEn = isFinalizing
                ? caller.FullNameEn
                : persistedReport?.FinalizedByUser?.FullNameEn;
            var finalizedAtUtc = persistedReport?.FinalizedAtUtc;

            var signatures = new List<ReportSignatureRowDto>
            {
                new()
                {
                    RoleAr = "القائم بالتدقيق (المدقق)",
                    RoleEn = "Auditor",
                    NameAr = auditorNameAr,
                    NameEn = auditorNameAr,
                    SignOffStatusAr = isFinalizing || persistedReport != null ? "مُثبت في التقرير" : "معاينة مسودة",
                    SignOffStatusEn = isFinalizing || persistedReport != null ? "Recorded" : "Draft Preview",
                    SignedAtUtc = finalizedAtUtc
                },
                new()
                {
                    RoleAr = "رئيس الفريق (اعتماد مدير الجودة في V1)",
                    RoleEn = "Team Lead (Quality Manager Authority — V1)",
                    NameAr = finalizedByNameAr ?? "بانتظار اعتماد مدير الجودة",
                    NameEn = finalizedByNameEn ?? "Pending Quality Manager Sign-Off",
                    SignOffStatusAr = isFinalizing || persistedReport != null ? "معتمد رسمياً" : "قيد المراجعة — غير معتمد",
                    SignOffStatusEn = isFinalizing || persistedReport != null ? "Officially Finalized" : "Pending Finalization",
                    SignedAtUtc = isFinalizing ? DateTime.UtcNow : finalizedAtUtc
                },
                new()
                {
                    RoleAr = "ممثل الجهة الخاضعة للتدقيق (ممثل الجهة)",
                    RoleEn = "Entity Representative",
                    NameAr = entityRepName,
                    NameEn = entityRepName,
                    SignOffStatusAr = persistedReport?.EntityRepresentativeSignOffName != null || !string.IsNullOrWhiteSpace(overrides?.EntityRepresentativeName)
                        ? "مُسجّل بالاعتماد"
                        : "بانتظار التوقيع / التسجيل",
                    SignOffStatusEn = persistedReport?.EntityRepresentativeSignOffName != null || !string.IsNullOrWhiteSpace(overrides?.EntityRepresentativeName)
                        ? "Recorded"
                        : "Pending Representative Entry",
                    SignedAtUtc = null
                }
            };

            return new OfficialAuditReportDto
            {
                ReportNumber = reportNumber,
                ReportStatus = isFinalizing ? "Finalized" : (persistedReport?.ReportStatus ?? "DraftPreview"),
                GeneratedAtUtc = DateTime.UtcNow,
                GeneratedByNameAr = caller.FullNameAr,
                GeneratedByNameEn = caller.FullNameEn,
                Audit = audit,
                TotalCatalogRequirements = totalReqs,
                ClassifiedRequirementsCount = scopeCls.Count,
                ApplicableRequirementsCount = applicableCount,
                NotApplicableRequirementsCount = notApplicableCount,
                TotalEvidenceDocuments = docCount,
                ActivePassedEvidenceVersions = activePassedCount,
                PendingScanEvidenceVersions = pendingScanCount,
                FailedOrQuarantinedVersions = failedScanCount,
                SufficientMappingsCount = sufficientCount,
                ApplicablePolicies = activePolicies,
                OfficialFindings = officialFindings,
                ReviewedAiDrafts = reviewedAi,
                EvidenceCoveragePercentage = legacyCoveragePct,
                OverallStatementAr = conclusionAr,
                OverallStatementEn = conclusionEn,
                SectionsCatalog = OfficialManualSections,
                Section1GeneralInfo = new ReportSection1GeneralInfoDto
                {
                    AuditedEntityAr = audit.OrganizationalUnitNameAr,
                    AuditedEntityEn = audit.OrganizationalUnitNameEn,
                    AuditedEntityCode = audit.OrganizationalUnitCode,
                    AuditTypeCode = auditTypeCode,
                    AuditTypeAr = auditTypeAr,
                    AuditTypeEn = auditTypeEn,
                    AuditStartDate = audit.StartDate,
                    AuditEndDate = audit.EndDate,
                    AuditorNameAr = auditorNameAr,
                    AuditorNameEn = auditorNameAr,
                    ReferenceStandardAr = $"{audit.StandardTitleAr} ({audit.StandardCode})",
                    ReferenceStandardEn = $"{audit.StandardCode} — {audit.StandardTitleAr}",
                    ReportNumber = reportNumber,
                    AuditCycleCode = audit.AuditCycleCode ?? "N/A",
                    CurrentAuditStatus = audit.CurrentStatus,
                    AuthorizationGateStatus = checklistAppendix?.AuthorizationGateStatus ?? persistedReport?.AuthorizationStatusSnapshot ?? "PendingCurrentAuthorization",
                    AuthorizationProgrammeRef = checklistAppendix?.AuthorizationProgrammeRef ?? persistedReport?.AuthorizationRefSnapshot,
                    AuthorizationCycleLabel = checklistAppendix?.AuthorizationCycleLabel ?? persistedReport?.AuthorizationCycleSnapshot,
                    AuthorizationProvenanceStatus = checklistAppendix?.AuthorizationProvenanceStatus ?? persistedReport?.AuthorizationProvenanceSnapshot,
                    AuthorizationIssuingAuthority = checklistAppendix?.AuthorizationIssuingAuthority ?? persistedReport?.AuthorizationIssuingAuthoritySnapshot,
                    AuthorizationDocumentTitle = checklistAppendix?.AuthorizationDocumentTitle ?? persistedReport?.AuthorizationDocTitleSnapshot,
                    AuthorizationSourceDocumentId = checklistAppendix?.AuthorizationSourceDocumentId ?? persistedReport?.AuthorizationSourceDocIdSnapshot
                },
                Section2AuditScope = new ReportSection2AuditScopeDto
                {
                    ScopeNarrativeAr = $"تغطي عملية التدقيق متطلبات المعيار {audit.StandardCode} المنطبقة على {audit.OrganizationalUnitNameAr} ({audit.OrganizationalUnitCode}).",
                    ScopeNarrativeEn = $"This audit covers {audit.StandardCode} requirements applicable to {audit.OrganizationalUnitNameEn} ({audit.OrganizationalUnitCode}).",
                    IsScopeRatified = audit.IsScopeRatified || ratification != null || scopeSnapshot != null,
                    ScopeRatifiedAtUtc = scopeSnapshot?.RatifiedAtUtc ?? ratification?.RatifiedAtUtc,
                    CatalogSha256Fingerprint = scopeSnapshot?.CatalogSha256Fingerprint ?? ratification?.CatalogSha256Fingerprint,
                    ScopeSnapshotSha256 = scopeSnapshot?.ScopeSnapshotSha256 ?? audit.ScopeSnapshotSha256,
                    TotalRequirementsCount = totalReqs,
                    ClassifiedRequirementsCount = scopeCls.Count,
                    ApplicableRequirementsCount = applicableCount,
                    NotApplicableRequirementsCount = notApplicableCount,
                    UnclassifiedRequirementsCount = unclassifiedCount,
                    ExemptionDecreeReference = exemption?.DecreeReference,
                    ExemptionJustification = exemption?.Justification,
                    Requirements = scopeItems,
                    LinkedPolicies = linkedPolicyCitations
                },
                Section3Methodology = new ReportSection3MethodologyDto
                {
                    ExecutionTraceSummaryAr = $"تم التحقق من {docCount} وثيقة دليل ({activePassedCount} نسخة مقبولة أمنياً Active/Passed، {pendingScanCount} قيد الفحص، {failedScanCount} مرفوضة/محجورة) وسجل {audit.Transitions.Count} انتقال سير عمل رسمي.",
                    ExecutionTraceSummaryEn = $"Verified {docCount} evidence document(s) ({activePassedCount} Active/Passed, {pendingScanCount} PendingScan, {failedScanCount} Failed/Quarantined) across {audit.Transitions.Count} official workflow transitions.",
                    EvidenceDocumentsCount = docCount,
                    ActivePassedVersionsCount = activePassedCount,
                    PendingScanVersionsCount = pendingScanCount,
                    FailedOrQuarantinedVersionsCount = failedScanCount,
                    WorkflowHistory = audit.Transitions
                },
                Section4Strengths = strengths,
                Section5NonConformities = nonConformities,
                Section6OpportunitiesForImprovement = opportunities,
                Section7Recommendations = recommendations,
                Section8OverallAssessment = new ReportSection8OverallAssessmentDto
                {
                    ComplianceLevelAr = assessmentEval.ComplianceLevelAr,
                    ComplianceLevelEn = assessmentEval.ComplianceLevelEn,
                    InstitutionalRatingAr = institutionalRatingAr,
                    InstitutionalRatingEn = institutionalRatingEn,
                    WorkflowClosureStatusAr = closureStatusAr,
                    WorkflowClosureStatusEn = closureStatusEn,
                    CompliancePercentage = compliancePct,
                    CompliancePercentageDisplayAr = pctDisplayAr,
                    CompliancePercentageDisplayEn = pctDisplayEn,
                    RiskLevelAr = assessmentEval.RiskLevelAr,
                    RiskLevelEn = assessmentEval.RiskLevelEn,
                    ThresholdPolicyNoteAr = assessmentEval.ThresholdPolicyNoteAr,
                    ThresholdPolicyNoteEn = assessmentEval.ThresholdPolicyNoteEn,
                    HasIncompleteData = hasIncompleteData,
                    DataCompletenessNoteAr = string.Join(" ", dataNotesAr),
                    DataCompletenessNoteEn = string.Join(" ", dataNotesEn)
                },
                Section9Conclusion = new ReportSection9ConclusionDto
                {
                    ConclusionAr = conclusionAr,
                    ConclusionEn = conclusionEn,
                    MissingDataNoticeAr = dataNotesAr.Count > 0 ? $"تنويه اكتمال البيانات: {string.Join(" ", dataNotesAr)}" : string.Empty,
                    MissingDataNoticeEn = dataNotesEn.Count > 0 ? $"Data Completeness Notice: {string.Join(" ", dataNotesEn)}" : string.Empty
                },
                Section10Approvals = new ReportSection10ApprovalsDto
                {
                    Signatures = signatures,
                    FinalizedByNameAr = finalizedByNameAr,
                    FinalizedByNameEn = finalizedByNameEn,
                    FinalizedAtUtc = finalizedAtUtc,
                    ContentSha256 = persistedReport?.ContentSha256,
                    AuthorizationProvenanceStatus = checklistAppendix?.AuthorizationProvenanceStatus ?? persistedReport?.AuthorizationProvenanceSnapshot,
                    AuthorizationSourceDocumentId = checklistAppendix?.AuthorizationSourceDocumentId ?? persistedReport?.AuthorizationSourceDocIdSnapshot,
                    AuthorizationIssuingAuthority = checklistAppendix?.AuthorizationIssuingAuthority ?? persistedReport?.AuthorizationIssuingAuthoritySnapshot,
                    AuthorizationAttestedAtUtc = checklistAppendix?.AuthorizationAttestedAtUtc ?? persistedReport?.AuthorizationAttestedAtSnapshot
                },
                ChecklistAppendix = checklistAppendix
            };
        }

        private async Task<User> EnsureAuthorizedReportReaderAsync(AuditDetailDto audit, Guid callerUserId)
        {
            var authz = new Security.ResourceAuthorizationService(_db);
            var caller = await authz.GetCallerContextAsync(callerUserId);

            if (!caller.IsActiveUser)
            {
                throw new QualityManagerAuthorizationException(
                    "FORBIDDEN_ROLE",
                    "المستخدم غير موجود أو غير نشط ولا يملك صلاحية الوصول للتقارير الرسمية.");
            }

            var isAllowed = caller.IsQualityManager
                || (caller.IsLeadAuditor && audit.LeadAuditorUserId == callerUserId)
                || (caller.IsQualityOfficer && caller.ActiveUnitIds.Contains(audit.OrganizationalUnitId));

            if (isAllowed)
            {
                var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == callerUserId);
                return user;
            }

            throw new QualityManagerAuthorizationException(
                "FORBIDDEN_ROLE",
                "الوصول إلى التقرير الرسمي محصور بمدير الجودة أو المدقق/ضابط الجودة المعيّن على هذه العملية.");
        }

        private static string NormalizeAuditType(string? raw) => (raw ?? string.Empty).Trim() switch
        {
            "FollowUp" or "متابعة" => "FollowUp",
            "Special" or "استثنائي" or "خاص" => "Special",
            _ => "Periodic"
        };

        private static (string Ar, string En) SummarizeRequirementEvidenceState(string applicabilityStatus, List<EvidenceRequirementMapping> activeMappings)
        {
            if (string.Equals(applicabilityStatus, "NotApplicable", StringComparison.OrdinalIgnoreCase))
            {
                return ("غير منطبق (بمبرر موثق)", "Not Applicable (Justified)");
            }
            if (string.Equals(applicabilityStatus, "NotClassified", StringComparison.OrdinalIgnoreCase))
            {
                return ("غير مصنف بعد", "Not Classified Yet");
            }

            if (activeMappings.Count == 0)
            {
                return ("لا يوجد دليل مربوط", "No Evidence Linked");
            }

            var sufficientPassed = activeMappings.Count(m =>
                m.MappingOperationalStatus == "Active" &&
                m.SufficiencyStatus == "Sufficient" &&
                m.EvidenceVersion.LifecycleStatus == "Active" &&
                m.EvidenceVersion.FileSecurityScanStatus == "Passed");

            if (sufficientPassed > 0)
            {
                return ($"مستوفى بأدلة مقبولة ({sufficientPassed})", $"Satisfied with Passed Evidence ({sufficientPassed})");
            }

            return ($"قيد الاستكمال ({activeMappings.Count} ارتباط)", $"In Progress ({activeMappings.Count} mapping(s))");
        }

        private static string FormatEvidenceCitationForFinding(AuditFinding finding, IEnumerable<EvidenceRequirementMapping> mappings)
        {
            if (finding.IsoRequirementId.HasValue)
            {
                return FormatEvidenceCitationForRequirement(finding.IsoRequirementId.Value, mappings);
            }

            if (finding.ChecklistQuestion != null)
            {
                return $"قائمة التدقيق المؤسسية — سؤال {finding.ChecklistQuestion.QuestionCode}";
            }

            return "مرتبط بقائمة التدقيق المؤسسية / Institutional Checklist";
        }

        private static string FormatEvidenceCitationForRequirement(Guid? reqId, IEnumerable<EvidenceRequirementMapping> mappings)
        {
            if (!reqId.HasValue)
            {
                return "مرتبط بقائمة التدقيق المؤسسية / Institutional Checklist";
            }

            var matched = mappings
                .Where(m => m.IsoRequirementId == reqId.Value && m.IsActive && m.EvidenceVersion != null)
                .Select(m =>
                {
                    var docCode = m.EvidenceVersion.EvidenceDocument?.DocumentCode ?? m.EvidenceVersion.EvidenceDocumentId.ToString("N")[..8];
                    var hashPrefix = string.IsNullOrWhiteSpace(m.EvidenceVersion.Sha256Hash)
                        ? "no-hash"
                        : m.EvidenceVersion.Sha256Hash[..Math.Min(12, m.EvidenceVersion.Sha256Hash.Length)];
                    return $"{docCode} v{m.EvidenceVersion.VersionNumber} [{m.EvidenceVersion.FileSecurityScanStatus}/{m.SufficiencyStatus}] (SHA256:{hashPrefix})";
                })
                .Distinct()
                .ToList();

            return matched.Count == 0 ? "لا يوجد دليل مرفق / No evidence cited" : string.Join("; ", matched);
        }

        private static bool IsValidSha256Hex(string? value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 64) return false;
            foreach (var c in value)
            {
                var isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex) return false;
            }
            return true;
        }

        private static OfficialAuditReportDto DeserializeAndValidateFinalizedSnapshot(Guid auditId, OfficialAuditReport persistedReport)
        {
            if (string.IsNullOrWhiteSpace(persistedReport.SnapshotPayloadJson))
            {
                throw new TransitionValidationException(
                    "FINALIZED_REPORT_SNAPSHOT_MISSING",
                    "تعذر تحميل التقرير الرسمي المعتمد لأن لقطة التقرير المحفوظة مفقودة.");
            }

            if (!IsValidSha256Hex(persistedReport.ContentSha256))
            {
                throw new TransitionValidationException(
                    "FINALIZED_REPORT_METADATA_MISMATCH",
                    "توقيع المحتوى ContentSha256 في سجل التقرير المعتمد مفقود أو غير صالح.");
            }

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(persistedReport.SnapshotPayloadJson);
            }
            catch (JsonException)
            {
                throw new TransitionValidationException(
                    "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                    "تعذر تحميل التقرير الرسمي المعتمد لأن لقطة التقرير المحفوظة تالفة.");
            }

            using (doc)
            {
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    throw new TransitionValidationException(
                        "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                        "لقطة التقرير الرسمي المعتمد غير صالحة بنيوياً.");
                }

                static string RequireNonEmptyString(JsonElement parent, string propName, string context)
                {
                    if (!TryGetJsonPropertyIgnoreCase(parent, propName, out var el) ||
                        el.ValueKind != JsonValueKind.String ||
                        string.IsNullOrWhiteSpace(el.GetString()))
                    {
                        throw new TransitionValidationException(
                            "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                            $"لقطة التقرير الرسمي المعتمد تفتقد نصاً إلزامياً '{context}.{propName}'.");
                    }
                    return el.GetString()!;
                }

                static void RequireString(JsonElement parent, string propName, string context)
                {
                    if (!TryGetJsonPropertyIgnoreCase(parent, propName, out var el) || el.ValueKind != JsonValueKind.String)
                    {
                        throw new TransitionValidationException(
                            "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                            $"لقطة التقرير الرسمي المعتمد تفتقد أو تخالف نوع النص '{context}.{propName}'.");
                    }
                }

                static void RequireOptionalString(JsonElement parent, string propName, string context)
                {
                    if (TryGetJsonPropertyIgnoreCase(parent, propName, out var el) &&
                        el.ValueKind != JsonValueKind.Null &&
                        el.ValueKind != JsonValueKind.String)
                    {
                        throw new TransitionValidationException(
                            "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                            $"لقطة التقرير الرسمي المعتمد تخالف نوع النص الاختياري '{context}.{propName}'.");
                    }
                }

                static Guid RequireGuid(JsonElement parent, string propName, string context)
                {
                    if (!TryGetJsonPropertyIgnoreCase(parent, propName, out var el) ||
                        el.ValueKind != JsonValueKind.String ||
                        !Guid.TryParse(el.GetString(), out var guid) ||
                        guid == Guid.Empty)
                    {
                        throw new TransitionValidationException(
                            "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                            $"لقطة التقرير الرسمي المعتمد تفتقد أو تخالف نوع المعرف '{context}.{propName}'.");
                    }
                    return guid;
                }

                static void RequireOptionalGuid(JsonElement parent, string propName, string context)
                {
                    if (TryGetJsonPropertyIgnoreCase(parent, propName, out var el) &&
                        el.ValueKind != JsonValueKind.Null &&
                        (el.ValueKind != JsonValueKind.String || !Guid.TryParse(el.GetString(), out var guid) || guid == Guid.Empty))
                    {
                        throw new TransitionValidationException(
                            "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                            $"لقطة التقرير الرسمي المعتمد تخالف نوع المعرف الاختياري '{context}.{propName}'.");
                    }
                }

                static void RequireOptionalNumber(JsonElement parent, string propName, string context)
                {
                    if (TryGetJsonPropertyIgnoreCase(parent, propName, out var el) &&
                        el.ValueKind != JsonValueKind.Null &&
                        el.ValueKind != JsonValueKind.Number)
                    {
                        throw new TransitionValidationException(
                            "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                            $"لقطة التقرير الرسمي المعتمد تخالف نوع الرقم الاختياري '{context}.{propName}'.");
                    }
                }

                static void ValidateStringArray(JsonElement arrayEl, string context)
                {
                    var idx = 0;
                    foreach (var item in arrayEl.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.String)
                        {
                            throw new TransitionValidationException(
                                "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                                $"عنصر المصفوفة النصية '{context}[{idx}]' غير صالح.");
                        }
                        idx++;
                    }
                }

                static void RequireDateTime(JsonElement parent, string propName, string context)
                {
                    if (!TryGetJsonPropertyIgnoreCase(parent, propName, out var el) ||
                        el.ValueKind != JsonValueKind.String ||
                        !el.TryGetDateTime(out var dt) ||
                        dt == default)
                    {
                        throw new TransitionValidationException(
                            "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                            $"لقطة التقرير الرسمي المعتمد تفتقد أو تخالف صيغة التاريخ '{context}.{propName}'.");
                    }
                }

                static void RequireOptionalDateTime(JsonElement parent, string propName, string context)
                {
                    if (TryGetJsonPropertyIgnoreCase(parent, propName, out var el) &&
                        el.ValueKind != JsonValueKind.Null &&
                        (el.ValueKind != JsonValueKind.String || !el.TryGetDateTime(out _)))
                    {
                        throw new TransitionValidationException(
                            "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                            $"لقطة التقرير الرسمي المعتمد تخالف صيغة التاريخ الاختياري '{context}.{propName}'.");
                    }
                }

                static void RequireBool(JsonElement parent, string propName, string context)
                {
                    if (!TryGetJsonPropertyIgnoreCase(parent, propName, out var el) ||
                        (el.ValueKind != JsonValueKind.True && el.ValueKind != JsonValueKind.False))
                    {
                        throw new TransitionValidationException(
                            "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                            $"لقطة التقرير الرسمي المعتمد تفتقد أو تخالف نوع المنطق '{context}.{propName}'.");
                    }
                }

                static JsonElement RequireKind(JsonElement parent, string propName, JsonValueKind kind, string context)
                {
                    if (!TryGetJsonPropertyIgnoreCase(parent, propName, out var el) || el.ValueKind != kind)
                    {
                        throw new TransitionValidationException(
                            "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                            $"لقطة التقرير الرسمي المعتمد تفتقد أو تخالف نوع الحقل '{context}.{propName}'.");
                    }
                    return el;
                }

                static void ValidateObjectArray(JsonElement arrayEl, string context, Action<JsonElement, string> validateElement)
                {
                    var idx = 0;
                    foreach (var item in arrayEl.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.Object)
                        {
                            throw new TransitionValidationException(
                                "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                                $"عنصر المصفوفة '{context}[{idx}]' غير صالح.");
                        }
                        validateElement(item, $"{context}[{idx}]");
                        idx++;
                    }
                }

                var rootReportNo = RequireNonEmptyString(root, "reportNumber", "root");
                var rootStatus = RequireNonEmptyString(root, "reportStatus", "root");
                if (!string.Equals(rootStatus, "Finalized", StringComparison.OrdinalIgnoreCase))
                {
                    throw new TransitionValidationException(
                        "FINALIZED_REPORT_METADATA_MISMATCH",
                        $"حالة التقرير في اللقطة المحفوظة ('{rootStatus}') لا تطابق Finalized.");
                }
                RequireDateTime(root, "generatedAtUtc", "root");

                // Required top-level arrays and element contracts
                var catalogEl = RequireKind(root, "sectionsCatalog", JsonValueKind.Array, "root");
                if (catalogEl.GetArrayLength() == 0)
                {
                    throw new TransitionValidationException("FINALIZED_REPORT_SNAPSHOT_CORRUPT", "فهرس أقسام اللقطة فارغ.");
                }
                ValidateObjectArray(catalogEl, "sectionsCatalog", (el, ctx) =>
                {
                    RequireKind(el, "sectionNumber", JsonValueKind.Number, ctx);
                    RequireString(el, "key", ctx);
                    RequireString(el, "titleAr", ctx);
                    RequireString(el, "titleEn", ctx);
                });

                var strengthsEl = RequireKind(root, "section4Strengths", JsonValueKind.Array, "root");
                ValidateObjectArray(strengthsEl, "section4Strengths", (el, ctx) =>
                {
                    RequireKind(el, "index", JsonValueKind.Number, ctx);
                    RequireString(el, "clauseNumber", ctx);
                    RequireString(el, "requirementCode", ctx);
                    RequireString(el, "descriptionAr", ctx);
                    RequireString(el, "descriptionEn", ctx);
                    RequireString(el, "evidenceCitation", ctx);
                });

                var ncsEl = RequireKind(root, "section5NonConformities", JsonValueKind.Array, "root");
                ValidateObjectArray(ncsEl, "section5NonConformities", (el, ctx) =>
                {
                    RequireKind(el, "index", JsonValueKind.Number, ctx);
                    RequireGuid(el, "findingId", ctx);
                    RequireString(el, "clauseNumber", ctx);
                    RequireString(el, "requirementCode", ctx);
                    RequireString(el, "description", ctx);
                    RequireString(el, "reference", ctx);
                    RequireString(el, "evidenceCitation", ctx);
                    RequireString(el, "severity", ctx);
                    RequireString(el, "status", ctx);
                    RequireString(el, "loggedByNameAr", ctx);
                    RequireDateTime(el, "loggedAtUtc", ctx);
                });

                var opportunitiesEl = RequireKind(root, "section6OpportunitiesForImprovement", JsonValueKind.Array, "root");
                ValidateObjectArray(opportunitiesEl, "section6OpportunitiesForImprovement", (el, ctx) =>
                {
                    RequireKind(el, "index", JsonValueKind.Number, ctx);
                    RequireString(el, "areaAr", ctx);
                    RequireString(el, "areaEn", ctx);
                    RequireString(el, "observation", ctx);
                    RequireString(el, "impactAr", ctx);
                    RequireString(el, "impactEn", ctx);
                    RequireString(el, "sourceCitation", ctx);
                });

                var recsEl = RequireKind(root, "section7Recommendations", JsonValueKind.Array, "root");
                ValidateObjectArray(recsEl, "section7Recommendations", (el, ctx) =>
                {
                    RequireKind(el, "index", JsonValueKind.Number, ctx);
                    RequireOptionalGuid(el, "recommendationId", ctx);
                    RequireOptionalString(el, "checklistQuestionCode", ctx);
                    RequireString(el, "recommendationAr", ctx);
                    RequireString(el, "recommendationEn", ctx);
                    RequireString(el, "actionTypeAr", ctx);
                    RequireString(el, "actionTypeEn", ctx);
                    RequireString(el, "responsibleAr", ctx);
                    RequireString(el, "responsibleEn", ctx);
                    RequireString(el, "timeline", ctx);
                    RequireString(el, "provenance", ctx);
                });

                var policiesEl = RequireKind(root, "applicablePolicies", JsonValueKind.Array, "root");
                ValidateObjectArray(policiesEl, "applicablePolicies", (el, ctx) =>
                {
                    RequireGuid(el, "id", ctx);
                    RequireString(el, "policyCode", ctx);
                    RequireString(el, "titleAr", ctx);
                    RequireString(el, "titleEn", ctx);
                    RequireString(el, "category", ctx);
                    RequireString(el, "unitCode", ctx);
                    RequireOptionalString(el, "isoClauseReference", ctx);
                    RequireString(el, "version", ctx);
                    RequireKind(el, "versionNumber", JsonValueKind.Number, ctx);
                    RequireOptionalGuid(el, "currentVersionId", ctx);
                    RequireString(el, "status", ctx);
                    RequireOptionalDateTime(el, "effectiveDate", ctx);
                    RequireOptionalDateTime(el, "reviewDueDate", ctx);
                    RequireString(el, "ownerNameAr", ctx);
                    RequireString(el, "ownerNameEn", ctx);
                    RequireString(el, "summaryAr", ctx);
                    RequireString(el, "summaryEn", ctx);
                    RequireOptionalString(el, "documentReference", ctx);
                    RequireOptionalString(el, "originalFileName", ctx);
                    RequireOptionalString(el, "mimeType", ctx);
                    RequireOptionalNumber(el, "fileSizeBytes", ctx);
                    RequireOptionalString(el, "sha256Hash", ctx);
                    RequireKind(el, "versionsCount", JsonValueKind.Number, ctx);
                    RequireKind(el, "linkedRequirementsCount", JsonValueKind.Number, ctx);
                    RequireKind(el, "linkedAuditsCount", JsonValueKind.Number, ctx);
                    RequireOptionalDateTime(el, "archivedAtUtc", ctx);
                    RequireOptionalString(el, "archiveReason", ctx);
                    RequireDateTime(el, "createdAtUtc", ctx);
                    RequireDateTime(el, "updatedAtUtc", ctx);
                });

                var findingsEl = RequireKind(root, "officialFindings", JsonValueKind.Array, "root");
                ValidateObjectArray(findingsEl, "officialFindings", (el, ctx) =>
                {
                    RequireGuid(el, "findingId", ctx);
                    RequireString(el, "requirementCode", ctx);
                    RequireString(el, "clauseNumber", ctx);
                    RequireString(el, "findingType", ctx);
                    RequireString(el, "severity", ctx);
                    RequireString(el, "status", ctx);
                    RequireString(el, "description", ctx);
                    RequireString(el, "evidenceCitation", ctx);
                    RequireDateTime(el, "createdAtUtc", ctx);
                });

                // Required nested Audit object (validated before reviewedAiDrafts so snapAuditId is authoritative)
                var auditEl = RequireKind(root, "audit", JsonValueKind.Object, "root");
                var snapAuditId = RequireGuid(auditEl, "id", "audit");
                if (snapAuditId != auditId || snapAuditId != persistedReport.AuditId)
                {
                    throw new TransitionValidationException("FINALIZED_REPORT_SNAPSHOT_CORRUPT", "معرف التدقيق في اللقطة لا يطابق عملية التدقيق.");
                }
                var auditUnitCode = RequireNonEmptyString(auditEl, "organizationalUnitCode", "audit");
                var auditStatus = RequireNonEmptyString(auditEl, "currentStatus", "audit");

                // Section 1 & Cross-Field Identity Consistency
                var s1El = RequireKind(root, "section1GeneralInfo", JsonValueKind.Object, "root");
                var s1EntityCode = RequireNonEmptyString(s1El, "auditedEntityCode", "section1GeneralInfo");
                var s1ReportNo = RequireNonEmptyString(s1El, "reportNumber", "section1GeneralInfo");
                RequireKind(s1El, "referenceStandardAr", JsonValueKind.String, "section1GeneralInfo");
                var s1AuditStatus = RequireNonEmptyString(s1El, "currentAuditStatus", "section1GeneralInfo");
                RequireKind(s1El, "authorizationGateStatus", JsonValueKind.String, "section1GeneralInfo");

                if (!string.Equals(s1EntityCode, auditUnitCode, StringComparison.Ordinal))
                {
                    throw new TransitionValidationException(
                        "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                        "رمز الوحدة التنظيمية في القسم الأول لا يطابق رمز الوحدة في بيانات التدقيق.");
                }
                if (!string.Equals(s1AuditStatus, auditStatus, StringComparison.Ordinal))
                {
                    throw new TransitionValidationException(
                        "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                        "حالة التدقيق في القسم الأول لا تطابق الحالة في بيانات التدقيق.");
                }

                if (string.IsNullOrWhiteSpace(persistedReport.ReportNumber) ||
                    !string.Equals(rootReportNo, persistedReport.ReportNumber, StringComparison.Ordinal) ||
                    !string.Equals(s1ReportNo, persistedReport.ReportNumber, StringComparison.Ordinal))
                {
                    throw new TransitionValidationException(
                        "FINALIZED_REPORT_METADATA_MISMATCH",
                        "رقم التقرير في السجل المحفوظ أو الجذر أو القسم الأول غير متطابق.");
                }

                var aiDraftsEl = RequireKind(root, "reviewedAiDrafts", JsonValueKind.Array, "root");
                ValidateObjectArray(aiDraftsEl, "reviewedAiDrafts", (el, ctx) =>
                {
                    RequireString(el, "draftId", ctx);
                    RequireGuid(el, "runId", ctx);
                    var draftAuditId = RequireGuid(el, "auditId", ctx);
                    if (draftAuditId != snapAuditId)
                    {
                        throw new TransitionValidationException(
                            "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                            $"مسودة الذكاء الاصطناعي '{ctx}' تعود إلى تدقيق مختلف عن التدقيق المعتمد في اللقطة.");
                    }
                    RequireString(el, "sessionId", ctx);
                    RequireString(el, "criterionId", ctx);
                    RequireOptionalGuid(el, "isoRequirementId", ctx);
                    RequireString(el, "itemCode", ctx);
                    RequireString(el, "clauseReference", ctx);
                    RequireString(el, "criteriaText", ctx);
                    RequireString(el, "aiConclusionCategory", ctx);
                    RequireString(el, "summaryAr", ctx);
                    RequireOptionalString(el, "rationaleAr", ctx);
                    RequireOptionalNumber(el, "candidateSimilarityScore", ctx);
                    RequireOptionalString(el, "adequacyStatus", ctx);
                    RequireOptionalString(el, "criticVerdict", ctx);
                    RequireOptionalString(el, "criticNotes", ctx);
                    var locatorsEl = RequireKind(el, "matchedLocators", JsonValueKind.Array, ctx);
                    ValidateObjectArray(locatorsEl, $"{ctx}.matchedLocators", (loc, lCtx) =>
                    {
                        RequireString(loc, "documentId", lCtx);
                        RequireString(loc, "originalFilename", lCtx);
                        RequireOptionalString(loc, "fileHashSha256", lCtx);
                        RequireOptionalNumber(loc, "pageNumber", lCtx);
                        RequireOptionalNumber(loc, "paragraphIndex", lCtx);
                        RequireOptionalNumber(loc, "tableIndex", lCtx);
                        RequireOptionalNumber(loc, "rowIndex", lCtx);
                        RequireOptionalNumber(loc, "cellIndex", lCtx);
                        RequireString(loc, "verbatimText", lCtx);
                    });
                    RequireOptionalString(el, "absenceRationale", ctx);
                    if (TryGetJsonPropertyIgnoreCase(el, "epistemicBreakdown", out var ebEl) &&
                        ebEl.ValueKind != JsonValueKind.Null)
                    {
                        if (ebEl.ValueKind != JsonValueKind.Object)
                        {
                            throw new TransitionValidationException(
                                "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                                $"لقطة التقرير الرسمي المعتمد تخالف نوع '{ctx}.epistemicBreakdown'.");
                        }
                        var ebCtx = $"{ctx}.epistemicBreakdown";
                        ValidateStringArray(RequireKind(ebEl, "verifiedFacts", JsonValueKind.Array, ebCtx), $"{ebCtx}.verifiedFacts");
                        ValidateStringArray(RequireKind(ebEl, "unsupportedClaims", JsonValueKind.Array, ebCtx), $"{ebCtx}.unsupportedClaims");
                        ValidateStringArray(RequireKind(ebEl, "uncertainties", JsonValueKind.Array, ebCtx), $"{ebCtx}.uncertainties");
                        ValidateStringArray(RequireKind(ebEl, "agentErrors", JsonValueKind.Array, ebCtx), $"{ebCtx}.agentErrors");
                    }
                    ValidateStringArray(RequireKind(el, "modelNames", JsonValueKind.Array, ctx), $"{ctx}.modelNames");
                    RequireBool(el, "degradedMode", ctx);
                    RequireBool(el, "advisoryOnly", ctx);
                    RequireDateTime(el, "generatedAtUtc", ctx);
                    RequireString(el, "reviewState", ctx);
                    RequireString(el, "qmDecisionStatus", ctx);
                    RequireOptionalString(el, "qmFinalCategory", ctx);
                    RequireOptionalString(el, "qmEditedSummaryAr", ctx);
                    RequireOptionalString(el, "qmOverrideReason", ctx);
                    RequireOptionalGuid(el, "qmReviewedByUserId", ctx);
                    RequireOptionalString(el, "qmReviewedByNameAr", ctx);
                    RequireOptionalDateTime(el, "qmReviewedAtUtc", ctx);
                    RequireOptionalGuid(el, "promotedFindingId", ctx);
                    RequireOptionalDateTime(el, "promotedAtUtc", ctx);
                    var decHistEl = RequireKind(el, "decisionHistory", JsonValueKind.Array, ctx);
                    ValidateObjectArray(decHistEl, $"{ctx}.decisionHistory", (dec, dCtx) =>
                    {
                        RequireGuid(dec, "decisionId", dCtx);
                        RequireKind(dec, "sequenceNumber", JsonValueKind.Number, dCtx);
                        RequireString(dec, "decisionAction", dCtx);
                        RequireString(dec, "previousReviewState", dCtx);
                        RequireString(dec, "newReviewState", dCtx);
                        RequireString(dec, "aiOriginalCategory", dCtx);
                        RequireOptionalString(dec, "qmSelectedCategory", dCtx);
                        RequireOptionalString(dec, "editedSummaryAr", dCtx);
                        RequireOptionalString(dec, "decisionReason", dCtx);
                        RequireOptionalGuid(dec, "promotedFindingId", dCtx);
                        RequireString(dec, "correlationId", dCtx);
                        RequireGuid(dec, "decidedByUserId", dCtx);
                        RequireString(dec, "decidedByNameAr", dCtx);
                        RequireDateTime(dec, "decidedAtUtc", dCtx);
                    });
                });

                // Section 2
                var s2El = RequireKind(root, "section2AuditScope", JsonValueKind.Object, "root");
                RequireKind(s2El, "scopeNarrativeAr", JsonValueKind.String, "section2AuditScope");
                var reqsEl = RequireKind(s2El, "requirements", JsonValueKind.Array, "section2AuditScope");
                ValidateObjectArray(reqsEl, "section2AuditScope.requirements", (el, ctx) =>
                {
                    RequireString(el, "clauseNumber", ctx);
                    RequireString(el, "requirementCode", ctx);
                    RequireString(el, "descriptionAr", ctx);
                    RequireString(el, "descriptionEn", ctx);
                    RequireString(el, "applicabilityStatus", ctx);
                    RequireOptionalString(el, "nonApplicabilityJustification", ctx);
                    RequireString(el, "evidenceStateAr", ctx);
                    RequireString(el, "evidenceStateEn", ctx);
                });
                var linkedPoliciesEl = RequireKind(s2El, "linkedPolicies", JsonValueKind.Array, "section2AuditScope");
                ValidateObjectArray(linkedPoliciesEl, "section2AuditScope.linkedPolicies", (el, ctx) =>
                {
                    RequireString(el, "policyCode", ctx);
                    RequireString(el, "version", ctx);
                    RequireString(el, "titleAr", ctx);
                    RequireString(el, "titleEn", ctx);
                    RequireString(el, "status", ctx);
                    RequireOptionalString(el, "isoClauseReference", ctx);
                    RequireOptionalString(el, "sha256Hash", ctx);
                    RequireOptionalString(el, "documentReference", ctx);
                });

                // Section 3
                var s3El = RequireKind(root, "section3Methodology", JsonValueKind.Object, "root");
                RequireNonEmptyString(s3El, "standardMethodologyAr", "section3Methodology");
                var wfHistoryEl = RequireKind(s3El, "workflowHistory", JsonValueKind.Array, "section3Methodology");
                ValidateObjectArray(wfHistoryEl, "section3Methodology.workflowHistory", (el, ctx) =>
                {
                    RequireGuid(el, "id", ctx);
                    RequireString(el, "fromStatus", ctx);
                    RequireString(el, "toStatus", ctx);
                    RequireString(el, "triggeredByNameAr", ctx);
                    RequireDateTime(el, "transitionedAtUtc", ctx);
                    RequireString(el, "reason", ctx);
                    RequireString(el, "idempotencyKey", ctx);
                });
                RequireKind(s3El, "evidenceDocumentsCount", JsonValueKind.Number, "section3Methodology");

                // Section 8
                var s8El = RequireKind(root, "section8OverallAssessment", JsonValueKind.Object, "root");
                RequireNonEmptyString(s8El, "complianceLevelAr", "section8OverallAssessment");
                RequireKind(s8El, "institutionalRatingAr", JsonValueKind.String, "section8OverallAssessment");
                RequireKind(s8El, "riskLevelAr", JsonValueKind.String, "section8OverallAssessment");

                // Section 9
                var s9El = RequireKind(root, "section9Conclusion", JsonValueKind.Object, "root");
                RequireNonEmptyString(s9El, "conclusionAr", "section9Conclusion");

                // Section 10
                var s10El = RequireKind(root, "section10Approvals", JsonValueKind.Object, "root");
                var sigsEl = RequireKind(s10El, "signatures", JsonValueKind.Array, "section10Approvals");
                if (sigsEl.GetArrayLength() == 0)
                {
                    throw new TransitionValidationException("FINALIZED_REPORT_SNAPSHOT_CORRUPT", "قسم التوقيعات في اللقطة المعتمد فارغ.");
                }
                ValidateObjectArray(sigsEl, "section10Approvals.signatures", (el, ctx) =>
                {
                    RequireString(el, "roleAr", ctx);
                    RequireString(el, "roleEn", ctx);
                    RequireString(el, "nameAr", ctx);
                    RequireString(el, "nameEn", ctx);
                    RequireString(el, "signOffStatusAr", ctx);
                    RequireString(el, "signOffStatusEn", ctx);
                    RequireOptionalDateTime(el, "signedAtUtc", ctx);
                });

                var snapSha = RequireNonEmptyString(s10El, "contentSha256", "section10Approvals");
                if (!IsValidSha256Hex(snapSha))
                {
                    throw new TransitionValidationException(
                        "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                        "توقيع المحتوى ContentSha256 في لقطة التقرير المعتمد غير صالح الصيغة.");
                }
                if (!string.Equals(snapSha, persistedReport.ContentSha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new TransitionValidationException(
                        "FINALIZED_REPORT_METADATA_MISMATCH",
                        "توقيع المحتوى ContentSha256 في اللقطة لا يطابق التقرير المعتمد.");
                }

                // ChecklistAppendix
                if (TryGetJsonPropertyIgnoreCase(root, "checklistAppendix", out var appendixEl) &&
                    appendixEl.ValueKind != JsonValueKind.Null)
                {
                    if (appendixEl.ValueKind != JsonValueKind.Object)
                    {
                        throw new TransitionValidationException(
                            "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                            "ملحق القائمة المؤسسية في لقطة التقرير المعتمد غير صالح.");
                    }
                    var parsedChkId = RequireGuid(appendixEl, "checklistId", "checklistAppendix");
                    if (parsedChkId == Guid.Empty)
                    {
                        throw new TransitionValidationException(
                            "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                            "معرف القائمة المؤسسية في ملحق اللقطة غير صالح.");
                    }
                    RequireNonEmptyString(appendixEl, "checklistVersion", "checklistAppendix");
                    var appendixItemsEl = RequireKind(appendixEl, "items", JsonValueKind.Array, "checklistAppendix");
                    ValidateObjectArray(appendixItemsEl, "checklistAppendix.items", (el, ctx) =>
                    {
                        RequireKind(el, "sequenceGlobal", JsonValueKind.Number, ctx);
                        RequireString(el, "domainCode", ctx);
                        RequireString(el, "domainScope", ctx);
                        RequireString(el, "domainTitleAr", ctx);
                        RequireString(el, "domainTitleEn", ctx);
                        RequireString(el, "questionCode", ctx);
                        RequireString(el, "questionTextAr", ctx);
                        RequireString(el, "questionTextEn", ctx);
                        RequireString(el, "assessmentStatus", ctx);
                        RequireOptionalString(el, "auditorObservation", ctx);
                        RequireString(el, "evidenceSummary", ctx);
                        RequireString(el, "findingsSummary", ctx);
                    });
                }
            }

            OfficialAuditReportDto? frozen;
            try
            {
                frozen = JsonSerializer.Deserialize<OfficialAuditReportDto>(
                    persistedReport.SnapshotPayloadJson,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (JsonException)
            {
                throw new TransitionValidationException(
                    "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                    "تعذر فك تسلسل لقطة التقرير الرسمي المعتمد.");
            }

            if (frozen == null)
            {
                throw new TransitionValidationException(
                    "FINALIZED_REPORT_SNAPSHOT_CORRUPT",
                    "تعذر فك تسلسل لقطة التقرير الرسمي المعتمد.");
            }

            if (persistedReport.AuditId != auditId)
            {
                throw new TransitionValidationException(
                    "FINALIZED_REPORT_METADATA_MISMATCH",
                    "معرف التدقيق في سجل التقرير المعتمد لا يطابق عملية التدقيق المطلوبة.");
            }

            if (!persistedReport.FinalizedByUserId.HasValue || persistedReport.FinalizedByUserId.Value == Guid.Empty)
            {
                throw new TransitionValidationException(
                    "FINALIZED_REPORT_METADATA_MISMATCH",
                    "معرف المستخدم الذي اعتمد التقرير الرسمي مفقود أو غير صالح.");
            }

            if (!persistedReport.FinalizedAtUtc.HasValue || !frozen.Section10Approvals.FinalizedAtUtc.HasValue)
            {
                throw new TransitionValidationException(
                    "FINALIZED_REPORT_METADATA_MISMATCH",
                    "تاريخ اعتماد التقرير الرسمي مفقود في السجل أو في اللقطة المحفوظة.");
            }

            var finalizedAtDiffTicks = Math.Abs(
                (frozen.Section10Approvals.FinalizedAtUtc.Value.ToUniversalTime() -
                 persistedReport.FinalizedAtUtc.Value.ToUniversalTime()).Ticks);
            if (finalizedAtDiffTicks > 10)
            {
                throw new TransitionValidationException(
                    "FINALIZED_REPORT_METADATA_MISMATCH",
                    "تاريخ اعتماد التقرير في اللقطة المحفوظة لا يطابق سجل التقرير المعتمد.");
            }

            var recomputedSha256 = ComputeCanonicalContentSha256(frozen, persistedReport.FinalizedByUserId.Value);
            if (!string.Equals(recomputedSha256, persistedReport.ContentSha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(recomputedSha256, frozen.Section10Approvals.ContentSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionValidationException(
                    "FINALIZED_REPORT_METADATA_MISMATCH",
                    "البصمة المعيارية للمحتوى (ContentSha256) المعاد حسابها لا تطابق التقرير الرسمي المعتمد.");
            }

            if (!string.Equals(frozen.ReportStatus, persistedReport.ReportStatus, StringComparison.Ordinal) ||
                !string.Equals(frozen.ReportStatus, "Finalized", StringComparison.Ordinal) ||
                !string.Equals(frozen.ReportNumber, persistedReport.ReportNumber, StringComparison.Ordinal) ||
                !string.Equals(frozen.Section1GeneralInfo.AuditTypeCode, persistedReport.AuditType, StringComparison.Ordinal) ||
                !string.Equals(frozen.Section8OverallAssessment.ComplianceLevelAr, persistedReport.ComplianceLevelAr, StringComparison.Ordinal) ||
                !string.Equals(frozen.Section8OverallAssessment.ComplianceLevelEn, persistedReport.ComplianceLevelEn, StringComparison.Ordinal) ||
                !AreNullableDoublesEqual(persistedReport.CompliancePercentage, frozen.Section8OverallAssessment.CompliancePercentage) ||
                !string.Equals(frozen.Section8OverallAssessment.RiskLevelAr, persistedReport.RiskLevelAr, StringComparison.Ordinal) ||
                !string.Equals(frozen.Section8OverallAssessment.RiskLevelEn, persistedReport.RiskLevelEn, StringComparison.Ordinal) ||
                !string.Equals(frozen.Section9Conclusion.ConclusionAr, persistedReport.ConclusionSummaryAr, StringComparison.Ordinal) ||
                !string.Equals(frozen.Section9Conclusion.ConclusionEn, persistedReport.ConclusionSummaryEn, StringComparison.Ordinal) ||
                !string.Equals(frozen.Section1GeneralInfo.AuditorNameAr, persistedReport.AuditorSignOffName, StringComparison.Ordinal) ||
                !string.Equals(frozen.Section10Approvals.FinalizedByNameAr, persistedReport.TeamLeadSignOffName, StringComparison.Ordinal))
            {
                throw new TransitionValidationException(
                    "FINALIZED_REPORT_METADATA_MISMATCH",
                    "البيانات الوصفية الملخصة في سجل التقرير المعتمد لا تطابق اللقطة المحفوظة.");
            }

            var expectedRatingAr = ValidDbInstitutionalRatings.Contains(frozen.Section8OverallAssessment.InstitutionalRatingAr)
                ? frozen.Section8OverallAssessment.InstitutionalRatingAr
                : null;
            var expectedRatingEn = expectedRatingAr != null
                ? frozen.Section8OverallAssessment.InstitutionalRatingEn
                : null;
            if (!string.Equals(expectedRatingAr, persistedReport.InstitutionalRatingAr, StringComparison.Ordinal) ||
                !string.Equals(expectedRatingEn, persistedReport.InstitutionalRatingEn, StringComparison.Ordinal))
            {
                throw new TransitionValidationException(
                    "FINALIZED_REPORT_METADATA_MISMATCH",
                    "التقدير المؤسسي في سجل التقرير المعتمد لا يطابق اللقطة المحفوظة.");
            }

            ValidateAuthorizationAndRepresentativeMetadata(persistedReport, frozen);

            if (persistedReport.ChecklistId.HasValue)
            {
                if (frozen.ChecklistAppendix == null ||
                    frozen.ChecklistAppendix.Items == null ||
                    frozen.ChecklistAppendix.ChecklistId != persistedReport.ChecklistId.Value ||
                    !string.Equals(frozen.ChecklistAppendix.ChecklistVersion, persistedReport.ChecklistVersion, StringComparison.Ordinal))
                {
                    throw new TransitionValidationException(
                        "FINALIZED_REPORT_METADATA_MISMATCH",
                        "بيانات القائمة المؤسسية في التقرير المعتمد لا تطابق اللقطة المحفوظة.");
                }
            }
            else if (frozen.ChecklistAppendix != null || !string.IsNullOrEmpty(persistedReport.ChecklistVersion))
            {
                throw new TransitionValidationException(
                    "FINALIZED_REPORT_METADATA_MISMATCH",
                    "تعارض في بيانات القائمة المؤسسية بين سجل التقرير المعتمد واللقطة المحفوظة.");
            }

            return frozen;
        }

        private static void ValidateAuthorizationAndRepresentativeMetadata(
            OfficialAuditReport persistedReport,
            OfficialAuditReportDto frozen)
        {
            var s1 = frozen.Section1GeneralInfo;
            if (!string.Equals(s1.AuthorizationGateStatus, persistedReport.AuthorizationStatusSnapshot, StringComparison.Ordinal) ||
                !string.Equals(s1.AuthorizationProgrammeRef, persistedReport.AuthorizationRefSnapshot, StringComparison.Ordinal) ||
                !string.Equals(s1.AuthorizationCycleLabel, persistedReport.AuthorizationCycleSnapshot, StringComparison.Ordinal) ||
                !string.Equals(s1.AuthorizationProvenanceStatus, persistedReport.AuthorizationProvenanceSnapshot, StringComparison.Ordinal) ||
                !string.Equals(s1.AuthorizationIssuingAuthority, persistedReport.AuthorizationIssuingAuthoritySnapshot, StringComparison.Ordinal) ||
                !string.Equals(s1.AuthorizationDocumentTitle, persistedReport.AuthorizationDocTitleSnapshot, StringComparison.Ordinal) ||
                !string.Equals(s1.AuthorizationSourceDocumentId, persistedReport.AuthorizationSourceDocIdSnapshot, StringComparison.Ordinal))
            {
                throw new TransitionValidationException(
                    "FINALIZED_REPORT_METADATA_MISMATCH",
                    "بيانات بوابة التفويض في القسم الأول لا تطابق سجل التقرير الرسمي المعتمد.");
            }

            if (frozen.ChecklistAppendix != null)
            {
                var app = frozen.ChecklistAppendix;
                if (!string.Equals(app.AuthorizationGateStatus, persistedReport.AuthorizationStatusSnapshot, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationProgrammeRef, persistedReport.AuthorizationRefSnapshot, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationCycleLabel, persistedReport.AuthorizationCycleSnapshot, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationUnitCode, persistedReport.AuthorizationUnitSnapshot, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationProvenanceStatus, persistedReport.AuthorizationProvenanceSnapshot, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationIssuingAuthority, persistedReport.AuthorizationIssuingAuthoritySnapshot, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationDocumentTitle, persistedReport.AuthorizationDocTitleSnapshot, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationSourceDocumentId, persistedReport.AuthorizationSourceDocIdSnapshot, StringComparison.Ordinal) ||
                    !string.Equals(app.AuthorizationSourceDocumentSha256, persistedReport.AuthorizationSourceSha256Snapshot, StringComparison.Ordinal) ||
                    !AreNullableUtcTimestampsEqual(app.AuthorizationAttestedAtUtc, persistedReport.AuthorizationAttestedAtSnapshot) ||
                    !string.Equals(s1.AuthorizationGateStatus, app.AuthorizationGateStatus, StringComparison.Ordinal) ||
                    !string.Equals(s1.AuthorizationProgrammeRef, app.AuthorizationProgrammeRef, StringComparison.Ordinal) ||
                    !string.Equals(s1.AuthorizationCycleLabel, app.AuthorizationCycleLabel, StringComparison.Ordinal) ||
                    !string.Equals(s1.AuthorizationProvenanceStatus, app.AuthorizationProvenanceStatus, StringComparison.Ordinal) ||
                    !string.Equals(s1.AuthorizationIssuingAuthority, app.AuthorizationIssuingAuthority, StringComparison.Ordinal) ||
                    !string.Equals(s1.AuthorizationDocumentTitle, app.AuthorizationDocumentTitle, StringComparison.Ordinal) ||
                    !string.Equals(s1.AuthorizationSourceDocumentId, app.AuthorizationSourceDocumentId, StringComparison.Ordinal))
                {
                    throw new TransitionValidationException(
                        "FINALIZED_REPORT_METADATA_MISMATCH",
                        "بيانات بوابة التفويض في ملحق القائمة المؤسسية لا تطابق سجل التقرير المعتمد أو القسم الأول.");
                }
            }

            if (persistedReport.EntityRepresentativeSignOffName != null)
            {
                if (frozen.Section10Approvals.Signatures.Count < 3 ||
                    !string.Equals(frozen.Section10Approvals.Signatures[2].NameAr, persistedReport.EntityRepresentativeSignOffName, StringComparison.Ordinal))
                {
                    throw new TransitionValidationException(
                        "FINALIZED_REPORT_METADATA_MISMATCH",
                        "بيانات ممثل الجهة في سجل التقرير المعتمد لا تطابق توقيع ممثل الجهة في اللقطة المحفوظة.");
                }
            }
        }

        private static bool AreNullableUtcTimestampsEqual(DateTime? a, DateTime? b)
        {
            if (!a.HasValue && !b.HasValue) return true;
            if (!a.HasValue || !b.HasValue) return false;
            return Math.Abs((a.Value.ToUniversalTime() - b.Value.ToUniversalTime()).Ticks) <= 10;
        }

        private static bool AreNullableDoublesEqual(double? a, double? b)
        {
            if (!a.HasValue && !b.HasValue) return true;
            if (!a.HasValue || !b.HasValue) return false;
            return Math.Abs(a.Value - b.Value) <= 1e-6;
        }

        private static readonly HashSet<string> ValidDbInstitutionalRatings =
            new(StringComparer.Ordinal) { "ممتاز", "جيد جداً", "جيد", "مقبول", "ضعيف" };

        internal static string ComputeCanonicalContentSha256(OfficialAuditReportDto reportDto, Guid finalizedByUserId)
        {
            var canonicalPayload = JsonSerializer.Serialize(new
            {
                reportDto.ReportNumber,
                reportDto.Audit.Id,
                reportDto.Audit.OrganizationalUnitCode,
                reportDto.Audit.CurrentStatus,
                reportDto.Section1GeneralInfo,
                reportDto.Section2AuditScope,
                reportDto.Section3Methodology,
                reportDto.Section4Strengths,
                reportDto.Section5NonConformities,
                reportDto.Section6OpportunitiesForImprovement,
                reportDto.Section7Recommendations,
                reportDto.Section8OverallAssessment,
                reportDto.Section9Conclusion,
                reportDto.ChecklistAppendix,
                Signatures = reportDto.Section10Approvals.Signatures,
                FinalizedBy = finalizedByUserId
            });

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalPayload))).ToLowerInvariant();
        }

        private static bool TryGetJsonPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }
            value = default;
            return false;
        }
    }
}
