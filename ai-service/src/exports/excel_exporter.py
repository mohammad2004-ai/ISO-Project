import io
from pathlib import Path
from typing import Any, Dict, List, Optional, Union
import openpyxl
from openpyxl.styles import Alignment, Border, Font, PatternFill, Side
from openpyxl.utils import get_column_letter

from src.core.models import AuditFinding, AuditSession, DossierManifest, ReviewAuditTrailEntry
from src.core.state_types import AuditConclusionCategory


def generate_excel_audit_workbook(
    session: AuditSession,
    entity_name_ar: str,
    checklist_title_ar: str,
    manifest: Optional[DossierManifest],
    findings: List[AuditFinding],
    review_history: Optional[List[Dict[str, Any]]] = None,
    output_path: Optional[Union[str, Path]] = None,
) -> Union[bytes, Path]:
    """Generates a structured, multi-sheet Excel audit workbook."""
    wb = openpyxl.Workbook()
    # Remove default sheet
    wb.remove(wb.active)

    # Styles
    navy_fill = PatternFill(start_color="003366", end_color="003366", fill_type="solid")
    gold_fill = PatternFill(start_color="F5B041", end_color="F5B041", fill_type="solid")
    light_blue_fill = PatternFill(start_color="EAF2F8", end_color="EAF2F8", fill_type="solid")
    alt_row_fill = PatternFill(start_color="F9FAFB", end_color="F9FAFB", fill_type="solid")

    header_font = Font(name="Arial", size=11, bold=True, color="FFFFFF")
    bold_font = Font(name="Arial", size=10, bold=True)
    normal_font = Font(name="Arial", size=10)
    title_font = Font(name="Arial", size=14, bold=True, color="003366")

    thin_border = Border(
        left=Side(style="thin", color="CCCCCC"),
        right=Side(style="thin", color="CCCCCC"),
        top=Side(style="thin", color="CCCCCC"),
        bottom=Side(style="thin", color="CCCCCC"),
    )
    center_align = Alignment(horizontal="center", vertical="center", wrap_text=True)
    right_align = Alignment(horizontal="right", vertical="center", wrap_text=True)

    # ==========================================
    # Sheet 1: Session Overview (ملخص التدقيق)
    # ==========================================
    ws_summary = wb.create_sheet(title="ملخص التدقيق")
    ws_summary.views.sheetView[0].rightToLeft = True

    ws_summary["A1"] = "جامعة الزرقاء - تقرير نتائج التدقيق الداخلي لنظام إدارة الجودة (مسودة عمل DRAFT)"
    ws_summary["A1"].font = title_font

    meta_items = [
        ("معرّف الجلسة (Session ID)", session.session_id),
        ("الجهة الخاضعة للتدقيق", entity_name_ar),
        ("قائمة الفحص المعتمدة", f"{checklist_title_ar} ({session.checklist_version})"),
        ("المعيار المرجعي والحالة المؤسسية", f"{session.standard_id} ({session.standard_edition} - مسودة عمل غير معتمدة مؤسسياً)"),
        ("حالة اعتماد التقرير", f"{session.status} (مسودة نظام بانتظار الاعتماد الورقي النهائي)"),
        ("تاريخ التدقيق", str(session.audit_date)),
        ("رئيس فريق التدقيق", session.lead_auditor),
        ("فريق التدقيق", session.audit_team or "غير محدد"),
        ("حالة ملف الأدلة (Dossier Manifest SHA-256)", manifest.manifest_hash_sha256 if manifest else "غير متوفر"),
        ("إجمالي الوثائق المفحوصة", manifest.total_documents if manifest else 0),
    ]

    for row_idx, (label, val) in enumerate(meta_items, start=3):
        ws_summary.cell(row=row_idx, column=1, value=label).font = bold_font
        ws_summary.cell(row=row_idx, column=1).fill = light_blue_fill
        ws_summary.cell(row=row_idx, column=2, value=str(val)).font = normal_font
        ws_summary.cell(row=row_idx, column=1).border = thin_border
        ws_summary.cell(row=row_idx, column=2).border = thin_border

    # KPI Summary Table
    ws_summary["A14"] = "إحصائيات النتائج"
    ws_summary["A14"].font = bold_font
    ws_summary["B14"] = "العدد"
    ws_summary["B14"].font = bold_font

    counts: Dict[str, int] = {}
    for f in findings:
        cat_key = f.conclusion_category.value if hasattr(f.conclusion_category, "value") else str(f.conclusion_category)
        counts[cat_key] = counts.get(cat_key, 0) + 1

    kpi_rows = [
        ("إجمالي المعايير المفحوصة", len(findings)),
        ("مطابق (Conforming)", counts.get(AuditConclusionCategory.CONFORMING.value, 0)),
        ("أدلة غير متوفرة بالنظام (Evidence Not Provided)", counts.get(AuditConclusionCategory.EVIDENCE_NOT_PROVIDED.value, 0)),
        ("حالة عدم مطابقة محتملة (Potential Nonconformity)", counts.get(AuditConclusionCategory.POTENTIAL_NONCONFORMITY.value, 0)),
        ("حالة عدم مطابقة مؤكدة (Verified Nonconformity)", counts.get(AuditConclusionCategory.VERIFIED_NONCONFORMITY.value, 0)),
        ("يتطلب مراجعة بشرية (Requires Human Review)", counts.get(AuditConclusionCategory.REQUIRES_HUMAN_REVIEW.value, 0)),
        ("غير منطبق (Not Applicable)", counts.get(AuditConclusionCategory.NOT_APPLICABLE.value, 0)),
    ]

    for idx, (lbl, cnt) in enumerate(kpi_rows, start=15):
        ws_summary.cell(row=idx, column=1, value=lbl).font = normal_font
        ws_summary.cell(row=idx, column=2, value=cnt).font = bold_font
        ws_summary.cell(row=idx, column=2).alignment = center_align
        ws_summary.cell(row=idx, column=1).border = thin_border
        ws_summary.cell(row=idx, column=2).border = thin_border

    ws_summary.column_dimensions["A"].width = 38
    ws_summary.column_dimensions["B"].width = 50

    # ==========================================
    # Sheet 2: Detailed Findings (سجل المعايير والأدلة)
    # ==========================================
    ws_findings = wb.create_sheet(title="سجل المعايير والأدلة")
    ws_findings.views.sheetView[0].rightToLeft = True

    finding_headers = [
        "الرمز", "بند الآيزو", "نص المعيار", "التصنيف والنتيجة",
        "حالة كفاية الأدلة", "نسبة تطابق النص", "ملخص الاستنتاج والمسوّغ",
        "حالة المراجعة البشرية", "موضع الاستدلال / ملف الدعم", "الاقتباس النصي الحرفي"
    ]

    for col_idx, h in enumerate(finding_headers, start=1):
        cell = ws_findings.cell(row=1, column=col_idx, value=h)
        cell.fill = navy_fill
        cell.font = header_font
        cell.alignment = center_align
        cell.border = thin_border

    for row_idx, fnd in enumerate(findings, start=2):
        top_loc = None
        if fnd.verification_details and fnd.verification_details.matched_locators:
            top_loc = fnd.verification_details.matched_locators[0]

        loc_coord = ""
        verbatim_cite = ""
        if top_loc:
            loc_coord = f"{top_loc.original_filename} [ص {top_loc.page_number}]"
            verbatim_cite = top_loc.verbatim_text
        elif fnd.absence_provenance:
            loc_coord = f"سجل الغياب: {fnd.absence_provenance.absence_record_id}"
            verbatim_cite = fnd.absence_provenance.explanatory_rationale

        cat_lbl = fnd.conclusion_category.ar_label if hasattr(fnd.conclusion_category, "ar_label") else str(fnd.conclusion_category)
        adeq_lbl = ""
        if fnd.verification_details and fnd.verification_details.adequacy_status:
            adeq = fnd.verification_details.adequacy_status
            adeq_lbl = adeq.ar_label if hasattr(adeq, "ar_label") else str(adeq)

        row_data = [
            fnd.item_code,
            fnd.clause_reference,
            fnd.criteria_text,
            cat_lbl,
            adeq_lbl,
            fnd.verification_details.candidate_similarity_score if fnd.verification_details else 0.0,
            fnd.summary_ar,
            fnd.review_state.ar_label if hasattr(fnd.review_state, "ar_label") else str(fnd.review_state),
            loc_coord,
            verbatim_cite,
        ]

        row_fill = alt_row_fill if row_idx % 2 == 0 else None
        for col_idx, val in enumerate(row_data, start=1):
            cell = ws_findings.cell(row=row_idx, column=col_idx, value=val)
            cell.font = normal_font
            cell.border = thin_border
            cell.alignment = right_align
            if row_fill:
                cell.fill = row_fill

    # Set column widths for findings
    col_widths = [12, 12, 30, 24, 20, 16, 40, 24, 30, 45]
    for idx, width in enumerate(col_widths, start=1):
        ws_findings.column_dimensions[get_column_letter(idx)].width = width

    # ==========================================
    # Sheet 3: Tamper-Evident Review History (سجل التعديلات المشفر)
    # ==========================================
    ws_history = wb.create_sheet(title="سجل التعديلات المشفر")
    ws_history.views.sheetView[0].rightToLeft = True

    hist_headers = [
        "التسلسل", "معرّف التعديل", "معرّف المعيار", "التصنيف السابق",
        "التصنيف المعتمد", "اسم المدقق", "الدور", "مسوّغ القرار",
        "التوقيت العالمي (UTC)", "بصمة السجل السابق (SHA-256)", "بصمة هذا السجل (SHA-256)"
    ]

    for col_idx, h in enumerate(hist_headers, start=1):
        cell = ws_history.cell(row=1, column=col_idx, value=h)
        cell.fill = gold_fill
        cell.font = Font(name="Arial", size=10, bold=True, color="000000")
        cell.alignment = center_align
        cell.border = thin_border

    if review_history:
        for row_idx, entry in enumerate(review_history, start=2):
            hist_row_data = [
                entry.get("entry_sequence", row_idx - 1),
                entry.get("entry_id", ""),
                entry.get("finding_id", ""),
                entry.get("previous_category", ""),
                entry.get("new_category", ""),
                entry.get("actor_username", ""),
                entry.get("actor_role", ""),
                entry.get("override_reason", ""),
                entry.get("timestamp_utc", ""),
                entry.get("previous_entry_hash", ""),
                entry.get("entry_hash_sha256", ""),
            ]
            for col_idx, val in enumerate(hist_row_data, start=1):
                cell = ws_history.cell(row=row_idx, column=col_idx, value=val)
                cell.font = normal_font
                cell.border = thin_border
                cell.alignment = right_align

    hist_widths = [10, 18, 16, 22, 22, 18, 16, 35, 24, 35, 35]
    for idx, width in enumerate(hist_widths, start=1):
        ws_history.column_dimensions[get_column_letter(idx)].width = width

    if output_path:
        out_p = Path(output_path)
        out_p.parent.mkdir(parents=True, exist_ok=True)
        wb.save(str(out_p))
        return out_p
    else:
        bio = io.BytesIO()
        wb.save(bio)
        return bio.getvalue()
