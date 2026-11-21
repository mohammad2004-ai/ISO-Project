"""FastAPI HTTP Service Boundary for ZU-AuditIntel Multi-Agent System.

Exposes clean JSON endpoints on loopback for ZU-ISO-System (.NET) integration
without direct subprocess/script hacks. All AI outputs remain advisory drafts
subject to Quality Manager / Auditor review.
"""
import argparse
import asyncio
import base64
import binascii
from collections import deque
import concurrent.futures
from contextlib import asynccontextmanager, closing, contextmanager, suppress
from dataclasses import dataclass
from datetime import datetime, timezone
from enum import Enum
import hashlib
import hmac
import io
import math
import os
from pathlib import Path
import re
import tempfile
import threading
import time
from typing import Any, Callable, Deque, Dict, List, Mapping, Optional, Sequence, Tuple, TypeVar
import uuid

from fastapi import Depends, FastAPI, Header, HTTPException, Request
from fastapi.middleware.cors import CORSMiddleware
import httpx
from langgraph.checkpoint.memory import MemorySaver
from pydantic import BaseModel, Field, field_validator
import uvicorn

from config.logging_config import logger
from config.settings import (
    ConfigurationError,
    Settings,
    reload_settings_from_env,
    settings,
    validate_startup_configuration,
)
from src.agents.audit_graph import close_checkpointer, create_sqlite_checkpointer
from src.agents.inference.local_engine import LocalInferenceEngine
from src.agents.orchestrator import LeadOrchestratorAgent
from src.agents.protocols import AgentRole, AgentStatus, AgentTraceEntry, CriticVerdict
from src.core.cancellation import AnalysisCancelledError, CancellationContext
from src.core.exceptions import (
    DocumentIdentityConflictError,
    ExtractionLimitExceededError,
    IngestionError,
    OfficeLockFileIgnoredError,
)
from src.core.extraction_limits import ExtractionLimits
from src.core.models import (
    ApplicableCriterion,
    AuditFinding,
    AuditSession,
    DossierDocument,
    DossierManifest,
    EpistemicBreakdown,
    SourceLocator,
)
from src.core.normalization import normalize_arabic_for_search
from src.core.state_types import (
    ApplicabilityStatus,
    AuditConclusionCategory,
    DocumentRole,
    HumanReviewState,
    IntakeExtractionStatus,
)
from src.ingestion.docx_parser import parse_docx_file
from src.ingestion.pdf_parser import parse_pdf_file
from src.registry.loader import DeclarativeRegistry, freeze_applicability_rules
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository

_MAX_EVIDENCE_PAYLOAD_BYTES = 15 * 1024 * 1024
_MAX_CUMULATIVE_EVIDENCE_BYTES = 30 * 1024 * 1024


class _RequestBodyTooLarge(Exception):
    """Internal signal raised when an incoming ASGI request exceeds its byte budget."""


class RequestBodyLimitMiddleware:
    """Enforces a hard request-body ceiling before FastAPI/Pydantic buffers JSON."""

    def __init__(self, app, max_body_bytes: int):
        self.app = app
        self.max_body_bytes = int(max_body_bytes)

    async def __call__(self, scope, receive, send):
        if scope.get("type") != "http":
            await self.app(scope, receive, send)
            return

        headers = scope.get("headers", [])
        for name, value in headers:
            if name.lower() == b"content-length":
                try:
                    declared_length = int(value)
                except (TypeError, ValueError):
                    continue
                if declared_length > self.max_body_bytes:
                    body = b'{"detail":"Request body exceeds configured size limit."}'
                    await send({
                        "type": "http.response.start",
                        "status": 413,
                        "headers": [
                            (b"content-type", b"application/json"),
                            (b"content-length", str(len(body)).encode("ascii")),
                        ],
                    })
                    await send({"type": "http.response.body", "body": body})
                    return

        received_bytes = 0
        response_started = False

        async def limited_receive():
            nonlocal received_bytes
            message = await receive()
            if message.get("type") == "http.request":
                received_bytes += len(message.get("body", b""))
                if received_bytes > self.max_body_bytes:
                    raise _RequestBodyTooLarge()
            return message

        async def tracked_send(message):
            nonlocal response_started
            if message.get("type") == "http.response.start":
                response_started = True
            await send(message)

        try:
            await self.app(scope, limited_receive, tracked_send)
        except _RequestBodyTooLarge:
            if response_started:
                # The request exceeded its limit after a response had begun; do not
                # attempt to emit a second invalid ASGI response.
                return
            body = b'{"detail":"Request body exceeds configured size limit."}'
            await send({
                "type": "http.response.start",
                "status": 413,
                "headers": [
                    (b"content-type", b"application/json"),
                    (b"content-length", str(len(body)).encode("ascii")),
                ],
            })
            await send({"type": "http.response.body", "body": body})


def _estimated_base64_decoded_size(value: str) -> int:
    """Estimates decoded size without allocating the decoded evidence buffer."""
    length = len(value)
    if length % 4:
        return (length * 3) // 4 + 3
    padding = 2 if value.endswith("==") else 1 if value.endswith("=") else 0
    return max(0, (length // 4) * 3 - padding)


_SHA256_HEX_RE = re.compile(r"^[0-9a-fA-F]{64}$")
_ZERO_SHA256 = "0" * 64


def _is_valid_sha256(value: Optional[str]) -> bool:
    """Returns True strictly for non-zero 64-character hex SHA-256 digests."""
    if not value:
        return False
    cleaned = value.strip()
    if not _SHA256_HEX_RE.fullmatch(cleaned):
        return False
    return cleaned != _ZERO_SHA256


def _validate_sha256_or_raise(value: Optional[str], filename: str, context: str) -> str:
    """Rejects missing, malformed, or zero-placeholder SHA-256 digests with HTTP 422."""
    cleaned = (value or "").strip().lower()
    if not cleaned:
        raise HTTPException(
            status_code=422,
            detail=f"Missing SHA-256 fingerprint for {context} '{filename}'.",
        )
    if not _SHA256_HEX_RE.fullmatch(cleaned):
        raise HTTPException(
            status_code=422,
            detail=f"Malformed SHA-256 fingerprint for {context} '{filename}'.",
        )
    if cleaned == _ZERO_SHA256:
        raise HTTPException(
            status_code=422,
            detail=f"Zero-placeholder SHA-256 fingerprint is prohibited for {context} '{filename}'.",
        )
    return cleaned


class EvidenceInputPayload(BaseModel):
    """Evidence snippet / file bytes supplied by the calling backend."""
    document_id: str
    document_code: Optional[str] = None
    original_filename: str
    sha256_hash: str = ""
    page_number: int = 1
    paragraph_index: Optional[int] = 1
    text: str = ""
    document_role: DocumentRole = DocumentRole.AUDIT_EVIDENCE
    evidence_version_id: Optional[str] = None
    version_number: Optional[int] = None
    evidence_document_id: Optional[str] = None
    mime_type: Optional[str] = None
    content_base64: Optional[str] = None
    source_extraction_note: Optional[str] = None
    metadata: Optional[Dict[str, Any]] = None


class CriterionInputPayload(BaseModel):
    """Single ISO requirement / audit checklist item to evaluate."""
    criterion_id: str
    template_id: str = "ZU-ISO-V1"
    sequence_order: int = 1
    item_code: str
    criteria_text: str
    clause_reference: str
    applicability_status: ApplicabilityStatus = ApplicabilityStatus.APPLICABLE
    applicability_justification: Optional[str] = None
    is_conditional_flag: bool = False
    iso_requirement_id: Optional[str] = None
    clause_number: Optional[str] = None
    expected_evidence_hint: Optional[str] = None

    @field_validator("criterion_id", "item_code", "criteria_text", "clause_reference")
    @classmethod
    def _non_empty_text(cls, value: str) -> str:
        if not value or not value.strip():
            raise ValueError("Field must be a non-empty string.")
        return value


class AnalyzeItemRequest(BaseModel):
    """Request to evaluate a single ISO criterion against supplied evidence."""
    session_id: str = Field(default_factory=lambda: f"SESS-{uuid.uuid4().hex[:8]}")
    correlation_id: Optional[str] = None
    criterion: CriterionInputPayload
    evidences: List[EvidenceInputPayload] = Field(default_factory=list)
    model_override: Optional[str] = None
    persist_session: bool = False

    @field_validator("session_id")
    @classmethod
    def _non_empty_session(cls, value: str) -> str:
        if not value or not value.strip():
            raise ValueError("session_id must be non-empty.")
        return value.strip()


class AnalyzeAuditRequest(BaseModel):
    """Batch request to evaluate multiple ISO criteria for an audit."""
    session_id: str = Field(default_factory=lambda: f"SESS-{uuid.uuid4().hex[:8]}")
    audit_id: Optional[str] = None
    correlation_id: Optional[str] = None
    entity_code: str = "HEALTH_CENTER"
    standard_code: Optional[str] = None
    scope_snapshot_sha256: Optional[str] = None
    evidence_version_ids: List[str] = Field(default_factory=list)
    items: List[CriterionInputPayload] = Field(default_factory=list)
    evidences: List[EvidenceInputPayload] = Field(default_factory=list)
    model_override: Optional[str] = None
    persist_session: bool = True

    @field_validator("session_id", "entity_code")
    @classmethod
    def _non_empty_identifiers(cls, value: str) -> str:
        if not value or not value.strip():
            raise ValueError("Identifier must be non-empty.")
        return value.strip()


class TraceSummaryDto(BaseModel):
    trace_id: str
    criterion_id: str
    agent_role: str
    status: str
    model_name: Optional[str] = None
    execution_time_ms: float
    input_summary: str
    output_summary: str
    critic_verdict: Optional[str] = None
    critic_notes: Optional[str] = None


class AnalyzeItemResponse(BaseModel):
    session_id: str
    correlation_id: Optional[str] = None
    advisory_only: bool = True
    advisory_notice: str = (
        "مخرجات النظام استشارية فقط؛ الصلاحية النهائية لاعتماد نتائج التدقيق محفوظة لمدقق الجودة البشري."
    )
    degraded_mode: bool = False
    used_llm_inference: bool = False
    execution_status: str = "DEGRADED_NO_LLM"
    used_model_names: List[str] = Field(default_factory=list)
    finding: AuditFinding
    epistemic_summary: Optional[EpistemicBreakdown] = None
    agent_errors_count: int = 0
    agent_errors: List[str] = Field(default_factory=list)
    extraction_warnings: List[str] = Field(default_factory=list)
    traces: List[TraceSummaryDto] = Field(default_factory=list)


class AnalyzeAuditResponse(BaseModel):
    session_id: str
    audit_id: Optional[str] = None
    correlation_id: Optional[str] = None
    entity_code: str
    standard_code: Optional[str] = None
    scope_snapshot_sha256: Optional[str] = None
    advisory_only: bool = True
    advisory_notice: str = (
        "مخرجات النظام استشارية فقط؛ الصلاحية النهائية لاعتماد نتائج التدقيق محفوظة لمدقق الجودة البشري."
    )
    degraded_mode: bool = False
    used_llm_inference: bool = False
    execution_status: str = "DEGRADED_NO_LLM"
    used_model_names: List[str] = Field(default_factory=list)
    findings_count: int
    summary_by_category: Dict[str, int] = Field(default_factory=dict)
    findings: List[AuditFinding] = Field(default_factory=list)
    epistemic_summary: Optional[EpistemicBreakdown] = None
    agent_errors_count: int = 0
    agent_errors: List[str] = Field(default_factory=list)
    evaluated_evidence_version_ids: List[str] = Field(default_factory=list)
    extraction_warnings: List[str] = Field(default_factory=list)
    traces_count: int
    traces: List[TraceSummaryDto] = Field(default_factory=list)
    generated_at_utc: datetime = Field(default_factory=lambda: datetime.now(timezone.utc))


class HealthResponse(BaseModel):
    status: str
    correlation_id: Optional[str] = None
    process_healthy: bool = True
    service_ready: bool = True
    inference_ready: Optional[bool] = None
    advisory_only: bool = True
    air_gapped: bool = True
    multi_agent_enabled: Optional[bool] = None
    configured_model: Optional[str] = None
    ollama_host: Optional[str] = None
    ollama_connected: Optional[bool] = None
    ollama_model_ready: Optional[bool] = None
    available_models: List[str] = Field(default_factory=list)
    configuration_warnings: List[str] = Field(default_factory=list)
    error_message: Optional[str] = None


class ReadinessResponse(BaseModel):
    status: str
    correlation_id: Optional[str] = None
    service_ready: bool
    db_ready: bool
    inference_ready: bool
    configured_model: str
    ollama_host: str
    available_models: List[str] = Field(default_factory=list)
    configuration_warnings: List[str] = Field(default_factory=list)
    error_message: Optional[str] = None


_TEXT_EXTENSIONS = {".txt"}
_DISALLOWED_ARCHIVE_EXTENSIONS = {".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".xz"}
_DISALLOWED_ARCHIVE_MIMES = (
    "application/zip",
    "application/x-zip",
    "application/x-rar",
    "application/vnd.rar",
    "application/x-7z",
    "application/x-tar",
    "application/gzip",
    "application/x-gzip",
    "application/x-bzip2",
    "application/x-xz",
)


def _detect_disallowed_archive(raw_bytes: bytes, ext: str, mime: str) -> Optional[str]:
    """Detects standalone archive formats via extension, MIME, or magic signature."""
    if ext in _DISALLOWED_ARCHIVE_EXTENSIONS or any(tok in mime for tok in _DISALLOWED_ARCHIVE_MIMES):
        return f"Standalone archive format ({ext or mime or 'archive'}) is not permitted as evidence."
    if raw_bytes.startswith((b"Rar!\x1a\x07\x00", b"Rar!\x1a\x07\x01\x00")):
        return "Disguised RAR archive is not permitted as evidence."
    if raw_bytes.startswith(b"7z\xbc\xaf\x27\x1c"):
        return "Disguised 7Z archive is not permitted as evidence."
    if raw_bytes.startswith(b"\x1f\x8b"):
        return "Disguised GZIP archive is not permitted as evidence."
    if raw_bytes.startswith(b"BZh"):
        return "Disguised BZIP2 archive is not permitted as evidence."
    if raw_bytes.startswith(b"\xfd7zXZ\x00"):
        return "Disguised XZ archive is not permitted as evidence."
    if len(raw_bytes) > 262 and raw_bytes[257:262] == b"ustar":
        return "Disguised TAR archive is not permitted as evidence."
    return None


def _extract_text_locators_stream(
    raw_bytes: bytes,
    *,
    document_id: str,
    safe_name: str,
    file_hash: str,
    limits: ExtractionLimits,
    cancellation: Optional[CancellationContext],
) -> List[SourceLocator]:
    """Incrementally extracts SourceLocators from UTF-8 text bytes without unbounded splitlines()."""
    locators: List[SourceLocator] = []
    total_chars = 0
    wrapper = io.TextIOWrapper(io.BytesIO(raw_bytes), encoding="utf-8", errors="replace", newline=None)
    try:
        for p_idx, line in enumerate(wrapper, start=1):
            if cancellation is not None and p_idx % 500 == 1:
                cancellation.raise_if_cancelled()
            if p_idx > limits.max_text_lines:
                raise ExtractionLimitExceededError(
                    "EXTRACTION_LIMIT_TEXT_LINES",
                    f"Text file '{safe_name}' exceeds line limit ({limits.max_text_lines}).",
                    limit_name="MAX_TEXT_LINES_PER_DOCUMENT",
                    observed_value=p_idx,
                    max_allowed=limits.max_text_lines,
                    document_id=document_id,
                    filename=safe_name,
                )
            stripped = line.strip()
            if not stripped:
                continue
            if len(stripped) > limits.max_locator_chars:
                raise ExtractionLimitExceededError(
                    "EXTRACTION_LIMIT_LOCATOR_CHARS",
                    f"Text file '{safe_name}' line length ({len(stripped)} chars) exceeds limit ({limits.max_locator_chars}).",
                    limit_name="MAX_LOCATOR_CHARS",
                    observed_value=len(stripped),
                    max_allowed=limits.max_locator_chars,
                    document_id=document_id,
                    filename=safe_name,
                )
            if total_chars + len(stripped) > limits.max_extracted_chars_per_doc:
                raise ExtractionLimitExceededError(
                    "EXTRACTION_LIMIT_DOCUMENT_CHARS",
                    f"Text file '{safe_name}' extracted characters exceed limit ({limits.max_extracted_chars_per_doc}).",
                    limit_name="MAX_EXTRACTED_CHARS_PER_DOCUMENT",
                    observed_value=total_chars + len(stripped),
                    max_allowed=limits.max_extracted_chars_per_doc,
                    document_id=document_id,
                    filename=safe_name,
                )
            if len(locators) + 1 > limits.max_locators_per_doc:
                raise ExtractionLimitExceededError(
                    "EXTRACTION_LIMIT_DOCUMENT_LOCATORS",
                    f"Text file '{safe_name}' locator count exceeds limit ({limits.max_locators_per_doc}).",
                    limit_name="MAX_LOCATORS_PER_DOCUMENT",
                    observed_value=len(locators) + 1,
                    max_allowed=limits.max_locators_per_doc,
                    document_id=document_id,
                    filename=safe_name,
                )
            locators.append(
                SourceLocator(
                    document_id=document_id,
                    original_filename=safe_name,
                    file_hash_sha256=file_hash,
                    page_number=1,
                    paragraph_index=p_idx,
                    verbatim_text=stripped,
                    normalized_text=normalize_arabic_for_search(stripped),
                )
            )
            total_chars += len(stripped)
    finally:
        wrapper.detach()
    return locators


def _decode_and_extract_evidence_bytes(
    session_id: str,
    ev: EvidenceInputPayload,
    max_payload_bytes: int,
    cancellation: Optional[CancellationContext] = None,
    limits: Optional[ExtractionLimits] = None,
) -> tuple[DossierDocument, List[SourceLocator], List[str]]:
    """Decodes base64 evidence bytes safely, verifies SHA-256, and extracts locators."""
    if cancellation is not None:
        cancellation.raise_if_cancelled()
    active_limits = limits or ExtractionLimits(max_payload_bytes=max_payload_bytes)
    if active_limits.max_payload_bytes != max_payload_bytes:
        active_limits = ExtractionLimits(
            **{**active_limits.__dict__, "max_payload_bytes": max_payload_bytes}
        )
    encoded_content = ev.content_base64 or ""
    maximum_encoded_chars = 4 * ((max_payload_bytes + 2) // 3)
    if len(encoded_content) > maximum_encoded_chars:
        raise HTTPException(
            status_code=413,
            detail=f"Evidence '{ev.original_filename}' exceeds maximum payload size ({max_payload_bytes} bytes).",
        )
    try:
        raw_bytes = base64.b64decode(encoded_content, validate=True)
    except (binascii.Error, ValueError) as exc:
        raise HTTPException(
            status_code=422,
            detail=f"Malformed base64 content for evidence '{ev.original_filename}': {exc}",
        ) from exc

    if len(raw_bytes) > max_payload_bytes:
        raise HTTPException(
            status_code=413,
            detail=f"Evidence '{ev.original_filename}' exceeds maximum payload size ({max_payload_bytes} bytes).",
        )

    expected_sha = _validate_sha256_or_raise(
        ev.sha256_hash,
        ev.original_filename,
        "uploaded file evidence",
    )
    actual_sha = hashlib.sha256(raw_bytes).hexdigest().lower()
    if expected_sha != actual_sha:
        raise HTTPException(
            status_code=422,
            detail=(
                f"SHA-256 mismatch for evidence '{ev.original_filename}': "
                f"expected={expected_sha}, actual={actual_sha}"
            ),
        )

    safe_name = Path(ev.original_filename or "").name or f"{ev.document_id}.bin"
    ext = Path(safe_name).suffix.lower()
    mime = (ev.mime_type or "").lower()
    warnings: List[str] = []

    if not ext and "pdf" in mime:
        ext = ".pdf"
        safe_name = f"{safe_name}.pdf"
    elif not ext and "wordprocessingml" in mime:
        ext = ".docx"
        safe_name = f"{safe_name}.docx"
    elif not ext and mime.startswith("text/plain"):
        ext = ".txt"
        safe_name = f"{safe_name}.txt"

    doc_type = ext.lstrip(".").upper()[:10] if ext else "BIN"
    if not raw_bytes:
        warnings.append(f"الملف '{safe_name}' فارغ (0 بايت).")
        return (
            DossierDocument(
                document_id=ev.document_id,
                session_id=session_id,
                file_path=f"api-evidence/{safe_name}",
                relative_path=safe_name,
                original_filename=safe_name,
                file_type=doc_type,
                file_size_bytes=0,
                file_hash_sha256=actual_sha,
                intake_status=IntakeExtractionStatus.EXTRACTION_FAILED,
                ocr_status_message="[EXTRACTION_EMPTY_FILE] Empty file payload (0 bytes).",
                document_role=ev.document_role,
            ),
            [],
            warnings,
        )

    archive_err = _detect_disallowed_archive(raw_bytes, ext, mime)
    if archive_err is not None:
        warnings.append(f"تم رفض الأرشيف '{safe_name}': {archive_err}")
        return (
            DossierDocument(
                document_id=ev.document_id,
                session_id=session_id,
                file_path=f"api-evidence/{safe_name}",
                relative_path=safe_name,
                original_filename=safe_name,
                file_type=doc_type,
                file_size_bytes=len(raw_bytes),
                file_hash_sha256=actual_sha,
                intake_status=IntakeExtractionStatus.EXTRACTION_FAILED,
                ocr_status_message=f"[EXTRACTION_UNSUPPORTED_ARCHIVE] {archive_err}",
                document_role=ev.document_role,
            ),
            [],
            warnings,
        )

    with tempfile.TemporaryDirectory(prefix="zu_audit_ev_") as tmp_dir:
        tmp_path = Path(tmp_dir) / safe_name
        tmp_path.write_bytes(raw_bytes)

        if ext == ".pdf" or "application/pdf" in mime:
            if not raw_bytes[:1024].lstrip().startswith(b"%PDF-"):
                msg = f"File '{safe_name}' does not start with a valid PDF header (%PDF-)."
                warnings.append(f"تعذر تحليل ملف PDF '{safe_name}': {msg}")
                return (
                    DossierDocument(
                        document_id=ev.document_id,
                        session_id=session_id,
                        file_path=f"api-evidence/{safe_name}",
                        relative_path=safe_name,
                        original_filename=safe_name,
                        file_type="PDF",
                        file_size_bytes=len(raw_bytes),
                        file_hash_sha256=actual_sha,
                        intake_status=IntakeExtractionStatus.EXTRACTION_FAILED,
                        ocr_status_message=f"[EXTRACTION_FORMAT_MISMATCH] {msg}",
                        document_role=ev.document_role,
                    ),
                    [],
                    warnings,
                )
            try:
                locators, page_count, total_blocks, _, intake_status, rationale = parse_pdf_file(
                    tmp_path,
                    document_id=ev.document_id,
                    cancellation=cancellation,
                    limits=active_limits,
                )
            except AnalysisCancelledError:
                raise
            except ExtractionLimitExceededError:
                raise
            except (IngestionError, Exception) as exc:
                warnings.append(f"تعذر تحليل ملف PDF '{safe_name}': {exc}")
                return (
                    DossierDocument(
                        document_id=ev.document_id,
                        session_id=session_id,
                        file_path=f"api-evidence/{safe_name}",
                        relative_path=safe_name,
                        original_filename=safe_name,
                        file_type="PDF",
                        file_size_bytes=len(raw_bytes),
                        file_hash_sha256=actual_sha,
                        intake_status=IntakeExtractionStatus.EXTRACTION_FAILED,
                        ocr_status_message=f"[EXTRACTION_PARSE_ERROR] {exc}",
                        document_role=ev.document_role,
                    ),
                    [],
                    warnings,
                )

            if intake_status == IntakeExtractionStatus.OCR_REQUIRED:
                locators = []
                warnings.append(f"ملف PDF '{safe_name}' ممسوح ضوئياً ويحتاج OCR: {rationale}")
            return (
                DossierDocument(
                    document_id=ev.document_id,
                    session_id=session_id,
                    file_path=f"api-evidence/{safe_name}",
                    relative_path=safe_name,
                    original_filename=safe_name,
                    file_type="PDF",
                    file_size_bytes=len(raw_bytes),
                    file_hash_sha256=actual_sha,
                    intake_status=intake_status,
                    page_count=page_count,
                    paragraph_count=total_blocks,
                    ocr_status_message=rationale,
                    document_role=ev.document_role,
                ),
                locators,
                warnings,
            )

        if ext == ".docx" or "wordprocessingml" in mime:
            try:
                locators, table_count, paragraph_count, _ = parse_docx_file(
                    tmp_path,
                    document_id=ev.document_id,
                    cancellation=cancellation,
                    limits=active_limits,
                )
            except AnalysisCancelledError:
                raise
            except ExtractionLimitExceededError:
                raise
            except (IngestionError, OfficeLockFileIgnoredError, Exception) as exc:
                warnings.append(f"تعذر تحليل ملف DOCX '{safe_name}': {exc}")
                return (
                    DossierDocument(
                        document_id=ev.document_id,
                        session_id=session_id,
                        file_path=f"api-evidence/{safe_name}",
                        relative_path=safe_name,
                        original_filename=safe_name,
                        file_type="DOCX",
                        file_size_bytes=len(raw_bytes),
                        file_hash_sha256=actual_sha,
                        intake_status=IntakeExtractionStatus.EXTRACTION_FAILED,
                        ocr_status_message=f"[EXTRACTION_PARSE_ERROR] {exc}",
                        document_role=ev.document_role,
                    ),
                    [],
                    warnings,
                )

            return (
                DossierDocument(
                    document_id=ev.document_id,
                    session_id=session_id,
                    file_path=f"api-evidence/{safe_name}",
                    relative_path=safe_name,
                    original_filename=safe_name,
                    file_type="DOCX",
                    file_size_bytes=len(raw_bytes),
                    file_hash_sha256=actual_sha,
                    intake_status=IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
                    page_count=1,
                    table_count=table_count,
                    paragraph_count=paragraph_count,
                    document_role=ev.document_role,
                ),
                locators,
                warnings,
            )

        if ext in _TEXT_EXTENSIONS or mime.startswith("text/plain"):
            if raw_bytes.startswith(b"PK\x03\x04") or b"\x00" in raw_bytes:
                msg = f"Text file '{safe_name}' contains binary or archive payload bytes."
                warnings.append(f"تعذر تحليل الملف النصي '{safe_name}': {msg}")
                return (
                    DossierDocument(
                        document_id=ev.document_id,
                        session_id=session_id,
                        file_path=f"api-evidence/{safe_name}",
                        relative_path=safe_name,
                        original_filename=safe_name,
                        file_type=doc_type,
                        file_size_bytes=len(raw_bytes),
                        file_hash_sha256=actual_sha,
                        intake_status=IntakeExtractionStatus.EXTRACTION_FAILED,
                        ocr_status_message=f"[EXTRACTION_FORMAT_MISMATCH] {msg}",
                        document_role=ev.document_role,
                    ),
                    [],
                    warnings,
                )
            locators = _extract_text_locators_stream(
                raw_bytes,
                document_id=ev.document_id,
                safe_name=safe_name,
                file_hash=actual_sha,
                limits=active_limits,
                cancellation=cancellation,
            )
            return (
                DossierDocument(
                    document_id=ev.document_id,
                    session_id=session_id,
                    file_path=f"api-evidence/{safe_name}",
                    relative_path=safe_name,
                    original_filename=safe_name,
                    file_type=doc_type,
                    file_size_bytes=len(raw_bytes),
                    file_hash_sha256=actual_sha,
                    intake_status=(
                        IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED
                        if locators
                        else IntakeExtractionStatus.EXTRACTION_FAILED
                    ),
                    page_count=1,
                    paragraph_count=len(locators),
                    ocr_status_message=None if locators else "[EXTRACTION_EMPTY_FILE] No readable text lines extracted.",
                    document_role=ev.document_role,
                ),
                locators,
                warnings,
            )

    warnings.append(f"تنسيق الملف '{safe_name}' غير مدعوم للاستخراج التلقائي دون اختلاق.")
    return (
        DossierDocument(
            document_id=ev.document_id,
            session_id=session_id,
            file_path=f"api-evidence/{safe_name}",
            relative_path=safe_name,
            original_filename=safe_name,
            file_type=doc_type,
            file_size_bytes=len(raw_bytes),
            file_hash_sha256=actual_sha,
            intake_status=IntakeExtractionStatus.EXTRACTION_FAILED,
            ocr_status_message=f"[EXTRACTION_UNSUPPORTED_FORMAT] Unsupported evidence binary format ({ext or mime or 'unknown'}).",
            document_role=ev.document_role,
        ),
        [],
        warnings,
    )


def _validate_request_collection_limits(
    *,
    item_count: int,
    evidence_count: int,
    config: Settings,
) -> None:
    if item_count > config.MAX_ITEMS_PER_REQUEST:
        raise HTTPException(
            status_code=422,
            detail=f"Request contains {item_count} checklist items; maximum is {config.MAX_ITEMS_PER_REQUEST}.",
        )
    if evidence_count > config.MAX_EVIDENCES_PER_REQUEST:
        raise HTTPException(
            status_code=422,
            detail=f"Request contains {evidence_count} evidence entries; maximum is {config.MAX_EVIDENCES_PER_REQUEST}.",
        )


def _build_manifest_and_locators(
    session_id: str,
    evidences: List[EvidenceInputPayload],
    max_payload_bytes: int = _MAX_EVIDENCE_PAYLOAD_BYTES,
    max_cumulative_bytes: int = _MAX_CUMULATIVE_EVIDENCE_BYTES,
    cancellation: Optional[CancellationContext] = None,
    limits: Optional[ExtractionLimits] = None,
    fail_on_extraction_limit: bool = False,
) -> tuple[DossierManifest, List[SourceLocator], List[str], List[str]]:
    active_limits = limits or ExtractionLimits(max_payload_bytes=max_payload_bytes)
    if active_limits.max_payload_bytes != max_payload_bytes:
        active_limits = ExtractionLimits(
            **{**active_limits.__dict__, "max_payload_bytes": max_payload_bytes}
        )

    docs: Dict[str, DossierDocument] = {}
    doc_identity: Dict[str, tuple[str, str, DocumentRole, str]] = {}
    failed_doc_ids: set[str] = set()
    total_evidence_bytes = 0
    locators: List[SourceLocator] = []
    total_request_chars = 0
    total_request_locators = 0
    evaluated_version_ids: List[str] = []
    extraction_warnings: List[str] = []

    def _purge_doc_locators(target_doc_id: str) -> None:
        nonlocal locators, total_request_chars, total_request_locators
        kept: List[SourceLocator] = []
        removed_chars = 0
        removed_count = 0
        for existing_loc in locators:
            if existing_loc.document_id == target_doc_id:
                removed_chars += len(existing_loc.verbatim_text)
                removed_count += 1
            else:
                kept.append(existing_loc)
        locators = kept
        total_request_chars = max(0, total_request_chars - removed_chars)
        total_request_locators = max(0, total_request_locators - removed_count)

    def _mark_batch_doc_failed(
        *,
        document_id: str,
        filename: str,
        file_type: str,
        file_size_bytes: int,
        file_hash: str,
        role: DocumentRole,
        reason_code: str,
        message: str,
    ) -> None:
        failed_doc_ids.add(document_id)
        _purge_doc_locators(document_id)
        formatted = f"[{reason_code}] {message}"
        if document_id in docs:
            # Retain the first verified source hash; never substitute a conflicting later hash.
            docs[document_id] = docs[document_id].model_copy(
                update={
                    "intake_status": IntakeExtractionStatus.EXTRACTION_FAILED,
                    "ocr_status_message": formatted,
                }
            )
        else:
            docs[document_id] = DossierDocument(
                document_id=document_id,
                session_id=session_id,
                file_path=f"api-evidence/{filename}",
                relative_path=filename,
                original_filename=filename,
                file_type=file_type[:10],
                file_size_bytes=file_size_bytes,
                file_hash_sha256=file_hash,
                intake_status=IntakeExtractionStatus.EXTRACTION_FAILED,
                ocr_status_message=formatted,
                document_role=role,
            )
        warn_msg = f"{filename}: {formatted}"
        if warn_msg not in extraction_warnings:
            extraction_warnings.append(warn_msg)

    for idx, ev in enumerate(evidences, start=1):
        if cancellation is not None:
            cancellation.raise_if_cancelled()
        if ev.content_base64 is not None:
            estimated_bytes = _estimated_base64_decoded_size(ev.content_base64)
            if estimated_bytes > max_payload_bytes:
                raise HTTPException(
                    status_code=413,
                    detail=f"Evidence '{ev.original_filename}' exceeds maximum payload size ({max_payload_bytes} bytes).",
                )
            if total_evidence_bytes + estimated_bytes > max_cumulative_bytes:
                raise HTTPException(
                    status_code=413,
                    detail=f"Evidence payloads exceed cumulative request limit ({max_cumulative_bytes} bytes).",
                )
            total_evidence_bytes += estimated_bytes
        else:
            raw_text_bytes = len((ev.text or "").encode("utf-8"))
            if total_evidence_bytes + raw_text_bytes > max_cumulative_bytes:
                raise HTTPException(
                    status_code=413,
                    detail=f"Evidence payloads exceed cumulative request limit ({max_cumulative_bytes} bytes).",
                )
            total_evidence_bytes += raw_text_bytes

        if ev.evidence_version_id and ev.evidence_version_id not in evaluated_version_ids:
            evaluated_version_ids.append(ev.evidence_version_id)

        if ev.document_id in failed_doc_ids:
            # Later duplicate entries cannot restore a failed document_id or overwrite its status.
            continue

        if ev.content_base64 is not None:
            safe_name = Path(ev.original_filename or "").name or f"{ev.document_id}.bin"
            ext_str = Path(safe_name).suffix.lstrip(".").upper()[:10] or "BIN"
            try:
                doc, extracted_locs, warnings = _decode_and_extract_evidence_bytes(
                    session_id=session_id,
                    ev=ev,
                    max_payload_bytes=max_payload_bytes,
                    cancellation=cancellation,
                    limits=active_limits,
                )
            except ExtractionLimitExceededError as exc:
                if fail_on_extraction_limit:
                    raise
                verified_sha = (ev.sha256_hash or "").strip().lower()
                approx_size = _estimated_base64_decoded_size(ev.content_base64)
                _mark_batch_doc_failed(
                    document_id=ev.document_id,
                    filename=safe_name,
                    file_type=ext_str,
                    file_size_bytes=approx_size,
                    file_hash=verified_sha if _is_valid_sha256(verified_sha) else "UNVERIFIED",
                    role=ev.document_role,
                    reason_code=exc.reason_code,
                    message=str(exc),
                )
                continue

            incoming_identity = (
                doc.file_hash_sha256,
                doc.original_filename,
                ev.document_role,
                "BINARY",
            )
            if ev.document_id in doc_identity:
                if incoming_identity == doc_identity[ev.document_id]:
                    if (
                        fail_on_extraction_limit
                        and doc.intake_status == IntakeExtractionStatus.EXTRACTION_FAILED
                    ):
                        raise IngestionError(doc.ocr_status_message or "Evidence extraction failed.")
                    continue
                conflict_err = DocumentIdentityConflictError(
                    (
                        f"Document ID '{ev.document_id}' received conflicting content or metadata "
                        f"for '{doc.original_filename}'."
                    ),
                    document_id=ev.document_id,
                    filename=doc.original_filename,
                )
                if fail_on_extraction_limit:
                    raise conflict_err
                _mark_batch_doc_failed(
                    document_id=ev.document_id,
                    filename=docs[ev.document_id].original_filename,
                    file_type=Path(docs[ev.document_id].original_filename).suffix.lstrip(".").upper()[:10] or "BIN",
                    file_size_bytes=docs[ev.document_id].file_size_bytes,
                    file_hash=docs[ev.document_id].file_hash_sha256,
                    role=ev.document_role,
                    reason_code=conflict_err.reason_code,
                    message=str(conflict_err),
                )
                continue

            if doc.intake_status == IntakeExtractionStatus.EXTRACTION_FAILED:
                if fail_on_extraction_limit:
                    raise IngestionError(
                        doc.ocr_status_message or f"Failed to extract evidence '{doc.original_filename}'."
                    )
                failed_doc_ids.add(ev.document_id)
                docs[ev.document_id] = doc
                extraction_warnings.extend(warnings)
                continue

            doc_chars = sum(len(l.verbatim_text) for l in extracted_locs)
            doc_locs_count = len(extracted_locs)
            try:
                if total_request_chars + doc_chars > active_limits.max_request_extracted_chars:
                    raise ExtractionLimitExceededError(
                        "EXTRACTION_LIMIT_REQUEST_CHARS",
                        f"Request extracted characters exceed aggregate limit ({active_limits.max_request_extracted_chars}).",
                        limit_name="MAX_REQUEST_EXTRACTED_CHARS",
                        observed_value=total_request_chars + doc_chars,
                        max_allowed=active_limits.max_request_extracted_chars,
                        document_id=ev.document_id,
                        filename=doc.original_filename,
                    )
                if total_request_locators + doc_locs_count > active_limits.max_request_locators:
                    raise ExtractionLimitExceededError(
                        "EXTRACTION_LIMIT_REQUEST_LOCATORS",
                        f"Request locator count exceeds aggregate limit ({active_limits.max_request_locators}).",
                        limit_name="MAX_REQUEST_LOCATORS",
                        observed_value=total_request_locators + doc_locs_count,
                        max_allowed=active_limits.max_request_locators,
                        document_id=ev.document_id,
                        filename=doc.original_filename,
                    )
            except ExtractionLimitExceededError as exc:
                if fail_on_extraction_limit:
                    raise
                _mark_batch_doc_failed(
                    document_id=ev.document_id,
                    filename=doc.original_filename,
                    file_type=ext_str,
                    file_size_bytes=doc.file_size_bytes,
                    file_hash=doc.file_hash_sha256,
                    role=ev.document_role,
                    reason_code=exc.reason_code,
                    message=str(exc),
                )
                continue

            doc_identity[ev.document_id] = incoming_identity
            docs[ev.document_id] = doc
            locators.extend(extracted_locs)
            total_request_chars += doc_chars
            total_request_locators += doc_locs_count
            extraction_warnings.extend(warnings)
            if ev.source_extraction_note:
                note_msg = f"{ev.original_filename}: {ev.source_extraction_note}"
                if note_msg not in extraction_warnings:
                    extraction_warnings.append(note_msg)
            # Never fall back to ev.text or metadata when content_base64 was provided.
            continue

        clean_text = (ev.text or "").strip()
        if not clean_text:
            ext = ev.original_filename.rsplit(".", 1)[-1].upper() if "." in ev.original_filename else "BIN"
            provenance_sha = (ev.sha256_hash or "").strip().lower()
            if not _is_valid_sha256(provenance_sha):
                provenance_sha = "UNVERIFIED"
            note_text = ev.source_extraction_note or "Metadata-only provenance record; no extractable evidence content."
            if ev.document_id in doc_identity:
                conflict_err = DocumentIdentityConflictError(
                    f"Document ID '{ev.document_id}' conflicts with previously registered content entry.",
                    document_id=ev.document_id,
                    filename=ev.original_filename,
                )
                if fail_on_extraction_limit:
                    raise conflict_err
                _mark_batch_doc_failed(
                    document_id=ev.document_id,
                    filename=docs[ev.document_id].original_filename,
                    file_type=Path(docs[ev.document_id].original_filename).suffix.lstrip(".").upper()[:10] or "BIN",
                    file_size_bytes=docs[ev.document_id].file_size_bytes,
                    file_hash=docs[ev.document_id].file_hash_sha256,
                    role=ev.document_role,
                    reason_code=conflict_err.reason_code,
                    message=str(conflict_err),
                )
                continue
            extraction_warnings.append(f"{ev.original_filename}: {note_text}")
            if ev.document_id not in docs:
                docs[ev.document_id] = DossierDocument(
                    document_id=ev.document_id,
                    session_id=session_id,
                    file_path=f"api-evidence/{ev.original_filename}",
                    relative_path=ev.original_filename,
                    original_filename=ev.original_filename,
                    file_type=ext[:10],
                    file_size_bytes=0,
                    file_hash_sha256=provenance_sha,
                    intake_status=IntakeExtractionStatus.EXTRACTION_FAILED,
                    ocr_status_message=note_text,
                    document_role=ev.document_role,
                )
            continue

        expected_sha = _validate_sha256_or_raise(
            ev.sha256_hash,
            ev.original_filename,
            "text evidence",
        )
        clean_sha = hashlib.sha256(clean_text.encode("utf-8")).hexdigest().lower()
        raw_sha = hashlib.sha256((ev.text or "").encode("utf-8")).hexdigest().lower()
        if expected_sha not in (clean_sha, raw_sha):
            raise HTTPException(
                status_code=422,
                detail=(
                    f"SHA-256 mismatch for text evidence '{ev.original_filename}': "
                    f"expected={expected_sha}, actual={clean_sha}"
                ),
            )

        file_hash = expected_sha
        incoming_identity = (
            file_hash,
            ev.original_filename,
            ev.document_role,
            "TEXT",
        )
        if ev.document_id in doc_identity:
            if incoming_identity == doc_identity[ev.document_id]:
                # Idempotent duplicate entry with matching identity and hash.
                continue
            conflict_err = DocumentIdentityConflictError(
                f"Document ID '{ev.document_id}' conflicts with previously registered content or metadata.",
                document_id=ev.document_id,
                filename=ev.original_filename,
            )
            if fail_on_extraction_limit:
                raise conflict_err
            _mark_batch_doc_failed(
                document_id=ev.document_id,
                filename=docs[ev.document_id].original_filename,
                file_type=Path(docs[ev.document_id].original_filename).suffix.lstrip(".").upper()[:10] or "TXT",
                file_size_bytes=docs[ev.document_id].file_size_bytes,
                file_hash=docs[ev.document_id].file_hash_sha256,
                role=ev.document_role,
                reason_code=conflict_err.reason_code,
                message=str(conflict_err),
            )
            continue

        ext_label = ev.original_filename.rsplit(".", 1)[-1].upper() if "." in ev.original_filename else "TXT"
        byte_len = max(1, len(clean_text.encode("utf-8")))
        try:
            line_count = 0
            for line_count, _line in enumerate(io.StringIO(clean_text, newline=None), start=1):
                if line_count > active_limits.max_text_lines:
                    raise ExtractionLimitExceededError(
                        "EXTRACTION_LIMIT_TEXT_LINES",
                        f"Text evidence '{ev.original_filename}' exceeds line limit ({active_limits.max_text_lines}).",
                        limit_name="MAX_TEXT_LINES_PER_DOCUMENT",
                        observed_value=line_count,
                        max_allowed=active_limits.max_text_lines,
                        document_id=ev.document_id,
                        filename=ev.original_filename,
                    )
            if len(clean_text) > active_limits.max_locator_chars:
                raise ExtractionLimitExceededError(
                    "EXTRACTION_LIMIT_LOCATOR_CHARS",
                    f"Text evidence '{ev.original_filename}' length ({len(clean_text)} chars) exceeds locator limit ({active_limits.max_locator_chars}).",
                    limit_name="MAX_LOCATOR_CHARS",
                    observed_value=len(clean_text),
                    max_allowed=active_limits.max_locator_chars,
                    document_id=ev.document_id,
                    filename=ev.original_filename,
                )
            if len(clean_text) > active_limits.max_extracted_chars_per_doc:
                raise ExtractionLimitExceededError(
                    "EXTRACTION_LIMIT_DOCUMENT_CHARS",
                    f"Text evidence '{ev.original_filename}' exceeds per-document character limit ({active_limits.max_extracted_chars_per_doc}).",
                    limit_name="MAX_EXTRACTED_CHARS_PER_DOCUMENT",
                    observed_value=len(clean_text),
                    max_allowed=active_limits.max_extracted_chars_per_doc,
                    document_id=ev.document_id,
                    filename=ev.original_filename,
                )
            if total_request_chars + len(clean_text) > active_limits.max_request_extracted_chars:
                raise ExtractionLimitExceededError(
                    "EXTRACTION_LIMIT_REQUEST_CHARS",
                    f"Request extracted characters exceed aggregate limit ({active_limits.max_request_extracted_chars}).",
                    limit_name="MAX_REQUEST_EXTRACTED_CHARS",
                    observed_value=total_request_chars + len(clean_text),
                    max_allowed=active_limits.max_request_extracted_chars,
                    document_id=ev.document_id,
                    filename=ev.original_filename,
                )
            if total_request_locators + 1 > active_limits.max_request_locators:
                raise ExtractionLimitExceededError(
                    "EXTRACTION_LIMIT_REQUEST_LOCATORS",
                    f"Request locator count exceeds aggregate limit ({active_limits.max_request_locators}).",
                    limit_name="MAX_REQUEST_LOCATORS",
                    observed_value=total_request_locators + 1,
                    max_allowed=active_limits.max_request_locators,
                    document_id=ev.document_id,
                    filename=ev.original_filename,
                )
        except ExtractionLimitExceededError as exc:
            if fail_on_extraction_limit:
                raise
            _mark_batch_doc_failed(
                document_id=ev.document_id,
                filename=ev.original_filename,
                file_type=ext_label[:10],
                file_size_bytes=byte_len,
                file_hash=file_hash,
                role=ev.document_role,
                reason_code=exc.reason_code,
                message=str(exc),
            )
            continue

        doc_identity[ev.document_id] = incoming_identity
        docs[ev.document_id] = DossierDocument(
            document_id=ev.document_id,
            session_id=session_id,
            file_path=f"api-evidence/{ev.original_filename}",
            relative_path=ev.original_filename,
            original_filename=ev.original_filename,
            file_type=ext_label[:10],
            file_size_bytes=byte_len,
            file_hash_sha256=file_hash,
            intake_status=IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
            document_role=ev.document_role,
        )

        # Preserve single-SourceLocator granularity for direct ev.text entries.
        locators.append(
            SourceLocator(
                document_id=ev.document_id,
                original_filename=ev.original_filename,
                file_hash_sha256=file_hash,
                page_number=max(1, ev.page_number),
                paragraph_index=ev.paragraph_index if ev.paragraph_index is not None else idx,
                verbatim_text=clean_text,
                normalized_text=normalize_arabic_for_search(clean_text),
            )
        )
        total_request_chars += len(clean_text)
        total_request_locators += 1

    doc_list = list(docs.values())
    manifest_seed = "|".join(sorted(f"{d.document_id}:{d.file_hash_sha256}" for d in doc_list))
    manifest_hash = hashlib.sha256(manifest_seed.encode("utf-8")).hexdigest()
    manifest = DossierManifest(
        manifest_id=f"MAN-{uuid.uuid4().hex[:8]}",
        session_id=session_id,
        total_documents=len(doc_list),
        manifest_hash_sha256=manifest_hash,
        documents=doc_list,
    )
    return manifest, locators, evaluated_version_ids, extraction_warnings


def _to_criterion(payload: CriterionInputPayload) -> ApplicableCriterion:
    is_cond = payload.is_conditional_flag or ("**" in payload.criteria_text)
    return ApplicableCriterion(
        criterion_id=payload.criterion_id,
        template_id=payload.template_id,
        sequence_order=payload.sequence_order,
        item_code=payload.item_code,
        criteria_text_verbatim=payload.criteria_text,
        criteria_text_normalized=normalize_arabic_for_search(payload.criteria_text),
        clause_reference=payload.clause_reference,
        expected_evidence_hint=payload.expected_evidence_hint,
        applicability_status=payload.applicability_status,
        applicability_justification=payload.applicability_justification,
        is_conditional_flag=is_cond,
    )


def _is_non_llm_model(model_name: Optional[str]) -> bool:
    if not model_name:
        return True
    upper = model_name.upper()
    return (
        "RULE_GUARD" in upper
        or "DETERMINISTIC" in upper
        or "AGENT_ERROR" in upper
    )


def _summarize_traces(
    traces: List[AgentTraceEntry],
    agent_errors: Optional[List[str]] = None,
) -> tuple[List[TraceSummaryDto], List[str], bool, bool, str]:
    dtos: List[TraceSummaryDto] = []
    models: List[str] = []
    used_llm_inference = False
    has_error = bool(agent_errors)
    llm_roles = {
        AgentRole.EVIDENCE_ANALYSIS,
        AgentRole.COMPLIANCE_GAP,
        AgentRole.VERIFICATION_CRITIC,
    }
    has_llm_fallback = False

    for t in traces:
        if t.model_name and t.model_name not in models:
            models.append(t.model_name)
        if t.status == AgentStatus.ERROR or (t.model_name and "AGENT_ERROR" in t.model_name.upper()):
            has_error = True
        if t.status in (AgentStatus.DEGRADED_NO_LLM, AgentStatus.ERROR):
            if t.agent_role in llm_roles:
                has_llm_fallback = True
        elif t.agent_role == AgentRole.COMPLIANCE_GAP and _is_non_llm_model(t.model_name):
            # ComplianceGapAnalysisAgent fell back to deterministic rules instead of local LLM
            has_llm_fallback = True
        elif t.agent_role in llm_roles and t.status == AgentStatus.SUCCESS and not _is_non_llm_model(t.model_name):
            used_llm_inference = True

        dtos.append(
            TraceSummaryDto(
                trace_id=t.trace_id,
                criterion_id=t.criterion_id,
                agent_role=t.agent_role.value,
                status=t.status.value,
                model_name=t.model_name,
                execution_time_ms=t.execution_time_ms,
                input_summary=t.input_summary,
                output_summary=t.output_summary,
                critic_verdict=t.critic_verdict.value if t.critic_verdict else None,
                critic_notes=t.critic_notes,
            )
        )

    if has_error:
        execution_status = "AGENT_ERROR"
        degraded = True
    elif used_llm_inference and not has_llm_fallback:
        execution_status = "COMPLETED_WITH_LLM"
        degraded = False
    else:
        execution_status = "DEGRADED_NO_LLM"
        degraded = True

    return dtos, models, degraded, used_llm_inference, execution_status


def _aggregate_epistemic(findings: List[AuditFinding]) -> EpistemicBreakdown:
    def _dedup(items: List[str]) -> List[str]:
        seen = set()
        out = []
        for item in items:
            if item and item not in seen:
                seen.add(item)
                out.append(item)
        return out

    verified: List[str] = []
    unsupported: List[str] = []
    uncertain: List[str] = []
    errors: List[str] = []
    for f in findings:
        eb = f.epistemic_breakdown
        if not eb:
            continue
        verified.extend(eb.verified_facts)
        unsupported.extend(eb.unsupported_claims)
        uncertain.extend(eb.uncertainties)
        errors.extend(eb.agent_errors)
    return EpistemicBreakdown(
        verified_facts=_dedup(verified),
        unsupported_claims=_dedup(unsupported),
        uncertainties=_dedup(uncertain),
        agent_errors=_dedup(errors),
    )


def _build_session_record(
    session_id: str,
    entity_code: str,
    manifest: DossierManifest,
) -> AuditSession:
    return AuditSession(
        session_id=session_id,
        entity_id=entity_code,
        checklist_id="ZU-CHK-ADMIN-2026",
        checklist_version="1.0",
        standard_id="ISO21001",
        standard_edition="2025",
        dossier_manifest_id=manifest.manifest_id,
        status="IN_REVIEW",
    )


def _cleanup_cancelled_or_failed_checkpoints(
    checkpointer: Any,
    thread_ids: List[str],
    cancel_ctx: CancellationContext,
) -> None:
    """Logically deletes checkpoints/writes for request-owned thread IDs without altering cancel_ctx.state."""
    if not thread_ids or checkpointer is None or not hasattr(checkpointer, "delete_thread"):
        cancel_ctx.record_cleanup(True, [])
        return
    errors: List[str] = []
    for tid in thread_ids:
        try:
            checkpointer.delete_thread(tid)
        except Exception as exc:
            err = f"thread={tid}: {exc}"
            errors.append(err)
            logger.warning(f"[FastAPI:Cleanup] Failed to delete checkpoints ({err})")
    cancel_ctx.record_cleanup(len(errors) == 0, errors)


def _ensure_session_persisted(
    repository: AuditRepository,
    session_id: str,
    entity_code: str,
    manifest: DossierManifest,
    locators: List[SourceLocator],
) -> None:
    session = _build_session_record(session_id, entity_code, manifest)
    repository.save_audit_session(session)
    repository.save_dossier_manifest(manifest, locators)


SERVICE_TOKEN_HEADER = "X-ZU-AI-Service-Token"

_T = TypeVar("_T")


class ClientManagerState(str, Enum):
    """Explicit lifecycle state for per-lifespan shared HTTP client ownership."""

    NOT_INITIALIZED = "NOT_INITIALIZED"
    ACTIVE = "ACTIVE"
    CLOSING = "CLOSING"
    CLOSED = "CLOSED"


class HttpClientLease:
    """Thread-safe, idempotent HTTP client lease bound to one manager generation."""

    def __init__(self, manager: "_HttpClientLeaseManager", client: httpx.Client) -> None:
        self._manager = manager
        self.client = client
        self._lock = threading.Lock()
        self._released = False

    def release(self) -> None:
        with self._lock:
            if self._released:
                return
            self._released = True
        self._manager._release_lease()


@dataclass(frozen=True)
class LeaseAcquisition:
    """Outcome of requesting a shared HTTP client lease."""

    state: ClientManagerState
    lease: Optional[HttpClientLease]


class _HttpClientLeaseManager:
    """Owns one shared httpx.Client across a single FastAPI lifespan generation."""

    def __init__(self, client: httpx.Client) -> None:
        self._client: Optional[httpx.Client] = client
        self._state: ClientManagerState = ClientManagerState.ACTIVE
        self._active_leases: int = 0
        self._lock = threading.Lock()

    @property
    def state(self) -> ClientManagerState:
        with self._lock:
            return self._state

    @property
    def active_leases(self) -> int:
        with self._lock:
            return self._active_leases

    def try_acquire_lease(self) -> LeaseAcquisition:
        with self._lock:
            if self._state == ClientManagerState.ACTIVE and self._client is not None:
                self._active_leases += 1
                return LeaseAcquisition(
                    state=ClientManagerState.ACTIVE,
                    lease=HttpClientLease(self, self._client),
                )
            return LeaseAcquisition(state=self._state, lease=None)

    def _release_lease(self) -> None:
        client_to_close: Optional[httpx.Client] = None
        with self._lock:
            if self._active_leases > 0:
                self._active_leases -= 1
            if (
                self._state == ClientManagerState.CLOSING
                and self._active_leases == 0
                and self._client is not None
            ):
                client_to_close = self._client
                self._client = None
                self._state = ClientManagerState.CLOSED
        if client_to_close is not None:
            client_to_close.close()

    def begin_shutdown(self) -> bool:
        """Stop granting new leases; close client immediately if idle, else defer to final release."""
        client_to_close: Optional[httpx.Client] = None
        closed_now = False
        with self._lock:
            if self._state == ClientManagerState.CLOSED or self._client is None:
                self._state = ClientManagerState.CLOSED
                self._client = None
                closed_now = True
            elif self._active_leases == 0:
                client_to_close = self._client
                self._client = None
                self._state = ClientManagerState.CLOSED
                closed_now = True
            else:
                self._state = ClientManagerState.CLOSING
                closed_now = False
        if client_to_close is not None:
            client_to_close.close()
        return closed_now


def _create_shared_http_client() -> httpx.Client:
    """Factory creating the generation-scoped shared httpx.Client instance."""
    return httpx.Client()


class _AnalysisPermit:
    """Single-use active analysis permit owned by an executor submission."""

    def __init__(self, controller: "_AnalysisAdmissionController"):
        self._controller = controller
        self._released = False

    @property
    def released(self) -> bool:
        return self._released

    def release(self) -> None:
        if self._released:
            return
        self._released = True
        self._controller._release_slot()


class _WaitTicket:
    """Bounded queue entry for a caller awaiting an active analysis slot."""

    def __init__(self, future: "asyncio.Future[_AnalysisPermit]"):
        self.future = future
        self.state = "QUEUED"  # QUEUED | GRANTED | CANCELLED
        self.permit: Optional[_AnalysisPermit] = None


class _AnalysisAdmissionController:
    """Bounded concurrency gate, wait queue, and executor lifecycle manager.

    Permit release is bound strictly to `concurrent.futures.Future` completion
    via `add_done_callback` -> `loop.call_soon_threadsafe(permit.release)`,
    so HTTP route or asyncio-task cancellation never frees capacity while
    the underlying synchronous callable is still running.
    """

    def __init__(
        self,
        *,
        max_concurrent: int,
        max_waiting: int,
        wait_timeout_seconds: float,
        retry_after_seconds: int,
        shutdown_drain_timeout_seconds: float,
    ):
        self._max_concurrent = max(1, int(max_concurrent))
        self._max_waiting = max(0, int(max_waiting))
        self._wait_timeout_seconds = max(0.0, float(wait_timeout_seconds))
        self._retry_after_seconds = max(1, int(retry_after_seconds))
        self._shutdown_drain_timeout_seconds = max(1.0, float(shutdown_drain_timeout_seconds))

        self._active = 0
        self._shutting_down = False
        self._waiters: Deque[_WaitTicket] = deque()
        self._active_contexts: Dict[str, CancellationContext] = {}
        self._loop: Optional[asyncio.AbstractEventLoop] = None
        self._drained_event: Optional[asyncio.Event] = None
        self._executor = concurrent.futures.ThreadPoolExecutor(
            max_workers=self._max_concurrent,
            thread_name_prefix="zu-ai-analysis",
        )

    @property
    def active_count(self) -> int:
        return self._active

    @property
    def waiting_count(self) -> int:
        return len(self._waiters)

    @property
    def is_shutting_down(self) -> bool:
        return self._shutting_down

    def _ensure_loop(self) -> asyncio.AbstractEventLoop:
        running = asyncio.get_running_loop()
        if self._loop is None:
            self._loop = running
            self._drained_event = asyncio.Event()
        elif self._loop is not running:
            # Test harnesses using multiple sequential loops on the same app instance
            self._loop = running
            self._drained_event = asyncio.Event()
        return running

    def _capacity_503(self, detail: str = "AI analysis service is at capacity; please retry shortly.") -> HTTPException:
        return HTTPException(
            status_code=503,
            detail=detail,
            headers={"Retry-After": str(self._retry_after_seconds)},
        )

    async def acquire(self) -> _AnalysisPermit:
        loop = self._ensure_loop()
        if self._shutting_down:
            raise self._capacity_503("AI analysis service is shutting down.")

        if self._active < self._max_concurrent:
            self._active += 1
            return _AnalysisPermit(self)

        # Explicit zero-capacity check: never create an unbounded queue when max_waiting == 0
        if self._max_waiting == 0 or len(self._waiters) >= self._max_waiting:
            raise self._capacity_503()

        ticket = _WaitTicket(loop.create_future())
        self._waiters.append(ticket)

        try:
            permit = await asyncio.wait_for(ticket.future, timeout=self._wait_timeout_seconds)
            return permit
        except asyncio.TimeoutError as exc:
            if ticket.state == "QUEUED":
                ticket.state = "CANCELLED"
                try:
                    self._waiters.remove(ticket)
                except ValueError:
                    pass
                raise self._capacity_503() from exc
            if ticket.state == "GRANTED" and ticket.permit is not None:
                ticket.permit.release()
            raise self._capacity_503() from exc
        except asyncio.CancelledError:
            if ticket.state == "QUEUED":
                ticket.state = "CANCELLED"
                try:
                    self._waiters.remove(ticket)
                except ValueError:
                    pass
            elif ticket.state == "GRANTED" and ticket.permit is not None:
                ticket.permit.release()
            raise

    async def run_admitted(
        self,
        permit: _AnalysisPermit,
        sync_fn: Callable[[], _T],
        *,
        corr_id: str = "",
        cancellation: Optional[CancellationContext] = None,
        http_request: Optional[Request] = None,
        disconnect_poll_interval: float = 0.25,
        lease: Optional[HttpClientLease] = None,
        client_manager: Optional[_HttpClientLeaseManager] = None,
    ) -> _T:
        loop = self._ensure_loop()
        active_lease = lease
        ctx_key: Optional[str] = None

        def _rollback_before_submit(*, cancel_reason: Optional[str] = None) -> None:
            if ctx_key is not None:
                self._active_contexts.pop(ctx_key, None)
            if cancel_reason is not None and cancellation is not None:
                cancellation.cancel(cancel_reason)
            if active_lease is not None:
                active_lease.release()
            permit.release()

        if cancellation is not None:
            ctx_key = f"{corr_id or 'ctx'}:{id(cancellation)}"
            if self._shutting_down:
                _rollback_before_submit(cancel_reason="server_shutdown")
                raise self._capacity_503("AI analysis service is shutting down.")
            self._active_contexts[ctx_key] = cancellation
        elif self._shutting_down:
            _rollback_before_submit()
            raise self._capacity_503("AI analysis service is shutting down.")

        if active_lease is None and client_manager is not None:
            acq = client_manager.try_acquire_lease()
            if acq.state in (ClientManagerState.CLOSING, ClientManagerState.CLOSED):
                _rollback_before_submit(cancel_reason="server_shutdown")
                raise self._capacity_503("AI analysis service is shutting down.")
            active_lease = acq.lease

        try:
            cf_future = self._executor.submit(sync_fn)
        except Exception:
            _rollback_before_submit()
            raise

        def _finalize_on_loop() -> None:
            if ctx_key is not None:
                self._active_contexts.pop(ctx_key, None)
            permit.release()

        def _on_executor_done(_done: concurrent.futures.Future) -> None:
            # Release HTTP client lease directly in the completing thread so deferred client
            # cleanup never depends on the asyncio event loop remaining open.
            if active_lease is not None:
                active_lease.release()
            try:
                if not loop.is_closed():
                    loop.call_soon_threadsafe(_finalize_on_loop)
            except RuntimeError:
                # Owning event loop closed during final process teardown; no new work can be admitted.
                pass

        cf_future.add_done_callback(_on_executor_done)
        async_fut = asyncio.wrap_future(cf_future, loop=loop)

        monitor_task: Optional[asyncio.Task] = None
        if cancellation is not None and (
            http_request is not None or cancellation.deadline_monotonic is not None
        ):
            async def _monitor_disconnect_and_deadline() -> None:
                while not async_fut.done():
                    if cancellation.is_cancelled():
                        return
                    if http_request is not None:
                        try:
                            if await http_request.is_disconnected():
                                cancellation.cancel("client_disconnected")
                                return
                        except Exception:
                            pass
                    await asyncio.sleep(disconnect_poll_interval)

            monitor_task = asyncio.create_task(_monitor_disconnect_and_deadline())

        try:
            return await asyncio.shield(async_fut)
        except asyncio.CancelledError:
            if cancellation is not None:
                cancellation.cancel("route_cancelled")
            # Client disconnected or HTTP route task was cancelled; the underlying executor
            # thread retains the permit until cf_future actually finishes.
            logger.info(
                f"[FastAPI corr={corr_id}] HTTP caller cancelled/disconnected while executor "
                "analysis remains active; permit retained until worker completion."
            )
            async_fut.add_done_callback(lambda f: f.exception() if not f.cancelled() else None)
            raise
        finally:
            if monitor_task is not None:
                monitor_task.cancel()
                with suppress(asyncio.CancelledError):
                    await monitor_task

    def _release_slot(self) -> None:
        while self._waiters:
            ticket = self._waiters.popleft()
            if ticket.state != "QUEUED" or ticket.future.done():
                continue
            new_permit = _AnalysisPermit(self)
            ticket.state = "GRANTED"
            ticket.permit = new_permit
            ticket.future.set_result(new_permit)
            return

        if self._active > 0:
            self._active -= 1
        if self._shutting_down and self._active == 0 and self._drained_event is not None:
            self._drained_event.set()

    async def shutdown(self) -> None:
        self._ensure_loop()
        self._shutting_down = True

        while self._waiters:
            ticket = self._waiters.popleft()
            if ticket.state == "QUEUED":
                ticket.state = "CANCELLED"
                if not ticket.future.done():
                    ticket.future.set_exception(
                        self._capacity_503("AI analysis service is shutting down.")
                    )

        for ctx in list(self._active_contexts.values()):
            ctx.cancel("server_shutdown")

        if self._active > 0:
            if self._drained_event is None:
                self._drained_event = asyncio.Event()
            try:
                await asyncio.wait_for(
                    self._drained_event.wait(),
                    timeout=self._shutdown_drain_timeout_seconds,
                )
            except asyncio.TimeoutError:
                logger.warning(
                    f"[FastAPI:Shutdown] Drain timeout ({self._shutdown_drain_timeout_seconds}s) "
                    f"expired with {self._active} active executor analysis still running; "
                    "not releasing active permits prematurely."
                )

        # Note: shutdown(wait=False) stops accepting new futures without blocking the ASGI
        # event loop; Python cannot forcibly terminate an already-running OS worker thread.
        # Uvicorn's timeout_graceful_shutdown bounds process exit before OS reclamation.
        self._executor.shutdown(wait=False, cancel_futures=True)


def create_app(
    repository: Optional[AuditRepository] = None,
    checkpoint_db_path: Optional[str] = None,
    config: Optional[Settings] = None,
    service_token: Optional[str] = None,
) -> FastAPI:
    """Creates a configured FastAPI application instance after validating startup invariants."""
    active_config = config or settings
    config_warnings = validate_startup_configuration(active_config, check_definitions_dir=True)
    for warn in config_warnings:
        logger.warning(f"[FastAPI:Startup] {warn}")

    expected_service_token = (
        service_token if service_token is not None else active_config.INTERNAL_SERVICE_TOKEN
    ).strip()

    def _is_valid_service_token(provided: Optional[str]) -> bool:
        if not expected_service_token or not provided:
            return False
        candidate = provided.strip()
        if not candidate:
            return False
        return hmac.compare_digest(candidate.encode("utf-8"), expected_service_token.encode("utf-8"))

    def _require_internal_service_auth(
        x_zu_ai_service_token: Optional[str] = Header(default=None, alias=SERVICE_TOKEN_HEADER),
    ) -> None:
        if not expected_service_token:
            raise HTTPException(
                status_code=503,
                detail="Internal AI service authentication is not configured (ZU_AI_SERVICE_TOKEN missing).",
            )
        if not _is_valid_service_token(x_zu_ai_service_token):
            raise HTTPException(
                status_code=401,
                detail="Unauthorized: missing or invalid internal AI service credential.",
            )

    def _new_admission_controller() -> _AnalysisAdmissionController:
        return _AnalysisAdmissionController(
            max_concurrent=active_config.MAX_CONCURRENT_ANALYSES,
            max_waiting=active_config.MAX_WAITING_ANALYSES,
            wait_timeout_seconds=active_config.ADMISSION_WAIT_TIMEOUT_SECONDS,
            retry_after_seconds=active_config.RETRY_AFTER_SECONDS,
            shutdown_drain_timeout_seconds=active_config.SHUTDOWN_DRAIN_TIMEOUT_SECONDS,
        )

    @asynccontextmanager
    async def _lifespan(_fastapi_app: FastAPI):
        existing_admission = getattr(_fastapi_app.state, "admission_controller", None)
        if existing_admission is None or existing_admission.is_shutting_down:
            gen_admission = _new_admission_controller()
            _fastapi_app.state.admission_controller = gen_admission
        else:
            gen_admission = existing_admission

        gen_client = _create_shared_http_client()
        gen_manager = _HttpClientLeaseManager(gen_client)
        try:
            startup_registry = DeclarativeRegistry(definitions_dir=active_config.DEFINITIONS_DIR)
            frozen_rules = freeze_applicability_rules(startup_registry.get_applicability_rules())
            _fastapi_app.state.applicability_rules = frozen_rules
            _fastapi_app.state.http_client_manager = gen_manager
        except Exception:
            gen_manager.begin_shutdown()
            _fastapi_app.state.applicability_rules = None
            raise

        try:
            yield
        finally:
            gen_manager.begin_shutdown()
            await gen_admission.shutdown()
            if getattr(_fastapi_app.state, "http_client_manager", None) is gen_manager:
                _fastapi_app.state.applicability_rules = None

    app = FastAPI(
        title="ZU-AuditIntel Multi-Agent API",
        version="1.0.0",
        description="Local air-gapped LangGraph multi-agent compliance analysis service for ZU-ISO-System.",
        lifespan=_lifespan,
    )
    app.state.admission_controller = _new_admission_controller()
    app.state.http_client_manager = None
    app.state.applicability_rules = None
    app.add_middleware(
        CORSMiddleware,
        allow_origins=["http://localhost:5173", "http://127.0.0.1:5173", "http://localhost:5000", "http://127.0.0.1:5000"],
        allow_methods=["GET", "POST"],
        allow_headers=["*"],
        expose_headers=["X-Correlation-ID"],
    )
    app.add_middleware(
        RequestBodyLimitMiddleware,
        max_body_bytes=active_config.MAX_REQUEST_BODY_BYTES,
    )

    class _CorrelationIdMiddleware:
        """Pure ASGI correlation-ID middleware preserving raw receive() for disconnect polling."""

        def __init__(self, asgi_app):
            self.asgi_app = asgi_app

        async def __call__(self, scope, receive, send):
            if scope.get("type") != "http":
                await self.asgi_app(scope, receive, send)
                return

            incoming = ""
            for name, value in scope.get("headers", []):
                if name.lower() == b"x-correlation-id":
                    incoming = value.decode("latin-1", errors="ignore").strip()[:128]
                    break
            corr_id = incoming or f"CORR-{uuid.uuid4().hex[:12]}"
            scope.setdefault("state", {})["correlation_id"] = corr_id

            async def _send_with_corr(message):
                if message.get("type") == "http.response.start":
                    effective_corr = str(scope.get("state", {}).get("correlation_id", corr_id))
                    headers = [
                        (k, v)
                        for (k, v) in message.get("headers", [])
                        if k.lower() != b"x-correlation-id"
                    ]
                    headers.append((b"x-correlation-id", effective_corr.encode("latin-1")))
                    message = {**message, "headers": headers}
                await send(message)

            await self.asgi_app(scope, receive, _send_with_corr)

    app.add_middleware(_CorrelationIdMiddleware)

    def _get_repository() -> AuditRepository:
        if repository is not None:
            return repository
        db_mgr = DatabaseManager(db_path=active_config.DATABASE_PATH)
        return AuditRepository(manager=db_mgr)

    def _build_orchestrator(
        model_override: Optional[str] = None,
        *,
        persist_session: bool = True,
        cancellation: Optional[CancellationContext] = None,
        applicability_rules: Optional[Sequence[Mapping[str, Any]]] = None,
        http_client: Optional[httpx.Client] = None,
    ) -> LeadOrchestratorAgent:
        active_model = model_override or os.environ.get("ZU_LOCAL_MODEL") or active_config.LOCAL_MODEL_NAME
        if not active_model or not active_model.strip():
            raise HTTPException(status_code=422, detail="model_override / LOCAL_MODEL_NAME must be non-empty.")
        ollama_host = settings.OLLAMA_HOST if config is None else active_config.OLLAMA_HOST
        engine = LocalInferenceEngine(
            model_name=active_model.strip(),
            host=ollama_host,
            cancellation=cancellation,
            http_client=http_client,
        )
        checkpointer = (
            create_sqlite_checkpointer(db_path=checkpoint_db_path)
            if persist_session
            else MemorySaver()
        )
        # Graph-level repository writes are disabled; server.py owns the final atomic bundle commit.
        try:
            return LeadOrchestratorAgent(
                repository=None,
                inference_engine=engine,
                checkpointer=checkpointer,
                max_retries=active_config.MAX_CRITIC_RETRIES,
                persist_traces=False,
                cancellation=cancellation,
                applicability_rules=applicability_rules,
            )
        except BaseException:
            close_checkpointer(checkpointer)
            raise

    @contextmanager
    def _orchestrator_scope(
        model_override: Optional[str] = None,
        *,
        persist_session: bool = True,
        cancellation: Optional[CancellationContext] = None,
        applicability_rules: Optional[Sequence[Mapping[str, Any]]] = None,
        http_client: Optional[httpx.Client] = None,
    ):
        orchestrator = _build_orchestrator(
            model_override,
            persist_session=persist_session,
            cancellation=cancellation,
            applicability_rules=applicability_rules,
            http_client=http_client,
        )
        try:
            yield orchestrator
        finally:
            orchestrator.close()

    def _probe_inference_health(
        http_request: Request,
        active_model: str,
        ollama_host: str,
    ) -> Tuple[Optional[Any], ClientManagerState]:
        """Runs engine health check using the active lifespan HTTP lease or uninitialized fallback."""
        manager = getattr(http_request.app.state, "http_client_manager", None)
        if manager is None:
            engine = LocalInferenceEngine(model_name=active_model, host=ollama_host)
            return engine.check_health(force_refresh=True), ClientManagerState.NOT_INITIALIZED

        acq = manager.try_acquire_lease()
        if acq.state != ClientManagerState.ACTIVE or acq.lease is None:
            return None, acq.state
        try:
            engine = LocalInferenceEngine(
                model_name=active_model,
                host=ollama_host,
                http_client=acq.lease.client,
            )
            return engine.check_health(force_refresh=True), ClientManagerState.ACTIVE
        finally:
            acq.lease.release()

    async def _submit_admitted_analysis(
        *,
        http_request: Request,
        cancel_ctx: CancellationContext,
        corr_id: str,
        worker_factory: Callable[
            [Optional[Sequence[Mapping[str, Any]]], Optional[httpx.Client]],
            Callable[[], _T],
        ],
    ) -> _T:
        """Captures coherent generation state in route scope, acquires permit + lease, and submits."""
        req_admission: _AnalysisAdmissionController = http_request.app.state.admission_controller
        req_client_manager: Optional[_HttpClientLeaseManager] = getattr(
            http_request.app.state, "http_client_manager", None
        )
        req_rules_snapshot: Optional[Sequence[Mapping[str, Any]]] = getattr(
            http_request.app.state, "applicability_rules", None
        )

        try:
            permit = await req_admission.acquire()
            req_lease: Optional[HttpClientLease] = None
            handed_off = False
            try:
                if req_client_manager is not None:
                    acq = req_client_manager.try_acquire_lease()
                    if acq.state in (ClientManagerState.CLOSING, ClientManagerState.CLOSED):
                        cancel_ctx.cancel("server_shutdown")
                        raise req_admission._capacity_503("AI analysis service is shutting down.")
                    req_lease = acq.lease
                if req_admission.is_shutting_down:
                    cancel_ctx.cancel("server_shutdown")
                    raise req_admission._capacity_503("AI analysis service is shutting down.")

                req_http_client: Optional[httpx.Client] = (
                    req_lease.client if req_lease is not None else None
                )
                worker_fn = worker_factory(req_rules_snapshot, req_http_client)

                handed_off = True
                return await req_admission.run_admitted(
                    permit,
                    worker_fn,
                    corr_id=corr_id,
                    cancellation=cancel_ctx,
                    http_request=http_request,
                    disconnect_poll_interval=active_config.DISCONNECT_POLL_INTERVAL_SECONDS,
                    lease=req_lease,
                )
            except BaseException:
                if not handed_off:
                    if req_lease is not None:
                        req_lease.release()
                    permit.release()
                raise
        except AnalysisCancelledError as exc:
            status_code = 504 if exc.reason == "request_timeout" else 503
            raise HTTPException(
                status_code=status_code,
                detail=f"AI analysis cancelled ({exc.reason}).",
            ) from exc

    @app.get("/health", response_model=HealthResponse)
    def health_check(
        http_request: Request,
        model_override: Optional[str] = None,
        x_zu_ai_service_token: Optional[str] = Header(default=None, alias=SERVICE_TOKEN_HEADER),
    ) -> HealthResponse:
        corr_id = getattr(http_request.state, "correlation_id", None)
        if not _is_valid_service_token(x_zu_ai_service_token):
            # Minimal liveness probe for unauthenticated loopback callers;
            # never disclose model tags, Ollama host, warnings, or internal error details.
            return HealthResponse(
                status="healthy",
                correlation_id=corr_id,
                process_healthy=True,
                service_ready=True,
                advisory_only=True,
                air_gapped=(active_config.ENABLE_CLOUD_API is False),
            )

        active_model = model_override or os.environ.get("ZU_LOCAL_MODEL") or active_config.LOCAL_MODEL_NAME
        # Also honor monkeypatched settings.OLLAMA_HOST in tests or active_config override
        ollama_host = settings.OLLAMA_HOST if config is None else active_config.OLLAMA_HOST
        health, _mgr_state = _probe_inference_health(http_request, active_model, ollama_host)
        if health is None:
            return HealthResponse(
                status="shutting_down",
                correlation_id=corr_id,
                process_healthy=True,
                service_ready=False,
                inference_ready=False,
                advisory_only=True,
                air_gapped=(active_config.ENABLE_CLOUD_API is False),
                multi_agent_enabled=active_config.MULTI_AGENT_ENABLED,
                configured_model=active_model,
                ollama_host=ollama_host,
                configuration_warnings=config_warnings,
                error_message="AI analysis service is shutting down.",
            )
        inference_ready = bool(health.is_connected and health.is_model_ready)
        return HealthResponse(
            status="healthy",
            correlation_id=corr_id,
            process_healthy=True,
            service_ready=True,
            inference_ready=inference_ready,
            advisory_only=True,
            air_gapped=(active_config.ENABLE_CLOUD_API is False),
            multi_agent_enabled=active_config.MULTI_AGENT_ENABLED,
            configured_model=active_model,
            ollama_host=health.host,
            ollama_connected=health.is_connected,
            ollama_model_ready=health.is_model_ready,
            available_models=health.available_models,
            configuration_warnings=config_warnings,
            error_message=health.error_message,
        )

    @app.get(
        "/ready",
        response_model=ReadinessResponse,
        dependencies=[Depends(_require_internal_service_auth)],
    )
    def readiness_check(
        http_request: Request,
        require_inference: bool = False,
        model_override: Optional[str] = None,
    ) -> ReadinessResponse:
        corr_id = getattr(http_request.state, "correlation_id", None)
        manager = getattr(http_request.app.state, "http_client_manager", None)
        if manager is not None and manager.state in (
            ClientManagerState.CLOSING,
            ClientManagerState.CLOSED,
        ):
            raise HTTPException(
                status_code=503,
                detail="AI analysis service is shutting down.",
            )

        try:
            runtime_warnings = validate_startup_configuration(active_config, check_definitions_dir=True)
        except ConfigurationError as exc:
            raise HTTPException(status_code=503, detail=f"Configuration invalid: {exc}") from exc

        db_ready = False
        try:
            repo = _get_repository()
            with closing(repo.db.get_connection()) as conn:
                conn.execute("SELECT 1;").fetchone()
            db_ready = True
        except Exception as exc:
            raise HTTPException(status_code=503, detail=f"Local SQLite repository unavailable: {exc}") from exc

        active_model = model_override or os.environ.get("ZU_LOCAL_MODEL") or active_config.LOCAL_MODEL_NAME
        ollama_host = settings.OLLAMA_HOST if config is None else active_config.OLLAMA_HOST
        health, _mgr_state = _probe_inference_health(http_request, active_model, ollama_host)
        if health is None:
            raise HTTPException(
                status_code=503,
                detail="AI analysis service is shutting down.",
            )
        inference_ready = bool(health.is_connected and health.is_model_ready)

        if require_inference and not inference_ready:
            raise HTTPException(
                status_code=503,
                detail=health.error_message or f"Configured Ollama model '{active_model}' is not ready.",
            )

        return ReadinessResponse(
            status="ready" if inference_ready else "degraded_no_inference",
            correlation_id=corr_id,
            service_ready=db_ready,
            db_ready=db_ready,
            inference_ready=inference_ready,
            configured_model=active_model,
            ollama_host=health.host,
            available_models=health.available_models,
            configuration_warnings=runtime_warnings,
            error_message=health.error_message,
        )

    @app.post(
        "/api/v1/analyze-item",
        response_model=AnalyzeItemResponse,
        dependencies=[Depends(_require_internal_service_auth)],
    )
    async def analyze_item(
        request: AnalyzeItemRequest,
        http_request: Request,
        x_correlation_id: Optional[str] = Header(default=None, alias="X-Correlation-ID"),
    ) -> AnalyzeItemResponse:
        corr_id = (
            (x_correlation_id or "").strip()[:128]
            or (request.correlation_id or "").strip()[:128]
            or getattr(http_request.state, "correlation_id", None)
            or f"CORR-{uuid.uuid4().hex[:12]}"
        )
        http_request.state.correlation_id = corr_id
        _validate_request_collection_limits(
            item_count=1,
            evidence_count=len(request.evidences),
            config=active_config,
        )

        cancel_ctx = CancellationContext(
            correlation_id=corr_id,
            session_id=request.session_id,
            deadline_monotonic=time.monotonic() + float(active_config.ANALYSIS_REQUEST_TIMEOUT_SECONDS),
        )

        extraction_limits = ExtractionLimits.from_settings(
            active_config,
            max_payload_bytes=active_config.MAX_EVIDENCE_PAYLOAD_BYTES,
        )

        def _build_item_worker(
            rules_snapshot: Optional[Sequence[Mapping[str, Any]]],
            http_client: Optional[httpx.Client],
        ) -> Callable[[], AnalyzeItemResponse]:
            def _execute_item() -> AnalyzeItemResponse:
                created_thread_ids: List[str] = []
                cancel_ctx.raise_if_cancelled()
                try:
                    manifest, locators, _, extraction_warnings = _build_manifest_and_locators(
                        request.session_id,
                        request.evidences,
                        max_payload_bytes=active_config.MAX_EVIDENCE_PAYLOAD_BYTES,
                        max_cumulative_bytes=active_config.MAX_CUMULATIVE_EVIDENCE_BYTES,
                        cancellation=cancel_ctx,
                        limits=extraction_limits,
                        fail_on_extraction_limit=True,
                    )
                except ExtractionLimitExceededError as exc:
                    raise HTTPException(
                        status_code=422,
                        detail={
                            "reason_code": exc.reason_code,
                            "message": str(exc),
                            "limit_name": exc.limit_name,
                            "observed_value": exc.observed_value,
                            "max_allowed": exc.max_allowed,
                            "document_id": exc.document_id,
                            "filename": exc.filename,
                        },
                    ) from exc
                except DocumentIdentityConflictError as exc:
                    raise HTTPException(
                        status_code=422,
                        detail={
                            "reason_code": exc.reason_code,
                            "message": str(exc),
                            "document_id": exc.document_id,
                            "filename": exc.filename,
                        },
                    ) from exc
                except IngestionError as exc:
                    raise HTTPException(
                        status_code=422,
                        detail={
                            "reason_code": "EXTRACTION_FAILED",
                            "message": str(exc),
                        },
                    ) from exc

                with _orchestrator_scope(
                    request.model_override,
                    persist_session=request.persist_session,
                    cancellation=cancel_ctx,
                    applicability_rules=rules_snapshot,
                    http_client=http_client,
                ) as orchestrator:
                    try:
                        cancel_ctx.raise_if_cancelled()
                        criterion = _to_criterion(request.criterion)
                        tid = f"{request.session_id}_{criterion.criterion_id}_{uuid.uuid4().hex[:6]}"
                        created_thread_ids.append(tid)

                        finding, traces = orchestrator.orchestrate_item(
                            session_id=request.session_id,
                            criterion=criterion,
                            dossier_manifest=manifest,
                            all_locators=locators,
                            thread_id=tid,
                        )

                        if not cancel_ctx.try_begin_commit():
                            cancel_ctx.raise_if_cancelled()

                        if request.persist_session:
                            api_repo = _get_repository()
                            session_record = _build_session_record(
                                request.session_id,
                                "HEALTH_CENTER",
                                manifest,
                            )
                            try:
                                api_repo.save_completed_session_bundle(
                                    session_record,
                                    manifest,
                                    locators,
                                    [finding],
                                    traces,
                                )
                            except Exception:
                                cancel_ctx.mark_failed(during_persistence=True)
                                raise

                        cancel_ctx.mark_committed(persisted=request.persist_session)
                    except AnalysisCancelledError:
                        if request.persist_session:
                            _cleanup_cancelled_or_failed_checkpoints(
                                orchestrator.checkpointer,
                                created_thread_ids,
                                cancel_ctx,
                            )
                        raise
                    except Exception:
                        cancel_ctx.mark_failed(during_persistence=False)
                        if request.persist_session:
                            _cleanup_cancelled_or_failed_checkpoints(
                                orchestrator.checkpointer,
                                created_thread_ids,
                                cancel_ctx,
                            )
                        raise

                epistemic_summary = _aggregate_epistemic([finding])
                trace_dtos, used_models, degraded, used_llm, exec_status = _summarize_traces(
                    traces,
                    epistemic_summary.agent_errors,
                )
                logger.info(
                    f"[FastAPI corr={corr_id}] Completed analyze-item session={request.session_id} "
                    f"status={exec_status} used_llm={used_llm} warnings={len(extraction_warnings)}"
                )
                return AnalyzeItemResponse(
                    session_id=request.session_id,
                    correlation_id=corr_id,
                    advisory_only=True,
                    degraded_mode=degraded,
                    used_llm_inference=used_llm,
                    execution_status=exec_status,
                    used_model_names=used_models,
                    finding=finding,
                    epistemic_summary=epistemic_summary,
                    agent_errors_count=len(epistemic_summary.agent_errors),
                    agent_errors=epistemic_summary.agent_errors,
                    extraction_warnings=extraction_warnings,
                    traces=trace_dtos,
                )

            return _execute_item

        return await _submit_admitted_analysis(
            http_request=http_request,
            cancel_ctx=cancel_ctx,
            corr_id=corr_id,
            worker_factory=_build_item_worker,
        )

    @app.post(
        "/api/v1/analyze-audit",
        response_model=AnalyzeAuditResponse,
        dependencies=[Depends(_require_internal_service_auth)],
    )
    async def analyze_audit(
        request: AnalyzeAuditRequest,
        http_request: Request,
        x_correlation_id: Optional[str] = Header(default=None, alias="X-Correlation-ID"),
    ) -> AnalyzeAuditResponse:
        corr_id = (
            (x_correlation_id or "").strip()[:128]
            or (request.correlation_id or "").strip()[:128]
            or getattr(http_request.state, "correlation_id", None)
            or f"CORR-{uuid.uuid4().hex[:12]}"
        )
        http_request.state.correlation_id = corr_id
        _validate_request_collection_limits(
            item_count=len(request.items),
            evidence_count=len(request.evidences),
            config=active_config,
        )

        if not request.items:
            raise HTTPException(status_code=422, detail="At least one checklist item is required.")

        cancel_ctx = CancellationContext(
            correlation_id=corr_id,
            session_id=request.session_id,
            deadline_monotonic=time.monotonic() + float(active_config.ANALYSIS_REQUEST_TIMEOUT_SECONDS),
        )

        extraction_limits = ExtractionLimits.from_settings(
            active_config,
            max_payload_bytes=active_config.MAX_EVIDENCE_PAYLOAD_BYTES,
        )

        def _build_audit_worker(
            rules_snapshot: Optional[Sequence[Mapping[str, Any]]],
            http_client: Optional[httpx.Client],
        ) -> Callable[[], AnalyzeAuditResponse]:
            def _execute_audit() -> AnalyzeAuditResponse:
                created_thread_ids: List[str] = []
                cancel_ctx.raise_if_cancelled()
                manifest, locators, evaluated_version_ids, extraction_warnings = _build_manifest_and_locators(
                    request.session_id,
                    request.evidences,
                    max_payload_bytes=active_config.MAX_EVIDENCE_PAYLOAD_BYTES,
                    max_cumulative_bytes=active_config.MAX_CUMULATIVE_EVIDENCE_BYTES,
                    cancellation=cancel_ctx,
                    limits=extraction_limits,
                    fail_on_extraction_limit=False,
                )
                with _orchestrator_scope(
                    request.model_override,
                    persist_session=request.persist_session,
                    cancellation=cancel_ctx,
                    applicability_rules=rules_snapshot,
                    http_client=http_client,
                ) as orchestrator:
                    try:
                        cancel_ctx.raise_if_cancelled()
                        for ev_ver in request.evidence_version_ids:
                            if ev_ver and ev_ver not in evaluated_version_ids:
                                evaluated_version_ids.append(ev_ver)

                        findings: List[AuditFinding] = []
                        all_traces: List[AgentTraceEntry] = []
                        batch_run_id = uuid.uuid4().hex[:6]

                        for item in request.items:
                            cancel_ctx.raise_if_cancelled()
                            criterion = _to_criterion(item)
                            tid = f"{request.session_id}_{criterion.criterion_id}_{batch_run_id}"
                            created_thread_ids.append(tid)
                            try:
                                finding, item_traces = orchestrator.orchestrate_item(
                                    session_id=request.session_id,
                                    criterion=criterion,
                                    dossier_manifest=manifest,
                                    all_locators=locators,
                                    thread_id=tid,
                                )
                                findings.append(finding)
                                all_traces.extend(item_traces)
                            except AnalysisCancelledError:
                                raise
                            except Exception as exc:
                                err_msg = f"Failed to analyze item {criterion.item_code}: {exc}"
                                logger.error(f"[FastAPI corr={corr_id}] {err_msg}")
                                all_traces.append(
                                    AgentTraceEntry(
                                        session_id=request.session_id,
                                        criterion_id=criterion.criterion_id,
                                        agent_role=AgentRole.LEAD_ORCHESTRATOR,
                                        status=AgentStatus.ERROR,
                                        model_name="AGENT_ERROR_GUARD",
                                        execution_time_ms=0.0,
                                        input_summary=f"Criterion: {criterion.item_code}",
                                        output_summary=err_msg[:300],
                                        critic_verdict=CriticVerdict.REJECTED_AGENT_ERROR,
                                        critic_notes=err_msg,
                                    )
                                )
                                findings.append(
                                    AuditFinding(
                                        finding_id=f"FND-{criterion.criterion_id}-{request.session_id[:8]}",
                                        session_id=request.session_id,
                                        criterion_id=criterion.criterion_id,
                                        item_code=criterion.item_code,
                                        criteria_text=criterion.criteria_text_verbatim,
                                        clause_reference=criterion.clause_reference,
                                        conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
                                        summary_ar=f"تعذر إتمام التقييم التلقائي للبند ({criterion.item_code})؛ يتطلب مراجعة المدقق البشري.",
                                        review_state=HumanReviewState.PROPOSED_BY_SYSTEM,
                                        advisory_only=True,
                                        epistemic_breakdown=EpistemicBreakdown(agent_errors=[err_msg]),
                                    )
                                )

                        if not cancel_ctx.try_begin_commit():
                            cancel_ctx.raise_if_cancelled()

                        if request.persist_session:
                            api_repo = _get_repository()
                            session_record = _build_session_record(
                                request.session_id,
                                request.entity_code,
                                manifest,
                            )
                            try:
                                api_repo.save_completed_session_bundle(
                                    session_record,
                                    manifest,
                                    locators,
                                    findings,
                                    all_traces,
                                )
                            except Exception:
                                cancel_ctx.mark_failed(during_persistence=True)
                                raise

                        cancel_ctx.mark_committed(persisted=request.persist_session)
                    except AnalysisCancelledError:
                        if request.persist_session:
                            _cleanup_cancelled_or_failed_checkpoints(
                                orchestrator.checkpointer,
                                created_thread_ids,
                                cancel_ctx,
                            )
                        raise
                    except Exception:
                        cancel_ctx.mark_failed(during_persistence=False)
                        if request.persist_session:
                            _cleanup_cancelled_or_failed_checkpoints(
                                orchestrator.checkpointer,
                                created_thread_ids,
                                cancel_ctx,
                            )
                        raise

                summary_counts: Dict[str, int] = {}
                for f in findings:
                    key = f.conclusion_category.value
                    summary_counts[key] = summary_counts.get(key, 0) + 1

                epistemic_summary = _aggregate_epistemic(findings)
                trace_dtos, used_models, degraded, used_llm, exec_status = _summarize_traces(
                    all_traces,
                    epistemic_summary.agent_errors,
                )
                logger.info(
                    f"[FastAPI corr={corr_id}] Completed analyze-audit session={request.session_id} "
                    f"entity={request.entity_code} items={len(findings)} status={exec_status} "
                    f"degraded={degraded} used_llm={used_llm} errors={len(epistemic_summary.agent_errors)} "
                    f"warnings={len(extraction_warnings)}"
                )

                return AnalyzeAuditResponse(
                    session_id=request.session_id,
                    audit_id=request.audit_id,
                    correlation_id=corr_id,
                    entity_code=request.entity_code,
                    standard_code=request.standard_code,
                    scope_snapshot_sha256=request.scope_snapshot_sha256,
                    advisory_only=True,
                    degraded_mode=degraded,
                    used_llm_inference=used_llm,
                    execution_status=exec_status,
                    used_model_names=used_models,
                    findings_count=len(findings),
                    summary_by_category=summary_counts,
                    findings=findings,
                    epistemic_summary=epistemic_summary,
                    agent_errors_count=len(epistemic_summary.agent_errors),
                    agent_errors=epistemic_summary.agent_errors,
                    evaluated_evidence_version_ids=evaluated_version_ids,
                    extraction_warnings=extraction_warnings,
                    traces_count=len(trace_dtos),
                    traces=trace_dtos,
                )

            return _execute_audit

        return await _submit_admitted_analysis(
            http_request=http_request,
            cancel_ctx=cancel_ctx,
            corr_id=corr_id,
            worker_factory=_build_audit_worker,
        )

    return app


def main(argv: Optional[List[str]] = None) -> int:
    """Validated loopback startup entrypoint for the ZU-AuditIntel FastAPI service."""
    parser = argparse.ArgumentParser(description="ZU-AuditIntel Local Multi-Agent FastAPI Service")
    parser.add_argument("--host", default=None, help="Loopback host to bind (default: ZU_API_HOST / 127.0.0.1)")
    parser.add_argument("--port", type=int, default=None, help="Port to bind (default: ZU_API_PORT / 8001)")
    parser.add_argument("--check-config", action="store_true", help="Validate startup configuration and exit")
    args = parser.parse_args(argv)

    cfg = reload_settings_from_env()
    if args.host is not None:
        cfg = cfg.model_copy(update={"API_HOST": args.host})
    if args.port is not None:
        cfg = cfg.model_copy(update={"API_PORT": args.port})

    try:
        warnings = validate_startup_configuration(
            cfg,
            check_definitions_dir=True,
            require_service_token=True,
        )
    except ConfigurationError as exc:
        logger.error(f"[Startup] Configuration validation failed: {exc}")
        return 2

    for warn in warnings:
        logger.warning(f"[Startup] {warn}")

    if args.check_config:
        logger.info(
            f"[Startup] Configuration OK (host={cfg.API_HOST}, port={cfg.API_PORT}, "
            f"ollama={cfg.OLLAMA_HOST}, model={cfg.LOCAL_MODEL_NAME})"
        )
        return 0

    application = create_app(config=cfg)
    uvicorn.run(
        application,
        host=cfg.API_HOST,
        port=cfg.API_PORT,
        log_level=cfg.LOG_LEVEL.lower(),
        timeout_graceful_shutdown=int(math.ceil(cfg.SHUTDOWN_DRAIN_TIMEOUT_SECONDS)),
    )
    return 0


# Note: Module-level `app = create_app()` is intentionally NOT exported so an external
# ASGI launcher (e.g. `uvicorn src.api.server:app --host 0.0.0.0`) cannot bypass
# `main()`'s loopback host-binding and service-token validation. Launch via `python -m src.api`.
