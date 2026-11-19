from pathlib import Path
import pytest

from src.core.state_types import IntakeExtractionStatus
from src.ingestion.ocr_classifier import classify_pdf_text_capability
from src.ingestion.pdf_parser import parse_pdf_file


def test_searchable_pdf_classification(reference_dir):
    pdf_path = reference_dir / "التدقيق الداخلي - رسمي.pdf"
    assert pdf_path.is_file()

    is_searchable, total_streams, text_streams, status, rationale = classify_pdf_text_capability(pdf_path)
    assert is_searchable is True
    assert status == IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED
    assert text_streams > 0


def test_scanned_pdf_graceful_handling(calibration_dir):
    """Verifies that a scanned raster PDF triggers OCR_REQUIRED and does not crash."""
    scanned_pdf = calibration_dir / "تقرير التدقيق الداخلي - كلية تكنولوجيا المعلومات.pdf"

    if not scanned_pdf.exists():
        pytest.skip(f"Calibration file {scanned_pdf.name} not accessible in current environment.")

    is_searchable, total_streams, text_streams, status, rationale = classify_pdf_text_capability(scanned_pdf)
    assert is_searchable is False
    assert status == IntakeExtractionStatus.OCR_REQUIRED
    assert text_streams == 0

    # Ensure parse_pdf_file returns zero locators gracefully without raising an exception
    locators, page_count, block_count, f_hash, intake_status, rat = parse_pdf_file(scanned_pdf)
    assert len(locators) == 0
    assert intake_status == IntakeExtractionStatus.OCR_REQUIRED
    assert len(f_hash) == 64
