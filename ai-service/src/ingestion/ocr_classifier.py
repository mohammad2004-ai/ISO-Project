import re
import zlib
from pathlib import Path
from typing import Any, Optional, Tuple, Union
import pymupdf

from src.core.cancellation import AnalysisCancelledError
from src.core.exceptions import ExtractionLimitExceededError
from src.core.extraction_limits import ExtractionLimits
from src.core.state_types import IntakeExtractionStatus

_STREAM_RE = re.compile(rb"stream[\r\n]+([\s\S]*?)[\r\n]+endstream")
_DECOMPRESS_CHUNK = 65536


def _stream_has_text_operators(
    compressed_bytes: bytes,
    *,
    per_stream_cap: int,
    remaining_total: int,
) -> tuple[bool, int, bool]:
    """Bounded diagnostic stream decompression without max_length=0 or unbounded flush().

    Returns (has_text_ops, bytes_decompressed, hit_cap).
    """
    stream_budget = min(per_stream_cap, remaining_total)
    if stream_budget <= 0:
        return False, 0, True

    dec = zlib.decompressobj()
    decompressed_total = 0
    has_text = False
    hit_cap = False

    # Feed compressed input in bounded chunks and bound decompressed output.
    pos = 0
    chunk_size = _DECOMPRESS_CHUNK
    while pos < len(compressed_bytes) and not dec.eof:
        piece = compressed_bytes[pos : pos + chunk_size]
        pos += len(piece)
        pending = piece
        while pending and not dec.eof:
            step_cap = min(_DECOMPRESS_CHUNK, stream_budget - decompressed_total)
            if step_cap <= 0:
                hit_cap = True
                break
            out = dec.decompress(pending, max_length=step_cap)
            if out:
                decompressed_total += len(out)
                if not has_text and (b"Tj" in out or b"TJ" in out or b"BT" in out):
                    has_text = True
            next_pending = dec.unconsumed_tail
            if not next_pending:
                break
            if not out and len(next_pending) >= len(pending):
                break
            pending = next_pending
        if hit_cap:
            break

    return has_text, decompressed_total, hit_cap


def classify_pdf_text_capability(
    file_path: Union[str, Path],
    limits: Optional[ExtractionLimits] = None,
    cancellation: Optional[Any] = None,
    document_id: Optional[str] = None,
) -> Tuple[bool, int, int, IntakeExtractionStatus, str]:
    """Analyzes a PDF file to determine whether it contains native searchable text or requires OCR.

    Enforces raw file size and PDF page limits before scanning streams or page text,
    exits classification early once native searchable text threshold (>20 chars) is reached,
    and treats byte-level stream heuristics as best-effort diagnostic metadata.
    """
    p = Path(file_path)
    if not p.is_file():
        raise FileNotFoundError(f"PDF not found: {file_path}")

    if cancellation is not None:
        cancellation.raise_if_cancelled()

    active_limits = limits or ExtractionLimits()
    file_size = p.stat().st_size
    if file_size > active_limits.max_payload_bytes:
        raise ExtractionLimitExceededError(
            "EXTRACTION_LIMIT_PDF_FILE_SIZE",
            f"PDF '{p.name}' size ({file_size} bytes) exceeds limit ({active_limits.max_payload_bytes} bytes).",
            limit_name="MAX_EVIDENCE_PAYLOAD_BYTES",
            observed_value=file_size,
            max_allowed=active_limits.max_payload_bytes,
            document_id=document_id,
            filename=p.name,
        )

    # Step 1: Preflight page count + early-exit PyMuPDF text classification before stream scan
    total_chars = 0
    page_count = 0
    doc = None
    try:
        doc = pymupdf.open(str(p))
        page_count = len(doc)
        if page_count > active_limits.max_pdf_pages:
            raise ExtractionLimitExceededError(
                "EXTRACTION_LIMIT_PDF_PAGES",
                f"PDF '{p.name}' has {page_count} pages; maximum is {active_limits.max_pdf_pages}.",
                limit_name="MAX_PDF_PAGES_PER_DOCUMENT",
                observed_value=page_count,
                max_allowed=active_limits.max_pdf_pages,
                document_id=document_id,
                filename=p.name,
            )
        for page in doc:
            if cancellation is not None:
                cancellation.raise_if_cancelled()
            txt = page.get_text("text")
            total_chars += len(txt.strip())
            if total_chars > 20:
                break
    except (AnalysisCancelledError, ExtractionLimitExceededError):
        raise
    except Exception as e:
        return False, 0, 0, IntakeExtractionStatus.EXTRACTION_FAILED, f"PyMuPDF error: {e}"
    finally:
        if doc is not None:
            doc.close()

    # Step 2: Best-effort bounded diagnostic byte-level stream heuristic (non-fatal)
    total_streams = 0
    text_streams = 0
    try:
        with open(p, "rb") as f:
            data = f.read(active_limits.max_payload_bytes + 1)
        if len(data) <= active_limits.max_payload_bytes:
            cumulative_decompressed = 0
            for match in _STREAM_RE.finditer(data):
                total_streams += 1
                if cancellation is not None and total_streams % 100 == 1:
                    cancellation.raise_if_cancelled()
                if total_streams > active_limits.max_pdf_streams_inspected:
                    total_streams = active_limits.max_pdf_streams_inspected
                    break
                remaining_total = active_limits.max_pdf_total_decompressed_bytes - cumulative_decompressed
                if remaining_total <= 0:
                    break
                try:
                    has_ops, used_bytes, _ = _stream_has_text_operators(
                        match.group(1),
                        per_stream_cap=active_limits.max_pdf_stream_decompressed_bytes,
                        remaining_total=remaining_total,
                    )
                    cumulative_decompressed += used_bytes
                    if has_ops:
                        text_streams += 1
                except Exception:
                    pass
    except AnalysisCancelledError:
        raise
    except Exception:
        # Diagnostic heuristic failures must never abort OCR classification
        pass

    if total_chars > 20:
        is_searchable = True
        status = IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED
        rationale = f"ملف PDF قابل للبحث نصياً (تم رصد {total_chars} حرفاً على الأقل عبر {page_count} صفحة)"
    else:
        is_searchable = False
        status = IntakeExtractionStatus.OCR_REQUIRED
        rationale = "ملف PDF ممسوح ضوئياً كصورة نقطية (0 محتوى نصي رقمي) - يتطلب معالجة OCR"

    return is_searchable, total_streams, text_streams, status, rationale
