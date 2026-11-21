from typing import Optional


class ZUAuditError(Exception):
    """Base exception for ZU-AuditIntel."""
    pass


class IngestionError(ZUAuditError):
    """Raised when document ingestion or parsing encounters an error."""
    pass


class ExtractionLimitExceededError(IngestionError):
    """Raised when document extraction exceeds a configured complexity or resource bound."""

    def __init__(
        self,
        reason_code: str,
        message: str,
        *,
        limit_name: str,
        observed_value: int,
        max_allowed: int,
        document_id: Optional[str] = None,
        filename: Optional[str] = None,
    ) -> None:
        super().__init__(message)
        self.reason_code = reason_code
        self.limit_name = limit_name
        self.observed_value = observed_value
        self.max_allowed = max_allowed
        self.document_id = document_id
        self.filename = filename


class DocumentIdentityConflictError(IngestionError):
    """Raised when repeated evidence entries share a document_id with conflicting content or metadata."""

    def __init__(
        self,
        message: str,
        *,
        reason_code: str = "EXTRACTION_CONFLICT_DOCUMENT_IDENTITY",
        document_id: Optional[str] = None,
        filename: Optional[str] = None,
    ) -> None:
        super().__init__(message)
        self.reason_code = reason_code
        self.document_id = document_id
        self.filename = filename


class OfficeLockFileIgnoredError(IngestionError):
    """Raised/caught when an MS Office lock file (~$*) is detected and skipped."""
    pass


class ScannedDocumentError(IngestionError):
    """Raised when a document requires OCR that is not natively extractable."""
    pass


class RegistryError(ZUAuditError):
    """Raised when entity or checklist definition loading fails."""
    pass


class StorageError(ZUAuditError):
    """Raised when SQLite database access or integrity verification fails."""
    pass


class AuditTrailTamperError(StorageError):
    """Raised when the hash chain of the review audit trail is broken."""
    pass
