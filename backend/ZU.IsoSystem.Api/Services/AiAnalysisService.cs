using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Services.Storage;
using ZU.IsoSystem.Api.Services.Validation;

namespace ZU.IsoSystem.Api.Services
{
    public interface IAiAnalysisClient
    {
        Task<AiServiceStatusDto> GetHealthAsync(CancellationToken cancellationToken = default);
        Task<FastApiAnalyzeAuditResponse?> AnalyzeAuditAsync(FastApiAnalyzeAuditRequest request, CancellationToken cancellationToken = default);
    }

    public interface IAiAdvisoryService
    {
        Task<AiServiceStatusDto> GetServiceStatusAsync(CancellationToken cancellationToken = default);
        Task<AiAuditDraftBundleDto> GetDraftBundleAsync(Guid auditId);
        Task<AiAuditDraftBundleDto> GetDraftBundleAsync(Guid auditId, Guid? runId);
        Task<List<AiAnalysisRunSummaryDto>> GetAnalysisRunsAsync(Guid auditId);
        Task<List<AiDraftReviewDecisionDto>> GetDraftDecisionHistoryAsync(Guid auditId, string draftId);
        Task<AiAuditDraftBundleDto> RunAdvisoryAnalysisAsync(Guid auditId, TriggerAiAnalysisRequest request, Guid callerUserId, CancellationToken cancellationToken = default);
        Task<AiFindingDraftDto> RecordQmDecisionAsync(Guid auditId, string draftId, QmDraftDecisionRequest request, Guid callerUserId);
    }

    public sealed class AiCircuitBreakerSnapshot
    {
        public string State { get; init; } = "Closed";
        public int ConsecutiveFailures { get; init; }
        public DateTime? OpenedUntilUtc { get; init; }
        public string? LastFailureReason { get; init; }
        public DateTime? LastFailureAtUtc { get; init; }
    }

    public interface IAiServiceCircuitBreaker
    {
        AiCircuitBreakerSnapshot GetSnapshot();
        bool TryBeginRequest(out AiCircuitBreakerSnapshot snapshot);
        void RecordSuccess();
        void RecordFailure(string reason, int failureThreshold, TimeSpan openDuration);
    }

    public sealed class AiServiceCircuitBreaker : IAiServiceCircuitBreaker
    {
        private readonly object _gate = new();
        private readonly Func<DateTime> _utcNow;
        private string _state = "Closed";
        private int _consecutiveFailures;
        private DateTime? _openedUntilUtc;
        private DateTime? _lastFailureAtUtc;
        private string? _lastFailureReason;
        private bool _halfOpenProbeInFlight;

        public AiServiceCircuitBreaker(Func<DateTime>? utcNowProvider = null)
        {
            _utcNow = utcNowProvider ?? (() => DateTime.UtcNow);
        }

        public AiCircuitBreakerSnapshot GetSnapshot()
        {
            lock (_gate)
            {
                RefreshHalfOpenLocked(_utcNow());
                return BuildSnapshotLocked();
            }
        }

        public bool TryBeginRequest(out AiCircuitBreakerSnapshot snapshot)
        {
            lock (_gate)
            {
                var now = _utcNow();
                RefreshHalfOpenLocked(now);

                if (string.Equals(_state, "Open", StringComparison.Ordinal))
                {
                    snapshot = BuildSnapshotLocked();
                    return false;
                }

                if (string.Equals(_state, "HalfOpen", StringComparison.Ordinal))
                {
                    if (_halfOpenProbeInFlight)
                    {
                        snapshot = BuildSnapshotLocked();
                        return false;
                    }
                    _halfOpenProbeInFlight = true;
                }

                snapshot = BuildSnapshotLocked();
                return true;
            }
        }

        public void RecordSuccess()
        {
            lock (_gate)
            {
                _state = "Closed";
                _consecutiveFailures = 0;
                _openedUntilUtc = null;
                _lastFailureReason = null;
                _lastFailureAtUtc = null;
                _halfOpenProbeInFlight = false;
            }
        }

        public void RecordFailure(string reason, int failureThreshold, TimeSpan openDuration)
        {
            lock (_gate)
            {
                var now = _utcNow();
                _consecutiveFailures++;
                _lastFailureReason = reason;
                _lastFailureAtUtc = now;
                _halfOpenProbeInFlight = false;

                var safeThreshold = Math.Max(1, failureThreshold);
                var safeDuration = openDuration <= TimeSpan.Zero ? TimeSpan.FromSeconds(30) : openDuration;

                if (string.Equals(_state, "HalfOpen", StringComparison.Ordinal) || _consecutiveFailures >= safeThreshold)
                {
                    _state = "Open";
                    _openedUntilUtc = now.Add(safeDuration);
                }
            }
        }

        private void RefreshHalfOpenLocked(DateTime now)
        {
            if (string.Equals(_state, "Open", StringComparison.Ordinal) &&
                _openedUntilUtc.HasValue &&
                now >= _openedUntilUtc.Value)
            {
                _state = "HalfOpen";
                _halfOpenProbeInFlight = false;
            }
        }

        private AiCircuitBreakerSnapshot BuildSnapshotLocked() => new()
        {
            State = _state,
            ConsecutiveFailures = _consecutiveFailures,
            OpenedUntilUtc = _openedUntilUtc,
            LastFailureReason = _lastFailureReason,
            LastFailureAtUtc = _lastFailureAtUtc
        };
    }

    public sealed class AiServiceUnavailableException : InvalidOperationException
    {
        public string ErrorCode { get; }
        public string ExecutionStatus { get; }
        public string CorrelationId { get; }
        public HttpStatusCode? HttpStatusCode { get; }
        public Guid? RunId { get; set; }

        public AiServiceUnavailableException(
            string errorCode,
            string executionStatus,
            string message,
            string correlationId,
            HttpStatusCode? httpStatusCode = null,
            Exception? innerException = null)
            : base(message, innerException)
        {
            ErrorCode = errorCode;
            ExecutionStatus = executionStatus;
            CorrelationId = correlationId;
            HttpStatusCode = httpStatusCode;
        }
    }

    #region Python FastAPI Wire Contracts
    public class FastApiHealthResponse
    {
        [JsonPropertyName("status")]
        public string Status { get; set; } = string.Empty;
        [JsonPropertyName("correlation_id")]
        public string? CorrelationId { get; set; }
        [JsonPropertyName("process_healthy")]
        public bool ProcessHealthy { get; set; } = true;
        [JsonPropertyName("service_ready")]
        public bool ServiceReady { get; set; } = true;
        [JsonPropertyName("inference_ready")]
        public bool InferenceReady { get; set; }
        [JsonPropertyName("advisory_only")]
        public bool AdvisoryOnly { get; set; } = true;
        [JsonPropertyName("air_gapped")]
        public bool AirGapped { get; set; }
        [JsonPropertyName("configured_model")]
        public string? ConfiguredModel { get; set; }
        [JsonPropertyName("ollama_connected")]
        public bool OllamaConnected { get; set; }
        [JsonPropertyName("ollama_model_ready")]
        public bool OllamaModelReady { get; set; }
        [JsonPropertyName("available_models")]
        public List<string> AvailableModels { get; set; } = new();
        [JsonPropertyName("configuration_warnings")]
        public List<string> ConfigurationWarnings { get; set; } = new();
        [JsonPropertyName("error_message")]
        public string? ErrorMessage { get; set; }
    }

    public class FastApiReadinessResponse
    {
        [JsonPropertyName("status")]
        public string Status { get; set; } = string.Empty;
        [JsonPropertyName("correlation_id")]
        public string? CorrelationId { get; set; }
        [JsonPropertyName("service_ready")]
        public bool ServiceReady { get; set; }
        [JsonPropertyName("db_ready")]
        public bool DbReady { get; set; }
        [JsonPropertyName("inference_ready")]
        public bool InferenceReady { get; set; }
        [JsonPropertyName("configured_model")]
        public string? ConfiguredModel { get; set; }
        [JsonPropertyName("ollama_host")]
        public string? OllamaHost { get; set; }
        [JsonPropertyName("available_models")]
        public List<string> AvailableModels { get; set; } = new();
        [JsonPropertyName("configuration_warnings")]
        public List<string> ConfigurationWarnings { get; set; } = new();
        [JsonPropertyName("error_message")]
        public string? ErrorMessage { get; set; }
    }

    public class FastApiCriterionPayload
    {
        [JsonPropertyName("criterion_id")]
        public string CriterionId { get; set; } = string.Empty;
        [JsonPropertyName("iso_requirement_id")]
        public string? IsoRequirementId { get; set; }
        [JsonPropertyName("clause_number")]
        public string? ClauseNumber { get; set; }
        [JsonPropertyName("item_code")]
        public string ItemCode { get; set; } = string.Empty;
        [JsonPropertyName("criteria_text")]
        public string CriteriaText { get; set; } = string.Empty;
        [JsonPropertyName("clause_reference")]
        public string ClauseReference { get; set; } = string.Empty;
        [JsonPropertyName("applicability_status")]
        public string ApplicabilityStatus { get; set; } = "APPLICABLE";
        [JsonPropertyName("applicability_justification")]
        public string? ApplicabilityJustification { get; set; }
        [JsonPropertyName("expected_evidence_hint")]
        public string? ExpectedEvidenceHint { get; set; }
    }

    public class FastApiEvidenceMetadata
    {
        [JsonPropertyName("document_code")]
        public string? DocumentCode { get; set; }
        [JsonPropertyName("title")]
        public string? Title { get; set; }
        [JsonPropertyName("category")]
        public string? Category { get; set; }
        [JsonPropertyName("version_number")]
        public int? VersionNumber { get; set; }
        [JsonPropertyName("revision_reason")]
        public string? RevisionReason { get; set; }
        [JsonPropertyName("validation_notes")]
        public string? ValidationNotes { get; set; }
        [JsonPropertyName("transmission_mode")]
        public string? TransmissionMode { get; set; }
    }

    public class FastApiEvidencePayload
    {
        [JsonPropertyName("document_id")]
        public string DocumentId { get; set; } = string.Empty;
        [JsonPropertyName("evidence_document_id")]
        public string? EvidenceDocumentId { get; set; }
        [JsonPropertyName("evidence_version_id")]
        public string? EvidenceVersionId { get; set; }
        [JsonPropertyName("version_number")]
        public int? VersionNumber { get; set; }
        [JsonPropertyName("document_code")]
        public string? DocumentCode { get; set; }
        [JsonPropertyName("original_filename")]
        public string OriginalFilename { get; set; } = string.Empty;
        [JsonPropertyName("mime_type")]
        public string? MimeType { get; set; }
        [JsonPropertyName("sha256_hash")]
        public string Sha256Hash { get; set; } = string.Empty;
        [JsonPropertyName("page_number")]
        public int PageNumber { get; set; } = 1;
        [JsonPropertyName("paragraph_index")]
        public int ParagraphIndex { get; set; } = 1;
        [JsonPropertyName("text")]
        public string Text { get; set; } = string.Empty;
        [JsonPropertyName("content_base64")]
        public string? ContentBase64 { get; set; }
        [JsonPropertyName("source_extraction_note")]
        public string? SourceExtractionNote { get; set; }
        [JsonPropertyName("metadata")]
        public FastApiEvidenceMetadata? Metadata { get; set; }
        [JsonPropertyName("document_role")]
        public string DocumentRole { get; set; } = "AUDIT_EVIDENCE";
    }

    public class FastApiAnalyzeAuditRequest
    {
        [JsonPropertyName("session_id")]
        public string SessionId { get; set; } = string.Empty;
        [JsonPropertyName("audit_id")]
        public string? AuditId { get; set; }
        [JsonPropertyName("correlation_id")]
        public string? CorrelationId { get; set; }
        [JsonPropertyName("entity_code")]
        public string EntityCode { get; set; } = string.Empty;
        [JsonPropertyName("standard_code")]
        public string? StandardCode { get; set; }
        [JsonPropertyName("scope_snapshot_sha256")]
        public string? ScopeSnapshotSha256 { get; set; }
        [JsonPropertyName("evidence_version_ids")]
        public List<string> EvidenceVersionIds { get; set; } = new();
        [JsonPropertyName("items")]
        public List<FastApiCriterionPayload> Items { get; set; } = new();
        [JsonPropertyName("evidences")]
        public List<FastApiEvidencePayload> Evidences { get; set; } = new();
        [JsonPropertyName("model_override")]
        public string? ModelOverride { get; set; }
        [JsonPropertyName("persist_session")]
        public bool PersistSession { get; set; } = false;
    }

    public class FastApiMatchedLocator
    {
        [JsonPropertyName("document_id")]
        public string DocumentId { get; set; } = string.Empty;
        [JsonPropertyName("original_filename")]
        public string OriginalFilename { get; set; } = string.Empty;
        [JsonPropertyName("file_hash_sha256")]
        public string? FileHashSha256 { get; set; }
        [JsonPropertyName("page_number")]
        public int? PageNumber { get; set; }
        [JsonPropertyName("paragraph_index")]
        public int? ParagraphIndex { get; set; }
        [JsonPropertyName("table_index")]
        public int? TableIndex { get; set; }
        [JsonPropertyName("row_index")]
        public int? RowIndex { get; set; }
        [JsonPropertyName("cell_index")]
        public int? CellIndex { get; set; }
        [JsonPropertyName("verbatim_text")]
        public string VerbatimText { get; set; } = string.Empty;
    }

    public class FastApiVerificationDetails
    {
        [JsonPropertyName("candidate_similarity_score")]
        public double CandidateSimilarityScore { get; set; }
        [JsonPropertyName("adequacy_status")]
        public string? AdequacyStatus { get; set; }
        [JsonPropertyName("verification_notes")]
        public string? VerificationNotes { get; set; }
        [JsonPropertyName("matched_locators")]
        public List<FastApiMatchedLocator> MatchedLocators { get; set; } = new();
    }

    public class FastApiAbsenceProvenance
    {
        [JsonPropertyName("absence_record_id")]
        public string? AbsenceRecordId { get; set; }
        [JsonPropertyName("dossier_manifest_hash")]
        public string? DossierManifestHash { get; set; }
        [JsonPropertyName("evaluated_document_hashes")]
        public List<string> EvaluatedDocumentHashes { get; set; } = new();
        [JsonPropertyName("queries_executed")]
        public List<string> QueriesExecuted { get; set; } = new();
        [JsonPropertyName("max_similarity_observed")]
        public double? MaxSimilarityObserved { get; set; }
        [JsonPropertyName("explanatory_rationale")]
        public string? ExplanatoryRationale { get; set; }
    }

    public class FastApiEpistemicBreakdown
    {
        [JsonPropertyName("verified_facts")]
        public List<string> VerifiedFacts { get; set; } = new();
        [JsonPropertyName("unsupported_claims")]
        public List<string> UnsupportedClaims { get; set; } = new();
        [JsonPropertyName("uncertainties")]
        public List<string> Uncertainties { get; set; } = new();
        [JsonPropertyName("agent_errors")]
        public List<string> AgentErrors { get; set; } = new();
    }

    public class FastApiTraceSummary
    {
        [JsonPropertyName("trace_id")]
        public string TraceId { get; set; } = string.Empty;
        [JsonPropertyName("criterion_id")]
        public string CriterionId { get; set; } = string.Empty;
        [JsonPropertyName("agent_role")]
        public string AgentRole { get; set; } = string.Empty;
        [JsonPropertyName("status")]
        public string Status { get; set; } = string.Empty;
        [JsonPropertyName("model_name")]
        public string? ModelName { get; set; }
        [JsonPropertyName("execution_time_ms")]
        public double ExecutionTimeMs { get; set; }
        [JsonPropertyName("input_summary")]
        public string InputSummary { get; set; } = string.Empty;
        [JsonPropertyName("output_summary")]
        public string OutputSummary { get; set; } = string.Empty;
        [JsonPropertyName("critic_verdict")]
        public string? CriticVerdict { get; set; }
        [JsonPropertyName("critic_notes")]
        public string? CriticNotes { get; set; }
    }

    public class FastApiAuditFinding
    {
        [JsonPropertyName("finding_id")]
        public string FindingId { get; set; } = string.Empty;
        [JsonPropertyName("criterion_id")]
        public string CriterionId { get; set; } = string.Empty;
        [JsonPropertyName("iso_requirement_id")]
        public string? IsoRequirementId { get; set; }
        [JsonPropertyName("item_code")]
        public string ItemCode { get; set; } = string.Empty;
        [JsonPropertyName("criteria_text")]
        public string CriteriaText { get; set; } = string.Empty;
        [JsonPropertyName("clause_reference")]
        public string ClauseReference { get; set; } = string.Empty;
        [JsonPropertyName("conclusion_category")]
        public string ConclusionCategory { get; set; } = string.Empty;
        [JsonPropertyName("summary_ar")]
        public string SummaryAr { get; set; } = string.Empty;
        [JsonPropertyName("advisory_only")]
        public bool? AdvisoryOnly { get; set; }
        [JsonPropertyName("critic_verdict")]
        public string? CriticVerdict { get; set; }
        [JsonPropertyName("critic_notes")]
        public string? CriticNotes { get; set; }
        [JsonPropertyName("verification_details")]
        public FastApiVerificationDetails? VerificationDetails { get; set; }
        [JsonPropertyName("absence_provenance")]
        public FastApiAbsenceProvenance? AbsenceProvenance { get; set; }
        [JsonPropertyName("epistemic_breakdown")]
        public FastApiEpistemicBreakdown? EpistemicBreakdown { get; set; }
    }

    public class FastApiAnalyzeAuditResponse
    {
        [JsonPropertyName("session_id")]
        public string SessionId { get; set; } = string.Empty;
        [JsonPropertyName("audit_id")]
        public string? AuditId { get; set; }
        [JsonPropertyName("correlation_id")]
        public string? CorrelationId { get; set; }
        [JsonPropertyName("entity_code")]
        public string EntityCode { get; set; } = string.Empty;
        [JsonPropertyName("standard_code")]
        public string? StandardCode { get; set; }
        [JsonPropertyName("scope_snapshot_sha256")]
        public string? ScopeSnapshotSha256 { get; set; }
        [JsonPropertyName("advisory_only")]
        public bool? AdvisoryOnly { get; set; }
        [JsonPropertyName("advisory_notice")]
        public string? AdvisoryNotice { get; set; }
        [JsonPropertyName("degraded_mode")]
        public bool DegradedMode { get; set; }
        [JsonPropertyName("used_llm_inference")]
        public bool? UsedLlmInference { get; set; }
        [JsonPropertyName("execution_status")]
        public string? ExecutionStatus { get; set; }
        [JsonPropertyName("used_model_names")]
        public List<string> UsedModelNames { get; set; } = new();
        [JsonPropertyName("findings_count")]
        public int FindingsCount { get; set; }
        [JsonPropertyName("summary_by_category")]
        public Dictionary<string, int>? SummaryByCategory { get; set; }
        [JsonPropertyName("findings")]
        public List<FastApiAuditFinding>? Findings { get; set; }
        [JsonPropertyName("epistemic_summary")]
        public FastApiEpistemicBreakdown? EpistemicSummary { get; set; }
        [JsonPropertyName("agent_errors_count")]
        public int AgentErrorsCount { get; set; }
        [JsonPropertyName("agent_errors")]
        public List<string> AgentErrors { get; set; } = new();
        [JsonPropertyName("evaluated_evidence_version_ids")]
        public List<string> EvaluatedEvidenceVersionIds { get; set; } = new();
        [JsonPropertyName("extraction_warnings")]
        public List<string> ExtractionWarnings { get; set; } = new();
        [JsonPropertyName("traces_count")]
        public int TracesCount { get; set; }
        [JsonPropertyName("traces")]
        public List<FastApiTraceSummary> Traces { get; set; } = new();
        [JsonPropertyName("generated_at_utc")]
        public DateTime? GeneratedAtUtc { get; set; }
    }
    #endregion

    public class AiAnalysisClient : IAiAnalysisClient
    {
        public const string ServiceTokenHeaderName = "X-ZU-AI-Service-Token";

        private static readonly JsonSerializerOptions WireJsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly HttpClient _http;
        private readonly AiServiceSettings _settings;
        private readonly ILogger<AiAnalysisClient> _logger;
        private readonly IAiServiceCircuitBreaker _circuitBreaker;

        public AiAnalysisClient(
            HttpClient http,
            IOptions<AiServiceSettings> settings,
            ILogger<AiAnalysisClient> logger,
            IAiServiceCircuitBreaker? circuitBreaker = null)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _settings = settings?.Value ?? new AiServiceSettings();
            _logger = logger ?? NullLogger<AiAnalysisClient>.Instance;
            _circuitBreaker = circuitBreaker ?? new AiServiceCircuitBreaker();
        }

        public static bool TryValidateLoopbackBaseUri(string? rawBaseUrl, out Uri? baseUri, out string? errorMessage)
        {
            baseUri = null;
            if (string.IsNullOrWhiteSpace(rawBaseUrl))
            {
                errorMessage = "إعداد BaseUrl لخدمة الذكاء الاصطناعي فارغ؛ يجب تحديد عنوان محلي (Loopback) صريح.";
                return false;
            }

            if (!Uri.TryCreate(rawBaseUrl.Trim().TrimEnd('/'), UriKind.Absolute, out var parsed) ||
                (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
            {
                errorMessage = $"عنوان خدمة الذكاء الاصطناعي '{rawBaseUrl}' غير صالح؛ يجب أن يبدأ بـ http:// أو https://.";
                return false;
            }

            if (!IsLoopbackHost(parsed.Host))
            {
                errorMessage = $"تم رفض عنوان خدمة الذكاء الاصطناعي '{rawBaseUrl}' لأن الضبط المقيد يفرض عناوين محلية فقط (127.0.0.1 / localhost / ::1) لضمان العزل الشبكي.";
                return false;
            }

            baseUri = parsed;
            errorMessage = null;
            return true;
        }

        public static bool TryValidateServiceToken(string? rawToken, out string? errorMessage)
        {
            if (string.IsNullOrWhiteSpace(rawToken))
            {
                errorMessage = "رمز المصادقة الداخلي لخدمة الذكاء الاصطناعي (AiServiceSettings:ServiceToken) غير مهيأ؛ يجب ضبطه عبر متغيرات البيئة أو مخزن الأسرار المعتمد.";
                return false;
            }

            errorMessage = null;
            return true;
        }

        private static bool IsLoopbackHost(string? host)
        {
            if (string.IsNullOrWhiteSpace(host))
            {
                return false;
            }

            var cleaned = host.Trim().Trim('[', ']').TrimEnd('.');
            if (string.Equals(cleaned, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return IPAddress.TryParse(cleaned, out var ip) && IPAddress.IsLoopback(ip);
        }

        private Uri ResolveEndpointUri(Uri validatedBaseUri, string relativePath)
        {
            var effectiveBase = _http.BaseAddress ?? validatedBaseUri;
            return new Uri(effectiveBase.ToString().TrimEnd('/') + relativePath, UriKind.Absolute);
        }

        private static string ResolveCorrelationId(string? suppliedCorrelationId)
        {
            if (!string.IsNullOrWhiteSpace(suppliedCorrelationId))
            {
                return suppliedCorrelationId.Trim();
            }

            return $"CORR-{Guid.NewGuid():N}"[..17];
        }

        public async Task<AiServiceStatusDto> GetHealthAsync(CancellationToken cancellationToken = default)
        {
            var corrId = ResolveCorrelationId(Activity.Current?.Id);
            var breaker = _circuitBreaker.GetSnapshot();
            var status = new AiServiceStatusDto
            {
                Enabled = _settings.Enabled,
                ServiceBaseUrl = _settings.BaseUrl,
                AirGapped = true,
                OperationalState = "SERVICE_UNAVAILABLE",
                CircuitBreakerState = breaker.State,
                ConsecutiveFailures = breaker.ConsecutiveFailures,
                CircuitOpenedUntilUtc = breaker.OpenedUntilUtc,
                CorrelationId = corrId
            };

            if (!_settings.Enabled)
            {
                status.OperationalState = "DISABLED";
                status.ErrorMessage = "خدمة الذكاء الاصطناعي الاستشارية معطلة في الإعدادات؛ تستمر جميع عمليات التدقيق يدوياً بشكل طبيعي.";
                return status;
            }

            if (!TryValidateLoopbackBaseUri(_settings.BaseUrl, out var validBaseUri, out var configError) || validBaseUri == null)
            {
                status.OperationalState = "CONFIGURATION_ERROR";
                status.ConfigurationWarnings.Add(configError!);
                status.ErrorMessage = configError;
                return status;
            }

            if (!TryValidateServiceToken(_settings.ServiceToken, out var tokenError))
            {
                status.OperationalState = "CONFIGURATION_ERROR";
                status.ConfigurationWarnings.Add(tokenError!);
                status.ErrorMessage = tokenError;
                return status;
            }

            try
            {
                var healthTimeout = TimeSpan.FromSeconds(Math.Clamp(_settings.HealthTimeoutSeconds, 1, 30));
                using var healthResp = await SendWithBoundedRetriesAsync(
                    () =>
                    {
                        var req = new HttpRequestMessage(HttpMethod.Get, ResolveEndpointUri(validBaseUri, "/health"));
                        req.Headers.TryAddWithoutValidation("X-Correlation-ID", corrId);
                        req.Headers.TryAddWithoutValidation(ServiceTokenHeaderName, _settings.ServiceToken.Trim());
                        return req;
                    },
                    healthTimeout,
                    maxRetries: 0,
                    cancellationToken);

                if (!healthResp.IsSuccessStatusCode)
                {
                    status.OperationalState = string.Equals(breaker.State, "Open", StringComparison.Ordinal)
                        ? "CIRCUIT_OPEN"
                        : "SERVICE_UNAVAILABLE";
                    status.ErrorMessage = $"تعذر فحص خدمة الذكاء الاصطناعي المحلية (HTTP {(int)healthResp.StatusCode}).";
                    return status;
                }

                var healthPayload = await healthResp.Content.ReadFromJsonAsync<FastApiHealthResponse>(WireJsonOptions, cancellationToken);
                if (healthPayload == null)
                {
                    status.ErrorMessage = "استجابة فحص /health فارغة أو غير مكتملة.";
                    return status;
                }

                status.ProcessHealthy = string.Equals(healthPayload.Status, "healthy", StringComparison.OrdinalIgnoreCase) && healthPayload.ProcessHealthy;
                status.AirGapped = healthPayload.AirGapped;
                status.ConfiguredModel = healthPayload.ConfiguredModel;
                status.OllamaConnected = healthPayload.OllamaConnected;
                status.OllamaModelReady = healthPayload.OllamaModelReady;
                status.AvailableModels = healthPayload.AvailableModels ?? new List<string>();
                status.ConfigurationWarnings = healthPayload.ConfigurationWarnings ?? new List<string>();
                status.ErrorMessage = healthPayload.ErrorMessage;
                if (!string.IsNullOrWhiteSpace(healthPayload.CorrelationId))
                {
                    status.CorrelationId = healthPayload.CorrelationId;
                }

                // Query /ready to separate process liveness from database & config readiness
                await PopulateReadinessAsync(validBaseUri, corrId, healthTimeout, status, cancellationToken);

                status.InferenceReady = status.ServiceReady && status.OllamaConnected && status.OllamaModelReady;
                status.IsOnline = status.ProcessHealthy && status.ServiceReady;
                if (string.Equals(breaker.State, "Open", StringComparison.Ordinal))
                {
                    status.OperationalState = "CIRCUIT_OPEN";
                }
                else if (!status.IsOnline)
                {
                    status.OperationalState = "SERVICE_UNAVAILABLE";
                }
                else if (!status.InferenceReady)
                {
                    status.OperationalState = "DEGRADED_NO_INFERENCE";
                }
                else
                {
                    status.OperationalState = "READY";
                }

                return status;
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is OperationCanceledException || ex is JsonException)
            {
                _logger.LogWarning(ex, "Local Multi-Agent AI service probe failed [corr={CorrelationId}] at {BaseUrl}", corrId, _settings.BaseUrl);
                status.IsOnline = false;
                status.ProcessHealthy = false;
                status.ServiceReady = false;
                status.OperationalState = string.Equals(breaker.State, "Open", StringComparison.Ordinal)
                    ? "CIRCUIT_OPEN"
                    : "SERVICE_UNAVAILABLE";
                status.ErrorMessage = "خدمة الوكلاء المتعددة المحلية غير متصلة حالياً أو استغرقت وقتاً أطول من المهلة. يبقى النظام يعمل بكامل خصائصه دون تأثير.";
                return status;
            }
        }

        private async Task PopulateReadinessAsync(
            Uri baseUri,
            string corrId,
            TimeSpan timeout,
            AiServiceStatusDto status,
            CancellationToken cancellationToken)
        {
            using var readyResp = await SendWithBoundedRetriesAsync(
                () =>
                {
                    var req = new HttpRequestMessage(HttpMethod.Get, ResolveEndpointUri(baseUri, "/ready"));
                    req.Headers.TryAddWithoutValidation("X-Correlation-ID", corrId);
                    req.Headers.TryAddWithoutValidation(ServiceTokenHeaderName, _settings.ServiceToken.Trim());
                    return req;
                },
                timeout,
                maxRetries: 0,
                cancellationToken);

            if (readyResp.StatusCode == HttpStatusCode.NotFound)
            {
                // Minimal health-only stub compatibility
                status.ServiceReady = status.ProcessHealthy;
                status.DbReady = status.ProcessHealthy;
                status.InferenceReady = status.OllamaConnected && status.OllamaModelReady;
                return;
            }

            if (!readyResp.IsSuccessStatusCode)
            {
                var detail = await readyResp.Content.ReadAsStringAsync(cancellationToken);
                status.ServiceReady = false;
                status.DbReady = false;
                status.ErrorMessage ??= $"فحص الجاهزية /ready أعاد HTTP {(int)readyResp.StatusCode}: {detail}";
                return;
            }

            var readyPayload = await readyResp.Content.ReadFromJsonAsync<FastApiReadinessResponse>(WireJsonOptions, cancellationToken);
            if (readyPayload == null)
            {
                status.ServiceReady = false;
                status.DbReady = false;
                status.ErrorMessage ??= "استجابة فحص الجاهزية /ready غير صالحة.";
                return;
            }

            status.ServiceReady = readyPayload.ServiceReady;
            status.DbReady = readyPayload.DbReady;
            status.InferenceReady = readyPayload.InferenceReady;
            if (!string.IsNullOrWhiteSpace(readyPayload.ConfiguredModel))
            {
                status.ConfiguredModel = readyPayload.ConfiguredModel;
            }
            if (readyPayload.AvailableModels.Count > 0)
            {
                status.AvailableModels = readyPayload.AvailableModels;
            }
            foreach (var warn in readyPayload.ConfigurationWarnings)
            {
                if (!string.IsNullOrWhiteSpace(warn) && !status.ConfigurationWarnings.Contains(warn))
                {
                    status.ConfigurationWarnings.Add(warn);
                }
            }
            status.ErrorMessage ??= readyPayload.ErrorMessage;
        }

        public async Task<FastApiAnalyzeAuditResponse?> AnalyzeAuditAsync(
            FastApiAnalyzeAuditRequest request,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            var corrId = ResolveCorrelationId(request.CorrelationId ?? Activity.Current?.Id);
            request.CorrelationId = corrId;

            if (!_settings.Enabled)
            {
                return null;
            }

            if (!TryValidateLoopbackBaseUri(_settings.BaseUrl, out var validBaseUri, out var configError) || validBaseUri == null)
            {
                throw new AiServiceUnavailableException(
                    "AI_CONFIGURATION_INVALID",
                    "SERVICE_UNAVAILABLE",
                    configError ?? "إعداد عنوان خدمة الذكاء الاصطناعي غير صالح.",
                    corrId);
            }

            if (!TryValidateServiceToken(_settings.ServiceToken, out var tokenError))
            {
                throw new AiServiceUnavailableException(
                    "AI_CONFIGURATION_INVALID",
                    "SERVICE_UNAVAILABLE",
                    tokenError ?? "رمز المصادقة الداخلي لخدمة الذكاء الاصطناعي غير مهيأ.",
                    corrId);
            }

            if (!_circuitBreaker.TryBeginRequest(out var snap))
            {
                var openUntil = snap.OpenedUntilUtc?.ToString("O") ?? "soon";
                throw new AiServiceUnavailableException(
                    "AI_CIRCUIT_OPEN",
                    "CIRCUIT_OPEN",
                    $"تم إيقاف استدعاء خدمة الذكاء الاصطناعي مؤقتاً بسبب تكرار الأعطال (Circuit Breaker Open حتى {openUntil}). يستمر النظام بالعمل اليدوي بشكل طبيعي.",
                    corrId);
            }

            var targetUri = ResolveEndpointUri(validBaseUri, "/api/v1/analyze-audit");
            var requestTimeout = TimeSpan.FromSeconds(Math.Clamp(_settings.TimeoutSeconds, 2, 600));
            var maxRetries = Math.Clamp(_settings.MaxRetries, 0, 3);
            var openDuration = TimeSpan.FromSeconds(Math.Clamp(_settings.CircuitBreakerOpenSeconds, 1, 300));
            var sw = Stopwatch.StartNew();

            _logger.LogInformation(
                "[AI Client corr={CorrelationId}] Dispatching analyze-audit session={SessionId} audit={AuditId} items={ItemCount} evidences={EvidenceCount}",
                corrId, request.SessionId, request.AuditId, request.Items.Count, request.Evidences.Count);

            try
            {
                using var resp = await SendWithBoundedRetriesAsync(
                    () =>
                    {
                        var msg = new HttpRequestMessage(HttpMethod.Post, targetUri)
                        {
                            Content = JsonContent.Create(request, options: WireJsonOptions)
                        };
                        msg.Headers.TryAddWithoutValidation("X-Correlation-ID", corrId);
                        msg.Headers.TryAddWithoutValidation(ServiceTokenHeaderName, _settings.ServiceToken.Trim());
                        return msg;
                    },
                    requestTimeout,
                    maxRetries,
                    cancellationToken);

                var rawBody = await resp.Content.ReadAsStringAsync(cancellationToken);

                if (!resp.IsSuccessStatusCode)
                {
                    if ((int)resp.StatusCode >= 500)
                    {
                        var reason = $"HTTP {(int)resp.StatusCode} from {targetUri}";
                        _circuitBreaker.RecordFailure(reason, _settings.CircuitBreakerFailureThreshold, openDuration);
                        throw new AiServiceUnavailableException(
                            "AI_SERVICE_UNAVAILABLE",
                            "SERVICE_UNAVAILABLE",
                            $"فشل استدعاء خدمة التحليل الذكي (HTTP {(int)resp.StatusCode}): {TruncateForError(rawBody)}",
                            corrId,
                            resp.StatusCode);
                    }

                    throw new AiServiceUnavailableException(
                        "AI_HTTP_ERROR",
                        "AGENT_ERROR",
                        $"رفضت خدمة التحليل الذكي الطلب (HTTP {(int)resp.StatusCode}): {TruncateForError(rawBody)}",
                        corrId,
                        resp.StatusCode);
                }

                FastApiAnalyzeAuditResponse? parsed;
                try
                {
                    parsed = JsonSerializer.Deserialize<FastApiAnalyzeAuditResponse>(rawBody, WireJsonOptions);
                }
                catch (JsonException jex)
                {
                    _circuitBreaker.RecordFailure("Malformed JSON response", _settings.CircuitBreakerFailureThreshold, openDuration);
                    throw new AiServiceUnavailableException(
                        "AI_MALFORMED_RESPONSE",
                        "MALFORMED_RESPONSE",
                        "أعادت خدمة الذكاء الاصطناعي استجابة JSON غير صالحة أو غير مكتملة.",
                        corrId,
                        resp.StatusCode,
                        jex);
                }

                ValidateParsedResponseOrThrow(parsed, corrId, openDuration);

                parsed!.CorrelationId ??= resp.Headers.TryGetValues("X-Correlation-ID", out var vals)
                    ? vals.FirstOrDefault() ?? corrId
                    : corrId;

                _circuitBreaker.RecordSuccess();
                _logger.LogInformation(
                    "[AI Client corr={CorrelationId}] Completed analyze-audit in {ElapsedMs:F1}ms session={SessionId} findings={FindingsCount} traces={TracesCount} degraded={Degraded}",
                    parsed.CorrelationId, sw.Elapsed.TotalMilliseconds, parsed.SessionId, parsed.Findings!.Count, parsed.Traces.Count, parsed.DegradedMode);

                return parsed;
            }
            catch (AiServiceUnavailableException)
            {
                throw;
            }
            catch (OperationCanceledException oex) when (!cancellationToken.IsCancellationRequested)
            {
                _circuitBreaker.RecordFailure("Request timeout", _settings.CircuitBreakerFailureThreshold, openDuration);
                throw new AiServiceUnavailableException(
                    "AI_TIMEOUT",
                    "TIMEOUT",
                    $"انتهت مهلة انتظار استجابة خدمة الذكاء الاصطناعي المحلية ({requestTimeout.TotalSeconds:F0} ثانية).",
                    corrId,
                    null,
                    oex);
            }
            catch (HttpRequestException hex)
            {
                _circuitBreaker.RecordFailure(hex.Message, _settings.CircuitBreakerFailureThreshold, openDuration);
                throw new AiServiceUnavailableException(
                    "AI_SERVICE_UNAVAILABLE",
                    "SERVICE_UNAVAILABLE",
                    $"تعذر الاتصال بخدمة التحليل الذكي المحلية (FastAPI): {hex.Message}",
                    corrId,
                    hex.StatusCode,
                    hex);
            }
        }

        private async Task<HttpResponseMessage> SendWithBoundedRetriesAsync(
            Func<HttpRequestMessage> messageFactory,
            TimeSpan attemptTimeout,
            int maxRetries,
            CancellationToken callerCancellationToken)
        {
            HttpResponseMessage? lastTransientResponse = null;

            for (var attempt = 0; attempt <= maxRetries; attempt++)
            {
                callerCancellationToken.ThrowIfCancellationRequested();

                if (attempt > 0)
                {
                    var delayMs = Math.Clamp(_settings.RetryBaseDelayMs, 10, 5000) * attempt;
                    await Task.Delay(delayMs, callerCancellationToken);
                }

                lastTransientResponse?.Dispose();
                lastTransientResponse = null;

                using var msg = messageFactory();
                using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(callerCancellationToken);
                attemptCts.CancelAfter(attemptTimeout);

                try
                {
                    var response = await _http.SendAsync(msg, HttpCompletionOption.ResponseContentRead, attemptCts.Token);
                    if (IsTransientStatusCode(response.StatusCode) && attempt < maxRetries)
                    {
                        lastTransientResponse = response;
                        _logger.LogWarning(
                            "Transient AI HTTP {StatusCode} on attempt {Attempt}/{MaxAttempts}; retrying.",
                            (int)response.StatusCode, attempt + 1, maxRetries + 1);
                        continue;
                    }

                    return response;
                }
                catch (HttpRequestException hex) when (attempt < maxRetries && !callerCancellationToken.IsCancellationRequested)
                {
                    _logger.LogWarning(
                        hex,
                        "Transient AI transport error on attempt {Attempt}/{MaxAttempts}; retrying.",
                        attempt + 1, maxRetries + 1);
                }
            }

            if (lastTransientResponse != null)
            {
                return lastTransientResponse;
            }

            throw new HttpRequestException("AI service unreachable after bounded retry attempts.");
        }

        private static bool IsTransientStatusCode(HttpStatusCode code)
            => code == HttpStatusCode.BadGateway
               || code == HttpStatusCode.ServiceUnavailable
               || code == HttpStatusCode.GatewayTimeout;

        private void ValidateParsedResponseOrThrow(
            FastApiAnalyzeAuditResponse? parsed,
            string corrId,
            TimeSpan openDuration)
        {
            if (parsed == null ||
                string.IsNullOrWhiteSpace(parsed.SessionId) ||
                parsed.Findings == null ||
                parsed.SummaryByCategory == null)
            {
                _circuitBreaker.RecordFailure("Contract validation failed", _settings.CircuitBreakerFailureThreshold, openDuration);
                throw new AiServiceUnavailableException(
                    "AI_MALFORMED_RESPONSE",
                    "MALFORMED_RESPONSE",
                    "استجابة خدمة الذكاء الاصطناعي تفتقد حقول العقد الإلزامية (session_id / findings / summary_by_category).",
                    corrId);
            }

            if (parsed.AdvisoryOnly == false || parsed.Findings.Any(f => f.AdvisoryOnly == false))
            {
                _circuitBreaker.RecordFailure("Advisory invariant violation", _settings.CircuitBreakerFailureThreshold, openDuration);
                throw new AiServiceUnavailableException(
                    "AI_MALFORMED_RESPONSE",
                    "MALFORMED_RESPONSE",
                    "تم رفض الاستجابة لانتهاك قاعدة الحوكمة: لا يجوز للذكاء الاصطناعي إصدار مخرجات غير استشارية (advisory_only=false).",
                    corrId);
            }
        }

        private static string TruncateForError(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return "(empty)";
            }
            var trimmed = text.Trim();
            return trimmed.Length <= 400 ? trimmed : trimmed[..400] + "...";
        }
    }

    public class AiAdvisoryService : IAiAdvisoryService
    {
        private static readonly HashSet<string> ValidDecisionValues = new(StringComparer.OrdinalIgnoreCase)
        {
            "Accept", "EditAndAccept", "Override", "Reject"
        };

        private static readonly HashSet<string> ValidCategoryValues = new(StringComparer.OrdinalIgnoreCase)
        {
            "CONFORMING",
            "NON_CONFORMING",
            "VERIFIED_NONCONFORMITY",
            "POTENTIAL_NONCONFORMITY",
            "EVIDENCE_NOT_PROVIDED",
            "OBSERVATION",
            "OPPORTUNITY_FOR_IMPROVEMENT",
            "NOT_APPLICABLE",
            "REQUIRES_HUMAN_REVIEW"
        };

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> AuditLocks = new();

        private readonly IsoDbContext _db;
        private readonly IAiAnalysisClient _aiClient;
        private readonly IEvidenceStorageProvider _storage;
        private readonly IPolicyService _policyService;
        private readonly AiServiceSettings _aiSettings;
        private readonly ILogger<AiAdvisoryService> _logger;
        private readonly string _advisoryFolder;

        public AiAdvisoryService(
            IsoDbContext db,
            IAiAnalysisClient aiClient,
            IEvidenceStorageProvider storage,
            IPolicyService policyService,
            IOptions<V1WorkspaceSettings> workspaceOptions,
            IOptions<AiServiceSettings>? aiSettings = null,
            ILogger<AiAdvisoryService>? logger = null)
        {
            _db = db;
            _aiClient = aiClient;
            _storage = storage;
            _policyService = policyService;
            _aiSettings = aiSettings?.Value ?? new AiServiceSettings();
            _logger = logger ?? NullLogger<AiAdvisoryService>.Instance;

            var root = workspaceOptions.Value.StorageRootPath;
            if (!Path.IsPathRooted(root))
            {
                root = Path.Combine(AppContext.BaseDirectory, root);
            }
            _advisoryFolder = Path.Combine(root, "ai_advisory");
            Directory.CreateDirectory(_advisoryFolder);
        }

        public Task<AiServiceStatusDto> GetServiceStatusAsync(CancellationToken cancellationToken = default)
            => _aiClient.GetHealthAsync(cancellationToken);

        public Task<AiAuditDraftBundleDto> GetDraftBundleAsync(Guid auditId)
            => GetDraftBundleAsync(auditId, null);

        public async Task<AiAuditDraftBundleDto> GetDraftBundleAsync(Guid auditId, Guid? runId)
        {
            var auditLock = AuditLocks.GetOrAdd(auditId, _ => new SemaphoreSlim(1, 1));
            await auditLock.WaitAsync();
            try
            {
                return await ReadBundleInternalAsync(auditId, runId);
            }
            finally
            {
                auditLock.Release();
            }
        }

        public async Task<List<AiAnalysisRunSummaryDto>> GetAnalysisRunsAsync(Guid auditId)
        {
            var runs = await _db.AiAnalysisRuns
                .Include(r => r.RequestedByUser)
                .AsNoTracking()
                .Where(r => r.AuditId == auditId)
                .OrderByDescending(r => r.RunNumber)
                .ToListAsync();

            return runs.Select(r => new AiAnalysisRunSummaryDto
            {
                RunId = r.Id,
                AuditId = r.AuditId,
                RunNumber = r.RunNumber,
                SessionId = r.SessionId,
                CorrelationId = r.CorrelationId,
                RequestedByUserId = r.RequestedByUserId,
                RequestedByNameAr = r.RequestedByUser?.FullNameAr ?? "مدير الجودة",
                RequestedAtUtc = r.RequestedAtUtc,
                CompletedAtUtc = r.CompletedAtUtc,
                ExecutionStatus = r.ExecutionStatus,
                AdvisoryOnly = r.AdvisoryOnly,
                DegradedMode = r.DegradedMode,
                UsedLlmInference = r.UsedLlmInference,
                ConfiguredModel = r.ConfiguredModel,
                UsedModelNames = DeserializeList(r.UsedModelNamesJson),
                FindingsCount = r.FindingsCount,
                TracesCount = r.TracesCount,
                AgentErrorsCount = r.AgentErrorsCount,
                ErrorCode = r.ErrorCode,
                ErrorMessage = r.ErrorMessage,
                DurationMs = r.DurationMs
            }).ToList();
        }

        public async Task<List<AiDraftReviewDecisionDto>> GetDraftDecisionHistoryAsync(Guid auditId, string draftId)
        {
            if (!Guid.TryParse(draftId, out var draftGuid))
            {
                return new List<AiDraftReviewDecisionDto>();
            }

            var decisions = await _db.AiDraftReviewDecisions
                .Include(d => d.DecidedByUser)
                .AsNoTracking()
                .Where(d => d.AuditId == auditId && d.DraftId == draftGuid)
                .OrderBy(d => d.SequenceNumber)
                .ToListAsync();

            return decisions.Select(MapDecisionDto).ToList();
        }

        public async Task<AiAuditDraftBundleDto> RunAdvisoryAnalysisAsync(
            Guid auditId,
            TriggerAiAnalysisRequest request,
            Guid callerUserId,
            CancellationToken cancellationToken = default)
        {
            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            var audit = await _db.Audits
                .Include(a => a.OrganizationalUnit)
                .Include(a => a.IsoStandard)
                .Include(a => a.ScopeSnapshot)
                .Include(a => a.ScopeClassifications)
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == auditId, cancellationToken);

            if (audit == null)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            if (!ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(audit.OrganizationalUnit))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.ScopeViolation,
                    $"الوحدة التنظيمية المرتبطة بالتدقيق ('{audit.OrganizationalUnit?.Code ?? "UNKNOWN"}') غير مشمولة في نطاق التحليل الذكي المعتمد.");
            }

            if (string.Equals(audit.CurrentStatus, "Closed", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditNotEditable,
                    "لا يمكن تشغيل التحليل الذكي على تدقيق مغلق (Closed Read-Only).");
            }

            // 1. Gather applicable ISO requirements honoring persisted AuditScopeClassifications
            var reqQuery = _db.IsoRequirements
                .Include(r => r.IsoClause)
                .AsNoTracking()
                .Where(r => r.IsoClause.IsoStandardId == audit.IsoStandardId);

            if (request.RequirementIds != null && request.RequirementIds.Count > 0)
            {
                reqQuery = reqQuery.Where(r => request.RequirementIds.Contains(r.Id));
            }

            var allStandardRequirements = await reqQuery
                .OrderBy(r => r.IsoClause.ClauseNumber)
                .ThenBy(r => r.RequirementCode)
                .ToListAsync(cancellationToken);

            var classificationByReqId = (audit.ScopeClassifications ?? Array.Empty<AuditScopeClassification>())
                .ToDictionary(c => c.IsoRequirementId, c => c);

            var explicitFilter = request.RequirementIds != null && request.RequirementIds.Count > 0;
            var criterionItems = new List<FastApiCriterionPayload>();
            var reqByCriterionId = new Dictionary<string, IsoRequirement>(StringComparer.OrdinalIgnoreCase);

            foreach (var r in allStandardRequirements)
            {
                classificationByReqId.TryGetValue(r.Id, out var cls);
                var isNotApplicable = cls != null && string.Equals(cls.ApplicabilityStatus, "NotApplicable", StringComparison.OrdinalIgnoreCase);
                if (isNotApplicable && !explicitFilter)
                {
                    continue;
                }

                var mappedAppStatus = isNotApplicable ? "EXEMPT_DOCUMENTED" : "APPLICABLE";
                criterionItems.Add(new FastApiCriterionPayload
                {
                    CriterionId = r.RequirementCode,
                    IsoRequirementId = r.Id.ToString("D"),
                    ClauseNumber = r.IsoClause.ClauseNumber,
                    ItemCode = r.RequirementCode,
                    CriteriaText = r.DescriptionAr,
                    ClauseReference = $"{audit.IsoStandard.Code} - {r.IsoClause.ClauseNumber}",
                    ApplicabilityStatus = mappedAppStatus,
                    ApplicabilityJustification = cls?.NonApplicabilityJustification
                });
                reqByCriterionId[r.RequirementCode] = r;
            }

            if (criterionItems.Count == 0)
            {
                throw new InvalidOperationException("لا توجد متطلبات منطبقة مرتبطة بهذه العملية لإجراء التحليل الاستشاري.");
            }

            var correlationId = Activity.Current?.Id ?? $"CORR-{Guid.NewGuid():N}"[..17];
            var sessionId = $"ZU-{audit.Id:N}"[..14] + "-" + Guid.NewGuid().ToString("N")[..8];
            var runId = Guid.NewGuid();
            var startedAt = DateTime.UtcNow;
            var sw = Stopwatch.StartNew();
            var auditLock = AuditLocks.GetOrAdd(auditId, _ => new SemaphoreSlim(1, 1));

            // 2. Gather strictly safe evidence (Active mapping + Active version + Security scan Passed ONLY)
            var mappings = await _db.EvidenceRequirementMappings
                .Include(m => m.EvidenceVersion)
                    .ThenInclude(v => v.EvidenceDocument)
                .AsNoTracking()
                .Where(m => m.AuditId == auditId
                    && m.IsActive
                    && m.MappingOperationalStatus == "Active"
                    && m.EvidenceVersion.LifecycleStatus == "Active"
                    && m.EvidenceVersion.FileSecurityScanStatus == "Passed")
                .ToListAsync(cancellationToken);

            List<FastApiEvidencePayload> evidences;
            List<AiAnalysisRunEvidenceVersion> runEvidenceRecords;
            List<string> extractionNotes;
            try
            {
                (evidences, runEvidenceRecords, extractionNotes) = await BuildEvidencePayloadsAsync(mappings, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                var cancelledRun = new AiAnalysisRun
                {
                    Id = runId,
                    AuditId = auditId,
                    SessionId = sessionId,
                    CorrelationId = correlationId,
                    RequestedByUserId = callerUserId,
                    RequestedAtUtc = startedAt,
                    CompletedAtUtc = DateTime.UtcNow,
                    DurationMs = sw.Elapsed.TotalMilliseconds,
                    ExecutionStatus = "CANCELLED",
                    AdvisoryOnly = true,
                    DegradedMode = true,
                    UsedLlmInference = false,
                    ConfiguredModel = string.IsNullOrWhiteSpace(request.ModelOverride) ? null : request.ModelOverride.Trim(),
                    ScopeSnapshotSha256 = audit.ScopeSnapshot?.ScopeSnapshotSha256,
                    ErrorCode = "CALLER_CANCELLED",
                    ErrorMessage = "تم إلغاء الطلب من المتصل أثناء قراءة ملفات الأدلة قبل إرسال التحليل.",
                    PythonServiceUrl = _aiSettings.BaseUrl ?? string.Empty
                };
                await PersistFailedRunAsync(cancelledRun, new List<AiAnalysisRunEvidenceVersion>(), auditLock, CancellationToken.None);
                throw;
            }

            // 3. Gather active unit policies as contextual governance references
            var activePolicies = await _policyService.GetPoliciesAsync(unitCode: audit.OrganizationalUnit.Code, status: "Active");
            var policyContextList = new List<object>();
            foreach (var pol in activePolicies)
            {
                var polText = $"سياسة معتمدة ({pol.PolicyCode} - {pol.Version}): {pol.TitleAr}. {pol.SummaryAr} البند: {pol.IsoClauseReference ?? "عام"}";
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(polText))).ToLowerInvariant();
                policyContextList.Add(new
                {
                    pol.Id,
                    pol.PolicyCode,
                    pol.Version,
                    pol.VersionNumber,
                    pol.TitleAr,
                    pol.IsoClauseReference
                });
                evidences.Add(new FastApiEvidencePayload
                {
                    DocumentId = $"POL-{pol.Id:D}",
                    DocumentCode = pol.PolicyCode,
                    OriginalFilename = $"{pol.PolicyCode}_v{pol.Version}.txt",
                    Sha256Hash = hash,
                    PageNumber = 1,
                    ParagraphIndex = evidences.Count + 1,
                    Text = polText,
                    DocumentRole = "INSTRUCTION_MANUAL"
                });
            }

            if (!string.IsNullOrWhiteSpace(request.SupplementalEvidenceText))
            {
                var noteText = request.SupplementalEvidenceText.Trim();
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(noteText))).ToLowerInvariant();
                evidences.Add(new FastApiEvidencePayload
                {
                    DocumentId = $"SUPP-{Guid.NewGuid():N}",
                    DocumentCode = "QM-NOTE",
                    OriginalFilename = "qm_supplemental_notes.txt",
                    Sha256Hash = hash,
                    PageNumber = 1,
                    ParagraphIndex = evidences.Count + 1,
                    Text = noteText,
                    DocumentRole = "AUDIT_EVIDENCE"
                });
            }

            var payload = new FastApiAnalyzeAuditRequest
            {
                SessionId = sessionId,
                AuditId = audit.Id.ToString("D"),
                CorrelationId = correlationId,
                EntityCode = audit.OrganizationalUnit.Code,
                StandardCode = audit.IsoStandard.Code,
                ScopeSnapshotSha256 = audit.ScopeSnapshot?.ScopeSnapshotSha256,
                EvidenceVersionIds = runEvidenceRecords.Select(e => e.EvidenceVersionId.ToString("D")).ToList(),
                ModelOverride = string.IsNullOrWhiteSpace(request.ModelOverride) ? null : request.ModelOverride.Trim(),
                PersistSession = false,
                Items = criterionItems,
                Evidences = evidences
            };

            var maxExistingRunNum = await _db.AiAnalysisRuns
                .Where(r => r.AuditId == auditId)
                .OrderByDescending(r => r.RunNumber)
                .Select(r => r.RunNumber)
                .FirstOrDefaultAsync(cancellationToken);

            var runEntity = new AiAnalysisRun
            {
                Id = runId,
                AuditId = auditId,
                RunNumber = maxExistingRunNum + 1,
                SessionId = sessionId,
                CorrelationId = correlationId,
                RequestedByUserId = callerUserId,
                RequestedAtUtc = startedAt,
                ExecutionStatus = "RUNNING",
                AdvisoryOnly = true,
                DegradedMode = true,
                UsedLlmInference = false,
                ConfiguredModel = payload.ModelOverride,
                ScopeSnapshotSha256 = audit.ScopeSnapshot?.ScopeSnapshotSha256,
                PolicyContextJson = JsonSerializer.Serialize(policyContextList, JsonOptions),
                EvaluatedEvidenceVersionIdsJson = JsonSerializer.Serialize(payload.EvidenceVersionIds, JsonOptions),
                ExtractionWarningsJson = JsonSerializer.Serialize(extractionNotes, JsonOptions),
                PythonServiceUrl = _aiSettings.BaseUrl ?? string.Empty
            };

            FastApiAnalyzeAuditResponse? response;
            try
            {
                response = await _aiClient.AnalyzeAuditAsync(payload, cancellationToken);
                if (response == null)
                {
                    throw new AiServiceUnavailableException(
                        "AI_SERVICE_DISABLED",
                        "SERVICE_UNAVAILABLE",
                        "خدمة الذكاء الاصطناعي معطلة أو غير متاحة.",
                        correlationId);
                }
            }
            catch (AiServiceUnavailableException aex)
            {
                runEntity.CompletedAtUtc = DateTime.UtcNow;
                runEntity.DurationMs = sw.Elapsed.TotalMilliseconds;
                runEntity.ExecutionStatus = aex.ExecutionStatus;
                runEntity.ErrorCode = aex.ErrorCode;
                runEntity.ErrorMessage = aex.Message;
                runEntity.RunNumber = await GetNextRunNumberLockedAsync(auditId, auditLock, cancellationToken);
                await PersistFailedRunAsync(runEntity, runEvidenceRecords, auditLock, cancellationToken);
                aex.RunId = runEntity.Id;
                throw;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                runEntity.CompletedAtUtc = DateTime.UtcNow;
                runEntity.DurationMs = sw.Elapsed.TotalMilliseconds;
                runEntity.ExecutionStatus = "CANCELLED";
                runEntity.ErrorCode = "CALLER_CANCELLED";
                runEntity.ErrorMessage = "تم إلغاء الطلب من المتصل قبل إتمام التحليل.";
                await PersistFailedRunAsync(runEntity, runEvidenceRecords, auditLock, CancellationToken.None);
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is OperationCanceledException)
            {
                var exStatus = ex is HttpRequestException ? "SERVICE_UNAVAILABLE" : "TIMEOUT";
                var errCode = ex is HttpRequestException ? "AI_SERVICE_UNAVAILABLE" : "AI_TIMEOUT";
                var wrapped = new AiServiceUnavailableException(
                    errCode,
                    exStatus,
                    "تعذر الاتصال بخدمة التحليل الذكي المحلية (FastAPI/Ollama). يمكنك متابعة العمل والتقييم يدوياً كالمعتاد.",
                    correlationId,
                    null,
                    ex);
                runEntity.CompletedAtUtc = DateTime.UtcNow;
                runEntity.DurationMs = sw.Elapsed.TotalMilliseconds;
                runEntity.ExecutionStatus = wrapped.ExecutionStatus;
                runEntity.ErrorCode = wrapped.ErrorCode;
                runEntity.ErrorMessage = wrapped.Message;
                await PersistFailedRunAsync(runEntity, runEvidenceRecords, auditLock, CancellationToken.None);
                wrapped.RunId = runEntity.Id;
                throw wrapped;
            }

            // Compute truthful execution telemetry on the .NET boundary — never misrepresent RULE_GUARD_NO_LLM as LLM inference
            var (truthfulUsedLlm, truthfulDegraded, truthfulExecutionStatus) = EvaluateTruthfulExecution(response);
            var combinedWarnings = extractionNotes
                .Concat(response.ExtractionWarnings ?? new List<string>())
                .Where(w => !string.IsNullOrWhiteSpace(w))
                .Distinct()
                .ToList();

            var now = DateTime.UtcNow;
            var traceEntities = new List<AiAgentTrace>();
            var seq = 1;
            foreach (var tr in response.Traces ?? new List<FastApiTraceSummary>())
            {
                traceEntities.Add(new AiAgentTrace
                {
                    Id = Guid.NewGuid(),
                    RunId = runId,
                    AuditId = auditId,
                    SequenceNumber = seq++,
                    TraceId = tr.TraceId,
                    CriterionId = tr.CriterionId,
                    AgentRole = tr.AgentRole,
                    AgentStatus = tr.Status,
                    ModelName = tr.ModelName,
                    ExecutionTimeMs = tr.ExecutionTimeMs,
                    InputSummary = tr.InputSummary,
                    OutputSummary = tr.OutputSummary,
                    CriticVerdict = tr.CriticVerdict,
                    CriticNotes = tr.CriticNotes,
                    CreatedAtUtc = now
                });
            }

            var draftEntities = new List<AiFindingDraft>();
            foreach (var f in response.Findings ?? new List<FastApiAuditFinding>())
            {
                if (!reqByCriterionId.TryGetValue(f.CriterionId, out var matchedReq) &&
                    Guid.TryParse(f.IsoRequirementId, out var parsedReqId))
                {
                    matchedReq = allStandardRequirements.FirstOrDefault(r => r.Id == parsedReqId);
                }
                var critTraces = traceEntities.Where(t => string.Equals(t.CriterionId, f.CriterionId, StringComparison.OrdinalIgnoreCase)).ToList();
                var critVerdict = f.CriticVerdict ?? critTraces.LastOrDefault(t => !string.IsNullOrWhiteSpace(t.CriticVerdict))?.CriticVerdict;
                var critNotes = f.CriticNotes ?? critTraces.LastOrDefault(t => !string.IsNullOrWhiteSpace(t.CriticNotes))?.CriticNotes;

                var locators = f.VerificationDetails?.MatchedLocators?.Select(l => new AiMatchedLocatorDto
                {
                    DocumentId = l.DocumentId,
                    OriginalFilename = l.OriginalFilename,
                    FileHashSha256 = l.FileHashSha256,
                    PageNumber = l.PageNumber,
                    ParagraphIndex = l.ParagraphIndex,
                    TableIndex = l.TableIndex,
                    RowIndex = l.RowIndex,
                    CellIndex = l.CellIndex,
                    VerbatimText = l.VerbatimText
                }).ToList() ?? new List<AiMatchedLocatorDto>();

                draftEntities.Add(new AiFindingDraft
                {
                    Id = Guid.NewGuid(),
                    RunId = runId,
                    AuditId = auditId,
                    IsoRequirementId = matchedReq?.Id,
                    CriterionCode = f.CriterionId,
                    ItemCode = f.ItemCode,
                    ClauseNumber = f.ClauseReference,
                    CriteriaText = f.CriteriaText,
                    AdvisoryOnly = true,
                    AiConclusionCategory = f.ConclusionCategory,
                    AiSummaryAr = f.SummaryAr,
                    AiRationaleAr = f.VerificationDetails?.VerificationNotes ?? string.Empty,
                    AdequacyStatus = f.VerificationDetails?.AdequacyStatus,
                    CandidateSimilarityScore = f.VerificationDetails?.CandidateSimilarityScore ?? 0.0,
                    CriticVerdict = critVerdict,
                    CriticNotes = critNotes,
                    CitedLocatorsJson = JsonSerializer.Serialize(locators, JsonOptions),
                    AbsenceProvenanceJson = f.AbsenceProvenance != null
                        ? JsonSerializer.Serialize(f.AbsenceProvenance, JsonOptions)
                        : null,
                    EpistemicBreakdownJson = f.EpistemicBreakdown != null
                        ? JsonSerializer.Serialize(MapEpistemicDto(f.EpistemicBreakdown), JsonOptions)
                        : null,
                    UsedModelNamesJson = JsonSerializer.Serialize(response.UsedModelNames, JsonOptions),
                    ReviewState = "ProposedByAi",
                    CreatedAtUtc = now
                });
            }

            runEntity.CompletedAtUtc = now;
            runEntity.DurationMs = sw.Elapsed.TotalMilliseconds;
            runEntity.ExecutionStatus = truthfulExecutionStatus;
            runEntity.DegradedMode = truthfulDegraded;
            runEntity.UsedLlmInference = truthfulUsedLlm;
            runEntity.UsedModelNamesJson = JsonSerializer.Serialize(response.UsedModelNames, JsonOptions);
            runEntity.EvaluatedEvidenceVersionIdsJson = JsonSerializer.Serialize(
                (response.EvaluatedEvidenceVersionIds?.Count ?? 0) > 0
                    ? response.EvaluatedEvidenceVersionIds!
                    : payload.EvidenceVersionIds,
                JsonOptions);
            runEntity.EpistemicSummaryJson = response.EpistemicSummary != null
                ? JsonSerializer.Serialize(MapEpistemicDto(response.EpistemicSummary), JsonOptions)
                : null;
            runEntity.SummaryByCategoryJson = JsonSerializer.Serialize(
                response.SummaryByCategory ?? new Dictionary<string, int>(),
                JsonOptions);
            runEntity.ExtractionWarningsJson = JsonSerializer.Serialize(combinedWarnings, JsonOptions);
            runEntity.AgentErrorsJson = JsonSerializer.Serialize(response.AgentErrors ?? new List<string>(), JsonOptions);
            runEntity.AgentErrorsCount = response.AgentErrorsCount > 0
                ? response.AgentErrorsCount
                : (response.AgentErrors?.Count ?? 0);
            runEntity.FindingsCount = draftEntities.Count;
            runEntity.TracesCount = traceEntities.Count;
            runEntity.AdvisoryNotice = response.AdvisoryNotice
                ?? "مخرجات النظام استشارية فقط؛ الصلاحية النهائية لاعتماد نتائج التدقيق محفوظة لمدقق الجودة البشري.";

            foreach (var evRec in runEvidenceRecords)
            {
                evRec.RunId = runId;
                evRec.CreatedAtUtc = now;
            }

            await auditLock.WaitAsync(cancellationToken);
            try
            {
                runEntity.RunNumber = await GetNextRunNumberUnsafeAsync(auditId, cancellationToken);
                _db.AiAnalysisRuns.Add(runEntity);
                _db.AiAnalysisRunEvidenceVersions.AddRange(runEvidenceRecords);
                _db.AiFindingDrafts.AddRange(draftEntities);
                _db.AiAgentTraces.AddRange(traceEntities);
                await _db.SaveChangesAsync(cancellationToken);

                var bundle = MapRunEntityToBundleDto(runEntity, runEvidenceRecords, draftEntities, traceEntities, new List<AiDraftReviewDecision>());
                return bundle;
            }
            finally
            {
                auditLock.Release();
            }
        }

        public async Task<AiFindingDraftDto> RecordQmDecisionAsync(Guid auditId, string draftId, QmDraftDecisionRequest request, Guid callerUserId)
        {
            var rawDecision = (request.Decision ?? string.Empty).Trim();
            if (!ValidDecisionValues.Contains(rawDecision))
            {
                throw new ArgumentException("القرار غير صالح؛ القيم المسموحة هي Accept أو EditAndAccept أو Override أو Reject.");
            }

            var normalizedDecision = ValidDecisionValues.First(v => v.Equals(rawDecision, StringComparison.OrdinalIgnoreCase));
            var reason = request.OverrideReason?.Trim();
            var editedSummary = request.EditedSummaryAr?.Trim();

            if (string.Equals(normalizedDecision, "Accept", StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(editedSummary))
            {
                // Treat Accept + EditedSummaryAr seamlessly as EditAndAccept
                normalizedDecision = "EditAndAccept";
            }

            if (string.Equals(normalizedDecision, "EditAndAccept", StringComparison.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(editedSummary))
                {
                    throw new ArgumentException("يجب إدخال نص الصياغة المعدل عند استخدام EditAndAccept.");
                }
                if (string.IsNullOrWhiteSpace(reason))
                {
                    throw new ArgumentException("يجب تقديم مبرر واضح عند تعديل صياغة مسودة الذكاء الاصطناعي.");
                }
            }
            else if (string.Equals(normalizedDecision, "Override", StringComparison.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(reason))
                {
                    throw new ArgumentException("يجب تقديم مبرر واضح عند تعديل/تجاوز تصنيف الذكاء الاصطناعي.");
                }
            }
            else if (string.Equals(normalizedDecision, "Reject", StringComparison.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(reason))
                {
                    throw new ArgumentException("يجب تقديم سبب الرفض عند رفض مسودة الذكاء الاصطناعي.");
                }
            }

            await QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, callerUserId);

            var audit = await _db.Audits
                .Include(a => a.OrganizationalUnit)
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == auditId);

            if (audit == null)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            if (!ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.IsOperationalUnit(audit.OrganizationalUnit))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.ScopeViolation,
                    $"الوحدة التنظيمية المرتبطة بالتدقيق ('{audit.OrganizationalUnit?.Code ?? "UNKNOWN"}') غير مشمولة في نطاق قرارات المراجعة الذكية المعتمد.");
            }

            if (string.Equals(audit.CurrentStatus, "Closed", StringComparison.OrdinalIgnoreCase))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditNotEditable,
                    "لا يمكن تعديل قرارات المراجعة أو تسجيل ملاحظات رسمية بعد إغلاق التدقيق (Closed Read-Only).");
            }

            var reviewer = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId);
            var reviewerName = reviewer?.FullNameAr ?? "مدير الجودة";

            var auditLock = AuditLocks.GetOrAdd(auditId, _ => new SemaphoreSlim(1, 1));
            await auditLock.WaitAsync();
            try
            {
                // Primary persistence lookup: EF Core AiFindingDrafts
                if (Guid.TryParse(draftId, out var draftGuid))
                {
                    var draftEntity = await _db.AiFindingDrafts
                        .Include(d => d.Run)
                        .FirstOrDefaultAsync(d => d.Id == draftGuid && d.AuditId == auditId);

                    if (draftEntity == null)
                    {
                        throw new KeyNotFoundException($"المسودة الاستشارية '{draftId}' غير موجودة لهذا التدقيق.");
                    }

                    return await ApplyDecisionToPersistedDraftAsync(
                        draftEntity,
                        auditId,
                        normalizedDecision,
                        request,
                        editedSummary,
                        reason,
                        callerUserId,
                        reviewerName);
                }

                // Fallback lookup for legacy file-seeded unit tests (e.g. "DRAFT-1" in V1Priority5And6Tests)
                var legacyBundle = await ReadLegacyFileBundleAsync(auditId);
                var legacyDraft = legacyBundle.Drafts.FirstOrDefault(d => string.Equals(d.DraftId, draftId, StringComparison.OrdinalIgnoreCase));
                if (legacyDraft == null)
                {
                    throw new KeyNotFoundException($"المسودة الاستشارية '{draftId}' غير موجودة لهذا التدقيق.");
                }

                return await ApplyDecisionToLegacyDraftAsync(
                    legacyBundle,
                    legacyDraft,
                    auditId,
                    normalizedDecision,
                    request,
                    editedSummary,
                    reason,
                    callerUserId,
                    reviewerName);
            }
            finally
            {
                auditLock.Release();
            }
        }

        private async Task<AiFindingDraftDto> ApplyDecisionToPersistedDraftAsync(
            AiFindingDraft draft,
            Guid auditId,
            string normalizedDecision,
            QmDraftDecisionRequest request,
            string? editedSummary,
            string? reason,
            Guid callerUserId,
            string reviewerName)
        {
            var (newReviewState, legacyStatus, finalCategory) = ResolveReviewOutcome(
                normalizedDecision,
                draft.AiConclusionCategory,
                request.QmFinalCategory);

            if (request.RecordFormalFinding)
            {
                if (string.Equals(normalizedDecision, "Reject", StringComparison.Ordinal))
                {
                    throw new ArgumentException("لا يمكن ترقية مسودة مرفوضة إلى ملاحظة تدقيق رسمية.");
                }

                if (!draft.IsoRequirementId.HasValue)
                {
                    throw new ArgumentException("لا يمكن ترقية مسودة غير مربوطة بمتطلب أيزو محدد (iso_requirement_id).");
                }
            }

            var prevReviewState = draft.ReviewState;
            var now = DateTime.UtcNow;
            var correlationId = Activity.Current?.Id ?? $"CORR-{Guid.NewGuid():N}"[..17];

            draft.ReviewState = newReviewState;
            draft.QmFinalCategory = finalCategory;
            if (!string.IsNullOrWhiteSpace(editedSummary))
            {
                draft.QmEditedSummaryAr = editedSummary;
            }
            draft.QmDecisionReason = reason;
            draft.QmDecidedByUserId = callerUserId;
            draft.QmDecidedAtUtc = now;

            var lastSeq = await _db.AiDraftReviewDecisions
                .Where(d => d.DraftId == draft.Id)
                .OrderByDescending(d => d.SequenceNumber)
                .Select(d => d.SequenceNumber)
                .FirstOrDefaultAsync();

            var decisionEvent = new AiDraftReviewDecision
            {
                Id = Guid.NewGuid(),
                DraftId = draft.Id,
                RunId = draft.RunId,
                AuditId = auditId,
                SequenceNumber = lastSeq + 1,
                DecisionAction = normalizedDecision,
                PreviousReviewState = prevReviewState,
                NewReviewState = newReviewState,
                AiOriginalCategory = draft.AiConclusionCategory,
                QmSelectedCategory = finalCategory,
                EditedSummaryAr = editedSummary,
                DecisionReason = reason,
                CorrelationId = correlationId,
                DecidedByUserId = callerUserId,
                DecidedAtUtc = now
            };
            _db.AiDraftReviewDecisions.Add(decisionEvent);

            if (request.RecordFormalFinding)
            {
                if (!draft.PromotedFindingId.HasValue && TryMapToOfficialFindingType(finalCategory, out var findingType))
                {
                    var authoritativeText = !string.IsNullOrWhiteSpace(draft.QmEditedSummaryAr)
                        ? draft.QmEditedSummaryAr
                        : draft.AiSummaryAr;

                    var formalFinding = new AuditFinding
                    {
                        Id = Guid.NewGuid(),
                        AuditId = auditId,
                        IsoRequirementId = draft.IsoRequirementId!.Value,
                        FindingType = findingType,
                        Description = string.IsNullOrWhiteSpace(reason)
                            ? authoritativeText
                            : $"{authoritativeText} | قرار مدير الجودة: {reason}",
                        Status = "Open",
                        LoggedByUserId = callerUserId,
                        LoggedAtUtc = now,
                        ResponseDueDate = now.AddDays(30)
                    };
                    _db.AuditFindings.Add(formalFinding);
                    draft.PromotedFindingId = formalFinding.Id;
                    draft.PromotedAtUtc = now;

                    _db.AiDraftReviewDecisions.Add(new AiDraftReviewDecision
                    {
                        Id = Guid.NewGuid(),
                        DraftId = draft.Id,
                        RunId = draft.RunId,
                        AuditId = auditId,
                        SequenceNumber = lastSeq + 2,
                        DecisionAction = "PromoteToFormalFinding",
                        PreviousReviewState = newReviewState,
                        NewReviewState = newReviewState,
                        AiOriginalCategory = draft.AiConclusionCategory,
                        QmSelectedCategory = finalCategory,
                        DecisionReason = reason,
                        PromotedFindingId = formalFinding.Id,
                        CorrelationId = correlationId,
                        DecidedByUserId = callerUserId,
                        DecidedAtUtc = now
                    });
                }
            }

            await _db.SaveChangesAsync();

            var history = await _db.AiDraftReviewDecisions
                .Include(d => d.DecidedByUser)
                .AsNoTracking()
                .Where(d => d.DraftId == draft.Id)
                .OrderBy(d => d.SequenceNumber)
                .ToListAsync();

            return MapDraftEntityToDto(draft, reviewerName, history);
        }

        private async Task<AiFindingDraftDto> ApplyDecisionToLegacyDraftAsync(
            AiAuditDraftBundleDto bundle,
            AiFindingDraftDto draft,
            Guid auditId,
            string normalizedDecision,
            QmDraftDecisionRequest request,
            string? editedSummary,
            string? reason,
            Guid callerUserId,
            string reviewerName)
        {
            var (newReviewState, legacyStatus, finalCategory) = ResolveReviewOutcome(
                normalizedDecision,
                draft.AiConclusionCategory,
                request.QmFinalCategory);

            draft.ReviewState = newReviewState;
            draft.QmDecisionStatus = legacyStatus;
            draft.QmFinalCategory = finalCategory;
            if (!string.IsNullOrWhiteSpace(editedSummary))
            {
                draft.QmEditedSummaryAr = editedSummary;
            }
            draft.QmOverrideReason = reason;
            draft.QmReviewedByUserId = callerUserId;
            draft.QmReviewedByNameAr = reviewerName;
            draft.QmReviewedAtUtc = DateTime.UtcNow;

            if (request.RecordFormalFinding &&
                !string.Equals(normalizedDecision, "Reject", StringComparison.Ordinal) &&
                draft.IsoRequirementId.HasValue &&
                !draft.PromotedFindingId.HasValue &&
                TryMapToOfficialFindingType(finalCategory, out var findingType))
            {
                var authoritativeText = !string.IsNullOrWhiteSpace(draft.QmEditedSummaryAr)
                    ? draft.QmEditedSummaryAr
                    : draft.SummaryAr;
                var finding = new AuditFinding
                {
                    Id = Guid.NewGuid(),
                    AuditId = auditId,
                    IsoRequirementId = draft.IsoRequirementId.Value,
                    FindingType = findingType,
                    Description = string.IsNullOrWhiteSpace(reason)
                        ? authoritativeText
                        : $"{authoritativeText} | قرار مدير الجودة: {reason}",
                    Status = "Open",
                    LoggedByUserId = callerUserId,
                    LoggedAtUtc = DateTime.UtcNow,
                    ResponseDueDate = DateTime.UtcNow.AddDays(30)
                };
                _db.AuditFindings.Add(finding);
                await _db.SaveChangesAsync();
                draft.PromotedFindingId = finding.Id;
                draft.PromotedAtUtc = DateTime.UtcNow;
            }

            await WriteLegacyBundleAtomicAsync(auditId, bundle);
            return draft;
        }

        private static (string ReviewState, string LegacyStatus, string FinalCategory) ResolveReviewOutcome(
            string normalizedDecision,
            string aiCategory,
            string? qmFinalCategory)
        {
            if (string.Equals(normalizedDecision, "Accept", StringComparison.Ordinal))
            {
                return ("AcceptedByQualityManager", "Accepted", aiCategory);
            }

            if (string.Equals(normalizedDecision, "EditAndAccept", StringComparison.Ordinal))
            {
                var category = string.IsNullOrWhiteSpace(qmFinalCategory)
                    ? aiCategory
                    : ValidateCategoryOrThrow(qmFinalCategory);
                return ("EditedAndAcceptedByQualityManager", "EditedAndAccepted", category);
            }

            if (string.Equals(normalizedDecision, "Override", StringComparison.Ordinal))
            {
                var category = ValidateCategoryOrThrow(qmFinalCategory);
                return ("OverriddenByQualityManager", "Overridden", category);
            }

            return ("RejectedByQualityManager", "Rejected", "REJECTED_BY_QM");
        }

        private static string ValidateCategoryOrThrow(string? category)
        {
            if (string.IsNullOrWhiteSpace(category) || !ValidCategoryValues.Contains(category.Trim()))
            {
                throw new ArgumentException("يجب اختيار تصنيف امتثال معتمد عند استخدام التعديل (Override).");
            }
            return ValidCategoryValues.First(v => v.Equals(category.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private static bool TryMapToOfficialFindingType(string? category, out string findingType)
        {
            if (string.Equals(category, "NON_CONFORMING", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(category, "VERIFIED_NONCONFORMITY", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(category, "EVIDENCE_NOT_PROVIDED", StringComparison.OrdinalIgnoreCase))
            {
                findingType = "NonConformance";
                return true;
            }

            if (string.Equals(category, "POTENTIAL_NONCONFORMITY", StringComparison.OrdinalIgnoreCase))
            {
                findingType = "MinorNonConformance";
                return true;
            }

            if (string.Equals(category, "OBSERVATION", StringComparison.OrdinalIgnoreCase))
            {
                findingType = "Observation";
                return true;
            }

            if (string.Equals(category, "OPPORTUNITY_FOR_IMPROVEMENT", StringComparison.OrdinalIgnoreCase))
            {
                findingType = "OpportunityForImprovement";
                return true;
            }

            findingType = string.Empty;
            return false;
        }

        private async Task<(List<FastApiEvidencePayload> Payloads, List<AiAnalysisRunEvidenceVersion> Records, List<string> Warnings)>
            BuildEvidencePayloadsAsync(List<EvidenceRequirementMapping> mappings, CancellationToken cancellationToken)
        {
            var evidences = new List<FastApiEvidencePayload>();
            var records = new List<AiAnalysisRunEvidenceVersion>();
            var warnings = new List<string>();
            var seenVersionIds = new HashSet<Guid>();
            var maxCumulativeBytes = Math.Clamp(_aiSettings.MaxCumulativeEvidenceBytes, 65536, 100 * 1024 * 1024);
            var configuredMaxFileBytes = Math.Clamp(_aiSettings.MaxEvidencePayloadBytes, 65536, 50 * 1024 * 1024);
            var maxFileBytes = Math.Min(configuredMaxFileBytes, maxCumulativeBytes);
            long remainingBudgetBytes = maxCumulativeBytes;

            foreach (var map in mappings)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var ver = map.EvidenceVersion;
                if (!seenVersionIds.Add(ver.Id))
                {
                    continue;
                }

                var doc = ver.EvidenceDocument;
                var totalSw = Stopwatch.StartNew();
                var phaseSw = Stopwatch.StartNew();
                var resolution = EvidenceVersionMetadataResolver.Resolve(ver, doc.DocumentCode);
                var metadataResolutionMs = phaseSw.Elapsed.TotalMilliseconds;

                var originalFilename = resolution.SanitizedOriginalFileName;
                var effectiveMime = !string.IsNullOrWhiteSpace(resolution.DetectedMimeType)
                    ? resolution.DetectedMimeType
                    : ver.MimeType;

                var metadata = new FastApiEvidenceMetadata
                {
                    DocumentCode = doc.DocumentCode,
                    Title = doc.Title,
                    Category = doc.Category,
                    VersionNumber = ver.VersionNumber,
                    RevisionReason = ver.RevisionReason,
                    ValidationNotes = ver.ValidationNotes
                };

                string transmissionMode = "MetadataOnly";
                string? extractionNote = null;
                string? contentBase64 = null;
                double storageReadMs = 0.0;
                double hashVerificationMs = 0.0;
                double base64EncodingMs = 0.0;
                long payloadBytes = 0;

                if (!resolution.HasValidSha256)
                {
                    transmissionMode = "Skipped";
                    extractionNote = resolution.FailureReason;
                    if (!string.IsNullOrWhiteSpace(extractionNote))
                    {
                        warnings.Add(extractionNote);
                    }
                }
                else if (!resolution.IsSuitableForExtraction)
                {
                    transmissionMode = resolution.RecommendedTransmissionMode;
                    extractionNote = resolution.FailureReason;
                    if (!string.IsNullOrWhiteSpace(extractionNote))
                    {
                        warnings.Add(extractionNote);
                    }
                }
                else if (!string.IsNullOrWhiteSpace(ver.StoragePath))
                {
                    try
                    {
                        if (await _storage.ExistsAsync(ver.StoragePath, cancellationToken))
                        {
                            phaseSw.Restart();
                            using var stream = await _storage.OpenReadAsync(ver.StoragePath, cancellationToken);
                            using var ms = new MemoryStream();
                            var buffer = new byte[81920];
                            long readTotal = 0;
                            var exceededLimit = false;

                            int bytesRead;
                            while ((bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length, cancellationToken)) > 0)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                readTotal += bytesRead;
                                if (readTotal > maxFileBytes || readTotal > remainingBudgetBytes)
                                {
                                    exceededLimit = true;
                                    break;
                                }
                                ms.Write(buffer, 0, bytesRead);
                            }
                            storageReadMs = phaseSw.Elapsed.TotalMilliseconds;

                            if (exceededLimit)
                            {
                                transmissionMode = "MetadataOnly";
                                extractionNote = $"تم إرسال البيانات الوصفية فقط لتجاوز حجم الملف '{originalFilename}' حد النقل الآمن.";
                                warnings.Add(extractionNote);
                            }
                            else
                            {
                                var rawBytes = ms.ToArray();
                                payloadBytes = rawBytes.LongLength;

                                phaseSw.Restart();
                                var computedSha = Convert.ToHexString(SHA256.HashData(rawBytes)).ToLowerInvariant();
                                var shaMatches = string.Equals(resolution.ExpectedSha256, computedSha, StringComparison.Ordinal);
                                string? sigError = null;
                                var sigValid = shaMatches && EvidenceVersionMetadataResolver.HasValidFileSignature(
                                    rawBytes,
                                    resolution.OriginalExtension,
                                    originalFilename,
                                    out sigError);
                                hashVerificationMs = phaseSw.Elapsed.TotalMilliseconds;

                                if (!shaMatches)
                                {
                                    transmissionMode = "Skipped";
                                    extractionNote = $"تم استبعاد محتوى الملف '{originalFilename}' بسبب عدم تطابق بصمة SHA-256 بين السجل والتخزين.";
                                    warnings.Add(extractionNote);
                                }
                                else if (!sigValid)
                                {
                                    transmissionMode = "MetadataOnly";
                                    extractionNote = sigError;
                                    if (!string.IsNullOrWhiteSpace(extractionNote))
                                    {
                                        warnings.Add(extractionNote);
                                    }
                                }
                                else
                                {
                                    remainingBudgetBytes -= rawBytes.Length;
                                    phaseSw.Restart();
                                    contentBase64 = Convert.ToBase64String(rawBytes);
                                    base64EncodingMs = phaseSw.Elapsed.TotalMilliseconds;
                                    transmissionMode = resolution.RecommendedTransmissionMode;
                                }
                            }
                        }
                        else
                        {
                            extractionNote = "File stream not present in configured storage; sent metadata provenance only.";
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        extractionNote = $"تعذر قراءة تدفق الملف '{originalFilename}': {ex.Message}";
                        warnings.Add(extractionNote);
                    }
                }
                else
                {
                    extractionNote = "File stream not present in configured storage; sent metadata provenance only.";
                }

                _logger.LogInformation(
                    "[AI Payload] Version={VersionId} DocCode={DocumentCode} OriginalFileName={OriginalFileName} Ext={Extension} Mime={MimeType} Mode={TransmissionMode} Bytes={FileSizeBytes} MetaMs={MetadataResolutionMs:F3} ReadMs={StorageReadMs:F3} HashMs={HashVerificationMs:F3} Base64Ms={Base64EncodingMs:F3} TotalMs={TotalMs:F3}",
                    ver.Id,
                    doc.DocumentCode,
                    originalFilename,
                    resolution.OriginalExtension,
                    effectiveMime,
                    transmissionMode,
                    payloadBytes,
                    metadataResolutionMs,
                    storageReadMs,
                    hashVerificationMs,
                    base64EncodingMs,
                    totalSw.Elapsed.TotalMilliseconds);

                metadata.TransmissionMode = transmissionMode;
                var safeSha = resolution.HasValidSha256 ? resolution.ExpectedSha256 : string.Empty;

                records.Add(new AiAnalysisRunEvidenceVersion
                {
                    Id = Guid.NewGuid(),
                    EvidenceVersionId = ver.Id,
                    EvidenceDocumentId = doc.Id,
                    VersionNumber = ver.VersionNumber,
                    DocumentCode = doc.DocumentCode,
                    OriginalFileName = originalFilename,
                    Sha256Hash = safeSha,
                    TransmissionMode = transmissionMode,
                    ExtractionNote = extractionNote
                });

                evidences.Add(new FastApiEvidencePayload
                {
                    DocumentId = ver.Id.ToString("D"),
                    EvidenceDocumentId = doc.Id.ToString("D"),
                    EvidenceVersionId = ver.Id.ToString("D"),
                    VersionNumber = ver.VersionNumber,
                    DocumentCode = doc.DocumentCode,
                    OriginalFilename = originalFilename,
                    MimeType = effectiveMime,
                    Sha256Hash = safeSha,
                    PageNumber = 1,
                    ParagraphIndex = evidences.Count + 1,
                    Text = string.Empty,
                    ContentBase64 = contentBase64,
                    SourceExtractionNote = extractionNote,
                    Metadata = metadata,
                    DocumentRole = "AUDIT_EVIDENCE"
                });
            }

            return (evidences, records, warnings);
        }

        private async Task PersistFailedRunAsync(
            AiAnalysisRun failedRun,
            List<AiAnalysisRunEvidenceVersion> evRecords,
            SemaphoreSlim auditLock,
            CancellationToken cancellationToken)
        {
            await auditLock.WaitAsync(cancellationToken);
            try
            {
                failedRun.RunNumber = await GetNextRunNumberUnsafeAsync(failedRun.AuditId, cancellationToken);
                _db.AiAnalysisRuns.Add(failedRun);
                foreach (var r in evRecords)
                {
                    r.RunId = failedRun.Id;
                    r.CreatedAtUtc = failedRun.RequestedAtUtc;
                }
                _db.AiAnalysisRunEvidenceVersions.AddRange(evRecords);
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to persist failed AI run record {RunId} for audit {AuditId}.", failedRun.Id, failedRun.AuditId);
            }
            finally
            {
                auditLock.Release();
            }
        }

        private async Task<int> GetNextRunNumberLockedAsync(Guid auditId, SemaphoreSlim auditLock, CancellationToken cancellationToken)
        {
            await auditLock.WaitAsync(cancellationToken);
            try
            {
                return await GetNextRunNumberUnsafeAsync(auditId, cancellationToken);
            }
            finally
            {
                auditLock.Release();
            }
        }

        private async Task<int> GetNextRunNumberUnsafeAsync(Guid auditId, CancellationToken cancellationToken)
        {
            var latestNum = await _db.AiAnalysisRuns
                .AsNoTracking()
                .Where(r => r.AuditId == auditId)
                .OrderByDescending(r => r.RunNumber)
                .Select(r => r.RunNumber)
                .FirstOrDefaultAsync(cancellationToken);
            return latestNum + 1;
        }

        private static (bool UsedLlmInference, bool DegradedMode, string ExecutionStatus) EvaluateTruthfulExecution(FastApiAnalyzeAuditResponse response)
        {
            var traces = response.Traces ?? new List<FastApiTraceSummary>();
            var hasAgentErrors = response.AgentErrorsCount > 0 ||
                (response.AgentErrors?.Count ?? 0) > 0 ||
                traces.Any(t => string.Equals(t.Status, "ERROR", StringComparison.OrdinalIgnoreCase) ||
                                (t.ModelName?.Contains("AGENT_ERROR", StringComparison.OrdinalIgnoreCase) ?? false));

            static bool IsLlmRole(string role) =>
                string.Equals(role, "EVIDENCE_ANALYSIS", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(role, "COMPLIANCE_GAP", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(role, "VERIFICATION_CRITIC", StringComparison.OrdinalIgnoreCase);

            static bool IsNonLlmModel(string? model) =>
                string.IsNullOrWhiteSpace(model) ||
                model.Contains("RULE_GUARD", StringComparison.OrdinalIgnoreCase) ||
                model.Contains("DETERMINISTIC", StringComparison.OrdinalIgnoreCase) ||
                model.Contains("AGENT_ERROR", StringComparison.OrdinalIgnoreCase);

            var anyRealLlmTraceSucceeded = traces.Any(t =>
                IsLlmRole(t.AgentRole) &&
                string.Equals(t.Status, "SUCCESS", StringComparison.OrdinalIgnoreCase) &&
                !IsNonLlmModel(t.ModelName));

            var anyLlmRoleDegraded = traces.Any(t =>
                IsLlmRole(t.AgentRole) &&
                (string.Equals(t.Status, "DEGRADED_NO_LLM", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(t.Status, "ERROR", StringComparison.OrdinalIgnoreCase) ||
                 (string.Equals(t.AgentRole, "COMPLIANCE_GAP", StringComparison.OrdinalIgnoreCase) &&
                  !string.Equals(t.Status, "SKIPPED", StringComparison.OrdinalIgnoreCase) &&
                  IsNonLlmModel(t.ModelName))));

            // If Python returned empty traces (e.g. a simplified mock), inspect UsedModelNames honestly
            var usedRealModelInList = (response.UsedModelNames ?? new List<string>()).Any(m => !IsNonLlmModel(m));

            var truthfulUsedLlm = (response.UsedLlmInference ?? usedRealModelInList) &&
                (traces.Count == 0 ? usedRealModelInList : (anyRealLlmTraceSucceeded && !anyLlmRoleDegraded));

            if (hasAgentErrors)
            {
                return (truthfulUsedLlm, true, "AGENT_ERROR");
            }

            if (truthfulUsedLlm && !response.DegradedMode && !string.Equals(response.ExecutionStatus, "DEGRADED_NO_LLM", StringComparison.OrdinalIgnoreCase))
            {
                return (true, false, "COMPLETED_WITH_LLM");
            }

            return (false, true, "DEGRADED_NO_LLM");
        }

        private async Task<AiAuditDraftBundleDto> ReadBundleInternalAsync(Guid auditId, Guid? requestedRunId)
        {
            var runQuery = _db.AiAnalysisRuns
                .AsNoTracking()
                .Where(r => r.AuditId == auditId);

            if (requestedRunId.HasValue)
            {
                runQuery = runQuery.Where(r => r.Id == requestedRunId.Value);
            }

            var run = await runQuery
                .OrderByDescending(r => r.RunNumber)
                .FirstOrDefaultAsync();

            if (run == null)
            {
                if (requestedRunId.HasValue)
                {
                    throw new KeyNotFoundException($"تشغيل التحليل الذكي '{requestedRunId}' غير موجود لهذا التدقيق.");
                }

                // Backward-compatible read-only fallback for legacy file-seeded unit tests
                return await ReadLegacyFileBundleAsync(auditId);
            }

            var evVersions = await _db.AiAnalysisRunEvidenceVersions
                .AsNoTracking()
                .Where(e => e.RunId == run.Id)
                .OrderBy(e => e.DocumentCode)
                .ThenBy(e => e.VersionNumber)
                .ToListAsync();

            var drafts = await _db.AiFindingDrafts
                .Include(d => d.QmDecidedByUser)
                .AsNoTracking()
                .Where(d => d.RunId == run.Id)
                .OrderBy(d => d.ClauseNumber)
                .ThenBy(d => d.ItemCode)
                .ToListAsync();

            var traces = await _db.AiAgentTraces
                .AsNoTracking()
                .Where(t => t.RunId == run.Id)
                .OrderBy(t => t.SequenceNumber)
                .ToListAsync();

            var decisions = await _db.AiDraftReviewDecisions
                .Include(d => d.DecidedByUser)
                .AsNoTracking()
                .Where(d => d.RunId == run.Id)
                .OrderBy(d => d.SequenceNumber)
                .ToListAsync();

            return MapRunEntityToBundleDto(run, evVersions, drafts, traces, decisions);
        }

        private static AiAuditDraftBundleDto MapRunEntityToBundleDto(
            AiAnalysisRun run,
            List<AiAnalysisRunEvidenceVersion> evVersions,
            List<AiFindingDraft> drafts,
            List<AiAgentTrace> traces,
            List<AiDraftReviewDecision> decisions)
        {
            var decisionsByDraft = decisions
                .GroupBy(d => d.DraftId)
                .ToDictionary(g => g.Key, g => g.OrderBy(x => x.SequenceNumber).ToList());

            return new AiAuditDraftBundleDto
            {
                AuditId = run.AuditId,
                RunId = run.Id,
                RunNumber = run.RunNumber,
                LastRunSessionId = run.SessionId,
                CorrelationId = run.CorrelationId,
                LastRunAtUtc = run.CompletedAtUtc ?? run.RequestedAtUtc,
                ExecutionStatus = run.ExecutionStatus,
                DegradedMode = run.DegradedMode,
                UsedLlmInference = run.UsedLlmInference,
                ConfiguredModel = run.ConfiguredModel,
                UsedModelNames = DeserializeList(run.UsedModelNamesJson),
                SummaryByCategory = DeserializeDict(run.SummaryByCategoryJson),
                EvaluatedEvidenceCount = evVersions.Count,
                AdvisoryOnly = run.AdvisoryOnly,
                AdvisoryNotice = run.AdvisoryNotice,
                ScopeSnapshotSha256 = run.ScopeSnapshotSha256,
                AgentErrorsCount = run.AgentErrorsCount,
                AgentErrors = DeserializeList(run.AgentErrorsJson),
                ExtractionWarnings = DeserializeList(run.ExtractionWarningsJson),
                EpistemicSummary = string.IsNullOrWhiteSpace(run.EpistemicSummaryJson)
                    ? null
                    : JsonSerializer.Deserialize<AiEpistemicBreakdownDto>(run.EpistemicSummaryJson, JsonOptions),
                EvaluatedEvidenceVersions = evVersions.Select(e => new AiEvaluatedEvidenceVersionDto
                {
                    EvidenceVersionId = e.EvidenceVersionId,
                    EvidenceDocumentId = e.EvidenceDocumentId,
                    VersionNumber = e.VersionNumber,
                    DocumentCode = e.DocumentCode,
                    OriginalFileName = e.OriginalFileName,
                    Sha256Hash = e.Sha256Hash,
                    TransmissionMode = e.TransmissionMode,
                    ExtractionNote = e.ExtractionNote
                }).ToList(),
                AgentTraces = traces.Select(t => new AiAgentTraceDto
                {
                    Id = t.Id,
                    SequenceNumber = t.SequenceNumber,
                    TraceId = t.TraceId,
                    CriterionId = t.CriterionId,
                    AgentRole = t.AgentRole,
                    AgentStatus = t.AgentStatus,
                    ModelName = t.ModelName,
                    ExecutionTimeMs = t.ExecutionTimeMs,
                    InputSummary = t.InputSummary,
                    OutputSummary = t.OutputSummary,
                    CriticVerdict = t.CriticVerdict,
                    CriticNotes = t.CriticNotes,
                    CreatedAtUtc = t.CreatedAtUtc
                }).ToList(),
                ErrorCode = run.ErrorCode,
                ErrorMessage = run.ErrorMessage,
                Drafts = drafts.Select(d =>
                {
                    decisionsByDraft.TryGetValue(d.Id, out var dHistory);
                    return MapDraftEntityToDto(d, d.QmDecidedByUser?.FullNameAr, dHistory ?? new List<AiDraftReviewDecision>());
                }).ToList()
            };
        }

        private static AiFindingDraftDto MapDraftEntityToDto(
            AiFindingDraft d,
            string? reviewerNameAr,
            List<AiDraftReviewDecision> history)
        {
            FastApiAbsenceProvenance? absenceObj = null;
            if (!string.IsNullOrWhiteSpace(d.AbsenceProvenanceJson))
            {
                try
                {
                    absenceObj = JsonSerializer.Deserialize<FastApiAbsenceProvenance>(d.AbsenceProvenanceJson, JsonOptions);
                }
                catch
                {
                    // preserve resilience
                }
            }

            return new AiFindingDraftDto
            {
                DraftId = d.Id.ToString("D"),
                RunId = d.RunId,
                AuditId = d.AuditId,
                SessionId = d.Run?.SessionId ?? string.Empty,
                CriterionId = d.CriterionCode,
                IsoRequirementId = d.IsoRequirementId,
                ItemCode = d.ItemCode,
                ClauseReference = d.ClauseNumber,
                CriteriaText = d.CriteriaText,
                AiConclusionCategory = d.AiConclusionCategory,
                SummaryAr = d.AiSummaryAr,
                RationaleAr = string.IsNullOrWhiteSpace(d.AiRationaleAr) ? null : d.AiRationaleAr,
                CandidateSimilarityScore = d.CandidateSimilarityScore,
                AdequacyStatus = d.AdequacyStatus,
                CriticVerdict = d.CriticVerdict,
                CriticNotes = d.CriticNotes,
                MatchedLocators = string.IsNullOrWhiteSpace(d.CitedLocatorsJson)
                    ? new List<AiMatchedLocatorDto>()
                    : (JsonSerializer.Deserialize<List<AiMatchedLocatorDto>>(d.CitedLocatorsJson, JsonOptions) ?? new List<AiMatchedLocatorDto>()),
                AbsenceRationale = absenceObj?.ExplanatoryRationale,
                EpistemicBreakdown = string.IsNullOrWhiteSpace(d.EpistemicBreakdownJson)
                    ? null
                    : JsonSerializer.Deserialize<AiEpistemicBreakdownDto>(d.EpistemicBreakdownJson, JsonOptions),
                ModelNames = DeserializeList(d.UsedModelNamesJson),
                DegradedMode = d.Run?.DegradedMode ?? true,
                AdvisoryOnly = d.AdvisoryOnly,
                GeneratedAtUtc = d.CreatedAtUtc,
                ReviewState = d.ReviewState,
                QmDecisionStatus = MapReviewStateToLegacyStatus(d.ReviewState),
                QmFinalCategory = d.QmFinalCategory,
                QmEditedSummaryAr = d.QmEditedSummaryAr,
                QmOverrideReason = d.QmDecisionReason,
                QmReviewedByUserId = d.QmDecidedByUserId,
                QmReviewedByNameAr = reviewerNameAr ?? d.QmDecidedByUser?.FullNameAr,
                QmReviewedAtUtc = d.QmDecidedAtUtc,
                PromotedFindingId = d.PromotedFindingId,
                PromotedAtUtc = d.PromotedAtUtc,
                DecisionHistory = history.Select(MapDecisionDto).ToList()
            };
        }

        private static string MapReviewStateToLegacyStatus(string reviewState) => reviewState switch
        {
            "AcceptedByQualityManager" => "Accepted",
            "EditedAndAcceptedByQualityManager" => "EditedAndAccepted",
            "OverriddenByQualityManager" => "Overridden",
            "RejectedByQualityManager" => "Rejected",
            _ => "PendingReview"
        };

        private static AiDraftReviewDecisionDto MapDecisionDto(AiDraftReviewDecision rd) => new()
        {
            DecisionId = rd.Id,
            SequenceNumber = rd.SequenceNumber,
            DecisionAction = rd.DecisionAction,
            PreviousReviewState = rd.PreviousReviewState,
            NewReviewState = rd.NewReviewState,
            AiOriginalCategory = rd.AiOriginalCategory,
            QmSelectedCategory = rd.QmSelectedCategory,
            EditedSummaryAr = rd.EditedSummaryAr,
            DecisionReason = rd.DecisionReason,
            PromotedFindingId = rd.PromotedFindingId,
            CorrelationId = rd.CorrelationId,
            DecidedByUserId = rd.DecidedByUserId,
            DecidedByNameAr = rd.DecidedByUser?.FullNameAr ?? "مدير الجودة",
            DecidedAtUtc = rd.DecidedAtUtc
        };

        private static AiEpistemicBreakdownDto MapEpistemicDto(FastApiEpistemicBreakdown b) => new()
        {
            VerifiedFacts = b.VerifiedFacts ?? new List<string>(),
            UnsupportedClaims = b.UnsupportedClaims ?? new List<string>(),
            Uncertainties = b.Uncertainties ?? new List<string>(),
            AgentErrors = b.AgentErrors ?? new List<string>()
        };

        private static List<string> DeserializeList(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new List<string>();
            }
            try
            {
                return JsonSerializer.Deserialize<List<string>>(json, JsonOptions) ?? new List<string>();
            }
            catch
            {
                return new List<string>();
            }
        }

        private static Dictionary<string, int> DeserializeDict(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new Dictionary<string, int>();
            }
            try
            {
                return JsonSerializer.Deserialize<Dictionary<string, int>>(json, JsonOptions) ?? new Dictionary<string, int>();
            }
            catch
            {
                return new Dictionary<string, int>();
            }
        }

        private string GetLegacyBundlePath(Guid auditId) => Path.Combine(_advisoryFolder, $"{auditId:D}.json");

        private async Task<AiAuditDraftBundleDto> ReadLegacyFileBundleAsync(Guid auditId)
        {
            var path = GetLegacyBundlePath(auditId);
            if (!File.Exists(path))
            {
                return new AiAuditDraftBundleDto { AuditId = auditId };
            }

            var json = await File.ReadAllTextAsync(path);
            if (string.IsNullOrWhiteSpace(json))
            {
                return new AiAuditDraftBundleDto { AuditId = auditId };
            }

            return JsonSerializer.Deserialize<AiAuditDraftBundleDto>(json, JsonOptions) ?? new AiAuditDraftBundleDto { AuditId = auditId };
        }

        private async Task WriteLegacyBundleAtomicAsync(Guid auditId, AiAuditDraftBundleDto bundle)
        {
            var targetPath = GetLegacyBundlePath(auditId);
            var tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
            var json = JsonSerializer.Serialize(bundle, JsonOptions);
            await File.WriteAllTextAsync(tempPath, json);
            File.Move(tempPath, targetPath, overwrite: true);
        }
    }
}
