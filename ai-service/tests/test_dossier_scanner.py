import pytest

from src.ingestion.dossier_scanner import scan_and_ingest_directory


def test_dossier_scan_reference_directory(reference_dir):
    assert reference_dir.is_dir(), f"Reference dir not found: {reference_dir}"

    manifest, locators = scan_and_ingest_directory(reference_dir, session_id="SESS-REF-SCAN")

    # In LAST DRAFTقوائم الفحص, there are 18 items: 1 lock file + 17 valid documents
    # The lock file starting with ~$ MUST be ignored
    assert manifest.total_documents == 17
    assert len(manifest.documents) == 17
    assert len(manifest.manifest_hash_sha256) == 64

    # Confirm that no document has original_filename starting with ~$
    for doc in manifest.documents:
        assert not doc.original_filename.startswith("~$")

    # Ensure rich locators were extracted
    assert len(locators) > 300

    # Verify that both tables and text blocks exist in locators
    has_tables = any(loc.table_index is not None for loc in locators)
    has_paragraphs = any(loc.paragraph_index is not None for loc in locators)
    assert has_tables is True
    assert has_paragraphs is True
