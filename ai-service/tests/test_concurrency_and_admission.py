"""Deterministic tests for R06-02: Bounded Concurrency, Admission Control & Executor Permit Ownership."""
import asyncio
import hashlib
import threading

import httpx
import pytest

from config.settings import ConfigurationError, Settings, validate_startup_configuration
from src.api.server import SERVICE_TOKEN_HEADER, create_app
from src.core.models import AuditFinding
from src.core.state_types import AuditConclusionCategory, HumanReviewState
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository


TEST_TOKEN = "r06-02-isolated-test-token"
AUTH_HEADERS = {SERVICE_TOKEN_HEADER: TEST_TOKEN}


def _sample_item_payload(session_id: str = "SESS-R06-02"):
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
                "document_id": "DOC-R06-02",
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


def _build_app(
    tmp_path,
    *,
    max_concurrent: int = 1,
    max_waiting: int = 4,
    wait_timeout: float = 2.0,
    retry_after: int = 5,
    drain_timeout: float = 15.0,
):
    repo = AuditRepository(manager=DatabaseManager(db_path=str(tmp_path / "r0602_repo.db")))
    cfg = Settings(
        OLLAMA_HOST="http://127.0.0.1:19999",
        MAX_CONCURRENT_ANALYSES=max_concurrent,
        MAX_WAITING_ANALYSES=max_waiting,
        ADMISSION_WAIT_TIMEOUT_SECONDS=wait_timeout,
        RETRY_AFTER_SECONDS=retry_after,
        SHUTDOWN_DRAIN_TIMEOUT_SECONDS=drain_timeout,
        INTERNAL_SERVICE_TOKEN=TEST_TOKEN,
    )
    return create_app(
        repository=repo,
        checkpoint_db_path=str(tmp_path / "r0602_cp.db"),
        config=cfg,
        service_token=TEST_TOKEN,
    )


def _patch_orchestrator_with_barrier(monkeypatch, started_event: threading.Event, release_event: threading.Event):
    state = {"in_flight": 0, "max_in_flight": 0, "calls": 0}
    lock = threading.Lock()

    def _fake_orchestrate_item(self, session_id, criterion, dossier_manifest, all_locators, thread_id=None):
        with lock:
            state["in_flight"] += 1
            state["calls"] += 1
            state["max_in_flight"] = max(state["max_in_flight"], state["in_flight"])
        started_event.set()
        release_event.wait(timeout=10.0)
        with lock:
            state["in_flight"] -= 1
        finding = AuditFinding(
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
        return finding, []

    monkeypatch.setattr(
        "src.agents.orchestrator.LeadOrchestratorAgent.orchestrate_item",
        _fake_orchestrate_item,
    )
    return state


def test_zero_capacity_queue_rejects_immediately_with_503_without_queueing(tmp_path, monkeypatch):
    async def _run():
        started = threading.Event()
        release = threading.Event()
        _patch_orchestrator_with_barrier(monkeypatch, started, release)
        app = _build_app(tmp_path, max_concurrent=1, max_waiting=0, wait_timeout=5.0, retry_after=5)
        admission = app.state.admission_controller

        transport = httpx.ASGITransport(app=app)
        async with httpx.AsyncClient(transport=transport, base_url="http://127.0.0.1:8001") as client:
            t1 = asyncio.create_task(
                client.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-Z-1"), headers=AUTH_HEADERS)
            )
            await asyncio.to_thread(started.wait, 5.0)
            assert admission.active_count == 1
            assert admission.waiting_count == 0

            # Second request must be rejected immediately with 503 + Retry-After (never queued)
            r2 = await client.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-Z-2"), headers=AUTH_HEADERS)
            assert r2.status_code == 503
            assert r2.headers.get("retry-after") == "5"
            assert admission.waiting_count == 0

            release.set()
            r1 = await t1
            assert r1.status_code == 200
            await asyncio.sleep(0.05)
            assert admission.active_count == 0

    asyncio.run(_run())


def test_concurrency_serialization_queue_saturation_and_health_isolation(tmp_path, monkeypatch):
    async def _run():
        started = threading.Event()
        release = threading.Event()
        state = _patch_orchestrator_with_barrier(monkeypatch, started, release)
        app = _build_app(tmp_path, max_concurrent=1, max_waiting=4, wait_timeout=5.0, retry_after=5)
        admission = app.state.admission_controller

        transport = httpx.ASGITransport(app=app)
        async with httpx.AsyncClient(transport=transport, base_url="http://127.0.0.1:8001") as client:
            # 1 active + 4 queued = 5 total capacity
            t1 = asyncio.create_task(
                client.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-Q-1"), headers=AUTH_HEADERS)
            )
            await asyncio.to_thread(started.wait, 5.0)

            queued_tasks = [
                asyncio.create_task(
                    client.post("/api/v1/analyze-item", json=_sample_item_payload(f"SESS-Q-{i}"), headers=AUTH_HEADERS)
                )
                for i in range(2, 6)
            ]
            # Yield to let queued tasks enqueue via put/append on event loop
            for _ in range(10):
                if admission.waiting_count == 4:
                    break
                await asyncio.sleep(0.01)
            assert admission.active_count == 1
            assert admission.waiting_count == 4

            # /health and /ready remain completely unblocked while analysis + queue are 100% saturated
            h = await client.get("/health", headers=AUTH_HEADERS)
            r = await client.get("/ready", headers=AUTH_HEADERS)
            assert h.status_code == 200
            assert r.status_code == 200

            # 6th concurrent request is rejected immediately with 503 + Retry-After
            r6 = await client.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-Q-6"), headers=AUTH_HEADERS)
            assert r6.status_code == 503
            assert r6.headers.get("retry-after") == "5"

            # Unblock all admitted work; verify strict serialization (max_in_flight == 1)
            release.set()
            results = await asyncio.gather(t1, *queued_tasks)
            assert all(resp.status_code == 200 for resp in results)
            assert state["calls"] == 5
            assert state["max_in_flight"] == 1
            await asyncio.sleep(0.05)
            assert admission.active_count == 0
            assert admission.waiting_count == 0

    asyncio.run(_run())


def test_http_caller_cancellation_retains_permit_until_executor_finishes(tmp_path, monkeypatch):
    async def _run():
        started = threading.Event()
        release = threading.Event()
        _patch_orchestrator_with_barrier(monkeypatch, started, release)
        app = _build_app(tmp_path, max_concurrent=1, max_waiting=0, wait_timeout=1.0)
        admission = app.state.admission_controller

        transport = httpx.ASGITransport(app=app)
        async with httpx.AsyncClient(transport=transport, base_url="http://127.0.0.1:8001") as client:
            t1 = asyncio.create_task(
                client.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-CANCEL-1"), headers=AUTH_HEADERS)
            )
            await asyncio.to_thread(started.wait, 5.0)
            assert admission.active_count == 1

            # Cancel HTTP caller task while executor thread is still blocked
            t1.cancel()
            with pytest.raises(asyncio.CancelledError):
                await t1

            # Permit MUST still be held because executor thread has not finished
            assert admission.active_count == 1
            r2 = await client.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-CANCEL-2"), headers=AUTH_HEADERS)
            assert r2.status_code == 503

            # Now allow the executor thread to finish -> callback releases permit
            release.set()
            for _ in range(50):
                if admission.active_count == 0:
                    break
                await asyncio.sleep(0.01)
            assert admission.active_count == 0

            # Subsequent request now succeeds
            r3 = await client.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-CANCEL-3"), headers=AUTH_HEADERS)
            assert r3.status_code == 200

    asyncio.run(_run())


def test_wrapper_task_cancellation_never_releases_permit_while_executor_active(tmp_path):
    async def _run():
        app = _build_app(tmp_path, max_concurrent=1, max_waiting=0)
        admission = app.state.admission_controller
        started = threading.Event()
        release = threading.Event()

        def _blocking_callable():
            started.set()
            release.wait(timeout=10.0)
            return "done"

        permit = await admission.acquire()
        assert admission.active_count == 1
        assert permit.released is False

        wrapper_task = asyncio.create_task(admission.run_admitted(permit, _blocking_callable, corr_id="CORR-WRAP"))
        await asyncio.to_thread(started.wait, 5.0)

        wrapper_task.cancel()
        with pytest.raises(asyncio.CancelledError):
            await wrapper_task

        # Permit must NOT be released while _blocking_callable is still running
        assert permit.released is False
        assert admission.active_count == 1

        release.set()
        for _ in range(50):
            if permit.released and admission.active_count == 0:
                break
            await asyncio.sleep(0.01)
        assert permit.released is True
        assert admission.active_count == 0

        await admission.shutdown()

    asyncio.run(_run())


def test_executor_submit_failure_and_immediate_completion_and_double_release_guard(tmp_path):
    async def _run():
        app = _build_app(tmp_path, max_concurrent=1, max_waiting=1)
        admission = app.state.admission_controller

        # 1. Immediate completion schedules permit release via call_soon_threadsafe
        p1 = await admission.acquire()
        res = await admission.run_admitted(p1, lambda: 42, corr_id="CORR-FAST")
        assert res == 42
        for _ in range(50):
            if p1.released and admission.active_count == 0:
                break
            await asyncio.sleep(0.01)
        assert p1.released is True
        assert admission.active_count == 0

        # Double release is idempotent and never drives active_count negative
        p1.release()
        assert admission.active_count == 0

        # 2. executor.submit() failure releases the permit immediately
        p2 = await admission.acquire()
        assert admission.active_count == 1
        admission._executor.shutdown(wait=True)
        with pytest.raises(RuntimeError):
            await admission.run_admitted(p2, lambda: 99, corr_id="CORR-SUBMIT-FAIL")
        assert p2.released is True
        assert admission.active_count == 0

    asyncio.run(_run())


def test_queue_wait_timeout_and_exception_release_permit(tmp_path, monkeypatch):
    async def _run():
        started = threading.Event()
        release = threading.Event()
        _patch_orchestrator_with_barrier(monkeypatch, started, release)
        app = _build_app(tmp_path, max_concurrent=1, max_waiting=1, wait_timeout=0.05)
        admission = app.state.admission_controller

        transport = httpx.ASGITransport(app=app)
        async with httpx.AsyncClient(transport=transport, base_url="http://127.0.0.1:8001") as client:
            t1 = asyncio.create_task(
                client.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-TO-1"), headers=AUTH_HEADERS)
            )
            await asyncio.to_thread(started.wait, 5.0)

            # Queued request times out at 0.05s -> 503, leaving active_count == 1
            r2 = await client.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-TO-2"), headers=AUTH_HEADERS)
            assert r2.status_code == 503
            assert admission.active_count == 1
            assert admission.waiting_count == 0

            release.set()
            r1 = await t1
            assert r1.status_code == 200
            for _ in range(50):
                if admission.active_count == 0:
                    break
                await asyncio.sleep(0.01)
            assert admission.active_count == 0

        # Exception during active work releases permit
        def _boom(*args, **kwargs):
            raise RuntimeError("synthetic failure")

        monkeypatch.setattr("src.agents.orchestrator.LeadOrchestratorAgent.orchestrate_item", _boom)
        async with httpx.AsyncClient(transport=httpx.ASGITransport(app=app), base_url="http://127.0.0.1:8001") as client:
            with pytest.raises(RuntimeError):
                await client.post("/api/v1/analyze-item", json=_sample_item_payload("SESS-ERR-1"), headers=AUTH_HEADERS)
            for _ in range(50):
                if admission.active_count == 0:
                    break
                await asyncio.sleep(0.01)
            assert admission.active_count == 0

    asyncio.run(_run())


def test_shutdown_with_worker_outliving_grace_period_and_loop_closure(tmp_path):
    started = threading.Event()
    release = threading.Event()
    worker_done = threading.Event()

    async def _run():
        app = _build_app(tmp_path, max_concurrent=1, max_waiting=2, wait_timeout=5.0, drain_timeout=1.0)
        admission = app.state.admission_controller

        def _slow_worker():
            started.set()
            release.wait(timeout=5.0)
            worker_done.set()
            return "finished"

        p1 = await admission.acquire()
        worker_fut = asyncio.create_task(admission.run_admitted(p1, _slow_worker, corr_id="CORR-SLOW"))
        await asyncio.to_thread(started.wait, 5.0)

        queued_task = asyncio.create_task(admission.acquire())
        await asyncio.sleep(0.01)
        assert admission.waiting_count == 1

        # Shutdown while 1 worker is active and 1 waiter is queued
        await admission.shutdown()

        # Queued waiter must fail immediately with 503
        with pytest.raises(Exception) as exc_info:
            await queued_task
        assert getattr(exc_info.value, "status_code", None) == 503

        # New admission is rejected after shutdown begins
        with pytest.raises(Exception) as exc_new:
            await admission.acquire()
        assert getattr(exc_new.value, "status_code", None) == 503

        # Active permit was NOT prematurely released when drain grace period expired
        assert p1.released is False
        assert admission.active_count == 1

        # Cleanup task reference before loop closes
        worker_fut.cancel()
        try:
            await worker_fut
        except asyncio.CancelledError:
            pass

    asyncio.run(_run())
    # Event loop is now closed; unblock worker and confirm _on_executor_done handles closed loop cleanly
    release.set()
    assert worker_done.wait(timeout=5.0)


def test_auth_and_r0601_checks_reject_before_consuming_admission_slots(tmp_path, monkeypatch):
    async def _run():
        app = _build_app(tmp_path, max_concurrent=1, max_waiting=0)
        admission = app.state.admission_controller

        transport = httpx.ASGITransport(app=app)
        async with httpx.AsyncClient(transport=transport, base_url="http://127.0.0.1:8001") as client:
            # Missing auth -> 401
            r_unauth = await client.post("/api/v1/analyze-item", json=_sample_item_payload())
            assert r_unauth.status_code == 401
            assert admission.active_count == 0

            # Too many items -> 422
            too_many = {
                "session_id": "SESS-ITEMS",
                "items": [_sample_item_payload()["criterion"] for _ in range(201)],
                "evidences": [],
                "persist_session": False,
            }
            r_items = await client.post("/api/v1/analyze-audit", json=too_many, headers=AUTH_HEADERS)
            assert r_items.status_code == 422
            assert admission.active_count == 0

    asyncio.run(_run())


@pytest.mark.parametrize("bad_kwargs", [
    {"MAX_CONCURRENT_ANALYSES": 0},
    {"MAX_WAITING_ANALYSES": -1},
    {"ADMISSION_WAIT_TIMEOUT_SECONDS": -0.5},
    {"RETRY_AFTER_SECONDS": 0},
    {"SHUTDOWN_DRAIN_TIMEOUT_SECONDS": 0.5},
])
def test_concurrency_configuration_validation_fails_closed(bad_kwargs):
    cfg = Settings(**bad_kwargs)
    with pytest.raises(ConfigurationError):
        validate_startup_configuration(cfg, check_definitions_dir=False)
