import pytest
from datetime import date
from src.core.models import AuditFinding, AuditSession
from src.core.state_types import AuditConclusionCategory
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository


def test_ledger_tamper_detection_capabilities(tmp_path):
    db_file = tmp_path / "tamper_test.db"
    mgr = DatabaseManager(db_path=db_file)
    repo = AuditRepository(manager=mgr)

    session_id = "SESS-TAMPER-TEST"
    session = AuditSession(
        session_id=session_id,
        entity_id="ZU-ENT-IT",
        checklist_id="ZU-CHK-COLLEGE-2026",
        checklist_version="2026.1",
        standard_id="ISO-21001-2025",
        standard_edition="2025",
    )
    repo.save_audit_session(session)

    # Create 3 findings
    for i in range(1, 4):
        f = AuditFinding(
            finding_id=f"FND-{i:02d}",
            session_id=session_id,
            criterion_id=f"CRIT-{i:02d}",
            item_code=f"CHK-COL-{i:02d}",
            criteria_text=f"معيار تجريبي {i}",
            clause_reference=f"5.{i}",
            conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
            summary_ar="بحاجة لقرار مدقق",
        )
        repo.save_audit_finding(f)

    # 1. Record 3 chained overrides
    e1 = repo.record_review_override(
        session_id=session_id,
        finding_id="FND-01",
        previous_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
        new_category=AuditConclusionCategory.CONFORMING,
        actor_username="auditor_lead",
        actor_role="LEAD_AUDITOR",
        override_reason="تم التحقق من الوثيقة المعتمدة ميدانياً",
    )
    e2 = repo.record_review_override(
        session_id=session_id,
        finding_id="FND-02",
        previous_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
        new_category=AuditConclusionCategory.NOT_APPLICABLE,
        actor_username="auditor_lead",
        actor_role="LEAD_AUDITOR",
        override_reason="الكلية معفاة تشغيلياً",
    )
    e3 = repo.record_review_override(
        session_id=session_id,
        finding_id="FND-03",
        previous_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
        new_category=AuditConclusionCategory.VERIFIED_NONCONFORMITY,
        actor_username="auditor_lead",
        actor_role="LEAD_AUDITOR",
        override_reason="عدم وجود الوثيقة إطلاقاً",
    )

    # Verify initial chain integrity
    is_valid, msg = repo.verify_session_audit_trail(session_id)
    assert is_valid is True
    assert "3 entries cryptographically sound" in msg

    # TEST A: Mutate rationale of entry 2 (out-of-band SQL update)
    with mgr.get_connection() as conn:
        conn.execute(
            "UPDATE audit_review_history SET override_reason = 'بيان معدل غير مصرح به' WHERE entry_id = ?;",
            (e2.entry_id,),
        )
        conn.commit()

    is_valid, msg = repo.verify_session_audit_trail(session_id)
    assert is_valid is False
    assert "tampered at sequence #2" in msg
    assert "recalculated hash does not match" in msg

    # Restore entry 2 rationale
    with mgr.get_connection() as conn:
        conn.execute(
            "UPDATE audit_review_history SET override_reason = ? WHERE entry_id = ?;",
            (e2.override_reason, e2.entry_id),
        )
        conn.commit()
    assert repo.verify_session_audit_trail(session_id)[0] is True

    # TEST B: Delete intermediate entry 2 (sequence gap and broken link)
    with mgr.get_connection() as conn:
        conn.execute("DELETE FROM audit_review_history WHERE entry_id = ?;", (e2.entry_id,))
        conn.commit()

    is_valid, msg = repo.verify_session_audit_trail(session_id)
    assert is_valid is False
    assert "Audit trail broken at sequence #3" in msg

    # TEST C: Delete head entry 1
    # First restore e2
    with mgr.get_connection() as conn:
        conn.execute(
            """
            INSERT INTO audit_review_history (
                entry_id, session_id, finding_id, entry_sequence,
                previous_category, new_category, actor_username, actor_role,
                override_reason, timestamp_utc, previous_entry_hash, entry_hash_sha256
            ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?);
            """,
            (
                e2.entry_id, e2.session_id, e2.finding_id, e2.entry_sequence,
                e2.previous_category.value, e2.new_category.value,
                e2.actor_username, e2.actor_role, e2.override_reason,
                e2.timestamp_utc, e2.previous_entry_hash, e2.entry_hash_sha256,
            )
        )
        conn.execute("DELETE FROM audit_review_history WHERE entry_id = ?;", (e1.entry_id,))
        conn.commit()

    is_valid, msg = repo.verify_session_audit_trail(session_id)
    assert is_valid is False
    assert "Audit trail broken at sequence #2" in msg
