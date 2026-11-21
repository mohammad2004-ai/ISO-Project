from pathlib import Path
import pytest

from src.core.exceptions import OfficeLockFileIgnoredError
from src.ingestion.docx_parser import parse_docx_file


def test_procurement_checklist_docx(reference_dir):
    file_path = reference_dir / "قائمة فحص تدقيق داخلي دائرة اللوازم والمشتريات.docx"
    assert file_path.is_file(), f"Reference file not found: {file_path}"

    locators, table_count, para_count, file_hash = parse_docx_file(file_path)

    assert table_count >= 1
    assert len(file_hash) == 64
    assert len(locators) > 20

    # Verify that locators have correct coordinate fields
    table_locators = [loc for loc in locators if loc.table_index is not None]
    assert len(table_locators) > 0
    first_tbl_loc = table_locators[0]
    assert first_tbl_loc.table_index == 0
    assert first_tbl_loc.row_index is not None
    assert first_tbl_loc.cell_index is not None
    assert len(first_tbl_loc.verbatim_text) > 0
    assert len(first_tbl_loc.normalized_text) > 0


def test_it_college_populated_checklist_docx(reference_dir):
    file_path = reference_dir / "نموذج فحص التدقيق الداخلي كليات جديد-تكنولوجيا المعلومات - Copy.docx"
    assert file_path.is_file(), f"Reference file not found: {file_path}"

    locators, table_count, para_count, file_hash = parse_docx_file(file_path)

    assert table_count == 2
    assert len(file_hash) == 64

    # Verify presence of specific checklist items in table cells
    verbatim_texts = [loc.verbatim_text for loc in locators]
    assert any("الهيكل التنظيمي" in t for t in verbatim_texts)
    assert any("آلية إدارة معايرة أجهزة الفحص والقياس**" in t for t in verbatim_texts)
    assert any("استبانات رضا الطلبة وتحليلها" in t for t in verbatim_texts)


def test_ignore_office_lock_file(reference_dir):
    """Asserts that MS Office lock files starting with ~$ are recognized and ignored cleanly."""
    lock_file = reference_dir / "~$وذج فحص التدقيق الداخلي كليات جديد.docx"
    assert lock_file.is_file(), f"Synthetic Office lock file missing: {lock_file}"
    with pytest.raises(OfficeLockFileIgnoredError):
        parse_docx_file(lock_file)
