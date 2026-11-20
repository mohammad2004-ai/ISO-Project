"""Regression tests for Remediation 05: AI Service Trust Boundary, Loopback Enforcement & Deployment Binding."""
import hashlib

from fastapi.testclient import TestClient
import pytest

from config.settings import (
    ConfigurationError,
    Settings,
    is_loopback_host,
    validate_startup_configuration,
)
from src.agents.inference.local_engine import AirGapViolationError, LocalInferenceEngine
import src.api.server as server_mod
from src.api.server import SERVICE_TOKEN_HEADER, create_app, main as api_main
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository


TEST_TOKEN = "rem05-isolated-test-token-12345"


def _sample_analyze_item_payload(session_id: str = "SESS-REM05-ITEM"):
    ev_text = "خطة التثقيف الصحي المعتمدة للمركز الصحي."
    return {
        "session_id": session_id,
        "criterion": {
            "criterion_id": "HC-8.5.1-01",
            "item_code": "8.5.1-01",
            "criteria_text": "هل توجد خطة سنوية معتمدة للتثقيف الصحي؟",
            "clause_reference": "ISO 21001:2025 - 8.5.1",
        },
        "evidences": [
            {
                "document_id": "DOC-REM05-1",
                "document_code": "HC-PLAN-2026",
                "original_filename": "plan.txt",
                "sha256_hash": hashlib.sha256(ev_text.encode("utf-8")).hexdigest(),
                "page_number": 1,
                "paragraph_index": 1,
                "text": ev_text,
            }
        ],
        "persist_session": False,
    }


def _sample_analyze_audit_payload(session_id: str = "SESS-REM05-AUDIT", persist: bool = True):
    ev_text = "سجل التدريب المعتمد للمركز الصحي."
    return {
        "session_id": session_id,
        "entity_code": "HEALTH_CENTER",
        "items": [
            {
                "criterion_id": "HC-7.1.1-01",
                "item_code": "7.1.1-01",
                "criteria_text": "توفير الموارد المعتمدة في المركز الصحي",
                "clause_reference": "ISO 21001:2025 - 7.1.1",
            }
        ],
        "evidences": [
            {
                "document_id": "DOC-REM05-2",
                "original_filename": "staffing.txt",
                "sha256_hash": hashlib.sha256(ev_text.encode("utf-8")).hexdigest(),
                "page_number": 1,
                "paragraph_index": 1,
                "text": ev_text,
            }
        ],
        "persist_session": persist,
    }


def test_analysis_and_ready_endpoints_reject_missing_and_wrong_credentials_and_write_nothing(tmp_path, monkeypatch):
    monkeypatch.setattr("config.settings.settings.OLLAMA_HOST", "http://127.0.0.1:19999")
    db_path = tmp_path / "auth_repo.db"
    cp_path = tmp_path / "auth_cp.db"
    repo = AuditRepository(manager=DatabaseManager(db_path=str(db_path)))
    app = create_app(
        repository=repo,
        checkpoint_db_path=str(cp_path),
        service_token=TEST_TOKEN,
    )
    client = TestClient(app)

    # Missing credential -> 401 on analyze-item, analyze-audit, and /ready
    assert client.post("/api/v1/analyze-item", json=_sample_analyze_item_payload()).status_code == 401
    assert client.post("/api/v1/analyze-audit", json=_sample_analyze_audit_payload(persist=True)).status_code == 401
    assert client.get("/ready").status_code == 401

    # Wrong credential -> 401 on analyze-item, analyze-audit, and /ready
    wrong_headers = {SERVICE_TOKEN_HEADER: "wrong-token"}
    assert client.post("/api/v1/analyze-item", json=_sample_analyze_item_payload(), headers=wrong_headers).status_code == 401
    assert client.post("/api/v1/analyze-audit", json=_sample_analyze_audit_payload(persist=True), headers=wrong_headers).status_code == 401
    assert client.get("/ready", headers=wrong_headers).status_code == 401

    # CORS Origin header cannot bypass authentication
    cors_headers = {"Origin": "http://localhost:5173"}
    assert client.post("/api/v1/analyze-audit", json=_sample_analyze_audit_payload(persist=True), headers=cors_headers).status_code == 401

    # No repository sessions or checkpoint DB created by rejected requests
    assert repo.get_audit_session("SESS-REM05-AUDIT") is None
    assert not cp_path.exists()

    # Valid credential -> 200 on all protected endpoints
    ok_headers = {SERVICE_TOKEN_HEADER: TEST_TOKEN}
    assert client.get("/ready", headers=ok_headers).status_code == 200
    assert client.post("/api/v1/analyze-item", json=_sample_analyze_item_payload(), headers=ok_headers).status_code == 200
    assert client.post("/api/v1/analyze-audit", json=_sample_analyze_audit_payload(persist=False), headers=ok_headers).status_code == 200


def test_unconfigured_server_token_fails_closed_with_503(tmp_path):
    repo = AuditRepository(manager=DatabaseManager(db_path=str(tmp_path / "unconf_repo.db")))
    app = create_app(
        repository=repo,
        checkpoint_db_path=str(tmp_path / "unconf_cp.db"),
        service_token="",
    )
    client = TestClient(app)
    assert client.post("/api/v1/analyze-item", json=_sample_analyze_item_payload()).status_code == 503
    assert client.post("/api/v1/analyze-audit", json=_sample_analyze_audit_payload(persist=False)).status_code == 503
    assert client.get("/ready").status_code == 503


def test_health_redacts_internal_details_when_unauthenticated_and_exposes_when_authenticated(tmp_path, monkeypatch):
    monkeypatch.setattr("config.settings.settings.OLLAMA_HOST", "http://127.0.0.1:19999")
    repo = AuditRepository(manager=DatabaseManager(db_path=str(tmp_path / "health_repo.db")))
    app = create_app(
        repository=repo,
        checkpoint_db_path=str(tmp_path / "health_cp.db"),
        service_token=TEST_TOKEN,
    )
    client = TestClient(app)

    unauth = client.get("/health")
    assert unauth.status_code == 200
    ubody = unauth.json()
    assert ubody["status"] == "healthy"
    assert ubody["process_healthy"] is True
    assert ubody["configured_model"] is None
    assert ubody["ollama_host"] is None
    assert ubody["available_models"] == []
    assert ubody["configuration_warnings"] == []
    assert ubody["error_message"] is None

    auth = client.get("/health", headers={SERVICE_TOKEN_HEADER: TEST_TOKEN})
    assert auth.status_code == 200
    abody = auth.json()
    assert abody["configured_model"] is not None
    assert abody["ollama_host"] is not None


@pytest.mark.parametrize("host_url", [
    "http://127.0.0.1:11434",
    "http://localhost:11434",
    "http://[::1]:11434",
])
def test_local_inference_engine_accepts_valid_loopback_hosts(host_url):
    engine = LocalInferenceEngine(host=host_url)
    assert engine.host == host_url


@pytest.mark.parametrize("bad_url", [
    "http://0.0.0.0:11434",
    "http://192.168.1.50:11434",
    "http://10.0.0.12:11434",
    "http://8.8.8.8:11434",
    "https://api.openai.com",
    "ftp://127.0.0.1:11434",
    "not-a-valid-url",
    "http://",
])
def test_local_inference_engine_rejects_non_loopback_and_invalid_urls(bad_url):
    with pytest.raises(AirGapViolationError):
        LocalInferenceEngine(host=bad_url)


def test_is_loopback_host_rejects_0_0_0_0_and_non_loopback():
    assert is_loopback_host("127.0.0.1") is True
    assert is_loopback_host("localhost") is True
    assert is_loopback_host("::1") is True
    assert is_loopback_host("0.0.0.0") is False
    assert is_loopback_host("10.0.0.1") is False
    assert is_loopback_host("8.8.8.8") is False
    assert is_loopback_host("example.com") is False


def test_startup_and_deployment_enforcement(monkeypatch):
    # Module-level `app` must NOT be exported to prevent `uvicorn src.api.server:app --host 0.0.0.0`
    assert not hasattr(server_mod, "app")

    # Missing ZU_AI_SERVICE_TOKEN fails closed on startup check
    monkeypatch.delenv("ZU_AI_SERVICE_TOKEN", raising=False)
    monkeypatch.setenv("ZU_API_HOST", "127.0.0.1")
    assert api_main(["--check-config"]) == 2

    # With valid token, CLI/env host 0.0.0.0 still fails closed
    monkeypatch.setenv("ZU_AI_SERVICE_TOKEN", TEST_TOKEN)
    assert api_main(["--host", "0.0.0.0", "--check-config"]) == 2
    monkeypatch.setenv("ZU_API_HOST", "0.0.0.0")
    assert api_main(["--check-config"]) == 2

    # Valid loopback startup configuration succeeds
    monkeypatch.setenv("ZU_API_HOST", "127.0.0.1")
    assert api_main(["--host", "127.0.0.1", "--port", "8001", "--check-config"]) == 0
    assert api_main(["--host", "::1", "--port", "8001", "--check-config"]) == 0
    assert api_main(["--host", "localhost", "--port", "8001", "--check-config"]) == 0

    cfg = Settings(API_HOST="0.0.0.0", INTERNAL_SERVICE_TOKEN=TEST_TOKEN)
    with pytest.raises(ConfigurationError):
        validate_startup_configuration(cfg, require_service_token=True)
