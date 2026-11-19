class ZUAuditError(Exception):
    """Base exception for ZU-AuditIntel."""
    pass


class IngestionError(ZUAuditError):
    """Raised when document ingestion or parsing encounters an error."""
    pass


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
