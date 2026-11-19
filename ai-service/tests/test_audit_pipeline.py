import pytest
from pathlib import Path

from src.core.state_types import AuditConclusionCategory, HumanReviewState
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository
from src.workflow.audit_pipeline import AuditPipeline


@pytest.fixture
def temp_pipeline(tmp_path):
    db_file = tmp_path / "test_pipeline.db"
    db_mgr = DatabaseManager(db_path=db_file)
    repo = AuditRepository(manager=db_mgr)
    pipeline = AuditPipeline(repository=repo)
    return pipeline, repo


def test_end_to_end_audit_pipeline(temp_pipeline, reference_dir):
    pipeline, repo = temp_pipeline

    # 1. Create audit session for IT Faculty
    session = pipeline.create_session(
        entity_id="ZU-ENT-IT",
        checklist_id="ZU-CHK-COLLEGE-2026",
        standard_id="ISO-21001-2025",
        lead_auditor="د. إبراهيم - مدقق أول",
        audit_team="لجنة الجودة الداخلية",
    )
    assert session.session_id.startswith("SESS-")
    assert session.status == "DRAFT"

    # 2. Ingest Reference Dossier (LAST DRAFT folder)
    manifest, locators = pipeline.ingest_dossier(session.session_id, reference_dir)
    assert manifest.total_documents == 17
    assert len(locators) > 300

    # 3. Run Audit Evaluation
    findings = pipeline.run_audit(
        session_id=session.session_id,
        existing_manifest=manifest,
        existing_locators=locators,
    )
    assert len(findings) >= 25

    # 4. Verify that conditional items CHK-COL-23 and CHK-COL-24 are REQUIRES_HUMAN_REVIEW
    fnd_23 = next(f for f in findings if f.item_code == "CHK-COL-23")
    fnd_24 = next(f for f in findings if f.item_code == "CHK-COL-24")
    assert fnd_23.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert fnd_24.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW

    # 5. Verify that findings were persisted to database
    db_findings = pipeline.get_findings(session.session_id)
    assert len(db_findings) == len(findings)

    # 6. Apply human review override with SHA-256 hash chaining
    override_entry = pipeline.record_human_override(
        session_id=session.session_id,
        finding_id=fnd_23.finding_id,
        new_category=AuditConclusionCategory.NOT_APPLICABLE,
        actor_username="auditor.ibrahim",
        actor_role="LEAD_AUDITOR",
        override_reason="الكلية أكاديمية برمجية ولا تمتلك أجهزة قياس تتطلب معايرة مخبرية",
    )
    assert override_entry.entry_sequence == 1
    assert override_entry.previous_entry_hash == "0" * 64
    assert len(override_entry.entry_hash_sha256) == 64

    # 7. Apply a second override and verify sequential chaining
    override_entry_2 = pipeline.record_human_override(
        session_id=session.session_id,
        finding_id=fnd_24.finding_id,
        new_category=AuditConclusionCategory.NOT_APPLICABLE,
        actor_username="auditor.ibrahim",
        actor_role="LEAD_AUDITOR",
        override_reason="مختبرات الكلية حاسوبية ولا تتعامل مع نفايات طبية أو بيولوجية",
    )
    assert override_entry_2.entry_sequence == 2
    assert override_entry_2.previous_entry_hash == override_entry.entry_hash_sha256

    # 8. Verify unbroken audit trail integrity
    is_valid, msg = pipeline.verify_integrity(session.session_id)
    assert is_valid is True
    assert "verified" in msg.lower()
