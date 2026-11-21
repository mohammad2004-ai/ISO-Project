"""Comprehensive Multi-Agent Runtime, Boundary, and Failure-Safety Verification Suite.

Covers Phase B (isolated agent governance, error trapping, DOCX cell coordinates)
and Phase C (full LangGraph StateGraph routing, retry bounds, failure injection,
sibling isolation, Arabic search normalization, and FastAPI /ready connection hygiene).
"""

from pathlib import Path
from unittest.mock import MagicMock
from fastapi.testclient import TestClient
import pytest

from config.settings import Settings
from src.agents.applicability_agent import ApplicabilityGovernanceAgent
from src.agents.audit_graph import AuditGraphBuilder
from src.agents.compliance_agent import ComplianceGapAnalysisAgent
from src.agents.critic_agent import VerificationCriticAgent
from src.agents.evidence_agent import EvidenceAnalysisCitationAgent
from src.agents.inference.local_engine import (
    EngineHealth,
    EngineResponse,
    EngineUnavailableError,
    LocalInferenceEngine,
)
from src.agents.orchestrator import LeadOrchestratorAgent
from src.agents.protocols import (
    AgentRole,
    AgentStatus,
    ComplianceProposal,
    CriticFeedback,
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
    ApplicabilityStatus,
    AuditConclusionCategory,
    DocumentRole,
    EntityType,
    EvidenceAdequacyStatus,
    GovernanceStatus,
    HumanReviewState,
    IntakeExtractionStatus,
)
from src.engine.candidate_retriever import CandidateRetriever
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository


def _make_criterion(
    criterion_id: str = "CRIT-VERIFY-01",
    item_code: str = "HC-01",
    text: str = "توثيق خطة التحسين ومعالجة ملاحظات التدقيق الداخلي",
    clause: str = "10.2",
    status: ApplicabilityStatus = ApplicabilityStatus.APPLICABLE,
    justification: str | None = None,
    is_cond: bool = False,
    rule_id: str | None = None,
) -> ApplicableCriterion:
    return ApplicableCriterion(
        criterion_id=criterion_id,
        template_id="TPL-VERIFY",
        sequence_order=1,
        item_code=item_code,
        criteria_text_verbatim=text,
        criteria_text_normalized=normalize_arabic_for_search(text),
        clause_reference=clause,
        applicability_status=status,
        applicability_justification=justification,
        is_conditional_flag=is_cond,
        applicability_rule_id=rule_id,
    )


def _make_manifest(
    session_id: str,
    docs: list[tuple[str, str, DocumentRole, IntakeExtractionStatus]],
) -> DossierManifest:
    return DossierManifest(
        manifest_id=f"MAN-{session_id}",
        session_id=session_id,
        manifest_hash_sha256="a" * 64,
        total_documents=len(docs),
        documents=[
            DossierDocument(
                document_id=doc_id,
                original_filename=fname,
                file_path=f"test/{fname}",
                file_hash_sha256=(doc_id.lower() * 8)[:64].ljust(64, "b"),
                file_size_bytes=2048,
                document_role=role,
                intake_status=intake,
            )
            for doc_id, fname, role, intake in docs
        ],
    )


def _offline_engine() -> MagicMock:
    engine = MagicMock(spec=LocalInferenceEngine)
    engine.model_name = "mock-offline-engine"
    engine.generate.side_effect = EngineUnavailableError("Ollama offline in test")
    engine.check_health.return_value = EngineHealth(
        is_connected=False,
        host="http://127.0.0.1:11434",
        available_models=[],
        active_model="mock-offline-engine",
        is_model_ready=False,
        error_message="offline",
    )
    return engine


# ---------------------------------------------------------------------------
# Phase B: Isolated Agent & Retrieval Governance Tests
# ---------------------------------------------------------------------------
def test_applicability_agent_governance_paths_and_error_handling():
    rules = [
        {
            "rule_id": "RULE-APP-OK",
            "governance_status": GovernanceStatus.OFFICIALLY_APPROVED.value,
            "criteria_affected": ["خدمة مختبرية متخصصة"],
        }
    ]
    agent = ApplicabilityGovernanceAgent(applicability_rules=rules)

    # 1. Conditional (**) without approved rule stays UNRESOLVED_APPLICABILITY
    unresolved = _make_criterion(criterion_id="C-COND", text="توفر خدمة أشعة تخصصية**", is_cond=True)
    assessed_unres = agent.assess_item(unresolved)
    assert assessed_unres.applicability_status == ApplicabilityStatus.UNRESOLVED_APPLICABILITY

    # 2. Conditional (**) with approved rule and explicit APPLICABLE stays APPLICABLE
    approved = _make_criterion(
        criterion_id="C-APP",
        text="توفر خدمة مختبرية متخصصة**",
        is_cond=True,
        rule_id="RULE-APP-OK",
        status=ApplicabilityStatus.APPLICABLE,
    )
    assessed_app = agent.assess_item(approved)
    assert assessed_app.applicability_status == ApplicabilityStatus.APPLICABLE

    # 3. Documented exemption without justification falls back to UNRESOLVED_APPLICABILITY
    bad_exempt = _make_criterion(
        criterion_id="C-EX-EMPTY",
        status=ApplicabilityStatus.EXEMPT_DOCUMENTED,
        justification="   ",
    )
    assert agent.assess_item(bad_exempt).applicability_status == ApplicabilityStatus.UNRESOLVED_APPLICABILITY

    # 4. Empty criteria_text_verbatim returns trace with ERROR
    empty_crit = _make_criterion(criterion_id="C-EMPTY")
    empty_crit.criteria_text_verbatim = "  "
    res, traces = agent.evaluate_item_with_trace("SESS-B1", empty_crit)
    assert res is None
    assert len(traces) == 1
    assert traces[0].status == AgentStatus.ERROR


def test_candidate_retriever_preserves_distinct_docx_table_cells_in_same_row():
    retriever = CandidateRetriever(min_similarity_threshold=0.5, max_candidates_per_criterion=5)
    c0 = SourceLocator(
        document_id="DOC-TBL",
        original_filename="plan.docx",
        file_hash_sha256="c" * 64,
        page_number=1,
        table_index=0,
        row_index=2,
        cell_index=0,
        paragraph_index=None,
        verbatim_text="معالجة ملاحظة التدقيق الداخلي في العيادة العامة",
        normalized_text=normalize_arabic_for_search("معالجة ملاحظة التدقيق الداخلي في العيادة العامة"),
    )
    c1 = SourceLocator(
        document_id="DOC-TBL",
        original_filename="plan.docx",
        file_hash_sha256="c" * 64,
        page_number=1,
        table_index=0,
        row_index=2,
        cell_index=1,
        paragraph_index=None,
        verbatim_text="تنفيذ الإجراء التصحيحي وملاحظة التدقيق الداخلي في المركز الصحي",
        normalized_text=normalize_arabic_for_search("تنفيذ الإجراء التصحيحي وملاحظة التدقيق الداخلي في المركز الصحي"),
    )
    top, max_sim, _ = retriever.retrieve_candidates(
        _make_criterion(text="ملاحظة التدقيق الداخلي المركز الصحي"),
        [c0, c1],
    )
    assert max_sim >= 0.5
    assert len(top) == 2
    assert {loc.cell_index for loc in top} == {0, 1}


def test_critic_agent_validates_docx_table_cells_and_rejects_hallucinations():
    critic = VerificationCriticAgent()
    crit = _make_criterion()
    doc_hash = "d" * 64

    # Multiple rows & cells sharing document_id, page_number=1, paragraph_index=None, table_index=0
    loc_row0_col0 = SourceLocator(
        document_id="DOC-HC",
        original_filename="improvement_plan.docx",
        file_hash_sha256=doc_hash,
        page_number=1,
        table_index=0,
        row_index=0,
        cell_index=0,
        paragraph_index=None,
        verbatim_text="تحديث سجل الإجراءات التصحيحية المعتمد للمركز الصحي 2026",
        normalized_text=normalize_arabic_for_search("تحديث سجل الإجراءات التصحيحية المعتمد للمركز الصحي 2026"),
    )
    loc_row3_col2 = SourceLocator(
        document_id="DOC-HC",
        original_filename="improvement_plan.docx",
        file_hash_sha256=doc_hash,
        page_number=1,
        table_index=0,
        row_index=3,
        cell_index=2,
        paragraph_index=None,
        verbatim_text="خلية ختامية في نهاية الجدول",
        normalized_text=normalize_arabic_for_search("خلية ختامية في نهاية الجدول"),
    )
    all_locs = [loc_row0_col0, loc_row3_col2]

    # 1. Valid DOCX table citation from earlier row (row 0, col 0) MUST be APPROVED
    valid_proposal = ComplianceProposal(
        criterion_id=crit.criterion_id,
        conclusion_category=AuditConclusionCategory.CONFORMING,
        adequacy_status=EvidenceAdequacyStatus.SUFFICIENT,
        summary_ar="يتوفر إجراء تصحيحي معتمد.",
        detailed_rationale_ar="مستند إلى الجدول المرفق.",
        citations=[
            VerbatimCitation(
                document_id="DOC-HC",
                original_filename="improvement_plan.docx",
                file_hash_sha256=doc_hash,
                page_number=1,
                table_index=0,
                row_index=0,
                cell_index=0,
                paragraph_index=None,
                verbatim_quote="تحديث سجل الإجراءات التصحيحية المعتمد للمركز الصحي 2026",
                exact_match_verified=True,
                document_role=DocumentRole.AUDIT_EVIDENCE,
            )
        ],
        model_name="mock-llm",
    )
    fb, traces = critic.evaluate_proposal("SESS-C1", crit, valid_proposal, all_locs)
    assert fb.is_approved is True
    assert fb.verdict == CriticVerdict.APPROVED
    assert traces[0].critic_verdict == CriticVerdict.APPROVED

    # 2. Tampered quote fails strict substring verification
    hallucinated_proposal = valid_proposal.model_copy(
        update={
            "citations": [
                valid_proposal.citations[0].model_copy(
                    update={"verbatim_quote": "نص غير موجود نهائياً في المستند"}
                )
            ]
        }
    )
    fb_hall, _ = critic.evaluate_proposal("SESS-C2", crit, hallucinated_proposal, all_locs)
    assert fb_hall.is_approved is False
    assert fb_hall.verdict == CriticVerdict.REJECTED_UNGROUNDED_CITATION

    # 3. Historical AUDIT_REPORT only cannot be CONFORMING
    hist_proposal = valid_proposal.model_copy(
        update={
            "citations": [
                valid_proposal.citations[0].model_copy(update={"document_role": DocumentRole.AUDIT_REPORT})
            ]
        }
    )
    fb_hist, _ = critic.evaluate_proposal("SESS-C3", crit, hist_proposal, all_locs)
    assert fb_hist.is_approved is False
    assert fb_hist.verdict == CriticVerdict.REJECTED_HISTORICAL_REPORT_CONFUSION

    # 4. CONFORMING without citations rejected as similarity conflation
    no_cit_proposal = valid_proposal.model_copy(update={"citations": []})
    fb_nocit, _ = critic.evaluate_proposal("SESS-C4", crit, no_cit_proposal, all_locs)
    assert fb_nocit.is_approved is False
    assert fb_nocit.verdict == CriticVerdict.REJECTED_SIMILARITY_CONFLATION


def test_evidence_agent_rejects_hallucinated_llm_quote_rewrite_and_falls_back_verbatim():
    long_text = (
        "سجل التدريب المعتمد للكوادر التمريضية في المركز الصحي لعام 2026 موقعة ومصدقة "
        + "ويشمل جميع ورش مكافحة العدوى والتعقيم وإجراءات السلامة المهنية والفرز الطبي "
        + "مع توثيق قوائم الحضور والتقييم الدوري والاعتماد السنوي من إدارة المركز الصحي "
        + "ورفع مؤشرات الإنجاز الدورية لوحدة ضمان الجودة بالجامعة واستيفاء المتطلبات التشغيلة كاملةً "
        + "كما يتضمن جدول المتابعة الأسبوعية وتقييم كفاءة المشاركين وتوثيق الشهادات الصادرة رسمياً."
    )
    assert len(long_text) > 350

    mock_engine = MagicMock(spec=LocalInferenceEngine)
    mock_engine.model_name = "mock-quote-engine"
    mock_engine.generate.return_value = EngineResponse(
        raw_text="ملخص معاد صياغته غير موجود حرفياً في النص الأصلي نهائياً",
        model_name="mock-quote-engine",
    )

    agent = EvidenceAnalysisCitationAgent(inference_engine=mock_engine)
    crit = _make_criterion(text="سجل التدريب للكوادر التمريضية مكافحة العدوى المركز الصحي")
    manifest = _make_manifest(
        "SESS-EV-1",
        [("DOC-E1", "training_log.docx", DocumentRole.AUDIT_EVIDENCE, IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED)],
    )
    doc_hash = manifest.documents[0].file_hash_sha256
    loc = SourceLocator(
        document_id="DOC-E1",
        original_filename="training_log.docx",
        file_hash_sha256=doc_hash,
        page_number=1,
        paragraph_index=0,
        verbatim_text=long_text,
        normalized_text=normalize_arabic_for_search(long_text),
    )

    citations, _, _, traces = agent.analyze_evidence("SESS-EV-1", crit, manifest, [loc])
    assert mock_engine.generate.called
    assert len(citations) == 1
    assert citations[0].verbatim_quote == long_text
    assert citations[0].exact_match_verified is True
    assert traces[0].model_name == "RULE_GUARD_NO_LLM"


def test_compliance_agent_handles_unrecognized_category_invalid_json_and_exceptions():
    crit = _make_criterion()
    cit = VerbatimCitation(
        document_id="DOC-CMP",
        original_filename="evidence.docx",
        file_hash_sha256="e" * 64,
        page_number=1,
        verbatim_quote="خطة تحسينية معتمدة لمعالجة الملاحظات",
        exact_match_verified=True,
        document_role=DocumentRole.AUDIT_EVIDENCE,
    )

    # 1. Unrecognized LLM category escalates to REQUIRES_HUMAN_REVIEW
    bad_cat_engine = MagicMock(spec=LocalInferenceEngine)
    bad_cat_engine.model_name = "mock-cmp"
    bad_cat_engine.generate.return_value = EngineResponse(
        raw_text='{"category":"INVENTED_CATEGORY","summary_ar":"ملخص"}',
        parsed_json={"category": "INVENTED_CATEGORY", "summary_ar": "ملخص"},
        model_name="mock-cmp",
    )
    proposal, _ = ComplianceGapAnalysisAgent(inference_engine=bad_cat_engine).formulate_proposal(
        "SESS-CMP-1", crit, [cit], 0.9, []
    )
    assert proposal.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW

    # 2. Malformed non-JSON payload degrades cleanly to DEGRADED_NO_LLM / RULE_GUARD_NO_LLM
    non_json_engine = MagicMock(spec=LocalInferenceEngine)
    non_json_engine.model_name = "mock-cmp"
    non_json_engine.generate.return_value = EngineResponse(
        raw_text="Not JSON at all",
        parsed_json=None,
        model_name="mock-cmp",
    )
    prop_degraded, tr_degraded = ComplianceGapAnalysisAgent(inference_engine=non_json_engine).formulate_proposal(
        "SESS-CMP-2", crit, [cit], 0.9, []
    )
    assert prop_degraded.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert tr_degraded[0].status == AgentStatus.DEGRADED_NO_LLM

    # 3. Unexpected exception traps into AGENT_ERROR_GUARD + AgentStatus.ERROR
    boom_engine = MagicMock(spec=LocalInferenceEngine)
    boom_engine.model_name = "mock-cmp"
    boom_engine.generate.side_effect = RuntimeError("Unexpected serialization crash")
    prop_err, tr_err = ComplianceGapAnalysisAgent(inference_engine=boom_engine).formulate_proposal(
        "SESS-CMP-3", crit, [cit], 0.9, []
    )
    assert prop_err.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert prop_err.model_name == "AGENT_ERROR_GUARD"
    assert tr_err[0].status == AgentStatus.ERROR


# ---------------------------------------------------------------------------
# Phase C: LangGraph Routing, Failure Injection, Normalization, & Readiness
# ---------------------------------------------------------------------------
def test_langgraph_exempt_routing_skips_downstream_agents_and_persists_not_applicable(tmp_path):
    db = DatabaseManager(db_path=tmp_path / "exempt.db")
    repo = AuditRepository(manager=db)
    orch = LeadOrchestratorAgent(repository=repo, inference_engine=_offline_engine(), persist_traces=True)

    crit = _make_criterion(
        criterion_id="C-EX-ROUTE",
        status=ApplicabilityStatus.EXEMPT_DOCUMENTED,
        justification="معفى بموجب قرار رسمي معتمد رقم 2026-99 لعدم توفر وحدة جراحية في المركز الصحي.",
    )
    manifest = _make_manifest(
        "SESS-EX",
        [("DOC-EX", "doc.docx", DocumentRole.AUDIT_EVIDENCE, IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED)],
    )
    finding, traces = orch.orchestrate_item("SESS-EX", crit, manifest, [], thread_id="thr_exempt")

    assert finding.conclusion_category == AuditConclusionCategory.NOT_APPLICABLE
    assert finding.advisory_only is True
    assert finding.review_state == HumanReviewState.PROPOSED_BY_SYSTEM
    roles = [t.agent_role for t in traces]
    assert roles == [AgentRole.APPLICABILITY_GOVERNANCE, AgentRole.FINALIZATION_PERSISTENCE]


def test_langgraph_controlled_node_failure_injection_degrades_safely(tmp_path):
    db = DatabaseManager(db_path=tmp_path / "fail_inject.db")
    repo = AuditRepository(manager=db)
    orch = LeadOrchestratorAgent(repository=repo, inference_engine=_offline_engine(), persist_traces=True)
    crit = _make_criterion()
    manifest = _make_manifest(
        "SESS-FI",
        [("DOC-FI", "ev.docx", DocumentRole.AUDIT_EVIDENCE, IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED)],
    )
    loc = SourceLocator(
        document_id="DOC-FI",
        original_filename="ev.docx",
        file_hash_sha256=manifest.documents[0].file_hash_sha256,
        page_number=1,
        paragraph_index=0,
        verbatim_text="خطة التحسين المعتمدة لمعالجة ملاحظات التدقيق الداخلي للمركز الصحي",
        normalized_text=normalize_arabic_for_search("خطة التحسين المعتمدة لمعالجة ملاحظات التدقيق الداخلي للمركز الصحي"),
    )

    # Inject Critic agent crash returning None feedback -> bounded escalation to HUMAN_REVIEW_GATE
    orch.critic_agent.evaluate_proposal = lambda *args, **kwargs: (None, [])
    finding, traces = orch.orchestrate_item("SESS-FI", crit, manifest, [loc], thread_id="thr_critic_none")

    assert finding.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert finding.advisory_only is True
    assert finding.epistemic_breakdown is not None
    assert len(finding.epistemic_breakdown.agent_errors) >= 1
    roles = [t.agent_role for t in traces]
    assert AgentRole.HUMAN_REVIEW_GATE in roles
    assert roles[-1] == AgentRole.FINALIZATION_PERSISTENCE


def test_orchestrator_execute_audit_isolates_sibling_failure_and_normalizes_arabic(tmp_path):
    db = DatabaseManager(db_path=tmp_path / "batch_iso.db")
    repo = AuditRepository(manager=db)

    from src.core.models import AuditSession

    repo.save_audit_session(
        AuditSession(
            session_id="SESS-ISO",
            entity_id="HEALTH_CENTER",
            checklist_id="CHK-ISO",
            checklist_version="1.0",
            standard_id="ISO-9001-2015",
            standard_edition="2015",
            lead_auditor="مدقق",
        )
    )

    mock_engine = MagicMock(spec=LocalInferenceEngine)
    mock_engine.model_name = "mock-qwen3"
    mock_engine.generate.return_value = EngineResponse(
        raw_text='{"category":"CONFORMING","summary_ar":"مطابق","detailed_rationale_ar":"مبرر","gap_analysis_ar":null}',
        parsed_json={
            "category": "CONFORMING",
            "summary_ar": "مطابق",
            "detailed_rationale_ar": "مبرر",
            "gap_analysis_ar": None,
        },
        model_name="mock-qwen3",
    )
    orch = LeadOrchestratorAgent(repository=repo, inference_engine=mock_engine, persist_traces=True)

    raw_arabic = "إجراء التثقيف الصحي والوقاية المعتمدة لعام 2026"
    manifest = _make_manifest(
        "SESS-ISO",
        [("DOC-SIB", "hc_plan.docx", DocumentRole.AUDIT_EVIDENCE, IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED)],
    )
    loc = SourceLocator(
        document_id="DOC-SIB",
        original_filename="hc_plan.docx",
        file_hash_sha256=manifest.documents[0].file_hash_sha256,
        page_number=1,
        paragraph_index=0,
        verbatim_text=raw_arabic,
        normalized_text=normalize_arabic_for_search(raw_arabic),
    )

    entity = EntityProfile(
        entity_id="HEALTH_CENTER",
        name_ar="المركز الصحي",
        name_en="Health Center",
        entity_type=EntityType.HEALTH_FACILITY,
    )
    checklist = ChecklistDefinition(
        checklist_id="CHK-ISO",
        title_ar="فحص",
        version="1.0",
        applicable_entity_types=[EntityType.HEALTH_FACILITY],
        items=[
            {"sequence_order": 1, "item_code": "ITEM-BOOM", "criteria_text_verbatim": "معيار يتعطل", "clause_reference": "4.1"},
            {"sequence_order": 2, "item_code": "ITEM-OK", "criteria_text_verbatim": raw_arabic, "clause_reference": "9.2"},
        ],
    )

    real_orchestrate = orch.orchestrate_item

    def faulty_first_only(session_id, criterion, dossier_manifest, all_locators, thread_id=None):
        if criterion.item_code == "ITEM-BOOM":
            raise RuntimeError("Simulated isolated item crash")
        return real_orchestrate(session_id, criterion, dossier_manifest, all_locators, thread_id=thread_id)

    orch.orchestrate_item = faulty_first_only  # type: ignore[method-assign]
    findings, traces = orch.execute_audit("SESS-ISO", entity, checklist, manifest, [loc])

    assert len(findings) == 2
    by_code = {f.item_code: f for f in findings}
    assert by_code["ITEM-BOOM"].conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert by_code["ITEM-BOOM"].epistemic_breakdown is not None
    assert len(by_code["ITEM-BOOM"].epistemic_breakdown.agent_errors) == 1

    ok_finding = by_code["ITEM-OK"]
    assert ok_finding.conclusion_category == AuditConclusionCategory.CONFORMING
    assert ok_finding.verification_details is not None
    persisted_loc = ok_finding.verification_details.matched_locators[0]
    assert persisted_loc.normalized_text == normalize_arabic_for_search(persisted_loc.verbatim_text)
    assert persisted_loc.normalized_text != persisted_loc.verbatim_text  # 'إ' / 'ة' normalized
    assert traces[-1].criterion_id == "SESSION_TOTAL"


def test_ready_endpoint_closes_sqlite_connection_cleanly(tmp_path, monkeypatch):
    cfg = Settings(
        WORKSPACE_DIR=Path(".").resolve(),
        DEFINITIONS_DIR=Path("data_definitions").resolve(),
        DATABASE_PATH=tmp_path / "ready_test.db",
        API_HOST="127.0.0.1",
        API_PORT=8097,
        INTERNAL_SERVICE_TOKEN="test-ready-token-2026",
        ENABLE_CLOUD_API=False,
    )
    app = create_app(config=cfg)
    close_calls = 0

    with TestClient(app) as client:
        # Spy on repository.db.get_connection() so close() is counted across /ready calls
        from src.storage import database as db_mod

        orig_get_conn = db_mod.DatabaseManager.get_connection

        class _ClosingSpy:
            def __init__(self, inner):
                self._inner = inner

            def execute(self, *args, **kwargs):
                return self._inner.execute(*args, **kwargs)

            def close(self):
                nonlocal close_calls
                close_calls += 1
                return self._inner.close()

            def __getattr__(self, name):
                return getattr(self._inner, name)

        monkeypatch.setattr(
            db_mod.DatabaseManager,
            "get_connection",
            lambda self: _ClosingSpy(orig_get_conn(self)),
        )

        resp = client.get("/ready", headers={"X-ZU-AI-Service-Token": "test-ready-token-2026"})
        assert resp.status_code == 200
        assert resp.json()["db_ready"] is True
        assert close_calls >= 1


def test_build_manifest_preserves_pdf_and_docx_base64_provenance_and_coordinates(tmp_path):
    import base64
    import hashlib
    import docx
    import pymupdf
    from src.api.server import EvidenceInputPayload, _build_manifest_and_locators

    pdf_path = tmp_path / "hc-physical-evidence.pdf"
    pdf_doc = pymupdf.open()
    page = pdf_doc.new_page()
    page.insert_text((72, 72), "Health Center emergency infection control protocol approved 2026 PDF-PROOF")
    pdf_doc.save(str(pdf_path))
    pdf_doc.close()
    pdf_bytes = pdf_path.read_bytes()
    pdf_sha = hashlib.sha256(pdf_bytes).hexdigest()

    docx_path = tmp_path / "hc-table-evidence.docx"
    word_doc = docx.Document()
    tbl = word_doc.add_table(rows=2, cols=2)
    tbl.cell(0, 0).text = "Clause"
    tbl.cell(0, 1).text = "Evidence Detail"
    tbl.cell(1, 0).text = "SYNTH-REQ-01"
    tbl.cell(1, 1).text = "Approved internal audit corrective action log DOCX-CELL-PROOF"
    word_doc.save(str(docx_path))
    docx_bytes = docx_path.read_bytes()
    docx_sha = hashlib.sha256(docx_bytes).hexdigest()

    manifest, locators, eval_ids, warnings = _build_manifest_and_locators(
        "SESS-PROV-01",
        [
            EvidenceInputPayload(
                document_id="VER-PDF-1",
                evidence_document_id="DOC-PDF-1",
                evidence_version_id="VER-PDF-1",
                version_number=1,
                document_code="HC-PDF-01",
                original_filename="hc-physical-evidence.pdf",
                mime_type="application/pdf",
                sha256_hash=pdf_sha,
                content_base64=base64.b64encode(pdf_bytes).decode("ascii"),
            ),
            EvidenceInputPayload(
                document_id="VER-DOCX-1",
                evidence_document_id="DOC-DOCX-1",
                evidence_version_id="VER-DOCX-1",
                version_number=1,
                document_code="HC-DOCX-01",
                original_filename="hc-table-evidence.docx",
                mime_type="application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                sha256_hash=docx_sha,
                content_base64=base64.b64encode(docx_bytes).decode("ascii"),
            ),
        ],
    )

    assert eval_ids == ["VER-PDF-1", "VER-DOCX-1"]
    assert warnings == []
    assert len(manifest.documents) == 2

    pdf_locs = [l for l in locators if l.document_id == "VER-PDF-1"]
    assert len(pdf_locs) == 1
    assert pdf_locs[0].original_filename == "hc-physical-evidence.pdf"
    assert pdf_locs[0].file_hash_sha256 == pdf_sha
    assert pdf_locs[0].page_number == 1
    assert pdf_locs[0].paragraph_index is not None
    assert "PDF-PROOF" in pdf_locs[0].verbatim_text
    assert pdf_locs[0].normalized_text == normalize_arabic_for_search(pdf_locs[0].verbatim_text)

    docx_locs = [l for l in locators if l.document_id == "VER-DOCX-1"]
    assert len(docx_locs) == 4
    cell_loc = next(l for l in docx_locs if l.table_index == 0 and l.row_index == 1 and l.cell_index == 1)
    assert cell_loc.original_filename == "hc-table-evidence.docx"
    assert cell_loc.file_hash_sha256 == docx_sha
    assert "DOCX-CELL-PROOF" in cell_loc.verbatim_text
    assert cell_loc.normalized_text == normalize_arabic_for_search(cell_loc.verbatim_text)


def test_docx_table_cell_provenance_approves_critic_without_retry_loops(tmp_path):
    import base64
    import hashlib
    import docx
    from src.api.server import EvidenceInputPayload, _build_manifest_and_locators

    docx_path = tmp_path / "hc-table-crit-check.docx"
    word_doc = docx.Document()
    tbl = word_doc.add_table(rows=2, cols=2)
    tbl.cell(0, 0).text = "رمز البند"
    tbl.cell(0, 1).text = "وصف الدليل الموثق"
    tbl.cell(1, 0).text = "SYNTH-REQ-01"
    tbl.cell(1, 1).text = "توثيق خطة التحسين ومعالجة ملاحظات التدقيق الداخلي DOCX-TABLE-PROVENANCE-2026"
    word_doc.save(str(docx_path))
    docx_bytes = docx_path.read_bytes()
    docx_sha = hashlib.sha256(docx_bytes).hexdigest()

    manifest, locators, _, warnings = _build_manifest_and_locators(
        "SESS-TBL-CRIT",
        [
            EvidenceInputPayload(
                document_id="VER-DOCX-TBL",
                evidence_document_id="DOC-DOCX-TBL",
                evidence_version_id="VER-DOCX-TBL",
                version_number=1,
                document_code="HC-TBL-01",
                original_filename="hc-table-crit-check.docx",
                mime_type="application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                sha256_hash=docx_sha,
                content_base64=base64.b64encode(docx_bytes).decode("ascii"),
            )
        ],
    )
    assert warnings == []

    crit = _make_criterion(text="توثيق خطة التحسين ومعالجة ملاحظات التدقيق الداخلي")
    mock_engine = MagicMock(spec=LocalInferenceEngine)
    mock_engine.model_name = "mock-qwen3-tbl"
    mock_engine.generate.return_value = EngineResponse(
        raw_text='{"category":"CONFORMING","summary_ar":"يتوفر دليل موثق في خلية الجدول.","detailed_rationale_ar":"موثق في الجدول 0 الصف 1 العمود 1.","gap_analysis_ar":null}',
        parsed_json={
            "category": "CONFORMING",
            "summary_ar": "يتوفر دليل موثق في خلية الجدول.",
            "detailed_rationale_ar": "موثق في الجدول 0 الصف 1 العمود 1.",
            "gap_analysis_ar": None,
        },
        model_name="mock-qwen3-tbl",
    )

    repo = AuditRepository(manager=DatabaseManager(db_path=str(tmp_path / "tbl_crit.db")))
    orch = LeadOrchestratorAgent(repository=repo, inference_engine=mock_engine, persist_traces=False)
    finding, traces = orch.orchestrate_item("SESS-TBL-CRIT", crit, manifest, locators, thread_id="thr_docx_tbl")

    assert finding.conclusion_category == AuditConclusionCategory.CONFORMING
    assert finding.critic_verdict == CriticVerdict.APPROVED
    assert not any(t.critic_verdict == CriticVerdict.REJECTED_UNGROUNDED_CITATION for t in traces)
    assert finding.verification_details is not None
    matched = finding.verification_details.matched_locators[0]
    assert matched.original_filename == "hc-table-crit-check.docx"
    assert matched.file_hash_sha256 == docx_sha
    assert matched.table_index == 0
    assert matched.row_index == 1
    assert matched.cell_index == 1
    assert "DOCX-TABLE-PROVENANCE-2026" in matched.verbatim_text
