"""Deterministic synthetic fixture builders for offline Python tests.

All generated directories, DOCX workbooks, searchable PDFs, image-only raster PDFs,
and CSV files are explicitly synthetic (`SYNTHETIC_TEST_FIXTURE`), created inside pytest
temporary directories, and free of institutional or confidential university files.
"""

from __future__ import annotations

import os
from pathlib import Path
from typing import Sequence

import docx
import pymupdf
import pytest

from config.settings import settings
from src.registry.loader import DeclarativeRegistry


_SYNTHETIC_HEADER = "[SYNTHETIC_TEST_FIXTURE]"


def create_synthetic_searchable_pdf(
    path: Path,
    blocks_per_page: Sequence[Sequence[str]],
) -> Path:
    """Generates a deterministic native searchable PDF with text operators (`BT`/`Tj`)."""
    path.parent.mkdir(parents=True, exist_ok=True)
    doc = pymupdf.open()
    try:
        for page_blocks in blocks_per_page:
            page = doc.new_page(width=595, height=842)
            y = 72
            for block_text in page_blocks:
                page.insert_text((72, y), block_text, fontsize=11)
                y += 42
        doc.save(str(path), deflate=True)
    finally:
        doc.close()
    return path


def create_synthetic_scanned_image_pdf(path: Path) -> Path:
    """Generates a deterministic image-only raster PDF with zero digital text operators."""
    path.parent.mkdir(parents=True, exist_ok=True)
    doc = pymupdf.open()
    try:
        page = doc.new_page(width=595, height=842)
        pix = pymupdf.Pixmap(pymupdf.csRGB, pymupdf.IRect(0, 0, 96, 96), False)
        pix.clear_with(224)
        page.insert_image(pymupdf.Rect(72, 72, 264, 264), pixmap=pix)
        doc.save(str(path), deflate=True)
    finally:
        doc.close()
    return path


def create_synthetic_tabular_docx(
    path: Path,
    *,
    intro_paragraphs: Sequence[str],
    tables: Sequence[Sequence[Sequence[str]]],
) -> Path:
    """Generates a deterministic DOCX containing intro paragraphs and structured tables."""
    path.parent.mkdir(parents=True, exist_ok=True)
    document = docx.Document()
    for para in intro_paragraphs:
        document.add_paragraph(para)
    for table_rows in tables:
        if not table_rows:
            continue
        col_count = max(len(r) for r in table_rows)
        table = document.add_table(rows=len(table_rows), cols=col_count)
        for r_idx, row_values in enumerate(table_rows):
            for c_idx in range(col_count):
                text = row_values[c_idx] if c_idx < len(row_values) else ""
                table.rows[r_idx].cells[c_idx].text = text
    document.save(str(path))
    return path


def _load_college_checklist_items() -> list[tuple[str, str, str]]:
    """Reads non-confidential checklist schema items from committed YAML definitions."""
    definitions_dir = Path(__file__).resolve().parent.parent / "data_definitions"
    reg = DeclarativeRegistry(definitions_dir=definitions_dir)
    checklist = reg.get_checklist("ZU-CHK-COLLEGE-2026")
    if checklist is None or not checklist.items:
        return [
            ("CHK-COL-01", "الهيكل التنظيمي", "5.3"),
            ("CHK-COL-23", "آلية إدارة معايرة أجهزة الفحص والقياس**", "7.1.5"),
            ("CHK-COL-25", "استبانات رضا الطلبة وتحليلها", "9.1.2"),
        ]
    return [
        (
            str(item.get("item_code", "")),
            str(item.get("criteria_text_verbatim", "")),
            str(item.get("clause_reference", "")),
        )
        for item in checklist.items
    ]


def create_synthetic_reference_dossier(base_dir: Path) -> Path:
    """Builds an 18-entry deterministic synthetic dossier (17 valid docs + 1 ~$ lock file).

    Produces >300 SourceLocators spanning DOCX tables/paragraphs, searchable PDFs,
    a scanned OCR_REQUIRED PDF, a CSV file, and a ~$ Office lock file.
    """
    base_dir.mkdir(parents=True, exist_ok=True)

    # 1. Synthetic MS Office temporary lock file (must be ignored by scanner; rejected by parse_docx_file)
    (base_dir / "~$وذج فحص التدقيق الداخلي كليات جديد.docx").write_text(
        f"{_SYNTHETIC_HEADER} MS Office lock file placeholder",
        encoding="utf-8",
    )

    # 2. Tabular checklist DOCX (table_count >= 1, >20 locators)
    procurement_rows = [
        ["البند", "معيار الفحص التجريبي", "حالة الاختبار"],
    ] + [
        [
            f"SYN-PROC-{idx:02d}",
            f"{_SYNTHETIC_HEADER} إجراء فحص المشتريات واللوازم رقم {idx:02d} وفق دليل الجودة",
            f"سجل تجريبي رقم {idx:02d}",
        ]
        for idx in range(1, 10)
    ]
    create_synthetic_tabular_docx(
        base_dir / "قائمة فحص تدقيق داخلي دائرة اللوازم والمشتريات.docx",
        intro_paragraphs=[
            f"{_SYNTHETIC_HEADER} نموذج فحص إداري اصطناعي لأغراض الاختبار الآلي",
            f"{_SYNTHETIC_HEADER} وثيقة مملوكة لمنظومة الاختبارات المستقلة",
        ],
        tables=[procurement_rows],
    )

    # 3. 2-table academic checklist DOCX populated from committed ZU-CHK-COLLEGE-2026 YAML items
    checklist_items = _load_college_checklist_items()
    college_meta_table = [
        [_SYNTHETIC_HEADER, "بيانات قائمة الفحص الاصطناعية"],
        ["الرمز المرجعي", "ZU-CHK-COLLEGE-2026"],
    ]
    college_items_table = [
        ["رمز البند", "نص المعيار المرجعي", "البند في المواصفة"],
    ] + [[code, verbatim, clause] for code, verbatim, clause in checklist_items]
    create_synthetic_tabular_docx(
        base_dir / "نموذج فحص التدقيق الداخلي كليات جديد-تكنولوجيا المعلومات - Copy.docx",
        intro_paragraphs=[
            f"{_SYNTHETIC_HEADER} نسخة اختبارية اصطناعية لقائمة فحص الكليات",
        ],
        tables=[college_meta_table, college_items_table],
    )

    # 4. Searchable reference standard PDF
    create_synthetic_searchable_pdf(
        base_dir / "التدقيق الداخلي - رسمي.pdf",
        blocks_per_page=[
            [
                f"{_SYNTHETIC_HEADER} ISO 21001 & ISO 9001 Internal Audit Standard Reference Block 1",
                f"{_SYNTHETIC_HEADER} Context of the educational organization and strategic planning clause 4.1",
                f"{_SYNTHETIC_HEADER} Documented quality policy and roles assignment clause 5.2 and 5.3",
                f"{_SYNTHETIC_HEADER} Support infrastructure, competence, and training records clause 7.1 and 7.2",
            ],
            [
                f"{_SYNTHETIC_HEADER} Operational planning, program design, and course delivery clause 8.1 to 8.5",
                f"{_SYNTHETIC_HEADER} Performance evaluation, KPI measurement, and internal audit clause 9.1 and 9.2",
                f"{_SYNTHETIC_HEADER} Continual improvement and nonconformity corrective actions clause 10.1 and 10.2",
                f"{_SYNTHETIC_HEADER} End of synthetic standard reference document.",
            ],
        ],
    )

    # 5. Searchable instruction manual PDF
    create_synthetic_searchable_pdf(
        base_dir / "كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء.pdf",
        blocks_per_page=[
            [
                f"{_SYNTHETIC_HEADER} Internal Audit Procedure Manual - Synthetic Test Fixture Page 1",
                f"{_SYNTHETIC_HEADER} Auditors must verify documented operational records before concluding conformance.",
                f"{_SYNTHETIC_HEADER} Conditional criteria marked with double asterisk require documented resolution.",
                f"{_SYNTHETIC_HEADER} Electronic and paper archiving controls preserve immutable evidence trails.",
            ],
            [
                f"{_SYNTHETIC_HEADER} Internal Audit Procedure Manual - Synthetic Test Fixture Page 2",
                f"{_SYNTHETIC_HEADER} Student satisfaction surveys and statistical exam analyses inform quality plans.",
                f"{_SYNTHETIC_HEADER} Periodic risk and opportunity reviews support institutional governance.",
                f"{_SYNTHETIC_HEADER} End of synthetic internal manual PDF.",
            ],
        ],
    )

    # 6. Historical audit report PDF (AUDIT_REPORT role)
    create_synthetic_searchable_pdf(
        base_dir / "تقرير التدقيق الداخلي السابق 2025 - تجريبي.pdf",
        blocks_per_page=[
            [
                f"{_SYNTHETIC_HEADER} Historical Audit Report Synthetic Fixture 2025 - Page 1",
                f"{_SYNTHETIC_HEADER} Advisory historical finding: prior cycle recommended updating risk logs.",
                f"{_SYNTHETIC_HEADER} Previous audit report notes on training schedules and stakeholder surveys.",
            ],
            [
                f"{_SYNTHETIC_HEADER} Historical Audit Report Synthetic Fixture 2025 - Page 2",
                f"{_SYNTHETIC_HEADER} Advisory reference only; operational evidence required in current cycle.",
                f"{_SYNTHETIC_HEADER} End of synthetic historical report.",
            ],
        ],
    )

    # 7. Website evaluation DOCX (WEBSITE_EVALUATION role)
    website_rows = [
        ["محور التقييم الإلكتروني", "الوصف التجريبي", "الملاحظة"],
    ] + [
        [
            f"WEB-{idx:02d}",
            f"{_SYNTHETIC_HEADER} نشر توصيف البرامج والسياسة التعليمية على البوابة الإلكترونية رقم {idx:02d}",
            "مرجع تجريبي للموقع الإلكتروني",
        ]
        for idx in range(1, 7)
    ]
    create_synthetic_tabular_docx(
        base_dir / "نموذج تقييم الموقع الإلكتروني للكلية - تجريبي.docx",
        intro_paragraphs=[
            f"{_SYNTHETIC_HEADER} نموذج تقييم الموقع الإلكتروني التجريبي",
        ],
        tables=[website_rows],
    )

    # 8. Synthetic raster scanned PDF (OCR_REQUIRED)
    create_synthetic_scanned_image_pdf(base_dir / "مرفق مسح ضوئي تجريبي بدون نص.pdf")

    # 9. Synthetic CSV evidence file
    (base_dir / "بيانات مؤشرات الأداء التجريبية.csv").write_text(
        "metric_code,metric_name,value\n"
        "SYN-KPI-01,synthetic_completion_rate,0.92\n"
        "SYN-KPI-02,synthetic_satisfaction_index,0.88\n",
        encoding="utf-8",
    )

    # 10. Nine synthetic operational evidence DOCX files (9 * 21 = 189 locators -> total > 300)
    non_conditional = [item for item in checklist_items if "**" not in item[1]]
    batch_size = 3
    for doc_idx in range(1, 10):
        slice_start = ((doc_idx - 1) * batch_size) % max(1, len(non_conditional))
        rows = [["رقم السجل", "الشاهد التشغيلي التجريبي", "الحالة الموثقة"]]
        for row_idx in range(6):
            code, verbatim, clause = non_conditional[(slice_start + row_idx) % len(non_conditional)]
            rows.append(
                [
                    f"{code}-R{doc_idx:02d}-{row_idx + 1}",
                    f"{_SYNTHETIC_HEADER} {verbatim} - شاهد تشغيلي تجريبي معتمد للبند {clause} لعام 2026",
                    "سجل معتمد للاختبار الآلي",
                ]
            )
        create_synthetic_tabular_docx(
            base_dir / f"شواهد تشغيلية تجريبية {doc_idx:02d}.docx",
            intro_paragraphs=[
                f"{_SYNTHETIC_HEADER} ملف شواهد تشغيلية تجريبي رقم {doc_idx:02d}",
                f"{_SYNTHETIC_HEADER} يتضمن وثائق وسجلات اصطناعية لاختبار استرجاع الأدلة",
                f"{_SYNTHETIC_HEADER} محدث ومعتمد ضمن مجموعة الاختبار التركيبية 2026",
            ],
            tables=[rows],
        )

    return base_dir


def create_synthetic_calibration_dir(base_dir: Path) -> Path:
    """Builds a synthetic calibration directory containing a deterministic scanned raster PDF."""
    base_dir.mkdir(parents=True, exist_ok=True)
    create_synthetic_scanned_image_pdf(
        base_dir / "تقرير التدقيق الداخلي - كلية تكنولوجيا المعلومات.pdf"
    )
    return base_dir


def resolve_external_fixture_dir(
    env_path_var: str,
    default_path: Path,
    *,
    required_extensions: tuple[str, ...] = (".pdf", ".docx"),
) -> Path:
    """Opt-in resolver for genuinely external institutional test corpora.

    External fixture integration tests never run accidentally against missing local paths:
      1. Skips explicitly unless ZU_EXTERNAL_FIXTURES_ENABLED=true|1|yes|on.
      2. Resolves directory from `env_path_var` or `default_path`; skips if absent.
      3. Fails closed (AssertionError) if enabled against an empty or structurally invalid directory.
    """
    enabled_raw = os.environ.get("ZU_EXTERNAL_FIXTURES_ENABLED", "").strip().lower()
    if enabled_raw not in ("1", "true", "yes", "on"):
        pytest.skip(
            "External institutional fixture tests are disabled by default. "
            f"Set ZU_EXTERNAL_FIXTURES_ENABLED=true and {env_path_var} (default: {default_path}) to run."
        )

    configured = os.environ.get(env_path_var, "").strip()
    target = Path(configured) if configured else Path(default_path)
    if not target.is_dir():
        pytest.skip(
            f"External fixture directory configured via {env_path_var} does not exist: {target}"
        )

    matching_files = [
        p
        for p in target.iterdir()
        if p.is_file() and not p.name.startswith("~$") and p.suffix.lower() in required_extensions
    ]
    assert matching_files, (
        f"External fixture directory '{target}' exists and ZU_EXTERNAL_FIXTURES_ENABLED is active, "
        f"but contains no files matching {required_extensions}."
    )
    return target


def get_default_external_reference_dir() -> Path:
    return settings.REFERENCE_DIR


def get_default_external_calibration_dir() -> Path:
    return settings.CALIBRATION_DIR
