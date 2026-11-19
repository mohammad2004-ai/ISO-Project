import os
import re
import zlib
from pathlib import Path
from typing import Tuple, Union
import pymupdf

from src.core.state_types import IntakeExtractionStatus


def classify_pdf_text_capability(file_path: Union[str, Path]) -> Tuple[bool, int, int, IntakeExtractionStatus, str]:
    """Analyzes a PDF file to determine whether it contains native searchable text or is a scanned raster image.

    Returns:
      (is_searchable, total_streams, text_streams, intake_status, rationale)

    Rules:
      1. If the PDF yields non-empty text across pages via PyMuPDF, it is SEARCHABLE.
      2. If total extracted text length across all pages is 0, it is SCANNED (bitmap images only).
         In this case, status is set to OCR_REQUIRED, alerting the auditor without crashing.
    """
    p = Path(file_path)
    if not p.is_file():
        raise FileNotFoundError(f"PDF not found: {file_path}")

    # Step 1: Byte-level stream analysis
    try:
        with open(p, "rb") as f:
            data = f.read()
    except Exception as e:
        return False, 0, 0, IntakeExtractionStatus.EXTRACTION_FAILED, f"Error reading PDF: {e}"

    raw_streams = re.findall(rb"stream[\r\n]+([\s\S]*?)[\r\n]+endstream", data)
    total_streams = len(raw_streams)
    text_streams = 0

    for s in raw_streams:
        try:
            d = zlib.decompress(s)
            if b"Tj" in d or b"TJ" in d or b"BT" in d:
                text_streams += 1
        except Exception:
            pass

    # Step 2: PyMuPDF text yield verification
    total_chars = 0
    page_count = 0
    try:
        doc = pymupdf.open(str(p))
        page_count = len(doc)
        for page in doc:
            txt = page.get_text("text")
            total_chars += len(txt.strip())
        doc.close()
    except Exception as e:
        return False, total_streams, text_streams, IntakeExtractionStatus.EXTRACTION_FAILED, f"PyMuPDF error: {e}"

    if total_chars > 20:
        is_searchable = True
        status = IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED
        rationale = f"ملف PDF قابل للبحث نصياً ({total_chars} حرفاً عبر {page_count} صفحة)"
    else:
        is_searchable = False
        status = IntakeExtractionStatus.OCR_REQUIRED
        rationale = f"ملف PDF ممسوح ضوئياً كصورة نقطية (0 محتوى نصي رقمي) - يتطلب معالجة OCR"

    return is_searchable, total_streams, text_streams, status, rationale
