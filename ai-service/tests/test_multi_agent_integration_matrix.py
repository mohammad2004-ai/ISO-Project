"""Level 2 (Multi-Agent Internal Integration) & Level 3 (Controlled Local Qwen3:4b-instruct Runtime) Tests."""

import hashlib
import httpx
from fastapi.testclient import TestClient
import pytest

from config.settings import settings
from src.agents.audit_graph import AuditGraphBuilder
from src.agents.inference.local_engine import EngineUnavailableError, LocalInferenceEngine
from src.agents.orchestrator import LeadOrchestratorAgent
from src.agents.protocols import (
    AgentRole,
    AgentStatus,
    ComplianceProposal,
    CriticVerdict,
    VerbatimCitation,
)
from src.api.server import create_app
from src.core.models import (
    ApplicableCriterion,
    ChecklistDefinition,
    DossierDocument,
    DossierManifest,
    EntityProfile,
    SourceLocator,
)
from src.core.normalization import normalize_arabic_for_search
from src.core.state_types import (
    AuditConclusionCategory,
    DocumentRole,
    EntityType,
    EvidenceAdequacyStatus,
    HumanReviewState,
    IntakeExtractionStatus,
)
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository


def _synthetic_hc_dossier(session_id: str) -> tuple[DossierManifest, list[SourceLocator]]:
    docs_specs = [
        (
            "HC-DOC-INF",
            "hc_infection_control_2026.pdf",
            DocumentRole.AUDIT_EVIDENCE,
            IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
            "بروتوكول مكافحة العدوى والتعقيم اليومي المعتمد والموقع من مدير المركز الصحي لعام 2026، مرفق سجل متابعة النفايات الطبية.",
        ),
        (
            "HC-DOC-DRAFT",
            "hc_complaint_draft.docx",
            DocumentRole.AUDIT_EVIDENCE,
            IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
            "مسودة أولية غير معتمدة لمقترح تطوير آلية شكاوى المراجعين في المركز الصحي قيد الإعداد.",
        ),
        (
            "HC-DOC-POS",
            "hc_training_approved.pdf",
            DocumentRole.AUDIT_EVIDENCE,
            IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
            "سجل تدريب الكادر التمريضي المعتمد 2026 على خطط الطوارئ والإسعافات الأولية.",
        ),
        (
            "HC-DOC-NEG",
            "hc_training_gap.docx",
            DocumentRole.AUDIT_EVIDENCE,
            IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
            "لم يتم تنفيذ برنامج تدريب الكادر التمريضي على خطط الطوارئ للعام الحالي لوجود نقص في السجلات.",
        ),
        (
            "HC-DOC-HIST",
            "hc_prior_audit_2024.pdf",
            DocumentRole.AUDIT_REPORT,
            IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
            "تقرير التدقيق الداخلي السابق 2024: أوصى باستكمال حفظ ملفات المرضى وتحديث أجهزة القياس.",
        ),
        (
            "HC-DOC-SCAN",
            "hc_calibration_scan.pdf",
            DocumentRole.AUDIT_EVIDENCE,
            IntakeExtractionStatus.OCR_REQUIRED,
            "",
        ),
    ]

    docs: list[DossierDocument] = []
    locs: list[SourceLocator] = []
    for idx, (doc_id, fname, role, intake, text) in enumerate(docs_specs, start=1):
        sha = f"f{idx}".ljust(64, "0")
        docs.append(
            DossierDocument(
                document_id=doc_id,
                original_filename=fname,
                file_path=f"synthetic/{fname}",
                file_hash_sha256=sha,
                file_size_bytes=max(128, len(text.encode("utf-8"))),
                document_role=role,
                intake_status=intake,
                page_count=1,
                paragraph_count=1 if text else 0,
            )
        )
        if text:
            locs.append(
                SourceLocator(
                    document_id=doc_id,
                    original_filename=fname,
                    file_hash_sha256=sha,
                    page_number=1,
                    paragraph_index=idx,
                    verbatim_text=text,
                    normalized_text=normalize_arabic_for_search(text),
                )
            )

    manifest = DossierManifest(
        manifest_id=f"MAN-{session_id}",
        session_id=session_id,
        manifest_hash_sha256="d" * 64,
        total_documents=len(docs),
        documents=docs,
    )
    return manifest, locs


# ---------------------------------------------------------------------------
# Level 2: End-to-End Internal Multi-Agent Workflow + State + Citation Preservation
# ---------------------------------------------------------------------------
def test_level2_health_center_multi_agent_workflow_order_and_provenance(tmp_path):
    db = DatabaseManager(db_path=tmp_path / "l2_workflow.db")
    repo = AuditRepository(manager=db)
    offline_engine = LocalInferenceEngine(host="http://127.0.0.1:19991", model_name="qwen3:4b-instruct")
    orch = LeadOrchestratorAgent(repository=repo, inference_engine=offline_engine, persist_traces=True)

    session_id = "SESS-L2-HC"
    entity = EntityProfile(
        entity_id="HEALTH_CENTER",
        name_ar="المركز الصحي",
        name_en="University Health Center",
        entity_type=EntityType.HEALTH_FACILITY,
    )
    checklist = ChecklistDefinition(
        checklist_id="ZU-CHK-HC-L2",
        title_ar="قائمة فحص المركز الصحي",
        version="2026.1",
        applicable_entity_types=[EntityType.HEALTH_FACILITY],
        items=[
            {
                "sequence_order": 1,
                "item_code": "HC-INF-01",
                "criteria_text_verbatim": "بروتوكول مكافحة العدوى والتعقيم اليومي ومتابعة النفايات الطبية",
                "clause_reference": "ISO21001:8.5.1",
            },
            {
                "sequence_order": 2,
                "item_code": "HC-COMP-02",
                "criteria_text_verbatim": "آلية شكاوى المراجعين المعتمدة في المركز الصحي",
                "clause_reference": "ISO21001:8.2.1",
            },
            {
                "sequence_order": 3,
                "item_code": "HC-TRN-03",
                "criteria_text_verbatim": "تدريب الكادر التمريضي على خطط الطوارئ",
                "clause_reference": "ISO21001:7.2",
            },
            {
                "sequence_order": 4,
                "item_code": "HC-CAL-04",
                "criteria_text_verbatim": "آلية إدارة معايرة أجهزة الفحص والقياس**",
                "clause_reference": "ISO21001:7.1.5",
                "is_conditional_flag": True,
            },
            {
                "sequence_order": 5,
                "item_code": "HC-FIN-05",
                "criteria_text_verbatim": "تقييم فعالية نظام الشكاوى وميزانية الصيانة الخارجية للأنظمة",
                "clause_reference": "ISO21001:9.1",
            },
        ],
    )
    manifest, locators = _synthetic_hc_dossier(session_id)

    from src.core.models import AuditSession

    repo.save_audit_session(
        AuditSession(
            session_id=session_id,
            entity_id=entity.entity_id,
            checklist_id=checklist.checklist_id,
            checklist_version=checklist.version,
            standard_id="ISO21001",
            standard_edition="2025",
            dossier_manifest_id=manifest.manifest_id,
            status="IN_REVIEW",
        )
    )
    repo.save_dossier_manifest(manifest, locators)

    findings, traces = orch.execute_audit(session_id, entity, checklist, manifest, locators)
    assert len(findings) == 5

    by_code = {f.item_code: f for f in findings}

    # 1. Operational approved infection protocol (offline deterministic mode) -> REQUIRES_HUMAN_REVIEW + SHA-256 locator preserved
    f_inf = by_code["HC-INF-01"]
    assert f_inf.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert f_inf.advisory_only is True
    assert f_inf.review_state == HumanReviewState.PROPOSED_BY_SYSTEM
    assert f_inf.verification_details is not None
    assert any(l.document_id == "HC-DOC-INF" for l in f_inf.verification_details.matched_locators)

    # 2. Unapproved draft complaint SOP -> NEVER CONFORMING
    f_comp = by_code["HC-COMP-02"]
    assert f_comp.conclusion_category != AuditConclusionCategory.CONFORMING
    assert f_comp.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW

    # 3. Conflicting evidence (approved vs missing training log) -> REQUIRES_HUMAN_REVIEW + conflict surfaced
    f_trn = by_code["HC-TRN-03"]
    assert f_trn.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert f_trn.verification_details is not None
    assert "تضارب" in f_trn.verification_details.verification_notes

    # 4. Conditional (**) item -> bypassed Evidence/Compliance cleanly -> REQUIRES_HUMAN_REVIEW
    f_cal = by_code["HC-CAL-04"]
    assert f_cal.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW

    # 5. Missing evidence with scanned PDF -> EVIDENCE_NOT_PROVIDED + OCR uncertainty
    f_fin = by_code["HC-FIN-05"]
    assert f_fin.conclusion_category == AuditConclusionCategory.EVIDENCE_NOT_PROVIDED
    assert "OCR" in f_fin.summary_ar.upper()
    assert f_fin.epistemic_breakdown is not None
    assert any("OCR" in u for u in f_fin.epistemic_breakdown.uncertainties)

    # Verify ordered per-item workflow execution trace for item 1
    inf_roles = [t.agent_role for t in traces if t.criterion_id == f_inf.criterion_id]
    assert inf_roles == [
        AgentRole.APPLICABILITY_GOVERNANCE,
        AgentRole.EVIDENCE_ANALYSIS,
        AgentRole.COMPLIANCE_GAP,
        AgentRole.VERIFICATION_CRITIC,
        AgentRole.FINALIZATION_PERSISTENCE,
    ]


def test_level2_critic_ocr_confusion_triggers_retry_and_remediation(tmp_path, monkeypatch):
    """Forces first ComplianceAgent pass to omit OCR warning on EVIDENCE_NOT_PROVIDED, verifying Critic catches and Compliance remediates."""
    repo = AuditRepository(manager=DatabaseManager(db_path=tmp_path / "l2_ocr_retry.db"))
    builder = AuditGraphBuilder(
        repository=repo,
        inference_engine=LocalInferenceEngine(host="http://127.0.0.1:19991", model_name="qwen3:4b-instruct"),
        max_retries=2,
    )
    crit = ApplicableCriterion(
        criterion_id="CRIT-OCR-RETRY",
        template_id="ZU-CHK-HC-2026",
        sequence_order=1,
        item_code="HC-OCR-1",
        criteria_text_verbatim="توثيق صيانة جهاز التعقيم المعتمد",
        criteria_text_normalized=normalize_arabic_for_search("توثيق صيانة جهاز التعقيم المعتمد"),
        clause_reference="7.1.3",
    )
    manifest, _ = _synthetic_hc_dossier("SESS-OCR-RETRY")

    real_formulate = builder.compliance_agent.formulate_proposal
    calls = {"n": 0}

    def bad_first_pass(*args, **kwargs):
        calls["n"] += 1
        if calls["n"] == 1:
            return (
                ComplianceProposal(
                    criterion_id=crit.criterion_id,
                    conclusion_category=AuditConclusionCategory.EVIDENCE_NOT_PROVIDED,
                    adequacy_status=EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER,
                    summary_ar="لم يتم تقديم الدليل.",  # Deliberately omits OCR caveat!
                    detailed_rationale_ar="عدم وجود شواهد.",
                    citations=[],
                ),
                [],
            )
        return real_formulate(*args, **kwargs)

    monkeypatch.setattr(builder.compliance_agent, "formulate_proposal", bad_first_pass)
    graph = builder.compile()
    result = graph.invoke(
        {
            "session_id": "SESS-OCR-RETRY",
            "criterion": crit,
            "dossier_manifest": manifest,
            "all_locators": [],
            "critic_feedback_history": [],
            "agent_errors": [],
            "retry_count": 0,
            "max_retries": 2,
            "traces": [],
        },
        config={"configurable": {"thread_id": "TH-OCR-RETRY"}},
    )

    assert calls["n"] == 2
    critic_traces = [t for t in result["traces"] if t.agent_role == AgentRole.VERIFICATION_CRITIC]
    assert [t.critic_verdict for t in critic_traces] == [
        CriticVerdict.REJECTED_OCR_PENDING_CONFUSION,
        CriticVerdict.APPROVED,
    ]
    assert "OCR" in result["finding"].summary_ar.upper()


def test_level2_fastapi_distinguishes_agent_error_from_domain_finding(tmp_path, monkeypatch):
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19991")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19991")

    repo = AuditRepository(manager=DatabaseManager(db_path=str(tmp_path / "l2_api_err.db")))
    app = create_app(
        repository=repo,
        checkpoint_db_path=str(tmp_path / "l2_cp.db"),
        service_token="test-zu-ai-service-token",
    )
    client = TestClient(app, headers={"X-ZU-AI-Service-Token": "test-zu-ai-service-token"})

    # Normal degraded execution returns DEGRADED_NO_LLM (0 agent_errors)
    ok_text = "بروتوكول مكافحة العدوى المعتمد والموقع لعام 2026"
    payload_ok = {
        "session_id": "SESS-L2-API-OK",
        "entity_code": "HEALTH_CENTER",
        "items": [
            {
                "criterion_id": "HC-1",
                "item_code": "HC-1",
                "criteria_text": "بروتوكول مكافحة العدوى المعتمد",
                "clause_reference": "8.5.1",
            }
        ],
        "evidences": [
            {
                "document_id": "D1",
                "original_filename": "infection.pdf",
                "sha256_hash": hashlib.sha256(ok_text.encode("utf-8")).hexdigest(),
                "text": ok_text,
            }
        ],
        "persist_session": False,
    }
    resp_ok = client.post("/api/v1/analyze-audit", json=payload_ok)
    assert resp_ok.status_code == 200
    body_ok = resp_ok.json()
    assert body_ok["execution_status"] == "DEGRADED_NO_LLM"
    assert body_ok["agent_errors_count"] == 0

    # Faulted orchestrator node surfaces AGENT_ERROR distinctly
    monkeypatch.setattr(
        "src.agents.orchestrator.LeadOrchestratorAgent.orchestrate_item",
        lambda *args, **kwargs: (_ for _ in ()).throw(RuntimeError("injected agent fault")),
    )
    resp_err = client.post("/api/v1/analyze-audit", json=payload_ok)
    assert resp_err.status_code == 200
    body_err = resp_err.json()
    assert body_err["execution_status"] == "AGENT_ERROR"
    assert body_err["agent_errors_count"] >= 1


# ---------------------------------------------------------------------------
# Level 3: Controlled Live Local Qwen3:4B-Instruct Runtime Tests
# ---------------------------------------------------------------------------
def _live_qwen3_engine_or_skip() -> LocalInferenceEngine:
    engine = LocalInferenceEngine(host="http://127.0.0.1:11434", model_name="qwen3:4b-instruct", timeout_seconds=90)
    health = engine.check_health(force_refresh=True)
    if not health.is_connected or not health.is_model_ready:
        pytest.skip(
            f"Level 3 Live Qwen3:4B test skipped cleanly because Ollama/model is offline: {health.error_message}"
        )
    return engine


def test_level3_qwen3_4b_live_synthetic_health_center_multi_agent_e2e(tmp_path, monkeypatch):
    monkeypatch.setenv("ZU_LLM_TIMEOUT", "120")
    monkeypatch.setattr(settings, "LOCAL_LLM_TIMEOUT", 120)
    monkeypatch.setenv("ZU_ANALYSIS_TIMEOUT_SECONDS", "240")
    monkeypatch.setattr(settings, "ANALYSIS_REQUEST_TIMEOUT_SECONDS", 240.0)
    engine = _live_qwen3_engine_or_skip()

    repo = AuditRepository(manager=DatabaseManager(db_path=str(tmp_path / "l3_live.db")))
    app = create_app(
        repository=repo,
        checkpoint_db_path=str(tmp_path / "l3_cp.db"),
        service_token="test-zu-ai-service-token",
    )
    client = TestClient(app, headers={"X-ZU-AI-Service-Token": "test-zu-ai-service-token"})

    payload = {
        "session_id": "SESS-L3-QWEN3-HC",
        "audit_id": "00000000-0000-0000-0000-000000000301",
        "entity_code": "HEALTH_CENTER",
        "standard_code": "ISO21001:2025",
        "model_override": "qwen3:4b-instruct",
        "persist_session": False,
        "items": [
            {
                "criterion_id": "HC-L3-1",
                "item_code": "8.5.1-01",
                "criteria_text": "بروتوكول مكافحة العدوى والسلامة المهنية المعتمد في المركز الصحي",
                "clause_reference": "ISO21001:8.5.1",
            },
            {
                "criterion_id": "HC-L3-2",
                "item_code": "8.2.1-02",
                "criteria_text": "سجل متابعة ومعالجة شكاوى المراجعين المعتمد في المركز الصحي",
                "clause_reference": "ISO21001:8.2.1",
            },
        ],
        "evidences": [
            {
                "document_id": "HC-L3-DOC1",
                "original_filename": "hc_infection_sop_2026.pdf",
                "sha256_hash": hashlib.sha256(
                    "بروتوكول مكافحة العدوى والسلامة المهنية المعتمد والموقع من مدير المركز الصحي لعام 2026، متضمناً جدول التعقيم اليومي.".encode("utf-8")
                ).hexdigest(),
                "page_number": 1,
                "paragraph_index": 1,
                "text": "بروتوكول مكافحة العدوى والسلامة المهنية المعتمد والموقع من مدير المركز الصحي لعام 2026، متضمناً جدول التعقيم اليومي.",
            },
            {
                "document_id": "HC-L3-DOC2",
                "original_filename": "hc_complaints_draft.docx",
                "sha256_hash": hashlib.sha256(
                    "مسودة غير معتمدة لتنظيم شكاوى المراجعين في المركز الصحي قيد الإعداد ولم يتم توقيعها أو العمل بها.".encode("utf-8")
                ).hexdigest(),
                "page_number": 1,
                "paragraph_index": 2,
                "text": "مسودة غير معتمدة لتنظيم شكاوى المراجعين في المركز الصحي قيد الإعداد ولم يتم توقيعها أو العمل بها.",
            },
        ],
    }

    resp = client.post("/api/v1/analyze-audit", json=payload)
    assert resp.status_code == 200
    body = resp.json()
    assert body["advisory_only"] is True
    assert body["used_llm_inference"] is True
    assert body["execution_status"] == "COMPLETED_WITH_LLM"
    assert "qwen3:4b-instruct" in body["used_model_names"]
    assert body["findings_count"] == 2
    assert body["agent_errors_count"] == 0

    by_code = {f["item_code"]: f for f in body["findings"]}
    # Draft complaints evidence MUST NOT be classified as CONFORMING even under real LLM inference
    assert by_code["8.2.1-02"]["conclusion_category"] != "CONFORMING"
    assert by_code["8.2.1-02"]["review_state"] == "PROPOSED_BY_SYSTEM"
    assert by_code["8.2.1-02"]["advisory_only"] is True
    assert by_code["8.5.1-01"]["review_state"] == "PROPOSED_BY_SYSTEM"
    assert by_code["8.5.1-01"]["advisory_only"] is True
    assert by_code["8.5.1-01"]["critic_verdict"] == "APPROVED"

    # Also test timeout & failure handling on LocalInferenceEngine directly without mutating global server
    def _raise_timeout(*args, **kwargs):
        raise httpx.ReadTimeout("simulated timeout")

    timeout_engine = LocalInferenceEngine(host="http://127.0.0.1:11434", model_name="qwen3:4b-instruct", timeout_seconds=1)
    timeout_engine._cached_health = engine.check_health()
    timeout_engine._last_health_check_time = 9e12
    original_post = httpx.Client.post
    try:
        httpx.Client.post = _raise_timeout  # type: ignore[assignment]
        with pytest.raises(EngineUnavailableError, match="timed out"):
            timeout_engine.generate("test timeout")
    finally:
        httpx.Client.post = original_post  # type: ignore[assignment]

