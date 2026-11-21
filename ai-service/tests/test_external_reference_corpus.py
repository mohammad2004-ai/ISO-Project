"""Opt-in integration tests for external institutional reference & calibration corpora."""

from __future__ import annotations

from pathlib import Path
import pytest

from src.core.state_types import IntakeExtractionStatus
from src.ingestion.dossier_scanner import scan_and_ingest_directory
from src.ingestion.ocr_classifier import classify_pdf_text_capability
from src.ingestion.pdf_parser import parse_pdf_file
from tests.synthetic_fixtures import resolve_external_fixture_dir


@pytest.mark.external_fixtures
def test_external_reference_dossier_corpus_inventory(external_reference_dir: Path):
    """Opt-in integration probe against an externally supplied institutional dossier corpus."""
    manifest, locators = scan_and_ingest_directory(
        external_reference_dir,
        session_id="SESS-EXT-REF",
    )
    assert manifest.total_documents >= 1
    assert len(locators) > 0
    assert len(manifest.manifest_hash_sha256) == 64


@pytest.mark.external_fixtures
def test_external_calibration_scanned_pdf_corpus(external_calibration_dir: Path):
    """Opt-in integration probe against externally supplied scanned calibration PDFs."""
    pdfs = sorted(external_calibration_dir.glob("*.pdf"))
    assert pdfs, f"No PDF files found in external calibration directory: {external_calibration_dir}"
    for pdf_path in pdfs:
        is_searchable, _total_streams, _text_streams, status, _rationale = classify_pdf_text_capability(pdf_path)
        locators, page_count, _block_count, f_hash, intake_status, _rat = parse_pdf_file(pdf_path)
        assert page_count >= 1
        assert len(f_hash) == 64
        assert intake_status == status
        if not is_searchable:
            assert status == IntakeExtractionStatus.OCR_REQUIRED
            assert locators == []


def test_external_fixture_resolver_opt_in_and_structure_validation(tmp_path: Path, monkeypatch):
    """Verifies external-fixture opt-in gating, missing-path skip, and structural validation."""
    default_missing = tmp_path / "absent_default_ref"

    # 1. Opt-in disabled by default -> skips clearly
    monkeypatch.delenv("ZU_EXTERNAL_FIXTURES_ENABLED", raising=False)
    with pytest.raises(pytest.skip.Exception, match="ZU_EXTERNAL_FIXTURES_ENABLED"):
        resolve_external_fixture_dir("ZU_REFERENCE_DIR", default_missing)

    # 2. Opt-in enabled but configured directory does not exist -> skips clearly with path
    monkeypatch.setenv("ZU_EXTERNAL_FIXTURES_ENABLED", "true")
    monkeypatch.setenv("ZU_REFERENCE_DIR", str(default_missing))
    with pytest.raises(pytest.skip.Exception, match="does not exist"):
        resolve_external_fixture_dir("ZU_REFERENCE_DIR", default_missing)

    # 3. Opt-in enabled on empty/unstructured directory -> fails closed (AssertionError)
    empty_dir = tmp_path / "empty_ext_dir"
    empty_dir.mkdir()
    monkeypatch.setenv("ZU_REFERENCE_DIR", str(empty_dir))
    with pytest.raises(AssertionError, match="contains no files matching"):
        resolve_external_fixture_dir("ZU_REFERENCE_DIR", default_missing)

    # 4. Opt-in enabled on valid structured directory -> resolves path cleanly
    sample_pdf = empty_dir / "external_sample.pdf"
    sample_pdf.write_bytes(b"%PDF-1.4\n%%EOF\n")
    resolved = resolve_external_fixture_dir("ZU_REFERENCE_DIR", default_missing)
    assert resolved == empty_dir
