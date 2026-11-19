import io
from datetime import datetime
from pathlib import Path
from typing import Any, Dict, List, Optional, Union
import docx
from docx import Document
from docx.enum.table import WD_ALIGN_VERTICAL, WD_TABLE_ALIGNMENT
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.oxml import OxmlElement, parse_xml
from docx.oxml.ns import nsdecls, qn
from docx.shared import Inches, Pt, RGBColor

from src.core.models import AuditFinding, AuditSession, DossierManifest
from src.core.state_types import AuditConclusionCategory


def set_cell_background(cell, fill_hex: str):
    """Sets a background hex color for a docx cell."""
    shading_elm = parse_xml(f'<w:shd {nsdecls("w")} w:fill="{fill_hex}"/>')
    cell._tc.get_or_add_tcPr().append(shading_elm)


def set_cell_margins(cell, top=100, bottom=100, left=150, right=150):
    """Sets inner padding for a table cell."""
    tcPr = cell._tc.get_or_add_tcPr()
    tcMar = OxmlElement("w:tcMar")
    for margin_name, val in [("top", top), ("bottom", bottom), ("left", left), ("right", right)]:
        node = OxmlElement(f"w:{margin_name}")
        node.set(qn("w:w"), str(val))
        node.set(qn("w:type"), "dxa")
        tcMar.append(node)
    tcPr.append(tcMar)


def generate_word_audit_report(
    session: AuditSession,
    entity_name_ar: str,
    checklist_title_ar: str,
    manifest: Optional[DossierManifest],
    findings: List[AuditFinding],
    output_path: Optional[Union[str, Path]] = None,
) -> Union[bytes, Path]:
    """Generates the official Zarqa University Internal Audit Report in Word (.docx) format."""
    doc = Document()

    # Configure 1-inch margins
    sections = doc.sections
    for section in sections:
        section.top_margin = Inches(1.0)
        section.bottom_margin = Inches(1.0)
        section.left_margin = Inches(1.0)
        section.right_margin = Inches(1.0)

    # 1. Header / Title Block
    title_p = doc.add_paragraph()
    title_p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    run_inst = title_p.add_run("جامعة الزرقاء - وحدة التطوير وضمان الجودة\n")
    run_inst.font.name = "Arial"
    run_inst.font.size = Pt(14)
    run_inst.font.bold = True
    run_inst.font.color.rgb = RGBColor(0x00, 0x33, 0x66)

    run_sub = title_p.add_run("نظام التدقيق الداخلي الذكي (ZU-AuditIntel)\n")
    run_sub.font.name = "Arial"
    run_sub.font.size = Pt(11)
    run_sub.font.color.rgb = RGBColor(0x55, 0x55, 0x55)

    run_title = title_p.add_run("تقرير التدقيق الداخلي لنظام إدارة الجودة والمنظمات التعليمية\n")
    run_title.font.name = "Arial"
    run_title.font.size = Pt(16)
    run_title.font.bold = True
    run_title.font.color.rgb = RGBColor(0x00, 0x22, 0x44)

    run_draft = title_p.add_run("【 مسودة أولية غير معتمدة نهائياً - DRAFT / PENDING FINAL AUDITOR APPROVAL 】")
    run_draft.font.name = "Arial"
    run_draft.font.size = Pt(11)
    run_draft.font.bold = True
    run_draft.font.color.rgb = RGBColor(0xC0, 0x39, 0x2B)

    doc.add_paragraph()

    # 2. Audit Session Information Box
    info_table = doc.add_table(rows=7, cols=2)
    info_table.alignment = WD_TABLE_ALIGNMENT.CENTER
    info_table.autofit = False

    metadata_rows = [
        ("الجهة الخاضعة للتدقيق:", entity_name_ar),
        ("قائمة الفحص المعتمدة:", f"{checklist_title_ar} ({session.checklist_version})"),
        ("المعيار المرجعي والحالة المؤسسية:", f"{session.standard_id} (إصدار {session.standard_edition} - مسودة عمل غير معتمدة مؤسسياً)"),
        ("حالة اعتماد التقرير:", f"{session.status} (مسودة نظام بانتظار الاعتماد الورقي النهائي)"),
        ("تاريخ التدقيق ونوعه:", f"{session.audit_date} - {session.audit_type}"),
        ("رئيس فريق التدقيق:", session.lead_auditor),
        ("معرّف البصمة المشفرة للملف (Dossier Manifest):", manifest.manifest_hash_sha256 if manifest else "غير متوفر"),
    ]

    for idx, (label, val) in enumerate(metadata_rows):
        row = info_table.rows[idx]
        cell_lbl, cell_val = row.cells[0], row.cells[1]
        cell_lbl.width = Inches(2.2)
        cell_val.width = Inches(4.3)

        set_cell_background(cell_lbl, "F0F4F8")
        set_cell_background(cell_val, "FAFAFA")
        set_cell_margins(cell_lbl, 80, 80, 100, 100)
        set_cell_margins(cell_val, 80, 80, 100, 100)

        p_lbl = cell_lbl.paragraphs[0]
        r_lbl = p_lbl.add_run(label)
        r_lbl.font.bold = True
        r_lbl.font.name = "Arial"
        r_lbl.font.size = Pt(10)

        p_val = cell_val.paragraphs[0]
        r_val = p_val.add_run(val)
        r_val.font.name = "Arial"
        r_val.font.size = Pt(10)

    doc.add_paragraph()

    # 3. Summary Statistics
    counts: Dict[str, int] = {}
    for f in findings:
        cat_key = f.conclusion_category.value if hasattr(f.conclusion_category, "value") else str(f.conclusion_category)
        counts[cat_key] = counts.get(cat_key, 0) + 1

    doc.add_heading("1. ملخص نتائج التدقيق ومؤشرات الامتثال", level=2)

    stat_p = doc.add_paragraph()
    stat_p.add_run(
        f"إجمالي معايير التدقيق المفحوصة: {len(findings)} معيار | "
        f"مطابق: {counts.get(AuditConclusionCategory.CONFORMING.value, 0)} | "
        f"أدلة غير متوفرة بالنظام: {counts.get(AuditConclusionCategory.EVIDENCE_NOT_PROVIDED.value, 0)} | "
        f"عدم مطابقة محتملة: {counts.get(AuditConclusionCategory.POTENTIAL_NONCONFORMITY.value, 0)} | "
        f"يتطلب مراجعة بشرية: {counts.get(AuditConclusionCategory.REQUIRES_HUMAN_REVIEW.value, 0)} | "
        f"غير منطبق: {counts.get(AuditConclusionCategory.NOT_APPLICABLE.value, 0)}"
    )

    doc.add_paragraph()

    # 4. Detailed Findings Table
    doc.add_heading("2. جدول نتائج التدقيق التفصيلية وسجلات الاستدلال", level=2)

    table = doc.add_table(rows=1, cols=6)
    table.alignment = WD_TABLE_ALIGNMENT.CENTER
    table.autofit = False

    headers = ["الرمز", "بند الآيزو", "نص المعيار", "النتيجة", "الملخص والمسوّغ", "الاستدلال والمصدر"]
    col_widths = [Inches(0.8), Inches(0.8), Inches(1.5), Inches(1.1), Inches(1.8), Inches(1.5)]

    hdr_cells = table.rows[0].cells
    for i, title in enumerate(headers):
        hdr_cells[i].width = col_widths[i]
        set_cell_background(hdr_cells[i], "003366")
        set_cell_margins(hdr_cells[i], 100, 100, 100, 100)
        p = hdr_cells[i].paragraphs[0]
        p.alignment = WD_ALIGN_PARAGRAPH.CENTER
        run = p.add_run(title)
        run.font.bold = True
        run.font.name = "Arial"
        run.font.size = Pt(9)
        run.font.color.rgb = RGBColor(0xFF, 0xFF, 0xFF)

    for idx, fnd in enumerate(findings):
        row_cells = table.add_row().cells
        bg_color = "F7F9FB" if idx % 2 == 0 else "FFFFFF"

        # Evidence / Source note formatting
        if fnd.verification_details and fnd.verification_details.matched_locators:
            top_loc = fnd.verification_details.matched_locators[0]
            loc_str = f"{top_loc.original_filename} (ص {top_loc.page_number})"
            if top_loc.verbatim_text:
                loc_str += f"\n«{top_loc.verbatim_text[:70]}...»"
        elif fnd.absence_provenance:
            loc_str = "سجل إثبات الغياب (ABSENCE_RECORD)\nلم تُرفع وثيقة داعمة"
        else:
            loc_str = "لا يتطلب أدلة"

        cell_values = [
            fnd.item_code,
            fnd.clause_reference,
            fnd.criteria_text,
            fnd.conclusion_category.ar_label if hasattr(fnd.conclusion_category, "ar_label") else str(fnd.conclusion_category),
            fnd.summary_ar,
            loc_str,
        ]

        for i, val in enumerate(cell_values):
            row_cells[i].width = col_widths[i]
            set_cell_background(row_cells[i], bg_color)
            set_cell_margins(row_cells[i], 80, 80, 80, 80)
            p = row_cells[i].paragraphs[0]
            run = p.add_run(val)
            run.font.name = "Arial"
            run.font.size = Pt(8.5)

    doc.add_paragraph()

    # 5. Formal Signatures Block
    doc.add_heading("3. اعتماد ومصادقة فريق التدقيق", level=2)
    sig_table = doc.add_table(rows=2, cols=2)
    sig_table.alignment = WD_TABLE_ALIGNMENT.CENTER

    sig_lbl_1, sig_lbl_2 = sig_table.rows[0].cells[0], sig_table.rows[0].cells[1]
    sig_lbl_1.paragraphs[0].add_run("رئيس فريق التدقيق الداخلي:\n\nالتوقيع: .......................................\nالتاريخ: .......................................")
    sig_lbl_2.paragraphs[0].add_run("عميد الكلية / مدير الدائرة:\n\nالتوقيع: .......................................\nالتاريخ: .......................................")

    if output_path:
        out_p = Path(output_path)
        out_p.parent.mkdir(parents=True, exist_ok=True)
        doc.save(str(out_p))
        return out_p
    else:
        bio = io.BytesIO()
        doc.save(bio)
        return bio.getvalue()
