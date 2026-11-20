from pathlib import Path
from typing import Any, List, Optional, Tuple, Union
import pymupdf

from src.core.exceptions import IngestionError
from src.core.models import SourceLocator
from src.core.normalization import normalize_arabic_for_search
from src.core.state_types import IntakeExtractionStatus
from src.ingestion.hasher import compute_file_sha256
from src.ingestion.ocr_classifier import classify_pdf_text_capability


def parse_pdf_file(
    file_path: Union[str, Path],
    document_id: Optional[str] = None,
    cancellation: Optional[Any] = None,
) -> Tuple[List[SourceLocator], int, int, str, IntakeExtractionStatus, str]:
    """Parses a PDF document, extracting native text blocks with spatial page locators.

    CRITICAL RULES:
      1. First verifies text capability via classify_pdf_text_capability().
      2. If the document is a scanned raster image (0 text yield), it assigns OCR_REQUIRED
         and returns an empty locators list gracefully, without failing the ingestion run.
      3. If searchable, extracts text blocks and assigns page_number (1-indexed) and paragraph_index.
      4. Preserves exact verbatim text while generating normalized_text for candidate search.

    Returns:
      (locators_list, page_count, block_count, file_hash_sha256, intake_status, status_rationale)
    """
    p = Path(file_path)
    if not p.is_file():
        raise FileNotFoundError(f"PDF file not found: {file_path}")

    if cancellation is not None:
        cancellation.raise_if_cancelled()

    file_hash = compute_file_sha256(p)
    doc_id = document_id or f"PDF-{file_hash[:12]}"

    is_searchable, total_streams, text_streams, intake_status, rationale = classify_pdf_text_capability(p)

    if not is_searchable or intake_status == IntakeExtractionStatus.OCR_REQUIRED:
        # Graceful degradation for scanned PDFs
        try:
            doc = pymupdf.open(str(p))
            try:
                page_count = len(doc)
            finally:
                doc.close()
        except Exception:
            page_count = 1
        return [], page_count, 0, file_hash, IntakeExtractionStatus.OCR_REQUIRED, rationale

    try:
        doc = pymupdf.open(str(p))
    except Exception as e:
        raise IngestionError(f"فشل في فتح ملف PDF '{p.name}': {e}") from e

    locators: List[SourceLocator] = []
    total_blocks = 0
    try:
        page_count = len(doc)

        for page in doc:
            if cancellation is not None:
                cancellation.raise_if_cancelled()
            page_num = page.number + 1  # 1-indexed page number
            # Extract blocks: (x0, y0, x1, y1, text, block_no, block_type)
            blocks = page.get_text("blocks")
            for b_idx, block in enumerate(blocks):
                # block_type 0 is text, 1 is image
                if len(block) >= 5 and block[6] == 0 if len(block) > 6 else True:
                    raw_text = block[4].strip()
                    if not raw_text:
                        continue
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
                    total_blocks += 1
    finally:
        doc.close()

    return locators, page_count, total_blocks, file_hash, IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED, rationale
