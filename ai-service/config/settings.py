import ipaddress
import os
from pathlib import Path
from typing import List, Optional
from urllib.parse import urlparse

from pydantic import BaseModel, Field


_DEFAULT_ROOT = Path(__file__).parent.parent.resolve()
_ALLOWED_LOG_LEVELS = {"DEBUG", "INFO", "WARNING", "ERROR", "CRITICAL"}


class ConfigurationError(ValueError):
    """Raised when startup configuration violates safety, air-gap, or validity constraints."""


def _parse_bool_env(name: str, default: bool) -> bool:
    raw = os.environ.get(name)
    if raw is None:
        return default
    norm = raw.strip().lower()
    if norm in ("true", "1", "yes", "on"):
        return True
    if norm in ("false", "0", "no", "off"):
        return False
    raise ConfigurationError(f"Invalid boolean environment variable {name}={raw!r}")


def _parse_int_env(name: str, default: int) -> int:
    raw = os.environ.get(name)
    if raw is None or not raw.strip():
        return default
    try:
        return int(raw.strip())
    except ValueError as exc:
        raise ConfigurationError(f"Invalid integer environment variable {name}={raw!r}") from exc


def _parse_float_env(name: str, default: float) -> float:
    raw = os.environ.get(name)
    if raw is None or not raw.strip():
        return default
    try:
        return float(raw.strip())
    except ValueError as exc:
        raise ConfigurationError(f"Invalid float environment variable {name}={raw!r}") from exc


def is_loopback_host(hostname: str) -> bool:
    """Returns True strictly for local loopback hosts (localhost, 127.0.0.1, ::1)."""
    if not hostname:
        return False
    cleaned = hostname.strip().strip("[]").lower()
    if cleaned in ("localhost", "localhost."):
        return True
    try:
        return ipaddress.ip_address(cleaned).is_loopback
    except ValueError:
        return False


class Settings(BaseModel):
    """Application settings with environment variable overrides and sensible local defaults."""

    # Base workspace directory
    WORKSPACE_DIR: Path = Field(
        default_factory=lambda: Path(os.environ.get("ZU_WORKSPACE_DIR", str(_DEFAULT_ROOT)))
    )

    # Reference assets directory inside workspace (optional at runtime)
    REFERENCE_DIR: Path = Field(
        default_factory=lambda: Path(os.environ.get(
            "ZU_REFERENCE_DIR",
            str(_DEFAULT_ROOT / "LAST DRAFTقوائم الفحص")
        ))
    )

    # Declarative definitions directory inside workspace
    DEFINITIONS_DIR: Path = Field(
        default_factory=lambda: Path(os.environ.get(
            "ZU_DEFINITIONS_DIR",
            str(_DEFAULT_ROOT / "data_definitions")
        ))
    )

    # Configurable external calibration directory (defaults to repo scratch calibration assets)
    CALIBRATION_DIR: Path = Field(
        default_factory=lambda: Path(os.environ.get(
            "ZU_CALIBRATION_DIR",
            str(_DEFAULT_ROOT / "data" / "scratch_calibration")
        ))
    )

    # Local SQLite database path
    DATABASE_PATH: Path = Field(
        default_factory=lambda: Path(os.environ.get(
            "ZU_DB_PATH",
            str(_DEFAULT_ROOT / "data" / "zu_audit.db")
        ))
    )

    # SQLite WAL mode
    SQLITE_WAL_MODE: bool = True

    # Similarity threshold for RapidFuzz candidate retrieval (0.0 to 1.0)
    CANDIDATE_SIMILARITY_THRESHOLD: float = Field(
        default_factory=lambda: _parse_float_env("ZU_SIMILARITY_THRESHOLD", 0.65)
    )

    # Cloud LLM / External API flag (STRICTLY DISABLED - AIR-GAPPED ONLY)
    ENABLE_CLOUD_API: bool = Field(
        default_factory=lambda: _parse_bool_env("ZU_ENABLE_CLOUD_API", False)
    )

    # Local HTTP Service Binding (loopback-only)
    API_HOST: str = Field(
        default_factory=lambda: os.environ.get("ZU_API_HOST", "127.0.0.1").strip()
    )
    API_PORT: int = Field(
        default_factory=lambda: _parse_int_env("ZU_API_PORT", 8001)
    )
    INTERNAL_SERVICE_TOKEN: str = Field(
        default_factory=lambda: os.environ.get("ZU_AI_SERVICE_TOKEN", "").strip()
    )
    LOG_LEVEL: str = Field(
        default_factory=lambda: os.environ.get("ZU_LOG_LEVEL", "INFO").strip().upper()
    )

    # AI request resource governance (Remediation 06 — Phase 3)
    MAX_EVIDENCE_PAYLOAD_BYTES: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_EVIDENCE_BYTES", 15 * 1024 * 1024)
    )
    MAX_CUMULATIVE_EVIDENCE_BYTES: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_CUMULATIVE_EVIDENCE_BYTES", 30 * 1024 * 1024)
    )
    MAX_REQUEST_BODY_BYTES: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_REQUEST_BODY_BYTES", 50 * 1024 * 1024)
    )
    MAX_ITEMS_PER_REQUEST: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_ITEMS_PER_REQUEST", 200)
    )
    MAX_EVIDENCES_PER_REQUEST: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_EVIDENCES_PER_REQUEST", 100)
    )
    MAX_CONCURRENT_ANALYSES: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_CONCURRENT_ANALYSES", 1)
    )
    MAX_WAITING_ANALYSES: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_WAITING_ANALYSES", 4)
    )
    ADMISSION_WAIT_TIMEOUT_SECONDS: float = Field(
        default_factory=lambda: _parse_float_env("ZU_ADMISSION_WAIT_SECONDS", 2.0)
    )
    RETRY_AFTER_SECONDS: int = Field(
        default_factory=lambda: _parse_int_env("ZU_RETRY_AFTER_SECONDS", 5)
    )
    SHUTDOWN_DRAIN_TIMEOUT_SECONDS: float = Field(
        default_factory=lambda: _parse_float_env("ZU_SHUTDOWN_DRAIN_SECONDS", 15.0)
    )
    DISCONNECT_POLL_INTERVAL_SECONDS: float = Field(
        default_factory=lambda: _parse_float_env("ZU_DISCONNECT_POLL_INTERVAL_SECONDS", 0.25)
    )
    ANALYSIS_REQUEST_TIMEOUT_SECONDS: float = Field(
        default_factory=lambda: _parse_float_env("ZU_ANALYSIS_TIMEOUT_SECONDS", 90.0)
    )

    # Bounded document extraction governance (Remediation 06 — R06-04)
    MAX_PDF_PAGES_PER_DOCUMENT: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_PDF_PAGES", 150)
    )
    MAX_PDF_BLOCKS_PER_DOCUMENT: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_PDF_BLOCKS", 10000)
    )
    MAX_PDF_STREAMS_INSPECTED: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_PDF_STREAMS", 2000)
    )
    MAX_PDF_STREAM_DECOMPRESSED_BYTES: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_PDF_STREAM_DECOMPRESSED_BYTES", 1048576)
    )
    MAX_PDF_TOTAL_DECOMPRESSED_BYTES: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_PDF_TOTAL_DECOMPRESSED_BYTES", 10485760)
    )
    MAX_DOCX_ZIP_ENTRIES: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_DOCX_ZIP_ENTRIES", 1000)
    )
    MAX_DOCX_UNCOMPRESSED_BYTES: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_DOCX_UNCOMPRESSED_BYTES", 52428800)
    )
    MAX_DOCX_PARAGRAPHS_PER_DOCUMENT: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_DOCX_PARAGRAPHS", 5000)
    )
    MAX_DOCX_TABLES_PER_DOCUMENT: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_DOCX_TABLES", 200)
    )
    MAX_DOCX_ROWS_PER_DOCUMENT: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_DOCX_ROWS", 5000)
    )
    MAX_DOCX_UNIQUE_CELLS_PER_DOCUMENT: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_DOCX_CELLS", 15000)
    )
    MAX_TEXT_LINES_PER_DOCUMENT: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_TEXT_LINES", 10000)
    )
    MAX_EXTRACTED_CHARS_PER_DOCUMENT: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_DOC_EXTRACTED_CHARS", 500000)
    )
    MAX_LOCATORS_PER_DOCUMENT: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_DOC_LOCATORS", 5000)
    )
    MAX_LOCATOR_CHARS: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_LOCATOR_CHARS", 16000)
    )
    MAX_REQUEST_EXTRACTED_CHARS: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_REQUEST_EXTRACTED_CHARS", 2000000)
    )
    MAX_REQUEST_LOCATORS: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_REQUEST_LOCATORS", 15000)
    )

    # Local LLM / Multi-Agent Configurations
    OLLAMA_HOST: str = Field(
        default_factory=lambda: os.environ.get("ZU_OLLAMA_HOST", "http://localhost:11434").strip()
    )
    LOCAL_MODEL_NAME: str = Field(
        default_factory=lambda: os.environ.get("ZU_LOCAL_MODEL", "qwen2.5:3b").strip()
    )
    FALLBACK_MODEL_NAME: str = Field(
        default_factory=lambda: os.environ.get("ZU_FALLBACK_MODEL", "qwen2.5:1.5b").strip()
    )
    LOCAL_LLM_TIMEOUT: int = Field(
        default_factory=lambda: _parse_int_env("ZU_LLM_TIMEOUT", 45)
    )
    MAX_CRITIC_RETRIES: int = Field(
        default_factory=lambda: _parse_int_env("ZU_MAX_CRITIC_RETRIES", 2)
    )
    MULTI_AGENT_ENABLED: bool = Field(
        default_factory=lambda: _parse_bool_env("ZU_MULTI_AGENT_ENABLED", True)
    )


def reload_settings_from_env() -> Settings:
    """Instantiates fresh Settings from current process environment variables."""
    return Settings()


def validate_startup_configuration(
    cfg: Optional[Settings] = None,
    *,
    check_definitions_dir: bool = True,
    require_service_token: bool = False,
) -> List[str]:
    """Validates startup settings fail-closed against air-gap and service invariants.

    Returns a list of non-fatal warning strings (e.g., optional reference directories
    absent at runtime). Raises ConfigurationError on any invalid or unsafe configuration.
    """
    target = cfg or settings
    warnings: List[str] = []

    if target.ENABLE_CLOUD_API is not False:
        raise ConfigurationError(
            "Air-gap violation: ENABLE_CLOUD_API must remain False. Cloud LLM APIs are forbidden."
        )

    if not target.LOCAL_MODEL_NAME or not target.LOCAL_MODEL_NAME.strip():
        raise ConfigurationError("LOCAL_MODEL_NAME (ZU_LOCAL_MODEL) must be non-empty.")

    if not is_loopback_host(target.API_HOST):
        raise ConfigurationError(
            f"Unsafe API_HOST={target.API_HOST!r}: service must bind strictly to a loopback interface "
            "(127.0.0.1, localhost, or ::1)."
        )

    if not (1 <= int(target.API_PORT) <= 65535):
        raise ConfigurationError(
            f"Invalid API_PORT={target.API_PORT!r}: must be an integer between 1 and 65535."
        )

    if require_service_token and not (target.INTERNAL_SERVICE_TOKEN or "").strip():
        raise ConfigurationError(
            "Missing ZU_AI_SERVICE_TOKEN: internal service-to-service authentication token must be configured."
        )

    parsed_ollama = urlparse(target.OLLAMA_HOST)
    if parsed_ollama.scheme not in ("http", "https") or not is_loopback_host(parsed_ollama.hostname or ""):
        raise ConfigurationError(
            f"Air-gap violation for OLLAMA_HOST={target.OLLAMA_HOST!r}: "
            "must be a valid http(s) URL targeting a local loopback host."
        )

    resource_limits = (
        ("MAX_EVIDENCE_PAYLOAD_BYTES", target.MAX_EVIDENCE_PAYLOAD_BYTES, 65536, 50 * 1024 * 1024),
        ("MAX_CUMULATIVE_EVIDENCE_BYTES", target.MAX_CUMULATIVE_EVIDENCE_BYTES, 65536, 100 * 1024 * 1024),
        ("MAX_REQUEST_BODY_BYTES", target.MAX_REQUEST_BODY_BYTES, 65536, 150 * 1024 * 1024),
        ("MAX_ITEMS_PER_REQUEST", target.MAX_ITEMS_PER_REQUEST, 1, 1000),
        ("MAX_EVIDENCES_PER_REQUEST", target.MAX_EVIDENCES_PER_REQUEST, 1, 500),
        ("MAX_CONCURRENT_ANALYSES", target.MAX_CONCURRENT_ANALYSES, 1, 16),
        ("MAX_WAITING_ANALYSES", target.MAX_WAITING_ANALYSES, 0, 64),
        ("RETRY_AFTER_SECONDS", target.RETRY_AFTER_SECONDS, 1, 120),
        ("MAX_PDF_PAGES_PER_DOCUMENT", target.MAX_PDF_PAGES_PER_DOCUMENT, 1, 2000),
        ("MAX_PDF_BLOCKS_PER_DOCUMENT", target.MAX_PDF_BLOCKS_PER_DOCUMENT, 10, 100000),
        ("MAX_PDF_STREAMS_INSPECTED", target.MAX_PDF_STREAMS_INSPECTED, 10, 50000),
        ("MAX_PDF_STREAM_DECOMPRESSED_BYTES", target.MAX_PDF_STREAM_DECOMPRESSED_BYTES, 4096, 16777216),
        ("MAX_PDF_TOTAL_DECOMPRESSED_BYTES", target.MAX_PDF_TOTAL_DECOMPRESSED_BYTES, 4096, 67108864),
        ("MAX_DOCX_ZIP_ENTRIES", target.MAX_DOCX_ZIP_ENTRIES, 10, 10000),
        ("MAX_DOCX_UNCOMPRESSED_BYTES", target.MAX_DOCX_UNCOMPRESSED_BYTES, 65536, 268435456),
        ("MAX_DOCX_PARAGRAPHS_PER_DOCUMENT", target.MAX_DOCX_PARAGRAPHS_PER_DOCUMENT, 10, 50000),
        ("MAX_DOCX_TABLES_PER_DOCUMENT", target.MAX_DOCX_TABLES_PER_DOCUMENT, 1, 5000),
        ("MAX_DOCX_ROWS_PER_DOCUMENT", target.MAX_DOCX_ROWS_PER_DOCUMENT, 10, 100000),
        ("MAX_DOCX_UNIQUE_CELLS_PER_DOCUMENT", target.MAX_DOCX_UNIQUE_CELLS_PER_DOCUMENT, 10, 200000),
        ("MAX_TEXT_LINES_PER_DOCUMENT", target.MAX_TEXT_LINES_PER_DOCUMENT, 10, 200000),
        ("MAX_EXTRACTED_CHARS_PER_DOCUMENT", target.MAX_EXTRACTED_CHARS_PER_DOCUMENT, 1000, 5000000),
        ("MAX_LOCATORS_PER_DOCUMENT", target.MAX_LOCATORS_PER_DOCUMENT, 10, 50000),
        ("MAX_LOCATOR_CHARS", target.MAX_LOCATOR_CHARS, 256, 100000),
        ("MAX_REQUEST_EXTRACTED_CHARS", target.MAX_REQUEST_EXTRACTED_CHARS, 1000, 20000000),
        ("MAX_REQUEST_LOCATORS", target.MAX_REQUEST_LOCATORS, 10, 100000),
    )
    for name, value, minimum, maximum in resource_limits:
        if not (minimum <= int(value) <= maximum):
            raise ConfigurationError(
                f"Invalid {name}={value!r}: must be between {minimum} and {maximum}."
            )

    if target.MAX_PDF_STREAM_DECOMPRESSED_BYTES > target.MAX_PDF_TOTAL_DECOMPRESSED_BYTES:
        raise ConfigurationError(
            "MAX_PDF_STREAM_DECOMPRESSED_BYTES cannot exceed MAX_PDF_TOTAL_DECOMPRESSED_BYTES."
        )
    if target.MAX_LOCATOR_CHARS > target.MAX_EXTRACTED_CHARS_PER_DOCUMENT:
        raise ConfigurationError(
            "MAX_LOCATOR_CHARS cannot exceed MAX_EXTRACTED_CHARS_PER_DOCUMENT."
        )
    if target.MAX_EXTRACTED_CHARS_PER_DOCUMENT > target.MAX_REQUEST_EXTRACTED_CHARS:
        raise ConfigurationError(
            "MAX_EXTRACTED_CHARS_PER_DOCUMENT cannot exceed MAX_REQUEST_EXTRACTED_CHARS."
        )
    if target.MAX_LOCATORS_PER_DOCUMENT > target.MAX_REQUEST_LOCATORS:
        raise ConfigurationError(
            "MAX_LOCATORS_PER_DOCUMENT cannot exceed MAX_REQUEST_LOCATORS."
        )

    if not (0.0 <= float(target.ADMISSION_WAIT_TIMEOUT_SECONDS) <= 60.0):
        raise ConfigurationError(
            f"Invalid ADMISSION_WAIT_TIMEOUT_SECONDS={target.ADMISSION_WAIT_TIMEOUT_SECONDS!r}: "
            "must be between 0.0 and 60.0 seconds."
        )

    if not (1.0 <= float(target.SHUTDOWN_DRAIN_TIMEOUT_SECONDS) <= 120.0):
        raise ConfigurationError(
            f"Invalid SHUTDOWN_DRAIN_TIMEOUT_SECONDS={target.SHUTDOWN_DRAIN_TIMEOUT_SECONDS!r}: "
            "must be between 1.0 and 120.0 seconds."
        )

    if not (0.05 <= float(target.DISCONNECT_POLL_INTERVAL_SECONDS) <= 5.0):
        raise ConfigurationError(
            f"Invalid DISCONNECT_POLL_INTERVAL_SECONDS={target.DISCONNECT_POLL_INTERVAL_SECONDS!r}: "
            "must be between 0.05 and 5.0 seconds."
        )

    if not (5.0 <= float(target.ANALYSIS_REQUEST_TIMEOUT_SECONDS) <= 600.0):
        raise ConfigurationError(
            f"Invalid ANALYSIS_REQUEST_TIMEOUT_SECONDS={target.ANALYSIS_REQUEST_TIMEOUT_SECONDS!r}: "
            "must be between 5.0 and 600.0 seconds."
        )

    if target.MAX_EVIDENCE_PAYLOAD_BYTES > target.MAX_CUMULATIVE_EVIDENCE_BYTES:
        raise ConfigurationError(
            "MAX_EVIDENCE_PAYLOAD_BYTES cannot exceed MAX_CUMULATIVE_EVIDENCE_BYTES."
        )

    minimum_encoded_body = 4 * ((target.MAX_CUMULATIVE_EVIDENCE_BYTES + 2) // 3)
    if target.MAX_REQUEST_BODY_BYTES < minimum_encoded_body:
        raise ConfigurationError(
            "MAX_REQUEST_BODY_BYTES is too small to carry the configured maximum "
            "cumulative evidence payload after Base64 encoding."
        )

    if target.LOCAL_LLM_TIMEOUT <= 0:
        raise ConfigurationError(
            f"Invalid LOCAL_LLM_TIMEOUT={target.LOCAL_LLM_TIMEOUT}: must be > 0 seconds."
        )

    if target.MAX_CRITIC_RETRIES < 0:
        raise ConfigurationError(
            f"Invalid MAX_CRITIC_RETRIES={target.MAX_CRITIC_RETRIES}: must be >= 0."
        )

    if not (0.0 <= target.CANDIDATE_SIMILARITY_THRESHOLD <= 1.0):
        raise ConfigurationError(
            f"Invalid CANDIDATE_SIMILARITY_THRESHOLD={target.CANDIDATE_SIMILARITY_THRESHOLD}: "
            "must be between 0.0 and 1.0."
        )

    if target.LOG_LEVEL.upper() not in _ALLOWED_LOG_LEVELS:
        raise ConfigurationError(
            f"Invalid LOG_LEVEL={target.LOG_LEVEL!r}: expected one of {sorted(_ALLOWED_LOG_LEVELS)}."
        )

    if check_definitions_dir and not Path(target.DEFINITIONS_DIR).exists():
        raise ConfigurationError(
            f"Required DEFINITIONS_DIR does not exist: {target.DEFINITIONS_DIR}"
        )

    if not Path(target.REFERENCE_DIR).exists():
        warnings.append(
            f"Optional REFERENCE_DIR does not exist at runtime: {target.REFERENCE_DIR} "
            "(checklist reference-asset tests/loaders requiring external files will be unavailable unless ZU_REFERENCE_DIR is set)."
        )

    return warnings


settings = Settings()


