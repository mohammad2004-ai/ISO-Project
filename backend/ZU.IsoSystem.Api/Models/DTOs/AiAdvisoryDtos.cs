using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ZU.IsoSystem.Api.Models.DTOs
{
    public class AiServiceStatusDto
    {
        public bool Enabled { get; set; }
        public bool IsOnline { get; set; }
        public bool ProcessHealthy { get; set; }
        public bool ServiceReady { get; set; }
        public bool DbReady { get; set; }
        public bool InferenceReady { get; set; }
        public string OperationalState { get; set; } = "SERVICE_UNAVAILABLE"; // READY | DEGRADED_NO_INFERENCE | SERVICE_UNAVAILABLE | CIRCUIT_OPEN | CONFIGURATION_ERROR | DISABLED
        public bool AirGapped { get; set; } = true;
        public string ServiceBaseUrl { get; set; } = string.Empty;
        public string? ConfiguredModel { get; set; }
        public bool OllamaConnected { get; set; }
        public bool OllamaModelReady { get; set; }
        public List<string> AvailableModels { get; set; } = new();
        public List<string> ConfigurationWarnings { get; set; } = new();
        public string CircuitBreakerState { get; set; } = "Closed";
        public int ConsecutiveFailures { get; set; }
        public DateTime? CircuitOpenedUntilUtc { get; set; }
        public string? CorrelationId { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public class TriggerAiAnalysisRequest
    {
        public List<Guid>? RequirementIds { get; set; }

        [MaxLength(4000)]
        public string? SupplementalEvidenceText { get; set; }

        [MaxLength(100)]
        public string? ModelOverride { get; set; }
    }

    public class AiMatchedLocatorDto
    {
        public string DocumentId { get; set; } = string.Empty;
        public string OriginalFilename { get; set; } = string.Empty;
        public string? FileHashSha256 { get; set; }
        public int? PageNumber { get; set; }
        public int? ParagraphIndex { get; set; }
        public int? TableIndex { get; set; }
        public int? RowIndex { get; set; }
        public int? CellIndex { get; set; }
        public string VerbatimText { get; set; } = string.Empty;
    }

    public class AiEpistemicBreakdownDto
    {
        public List<string> VerifiedFacts { get; set; } = new();
        public List<string> UnsupportedClaims { get; set; } = new();
        public List<string> Uncertainties { get; set; } = new();
        public List<string> AgentErrors { get; set; } = new();
    }

    public class AiAgentTraceDto
    {
        public Guid Id { get; set; }
        public int SequenceNumber { get; set; }
        public string TraceId { get; set; } = string.Empty;
        public string CriterionId { get; set; } = string.Empty;
        public string AgentRole { get; set; } = string.Empty;
        public string AgentStatus { get; set; } = string.Empty;
        public string? ModelName { get; set; }
        public double ExecutionTimeMs { get; set; }
        public string InputSummary { get; set; } = string.Empty;
        public string OutputSummary { get; set; } = string.Empty;
        public string? CriticVerdict { get; set; }
        public string? CriticNotes { get; set; }
        public DateTime CreatedAtUtc { get; set; }
    }

    public class AiEvaluatedEvidenceVersionDto
    {
        public Guid EvidenceVersionId { get; set; }
        public Guid EvidenceDocumentId { get; set; }
        public int VersionNumber { get; set; }
        public string DocumentCode { get; set; } = string.Empty;
        public string OriginalFileName { get; set; } = string.Empty;
        public string Sha256Hash { get; set; } = string.Empty;
        public string TransmissionMode { get; set; } = "MetadataOnly";
        public string? ExtractionNote { get; set; }
    }

    public class AiDraftReviewDecisionDto
    {
        public Guid DecisionId { get; set; }
        public int SequenceNumber { get; set; }
        public string DecisionAction { get; set; } = string.Empty;
        public string PreviousReviewState { get; set; } = string.Empty;
        public string NewReviewState { get; set; } = string.Empty;
        public string AiOriginalCategory { get; set; } = string.Empty;
        public string? QmSelectedCategory { get; set; }
        public string? EditedSummaryAr { get; set; }
        public string? DecisionReason { get; set; }
        public Guid? PromotedFindingId { get; set; }
        public string CorrelationId { get; set; } = string.Empty;
        public Guid DecidedByUserId { get; set; }
        public string DecidedByNameAr { get; set; } = string.Empty;
        public DateTime DecidedAtUtc { get; set; }
    }

    public class AiFindingDraftDto
    {
        public string DraftId { get; set; } = string.Empty;
        public Guid RunId { get; set; }
        public Guid AuditId { get; set; }
        public string SessionId { get; set; } = string.Empty;
        public string CriterionId { get; set; } = string.Empty;
        public Guid? IsoRequirementId { get; set; }
        public string ItemCode { get; set; } = string.Empty;
        public string ClauseReference { get; set; } = string.Empty;
        public string CriteriaText { get; set; } = string.Empty;
        public string AiConclusionCategory { get; set; } = string.Empty;
        public string SummaryAr { get; set; } = string.Empty;
        public string? RationaleAr { get; set; }
        public double? CandidateSimilarityScore { get; set; }
        public string? AdequacyStatus { get; set; }
        public string? CriticVerdict { get; set; }
        public string? CriticNotes { get; set; }
        public List<AiMatchedLocatorDto> MatchedLocators { get; set; } = new();
        public string? AbsenceRationale { get; set; }
        public AiEpistemicBreakdownDto? EpistemicBreakdown { get; set; }
        public List<string> ModelNames { get; set; } = new();
        public bool DegradedMode { get; set; }
        public bool AdvisoryOnly { get; set; } = true;
        public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;

        // Quality Manager authoritative human-in-the-loop review state (preserves SummaryAr immutable)
        public string ReviewState { get; set; } = "ProposedByAi";
        public string QmDecisionStatus { get; set; } = "PendingReview"; // PendingReview | Accepted | EditedAndAccepted | Overridden | Rejected
        public string? QmFinalCategory { get; set; }
        public string? QmEditedSummaryAr { get; set; }
        public string? QmOverrideReason { get; set; }
        public Guid? QmReviewedByUserId { get; set; }
        public string? QmReviewedByNameAr { get; set; }
        public DateTime? QmReviewedAtUtc { get; set; }
        public Guid? PromotedFindingId { get; set; }
        public DateTime? PromotedAtUtc { get; set; }
        public List<AiDraftReviewDecisionDto> DecisionHistory { get; set; } = new();
    }

    public class AiAuditDraftBundleDto
    {
        public Guid AuditId { get; set; }
        public Guid? RunId { get; set; }
        public int? RunNumber { get; set; }
        public string? LastRunSessionId { get; set; }
        public string? CorrelationId { get; set; }
        public DateTime? LastRunAtUtc { get; set; }
        public string? ExecutionStatus { get; set; }
        public bool DegradedMode { get; set; }
        public bool UsedLlmInference { get; set; }
        public string? ConfiguredModel { get; set; }
        public List<string> UsedModelNames { get; set; } = new();
        public Dictionary<string, int> SummaryByCategory { get; set; } = new();
        public int EvaluatedEvidenceCount { get; set; }
        public bool AdvisoryOnly { get; set; } = true;
        public string? AdvisoryNotice { get; set; }
        public string? ScopeSnapshotSha256 { get; set; }
        public int AgentErrorsCount { get; set; }
        public List<string> AgentErrors { get; set; } = new();
        public List<string> ExtractionWarnings { get; set; } = new();
        public AiEpistemicBreakdownDto? EpistemicSummary { get; set; }
        public List<AiEvaluatedEvidenceVersionDto> EvaluatedEvidenceVersions { get; set; } = new();
        public List<AiAgentTraceDto> AgentTraces { get; set; } = new();
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public List<AiFindingDraftDto> Drafts { get; set; } = new();
    }

    public class AiAnalysisRunSummaryDto
    {
        public Guid RunId { get; set; }
        public Guid AuditId { get; set; }
        public int RunNumber { get; set; }
        public string SessionId { get; set; } = string.Empty;
        public string CorrelationId { get; set; } = string.Empty;
        public Guid RequestedByUserId { get; set; }
        public string RequestedByNameAr { get; set; } = string.Empty;
        public DateTime RequestedAtUtc { get; set; }
        public DateTime? CompletedAtUtc { get; set; }
        public string ExecutionStatus { get; set; } = string.Empty;
        public bool AdvisoryOnly { get; set; } = true;
        public bool DegradedMode { get; set; }
        public bool UsedLlmInference { get; set; }
        public string? ConfiguredModel { get; set; }
        public List<string> UsedModelNames { get; set; } = new();
        public int FindingsCount { get; set; }
        public int TracesCount { get; set; }
        public int AgentErrorsCount { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public double? DurationMs { get; set; }
    }

    public class QmDraftDecisionRequest
    {
        [Required(ErrorMessage = "يجب تحديد قرار مدير الجودة")]
        [MaxLength(30)]
        public string Decision { get; set; } = string.Empty; // Accept | EditAndAccept | Override | Reject

        [MaxLength(50)]
        public string? QmFinalCategory { get; set; }

        [MaxLength(4000)]
        public string? EditedSummaryAr { get; set; }

        [MaxLength(1000)]
        public string? OverrideReason { get; set; }

        public bool RecordFormalFinding { get; set; } = false;
    }
}

