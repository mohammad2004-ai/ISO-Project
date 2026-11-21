"""Deterministic tests for R06-03: Cooperative Cancellation, Atomic Persistence & Cleanup."""
import asyncio
from contextlib import closing
import hashlib
import sqlite3
import threading
from types import SimpleNamespace

import docx
import httpx
import pymupdf
import pytest

from config.settings import Settings
from src.agents.applicability_agent import ApplicabilityGovernanceAgent
from src.agents.compliance_agent import ComplianceGapAnalysisAgent
from src.agents.evidence_agent import EvidenceAnalysisCitationAgent
from src.agents.inference.local_engine import LocalInferenceEngine
from src.agents.orchestrator import LeadOrchestratorAgent
from src.agents.protocols import VerbatimCitation
from src.api.server import SERVICE_TOKEN_HEADER, _build_manifest_and_locators, EvidenceInputPayload, create_app
from src.core.cancellation import AnalysisCancelledError, CancellationContext
from src.core.models import (
    AbsenceProvenanceRecord,
    ApplicableCriterion,
    AuditFinding,
    AuditSession,
    DossierDocument,
    DossierManifest,
    EvidenceVerification,
    SourceLocator,
)
from src.core.state_types import AuditConclusionCategory, EvidenceAdequacyStatus, HumanReviewState
from src.ingestion.docx_parser import parse_docx_file
from src.ingestion.pdf_parser import parse_pdf_file
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository


TEST_TOKEN = "r06-03-isolated-test-token"
AUTH_HEADERS = {SERVICE_TOKEN_HEADER: TEST_TOKEN}


def _make_criterion(cid: str = "HC-8.5.1-01", code: str = "8.5.1-01") -> ApplicableCriterion:
    return ApplicableCriterion(
        criterion_id=cid,
        template_id="ZU-ISO-V1",
        sequence_order=1,
        item_code=code,
        criteria_text_verbatim="هل توجد خطة سنوية معتمدة للتثقيف الصحي؟",
        criteria_text_normalized="هل توجد خطه سنويه معتمده للتثقيف الصحي",
        clause_reference="ISO 21001:2025 - 8.5.1",
    )


def _sample_audit_payload(session_id: str = "SESS-R06-03", items_count: int = 2, persist: bool = True):
    ev_text = "خطة التثقيف الصحي المعتمدة للمركز الصحي لعام 2026."
    return {
        "session_id": session_id,
        "entity_code": "HEALTH_CENTER",
        "items": [
            {
                "criterion_id": f"HC-8.5.1-0{i}",
                "item_code": f"8.5.1-0{i}",
                "criteria_text": f"معيار التقييم رقم {i}",
                "clause_reference": "ISO 21001:2025 - 8.5.1",
            }
            for i in range(1, items_count + 1)
        ],
        "evidences": [
            {
                "document_id": "DOC-R06-03",
                "document_code": "HC-PLAN-2026",
                "original_filename": "plan.txt",
                "sha256_hash": hashlib.sha256(ev_text.encode("utf-8")).hexdigest(),
                "page_number": 1,
                "paragraph_index": 1,
                "text": ev_text,
            }
        ],
        "persist_session": persist,
    }


def _build_app(tmp_path, *, max_concurrent: int = 1):
    db_path = tmp_path / "r0603_repo.db"
    cp_path = tmp_path / "r0603_cp.db"
    repo = AuditRepository(manager=DatabaseManager(db_path=str(db_path)))
    cfg = Settings(
        OLLAMA_HOST="http://127.0.0.1:19999",
        MAX_CONCURRENT_ANALYSES=max_concurrent,
        MAX_WAITING_ANALYSES=2,
        ADMISSION_WAIT_TIMEOUT_SECONDS=2.0,
        SHUTDOWN_DRAIN_TIMEOUT_SECONDS=2.0,
        INTERNAL_SERVICE_TOKEN=TEST_TOKEN,
    )
    app = create_app(
        repository=repo,
        checkpoint_db_path=str(cp_path),
        config=cfg,
        service_token=TEST_TOKEN,
    )
    return app, repo, db_path, cp_path


def test_cancellation_context_state_machine_and_persistence_separation():
    # 1. Pre-commit cancellation wins and is idempotent
    ctx1 = CancellationContext(correlation_id="C1", session_id="S1")
    assert ctx1.state == "ACTIVE"
    assert ctx1.persistence_outcome == "NOT_ATTEMPTED"
    assert ctx1.cancel("client_disconnected") is True
    assert ctx1.cancel("server_shutdown") is False  # idempotent, keeps first reason
    assert ctx1.reason == "client_disconnected"
    assert ctx1.state == "CANCELLED"
    assert ctx1.persistence_outcome == "ABORTED_BY_CANCELLATION"
    assert ctx1.try_begin_commit() is False

    # Cleanup failure never converts CANCELLED into FAILED
    ctx1.record_cleanup(False, ["thread=t1: locked"])
    assert ctx1.state == "CANCELLED"
    assert ctx1.cleanup_succeeded is False

    # 2. Non-persistent success records NOT_REQUESTED
    ctx2 = CancellationContext(correlation_id="C2", session_id="S2")
    assert ctx2.try_begin_commit() is True
    assert ctx2.state == "COMMITTING"
    assert ctx2.cancel("late") is False  # cannot overwrite COMMITTING
    ctx2.mark_committed(persisted=False)
    assert ctx2.state == "COMPLETED"
    assert ctx2.persistence_outcome == "NOT_REQUESTED"
    assert ctx2.cancel("after") is False

    # 3. Persistent failure vs unexpected worker failure before persistence
    ctx3 = CancellationContext(correlation_id="C3", session_id="S3")
    assert ctx3.try_begin_commit() is True
    ctx3.mark_failed(during_persistence=True)
    assert ctx3.state == "FAILED"
    assert ctx3.persistence_outcome == "FAILED"

    ctx4 = CancellationContext(correlation_id="C4", session_id="S4")
    ctx4.mark_failed(during_persistence=False)
    assert ctx4.state == "FAILED"
    assert ctx4.persistence_outcome == "NOT_ATTEMPTED"


def test_local_inference_engine_checks_before_health_and_propagates_post_http_cancellation(monkeypatch):
    # 1. Pre-cancelled context stops BEFORE check_health() (/api/tags) is ever called
    ctx = CancellationContext(correlation_id="C-LLM-1", session_id="S-LLM-1")
    ctx.cancel("explicit_cancel")
    engine = LocalInferenceEngine(host="http://127.0.0.1:19999", cancellation=ctx)
    monkeypatch.setattr(engine, "check_health", lambda *a, **kw: (_ for _ in ()).throw(AssertionError("check_health must not be called")))
    with pytest.raises(AnalysisCancelledError):
        engine.generate("test prompt")

    # 2. In-flight httpx.Client.post() returns, then post-inference checkpoint raises AnalysisCancelledError
    ctx2 = CancellationContext(correlation_id="C-LLM-2", session_id="S-LLM-2")
    engine2 = LocalInferenceEngine(host="http://127.0.0.1:19999", cancellation=ctx2)
    monkeypatch.setattr(
        engine2,
        "check_health",
        lambda *a, **kw: SimpleNamespace(is_connected=True, is_model_ready=True, error_message=None),
    )

    class _FakePostClient:
        def __init__(self, *args, **kwargs):
            pass

        def __enter__(self):
            return self

        def __exit__(self, exc_type, exc, tb):
            return False

        def post(self, url, json):
            # Cancel while the blocking HTTP call is in progress
            ctx2.cancel("client_disconnected")
            return SimpleNamespace(status_code=200, json=lambda: {"response": "{}"})

    monkeypatch.setattr(httpx, "Client", _FakePostClient)
    with pytest.raises(AnalysisCancelledError):
        engine2.generate("test prompt")


def test_pdf_and_docx_extraction_cancellation_propagates_and_cleans_up(tmp_path):
    # Build real searchable 2-page PDF and 2-paragraph DOCX
    pdf_path = tmp_path / "sample.pdf"
    pdf_doc = pymupdf.open()
    p1 = pdf_doc.new_page()
    p1.insert_text((72, 72), "Page one evidence text for Zarqa Health Center.")
    p2 = pdf_doc.new_page()
    p2.insert_text((72, 72), "Page two evidence text for Zarqa Health Center.")
    pdf_bytes = pdf_doc.tobytes()
    pdf_doc.close()
    pdf_path.write_bytes(pdf_bytes)

    docx_path = tmp_path / "sample.docx"
    wdoc = docx.Document()
    wdoc.add_paragraph("Paragraph one evidence text.")
    wdoc.add_paragraph("Paragraph two evidence text.")
    wdoc.save(str(docx_path))
    docx_bytes = docx_path.read_bytes()

    # Pre-cancelled PDF & DOCX direct parser calls raise AnalysisCancelledError (and PDF remains unlinkable)
    ctx_pdf = CancellationContext(correlation_id="CPDF", session_id="SPDF")
    ctx_pdf.cancel("explicit_cancel")
    with pytest.raises(AnalysisCancelledError):
        parse_pdf_file(pdf_path, document_id="D-PDF", cancellation=ctx_pdf)
    pdf_path.unlink()  # proves PyMuPDF handle was not leaked

    ctx_docx = CancellationContext(correlation_id="CDOCX", session_id="SDOCX")
    ctx_docx.cancel("explicit_cancel")
    with pytest.raises(AnalysisCancelledError):
        parse_docx_file(docx_path, document_id="D-DOCX", cancellation=ctx_docx)

    # _build_manifest_and_locators propagates AnalysisCancelledError without converting to EXTRACTION_FAILED
    import base64
    ev_pdf = EvidenceInputPayload(
        document_id="EV-PDF",
        original_filename="sample.pdf",
        sha256_hash=hashlib.sha256(pdf_bytes).hexdigest(),
        content_base64=base64.b64encode(pdf_bytes).decode("ascii"),
    )
    ev_docx = EvidenceInputPayload(
        document_id="EV-DOCX",
        original_filename="sample.docx",
        sha256_hash=hashlib.sha256(docx_bytes).hexdigest(),
        content_base64=base64.b64encode(docx_bytes).decode("ascii"),
    )
    with pytest.raises(AnalysisCancelledError):
        _build_manifest_and_locators("S-EXT", [ev_pdf, ev_docx], cancellation=ctx_pdf)


def test_agent_exception_boundaries_propagate_cancellation(monkeypatch):
    ctx = CancellationContext(correlation_id="C-AG", session_id="S-AG")
    ctx.cancel("explicit_cancel")
    crit = _make_criterion()
    manifest = DossierManifest(manifest_id="M1", session_id="S-AG", total_documents=0, manifest_hash_sha256="a" * 64, documents=[])

    # 1. ApplicabilityGovernanceAgent
    app_agent = ApplicabilityGovernanceAgent()
    monkeypatch.setattr(app_agent, "assess_item", lambda *a, **kw: (_ for _ in ()).throw(AnalysisCancelledError("explicit_cancel")))
    with pytest.raises(AnalysisCancelledError):
        app_agent.evaluate_item_with_trace("S-AG", crit)

    # 2. EvidenceAnalysisCitationAgent
    ev_agent = EvidenceAnalysisCitationAgent()
    monkeypatch.setattr(ev_agent.retriever, "retrieve_candidates", lambda *a, **kw: (_ for _ in ()).throw(AnalysisCancelledError("explicit_cancel")))
    with pytest.raises(AnalysisCancelledError):
        ev_agent.analyze_evidence("S-AG", crit, manifest, [])

    # 3. ComplianceGapAnalysisAgent
    comp_agent = ComplianceGapAnalysisAgent(inference_engine=LocalInferenceEngine(host="http://127.0.0.1:19999", cancellation=ctx))
    monkeypatch.setattr(comp_agent, "is_llm_available", lambda: True)
    cit = VerbatimCitation(
        document_id="DOC-1",
        original_filename="plan.txt",
        file_hash_sha256="a" * 64,
        page_number=1,
        verbatim_quote="خطة التثقيف الصحي المعتمدة لعام 2026.",
        exact_match_verified=True,
    )
    with pytest.raises(AnalysisCancelledError):
        comp_agent.formulate_proposal("S-AG", crit, [cit], 0.9, [])

    # 4. LeadOrchestratorAgent.execute_audit
    orch = LeadOrchestratorAgent(cancellation=ctx, persist_traces=False)
    monkeypatch.setattr(
        orch.applicability_agent,
        "resolve_criteria",
        lambda *a, **kw: ([crit], []),
    )
    with pytest.raises(AnalysisCancelledError):
        orch.execute_audit(
            "S-AG",
            SimpleNamespace(name_ar="المركز الصحي"),
            SimpleNamespace(),
            manifest,
            [],
        )


def test_batch_cancellation_deletes_all_request_checkpoints_and_keeps_audit_db_empty(tmp_path, monkeypatch):
    app, repo, db_path, cp_path = _build_app(tmp_path, max_concurrent=1)

    item1_done = threading.Event()
    proceed_item2 = threading.Event()
    calls = {"count": 0}
    orig_orchestrate = LeadOrchestratorAgent.orchestrate_item

    def _wrapped_orchestrate(self, session_id, criterion, dossier_manifest, all_locators, thread_id=None):
        calls["count"] += 1
        if calls["count"] == 1:
            res = orig_orchestrate(self, session_id, criterion, dossier_manifest, all_locators, thread_id=thread_id)
            item1_done.set()
            proceed_item2.wait(timeout=5.0)
            return res
        return orig_orchestrate(self, session_id, criterion, dossier_manifest, all_locators, thread_id=thread_id)

    monkeypatch.setattr(LeadOrchestratorAgent, "orchestrate_item", _wrapped_orchestrate)

    async def _run():
        transport = httpx.ASGITransport(app=app)
        async with httpx.AsyncClient(transport=transport, base_url="http://127.0.0.1:8001") as client:
            t = asyncio.create_task(
                client.post(
                    "/api/v1/analyze-audit",
                    json=_sample_audit_payload("SESS-BATCH-CANCEL", items_count=2, persist=True),
                    headers=AUTH_HEADERS,
                )
            )
            await asyncio.to_thread(item1_done.wait, 5.0)
            # Item 1 checkpoint has now been written to SqliteSaver; cancel via admission shutdown
            # (or direct context cancel) before item 2 proceeds
            admission = app.state.admission_controller
            assert len(admission._active_contexts) == 1
            active_ctx = next(iter(admission._active_contexts.values()))
            active_ctx.cancel("client_disconnected")
            proceed_item2.set()

            resp = await t
            # Never returns 200 OK false success
            assert resp.status_code == 503
            assert active_ctx.state == "CANCELLED"
            assert active_ctx.persistence_outcome == "ABORTED_BY_CANCELLATION"
            assert active_ctx.cleanup_succeeded is True

            # Wait for R06-02 executor done callback to release permit & deregister context
            for _ in range(50):
                if admission.active_count == 0 and len(admission._active_contexts) == 0:
                    break
                await asyncio.sleep(0.01)
            assert admission.active_count == 0
            assert len(admission._active_contexts) == 0

    asyncio.run(_run())

    # Verify zero partial rows in zu_audit.db and zero checkpoints left for the cancelled threads
    assert repo.get_audit_session("SESS-BATCH-CANCEL") is None
    assert repo.list_findings_for_session("SESS-BATCH-CANCEL") == []
    assert repo.get_agent_traces_for_session("SESS-BATCH-CANCEL") == []
    with closing(sqlite3.connect(str(cp_path))) as conn:
        cp_rows = conn.execute("SELECT COUNT(*) FROM checkpoints").fetchone()[0]
    assert cp_rows == 0


def test_atomic_bundle_rollback_including_absence_and_evidence_links(tmp_path, monkeypatch):
    app, repo, db_path, cp_path = _build_app(tmp_path, max_concurrent=1)

    # 1. Direct unit test of save_completed_session_bundle rolling back all 8 tables on error
    doc = DossierDocument(
        document_id="DOC-ATOMIC",
        session_id="SESS-ATOMIC-FAIL",
        file_path="api-evidence/a.txt",
        relative_path="a.txt",
        original_filename="a.txt",
        file_type="TXT",
        file_size_bytes=10,
        file_hash_sha256="a" * 64,
    )
    manifest = DossierManifest(
        manifest_id="MAN-ATOMIC",
        session_id="SESS-ATOMIC-FAIL",
        total_documents=1,
        manifest_hash_sha256="b" * 64,
        documents=[doc],
    )
    loc = SourceLocator(
        document_id="DOC-ATOMIC",
        original_filename="a.txt",
        file_hash_sha256="a" * 64,
        page_number=1,
        verbatim_text="نص الدليل",
        normalized_text="نص الدليل",
    )
    finding = AuditFinding(
        finding_id="FND-ATOMIC-1",
        session_id="SESS-ATOMIC-FAIL",
        criterion_id="C1",
        item_code="8.5.1-01",
        criteria_text="نص المعيار",
        clause_reference="8.5.1",
        conclusion_category=AuditConclusionCategory.EVIDENCE_NOT_PROVIDED,
        summary_ar="ملخص",
        review_state=HumanReviewState.PROPOSED_BY_SYSTEM,
        advisory_only=True,
        verification_details=EvidenceVerification(
            verification_id="VER-ATOMIC-1",
            criterion_id="C1",
            adequacy_status=EvidenceAdequacyStatus.INSUFFICIENT,
            candidate_similarity_score=0.0,
            verification_notes="اختبار التراجع الذري",
            matched_locators=[loc],
        ),
        absence_provenance=AbsenceProvenanceRecord(
            absence_record_id="ABS-1",
            finding_id="FND-ATOMIC-1",
            session_id="SESS-ATOMIC-FAIL",
            criterion_id="C1",
            dossier_manifest_hash="b" * 64,
        ),
    )
    session = AuditSession(
        session_id="SESS-ATOMIC-FAIL",
        entity_id="HEALTH_CENTER",
        checklist_id="ZU-CHK-ADMIN-2026",
        checklist_version="1.0",
        standard_id="ISO21001",
        standard_edition="2025",
        dossier_manifest_id="MAN-ATOMIC",
        status="IN_REVIEW",
    )

    monkeypatch.setattr(repo, "_insert_traces", lambda *a, **kw: (_ for _ in ()).throw(sqlite3.OperationalError("forced trace error")))
    with pytest.raises(sqlite3.OperationalError):
        repo.save_completed_session_bundle(session, manifest, [loc], [finding], [{"trace_id": "T1"}])

    with closing(sqlite3.connect(str(db_path))) as conn:
        for tbl in (
            "audit_sessions",
            "dossier_manifests",
            "dossier_documents",
            "extracted_locators",
            "audit_findings",
            "absence_provenance_records",
            "finding_evidence_links",
            "agent_execution_traces",
        ):
            assert conn.execute(f"SELECT COUNT(*) FROM {tbl}").fetchone()[0] == 0

    # 2. HTTP-level persistence failure after successful graph execution cleans checkpoints & marks FAILED
    monkeypatch.setattr(
        repo,
        "save_completed_session_bundle",
        lambda *a, **kw: (_ for _ in ()).throw(sqlite3.OperationalError("commit failed")),
    )

    async def _run():
        async with httpx.AsyncClient(transport=httpx.ASGITransport(app=app, raise_app_exceptions=False), base_url="http://127.0.0.1:8001") as client:
            resp = await client.post(
                "/api/v1/analyze-audit",
                json=_sample_audit_payload("SESS-HTTP-DB-FAIL", items_count=1, persist=True),
                headers=AUTH_HEADERS,
            )
            assert resp.status_code == 500

    asyncio.run(_run())
    with closing(sqlite3.connect(str(cp_path))) as conn:
        assert conn.execute("SELECT COUNT(*) FROM checkpoints").fetchone()[0] == 0


def test_shutdown_signals_active_contexts_and_submit_failure_deregisters_context(tmp_path):
    async def _run():
        app, _, _, _ = _build_app(tmp_path, max_concurrent=1)
        admission = app.state.admission_controller
        started = threading.Event()
        release = threading.Event()
        ctx = CancellationContext(correlation_id="C-SH", session_id="S-SH")

        def _worker():
            started.set()
            release.wait(timeout=5.0)
            ctx.raise_if_cancelled()
            return "ok"

        p1 = await admission.acquire()
        task = asyncio.create_task(admission.run_admitted(p1, _worker, corr_id="C-SH", cancellation=ctx))
        await asyncio.to_thread(started.wait, 5.0)
        assert len(admission._active_contexts) == 1

        # Trigger shutdown while worker runs; context is signalled, permit retained until worker exits
        shutdown_task = asyncio.create_task(admission.shutdown())
        await asyncio.sleep(0.05)
        assert ctx.state == "CANCELLED"
        assert ctx.reason == "server_shutdown"
        assert admission.active_count == 1
        assert p1.released is False

        release.set()
        with pytest.raises(AnalysisCancelledError):
            await task
        await shutdown_task
        assert admission.active_count == 0
        assert len(admission._active_contexts) == 0

        # Submit failure on a fresh controller deregisters active context and releases permit
        app2, _, _, _ = _build_app(tmp_path / "sub", max_concurrent=1)
        adm2 = app2.state.admission_controller
        p2 = await adm2.acquire()
        ctx2 = CancellationContext(correlation_id="C-SUB", session_id="S-SUB")
        adm2._executor.shutdown(wait=True)
        with pytest.raises(RuntimeError):
            await adm2.run_admitted(p2, lambda: 1, corr_id="C-SUB", cancellation=ctx2)
        assert p2.released is True
        assert adm2.active_count == 0
        assert len(adm2._active_contexts) == 0

    asyncio.run(_run())


def test_cleanup_failure_preserves_cancelled_state_on_independent_threads(tmp_path):
    from src.api.server import _cleanup_cancelled_or_failed_checkpoints

    ctx = CancellationContext(correlation_id="C-CLN", session_id="S-CLN")
    ctx.cancel("client_disconnected")

    class _BadCheckpointer:
        def __init__(self):
            self.calls = []

        def delete_thread(self, tid: str) -> None:
            self.calls.append(tid)
            if tid == "t1":
                raise sqlite3.OperationalError("simulated cleanup error")

    cp = _BadCheckpointer()
    _cleanup_cancelled_or_failed_checkpoints(cp, ["t1", "t2"], ctx)
    # Both thread IDs were attempted independently; state remains CANCELLED
    assert cp.calls == ["t1", "t2"]
    assert ctx.state == "CANCELLED"
    assert ctx.cleanup_succeeded is False
    assert len(ctx.cleanup_errors) == 1


def test_verification_critic_receives_cancellation_and_propagates_without_agent_error():
    from src.agents.audit_graph import AuditGraphBuilder
    from src.agents.critic_agent import VerificationCriticAgent
    from src.agents.protocols import ComplianceProposal

    ctx = CancellationContext(correlation_id="C-CRIT", session_id="S-CRIT")
    builder = AuditGraphBuilder(cancellation=ctx)
    assert builder.critic_agent.cancellation is ctx

    crit = _make_criterion()
    cit = VerbatimCitation(
        document_id="DOC-1",
        original_filename="plan.txt",
        file_hash_sha256="a" * 64,
        page_number=1,
        verbatim_quote="خطة التثقيف الصحي المعتمدة لعام 2026.",
        exact_match_verified=True,
    )
    proposal = ComplianceProposal(
        criterion_id=crit.criterion_id,
        conclusion_category=AuditConclusionCategory.CONFORMING,
        adequacy_status=EvidenceAdequacyStatus.SUFFICIENT,
        summary_ar="ملخص",
        detailed_rationale_ar="مبرر",
        citations=[cit],
    )
    loc = SourceLocator(
        document_id="DOC-1",
        original_filename="plan.txt",
        file_hash_sha256="a" * 64,
        page_number=1,
        verbatim_text="خطة التثقيف الصحي المعتمدة لعام 2026.",
        normalized_text="خطه التثقيف الصحي المعتمده لعام 2026",
    )

    # Cancel mid-citation loop
    critic = VerificationCriticAgent(cancellation=ctx)
    calls = {"n": 0}
    orig_check = ctx.raise_if_cancelled

    def _cancel_on_citation_loop():
        calls["n"] += 1
        if calls["n"] >= 2:
            ctx.cancel("explicit_cancel")
        orig_check()

    ctx.raise_if_cancelled = _cancel_on_citation_loop
    with pytest.raises(AnalysisCancelledError):
        critic.evaluate_proposal("S-CRIT", crit, proposal, [loc])


def test_real_asgi_http_disconnect_signals_context_and_retains_permit_until_worker_exits(tmp_path, monkeypatch):
    import json

    db_path = tmp_path / "asgi_repo.db"
    cp_path = tmp_path / "asgi_cp.db"
    repo = AuditRepository(manager=DatabaseManager(db_path=str(db_path)))
    cfg = Settings(
        OLLAMA_HOST="http://127.0.0.1:19999",
        MAX_CONCURRENT_ANALYSES=1,
        MAX_WAITING_ANALYSES=2,
        ADMISSION_WAIT_TIMEOUT_SECONDS=2.0,
        DISCONNECT_POLL_INTERVAL_SECONDS=0.05,
        SHUTDOWN_DRAIN_TIMEOUT_SECONDS=2.0,
        INTERNAL_SERVICE_TOKEN=TEST_TOKEN,
    )
    app = create_app(
        repository=repo,
        checkpoint_db_path=str(cp_path),
        config=cfg,
        service_token=TEST_TOKEN,
    )

    worker_started = threading.Event()
    worker_release = threading.Event()
    captured_ctx = {}

    def _blocking_orchestrate_item(self, *args, **kwargs):
        captured_ctx["ctx"] = self.cancellation
        worker_started.set()
        worker_release.wait(timeout=5.0)
        self.cancellation.raise_if_cancelled()
        raise AssertionError("Worker should have observed AnalysisCancelledError")

    monkeypatch.setattr(LeadOrchestratorAgent, "orchestrate_item", _blocking_orchestrate_item)

    async def _run():
        body = json.dumps(_sample_audit_payload("SESS-ASGI-DISC", items_count=1, persist=True)).encode("utf-8")
        send_disconnect = asyncio.Event()
        recv_stage = {"n": 0}
        sent_messages = []

        async def receive():
            if recv_stage["n"] == 0:
                recv_stage["n"] = 1
                return {"type": "http.request", "body": body, "more_body": False}
            if send_disconnect.is_set():
                return {"type": "http.disconnect"}
            await send_disconnect.wait()
            return {"type": "http.disconnect"}

        async def send(message):
            sent_messages.append(message)

        scope = {
            "type": "http",
            "asgi": {"version": "3.0"},
            "http_version": "1.1",
            "method": "POST",
            "scheme": "http",
            "path": "/api/v1/analyze-audit",
            "raw_path": b"/api/v1/analyze-audit",
            "query_string": b"",
            "headers": [
                (b"host", b"127.0.0.1:8001"),
                (b"content-type", b"application/json"),
                (b"content-length", str(len(body)).encode("ascii")),
                (SERVICE_TOKEN_HEADER.lower().encode("latin-1"), TEST_TOKEN.encode("latin-1")),
            ],
            "client": ("127.0.0.1", 51234),
            "server": ("127.0.0.1", 8001),
        }

        # Run lifespan + ASGI request
        async with app.router.lifespan_context(app):
            admission = app.state.admission_controller
            req_task = asyncio.create_task(app(scope, receive, send))
            started_ok = await asyncio.to_thread(worker_started.wait, 5.0)
            assert started_ok, f"Worker did not start; sent_messages={sent_messages}"
            assert admission.active_count == 1
            assert len(admission._active_contexts) == 1

            # Deliver real http.disconnect via ASGI receive channel
            send_disconnect.set()
            ctx = captured_ctx["ctx"]
            for _ in range(40):
                if ctx.is_cancelled():
                    break
                await asyncio.sleep(0.025)

            assert ctx.state == "CANCELLED"
            assert ctx.reason == "client_disconnected"
            # Permit MUST still be occupied while worker has not yet exited
            assert admission.active_count == 1

            # Release worker so it hits cancellation checkpoint and returns
            worker_release.set()
            await req_task

            for _ in range(40):
                if admission.active_count == 0 and len(admission._active_contexts) == 0:
                    break
                await asyncio.sleep(0.025)
            assert admission.active_count == 0
            assert len(admission._active_contexts) == 0
            start_msg = next(m for m in sent_messages if m["type"] == "http.response.start")
            assert start_msg["status"] == 503

    asyncio.run(_run())


def test_real_sqlite_checkpointer_cleanup_failure_preserves_cancelled_state_and_closes_connection(tmp_path, monkeypatch):
    from langgraph.checkpoint.sqlite import SqliteSaver

    app, repo, db_path, cp_path = _build_app(tmp_path, max_concurrent=1)

    captured = {"conn": None, "calls": [], "ctx": None}
    orig_delete = SqliteSaver.delete_thread

    def _failing_first_delete(self, tid: str) -> None:
        captured["conn"] = self.conn
        captured["calls"].append(tid)
        if len(captured["calls"]) == 1:
            raise sqlite3.OperationalError("simulated lock on first thread")
        return orig_delete(self, tid)

    monkeypatch.setattr(SqliteSaver, "delete_thread", _failing_first_delete)

    orig_orchestrate = LeadOrchestratorAgent.orchestrate_item

    def _cancel_after_first_item(self, *args, **kwargs):
        captured["ctx"] = self.cancellation
        res = orig_orchestrate(self, *args, **kwargs)
        # Cancel after item 1 completes (its checkpoint is written); item 2 will observe cancellation
        self.cancellation.cancel("client_disconnected")
        return res

    monkeypatch.setattr(LeadOrchestratorAgent, "orchestrate_item", _cancel_after_first_item)

    async def _run():
        async with app.router.lifespan_context(app):
            async with httpx.AsyncClient(
                transport=httpx.ASGITransport(app=app, raise_app_exceptions=False),
                base_url="http://127.0.0.1:8001",
            ) as client:
                resp = await client.post(
                    "/api/v1/analyze-audit",
                    json=_sample_audit_payload("SESS-REAL-CP-FAIL", items_count=2, persist=True),
                    headers=AUTH_HEADERS,
                )
                assert resp.status_code == 503

    asyncio.run(_run())

    ctx = captured["ctx"]
    assert ctx is not None
    assert ctx.state == "CANCELLED"
    assert ctx.cleanup_succeeded is False
    assert len(ctx.cleanup_errors) == 1
    assert len(captured["calls"]) >= 1

    # Real SqliteSaver connection MUST be closed after _orchestrator_scope exits
    with pytest.raises(sqlite3.ProgrammingError):
        captured["conn"].execute("SELECT 1")


def test_mid_processing_pdf_and_docx_cancellation_and_tempdir_cleanup(tmp_path, monkeypatch):
    import base64
    from pathlib import Path
    import tempfile

    # 2-page PDF
    pdf_path = tmp_path / "mid_sample.pdf"
    pdf_doc = pymupdf.open()
    p1 = pdf_doc.new_page()
    p1.insert_text((72, 72), "Page one text")
    p2 = pdf_doc.new_page()
    p2.insert_text((72, 72), "Page two text")
    pdf_bytes = pdf_doc.tobytes()
    pdf_doc.close()
    pdf_path.write_bytes(pdf_bytes)

    # 2-paragraph + 1-table DOCX
    docx_path = tmp_path / "mid_sample.docx"
    wdoc = docx.Document()
    wdoc.add_paragraph("Paragraph one text")
    wdoc.add_paragraph("Paragraph two text")
    tbl = wdoc.add_table(rows=1, cols=1)
    tbl.cell(0, 0).text = "Cell text"
    wdoc.save(str(docx_path))
    docx_bytes = docx_path.read_bytes()

    # 1. Mid-PDF cancellation after page 1
    ctx_pdf = CancellationContext(correlation_id="C-MID-PDF", session_id="S-MID-PDF")
    pdf_checks = {"n": 0}
    orig_pdf_check = ctx_pdf.raise_if_cancelled

    def _pdf_cancel_on_page2():
        pdf_checks["n"] += 1
        # call 1: entry before open; call 2: page 1; call 3: page 2
        if pdf_checks["n"] >= 3:
            ctx_pdf.cancel("explicit_cancel")
        orig_pdf_check()

    ctx_pdf.raise_if_cancelled = _pdf_cancel_on_page2
    with pytest.raises(AnalysisCancelledError):
        parse_pdf_file(pdf_path, document_id="D-MID-PDF", cancellation=ctx_pdf)
    assert pdf_checks["n"] == 3
    pdf_path.unlink()  # proves PyMuPDF handle was closed

    # 2. Mid-DOCX cancellation after paragraph 1
    ctx_docx = CancellationContext(correlation_id="C-MID-DOCX", session_id="S-MID-DOCX")
    docx_checks = {"n": 0}
    orig_docx_check = ctx_docx.raise_if_cancelled

    def _docx_cancel_on_para2():
        docx_checks["n"] += 1
        # call 1: entry before open; call 2: para 1; call 3: para 2
        if docx_checks["n"] >= 3:
            ctx_docx.cancel("explicit_cancel")
        orig_docx_check()

    ctx_docx.raise_if_cancelled = _docx_cancel_on_para2
    with pytest.raises(AnalysisCancelledError):
        parse_docx_file(docx_path, document_id="D-MID-DOCX", cancellation=ctx_docx)
    assert docx_checks["n"] == 3
    docx_path.unlink()  # proves DOCX stream/file handle was released

    # 3. TemporaryDirectory cleanup in _build_manifest_and_locators on mid-extraction cancellation
    created_dirs = []
    orig_tempdir = tempfile.TemporaryDirectory

    class _TrackedTempDir(orig_tempdir):
        def __init__(self, *args, **kwargs):
            super().__init__(*args, **kwargs)
            created_dirs.append(Path(self.name))

    monkeypatch.setattr(tempfile, "TemporaryDirectory", _TrackedTempDir)

    ctx_manifest = CancellationContext(correlation_id="C-TMP", session_id="S-TMP")
    manifest_checks = {"n": 0}
    orig_manifest_check = ctx_manifest.raise_if_cancelled

    def _cancel_after_pdf_page1():
        manifest_checks["n"] += 1
        if manifest_checks["n"] >= 4:
            ctx_manifest.cancel("explicit_cancel")
        orig_manifest_check()

    ctx_manifest.raise_if_cancelled = _cancel_after_pdf_page1
    ev_pdf = EvidenceInputPayload(
        document_id="EV-MID-PDF",
        original_filename="mid_sample.pdf",
        sha256_hash=hashlib.sha256(pdf_bytes).hexdigest(),
        content_base64=base64.b64encode(pdf_bytes).decode("ascii"),
    )
    ev_docx = EvidenceInputPayload(
        document_id="EV-MID-DOCX",
        original_filename="mid_sample.docx",
        sha256_hash=hashlib.sha256(docx_bytes).hexdigest(),
        content_base64=base64.b64encode(docx_bytes).decode("ascii"),
    )
    with pytest.raises(AnalysisCancelledError):
        _build_manifest_and_locators("S-TMP", [ev_pdf, ev_docx], cancellation=ctx_manifest)
    assert len(created_dirs) == 1
    assert not created_dirs[0].exists()


def test_independent_concurrent_cancellation_contexts():
    ctx_a = CancellationContext(correlation_id="C-A", session_id="S-A")
    ctx_b = CancellationContext(correlation_id="C-B", session_id="S-B")

    assert ctx_a.cancel("client_disconnected") is True
    assert ctx_a.is_cancelled() is True
    assert ctx_a.state == "CANCELLED"

    assert ctx_b.is_cancelled() is False
    assert ctx_b.state == "ACTIVE"
    assert ctx_b.persistence_outcome == "NOT_ATTEMPTED"
    ctx_b.raise_if_cancelled()
    assert ctx_b.try_begin_commit() is True
    ctx_b.mark_committed(persisted=True)
    assert ctx_b.state == "COMPLETED"
    assert ctx_b.persistence_outcome == "COMMITTED"


def test_persist_session_false_http_returns_200_without_db_or_checkpoint_writes(tmp_path):
    app, repo, db_path, cp_path = _build_app(tmp_path, max_concurrent=1)

    async def _run():
        async with app.router.lifespan_context(app):
            async with httpx.AsyncClient(transport=httpx.ASGITransport(app=app), base_url="http://127.0.0.1:8001") as client:
                resp = await client.post(
                    "/api/v1/analyze-audit",
                    json=_sample_audit_payload("SESS-NONPERSIST", items_count=1, persist=False),
                    headers=AUTH_HEADERS,
                )
                assert resp.status_code == 200
                data = resp.json()
                assert data["session_id"] == "SESS-NONPERSIST"
                assert len(data["findings"]) == 1

    asyncio.run(_run())
    with closing(sqlite3.connect(str(db_path))) as conn:
        for tbl in ("audit_sessions", "audit_findings", "agent_execution_traces"):
            assert conn.execute(f"SELECT COUNT(*) FROM {tbl}").fetchone()[0] == 0
    if cp_path.exists():
        with closing(sqlite3.connect(str(cp_path))) as conn:
            tables = {r[0] for r in conn.execute("SELECT name FROM sqlite_master WHERE type='table'").fetchall()}
            if "checkpoints" in tables:
                assert conn.execute("SELECT COUNT(*) FROM checkpoints").fetchone()[0] == 0


@pytest.mark.parametrize("failing_hook", ["_insert_session", "_insert_manifest", "_insert_finding", "_insert_traces"])
def test_atomic_bundle_rollback_at_multiple_insertion_boundaries(tmp_path, monkeypatch, failing_hook):
    db_path = tmp_path / f"rollback_{failing_hook}.db"
    repo = AuditRepository(manager=DatabaseManager(db_path=str(db_path)))

    doc = DossierDocument(
        document_id="DOC-RB",
        session_id="SESS-RB",
        file_path="api-evidence/a.txt",
        relative_path="a.txt",
        original_filename="a.txt",
        file_type="TXT",
        file_size_bytes=10,
        file_hash_sha256="a" * 64,
    )
    manifest = DossierManifest(
        manifest_id="MAN-RB",
        session_id="SESS-RB",
        total_documents=1,
        manifest_hash_sha256="b" * 64,
        documents=[doc],
    )
    loc = SourceLocator(
        document_id="DOC-RB",
        original_filename="a.txt",
        file_hash_sha256="a" * 64,
        page_number=1,
        verbatim_text="نص الدليل",
        normalized_text="نص الدليل",
    )
    finding = AuditFinding(
        finding_id="FND-RB-1",
        session_id="SESS-RB",
        criterion_id="C1",
        item_code="8.5.1-01",
        criteria_text="نص المعيار",
        clause_reference="8.5.1",
        conclusion_category=AuditConclusionCategory.EVIDENCE_NOT_PROVIDED,
        summary_ar="ملخص",
        review_state=HumanReviewState.PROPOSED_BY_SYSTEM,
        advisory_only=True,
        verification_details=EvidenceVerification(
            verification_id="VER-RB-1",
            criterion_id="C1",
            adequacy_status=EvidenceAdequacyStatus.INSUFFICIENT,
            candidate_similarity_score=0.0,
            verification_notes="اختبار التراجع",
            matched_locators=[loc],
        ),
        absence_provenance=AbsenceProvenanceRecord(
            absence_record_id="ABS-RB-1",
            finding_id="FND-RB-1",
            session_id="SESS-RB",
            criterion_id="C1",
            dossier_manifest_hash="b" * 64,
        ),
    )
    session = AuditSession(
        session_id="SESS-RB",
        entity_id="HEALTH_CENTER",
        checklist_id="ZU-CHK-ADMIN-2026",
        checklist_version="1.0",
        standard_id="ISO21001",
        standard_edition="2025",
        dossier_manifest_id="MAN-RB",
        status="IN_REVIEW",
    )

    monkeypatch.setattr(repo, failing_hook, lambda *a, **kw: (_ for _ in ()).throw(sqlite3.OperationalError(f"boom {failing_hook}")))
    with pytest.raises(sqlite3.OperationalError):
        repo.save_completed_session_bundle(session, manifest, [loc], [finding], [{"trace_id": "T1"}])

    with closing(sqlite3.connect(str(db_path))) as conn:
        for tbl in (
            "audit_sessions",
            "dossier_manifests",
            "dossier_documents",
            "extracted_locators",
            "audit_findings",
            "absence_provenance_records",
            "finding_evidence_links",
            "agent_execution_traces",
        ):
            assert conn.execute(f"SELECT COUNT(*) FROM {tbl}").fetchone()[0] == 0


def test_cancellation_racing_with_try_begin_commit_through_http_worker(tmp_path, monkeypatch):
    app, repo, db_path, cp_path = _build_app(tmp_path, max_concurrent=1)

    orig_try_begin_commit = CancellationContext.try_begin_commit
    commit_barrier_reached = threading.Event()
    commit_barrier_release = threading.Event()
    race_result = {}

    def _raced_try_begin_commit(self):
        commit_barrier_reached.set()
        commit_barrier_release.wait(timeout=5.0)
        res = orig_try_begin_commit(self)
        race_result["try_begin_commit"] = res
        return res

    monkeypatch.setattr(CancellationContext, "try_begin_commit", _raced_try_begin_commit)

    bundle_called = {"called": False}
    orig_save = repo.save_completed_session_bundle

    def _spy_save(*args, **kwargs):
        bundle_called["called"] = True
        return orig_save(*args, **kwargs)

    monkeypatch.setattr(repo, "save_completed_session_bundle", _spy_save)

    async def _run():
        async with app.router.lifespan_context(app):
            async with httpx.AsyncClient(transport=httpx.ASGITransport(app=app, raise_app_exceptions=False), base_url="http://127.0.0.1:8001") as client:
                req_task = asyncio.create_task(
                    client.post(
                        "/api/v1/analyze-audit",
                        json=_sample_audit_payload("SESS-COMMIT-RACE", items_count=1, persist=True),
                        headers=AUTH_HEADERS,
                    )
                )
                await asyncio.to_thread(commit_barrier_reached.wait, 5.0)
                admission = app.state.admission_controller
                ctx = next(iter(admission._active_contexts.values()))
                assert ctx.cancel("client_disconnected") is True
                commit_barrier_release.set()

                resp = await req_task
                assert resp.status_code == 503
                assert race_result["try_begin_commit"] is False
                assert bundle_called["called"] is False
                assert ctx.state == "CANCELLED"
                assert ctx.persistence_outcome == "ABORTED_BY_CANCELLATION"

    asyncio.run(_run())
    with closing(sqlite3.connect(str(db_path))) as conn:
        assert conn.execute("SELECT COUNT(*) FROM audit_sessions").fetchone()[0] == 0
    with closing(sqlite3.connect(str(cp_path))) as conn:
        assert conn.execute("SELECT COUNT(*) FROM checkpoints").fetchone()[0] == 0


def test_concurrent_threads_cancellation_context_isolation():
    ctx_a = CancellationContext(correlation_id="C-CONC-A", session_id="S-CONC-A")
    ctx_b = CancellationContext(correlation_id="C-CONC-B", session_id="S-CONC-B")

    entered_barrier = threading.Barrier(2, timeout=5.0)
    a_cancelled_event = threading.Event()
    errors = []

    def _worker_a():
        try:
            entered_barrier.wait()
            assert ctx_a.cancel("client_disconnected") is True
            a_cancelled_event.set()
            with pytest.raises(AnalysisCancelledError):
                ctx_a.raise_if_cancelled()
            assert ctx_a.try_begin_commit() is False
        except BaseException as exc:
            errors.append(("A", exc))

    def _worker_b():
        try:
            entered_barrier.wait()
            assert a_cancelled_event.wait(timeout=5.0)
            for _ in range(50):
                assert ctx_b.is_cancelled() is False
                assert ctx_b.state == "ACTIVE"
                assert ctx_b.persistence_outcome == "NOT_ATTEMPTED"
                ctx_b.raise_if_cancelled()
            assert ctx_b.try_begin_commit() is True
            ctx_b.mark_committed(persisted=True)
        except BaseException as exc:
            errors.append(("B", exc))

    t_a = threading.Thread(target=_worker_a)
    t_b = threading.Thread(target=_worker_b)
    t_a.start()
    t_b.start()
    t_a.join(timeout=5.0)
    t_b.join(timeout=5.0)

    assert not t_a.is_alive() and not t_b.is_alive()
    assert errors == []
    assert ctx_a.state == "CANCELLED"
    assert ctx_a.persistence_outcome == "ABORTED_BY_CANCELLATION"
    assert ctx_b.state == "COMPLETED"
    assert ctx_b.persistence_outcome == "COMMITTED"


def test_docx_stream_and_zip_resources_released_on_success_cancellation_and_exception(tmp_path, monkeypatch):
    import builtins
    from docx.opc import phys_pkg
    from src.core.exceptions import IngestionError
    import src.ingestion.docx_parser as docx_parser_mod

    docx_path = tmp_path / "lifecycle.docx"
    wdoc = docx.Document()
    wdoc.add_paragraph("Paragraph 1")
    wdoc.add_paragraph("Paragraph 2")
    wdoc.save(str(docx_path))

    opened_streams = []
    orig_open = builtins.open

    def _spy_open(file, mode="r", *args, **kwargs):
        f = orig_open(file, mode, *args, **kwargs)
        if str(file) == str(docx_path) and "b" in mode:
            opened_streams.append(f)
        return f

    zip_closes = {"count": 0}
    orig_zip_close = phys_pkg._ZipPkgReader.close

    def _spy_zip_close(self):
        zip_closes["count"] += 1
        return orig_zip_close(self)

    monkeypatch.setattr(builtins, "open", _spy_open)
    monkeypatch.setattr(phys_pkg._ZipPkgReader, "close", _spy_zip_close)

    # 1. Normal completion
    locs, _, p_count, _ = parse_docx_file(docx_path, document_id="D-OK")
    assert p_count == 2 and len(locs) == 2
    assert len(opened_streams) >= 1 and all(s.closed for s in opened_streams)
    assert zip_closes["count"] == 1

    # 2. Mid-processing cancellation after paragraph 1
    ctx = CancellationContext(correlation_id="C-DOCX-LIFE", session_id="S-DOCX-LIFE")
    orig_norm = docx_parser_mod.normalize_arabic_for_search

    def _cancel_after_p1(text: str) -> str:
        res = orig_norm(text)
        ctx.cancel("explicit_cancel")
        return res

    with monkeypatch.context() as mp:
        mp.setattr(docx_parser_mod, "normalize_arabic_for_search", _cancel_after_p1)
        prev_streams = len(opened_streams)
        with pytest.raises(AnalysisCancelledError):
            parse_docx_file(docx_path, document_id="D-CAN", cancellation=ctx)
    assert len(opened_streams) > prev_streams and all(s.closed for s in opened_streams)
    assert zip_closes["count"] == 2

    # 3. Unexpected exception during extraction
    monkeypatch.setattr(
        docx_parser_mod,
        "normalize_arabic_for_search",
        lambda _t: (_ for _ in ()).throw(RuntimeError("unexpected norm error")),
    )
    prev_streams = len(opened_streams)
    with pytest.raises(RuntimeError, match="unexpected norm error"):
        parse_docx_file(docx_path, document_id="D-ERR")
    assert len(opened_streams) > prev_streams and all(s.closed for s in opened_streams)
    assert zip_closes["count"] == 3

    # 4. Corrupt DOCX file raises IngestionError and still closes stream
    bad_path = tmp_path / "corrupt.docx"
    bad_path.write_bytes(b"not-a-zip-docx")

    def _spy_open_bad(file, mode="r", *args, **kwargs):
        f = orig_open(file, mode, *args, **kwargs)
        if str(file) == str(bad_path) and "b" in mode:
            opened_streams.append(f)
        return f

    monkeypatch.setattr(builtins, "open", _spy_open_bad)
    prev_streams = len(opened_streams)
    with pytest.raises(IngestionError):
        parse_docx_file(bad_path, document_id="D-BAD")
    assert len(opened_streams) > prev_streams and all(s.closed for s in opened_streams)

