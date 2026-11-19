using System;

namespace ZU.IsoSystem.Api.Common
{
    public static class EvidenceErrorCodes
    {
        public const string FileEmpty = "EVIDENCE_FILE_EMPTY";
        public const string FileSizeExceeded = "EVIDENCE_FILE_SIZE_EXCEEDED";
        public const string AuditCumulativeSizeExceeded = "EVIDENCE_AUDIT_CUMULATIVE_SIZE_EXCEEDED";
        public const string ExtensionNotAllowed = "EVIDENCE_EXTENSION_NOT_ALLOWED";
        public const string DoubleExtensionNotAllowed = "EVIDENCE_DOUBLE_EXTENSION_NOT_ALLOWED";
        public const string InvalidFileSignature = "EVIDENCE_INVALID_FILE_SIGNATURE";
        public const string MacroEnabledNotAllowed = "EVIDENCE_MACRO_ENABLED_NOT_ALLOWED";
        public const string EmbeddedExecutableNotAllowed = "EVIDENCE_EMBEDDED_EXECUTABLE_NOT_ALLOWED";
        public const string SuspiciousExternalRelationship = "EVIDENCE_SUSPICIOUS_EXTERNAL_RELATIONSHIP";
        public const string MaliciousActiveContent = "EVIDENCE_MALICIOUS_ACTIVE_CONTENT";
        public const string ExcessiveCompressionRatio = "EVIDENCE_EXCESSIVE_COMPRESSION_RATIO";
        public const string DecompressionSizeExceeded = "EVIDENCE_DECOMPRESSION_SIZE_EXCEEDED";
        public const string ZipPathTraversal = "EVIDENCE_ZIP_PATH_TRAVERSAL";
        public const string ArchiveEntriesExceeded = "EVIDENCE_ARCHIVE_ENTRIES_EXCEEDED";

        public const string AuditNotFound = "EVIDENCE_AUDIT_NOT_FOUND";
        public const string DocumentNotFound = "EVIDENCE_DOCUMENT_NOT_FOUND";
        public const string VersionNotFound = "EVIDENCE_VERSION_NOT_FOUND";
        public const string MappingNotFound = "EVIDENCE_MAPPING_NOT_FOUND";
        public const string IsoRequirementNotFound = "EVIDENCE_ISO_REQUIREMENT_NOT_FOUND";

        public const string AuditNotInEvidenceCollection = "EVIDENCE_AUDIT_NOT_IN_EVIDENCE_COLLECTION";
        public const string DocumentUnitMismatch = "EVIDENCE_DOCUMENT_UNIT_MISMATCH";
        public const string DuplicateDocumentCode = "EVIDENCE_DUPLICATE_DOCUMENT_CODE";
        public const string DuplicateVersionContent = "EVIDENCE_DUPLICATE_VERSION_CONTENT";
        public const string DuplicateRequirementMapping = "EVIDENCE_DUPLICATE_REQUIREMENT_MAPPING";

        public const string ForbiddenUnitAccess = "EVIDENCE_FORBIDDEN_UNIT_ACCESS";
        public const string ForbiddenAuditAccess = "EVIDENCE_FORBIDDEN_AUDIT_ACCESS";
        public const string ForbiddenRole = "EVIDENCE_FORBIDDEN_ROLE";
        public const string ScopeViolation = "EVIDENCE_SCOPE_VIOLATION";
        public const string AuditNotInEvaluationState = "EVIDENCE_AUDIT_NOT_IN_EVALUATION_STATE";
        public const string AuditClosedEvaluationForbidden = "EVIDENCE_AUDIT_CLOSED_EVALUATION_FORBIDDEN";
        public const string LeadAuditorEvaluationOnly = "EVIDENCE_LEAD_AUDITOR_EVALUATION_ONLY";
        public const string NotAssignedLeadAuditor = "EVIDENCE_NOT_ASSIGNED_LEAD_AUDITOR";
        public const string InvalidSufficiencyStatus = "EVIDENCE_INVALID_SUFFICIENCY_STATUS";

        public const string StorageWriteFailed = "EVIDENCE_STORAGE_WRITE_FAILED";
        public const string FileNotFound = "EVIDENCE_FILE_NOT_FOUND";

        // Stage D & E — Evidence Lifecycle & Supersession Error Codes
        public const string SelfSupersessionForbidden = "EVIDENCE_SELF_SUPERSESSION_FORBIDDEN";
        public const string SupersessionCycleDetected = "EVIDENCE_SUPERSESSION_CYCLE_DETECTED";
        public const string SupersessionCrossDocumentForbidden = "EVIDENCE_SUPERSESSION_CROSS_DOCUMENT_FORBIDDEN";
        public const string SupersessionCrossAuditForbidden = "EVIDENCE_SUPERSESSION_CROSS_AUDIT_FORBIDDEN";
        public const string SupersessionTargetNotActive = "EVIDENCE_SUPERSESSION_TARGET_NOT_ACTIVE";
        public const string VersionAlreadySupersededOrRevoked = "EVIDENCE_VERSION_ALREADY_SUPERSEDED_OR_REVOKED";
        public const string ImmutableVersionStateModification = "EVIDENCE_IMMUTABLE_VERSION_STATE_MODIFICATION";
        public const string InactiveOrUnscannedVersionMappingForbidden = "EVIDENCE_INACTIVE_OR_UNSCANNED_VERSION_MAPPING_FORBIDDEN";
        public const string InvalidSecurityScanStatus = "EVIDENCE_INVALID_SECURITY_SCAN_STATUS";
        public const string ScannerAuthorizationRequired = "EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED";
        public const string ScannerConnectionNotConfigured = "EVIDENCE_SCANNER_CONNECTION_NOT_CONFIGURED";
        public const string ScannerIdentityUntrusted = "EVIDENCE_SCANNER_IDENTITY_UNTRUSTED";
        public const string ScannerHashMismatch = "EVIDENCE_SCANNER_HASH_MISMATCH";
        public const string ScannerProvenanceInvalid = "EVIDENCE_SCANNER_PROVENANCE_INVALID";
    }

    public static class TechnicalValidationStatuses
    {
        public const string PendingValidation = "PendingValidation";
        public const string Validated = "Validated";
        public const string FailedValidation = "FailedValidation";
    }

    public static class FileSecurityScanStatuses
    {
        public const string PendingScan = "PendingScan";
        public const string Passed = "Passed";
        public const string Failed = "Failed";
        public const string Quarantined = "Quarantined";
    }

    public static class EvidenceLifecycleStatuses
    {
        public const string Active = "Active";
        public const string Superseded = "Superseded";
        public const string Revoked = "Revoked";
    }

    public static class MappingOperationalStatuses
    {
        public const string PendingScan = "PendingScan";
        public const string Active = "Active";
        public const string SupersededByRevision = "SupersededByRevision";
        public const string RevokedByRemediation = "RevokedByRemediation";
    }

    public class EvidenceException : Exception
    {
        public string ErrorCode { get; }
        public EvidenceException(string errorCode, string message) : base(message)
        {
            ErrorCode = errorCode;
        }
    }

    public class EvidenceNotFoundException : EvidenceException
    {
        public EvidenceNotFoundException(string errorCode, string message) : base(errorCode, message) { }
    }

    public class EvidenceValidationException : EvidenceException
    {
        public EvidenceValidationException(string errorCode, string message) : base(errorCode, message) { }
    }

    public class EvidenceAccessDeniedException : EvidenceException
    {
        public EvidenceAccessDeniedException(string errorCode, string message) : base(errorCode, message) { }
    }

    public class EvidenceConflictException : EvidenceException
    {
        public EvidenceConflictException(string errorCode, string message) : base(errorCode, message) { }
    }
}

