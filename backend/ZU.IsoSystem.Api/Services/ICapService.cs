using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ZU.IsoSystem.Api.Services
{
    public static class CapStates
    {
        public const string NotAssigned = "NotAssigned";
        public const string Assigned = "Assigned";
        public const string PlanSubmitted = "PlanSubmitted";
        public const string PlanRejected = "PlanRejected";
        public const string PlanApproved = "PlanApproved";
        public const string EvidenceSubmitted = "EvidenceSubmitted";
        public const string EvidenceRejected = "EvidenceRejected";
        public const string Closed = "Closed";
    }

    public static class CapEventTypes
    {
        public const string ActionAssigned = "ActionAssigned";
        public const string ActionPlanSubmitted = "ActionPlanSubmitted";
        public const string ActionPlanRejected = "ActionPlanRejected";
        public const string ActionPlanApproved = "ActionPlanApproved";
        public const string VerificationEvidenceSubmitted = "VerificationEvidenceSubmitted";
        public const string VerificationEvidenceRejected = "VerificationEvidenceRejected";
        public const string ActionVerifiedAndClosed = "ActionVerifiedAndClosed";
    }

    public static class CapErrorCodes
    {
        public const string FindingNotFound = "CAP_FINDING_NOT_FOUND";
        public const string AuditMismatch = "CAP_FINDING_AUDIT_MISMATCH";
        public const string UnauthorizedActor = "CAP_UNAUTHORIZED_ACTOR";
        public const string InvalidActorIdentity = "CAP_INVALID_ACTOR_IDENTITY";
        public const string InvalidIdempotencyKey = "CAP_INVALID_IDEMPOTENCY_KEY";
        public const string IdempotencyConflict = "CAP_IDEMPOTENCY_CONFLICT";
        public const string IllegalStateTransition = "CAP_ILLEGAL_STATE_TRANSITION";
        public const string UnknownEventType = "CAP_UNKNOWN_EVENT_TYPE";
        public const string InvalidPayload = "CAP_INVALID_PAYLOAD";
        public const string SequenceGapOrOutOfOrder = "CAP_SEQUENCE_GAP_OR_OUT_OF_ORDER";
        public const string CorruptedHistoricalEvent = "CAP_CORRUPTED_HISTORICAL_EVENT";
        public const string DirectBypassRejected = "CAP_DIRECT_BYPASS_REJECTED";
        public const string ScopeViolation = "CAP_ORGANIZATIONAL_SCOPE_VIOLATION";
        public const string AmbientTransactionAborted = "CAP_AMBIENT_TRANSACTION_ABORTED";
    }

    public class CapDomainException : Exception
    {
        public string ErrorCode { get; }
        public int HttpStatusCode { get; }

        public CapDomainException(string errorCode, string message, int httpStatusCode = 422, Exception? innerException = null)
            : base(message, innerException)
        {
            ErrorCode = errorCode;
            HttpStatusCode = httpStatusCode;
        }
    }

    public class SubmitCapEventRequest
    {
        public Guid FindingId { get; set; }
        public Guid AuditId { get; set; }
        public string EventType { get; set; } = string.Empty;
        public string IdempotencyKey { get; set; } = string.Empty;
        public Guid? AssignedToUserId { get; set; }
        public string? ActionPlanDetails { get; set; }
        public Guid? EvidenceVersionId { get; set; }
        public string? ReviewNotes { get; set; }
    }

    public class CapEventResultDto
    {
        public Guid EventId { get; set; }
        public Guid FindingId { get; set; }
        public Guid AuditId { get; set; }
        public int SequenceNumber { get; set; }
        public string EventType { get; set; } = string.Empty;
        public string PreviousState { get; set; } = string.Empty;
        public string CurrentState { get; set; } = string.Empty;
        public Guid ActorUserId { get; set; }
        public Guid? AssignedToUserId { get; set; }
        public DateTime OccurredAtUtc { get; set; }
        public bool IsIdempotentReplay { get; set; }
    }

    public class CapProjectionDto
    {
        public Guid FindingId { get; set; }
        public Guid AuditId { get; set; }
        public string CurrentActionState { get; set; } = CapStates.NotAssigned;
        public Guid? AssignedToUserId { get; set; }
        public int LatestSequenceNumber { get; set; }
        public Guid? LastEventId { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    public class CapEventItemDto
    {
        public Guid EventId { get; set; }
        public Guid FindingId { get; set; }
        public Guid AuditId { get; set; }
        public int SequenceNumber { get; set; }
        public string EventType { get; set; } = string.Empty;
        public Guid ActorUserId { get; set; }
        public string ActorNameAr { get; set; } = string.Empty;
        public Guid? AssignedToUserId { get; set; }
        public string? AssignedToNameAr { get; set; }
        public DateTime OccurredAtUtc { get; set; }
        public string? ActionPlanDetails { get; set; }
        public Guid? EvidenceVersionId { get; set; }
        public string? ReviewNotes { get; set; }
        public string IdempotencyKey { get; set; } = string.Empty;
    }

    public interface ICapService
    {
        Task<CapEventResultDto> SubmitEventAsync(
            SubmitCapEventRequest request,
            Guid authenticatedActorUserId,
            IReadOnlyCollection<string> actorRoles,
            CancellationToken cancellationToken = default);

        Task<CapProjectionDto> RebuildProjectionAsync(
            Guid findingId,
            Guid auditId,
            Guid authenticatedActorUserId,
            IReadOnlyCollection<string> actorRoles,
            CancellationToken cancellationToken = default);

        Task<CapProjectionDto?> GetProjectionAsync(
            Guid findingId,
            Guid auditId,
            CancellationToken cancellationToken = default);

        Task<List<CapEventItemDto>> GetEventsAsync(
            Guid findingId,
            Guid auditId,
            CancellationToken cancellationToken = default);
    }
}

