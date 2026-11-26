"""Regression tests for offline packaging, startup validation, loopback enforcement, and HTTP probes."""

import hashlib
import os
from pathlib import Path
import socket
import subprocess
import sys
import time
from types import SimpleNamespace

from fastapi.testclient import TestClient
import httpx
import pytest

from config.settings import (
    ConfigurationError,
    is_loopback_host,
    reload_settings_from_env,
    settings,
    validate_startup_configuration,
)
from src.agents.inference.local_engine import LocalInferenceEngine
from src.api.server import create_app, main as api_main
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository


def _get_free_loopback_port() -> int:
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
        s.bind(("127.0.0.1", 0))
        return int(s.getsockname()[1])


def test_installed_package_imports_from_outside_repo(tmp_path):
    """Verify `python -m src.api --check-config` works from any CWD without PYTHONPATH hacks."""
    env = dict(os.environ)
    env.pop("PYTHONPATH", None)
    env["ZU_DB_PATH"] = str(tmp_path / "pkg_check.db")
    env["ZU_AI_SERVICE_TOKEN"] = "test-internal-service-token"

    proc = subprocess.run(
        [sys.executable, "-m", "src.api", "--check-config"],
        cwd=str(tmp_path),
        env=env,
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        timeout=25,
    )
    assert proc.returncode == 0, f"STDOUT:\n{proc.stdout}\nSTDERR:\n{proc.stderr}"
    assert "Configuration OK" in proc.stdout or "Configuration OK" in proc.stderr


def test_calibration_dir_no_hardcoded_user_downloads():
    """Ensure CALIBRATION_DIR default is workspace-relative rather than hardcoded to C:\\Users\\...\\Downloads."""
    assert "Downloads" not in str(settings.CALIBRATION_DIR)
    assert str(settings.WORKSPACE_DIR) in str(settings.CALIBRATION_DIR)


def test_is_loopback_host_strictness():
    assert is_loopback_host("127.0.0.1") is True
    assert is_loopback_host("localhost") is True
    assert is_loopback_host("::1") is True
    assert is_loopback_host("0.0.0.0") is False
    assert is_loopback_host("192.168.1.50") is False
    assert is_loopback_host("api.openai.com") is False


def test_startup_validation_passes_on_defaults(monkeypatch):
    monkeypatch.delenv("ZU_ENABLE_CLOUD_API", raising=False)
    monkeypatch.delenv("ZU_API_HOST", raising=False)
    monkeypatch.delenv("ZU_API_PORT", raising=False)
    monkeypatch.delenv("ZU_OLLAMA_HOST", raising=False)
    cfg = reload_settings_from_env()
    warnings = validate_startup_configuration(cfg)
    assert isinstance(warnings, list)


@pytest.mark.parametrize(
    "env_updates",
    [
        {"ZU_ENABLE_CLOUD_API": "true"},
        {"ZU_API_HOST": "0.0.0.0"},
        {"ZU_API_HOST": "192.168.10.5"},
        {"ZU_OLLAMA_HOST": "https://api.openai.com"},
        {"ZU_OLLAMA_HOST": "http://10.0.0.8:11434"},
        {"ZU_API_PORT": "99999"},
        {"ZU_LLM_TIMEOUT": "0"},
        {"ZU_MAX_CRITIC_RETRIES": "-1"},
        {"ZU_LOCAL_MODEL": "   "},
        {"ZU_LOG_LEVEL": "VERBOSE"},
    ],
)
def test_startup_validation_fails_closed_on_unsafe_or_invalid_config(monkeypatch, env_updates):
    for key, val in env_updates.items():
        monkeypatch.setenv(key, val)
    cfg = reload_settings_from_env()
    with pytest.raises(ConfigurationError):
        validate_startup_configuration(cfg)


def test_cli_check_config_returns_nonzero_when_cloud_enabled(monkeypatch):
    monkeypatch.setenv("ZU_ENABLE_CLOUD_API", "true")
    rc = api_main(["--check-config"])
    assert rc == 2


def test_health_and_ready_separate_process_vs_inference_readiness(tmp_path, monkeypatch):
    db_mgr = DatabaseManager(db_path=tmp_path / "ready_test.db")
    repo = AuditRepository(manager=db_mgr)
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19998")

    app = create_app(
        repository=repo,
        checkpoint_db_path=str(tmp_path / "ckpt.db"),
        service_token="test-zu-ai-service-token",
    )
    client = TestClient(app, headers={"X-ZU-AI-Service-Token": "test-zu-ai-service-token"})

    health_resp = client.get("/health")
    assert health_resp.status_code == 200
    h = health_resp.json()
    assert h["status"] == "healthy"
    assert h["process_healthy"] is True
    assert h["service_ready"] is True
    assert h["inference_ready"] is False
    assert h["advisory_only"] is True
    assert h["air_gapped"] is True

    # Default /ready returns 200 degraded_no_inference when local DB works
    ready_soft = client.get("/ready")
    assert ready_soft.status_code == 200
    rs = ready_soft.json()
    assert rs["service_ready"] is True
    assert rs["db_ready"] is True
    assert rs["inference_ready"] is False
    assert rs["status"] == "degraded_no_inference"

    # Strict ?require_inference=true returns 503 when model is unreachable
    ready_strict = client.get("/ready?require_inference=true")
    assert ready_strict.status_code == 503

    # Mock connected Ollama WITH target model present -> /ready?require_inference=true passes
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:11434")

    def fake_get(self, url, **kwargs):
        return SimpleNamespace(
            status_code=200,
            json=lambda: {"models": [{"name": "qwen2.5:3b"}]},
        )

    monkeypatch.setattr(httpx.Client, "get", fake_get)

    ready_strict_ok = client.get("/ready?require_inference=true")
    assert ready_strict_ok.status_code == 200
    ro = ready_strict_ok.json()
    assert ro["status"] == "ready"
    assert ro["inference_ready"] is True


def test_real_uvicorn_loopback_http_smoke(tmp_path):
    """Starts actual `python -m src.api` uvicorn server on an ephemeral loopback port and exercises HTTP endpoints."""
    port = _get_free_loopback_port()
    base_url = f"http://127.0.0.1:{port}"
    env = dict(os.environ)
    env["ZU_DB_PATH"] = str(tmp_path / "live_service.db")
    env["ZU_OLLAMA_HOST"] = "http://127.0.0.1:19997"
    env["ZU_API_HOST"] = "127.0.0.1"
    env["ZU_API_PORT"] = str(port)
    env["ZU_AI_SERVICE_TOKEN"] = "test-internal-service-token"

    proc = subprocess.Popen(
        [sys.executable, "-m", "src.api", "--host", "127.0.0.1", "--port", str(port)],
        cwd=str(tmp_path),
        env=env,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
    )
    try:
        # Poll until listener binds cleanly
        deadline = time.monotonic() + 20.0
        health_json = None
        headers = {"X-ZU-AI-Service-Token": "test-internal-service-token"}
        while time.monotonic() < deadline:
            if proc.poll() is not None:
                out, err = proc.communicate(timeout=2)
                pytest.fail(f"Service exited early rc={proc.returncode}\nSTDOUT:\n{out}\nSTDERR:\n{err}")
            try:
                resp = httpx.get(f"{base_url}/health", headers=headers, timeout=2.0)
                if resp.status_code == 200:
                    health_json = resp.json()
                    break
            except httpx.HTTPError:
                time.sleep(0.25)

        assert health_json is not None, "Timed out waiting for local FastAPI server /health"
        assert health_json["status"] == "healthy"
        assert health_json["inference_ready"] is False

        ready_resp = httpx.get(f"{base_url}/ready", headers=headers, timeout=5.0)
        assert ready_resp.status_code == 200
        assert ready_resp.json()["db_ready"] is True

        smoke_text = "تم اعتماد الخطة الاستراتيجية للكلية للعام الأكاديمي 2026 وفق معايير الجودة."
        analyze_resp = httpx.post(
            f"{base_url}/api/v1/analyze-item",
            headers=headers,
            json={
                "session_id": "SESS-HTTP-SMOKE",
                "criterion": {
                    "criterion_id": "CRIT-SMOKE-1",
                    "item_code": "1-1",
                    "criteria_text": "وجود خطة استراتيجية معتمدة للكلية",
                    "clause_reference": "ISO21001:4.1",
                },
                "evidences": [
                    {
                        "document_id": "DOC-SMOKE-1",
                        "original_filename": "plan.pdf",
                        "sha256_hash": hashlib.sha256(smoke_text.encode("utf-8")).hexdigest(),
                        "page_number": 1,
                        "text": smoke_text,
                    }
                ],
                "persist_session": False,
            },
            timeout=15.0,
        )
        assert analyze_resp.status_code == 200
        body = analyze_resp.json()
        assert body["advisory_only"] is True
        assert body["degraded_mode"] is True
        assert body["finding"]["review_state"] == "PROPOSED_BY_SYSTEM"
        assert body["finding"]["advisory_only"] is True
        assert "epistemic_summary" in body
        assert isinstance(body["epistemic_summary"]["verified_facts"], list)
    finally:
        proc.terminate()
        try:
            proc.wait(timeout=5)
        except subprocess.TimeoutExpired:
            proc.kill()


def test_single_primary_model_no_fallback_and_honest_unavailability(tmp_path, monkeypatch):
    """Option B (V2-07.1): Single primary model from ZU_LOCAL_MODEL, no fallback setting, honest degradation."""
    from config.settings import ConfigurationError, reload_settings_from_env, validate_startup_configuration
    from src.agents.inference.local_engine import LocalInferenceEngine
    from src.api.server import create_app
    from src.storage.database import DatabaseManager
    from src.storage.repository import AuditRepository

    # 1. Primary model selected from ZU_LOCAL_MODEL; deprecated FALLBACK_MODEL_NAME removed
    monkeypatch.setenv("ZU_LOCAL_MODEL", "qwen3:4b-instruct")
    monkeypatch.setenv("ZU_FALLBACK_MODEL", "qwen2.5:0.5b")
    monkeypatch.setenv("ZU_AI_SERVICE_TOKEN", "test-zu-ai-service-token")
    cfg = reload_settings_from_env()
    assert cfg.LOCAL_MODEL_NAME == "qwen3:4b-instruct"
    assert not hasattr(cfg, "FALLBACK_MODEL_NAME")

    # 2. Loopback-only enforcement rejects external OLLAMA_HOST
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://8.8.8.8:11434")
    bad_cfg = reload_settings_from_env()
    with pytest.raises(ConfigurationError):
        validate_startup_configuration(bad_cfg, check_definitions_dir=False, require_service_token=True)

    # 3. Missing primary model yields 503 on strict readiness & DEGRADED_NO_LLM (never used_llm_inference=True)
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19997")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19997")
    monkeypatch.setattr(settings, "LOCAL_MODEL_NAME", "qwen3:4b-instruct")

    db_mgr = DatabaseManager(db_path=tmp_path / "single_model_test.db")
    repo = AuditRepository(manager=db_mgr)
    app = create_app(
        repository=repo,
        checkpoint_db_path=str(tmp_path / "ckpt_single.db"),
        service_token="test-zu-ai-service-token",
    )
    client = TestClient(app, headers={"X-ZU-AI-Service-Token": "test-zu-ai-service-token"})

    soft = client.get("/ready")
    assert soft.status_code == 200
    assert soft.json()["inference_ready"] is False

    strict = client.get("/ready?require_inference=true")
    assert strict.status_code == 503
    assert "detail" in strict.json()

    smoke_text = "تم اعتماد سجل المعايرة الدورية لجهاز تخطيط القلب ECG-01."
    analyze_resp = client.post(
        "/api/v1/analyze-item",
        json={
            "session_id": "SESS-NO-FALLBACK",
            "criterion": {
                "criterion_id": "CRIT-NF-1",
                "item_code": "1-1",
                "criteria_text": "وجود سجل معايرة معتمد",
                "clause_reference": "ISO21001:7.1",
            },
            "evidences": [
                {
                    "document_id": "DOC-NF-1",
                    "original_filename": "calib.pdf",
                    "sha256_hash": hashlib.sha256(smoke_text.encode("utf-8")).hexdigest(),
                    "page_number": 1,
                    "text": smoke_text,
                }
            ],
            "persist_session": False,
        },
    )
    assert analyze_resp.status_code == 200
    body = analyze_resp.json()
    assert body["used_llm_inference"] is False
    assert body["execution_status"] == "DEGRADED_NO_LLM"
    assert body["degraded_mode"] is True

    engine = LocalInferenceEngine(host="http://127.0.0.1:19997", model_name="qwen3:4b-instruct")
    assert engine.model_name == "qwen3:4b-instruct"


