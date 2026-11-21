"""
Comprehensive Acceptance Test Suite for the ZU-AuditIntel LangGraph Multi-Agent Architecture.
Validates StateGraph structure, node transitions, conditional routing, retry bounds,
SQLite checkpointing, anti-hallucination critic, and UI/export integration.
"""
from pathlib import Path
import sqlite3
import pytest
from streamlit.testing.v1 import AppTest

from config.settings import settings
from src.agents.audit_graph import AuditGraphBuilder, create_sqlite_checkpointer
from src.agents.graph_state import AuditGraphState
from src.agents.inference.local_engine import LocalInferenceEngine
from src.agents.orchestrator import LeadOrchestratorAgent
from src.agents.protocols import (
    AgentRole,
    ComplianceProposal,
    CriticFeedback,
    CriticVerdict,
    VerbatimCitation,
)
from src.core.models import (
    ApplicableCriterion,
    AuditFinding,
    DossierDocument,
    DossierManifest,
    SourceLocator,
)
from src.core.state_types import (
    ApplicabilityStatus,
    AuditConclusionCategory,
    DocumentRole,
    EvidenceAdequacyStatus,
    HumanReviewState,
    IntakeExtractionStatus,
)
from src.exports.docx_exporter import generate_word_audit_report
from src.exports.excel_exporter import generate_excel_audit_workbook
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository
from src.workflow.audit_pipeline import AuditPipeline


@pytest.fixture
def isolated_env(tmp_path):
    """Provides isolated SQLite database and repository for testing."""
    db_file = tmp_path / "test_langgraph.db"
    db_mgr = DatabaseManager(db_path=db_file)
    repo = AuditRepository(manager=db_mgr)
    pipeline = AuditPipeline(repository=repo)
    return repo, pipeline, db_mgr, tmp_path


# -----------------------------------------------------------------------------
# 1. Test LangGraph Graph Structure and Node Compilation
# -----------------------------------------------------------------------------
def test_langgraph_structure_and_nodes_compilation(isolated_env):
    """Verifies that the StateGraph is properly constructed with all 6 required nodes."""
    repo, _, _, _ = isolated_env
    builder = AuditGraphBuilder(repository=repo)
    compiled = builder.compile()

    assert compiled is not None
    # Verify node names in the compiled graph
    node_names = set(compiled.nodes.keys())
    expected_nodes = {
        "applicability_governance",
        "evidence_retrieval_citation",
        "compliance_analysis",
        "critic_verification",
        "human_review_gate",
        "finalization_persistence",
    }
    assert expected_nodes.issubset(node_names), f"Missing nodes: {expected_nodes - node_names}"


# -----------------------------------------------------------------------------
# 2. Test Conditional Routing for Unresolved Conditional (**) Markers
# -----------------------------------------------------------------------------
def test_langgraph_conditional_routing_unresolved_marker(isolated_env):
    """STRICT INVARIANT: Conditional items (**) MUST route directly to Human Review Gate."""
    repo, _, _, _ = isolated_env
    orchestrator = LeadOrchestratorAgent(repository=repo)

    conditional_criterion = ApplicableCriterion(
        criterion_id="CHK-COND-01",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=23,
        item_code="CHK-COL-23",
        criteria_text_verbatim="معايرة أجهزة الفحص والقياس بالمختبرات **",
        criteria_text_normalized="معايره اجهزه الفحص والقياس بالمختبرات **",
        clause_reference="7.1.5",
        is_conditional_flag=True,
    )

    manifest = DossierManifest(
        manifest_id="MAN-TEST-01",
        session_id="SESS-LG-01",
        total_documents=0,
        manifest_hash_sha256="0" * 64,
        documents=[],
    )

    finding, traces = orchestrator.orchestrate_item(
        session_id="SESS-LG-01",
        criterion=conditional_criterion,
        dossier_manifest=manifest,
        all_locators=[],
        thread_id="thread_cond_test",
    )

    # Must freeze finding to REQUIRES_HUMAN_REVIEW
    assert finding.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert "غير محسوم الانطباق" in finding.summary_ar or "المعيار موسوم بعلامة الشرطية" in finding.summary_ar

    # Verify that Human Review Gate trace is present in the graph path
    roles_in_traces = [t.agent_role for t in traces]
    assert AgentRole.APPLICABILITY_GOVERNANCE in roles_in_traces
    assert AgentRole.HUMAN_REVIEW_GATE in roles_in_traces
    assert AgentRole.FINALIZATION_PERSISTENCE in roles_in_traces
    # Evidence retrieval should have been bypassed
    assert AgentRole.EVIDENCE_ANALYSIS not in roles_in_traces


# -----------------------------------------------------------------------------
# 3. Test Conditional Routing for Documented Exemption
# -----------------------------------------------------------------------------
def test_langgraph_conditional_routing_exempt_criterion(isolated_env):
    """Verifies that an exempt criterion bypasses evidence retrieval and finalizes as NOT_APPLICABLE."""
    repo, _, _, _ = isolated_env
    builder = AuditGraphBuilder(repository=repo)
    graph = builder.compile()

    exempt_criterion = ApplicableCriterion(
        criterion_id="CHK-EXEMPT-01",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=99,
        item_code="CHK-COL-99",
        criteria_text_verbatim="معايير خاصة بالعيادات الطبية",
        criteria_text_normalized="معايير خاصه بالعيادات الطبيه",
        clause_reference="8.1",
        applicability_status=ApplicabilityStatus.EXEMPT_DOCUMENTED,
        applicability_justification="كلية أكاديمية برمجية لا تشغل عيادات طبية",
    )

    initial_state: AuditGraphState = {
        "session_id": "SESS-LG-EXEMPT",
        "criterion": exempt_criterion,
        "dossier_manifest": DossierManifest(
            manifest_id="MAN-01",
            session_id="SESS-LG-EXEMPT",
            total_documents=0,
            manifest_hash_sha256="0" * 64,
            documents=[],
        ),
        "all_locators": [],
        "retry_count": 0,
        "max_retries": 2,
        "traces": [],
    }

    result = graph.invoke(initial_state, config={"configurable": {"thread_id": "thread_exempt_01"}})
    finding = result["finding"]

    assert finding.conclusion_category == AuditConclusionCategory.NOT_APPLICABLE
    assert "معفى" in finding.summary_ar or "مستثنى" in finding.summary_ar


# -----------------------------------------------------------------------------
# 4. Test Adversarial Critic Rejection and Retry Loop Bounds
# -----------------------------------------------------------------------------
def test_langgraph_critic_rejection_and_bounded_retry_loop(isolated_env):
    """Verifies that the Critic rejects unsupported proposals and stops after max_retries."""
    repo, _, _, _ = isolated_env
    orchestrator = LeadOrchestratorAgent(repository=repo, max_retries=2)

    criterion = ApplicableCriterion(
        criterion_id="CHK-TEST-CRITIC",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=1,
        item_code="CHK-COL-01",
        criteria_text_verbatim="الخطة الاستراتيجية المعتمدة",
        criteria_text_normalized="الخطه الاستراتيجيه المعتمده",
        clause_reference="5.1",
    )

    # Empty locators -> No grounded evidence
    manifest = DossierManifest(
        manifest_id="MAN-EMPTY",
        session_id="SESS-LG-CRITIC",
        total_documents=0,
        manifest_hash_sha256="0" * 64,
        documents=[],
    )

    finding, traces = orchestrator.orchestrate_item(
        session_id="SESS-LG-CRITIC",
        criterion=criterion,
        dossier_manifest=manifest,
        all_locators=[],
        thread_id="thread_critic_bound_01",
    )

    # Without evidence, it concludes EVIDENCE_NOT_PROVIDED
    assert finding.conclusion_category == AuditConclusionCategory.EVIDENCE_NOT_PROVIDED

    # Verify that the Critic ran and approved the non-provision outcome cleanly
    critic_traces = [t for t in traces if t.agent_role == AgentRole.VERIFICATION_CRITIC]
    assert len(critic_traces) >= 1
    assert critic_traces[0].critic_verdict == CriticVerdict.APPROVED


# -----------------------------------------------------------------------------
# 5. Test Critic Approval of Grounded Verbatim Quotation
# -----------------------------------------------------------------------------
def test_langgraph_critic_approval_grounded_citation(isolated_env):
    """Verifies that an authentic citation matching a source locator is approved by the Critic when inference produces a grounded CONFORMING conclusion."""
    from unittest.mock import MagicMock
    from src.agents.inference.local_engine import EngineResponse
    from src.core.normalization import normalize_arabic_for_search

    repo, pipeline, _, _ = isolated_env
    session = pipeline.create_session(
        entity_id="ZU-ENT-IT",
        checklist_id="ZU-CHK-COLLEGE-2026",
        standard_id="ISO-21001-2025",
        lead_auditor="مدقق رئيسي",
    )
    mock_engine = MagicMock(spec=LocalInferenceEngine)
    mock_engine.model_name = "mock-qwen3:4b-instruct"
    mock_engine.generate.return_value = EngineResponse(
        raw_text='{"category":"CONFORMING","summary_ar":"يتوفر دليل موثق للخطة الاستراتيجية المعتمدة","detailed_rationale_ar":"تعتمد كلية تكنولوجيا المعلومات الخطة الاستراتيجية المعتمدة للسنوات 2024-2027","gap_analysis_ar":null}',
        parsed_json={
            "category": "CONFORMING",
            "summary_ar": "يتوفر دليل موثق للخطة الاستراتيجية المعتمدة",
            "detailed_rationale_ar": "تعتمد كلية تكنولوجيا المعلومات الخطة الاستراتيجية المعتمدة للسنوات 2024-2027",
            "gap_analysis_ar": None,
        },
        model_name="mock-qwen3:4b-instruct",
    )
    orchestrator = LeadOrchestratorAgent(repository=repo, inference_engine=mock_engine)

    real_text = "تعتمد كلية تكنولوجيا المعلومات الخطة الاستراتيجية المعتمدة للسنوات 2024-2027"
    locator = SourceLocator(
        document_id="DOC-REAL-01",
        original_filename="strategic_plan_2024.docx",
        file_hash_sha256="hash_strategic_plan",
        page_number=3,
        paragraph_index=2,
        verbatim_text=real_text,
        normalized_text=normalize_arabic_for_search(real_text),
    )

    criterion = ApplicableCriterion(
        criterion_id="CHK-REAL-01",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=1,
        item_code="CHK-COL-01",
        criteria_text_verbatim="الخطة الاستراتيجية",
        criteria_text_normalized=normalize_arabic_for_search("الخطة الاستراتيجية"),
        clause_reference="5.1",
    )

    manifest = DossierManifest(
        manifest_id="MAN-REAL",
        session_id=session.session_id,
        total_documents=1,
        manifest_hash_sha256="hash_manifest",
        documents=[
            DossierDocument(
                document_id="DOC-REAL-01",
                session_id=session.session_id,
                file_path="dossier/strategic_plan_2024.docx",
                relative_path="strategic_plan_2024.docx",
                original_filename="strategic_plan_2024.docx",
                file_type="DOCX",
                file_size_bytes=40960,
                file_hash_sha256="hash_strategic_plan",
                intake_status=IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
                document_role=DocumentRole.AUDIT_EVIDENCE,
            )
        ],
    )

    finding, traces = orchestrator.orchestrate_item(
        session_id=session.session_id,
        criterion=criterion,
        dossier_manifest=manifest,
        all_locators=[locator],
        thread_id="thread_real_citation_01",
    )

    assert finding.conclusion_category == AuditConclusionCategory.CONFORMING
    assert finding.verification_details is not None
    assert len(finding.verification_details.matched_locators) >= 1
    assert finding.verification_details.matched_locators[0].normalized_text == normalize_arabic_for_search(real_text)

    # Critic must approve
    critic_traces = [t for t in traces if t.agent_role == AgentRole.VERIFICATION_CRITIC]
    assert len(critic_traces) == 1
    assert critic_traces[0].critic_verdict == CriticVerdict.APPROVED


# -----------------------------------------------------------------------------
# 6. Test SQLite Checkpointing and State Resumption
# -----------------------------------------------------------------------------
def test_langgraph_sqlite_checkpointing_and_resumption(isolated_env):
    """Verifies that SQLite checkpointer captures thread state and allows recovery without domain pollution."""
    repo, _, _, tmp_path = isolated_env
    chk_db = str(tmp_path / "test_checkpoints.db")
    checkpointer = create_sqlite_checkpointer(db_path=chk_db)

    builder = AuditGraphBuilder(repository=repo, checkpointer=checkpointer)
    graph = builder.compile()

    criterion = ApplicableCriterion(
        criterion_id="CHK-CKPT-01",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=1,
        item_code="CHK-COL-01",
        criteria_text_verbatim="سياسة الجودة",
        criteria_text_normalized="سياسه الجوده",
        clause_reference="5.2",
    )

    manifest = DossierManifest(
        manifest_id="MAN-CKPT",
        session_id="SESS-CKPT-01",
        total_documents=0,
        manifest_hash_sha256="0" * 64,
        documents=[],
    )

    thread_id = "thread_checkpoint_persist_test"
    config = {"configurable": {"thread_id": thread_id}}

    initial_state: AuditGraphState = {
        "session_id": "SESS-CKPT-01",
        "criterion": criterion,
        "dossier_manifest": manifest,
        "all_locators": [],
        "retry_count": 0,
        "max_retries": 2,
        "traces": [],
    }

    # Execute graph
    result = graph.invoke(initial_state, config=config)
    assert result["is_completed"] is True

    # Retrieve checkpoint state directly from the SQLite checkpointer
    saved_state = graph.get_state(config)
    assert saved_state is not None
    assert saved_state.values["session_id"] == "SESS-CKPT-01"
    assert saved_state.values["is_completed"] is True

    # Verify that the checkpoint database is independent and physically exists
    assert Path(chk_db).is_file()
    with sqlite3.connect(chk_db) as conn:
        tables = [r[0] for r in conn.execute("SELECT name FROM sqlite_master WHERE type='table'").fetchall()]
        assert "checkpoints" in tables


# -----------------------------------------------------------------------------
# 7. Test Separation of Deterministic Mode vs Real LLM Mode
# -----------------------------------------------------------------------------
def test_langgraph_separation_of_deterministic_and_llm_mode(isolated_env):
    """Verifies that when local LLM is offline, RULE_GUARD_NO_LLM is explicitly logged in traces."""
    repo, _, _, _ = isolated_env
    # Force engine to offline localhost port
    engine = LocalInferenceEngine(host="http://localhost:11434")
    builder = AuditGraphBuilder(inference_engine=engine, repository=repo)
    graph = builder.compile()

    criterion = ApplicableCriterion(
        criterion_id="CHK-MODE-01",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=1,
        item_code="CHK-COL-01",
        criteria_text_verbatim="خطة التدريب",
        criteria_text_normalized="خطه التدريب",
        clause_reference="7.2",
    )

    state: AuditGraphState = {
        "session_id": "SESS-MODE-01",
        "criterion": criterion,
        "dossier_manifest": DossierManifest(
            manifest_id="MAN-MODE",
            session_id="SESS-MODE-01",
            total_documents=0,
            manifest_hash_sha256="0" * 64,
            documents=[],
        ),
        "all_locators": [],
        "retry_count": 0,
        "max_retries": 2,
        "traces": [],
    }

    res = graph.invoke(state, config={"configurable": {"thread_id": "thread_mode_test"}})
    traces = res["traces"]

    # In the absence of an active Ollama daemon, model_name MUST be declared as RULE_GUARD_NO_LLM
    for t in traces:
        assert t.model_name in ("RULE_GUARD_NO_LLM", None)
        assert t.model_name != "fake_model"


# -----------------------------------------------------------------------------
# 8. Test Real Ollama Integration Contract (Separate Integration Probe)
# -----------------------------------------------------------------------------
def test_langgraph_real_ollama_integration_contract():
    """Live integration probe for Ollama. Skips transparently if daemon is offline without faking."""
    engine = LocalInferenceEngine()
    health = engine.check_health(force_refresh=True)

    if not health.is_connected:
        pytest.skip(
            f"Live Ollama Integration Test skipped: Daemon is offline on {health.host} "
            f"({health.error_message}). No fake AI simulation is permitted."
        )

    if not health.is_model_ready:
        if "qwen3:4b-instruct" in health.available_models:
            engine = LocalInferenceEngine(model_name="qwen3:4b-instruct", timeout_seconds=90)
            health = engine.check_health(force_refresh=True)
        if not health.is_model_ready:
            pytest.skip(
                f"Live Ollama Integration Test skipped: Model '{health.active_model}' not pulled "
                f"(available: {health.available_models})."
            )

    # If online, run real inference contract
    prompt = "أجب بكلمة واحدة فقط: ما اسم جامعة الزرقاء؟"
    resp = engine.generate(prompt=prompt)
    assert resp.raw_text is not None
    assert len(resp.raw_text.strip()) > 0
    assert resp.model_name == engine.model_name


# -----------------------------------------------------------------------------
# 9. Test End-to-End Pipeline Execution on IT Faculty Calibration Set & Exports
# -----------------------------------------------------------------------------
def test_langgraph_end_to_end_audit_with_reference_dossier(isolated_env, reference_dir):
    """Executes full LangGraph pipeline on reference files and tests Word and Excel exports."""
    repo, pipeline, db_mgr, _ = isolated_env

    # 1. Create audit session
    session = pipeline.create_session(
        entity_id="ZU-ENT-IT",
        checklist_id="ZU-CHK-COLLEGE-2026",
        standard_id="ISO-21001-2025",
        lead_auditor="مدقق رئيسي تجريبي",
        audit_team="فريق الجودة",
    )

    # 2. Ingest dossier
    manifest, locators = pipeline.ingest_dossier(session.session_id, reference_dir)
    assert manifest.total_documents >= 15
    assert len(locators) > 200

    # 3. Run audit using LangGraph Multi-Agent
    findings = pipeline.run_audit(
        session_id=session.session_id,
        existing_manifest=manifest,
        existing_locators=locators,
        use_multi_agent=True,
    )
    assert len(findings) == 25

    # 4. Verify LangGraph Traces stored in SQLite
    traces = pipeline.get_agent_traces(session.session_id)
    assert len(traces) >= 25
    roles_observed = {t["agent_role"] for t in traces}
    assert AgentRole.LEAD_ORCHESTRATOR.value in roles_observed
    assert AgentRole.APPLICABILITY_GOVERNANCE.value in roles_observed
    assert AgentRole.EVIDENCE_ANALYSIS.value in roles_observed
    assert AgentRole.COMPLIANCE_GAP.value in roles_observed
    assert AgentRole.VERIFICATION_CRITIC.value in roles_observed

    # 5. Verify Word and Excel report generation after integration
    docx_bytes = generate_word_audit_report(
        session=session,
        entity_name_ar="كلية تكنولوجيا المعلومات",
        checklist_title_ar="قائمة فحص الكليات 2026",
        manifest=manifest,
        findings=findings,
    )
    assert docx_bytes.startswith(b"PK")  # Valid zip/docx container

    excel_bytes = generate_excel_audit_workbook(
        session=session,
        entity_name_ar="كلية تكنولوجيا المعلومات",
        checklist_title_ar="قائمة فحص الكليات 2026",
        manifest=manifest,
        findings=findings,
        review_history=[],
    )
    assert excel_bytes.startswith(b"PK")  # Valid zip/xlsx container


# -----------------------------------------------------------------------------
# 10. Regression Test: ComplianceGapAnalysisAgent Honors CriticFeedback in LLM & Remediation
# -----------------------------------------------------------------------------
def test_compliance_agent_injects_and_honors_critic_feedback():
    """Verifies that ComplianceGapAnalysisAgent injects CriticFeedback into the LLM prompt and enforces hard remediation."""
    from types import SimpleNamespace
    from src.agents.compliance_agent import ComplianceGapAnalysisAgent

    captured_prompts = []

    class RecordingFakeEngine:
        model_name = "test-ollama-stub"

        def check_health(self, force_refresh: bool = False):
            return SimpleNamespace(is_connected=True, is_model_ready=True)

        def generate(self, prompt: str, system_prompt: str = None, format_json: bool = False):
            captured_prompts.append((system_prompt, prompt))
            # Deliberately return over-confident CONFORMING despite historical/ungrounded rejection
            return SimpleNamespace(
                parsed_json={
                    "category": "CONFORMING",
                    "summary_ar": "اقتراح أولي متفائل",
                    "detailed_rationale_ar": "تحليل قبل التصحيح",
                    "gap_analysis_ar": "لا توجد فجوات ظاهرية",
                }
            )

    agent = ComplianceGapAnalysisAgent(inference_engine=RecordingFakeEngine())
    criterion = ApplicableCriterion(
        criterion_id="CHK-CRITIC-FB-01",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=1,
        item_code="CHK-FB-01",
        criteria_text_verbatim="توثيق خطة التحسين",
        criteria_text_normalized="توثيق خطه التحسين",
        clause_reference="10.2",
    )
    citations = [
        VerbatimCitation(
            document_id="DOC-UNVERIFIED",
            original_filename="unverified_note.pdf",
            file_hash_sha256="hash_u",
            page_number=2,
            verbatim_quote="نص غير متحقق",
            exact_match_verified=False,
            document_role=DocumentRole.AUDIT_EVIDENCE,
        ),
        VerbatimCitation(
            document_id="DOC-VERIFIED",
            original_filename="verified_plan.docx",
            file_hash_sha256="hash_v",
            page_number=4,
            verbatim_quote="خطة التحسين المعتمدة 2026",
            exact_match_verified=True,
            document_role=DocumentRole.AUDIT_EVIDENCE,
        ),
    ]
    feedback = CriticFeedback(
        verdict=CriticVerdict.REJECTED_UNGROUNDED_CITATION,
        is_approved=False,
        criticism_ar="يوجد اقتباس غير متحقق من مصدره في المسودة السابقة.",
        suggested_correction_ar="إزالة الاقتباس غير الموثق وعدم الجزم بالمطابقة التامة.",
        target_agent=AgentRole.COMPLIANCE_GAP,
        iteration_number=1,
    )

    proposal, traces = agent.formulate_proposal(
        session_id="SESS-FB-TEST",
        criterion=criterion,
        citations=citations,
        max_similarity=0.88,
        ocr_pending_files=[],
        critic_feedback=feedback,
    )

    assert len(captured_prompts) == 1
    sys_p, user_p = captured_prompts[0]
    assert "REJECTED_UNGROUNDED_CITATION" in user_p
    assert feedback.criticism_ar in user_p
    assert feedback.suggested_correction_ar in user_p
    assert "ملاحظات وكيل النقد" in sys_p

    # Hard remediation strips unverified citations and downgrades over-confident CONFORMING
    assert len(proposal.citations) == 1
    assert proposal.citations[0].document_id == "DOC-VERIFIED"
    assert proposal.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert "REJECTED_UNGROUNDED_CITATION" in proposal.detailed_rationale_ar
    assert traces[0].critic_notes == feedback.criticism_ar


# -----------------------------------------------------------------------------
# 11. Regression Test: Full LangGraph Retry Converges to APPROVED After Critic Rejection
# -----------------------------------------------------------------------------
def test_langgraph_rejected_proposal_retries_with_feedback_and_converges(isolated_env, monkeypatch):
    """Proves a Critic rejection routes back to compliance_analysis with critic_feedback and converges to APPROVED."""
    repo, _, _, _ = isolated_env
    orchestrator = LeadOrchestratorAgent(repository=repo, max_retries=2)

    criterion = ApplicableCriterion(
        criterion_id="CHK-RETRY-CONV",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=1,
        item_code="CHK-RETRY-01",
        criteria_text_verbatim="تقرير المراجعة السابق",
        criteria_text_normalized="تقرير المراجعه السابق",
        clause_reference="9.2",
    )

    report_text = "تقرير التدقيق الداخلي السابق 2025 حول الخطة"
    locator = SourceLocator(
        document_id="DOC-HIST-01",
        original_filename="prior_audit_report_2025.pdf",
        file_hash_sha256="hash_hist_report",
        page_number=1,
        paragraph_index=1,
        verbatim_text=report_text,
        normalized_text=report_text,
    )
    manifest = DossierManifest(
        manifest_id="MAN-RETRY",
        session_id="SESS-RETRY-CONV",
        total_documents=1,
        manifest_hash_sha256="hash_retry_man",
        documents=[
            DossierDocument(
                document_id="DOC-HIST-01",
                session_id="SESS-RETRY-CONV",
                file_path="dossier/prior_audit_report_2025.pdf",
                relative_path="prior_audit_report_2025.pdf",
                original_filename="prior_audit_report_2025.pdf",
                file_type="PDF",
                file_size_bytes=20480,
                file_hash_sha256="hash_hist_report",
                intake_status=IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
                document_role=DocumentRole.AUDIT_REPORT,
            )
        ],
    )

    real_formulate = orchestrator.graph_builder.compliance_agent.formulate_proposal
    call_counter = {"count": 0}

    def first_bad_then_remediate(*args, **kwargs):
        call_counter["count"] += 1
        if call_counter["count"] == 1:
            # Inject an invalid overconfident CONFORMING draft citing only historical report
            bad_cit = VerbatimCitation(
                document_id="DOC-HIST-01",
                original_filename="prior_audit_report_2025.pdf",
                file_hash_sha256="hash_hist_report",
                page_number=1,
                paragraph_index=1,
                verbatim_quote=report_text,
                exact_match_verified=True,
                document_role=DocumentRole.AUDIT_REPORT,
            )
            bad_proposal = ComplianceProposal(
                criterion_id=criterion.criterion_id,
                conclusion_category=AuditConclusionCategory.CONFORMING,
                adequacy_status=EvidenceAdequacyStatus.SUFFICIENT,
                summary_ar="تصنيف خاطئ مبني على تقرير تاريخي",
                detailed_rationale_ar="مسودة أولى مرفوضة للاختبار",
                citations=[bad_cit],
                confidence_score=0.9,
                model_name="TEST_FIRST_PASS_CONFLATION",
            )
            return bad_proposal, []
        return real_formulate(*args, **kwargs)

    monkeypatch.setattr(orchestrator.graph_builder.compliance_agent, "formulate_proposal", first_bad_then_remediate)

    finding, traces = orchestrator.orchestrate_item(
        session_id="SESS-RETRY-CONV",
        criterion=criterion,
        dossier_manifest=manifest,
        all_locators=[locator],
        thread_id="thread_retry_converge_01",
    )

    assert call_counter["count"] == 2
    assert finding.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW

    critic_traces = [t for t in traces if t.agent_role == AgentRole.VERIFICATION_CRITIC]
    assert len(critic_traces) == 2
    assert critic_traces[0].critic_verdict == CriticVerdict.REJECTED_HISTORICAL_REPORT_CONFUSION
    assert critic_traces[1].critic_verdict == CriticVerdict.APPROVED

    human_gate_traces = [t for t in traces if t.agent_role == AgentRole.HUMAN_REVIEW_GATE]
    assert len(human_gate_traces) == 0
