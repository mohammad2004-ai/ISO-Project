from pathlib import Path
import docx
import openpyxl
import pytest

from src.core.models import (
    ApplicableCriterion,
    AuditFinding,
    AuditSession,
    DossierManifest,
    EvidenceVerification,
    SourceLocator,
)
from src.core.state_types import AuditConclusionCategory, EvidenceAdequacyStatus
from src.exports.docx_exporter import generate_word_audit_report
from src.exports.excel_exporter import generate_excel_audit_workbook


@pytest.fixture
def sample_audit_data():
    session = AuditSession(
        session_id="SESS-TEST-EXP",
        entity_id="ZU-ENT-IT",
        checklist_id="ZU-CHK-COLLEGE-2026",
        checklist_version="2026.1",
        standard_id="ISO-21001-2025",
        standard_edition="2025",
        lead_auditor="د. إبراهيم - مدقق أول",
    )

    manifest = DossierManifest(
        manifest_id="MAN-EXP-01",
        session_id="SESS-TEST-EXP",
        manifest_hash_sha256="738acef70f25468e815bb60aa3ff1b67ac92ffbb97868bc6a89db9b71ea30509",
        total_documents=17,
    )

    findings = [
        AuditFinding(
            finding_id="FND-01",
            session_id="SESS-TEST-EXP",
            criterion_id="CRIT-01",
            item_code="CHK-COL-01",
            criteria_text="الهيكل التنظيمي",
            clause_reference="5.3",
            conclusion_category=AuditConclusionCategory.CONFORMING,
            summary_ar="تم التحقق من وجود الهيكل المعتمد والمحدث",
            verification_details=EvidenceVerification(
                verification_id="VER-01",
                criterion_id="CRIT-01",
                candidate_similarity_score=0.88,
                adequacy_status=EvidenceAdequacyStatus.SUFFICIENT,
                verification_notes="مطابق نصياً للمخطط التنظيمي للكلية",
                matched_locators=[
                    SourceLocator(
                        document_id="DOC-01",
                        original_filename="org_chart.docx",
                        file_hash_sha256="hash123",
                        page_number=1,
                        verbatim_text="الهيكل التنظيمي المعتمد لكلية تكنولوجيا المعلومات",
                        normalized_text="الهيكل التنظيمي المعتمد لكليه تكنولوجيا المعلومات",
                    )
                ],
            ),
        ),
        AuditFinding(
            finding_id="FND-02",
            session_id="SESS-TEST-EXP",
            criterion_id="CRIT-23",
            item_code="CHK-COL-23",
            criteria_text="آلية إدارة معايرة أجهزة الفحص والقياس**",
            clause_reference="7.1.5",
            conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
            summary_ar="معيار غير محسوم الانطباق ويتطلب قرار مدقق",
        ),
    ]

    return session, manifest, findings


def test_generate_word_audit_report(sample_audit_data, tmp_path):
    session, manifest, findings = sample_audit_data
    out_file = tmp_path / "test_report.docx"

    res_path = generate_word_audit_report(
        session=session,
        entity_name_ar="كلية تكنولوجيا المعلومات",
        checklist_title_ar="قائمة فحص الكليات",
        manifest=manifest,
        findings=findings,
        output_path=out_file,
    )

    assert out_file.is_file()
    assert out_file.stat().st_size > 5000

    # Verify that the generated file can be parsed by python-docx
    doc = docx.Document(str(out_file))
    assert len(doc.tables) >= 2
    full_text = "\n".join(p.text for p in doc.paragraphs)
    assert "جامعة الزرقاء" in full_text
    assert "ZU-AuditIntel" in full_text


def test_generate_excel_audit_workbook(sample_audit_data, tmp_path):
    session, manifest, findings = sample_audit_data
    out_file = tmp_path / "test_matrix.xlsx"

    res_path = generate_excel_audit_workbook(
        session=session,
        entity_name_ar="كلية تكنولوجيا المعلومات",
        checklist_title_ar="قائمة فحص الكليات",
        manifest=manifest,
        findings=findings,
        review_history=[
            {
                "entry_sequence": 1,
                "entry_id": "REV-001",
                "finding_id": "FND-02",
                "previous_category": "REQUIRES_HUMAN_REVIEW",
                "new_category": "NOT_APPLICABLE",
                "actor_username": "auditor.ibrahim",
                "actor_role": "LEAD_AUDITOR",
                "override_reason": "الكلية برمجية معفاة",
                "timestamp_utc": "2026-10-18T12:00:00Z",
                "previous_entry_hash": "0" * 64,
                "entry_hash_sha256": "ab" * 32,
            }
        ],
        output_path=out_file,
    )

    assert out_file.is_file()
    assert out_file.stat().st_size > 5000

    # Verify that the generated file can be parsed by openpyxl
    wb = openpyxl.load_workbook(str(out_file))
    assert "ملخص التدقيق" in wb.sheetnames
    assert "سجل المعايير والأدلة" in wb.sheetnames
    assert "سجل التعديلات المشفر" in wb.sheetnames
