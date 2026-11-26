using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ZU.IsoSystem.Api.Services.Compliance
{
    public interface ILegacyAuditChecklistBackfillService
    {
        Task<AuditChecklistBackfillDryRunReport> RunDryRunAsync(CancellationToken cancellationToken = default);
        Task<AuditChecklistBackfillExecutionResult> ExecuteApprovedBackfillAsync(
            AuditChecklistBackfillApprovalRequest request,
            CancellationToken cancellationToken = default);
    }

    public sealed class AuditChecklistBackfillDryRunReport
    {
        public int TotalAudits { get; init; }
        public int AlreadyBound { get; init; }
        public int ResolvableFromArtifacts { get; init; }
        public int ResolvableBySoleV1Rule { get; init; }
        public int ConflictingReferences { get; init; }
        public int MissingChild { get; init; }
        public int ManualReviewRequired { get; init; }
        public int NoCatalogueApplicable { get; init; }
        public bool HasBlockingOutcomes => ConflictingReferences > 0 || MissingChild > 0 || ManualReviewRequired > 0;
        public string DryRunFingerprint { get; init; } = string.Empty;
        public IReadOnlyList<AuditChecklistBackfillItem> Audits { get; init; } = Array.Empty<AuditChecklistBackfillItem>();
    }

    public sealed class AuditChecklistBackfillItem
    {
        public Guid AuditId { get; init; }
        public string OrganizationalUnitCode { get; init; } = string.Empty;
        public string CurrentStatus { get; init; } = string.Empty;
        public Guid? CurrentInstitutionalChecklistId { get; init; }
        public IReadOnlyList<Guid> ArtifactDerivedChecklistIds { get; init; } = Array.Empty<Guid>();
        public AuditChecklistResolutionOutcome Outcome { get; init; }
        public string ReasonCode { get; init; } = string.Empty;
        public string Reason { get; init; } = string.Empty;
        public Guid? CandidateChecklistId { get; init; }
        public string? CandidateChecklistVersion { get; init; }
        public IReadOnlyList<string> ReferenceSources { get; init; } = Array.Empty<string>();
        public IReadOnlyList<string> MissingChildIdentifiers { get; init; } = Array.Empty<string>();
        public IReadOnlyList<Guid> ConflictingChecklistIds { get; init; } = Array.Empty<Guid>();
        public string? VersionMismatchDetails { get; init; }
    }

    public sealed class AuditChecklistBackfillApprovalRequest
    {
        public bool ExplicitlyApproved { get; init; }
        public string ExpectedDryRunFingerprint { get; init; } = string.Empty;
        public Guid ApprovingUserId { get; init; }
        public string? ApprovalJustification { get; init; }
    }

    public sealed class AuditChecklistBackfillExecutionResult
    {
        public bool Executed { get; init; }
        public string ApprovedDryRunFingerprint { get; init; } = string.Empty;
        public Guid ApprovingUserId { get; init; }
        public DateTime ExecutedAtUtc { get; init; }
        public int TotalAudits { get; init; }
        public int AlreadyBoundCount { get; init; }
        public int BoundFromArtifactsCount { get; init; }
        public int BoundBySoleV1RuleCount { get; init; }
        public int NoCatalogueApplicableCount { get; init; }
        public IReadOnlyList<Guid> BoundAuditIds { get; init; } = Array.Empty<Guid>();
        public bool PostCommitIntegrityPassed { get; init; }
        public string PostCommitIntegritySummary { get; init; } = string.Empty;
    }
}
