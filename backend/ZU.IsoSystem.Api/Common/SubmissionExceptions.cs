using System;

namespace ZU.IsoSystem.Api.Common
{
    public static class SubmissionRequestStatuses
    {
        public const string Requested = "Requested";
        public const string DraftInProgress = "DraftInProgress";
        public const string Submitted = "Submitted";
        public const string UnderReview = "UnderReview";
        public const string ReturnedForCorrection = "ReturnedForCorrection";
        public const string Resubmitted = "Resubmitted";
        public const string AcceptedForAuditReview = "AcceptedForAuditReview";
    }

    public static class SubmissionRevisionStatuses
    {
        public const string Draft = "Draft";
        public const string Submitted = "Submitted";
        public const string UnderReview = "UnderReview";
        public const string ReturnedForCorrection = "ReturnedForCorrection";
        public const string AcceptedForAuditReview = "AcceptedForAuditReview";
    }

    public static class SubmissionEventTypes
    {
        public const string RequestCreated = "RequestCreated";
        public const string DraftSaved = "DraftSaved";
        public const string AttachmentUploaded = "AttachmentUploaded";
        public const string AttachmentRemoved = "AttachmentRemoved";
        public const string AttachmentScanned = "AttachmentScanned";
        public const string Submitted = "Submitted";
        public const string ReviewStarted = "ReviewStarted";
        public const string ReturnedForCorrection = "ReturnedForCorrection";
        public const string Resubmitted = "Resubmitted";
        public const string AcceptedForAuditReview = "AcceptedForAuditReview";
        public const string AttachmentPromotedToEvidence = "AttachmentPromotedToEvidence";
    }

    public static class SubmissionErrorCodes
    {
        public const string ForbiddenRole = "SUBMISSION_FORBIDDEN_ROLE";
        public const string ForbiddenUnitAccess = "SUBMISSION_FORBIDDEN_UNIT_ACCESS";
        public const string RequestNotFound = "SUBMISSION_REQUEST_NOT_FOUND";
        public const string RevisionNotFound = "SUBMISSION_REVISION_NOT_FOUND";
        public const string AttachmentNotFound = "SUBMISSION_ATTACHMENT_NOT_FOUND";
        public const string AuditNotFound = "SUBMISSION_AUDIT_NOT_FOUND";
        public const string UnitNotHealthCenter = "SUBMISSION_UNIT_NOT_HEALTH_CENTER";
        public const string AuditClosed = "SUBMISSION_AUDIT_CLOSED";
        public const string InvalidStateTransition = "SUBMISSION_INVALID_STATE_TRANSITION";
        public const string ValidationFailed = "SUBMISSION_VALIDATION_FAILED";
        public const string ReturnCommentRequired = "SUBMISSION_RETURN_COMMENT_REQUIRED";
        public const string EmptyPackage = "SUBMISSION_EMPTY_PACKAGE";
        public const string SubmittedRevisionImmutable = "SUBMISSION_REVISION_IMMUTABLE";
        public const string ConcurrencyConflict = "SUBMISSION_CONCURRENCY_CONFLICT";
        public const string IdempotencyConflict = "SUBMISSION_IDEMPOTENCY_CONFLICT";
        public const string AttachmentScanRequired = "SUBMISSION_ATTACHMENT_SCAN_REQUIRED";
        public const string AttachmentAlreadyPromoted = "SUBMISSION_ATTACHMENT_ALREADY_PROMOTED";
        public const string AttachmentNotPromotable = "SUBMISSION_ATTACHMENT_NOT_PROMOTABLE";
        public const string FileNotFound = "SUBMISSION_FILE_NOT_FOUND";
        public const string StorageWriteFailed = "SUBMISSION_STORAGE_WRITE_FAILED";
    }

    public class SubmissionException : Exception
    {
        public string ErrorCode { get; }
        public SubmissionException(string errorCode, string message) : base(message)
        {
            ErrorCode = errorCode;
        }
    }

    public class SubmissionNotFoundException : SubmissionException
    {
        public SubmissionNotFoundException(string errorCode, string message) : base(errorCode, message) { }
    }

    public class SubmissionForbiddenException : SubmissionException
    {
        public SubmissionForbiddenException(string errorCode, string message) : base(errorCode, message) { }
    }

    public class SubmissionValidationException : SubmissionException
    {
        public SubmissionValidationException(string errorCode, string message) : base(errorCode, message) { }
    }

    public class SubmissionConflictException : SubmissionException
    {
        public SubmissionConflictException(string errorCode, string message) : base(errorCode, message) { }
    }
}

