from pathlib import Path
import pytest

from src.core.state_types import IntakeExtractionStatus
from src.ingestion.pdf_parser import parse_pdf_file


def test_searchable_pdf_parsing(reference_dir):
    pdf_path = reference_dir / "التدقيق الداخلي - رسمي.pdf"
    assert pdf_path.is_file(), f"Reference PDF not found: {pdf_path}"

    locators, page_count, block_count, f_hash, intake_status, rationale = parse_pdf_file(pdf_path)

    assert page_count >= 1
    assert block_count > 0
    assert len(locators) > 0
    assert len(f_hash) == 64
    assert intake_status == IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED

    # Verify locator fields
    first_loc = locators[0]
    assert first_loc.page_number >= 1
    assert first_loc.paragraph_index is not None
    assert len(first_loc.verbatim_text) > 0
    assert len(first_loc.normalized_text) > 0


def test_internal_manual_pdf_parsing(reference_dir):
    pdf_path = reference_dir / "كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء.pdf"
    assert pdf_path.is_file(), f"Manual PDF not found: {pdf_path}"

    locators, page_count, block_count, f_hash, intake_status, rationale = parse_pdf_file(pdf_path)

    assert page_count >= 1
    assert block_count > 0
    assert intake_status == IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED
