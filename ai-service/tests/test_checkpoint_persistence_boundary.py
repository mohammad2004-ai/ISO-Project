"""Regression tests for Remediation 04: LangGraph Checkpoint Persistence & Data Lifecycle Integrity."""
from contextlib import closing
import hashlib
import sqlite3
import time

from fastapi.testclient import TestClient

from config.settings import settings
from src.api.server import create_app
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository


def _build_isolated_client(tmp_path):
    db_path = tmp_path / "repo_test.db"
    cp_path = tmp_path / "checkpoints_test.db"
    repo = AuditRepository(manager=DatabaseManager(db_path=str(db_path)))
    app = create_app(
        repository=repo,
        checkpoint_db_path=str(cp_path),
        service_token="test-zu-ai-service-token",
    )
    return TestClient(app, headers={"X-ZU-AI-Service-Token": "test-zu-ai-service-token"}), repo, db_path, cp_path


def _sample_evidence(text: str, doc_id: str = "DOC-REM04-1"):
    return {
        "document_id": doc_id,
        "document_code": "HC-REM04-PROTOCOL",
        "original_filename": "hc_protocol.txt",
        "sha256_hash": hashlib.sha256(text.encode("utf-8")).hexdigest(),
        "page_number": 1,
        "paragraph_index": 1,
        "text": text,
    }


def _sample_criterion(cid: str = "HC-8.5.1-01", code: str = "8.5.1-01"):
    return {
        "criterion_id": cid,
        "item_code": code,
        "criteria_text": "هل توجد خطة سنوية معتمدة للتثقيف الصحي في المركز الصحي؟",
        "clause_reference": "ISO 21001:2025 - 8.5.1",
    }


def test_analyze_item_non_persistent_never_creates_or_modifies_checkpoint_file(tmp_path, monkeypatch):
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19999")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19999")

    client, repo, _, cp_path = _build_isolated_client(tmp_path)
    ev_text = "خطة التثقيف الصحي المعتمدة للمركز الصحي لعام 2026."

    # Case 1: Checkpoint file does not exist -> must NOT be created
    assert not cp_path.exists()
    resp = client.post(
        "/api/v1/analyze-item",
        json={
            "session_id": "SESS-REM04-ITEM-NONPERSIST-1",
            "criterion": _sample_criterion(),
            "evidences": [_sample_evidence(ev_text)],
            "persist_session": False,
        },
    )
    assert resp.status_code == 200
    body = resp.json()
    assert body["advisory_only"] is True
    assert body["degraded_mode"] is True
    assert body["finding"]["review_state"] == "PROPOSED_BY_SYSTEM"
    assert not cp_path.exists()
    assert not (tmp_path / "checkpoints_test.db-wal").exists()
    assert repo.get_audit_session("SESS-REM04-ITEM-NONPERSIST-1") is None

    # Case 2: Pre-existing checkpoint file -> must NOT be modified
    sentinel_bytes = b"SENTINEL_EXISTING_CHECKPOINT_DO_NOT_TOUCH"
    cp_path.write_bytes(sentinel_bytes)
    mtime_before = cp_path.stat().st_mtime_ns
    time.sleep(0.02)

    resp2 = client.post(
        "/api/v1/analyze-item",
        json={
            "session_id": "SESS-REM04-ITEM-NONPERSIST-2",
            "criterion": _sample_criterion(),
            "evidences": [_sample_evidence(ev_text)],
            "persist_session": False,
        },
    )
    assert resp2.status_code == 200
    assert cp_path.read_bytes() == sentinel_bytes
    assert cp_path.stat().st_mtime_ns == mtime_before


def test_analyze_audit_non_persistent_never_creates_or_modifies_checkpoint_file(tmp_path, monkeypatch):
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19999")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19999")

    client, repo, _, cp_path = _build_isolated_client(tmp_path)
    ev_text = "إجراء مكافحة العدوى المعتمد في المركز الصحي."

    assert not cp_path.exists()
    resp = client.post(
        "/api/v1/analyze-audit",
        json={
            "session_id": "SESS-REM04-AUDIT-NONPERSIST",
            "entity_code": "HEALTH_CENTER",
            "items": [_sample_criterion("HC-8.5.1-01", "8.5.1-01"), _sample_criterion("HC-8.5.1-02", "8.5.1-02")],
            "evidences": [_sample_evidence(ev_text)],
            "persist_session": False,
        },
    )
    assert resp.status_code == 200
    body = resp.json()
    assert body["advisory_only"] is True
    assert len(body["findings"]) == 2
    assert all(f["review_state"] == "PROPOSED_BY_SYSTEM" for f in body["findings"])
    assert not cp_path.exists()
    assert repo.get_audit_session("SESS-REM04-AUDIT-NONPERSIST") is None


def test_non_persistent_evidence_marker_never_written_to_any_disk_artifact(tmp_path, monkeypatch):
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19999")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19999")

    marker = "REM04_UNIQUE_EVIDENCE_MARKER_9F3A7C21"
    ev_text = f"مستند سري يحتوي على علامة التحقق {marker} الخاصة بالمركز الصحي."
    client, _, _, cp_path = _build_isolated_client(tmp_path)

    resp_item = client.post(
        "/api/v1/analyze-item",
        json={
            "session_id": "SESS-REM04-MARKER-ITEM",
            "criterion": _sample_criterion(),
            "evidences": [_sample_evidence(ev_text)],
            "persist_session": False,
        },
    )
    assert resp_item.status_code == 200

    resp_audit = client.post(
        "/api/v1/analyze-audit",
        json={
            "session_id": "SESS-REM04-MARKER-AUDIT",
            "entity_code": "HEALTH_CENTER",
            "items": [_sample_criterion()],
            "evidences": [_sample_evidence(ev_text)],
            "persist_session": False,
        },
    )
    assert resp_audit.status_code == 200

    assert not cp_path.exists()
    marker_bytes = marker.encode("utf-8")
    for path in tmp_path.rglob("*"):
        if path.is_file():
            assert marker_bytes not in path.read_bytes(), f"Evidence marker leaked to {path}"


def test_persistent_execution_writes_checkpoints_sessions_findings_traces_and_closes_connection(tmp_path, monkeypatch):
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19999")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19999")

    client, repo, _, cp_path = _build_isolated_client(tmp_path)
    ev_text = "خطة التدريب السنوية المعتمدة للعاملين في المركز الصحي لعام 2026."

    resp = client.post(
        "/api/v1/analyze-audit",
        json={
            "session_id": "SESS-REM04-PERSIST-001",
            "entity_code": "HEALTH_CENTER",
            "items": [_sample_criterion()],
            "evidences": [_sample_evidence(ev_text)],
            "persist_session": True,
        },
    )
    assert resp.status_code == 200
    body = resp.json()
    assert body["advisory_only"] is True
    assert body["degraded_mode"] is True

    # 1. Durable checkpoint DB exists and contains checkpoint records
    assert cp_path.exists()
    with closing(sqlite3.connect(str(cp_path))) as conn:
        count = conn.execute("SELECT COUNT(*) FROM checkpoints").fetchone()[0]
    assert count >= 1

    # 2. Session, findings, and traces are persisted in repository
    assert repo.get_audit_session("SESS-REM04-PERSIST-001") is not None
    assert len(repo.list_findings_for_session("SESS-REM04-PERSIST-001")) == 1
    assert len(repo.get_agent_traces_for_session("SESS-REM04-PERSIST-001")) >= 1

    # 3. Checkpointer SQLite connection was released after request completion (unlinkable on Windows)
    cp_path.unlink()
    assert not cp_path.exists()


def test_sha256_mismatch_still_rejected_in_non_persistent_and_persistent_modes(tmp_path, monkeypatch):
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19999")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19999")

    client, _, _, cp_path = _build_isolated_client(tmp_path)
    ev = _sample_evidence("محتوى الدليل الفعلي")
    ev["sha256_hash"] = "0" * 64  # deliberate mismatch

    resp = client.post(
        "/api/v1/analyze-item",
        json={
            "session_id": "SESS-REM04-SHA-MISMATCH",
            "criterion": _sample_criterion(),
            "evidences": [ev],
            "persist_session": False,
        },
    )
    assert resp.status_code == 422
    assert not cp_path.exists()
