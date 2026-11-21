"""Deterministic tests for R06-06: Shared Resource Lifecycle, Lease Ownership & Graceful Shutdown."""
import asyncio
import concurrent.futures
import hashlib
from pathlib import Path
import sqlite3
from types import MappingProxyType, SimpleNamespace
import threading
import time
from typing import Any, Dict, List

import httpx
import pytest
from fastapi.testclient import TestClient

from config.settings import Settings
from src.agents.applicability_agent import ApplicabilityGovernanceAgent
from src.agents.audit_graph import AuditGraphBuilder
from src.agents.inference.local_engine import AirGapViolationError, EngineUnavailableError, LocalInferenceEngine
from src.agents.orchestrator import LeadOrchestratorAgent
from src.api.server import (
    ClientManagerState,
    SERVICE_TOKEN_HEADER,
    create_app,
)
from src.core.cancellation import AnalysisCancelledError, CancellationContext
from src.core.exceptions import RegistryError
from src.core.models import AuditFinding, DossierManifest
from src.core.state_types import AuditConclusionCategory, HumanReviewState
from src.registry.loader import DeclarativeRegistry, freeze_applicability_rules
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository


TEST_TOKEN = "r06-06-lifecycle-test-token"
AUTH_HEADERS = {SERVICE_TOKEN_HEADER: TEST_TOKEN}


def _make_defs_dir(base: Path, *, rule_id: str = "RULE-GOV-01", malformed: bool = False, include_file: bool = True) -> Path:
    defs_dir = base / "defs"
    (defs_dir / "entities").mkdir(parents=True, exist_ok=True)
    (defs_dir / "checklists").mkdir(parents=True, exist_ok=True)
    (defs_dir / "standards").mkdir(parents=True, exist_ok=True)
    rules_path = defs_dir / "applicability_rules.yaml"
    if malformed:
        rules_path.write_text("applicability_rules: [unclosed\n", encoding="utf-8")
    elif include_file:
        rules_path.write_text(
            f"""applicability_rules:
  - rule_id: "{rule_id}"
    governance_status: "OFFICIALLY_APPROVED"
    target_entity_types:
      - "HEALTH_CENTER"
    criteria_affected:
      - "هل توجد خطة سنوية معتمدة للتثقيف الصحي؟"
    proposed_meaning_ar: "قاعدة اختبار {rule_id}"
    metadata:
      tags:
        - "iso21001"
""",
            encoding="utf-8",
        )
    return defs_dir


def _make_config(defs_dir: Path, *, max_concurrent: int = 2, drain_timeout: float = 2.0) -> Settings:
    return Settings(
        DEFINITIONS_DIR=defs_dir,
        OLLAMA_HOST="http://127.0.0.1:19999",
        INTERNAL_SERVICE_TOKEN=TEST_TOKEN,
        MAX_CONCURRENT_ANALYSES=max_concurrent,
        MAX_WAITING_ANALYSES=4,
        ADMISSION_WAIT_TIMEOUT_SECONDS=2.0,
        RETRY_AFTER_SECONDS=5,
        SHUTDOWN_DRAIN_TIMEOUT_SECONDS=drain_timeout,
    )


def _build_test_app(
    tmp_path: Path,
    *,
    defs_dir: Path,
    name: str = "app",
    max_concurrent: int = 2,
    drain_timeout: float = 2.0,
):
    repo = AuditRepository(manager=DatabaseManager(db_path=str(tmp_path / f"{name}_repo.db")))
    cfg = _make_config(defs_dir, max_concurrent=max_concurrent, drain_timeout=drain_timeout)
    app = create_app(
        repository=repo,
        checkpoint_db_path=str(tmp_path / f"{name}_cp.db"),
        config=cfg,
        service_token=TEST_TOKEN,
    )
    return app, cfg, repo


def _sample_item_payload(session_id: str = "SESS-R06-06") -> Dict[str, Any]:
    ev_text = "خطة التثقيف الصحي المعتمدة للمركز الصحي لعام 2026."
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
                "document_id": f"DOC-{session_id}",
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


def _sample_audit_payload(session_id: str = "SESS-R06-06-AUDIT") -> Dict[str, Any]:
    ev_text = "تقرير التقييم الذاتي لعام 2026."
    return {
        "session_id": session_id,
        "audit_id": f"AUD-{session_id}",
        "entity_code": "HEALTH_CENTER",
        "standard_code": "ISO-21001",
        "scope_snapshot_sha256": hashlib.sha256(b"scope").hexdigest(),
        "items": [
            {
                "criterion_id": "HC-8.5.1-01",
                "item_code": "8.5.1-01",
                "criteria_text": "هل توجد خطة سنوية معتمدة للتثقيف الصحي؟",
                "clause_reference": "ISO 21001:2025 - 8.5.1",
            }
        ],
        "evidences": [
            {
                "document_id": f"DOC-{session_id}",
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


def _fake_finding(session_id: str, criterion) -> AuditFinding:
    return AuditFinding(
        finding_id=f"FND-{criterion.criterion_id}",
        session_id=session_id,
        criterion_id=criterion.criterion_id,
        item_code=criterion.item_code,
        criteria_text=criterion.criteria_text_verbatim,
        clause_reference=criterion.clause_reference,
        conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
        summary_ar="مخرج استشاري تجريبي.",
        review_state=HumanReviewState.PROPOSED_BY_SYSTEM,
        advisory_only=True,
    )


def _install_orchestrator_spy(monkeypatch):
    recorded: List[Dict[str, Any]] = []
    lock = threading.Lock()
    orig_init = LeadOrchestratorAgent.__init__

    def _spied_init(self, *args, **kwargs):
        orig_init(self, *args, **kwargs)
        with lock:
            client = getattr(self.engine, "_http_client", None)
            recorded.append(
                {
                    "orchestrator": self,
                    "rules": self.applicability_agent.rules,
                    "engine": self.engine,
                    "http_client": client,
                    "client_is_closed_at_init": client.is_closed if client is not None else None,
                }
            )

    def _fake_orchestrate_item(self, session_id, criterion, dossier_manifest, all_locators, thread_id=None):
        return _fake_finding(session_id, criterion), []

    monkeypatch.setattr(LeadOrchestratorAgent, "__init__", _spied_init)
    monkeypatch.setattr(LeadOrchestratorAgent, "orchestrate_item", _fake_orchestrate_item)
    return recorded


# ---------------------------------------------------------------------------
# A. Registry Snapshot Tests
# ---------------------------------------------------------------------------


def test_registry_loaded_once_per_lifespan_and_reused_across_requests(tmp_path, monkeypatch):
    defs_dir = _make_defs_dir(tmp_path / "custom", rule_id="RULE-ONCE-01")
    app, _, _ = _build_test_app(tmp_path, defs_dir=defs_dir, name="once")

    registry_loads = []
    orig_reg_init = DeclarativeRegistry.__init__

    def _spied_reg_init(self, definitions_dir=None):
        registry_loads.append(definitions_dir)
        orig_reg_init(self, definitions_dir=definitions_dir)

    monkeypatch.setattr(DeclarativeRegistry, "__init__", _spied_reg_init)
    orch_calls = _install_orchestrator_spy(monkeypatch)

    with TestClient(app, headers=AUTH_HEADERS) as client:
        assert len(registry_loads) == 1
        assert Path(registry_loads[0]) == defs_dir

        r1 = client.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-R1"))
        r2 = client.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-R2"))
        r3 = client.post("/api/v1/analyze-audit", json=_sample_audit_payload("SESS-R3"))
        assert r1.status_code == 200
        assert r2.status_code == 200
        assert r3.status_code == 200

    assert len(registry_loads) == 1
    assert len(orch_calls) == 3
    snapshot = orch_calls[0]["rules"]
    assert isinstance(snapshot, tuple)
    assert snapshot[0]["rule_id"] == "RULE-ONCE-01"
    assert orch_calls[1]["rules"] is snapshot
    assert orch_calls[2]["rules"] is snapshot
    assert orch_calls[0]["orchestrator"] is not orch_calls[1]["orchestrator"]
    assert orch_calls[0]["engine"] is not orch_calls[1]["engine"]


def test_frozen_snapshot_rejects_deep_mutation_and_preserves_empty_tuple(monkeypatch):
    frozen = freeze_applicability_rules(
        [
            {
                "rule_id": "R-01",
                "target_entity_types": ["HEALTH_CENTER"],
                "metadata": {"nested": [{"k": "v"}]},
            }
        ]
    )
    assert isinstance(frozen, tuple)
    assert isinstance(frozen[0], MappingProxyType)
    assert isinstance(frozen[0]["target_entity_types"], tuple)
    assert isinstance(frozen[0]["metadata"], MappingProxyType)
    assert isinstance(frozen[0]["metadata"]["nested"], tuple)
    assert isinstance(frozen[0]["metadata"]["nested"][0], MappingProxyType)

    with pytest.raises(TypeError):
        frozen[0]["rule_id"] = "MUTATED"  # type: ignore[index]
    with pytest.raises(AttributeError):
        frozen[0]["target_entity_types"].append("OTHER")  # type: ignore[attr-defined]
    with pytest.raises(TypeError):
        frozen[0]["metadata"]["nested"][0]["k"] = "MUTATED"  # type: ignore[index]

    assert freeze_applicability_rules(None) == ()
    empty = freeze_applicability_rules([])
    assert empty == () and isinstance(empty, tuple)

    monkeypatch.setattr(
        DeclarativeRegistry,
        "__init__",
        lambda self, *a, **kw: (_ for _ in ()).throw(AssertionError("Registry fallback must not run for ()")),
    )
    agent = ApplicabilityGovernanceAgent(applicability_rules=empty)
    assert agent.rules == ()
    assert isinstance(agent.rules, tuple)

    graph_builder = AuditGraphBuilder(
        inference_engine=LocalInferenceEngine(host="http://127.0.0.1:19999"),
        applicability_rules=empty,
    )
    assert graph_builder.applicability_agent.rules == ()

    orch = LeadOrchestratorAgent(
        inference_engine=LocalInferenceEngine(host="http://127.0.0.1:19999"),
        persist_traces=False,
        applicability_rules=empty,
    )
    assert orch.applicability_agent.rules == ()


def test_custom_definitions_dir_and_missing_applicability_file(tmp_path, monkeypatch):
    missing_defs = _make_defs_dir(tmp_path / "missing_rules", include_file=False)
    app_missing, _, _ = _build_test_app(tmp_path, defs_dir=missing_defs, name="missing")
    orch_calls = _install_orchestrator_spy(monkeypatch)

    with TestClient(app_missing, headers=AUTH_HEADERS) as client:
        assert app_missing.state.applicability_rules == ()
        assert isinstance(app_missing.state.applicability_rules, tuple)

        # Prevent fallback after startup: deleting/patching DeclarativeRegistry proves () did not reload disk
        monkeypatch.setattr(
            DeclarativeRegistry,
            "__init__",
            lambda self, *a, **kw: (_ for _ in ()).throw(AssertionError("Must not reload on empty ()")),
        )
        resp = client.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-EMPTY"))
        assert resp.status_code == 200

    assert orch_calls[0]["rules"] == ()


def test_malformed_yaml_startup_failure_closes_created_client(tmp_path, monkeypatch):
    bad_defs = _make_defs_dir(tmp_path / "bad_rules", malformed=True)
    app_bad, _, _ = _build_test_app(tmp_path, defs_dir=bad_defs, name="bad")

    created_clients: List[httpx.Client] = []
    close_calls = 0
    orig_close = httpx.Client.close

    def _spied_close(self):
        nonlocal close_calls
        close_calls += 1
        return orig_close(self)

    import src.api.server as server_mod

    orig_factory = server_mod._create_shared_http_client

    def _spied_factory():
        c = orig_factory()
        created_clients.append(c)
        return c

    monkeypatch.setattr(server_mod, "_create_shared_http_client", _spied_factory)
    monkeypatch.setattr(httpx.Client, "close", _spied_close)

    with pytest.raises(RegistryError):
        with TestClient(app_bad, headers=AUTH_HEADERS):
            pass

    assert len(created_clients) == 1
    assert close_calls == 1
    assert created_clients[0].is_closed is True
    assert app_bad.state.http_client_manager is None
    assert app_bad.state.applicability_rules is None


def test_standalone_orchestrator_preserves_default_registry_fallback():
    orch = LeadOrchestratorAgent(
        inference_engine=LocalInferenceEngine(host="http://127.0.0.1:19999"),
        persist_traces=False,
    )
    assert isinstance(orch.applicability_agent.rules, list)


# ---------------------------------------------------------------------------
# B. Shared HTTP Client & Timeout / Air-Gap Tests
# ---------------------------------------------------------------------------


def test_shared_http_client_reused_with_explicit_timeouts_and_not_closed_by_requests(tmp_path, monkeypatch):
    defs_dir = _make_defs_dir(tmp_path / "http_reuse", rule_id="RULE-HTTP-01")
    app, cfg, _ = _build_test_app(tmp_path, defs_dir=defs_dir, name="http_reuse")

    seen_engines: List[Dict[str, Any]] = []
    seen_timeouts: List[tuple[str, Any]] = []
    close_count = 0
    orig_engine_init = LocalInferenceEngine.__init__
    orig_close = httpx.Client.close

    def _spied_engine_init(self, *args, **kwargs):
        orig_engine_init(self, *args, **kwargs)
        seen_engines.append({"engine": self, "http_client": kwargs.get("http_client")})

    def _fake_get(self, url, **kwargs):
        seen_timeouts.append(("get", kwargs.get("timeout")))
        return SimpleNamespace(status_code=200, json=lambda: {"models": [{"name": cfg.LOCAL_MODEL_NAME}]})

    def _fake_post(self, url, json=None, **kwargs):
        seen_timeouts.append(("post", kwargs.get("timeout")))
        return SimpleNamespace(status_code=200, json=lambda: {"response": '{"ok": true}'})

    def _spied_close(self):
        nonlocal close_count
        close_count += 1
        return orig_close(self)

    monkeypatch.setattr(LocalInferenceEngine, "__init__", _spied_engine_init)
    monkeypatch.setattr(httpx.Client, "get", _fake_get)
    monkeypatch.setattr(httpx.Client, "post", _fake_post)
    monkeypatch.setattr(httpx.Client, "close", _spied_close)
    _install_orchestrator_spy(monkeypatch)

    with TestClient(app, headers=AUTH_HEADERS) as client:
        shared_client = app.state.http_client_manager._client
        assert shared_client is not None

        h1 = client.get("/health")
        r1 = client.get("/ready?require_inference=true")
        a1 = client.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-H1"))
        a2 = client.post("/api/v1/analyze-audit", json=_sample_audit_payload("SESS-H2"))
        assert h1.status_code == 200
        assert r1.status_code == 200
        assert a1.status_code == 200
        assert a2.status_code == 200

        # Trigger one direct generate() through an engine sharing the lifespan client
        req_engine = LocalInferenceEngine(host=cfg.OLLAMA_HOST, http_client=shared_client)
        gen_resp = req_engine.generate("hello")
        assert gen_resp.raw_text == '{"ok": true}'

        assert close_count == 0
        assert shared_client.is_closed is False

    # Closed once when lifespan exits
    assert close_count == 1
    assert shared_client.is_closed is True
    assert len(seen_engines) >= 4
    assert all(entry["http_client"] is shared_client for entry in seen_engines)
    assert len({id(entry["engine"]) for entry in seen_engines}) == len(seen_engines)
    assert ("get", 1.0) in seen_timeouts
    assert ("post", float(cfg.LOCAL_LLM_TIMEOUT)) in seen_timeouts


def test_standalone_engine_ephemeral_client_and_airgap_with_injected_client(monkeypatch):
    # Injected client never blocks air-gap validation
    shared = httpx.Client()
    try:
        with pytest.raises(AirGapViolationError):
            LocalInferenceEngine(host="https://api.openai.com", http_client=shared)
        assert shared.is_closed is False

        closed_ephemeral = []

        class _EphemeralSpy:
            def __init__(self, timeout=None):
                self.timeout = timeout

            def __enter__(self):
                return self

            def __exit__(self, exc_type, exc, tb):
                closed_ephemeral.append(self.timeout)
                return False

            def get(self, url):
                return SimpleNamespace(status_code=200, json=lambda: {"models": [{"name": "qwen3:4b-instruct"}]})

            def post(self, url, json):
                return SimpleNamespace(status_code=200, json=lambda: {"response": "ok"})

        monkeypatch.setattr(httpx, "Client", _EphemeralSpy)
        standalone = LocalInferenceEngine(host="http://127.0.0.1:19999", model_name="qwen3:4b-instruct", timeout_seconds=12)
        res = standalone.generate("prompt")
        assert res.raw_text == "ok"
        assert closed_ephemeral == [1.0, 12.0]
    finally:
        shared.close()


# ---------------------------------------------------------------------------
# C. Early Teardown Lease Admission, Deferred Cleanup & Rollbacks
# ---------------------------------------------------------------------------


def test_teardown_closes_lease_admission_before_drain_and_blocks_new_diagnostics(tmp_path, monkeypatch):
    defs_dir = _make_defs_dir(tmp_path / "drain_diag", rule_id="RULE-DRAIN-01")
    app, _, _ = _build_test_app(tmp_path, defs_dir=defs_dir, name="drain_diag", drain_timeout=2.0)

    worker_entered = threading.Event()
    release_worker = threading.Event()
    client_states_in_worker: List[bool] = []
    close_count = 0
    ephemeral_client_creations = 0
    orig_close = httpx.Client.close

    def _spied_close(self):
        nonlocal close_count
        close_count += 1
        return orig_close(self)

    import src.api.server as server_mod

    orig_build_manifest = server_mod._build_manifest_and_locators

    def _blocking_manifest(*args, **kwargs):
        res = orig_build_manifest(*args, **kwargs)
        worker_entered.set()
        release_worker.wait(timeout=5.0)
        return res

    monkeypatch.setattr(server_mod, "_build_manifest_and_locators", _blocking_manifest)
    monkeypatch.setattr(httpx.Client, "close", _spied_close)

    orig_init = LeadOrchestratorAgent.__init__

    def _spy_orch(self, *args, **kwargs):
        orig_init(self, *args, **kwargs)
        client_states_in_worker.append(self.engine._http_client.is_closed)

    monkeypatch.setattr(LeadOrchestratorAgent, "__init__", _spy_orch)
    monkeypatch.setattr(
        LeadOrchestratorAgent,
        "orchestrate_item",
        lambda self, session_id, criterion, dossier_manifest, all_locators, thread_id=None: (
            _fake_finding(session_id, criterion),
            [],
        ),
    )

    async def _run():
        nonlocal ephemeral_client_creations
        lifespan_cm = app.router.lifespan_context(app)
        await lifespan_cm.__aenter__()
        manager = app.state.http_client_manager
        shared_client = manager._client

        transport = httpx.ASGITransport(app=app)
        async with httpx.AsyncClient(transport=transport, base_url="http://testserver") as ac:
            worker_task = asyncio.create_task(
                ac.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-DRAIN"), headers=AUTH_HEADERS)
            )
            assert await asyncio.to_thread(worker_entered.wait, 5.0)
            assert manager.active_leases == 1

            # Start lifespan teardown while worker holds active lease inside drain interval
            teardown_task = asyncio.create_task(lifespan_cm.__aexit__(None, None, None))
            await asyncio.sleep(0.05)

            assert manager.state == ClientManagerState.CLOSING
            assert close_count == 0
            assert shared_client.is_closed is False

            # Spy httpx.Client constructor: NO new leases or ephemeral clients during drain!
            orig_httpx_init = httpx.Client.__init__

            def _spied_httpx_init(self, *args, **kwargs):
                nonlocal ephemeral_client_creations
                ephemeral_client_creations += 1
                return orig_httpx_init(self, *args, **kwargs)

            monkeypatch.setattr(httpx.Client, "__init__", _spied_httpx_init)

            denied = manager.try_acquire_lease()
            assert denied.state == ClientManagerState.CLOSING
            assert denied.lease is None

            ready_during_shutdown = await ac.get("/ready", headers=AUTH_HEADERS)
            assert ready_during_shutdown.status_code == 503

            health_auth = await ac.get("/health", headers=AUTH_HEADERS)
            assert health_auth.status_code == 200
            hj = health_auth.json()
            assert hj["status"] == "shutting_down"
            assert hj["service_ready"] is False
            assert hj["inference_ready"] is False

            # Unauthenticated minimal liveness remains intact without probing Ollama
            health_unauth = await ac.get("/health")
            assert health_unauth.status_code == 200
            assert health_unauth.json()["status"] == "healthy"
            assert "available_models" not in health_unauth.json() or health_unauth.json()["available_models"] == []

            assert ephemeral_client_creations == 0

            # Allow active worker to finish cleanly while retaining access to its open client
            release_worker.set()
            worker_resp = await worker_task
            assert worker_resp.status_code == 503  # server_shutdown cancelled commit before DB write
            await teardown_task

            assert manager.state == ClientManagerState.CLOSED
            assert close_count == 1
            assert shared_client.is_closed is True
            assert client_states_in_worker == [False]

            # Even after CLOSED, diagnostic routes remain non-None/CLOSED and never build ephemeral clients
            post_close_ready = await ac.get("/ready", headers=AUTH_HEADERS)
            assert post_close_ready.status_code == 503
            assert ephemeral_client_creations == 0

    asyncio.run(_run())


def test_existing_diagnostic_lease_finishes_and_final_release_closes_client_once(tmp_path, monkeypatch):
    defs_dir = _make_defs_dir(tmp_path / "diag_finish", rule_id="RULE-DIAG")
    app, cfg, _ = _build_test_app(tmp_path, defs_dir=defs_dir, name="diag_finish")

    diag_entered = threading.Event()
    release_diag = threading.Event()
    diag_saw_open_client: List[bool] = []
    close_count = 0
    orig_close = httpx.Client.close

    def _fake_get(self, url, **kwargs):
        diag_entered.set()
        release_diag.wait(timeout=5.0)
        diag_saw_open_client.append(self.is_closed is False)
        return SimpleNamespace(status_code=200, json=lambda: {"models": [{"name": cfg.LOCAL_MODEL_NAME}]})

    def _spied_close(self):
        nonlocal close_count
        close_count += 1
        return orig_close(self)

    monkeypatch.setattr(httpx.Client, "get", _fake_get)
    monkeypatch.setattr(httpx.Client, "close", _spied_close)

    async def _run():
        lifespan_cm = app.router.lifespan_context(app)
        await lifespan_cm.__aenter__()
        manager = app.state.http_client_manager
        shared_client = manager._client

        # Also acquire an active worker lease directly to hold 2 concurrent leases
        worker_acq = manager.try_acquire_lease()
        assert worker_acq.state == ClientManagerState.ACTIVE
        worker_lease = worker_acq.lease
        assert worker_lease is not None

        transport = httpx.ASGITransport(app=app)
        async with httpx.AsyncClient(transport=transport, base_url="http://testserver") as ac:
            diag_task = asyncio.create_task(ac.get("/ready?require_inference=true", headers=AUTH_HEADERS))
            assert await asyncio.to_thread(diag_entered.wait, 5.0)
            assert manager.active_leases == 2

            # Begin teardown immediately -> enters CLOSING, must NOT close client while diag & worker leases exist
            assert manager.begin_shutdown() is False
            assert manager.state == ClientManagerState.CLOSING
            assert close_count == 0
            assert shared_client.is_closed is False

            # New diagnostic requests must be rejected with 503 immediately
            denied_ready = await ac.get("/ready", headers=AUTH_HEADERS)
            assert denied_ready.status_code == 503

            # Let in-flight diagnostic request finish and release its lease
            release_diag.set()
            diag_resp = await diag_task
            assert diag_resp.status_code == 200
            assert diag_saw_open_client == [True]
            assert manager.active_leases == 1
            assert close_count == 0
            assert shared_client.is_closed is False

            # Release final active lease (and duplicate release calls are idempotent no-ops)
            worker_lease.release()
            worker_lease.release()
            assert manager.active_leases == 0
            assert manager.state == ClientManagerState.CLOSED
            assert close_count == 1
            assert shared_client.is_closed is True

        await lifespan_cm.__aexit__(None, None, None)
        assert close_count == 1

    asyncio.run(_run())


def test_deferred_release_after_event_loop_closed_closes_client_once(tmp_path, monkeypatch):
    defs_dir = _make_defs_dir(tmp_path / "closed_loop", rule_id="RULE-LOOP")
    app, _, _ = _build_test_app(tmp_path, defs_dir=defs_dir, name="closed_loop", drain_timeout=1.0)
    admission = app.state.admission_controller
    admission._shutdown_drain_timeout_seconds = 0.05

    close_count = 0
    orig_close = httpx.Client.close

    def _spied_close(self):
        nonlocal close_count
        close_count += 1
        return orig_close(self)

    monkeypatch.setattr(httpx.Client, "close", _spied_close)

    from src.api.server import _HttpClientLeaseManager, _create_shared_http_client

    shared_client = _create_shared_http_client()
    manager = _HttpClientLeaseManager(shared_client)

    worker_started = threading.Event()
    release_worker = threading.Event()
    worker_finished = threading.Event()
    saw_open_client = []

    def _slow_worker():
        worker_started.set()
        release_worker.wait(timeout=5.0)
        saw_open_client.append(shared_client.is_closed is False)
        worker_finished.set()
        return "done"

    loop = asyncio.new_event_loop()

    async def _start_and_drain():
        permit = await admission.acquire()
        task = asyncio.create_task(
            admission.run_admitted(permit, _slow_worker, corr_id="C-LOOP", client_manager=manager)
        )
        await asyncio.to_thread(worker_started.wait, 5.0)
        assert manager.begin_shutdown() is False
        assert manager.state == ClientManagerState.CLOSING
        await admission.shutdown()
        assert close_count == 0
        task.cancel()
        with pytest.raises((asyncio.CancelledError, Exception)):
            await task

    loop.run_until_complete(_start_and_drain())
    # Explicitly close event loop BEFORE worker completes!
    loop.close()
    assert close_count == 0
    assert shared_client.is_closed is False

    # Worker finishes on thread with dead event loop -> _on_executor_done still closes shared_client once
    release_worker.set()
    assert worker_finished.wait(timeout=5.0)
    deadline = time.monotonic() + 5.0
    while manager.state != ClientManagerState.CLOSED and time.monotonic() < deadline:
        time.sleep(0.01)

    assert saw_open_client == [True]
    assert manager.state == ClientManagerState.CLOSED
    assert close_count == 1
    assert shared_client.is_closed is True


def test_not_initialized_vs_closed_diagnostic_fallback(tmp_path, monkeypatch):
    defs_dir = _make_defs_dir(tmp_path / "fallback_states", rule_id="RULE-FB")
    app, cfg, _ = _build_test_app(tmp_path, defs_dir=defs_dir, name="fallback_states")

    ephemeral_inits = 0
    orig_init = httpx.Client.__init__

    def _spy_init(self, *args, **kwargs):
        nonlocal ephemeral_inits
        ephemeral_inits += 1
        return orig_init(self, *args, **kwargs)

    monkeypatch.setattr(httpx.Client, "__init__", _spy_init)
    monkeypatch.setattr(
        httpx.Client,
        "get",
        lambda self, url, **kwargs: SimpleNamespace(status_code=200, json=lambda: {"models": []}),
    )

    # 1. Lifespan un-entered -> NOT_INITIALIZED permits standalone ephemeral fallback
    assert getattr(app.state, "http_client_manager", None) is None
    unentered = TestClient(app, headers=AUTH_HEADERS)
    assert unentered.get("/ready").status_code == 200
    assert ephemeral_inits == 1

    # 2. Enter + exit lifespan -> manager becomes CLOSED and stays non-None; fallback forbidden
    with TestClient(app, headers=AUTH_HEADERS) as entered:
        assert ephemeral_inits == 2  # shared lifespan client
        assert entered.get("/ready").status_code == 200
        assert ephemeral_inits == 2  # leased, no new httpx.Client

    assert app.state.http_client_manager.state == ClientManagerState.CLOSED
    post_exit = TestClient(app, headers=AUTH_HEADERS)
    assert post_exit.get("/ready").status_code == 503
    assert post_exit.get("/health").json()["status"] == "shutting_down"
    assert ephemeral_inits == 2


def test_admission_rollbacks_already_done_future_and_permit_retention(tmp_path, monkeypatch):
    defs_dir = _make_defs_dir(tmp_path / "rollbacks", rule_id="RULE-RB")
    app, _, _ = _build_test_app(tmp_path, defs_dir=defs_dir, name="rollbacks", max_concurrent=1)

    from src.api.server import _HttpClientLeaseManager, _create_shared_http_client

    async def _run():
        # 1. Shutdown lease denial inside run_admitted cancels context and releases permit
        adm1 = app.state.admission_controller
        c1 = _create_shared_http_client()
        m1 = _HttpClientLeaseManager(c1)
        assert m1.begin_shutdown() is True
        p1 = await adm1.acquire()
        ctx1 = CancellationContext(correlation_id="C-DENY", session_id="S-DENY")
        with pytest.raises(Exception) as exc_info:
            await adm1.run_admitted(p1, lambda: 1, corr_id="C-DENY", cancellation=ctx1, client_manager=m1)
        assert getattr(exc_info.value, "status_code", None) == 503
        assert ctx1.state == "CANCELLED"
        assert ctx1.reason == "server_shutdown"
        assert p1.released is True
        assert adm1.active_count == 0
        assert len(adm1._active_contexts) == 0

        # 1b. Pre-acquired active lease passed into run_admitted during shutdown rolls back cleanly
        c1b = _create_shared_http_client()
        m1b = _HttpClientLeaseManager(c1b)
        adm1b_app, _, _ = _build_test_app(tmp_path / "rb_pre", defs_dir=defs_dir, name="rb_pre", max_concurrent=1)
        adm1b = adm1b_app.state.admission_controller
        p1b = await adm1b.acquire()
        pre_acq = m1b.try_acquire_lease()
        assert pre_acq.lease is not None
        adm1b._shutting_down = True
        ctx1b = CancellationContext(correlation_id="C-PRE", session_id="S-PRE")
        with pytest.raises(Exception) as exc_1b:
            await adm1b.run_admitted(p1b, lambda: 1, corr_id="C-PRE", cancellation=ctx1b, lease=pre_acq.lease)
        assert getattr(exc_1b.value, "status_code", None) == 503
        assert m1b.active_leases == 0
        assert p1b.released is True
        assert adm1b.active_count == 0
        assert len(adm1b._active_contexts) == 0
        assert m1b.begin_shutdown() is True
        await adm1b.shutdown()

        # 2. Executor submit() failure releases pre-acquired lease, context, and permit immediately
        c2 = _create_shared_http_client()
        m2 = _HttpClientLeaseManager(c2)
        p2 = await adm1.acquire()
        ctx2 = CancellationContext(correlation_id="C-SUB", session_id="S-SUB")
        lease_acq = m2.try_acquire_lease()
        assert lease_acq.lease is not None
        monkeypatch.setattr(
            adm1._executor,
            "submit",
            lambda *a, **kw: (_ for _ in ()).throw(RuntimeError("submit boom")),
        )
        with pytest.raises(RuntimeError, match="submit boom"):
            await adm1.run_admitted(
                p2,
                lambda: 1,
                corr_id="C-SUB",
                cancellation=ctx2,
                lease=lease_acq.lease,
            )
        assert p2.released is True
        assert adm1.active_count == 0
        assert len(adm1._active_contexts) == 0
        assert m2.active_leases == 0
        assert m2.begin_shutdown() is True

        # 3. Already-completed Future callback registration releases lease & permit once without error
        app2, _, _ = _build_test_app(tmp_path / "done_cb", defs_dir=defs_dir, name="done_cb", max_concurrent=1)
        adm2 = app2.state.admission_controller
        c3 = _create_shared_http_client()
        m3 = _HttpClientLeaseManager(c3)
        p3 = await adm2.acquire()
        done_fut: concurrent.futures.Future = concurrent.futures.Future()
        done_fut.set_result("instant")
        monkeypatch.setattr(adm2._executor, "submit", lambda *a, **kw: done_fut)
        res = await adm2.run_admitted(p3, lambda: "instant", corr_id="C-DONE", client_manager=m3)
        assert res == "instant"
        assert m3.active_leases == 0
        assert p3.released is True
        assert adm2.active_count == 0
        assert m3.begin_shutdown() is True

        # 4. Cancelled caller retains both permit AND lease until executor Future completes
        app3, _, _ = _build_test_app(tmp_path / "retain", defs_dir=defs_dir, name="retain", max_concurrent=1)
        adm3 = app3.state.admission_controller
        c4 = _create_shared_http_client()
        m4 = _HttpClientLeaseManager(c4)
        entered = threading.Event()
        release = threading.Event()

        def _held():
            entered.set()
            release.wait(timeout=5.0)
            return "finished"

        p4 = await adm3.acquire()
        task4 = asyncio.create_task(adm3.run_admitted(p4, _held, corr_id="C-HOLD", client_manager=m4))
        await asyncio.to_thread(entered.wait, 5.0)
        assert m4.active_leases == 1
        assert adm3.active_count == 1

        task4.cancel()
        with pytest.raises(asyncio.CancelledError):
            await task4

        # Both permit and HTTP lease MUST still be retained!
        assert p4.released is False
        assert adm3.active_count == 1
        assert m4.active_leases == 1

        release.set()
        deadline = time.monotonic() + 5.0
        while (not p4.released or m4.active_leases != 0) and time.monotonic() < deadline:
            await asyncio.sleep(0.01)

        assert p4.released is True
        assert adm3.active_count == 0
        assert m4.active_leases == 0
        assert m4.begin_shutdown() is True
        await adm3.shutdown()

    asyncio.run(_run())


# ---------------------------------------------------------------------------
# D. Cross-Lifespan Generation & Per-Request Snapshot Isolation
# ---------------------------------------------------------------------------


def test_cross_lifespan_worker_a_retains_snapshot_a_and_client_a_isolated_from_lifespan_b(tmp_path, monkeypatch):
    """Exact verification of:
    1. Start lifespan A with snapshot A.
    2. Submit worker A and block it before orchestrator construction.
    3. Exit lifespan A after drain timeout and start lifespan B with snapshot B on same FastAPI app.
    4. Resume worker A.
    5. Verify worker A receives snapshot A and client A.
    6. Verify new request in B receives snapshot B and client B.
    7. Verify worker A cleanup closes only client A and never modifies B's resources or app state.
    """
    defs_dir = _make_defs_dir(tmp_path / "cross_gen", rule_id="RULE-GEN-A")
    app, _, _ = _build_test_app(tmp_path, defs_dir=defs_dir, name="cross_gen", max_concurrent=2, drain_timeout=1.0)

    worker_a_entered = threading.Event()
    resume_worker_a = threading.Event()
    worker_a_finished = threading.Event()
    recorded_inits = _install_orchestrator_spy(monkeypatch)

    import src.api.server as server_mod

    orig_build_manifest = server_mod._build_manifest_and_locators
    block_session = {"target": "SESS-GEN-A"}

    def _controlled_manifest(session_id, *args, **kwargs):
        res = orig_build_manifest(session_id, *args, **kwargs)
        if session_id == block_session["target"]:
            worker_a_entered.set()
            resume_worker_a.wait(timeout=10.0)
        return res

    # Notify deterministic completion when worker A's orchestrator scope exits
    orig_create_orch_scope_fn = LeadOrchestratorAgent.close

    def _spied_orch_close(self):
        try:
            orig_create_orch_scope_fn(self)
        finally:
            if any(
                call["orchestrator"] is self and call["rules"] and call["rules"][0]["rule_id"] == "RULE-GEN-A"
                for call in recorded_inits
            ):
                worker_a_finished.set()

    monkeypatch.setattr(server_mod, "_build_manifest_and_locators", _controlled_manifest)
    monkeypatch.setattr(LeadOrchestratorAgent, "close", _spied_orch_close)

    async def _run():
        transport = httpx.ASGITransport(app=app)
        async with httpx.AsyncClient(transport=transport, base_url="http://testserver") as ac:
            # 1. Start lifespan A -> snapshot A, manager A, client A, admission A
            lifespan_a = app.router.lifespan_context(app)
            await lifespan_a.__aenter__()
            snapshot_a = app.state.applicability_rules
            manager_a = app.state.http_client_manager
            client_a = manager_a._client
            admission_a = app.state.admission_controller
            assert snapshot_a[0]["rule_id"] == "RULE-GEN-A"

            # 2. Submit worker A and block it BEFORE orchestrator construction
            task_a = asyncio.create_task(
                ac.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-GEN-A"), headers=AUTH_HEADERS)
            )
            assert await asyncio.to_thread(worker_a_entered.wait, 5.0)
            assert len(recorded_inits) == 0  # Confirmed blocked BEFORE _build_orchestrator!

            # 3. Exit lifespan A after bounded drain timeout while worker A stays blocked
            admission_a._shutdown_drain_timeout_seconds = 0.05
            await lifespan_a.__aexit__(None, None, None)
            assert manager_a.state == ClientManagerState.CLOSING
            assert client_a.is_closed is False

            # Update definitions YAML to RULE-GEN-B and start lifespan B on same app
            _make_defs_dir(tmp_path / "cross_gen", rule_id="RULE-GEN-B")
            lifespan_b = app.router.lifespan_context(app)
            await lifespan_b.__aenter__()

            snapshot_b = app.state.applicability_rules
            manager_b = app.state.http_client_manager
            client_b = manager_b._client
            admission_b = app.state.admission_controller

            assert snapshot_b is not snapshot_a
            assert snapshot_b[0]["rule_id"] == "RULE-GEN-B"
            assert manager_b is not manager_a
            assert client_b is not client_a and client_b.is_closed is False
            assert admission_b is not admission_a and admission_b.is_shutting_down is False

            # 4. Resume worker A AFTER lifespan B has already replaced app.state!
            resume_worker_a.set()
            resp_a = await task_a
            assert resp_a.status_code == 503  # worker was signalled server_shutdown during A's exit
            assert await asyncio.to_thread(worker_a_finished.wait, 5.0)

            # Wait until worker A's _on_executor_done callback releases lease A
            deadline = time.monotonic() + 5.0
            while manager_a.state != ClientManagerState.CLOSED and time.monotonic() < deadline:
                await asyncio.sleep(0.01)

            # 5. Verify worker A constructed orchestrator & engine with snapshot A and client A (still open at init!)
            worker_a_records = [c for c in recorded_inits if c["rules"] is snapshot_a]
            assert len(worker_a_records) == 1
            assert worker_a_records[0]["http_client"] is client_a
            assert worker_a_records[0]["client_is_closed_at_init"] is False

            # 7 (early check). Cleanup of A closed only client A and left B's app.state intact
            assert manager_a.state == ClientManagerState.CLOSED
            assert client_a.is_closed is True
            assert app.state.applicability_rules is snapshot_b
            assert app.state.http_client_manager is manager_b
            assert app.state.admission_controller is admission_b
            assert manager_b.state == ClientManagerState.ACTIVE
            assert client_b.is_closed is False

            # 6. Verify new requests in lifespan B (analyze-item & analyze-audit) receive snapshot B and client B
            resp_b = await ac.post(
                "/api/v1/analyze-item",
                json=_sample_item_payload("SESS-GEN-B"),
                headers=AUTH_HEADERS,
            )
            assert resp_b.status_code == 200
            resp_b_audit = await ac.post(
                "/api/v1/analyze-audit",
                json=_sample_audit_payload("SESS-GEN-B-AUD"),
                headers=AUTH_HEADERS,
            )
            assert resp_b_audit.status_code == 200
            worker_b_records = [c for c in recorded_inits if c["rules"] is snapshot_b]
            assert len(worker_b_records) == 2
            assert all(rec["http_client"] is client_b for rec in worker_b_records)
            assert all(rec["client_is_closed_at_init"] is False for rec in worker_b_records)

            await lifespan_b.__aexit__(None, None, None)
            assert client_b.is_closed is True
            assert manager_b.state == ClientManagerState.CLOSED

    asyncio.run(_run())


def test_repeated_testclient_lifespans_resolve_active_controller_without_stale_closures(tmp_path, monkeypatch):
    defs_dir = _make_defs_dir(tmp_path / "repeated", rule_id="RULE-REP-1")
    app, _, _ = _build_test_app(tmp_path, defs_dir=defs_dir, name="repeated")
    orch_calls = _install_orchestrator_spy(monkeypatch)

    with TestClient(app, headers=AUTH_HEADERS) as c1:
        adm1 = app.state.admission_controller
        mgr1 = app.state.http_client_manager
        client1 = mgr1._client
        r1 = c1.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-REP-1"))
        assert r1.status_code == 200

    assert adm1.is_shutting_down is True
    assert client1.is_closed is True

    _make_defs_dir(tmp_path / "repeated", rule_id="RULE-REP-2")
    with TestClient(app, headers=AUTH_HEADERS) as c2:
        adm2 = app.state.admission_controller
        mgr2 = app.state.http_client_manager
        client2 = mgr2._client
        assert adm2 is not adm1 and adm2.is_shutting_down is False
        assert mgr2 is not mgr1 and client2 is not client1 and client2.is_closed is False

        r2 = c2.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-REP-2"))
        r3 = c2.post("/api/v1/analyze-audit", json=_sample_audit_payload("SESS-REP-3"))
        assert r2.status_code == 200
        assert r3.status_code == 200

    assert client2.is_closed is True
    assert orch_calls[0]["rules"][0]["rule_id"] == "RULE-REP-1"
    assert orch_calls[0]["http_client"] is client1
    assert orch_calls[1]["rules"][0]["rule_id"] == "RULE-REP-2"
    assert orch_calls[1]["http_client"] is client2
    assert orch_calls[2]["rules"][0]["rule_id"] == "RULE-REP-2"
    assert orch_calls[2]["http_client"] is client2


def test_route_shutdown_lease_denial_and_queued_waiter_rejection_for_item_and_audit(tmp_path, monkeypatch):
    defs_dir = _make_defs_dir(tmp_path / "route_deny", rule_id="RULE-RD")
    app, _, _ = _build_test_app(tmp_path, defs_dir=defs_dir, name="route_deny", max_concurrent=1, drain_timeout=1.0)
    _install_orchestrator_spy(monkeypatch)

    worker_entered = threading.Event()
    release_worker = threading.Event()
    import src.api.server as server_mod

    orig_build_manifest = server_mod._build_manifest_and_locators

    def _blocking_manifest(session_id, *args, **kwargs):
        if session_id == "SESS-HOLD-SLOT":
            worker_entered.set()
            release_worker.wait(timeout=5.0)
        return orig_build_manifest(session_id, *args, **kwargs)

    monkeypatch.setattr(server_mod, "_build_manifest_and_locators", _blocking_manifest)

    async def _run():
        transport = httpx.ASGITransport(app=app)
        async with httpx.AsyncClient(transport=transport, base_url="http://testserver") as ac:
            lifespan_cm = app.router.lifespan_context(app)
            await lifespan_cm.__aenter__()
            adm = app.state.admission_controller
            mgr = app.state.http_client_manager

            # Occupy the single execution slot + queue a waiter on /api/v1/analyze-audit
            active_task = asyncio.create_task(
                ac.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-HOLD-SLOT"), headers=AUTH_HEADERS)
            )
            assert await asyncio.to_thread(worker_entered.wait, 5.0)

            waiter_task = asyncio.create_task(
                ac.post("/api/v1/analyze-audit", json=_sample_audit_payload("SESS-QUEUED"), headers=AUTH_HEADERS)
            )
            deadline = time.monotonic() + 5.0
            while adm.waiting_count == 0 and time.monotonic() < deadline:
                await asyncio.sleep(0.01)
            assert adm.waiting_count == 1

            # Trigger teardown -> begins CLOSING and rejects queued waiter immediately with 503
            adm._shutdown_drain_timeout_seconds = 0.05
            teardown_task = asyncio.create_task(lifespan_cm.__aexit__(None, None, None))
            queued_resp = await waiter_task
            assert queued_resp.status_code == 503

            # Direct HTTP calls while CLOSING must be rejected with 503 on both routes without leaking permits
            deny_item = await ac.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-DENY-1"), headers=AUTH_HEADERS)
            deny_audit = await ac.post("/api/v1/analyze-audit", json=_sample_audit_payload("SESS-DENY-2"), headers=AUTH_HEADERS)
            assert deny_item.status_code == 503
            assert deny_audit.status_code == 503

            release_worker.set()
            active_resp = await active_task
            assert active_resp.status_code == 503
            await teardown_task

            assert mgr.state == ClientManagerState.CLOSED
            assert adm.active_count == 0
            assert adm.waiting_count == 0
            assert len(adm._active_contexts) == 0

            # Post-CLOSED routes still return 503 cleanly without leaking permit/context
            after_item = await ac.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-DENY-3"), headers=AUTH_HEADERS)
            after_audit = await ac.post("/api/v1/analyze-audit", json=_sample_audit_payload("SESS-DENY-4"), headers=AUTH_HEADERS)
            assert after_item.status_code == 503
            assert after_audit.status_code == 503
            assert adm.active_count == 0
            assert len(adm._active_contexts) == 0

            # Pre-handoff exception after lease acquisition rolls back BOTH lease and permit
            from src.api.server import _HttpClientLeaseManager, _create_shared_http_client

            c_pre = _create_shared_http_client()
            m_pre = _HttpClientLeaseManager(c_pre)
            app2, _, _ = _build_test_app(tmp_path / "pre_handoff", defs_dir=defs_dir, name="pre_handoff", max_concurrent=1)
            adm_pre = app2.state.admission_controller
            orig_acquire = adm_pre.acquire

            async def _acquire_then_flag_shutdown():
                p = await orig_acquire()
                adm_pre._shutting_down = True
                return p

            monkeypatch.setattr(adm_pre, "acquire", _acquire_then_flag_shutdown)
            app2.state.http_client_manager = m_pre
            t2 = httpx.ASGITransport(app=app2)
            async with httpx.AsyncClient(transport=t2, base_url="http://testserver") as ac2:
                r_pre = await ac2.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-PRE-HO"), headers=AUTH_HEADERS)
                assert r_pre.status_code == 503
            assert m_pre.active_leases == 0
            assert adm_pre.active_count == 0
            assert m_pre.begin_shutdown() is True
            await adm_pre.shutdown()

    asyncio.run(_run())


def test_orchestrator_construction_failure_closes_sqlite_checkpointer_without_masking_and_success_closes_once(
    tmp_path,
    monkeypatch,
):
    defs_dir = _make_defs_dir(tmp_path / "cp_guard", rule_id="RULE-CP")
    cp_path = tmp_path / "cp_guard_checkpoints.db"
    repo = AuditRepository(manager=DatabaseManager(db_path=str(tmp_path / "cp_guard_repo.db")))
    cfg = _make_config(defs_dir)
    app = create_app(
        repository=repo,
        checkpoint_db_path=str(cp_path),
        config=cfg,
        service_token=TEST_TOKEN,
    )

    import src.agents.orchestrator as orchestrator_mod
    import src.api.server as server_mod

    created_checkpointers: List[Any] = []
    closed_checkpointers: List[Any] = []
    orig_create_cp = server_mod.create_sqlite_checkpointer
    orig_close_cp = server_mod.close_checkpointer

    def _spied_create_cp(*args, **kwargs):
        cp = orig_create_cp(*args, **kwargs)
        created_checkpointers.append(cp)
        return cp

    def _spied_close_cp(cp):
        closed_checkpointers.append(cp)
        return orig_close_cp(cp)

    monkeypatch.setattr(server_mod, "create_sqlite_checkpointer", _spied_create_cp)
    monkeypatch.setattr(server_mod, "close_checkpointer", _spied_close_cp)
    monkeypatch.setattr(orchestrator_mod, "close_checkpointer", _spied_close_cp)

    # 1. Failure during LeadOrchestratorAgent.__init__ after real SQLite checkpointer creation
    orig_orch_init = LeadOrchestratorAgent.__init__

    def _failing_orch_init(self, *args, **kwargs):
        raise RuntimeError("simulated orchestrator init failure")

    with monkeypatch.context() as mp:
        mp.setattr(LeadOrchestratorAgent, "__init__", _failing_orch_init)
        with pytest.raises(RuntimeError, match="simulated orchestrator init failure"):
            with TestClient(app, headers=AUTH_HEADERS, raise_server_exceptions=True) as client:
                payload = _sample_item_payload("SESS-CP-FAIL")
                payload["persist_session"] = True
                client.post("/api/v1/analyze-item", json=payload)

    assert len(created_checkpointers) == 1
    failed_cp = created_checkpointers[0]
    assert closed_checkpointers == [failed_cp]
    with pytest.raises(sqlite3.ProgrammingError):
        failed_cp.conn.execute("SELECT 1;")
    assert cp_path.exists()
    cp_path.unlink()
    assert not cp_path.exists()

    # 2. Successful construction: open during orchestrator execution, closed exactly once at scope exit
    created_checkpointers.clear()
    closed_checkpointers.clear()
    conn_open_inside_work: List[int] = []
    mem_savers_seen: List[bool] = []

    def _ok_orchestrate_item(self, session_id, criterion, dossier_manifest, all_locators, thread_id=None):
        if hasattr(self.checkpointer, "conn"):
            row = self.checkpointer.conn.execute("SELECT 1;").fetchone()
            conn_open_inside_work.append(row[0])
            assert len(closed_checkpointers) == 0
        else:
            mem_savers_seen.append(True)
        return _fake_finding(session_id, criterion), []

    monkeypatch.setattr(LeadOrchestratorAgent, "__init__", orig_orch_init)
    monkeypatch.setattr(LeadOrchestratorAgent, "orchestrate_item", _ok_orchestrate_item)

    with TestClient(app, headers=AUTH_HEADERS, raise_server_exceptions=True) as client:
        ok_payload = _sample_item_payload("SESS-CP-OK")
        ok_payload["persist_session"] = True
        resp = client.post("/api/v1/analyze-item", json=ok_payload)
        assert resp.status_code == 200

        # Non-persistent request preserves MemorySaver without SQLite checkpointer creation
        mem_payload = _sample_item_payload("SESS-MEM-OK")
        mem_payload["persist_session"] = False
        mem_resp = client.post("/api/v1/analyze-item", json=mem_payload)
        assert mem_resp.status_code == 200

    assert conn_open_inside_work == [1]
    assert mem_savers_seen == [True]
    assert len(created_checkpointers) == 1
    ok_cp = created_checkpointers[0]
    assert len(closed_checkpointers) == 2  # [ok_cp (SQLite), MemorySaver (no-op from non-persistent call)]
    assert closed_checkpointers[0] is ok_cp
    with pytest.raises(sqlite3.ProgrammingError):
        ok_cp.conn.execute("SELECT 1;")
    cp_path.unlink()
    assert not cp_path.exists()


