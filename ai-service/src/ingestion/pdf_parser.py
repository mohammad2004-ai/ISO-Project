from pathlib import Path
from typing import Any, List, Optional, Tuple, Union
import pymupdf

from src.core.cancellation import AnalysisCancelledError
from src.core.exceptions import ExtractionLimitExceededError, IngestionError
from src.core.extraction_limits import ExtractionLimits
from src.core.models import SourceLocator
from src.core.normalization import normalize_arabic_for_search
from src.core.state_types import IntakeExtractionStatus
from src.ingestion.hasher import compute_file_sha256
from src.ingestion.ocr_classifier import classify_pdf_text_capability


def parse_pdf_file(
    file_path: Union[str, Path],
    document_id: Optional[str] = None,
    cancellation: Optional[Any] = None,
    limits: Optional[ExtractionLimits] = None,
) -> Tuple[List[SourceLocator], int, int, str, IntakeExtractionStatus, str]:
    """Parses a PDF document, extracting native text blocks within configured bounds.

    Note: PyMuPDF allocates the block list for a single page inside page.get_text("blocks")
    before Python inspects its length; page and block limits bound total work across pages.
    """
    p = Path(file_path)
    if not p.is_file():
        raise FileNotFoundError(f"PDF file not found: {file_path}")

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

    file_hash = compute_file_sha256(p)
    doc_id = document_id or f"PDF-{file_hash[:12]}"

    is_searchable, _total_streams, _text_streams, intake_status, rationale = classify_pdf_text_capability(
        p,
        limits=active_limits,
        cancellation=cancellation,
        document_id=doc_id,
    )

    if intake_status == IntakeExtractionStatus.EXTRACTION_FAILED:
        raise IngestionError(f"فشل في فتح ملف PDF '{p.name}': {rationale}")

    if not is_searchable or intake_status == IntakeExtractionStatus.OCR_REQUIRED:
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
                    document_id=doc_id,
                    filename=p.name,
                )
        except (AnalysisCancelledError, ExtractionLimitExceededError):
            raise
        except Exception:
            page_count = 1
        finally:
            if doc is not None:
                doc.close()
        return [], page_count, 0, file_hash, IntakeExtractionStatus.OCR_REQUIRED, rationale

    try:
        doc = pymupdf.open(str(p))
    except Exception as e:
        raise IngestionError(f"فشل في فتح ملف PDF '{p.name}': {e}") from e

    locators: List[SourceLocator] = []
    total_blocks = 0
    inspected_blocks = 0
    total_chars = 0
    try:
        page_count = len(doc)
        if page_count > active_limits.max_pdf_pages:
            raise ExtractionLimitExceededError(
                "EXTRACTION_LIMIT_PDF_PAGES",
                f"PDF '{p.name}' has {page_count} pages; maximum is {active_limits.max_pdf_pages}.",
                limit_name="MAX_PDF_PAGES_PER_DOCUMENT",
                observed_value=page_count,
                max_allowed=active_limits.max_pdf_pages,
                document_id=doc_id,
                filename=p.name,
            )

        for page in doc:
            if cancellation is not None:
                cancellation.raise_if_cancelled()
            page_num = page.number + 1  # 1-indexed page number
            # Extract blocks: (x0, y0, x1, y1, text, block_no, block_type)
            blocks = page.get_text("blocks")
            for b_idx, block in enumerate(blocks):
                inspected_blocks += 1
                if inspected_blocks > active_limits.max_pdf_blocks:
                    raise ExtractionLimitExceededError(
                        "EXTRACTION_LIMIT_PDF_BLOCKS",
                        f"PDF '{p.name}' exceeds block limit ({active_limits.max_pdf_blocks}).",
                        limit_name="MAX_PDF_BLOCKS_PER_DOCUMENT",
                        observed_value=inspected_blocks,
                        max_allowed=active_limits.max_pdf_blocks,
                        document_id=doc_id,
                        filename=p.name,
                    )
                # block_type 0 is text, 1 is image
                if len(block) >= 5 and block[6] == 0 if len(block) > 6 else True:
                    raw_text = block[4].strip()
                    if not raw_text:
                        continue
                    if len(raw_text) > active_limits.max_locator_chars:
                        raise ExtractionLimitExceededError(
                            "EXTRACTION_LIMIT_LOCATOR_CHARS",
                            f"PDF '{p.name}' locator length ({len(raw_text)} chars) exceeds limit ({active_limits.max_locator_chars}).",
                            limit_name="MAX_LOCATOR_CHARS",
                            observed_value=len(raw_text),
                            max_allowed=active_limits.max_locator_chars,
                            document_id=doc_id,
                            filename=p.name,
                        )
                    if total_chars + len(raw_text) > active_limits.max_extracted_chars_per_doc:
                        raise ExtractionLimitExceededError(
                            "EXTRACTION_LIMIT_DOCUMENT_CHARS",
                            f"PDF '{p.name}' extracted characters exceed limit ({active_limits.max_extracted_chars_per_doc}).",
                            limit_name="MAX_EXTRACTED_CHARS_PER_DOCUMENT",
                            observed_value=total_chars + len(raw_text),
                            max_allowed=active_limits.max_extracted_chars_per_doc,
                            document_id=doc_id,
                            filename=p.name,
                        )
                    if len(locators) + 1 > active_limits.max_locators_per_doc:
                        raise ExtractionLimitExceededError(
                            "EXTRACTION_LIMIT_DOCUMENT_LOCATORS",
                            f"PDF '{p.name}' locator count exceeds limit ({active_limits.max_locators_per_doc}).",
                            limit_name="MAX_LOCATORS_PER_DOCUMENT",
                            observed_value=len(locators) + 1,
                            max_allowed=active_limits.max_locators_per_doc,
                            document_id=doc_id,
                            filename=p.name,
                        )
                    norm_text = normalize_arabic_for_search(raw_text)
                    locators.append(
                        SourceLocator(
                            document_id=doc_id,
                            original_filename=p.name,
                            file_hash_sha256=file_hash,
                            page_number=page_num,
                            table_index=None,
                            row_index=None,
                            cell_index=None,
                            paragraph_index=b_idx,
                            verbatim_text=raw_text,
                            normalized_text=norm_text,
                        )
                    )
                    total_chars += len(raw_text)
                    total_blocks += 1
    finally:
        doc.close()

    return locators, page_count, total_blocks, file_hash, IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED, rationale
