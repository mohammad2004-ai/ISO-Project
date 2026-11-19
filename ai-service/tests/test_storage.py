from datetime import date, datetime
import pytest

from src.core.models import (
    AuditFinding,
    AuditSession,
    DossierDocument,
    DossierManifest,
    SourceLocator,
)
from src.core.state_types import AuditConclusionCategory, DocumentRole, IntakeExtractionStatus


def test_session_and_manifest_storage(temp_db):
    manager, repo = temp_db

    session = AuditSession(
        session_id="SESS-TEST-01",
        entity_id="ZU-ENT-IT",
        checklist_id="ZU-CHK-COLLEGE-2026",
        checklist_version="2026.1",
        standard_id="ZU-STD-ISO21001",
        standard_edition="2025",
        lead_auditor="د. محمد المومني",
        audit_date=date(2026, 5, 7),
    )
    repo.save_audit_session(session)

    saved_sess = repo.get_audit_session("SESS-TEST-01")
    assert saved_sess is not None
    assert saved_sess["entity_id"] == "ZU-ENT-IT"
    assert saved_sess["lead_auditor"] == "د. محمد المومني"

    # Save manifest with a locator
    doc = DossierDocument(
        document_id="DOC-TEST-01",
        original_filename="sample_checklist.docx",
        file_path="/fake/path.docx",
        file_hash_sha256="a" * 64,
        file_size_bytes=1024,
        document_role=DocumentRole.CHECKLIST,
        intake_status=IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
    )
    manifest = DossierManifest(
        manifest_id="MAN-TEST-01",
        session_id="SESS-TEST-01",
        manifest_hash_sha256="m" * 64,
        total_documents=1,
        documents=[doc],
    )
    locator = SourceLocator(
        document_id="DOC-TEST-01",
        original_filename="sample_checklist.docx",
        file_hash_sha256="a" * 64,
        table_index=0,
        row_index=1,
        cell_index=1,
        verbatim_text="الهيكل التنظيمي",
        normalized_text="الهيكل التنظيمي",
    )
    repo.save_dossier_manifest(manifest, locators=[locator])

    docs = repo.get_manifest_documents("MAN-TEST-01")
    assert len(docs) == 1
    assert docs[0]["document_id"] == "DOC-TEST-01"

    loc_count = repo.count_extracted_locators("DOC-TEST-01")
    assert loc_count == 1


def test_tamper_evident_review_ledger(temp_db):
    manager, repo = temp_db

    session_id = "SESS-LEDGER-01"
    session = AuditSession(
        session_id=session_id,
        entity_id="ZU-ENT-IT",
        checklist_id="ZU-CHK-COLLEGE-2026",
        checklist_version="2026.1",
        standard_id="ZU-STD-ISO21001",
        standard_edition="2025",
    )
    repo.save_audit_session(session)

    # Create 2 findings
    f1 = AuditFinding(
        finding_id="FIND-01",
        session_id=session_id,
        criterion_id="CHK-COL-01",
        item_code="CHK-COL-01",
        criteria_text="الهيكل التنظيمي",
        clause_reference="5.3",
        conclusion_category=AuditConclusionCategory.POTENTIAL_NONCONFORMITY,
        summary_ar="عدم اكتمال الهيكل",
    )
    f2 = AuditFinding(
        finding_id="FIND-02",
        session_id=session_id,
        criterion_id="CHK-COL-25",
        item_code="CHK-COL-25",
        criteria_text="استبانات رضا الطلبة",
        clause_reference="9.1.2",
        conclusion_category=AuditConclusionCategory.EVIDENCE_NOT_PROVIDED,
        summary_ar="لم تتوفر الاستبانات",
    )
    repo.save_audit_finding(f1)
    repo.save_audit_finding(f2)

    # 1. Auditor overrides Finding 1
    e1 = repo.record_review_override(
        session_id=session_id,
        finding_id="FIND-01",
        previous_category=AuditConclusionCategory.POTENTIAL_NONCONFORMITY,
        new_category=AuditConclusionCategory.CONFORMING,
        actor_username="lead_auditor_1",
        actor_role="LEAD_AUDITOR",
        override_reason="تم إبراز الهيكل المعتمد والمحدث ورقياً أثناء الزيارة الميدانية",
    )
    assert e1.entry_sequence == 1
    assert e1.previous_entry_hash == "0" * 64

    # 2. Auditor confirms Finding 2
    e2 = repo.record_review_override(
        session_id=session_id,
        finding_id="FIND-02",
        previous_category=AuditConclusionCategory.EVIDENCE_NOT_PROVIDED,
        new_category=AuditConclusionCategory.VERIFIED_NONCONFORMITY,
        actor_username="lead_auditor_1",
        actor_role="LEAD_AUDITOR",
        override_reason="تأكد عدم تطبيق استبانات الطلبة للفصل الحالي بعد مقابلة العميد",
    )
    assert e2.entry_sequence == 2
    assert e2.previous_entry_hash == e1.entry_hash_sha256

    # Verify unbroken chain
    valid, msg = repo.verify_session_audit_trail(session_id)
    assert valid is True
    assert "verified" in msg

    # 3. Simulate out-of-band tampering: directly mutate Entry 1 in SQLite
    with manager.get_connection() as conn:
        conn.execute(
            "UPDATE audit_review_history SET override_reason = 'tampered reason' WHERE entry_id = ?;",
            (e1.entry_id,),
        )
        conn.commit()

    # Verify that tampering is immediately detected!
    valid_after_tamper, tamper_msg = repo.verify_session_audit_trail(session_id)
    assert valid_after_tamper is False
    assert "tampered" in tamper_msg or "broken" in tamper_msg
