import base64
import hashlib
import httpx
import pymupdf
import docx
from fastapi.testclient import TestClient

from config.settings import settings
from src.agents.inference.local_engine import LocalInferenceEngine
from src.api.server import create_app
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository


def _build_test_client(tmp_path):
    repo = AuditRepository(manager=DatabaseManager(db_path=str(tmp_path / "api_test.db")))
    app = create_app(
        repository=repo,
        checkpoint_db_path=str(tmp_path / "cp_test.db"),
        service_token="test-zu-ai-service-token",
    )
    return TestClient(app, headers={"X-ZU-AI-Service-Token": "test-zu-ai-service-token"}), repo


def test_health_reports_configured_default_when_ollama_unreachable(tmp_path, monkeypatch):
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19999")
    monkeypatch.delenv("ZU_LOCAL_MODEL", raising=False)
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19999")

    client, _ = _build_test_client(tmp_path)
    resp = client.get("/health")
    assert resp.status_code == 200
    body = resp.json()
    assert body["status"] == "healthy"
    assert body["air_gapped"] is True
    assert body["configured_model"] == "qwen2.5:3b"
    assert body["ollama_connected"] is False
    assert body["ollama_model_ready"] is False


def test_local_engine_exact_model_tag_check_rejects_partial_tag_match(monkeypatch):
    class _FakeResponse:
        status_code = 200
        text = "{}"

        def json(self):
            return {"models": [{"name": "qwen2.5:0.5b"}]}

    class _FakeClient:
        def __init__(self, *args, **kwargs):
            pass

        def __enter__(self):
            return self

        def __exit__(self, exc_type, exc, tb):
            return False

        def get(self, url):
            return _FakeResponse()

    monkeypatch.setattr(httpx, "Client", _FakeClient)

    eng_3b = LocalInferenceEngine(host="http://localhost:11434", model_name="qwen2.5:3b")
    h3b = eng_3b.check_health(force_refresh=True)
    assert h3b.is_connected is True
    assert h3b.is_model_ready is False

    eng_05b = LocalInferenceEngine(host="http://localhost:11434", model_name="qwen2.5:0.5b")
    h05b = eng_05b.check_health(force_refresh=True)
    assert h05b.is_connected is True
    assert h05b.is_model_ready is True


def test_analyze_item_falls_back_gracefully_when_ollama_offline(tmp_path, monkeypatch):
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19999")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19999")

    client, _ = _build_test_client(tmp_path)
    ev_text = "خطة التثقيف الصحي المعتمدة لعام 2026 موقعة من مدير المركز الصحي ومرفق سجل المحاضرات الشهرية."
    payload = {
        "session_id": "SESS-API-001",
        "criterion": {
            "criterion_id": "HC-8.5.1-01",
            "item_code": "8.5.1-01",
            "criteria_text": "هل توجد خطة سنوية معتمدة للتثقيف الصحي في المركز الصحي؟",
            "clause_reference": "ISO 21001:2025 - 8.5.1",
        },
        "evidences": [
            {
                "document_id": "DOC-HC-1",
                "document_code": "HC-PLAN-2026",
                "original_filename": "health_education_plan_2026.pdf",
                "sha256_hash": hashlib.sha256(ev_text.encode("utf-8")).hexdigest(),
                "page_number": 1,
                "paragraph_index": 1,
                "text": ev_text,
            }
        ],
        "persist_session": False,
    }
    resp = client.post("/api/v1/analyze-item", json=payload)
    assert resp.status_code == 200
    body = resp.json()
    assert body["advisory_only"] is True
    assert body["degraded_mode"] is True
    assert body["finding"]["review_state"] == "PROPOSED_BY_SYSTEM"
    assert len(body["traces"]) >= 1


def test_analyze_audit_persists_session_findings_and_traces(tmp_path, monkeypatch):
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19999")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19999")

    client, repo = _build_test_client(tmp_path)
    ev_text = "كشف الكادر الطبي والتمريضي المعتمد في المركز الصحي لعام 2026."
    payload = {
        "session_id": "SESS-BATCH-001",
        "entity_code": "HEALTH_CENTER",
        "items": [
            {
                "criterion_id": "HC-7.1.1-01",
                "item_code": "7.1.1-01",
                "criteria_text": "توفير الموارد الطبية والتمريضية المعتمدة في المركز الصحي",
                "clause_reference": "ISO 21001:2025 - 7.1.1",
            },
            {
                "criterion_id": "HC-8.2.1-02",
                "item_code": "8.2.1-02",
                "criteria_text": "إجراءات متابعة شكاوى المرضى والطلبة المراجعين",
                "clause_reference": "ISO 21001:2025 - 8.2.1",
            },
        ],
        "evidences": [
            {
                "document_id": "DOC-HC-2",
                "original_filename": "clinic_staffing_2026.pdf",
                "sha256_hash": hashlib.sha256(ev_text.encode("utf-8")).hexdigest(),
                "page_number": 1,
                "paragraph_index": 1,
                "text": ev_text,
            }
        ],
        "persist_session": True,
    }
    resp = client.post("/api/v1/analyze-audit", json=payload)
    assert resp.status_code == 200
    body = resp.json()
    assert body["advisory_only"] is True
    assert body["entity_code"] == "HEALTH_CENTER"
    assert body["findings_count"] == 2
    assert sum(body["summary_by_category"].values()) == 2
    assert repo.get_audit_session("SESS-BATCH-001") is not None
    assert len(repo.list_findings_for_session("SESS-BATCH-001")) == 2


def test_analyze_audit_rejects_empty_items(tmp_path):
    client, _ = _build_test_client(tmp_path)
    resp = client.post("/api/v1/analyze-audit", json={"session_id": "SESS-EMPTY", "items": []})
    assert resp.status_code == 422


def test_analyze_audit_echoes_correlation_id_and_extracts_base64_pdf_and_docx(tmp_path, monkeypatch):
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19999")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19999")

    # Generate real native searchable PDF in memory
    pdf_path = tmp_path / "hc_protocol.pdf"
    pdf_doc = pymupdf.open()
    page = pdf_doc.new_page()
    page.insert_text((72, 72), "Health Center emergency infection control protocol approved 2026.")
    pdf_doc.save(str(pdf_path))
    pdf_doc.close()
    pdf_bytes = pdf_path.read_bytes()
    pdf_sha = hashlib.sha256(pdf_bytes).hexdigest()

    # Generate real DOCX in memory
    docx_path = tmp_path / "hc_staffing.docx"
    word_doc = docx.Document()
    word_doc.add_paragraph("Approved physician and nursing staffing roster 2026.")
    word_doc.save(str(docx_path))
    docx_bytes = docx_path.read_bytes()
    docx_sha = hashlib.sha256(docx_bytes).hexdigest()

    client, repo = _build_test_client(tmp_path)
    corr_id = "corr-dev06-test-001"

    ready_resp = client.get("/ready", headers={"X-Correlation-ID": corr_id})
    assert ready_resp.status_code == 200
    assert ready_resp.headers.get("X-Correlation-ID") == corr_id
    ready_body = ready_resp.json()
    assert ready_body["service_ready"] is True
    assert ready_body["db_ready"] is True
    assert ready_body["inference_ready"] is False
    assert ready_body["status"] == "degraded_no_inference"
    assert ready_body["correlation_id"] == corr_id

    payload = {
        "session_id": "SESS-B64-001",
        "audit_id": "00000000-0000-0000-0000-000000000101",
        "correlation_id": corr_id,
        "entity_code": "HEALTH_CENTER",
        "standard_code": "ISO21001:2025",
        "scope_snapshot_sha256": "b" * 64,
        "evidence_version_ids": ["EV-VER-1", "EV-VER-2"],
        "items": [
            {
                "criterion_id": "REQ-8.5.1",
                "iso_requirement_id": "REQ-8.5.1",
                "clause_number": "8.5.1",
                "item_code": "HC-8.5.1",
                "criteria_text": "Health Center emergency infection control protocol and nursing staffing roster",
                "clause_reference": "ISO 21001:2025 - 8.5.1",
            }
        ],
        "evidences": [
            {
                "document_id": "EVDOC-1",
                "evidence_document_id": "EVDOC-1",
                "evidence_version_id": "EV-VER-1",
                "version_number": 1,
                "original_filename": "hc_protocol.pdf",
                "mime_type": "application/pdf",
                "sha256_hash": pdf_sha,
                "content_base64": base64.b64encode(pdf_bytes).decode("ascii"),
            },
            {
                "document_id": "EVDOC-2",
                "evidence_document_id": "EVDOC-2",
                "evidence_version_id": "EV-VER-2",
                "version_number": 2,
                "original_filename": "hc_staffing.docx",
                "mime_type": "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                "sha256_hash": docx_sha,
                "content_base64": base64.b64encode(docx_bytes).decode("ascii"),
            },
        ],
        "persist_session": False,
    }
    resp = client.post("/api/v1/analyze-audit", json=payload, headers={"X-Correlation-ID": corr_id})
    assert resp.status_code == 200
    assert resp.headers.get("X-Correlation-ID") == corr_id
    body = resp.json()
    assert body["correlation_id"] == corr_id
    assert body["used_llm_inference"] is False
    assert body["degraded_mode"] is True
    assert body["execution_status"] == "DEGRADED_NO_LLM"
    assert body["evaluated_evidence_version_ids"] == ["EV-VER-1", "EV-VER-2"]
    assert body["extraction_warnings"] == []
    assert body["findings_count"] == 1
    assert body["traces_count"] >= 1


def test_analyze_audit_flags_scanned_pdf_ocr_required_and_rejects_bad_sha256(tmp_path, monkeypatch):
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19999")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19999")

    # Create a blank/image-only PDF (0 native text blocks -> OCR_REQUIRED)
    scan_pdf = tmp_path / "scanned_scan_only.pdf"
    doc = pymupdf.open()
    doc.new_page()
    doc.save(str(scan_pdf))
    doc.close()
    scan_bytes = scan_pdf.read_bytes()
    scan_sha = hashlib.sha256(scan_bytes).hexdigest()

    client, _ = _build_test_client(tmp_path)

    # First verify SHA-256 mismatch is rejected with HTTP 422
    bad_payload = {
        "session_id": "SESS-BAD-SHA",
        "items": [
            {
                "criterion_id": "REQ-1",
                "item_code": "1",
                "criteria_text": "Test criterion",
                "clause_reference": "4.1",
            }
        ],
        "evidences": [
            {
                "document_id": "DOC-BAD",
                "original_filename": "scanned_scan_only.pdf",
                "sha256_hash": "f" * 64,
                "content_base64": base64.b64encode(scan_bytes).decode("ascii"),
            }
        ],
    }
    bad_resp = client.post("/api/v1/analyze-audit", json=bad_payload)
    assert bad_resp.status_code == 422

    # Valid scanned PDF produces honest OCR_REQUIRED warning & epistemic uncertainty
    ocr_payload = {
        "session_id": "SESS-OCR-1",
        "items": [
            {
                "criterion_id": "REQ-2",
                "item_code": "2",
                "criteria_text": "Health Center scanned policy proof",
                "clause_reference": "7.5",
            }
        ],
        "evidences": [
            {
                "document_id": "DOC-SCAN",
                "evidence_version_id": "EV-VER-SCAN",
                "original_filename": "scanned_scan_only.pdf",
                "sha256_hash": scan_sha,
                "content_base64": base64.b64encode(scan_bytes).decode("ascii"),
            }
        ],
        "persist_session": False,
    }
    ocr_resp = client.post("/api/v1/analyze-audit", json=ocr_payload)
    assert ocr_resp.status_code == 200
    ocr_body = ocr_resp.json()
    assert ocr_body["used_llm_inference"] is False
    assert any("OCR" in w for w in ocr_body["extraction_warnings"])
    assert any("OCR" in u for u in ocr_body["epistemic_summary"]["uncertainties"])
