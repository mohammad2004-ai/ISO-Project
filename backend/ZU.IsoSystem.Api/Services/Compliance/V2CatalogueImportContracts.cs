using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ZU.IsoSystem.Api.Services.Compliance
{
    public interface IV2CatalogueImportService
    {
        Task<V2CatalogueImportDryRunReport> RunDryRunAsync(
            V2CatalogueImportRequest? request = null,
            CancellationToken cancellationToken = default);

        Task<V2CatalogueImportExecutionResult> ExecuteApprovedImportAndActivationAsync(
            V2CatalogueImportApprovalRequest request,
            CancellationToken cancellationToken = default);
    }

    public sealed class V2CatalogueImportRequest
    {
        public string? SourceJsonPath { get; init; }
    }

    public sealed class V2CatalogueImportApprovalRequest
    {
        public bool ExplicitlyApproved { get; init; }
        public string ExpectedDryRunFingerprint { get; init; } = string.Empty;
        public Guid ApprovingUserId { get; init; }
        public string? SourceJsonPath { get; init; }
        public string? ApprovalJustification { get; init; }
    }

    public sealed class V2ExistingCatalogueSummary
    {
        public Guid Id { get; init; }
        public string ChecklistCode { get; init; } = string.Empty;
        public string Version { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public bool IsActive { get; init; }
        public string? SourceSha256 { get; init; }
    }

    public sealed class V2EntityProfileValidationSummary
    {
        public string UnitCode { get; init; } = string.Empty;
        public string NameAr { get; init; } = string.Empty;
        public int SourcePagePdf { get; init; }
        public string? UiStatus { get; init; }
        public int DomainCount { get; init; }
        public int QuestionCount { get; init; }
        public int EvidenceItemCount { get; init; }
    }

    public sealed class V2HealthCenterProjectionSummary
    {
        public int DomainCount { get; init; }
        public int QuestionCount { get; init; }
        public int EvidenceItemCount { get; init; }
    }

    public sealed class V2CatalogueImportManifest
    {
        public string TargetChecklistCode { get; init; } = string.Empty;
        public string TargetVersion { get; init; } = string.Empty;
        public string SourceSelectionStatus { get; init; } = string.Empty;
        public string CoverStatusAr { get; init; } = string.Empty;
        public string? InstitutionalRatificationReference { get; init; }
        public string EnglishTranslationStatus { get; init; } = string.Empty;
        public string QuestionEvidenceMappingStatus { get; init; } = string.Empty;
        public string CollegeUxDecisionStatus { get; init; } = string.Empty;
        public string? SourceHistoricalCollegeUiStatus { get; init; }
        public string IdDerivationScheme { get; init; } = string.Empty;
        public string SourceJsonSha256 { get; init; } = string.Empty;
        public string SourcePdfSha256 { get; init; } = string.Empty;
    }

    public sealed class V2CatalogueImportDryRunReport
    {
        public string SourceJsonPath { get; init; } = string.Empty;
        public string SourceJsonSha256 { get; init; } = string.Empty;
        public string SourceCatalogueId { get; init; } = string.Empty;
        public string SourcePdfFileName { get; init; } = string.Empty;
        public string SourcePdfSha256 { get; init; } = string.Empty;
        public int SourcePdfPageCount { get; init; }
        public long SourcePdfFileSizeBytes { get; init; }
        public string TargetChecklistCode { get; init; } = string.Empty;
        public string TargetVersion { get; init; } = string.Empty;
        public Guid TargetChecklistId { get; init; }
        public IReadOnlyList<V2ExistingCatalogueSummary> ExistingCatalogues { get; init; } = Array.Empty<V2ExistingCatalogueSummary>();

        public bool SourceValidationPassed { get; init; }
        public IReadOnlyList<string> ValidationErrors { get; init; } = Array.Empty<string>();
        public int CommonDomainsCount { get; init; }
        public int CommonQuestionsCount { get; init; }
        public int CommonEvidenceItemsCount { get; init; }
        public int EntitySpecificDomainsCount { get; init; }
        public int EntitySpecificQuestionsCount { get; init; }
        public int EntitySpecificEvidenceItemsCount { get; init; }
        public int UniqueDomainsCount { get; init; }
        public int UniqueQuestionsCount { get; init; }
        public int UniqueEvidenceItemsCount { get; init; }
        public IReadOnlyList<V2EntityProfileValidationSummary> EntityProfileSummaries { get; init; } = Array.Empty<V2EntityProfileValidationSummary>();

        public int QuestionsWithMissingEnTranslation { get; init; }
        public int EvidenceItemsWithMissingEnTranslation { get; init; }
        public bool AllIsoClauseHintsNull { get; init; }
        public bool LibraryAnomalyPreserved { get; init; }
        public int InferredQuestionEvidenceLinksCount { get; init; }

        public V2HealthCenterProjectionSummary HealthCenterV2Projection { get; init; } = new();
        public V2HealthCenterProjectionSummary CollegesV2Projection { get; init; } = new();
        public V2HealthCenterProjectionSummary? HealthCenterV1Projection { get; init; }

        public AuditChecklistBackfillDryRunReport AuditInventory { get; init; } = new();
        public bool ActivationGatePassed { get; init; }
        public IReadOnlyList<string> ActivationGateBlockingReasons { get; init; } = Array.Empty<string>();
        public bool V2AlreadyActiveAndExactMatch { get; init; }
        public string DryRunFingerprint { get; init; } = string.Empty;
        public V2CatalogueImportManifest ImportManifest { get; init; } = new();
    }

    public sealed class V2CatalogueImportExecutionResult
    {
        public bool Executed { get; init; }
        public bool IdempotentNoOp { get; init; }
        public string ApprovedDryRunFingerprint { get; init; } = string.Empty;
        public Guid ApprovingUserId { get; init; }
        public DateTime ExecutedAtUtc { get; init; }
        public Guid ImportedChecklistId { get; init; }
        public Guid? DeactivatedV1ChecklistId { get; init; }
        public int ImportedDomainsCount { get; init; }
        public int ImportedQuestionsCount { get; init; }
        public int ImportedEvidenceItemsCount { get; init; }
        public bool PostCommitIntegrityPassed { get; init; }
        public string PostCommitIntegritySummary { get; init; } = string.Empty;
        public V2CatalogueImportManifest ImportManifest { get; init; } = new();
    }
}
