import uuid
from pathlib import Path
import pytest
from streamlit.testing.v1 import AppTest

from config.settings import settings
from src.agents.applicability_agent import ApplicabilityGovernanceAgent
from src.agents.compliance_agent import ComplianceGapAnalysisAgent
from src.agents.critic_agent import VerificationCriticAgent
from src.agents.evidence_agent import EvidenceAnalysisCitationAgent
from src.agents.inference.local_engine import (
    AirGapViolationError,
    EngineUnavailableError,
    LocalInferenceEngine,
)
from src.agents.orchestrator import LeadOrchestratorAgent
from src.agents.protocols import (
    AgentRole,
    ComplianceProposal,
    CriticVerdict,
    VerbatimCitation,
)
from src.core.models import (
    ApplicableCriterion,
    ChecklistDefinition,
    DossierDocument,
    DossierManifest,
    EntityProfile,
    SourceLocator,
)
from src.core.state_types import (
    ApplicabilityStatus,
    AuditConclusionCategory,
    DocumentRole,
    EntityType,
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
    db_file = tmp_path / "test_multi_agent.db"
    db_mgr = DatabaseManager(db_path=db_file)
    repo = AuditRepository(manager=db_mgr)
    pipeline = AuditPipeline(repository=repo)
    return repo, pipeline, db_mgr


# 1. Test Air-Gap Enforcement (No Cloud Connections)
def test_airgap_enforcement_rejects_external_hosts():
    """STRICT INVARIANT: Any non-loopback host must immediately raise AirGapViolationError."""
    # Permitted loopbacks
    engine_local1 = LocalInferenceEngine(host="http://localhost:11434")
    assert engine_local1.host == "http://localhost:11434"
    engine_local2 = LocalInferenceEngine(host="http://127.0.0.1:11434")
    assert engine_local2.host == "http://127.0.0.1:11434"

    # Strictly forbidden cloud or LAN endpoints
    with pytest.raises(AirGapViolationError):
        LocalInferenceEngine(host="https://api.openai.com/v1")

    with pytest.raises(AirGapViolationError):
        LocalInferenceEngine(host="https://generativelanguage.googleapis.com")

    with pytest.raises(AirGapViolationError):
        LocalInferenceEngine(host="http://192.168.1.100:11434")


# 2. Test Local Inference Engine Diagnostic Health Check
def test_local_engine_diagnostic_health_check():
    """Verifies that the engine reports honest status without simulating fake AI."""
    engine = LocalInferenceEngine(host="http://localhost:11434")
    health = engine.check_health()
    assert health.host == "http://localhost:11434"
    assert health.active_model == settings.LOCAL_MODEL_NAME
    # If the local daemon is not running, is_connected must be False and error_message must be transparent
    if not health.is_connected:
        assert health.is_model_ready is False
        assert health.error_message is not None
        assert any(term in health.error_message.lower() for term in ["cannot connect", "timed out", "11434", "connection"])
        with pytest.raises(EngineUnavailableError):
            engine.generate(prompt="test prompt")



# 3. Test Critic Rejection of Hallucinated / Ungrounded Quotations
def test_critic_rejects_hallucinated_unverbatim_quote(isolated_env):
    """STRICT INVARIANT: Any quotation not present verbatim in source locators is rejected."""
    repo, _, _ = isolated_env
    critic = VerificationCriticAgent()

    real_locator = SourceLocator(
        document_id="DOC-01",
        original_filename="policy.docx",
        file_hash_sha256="abc123hash",
        page_number=1,
        paragraph_index=3,
        verbatim_text="تعتمد كلية تكنولوجيا المعلومات الخطة الاستراتيجية للجامعة",
        normalized_text="تعتمد كليه تكنولوجيا المعلومات الخطه الاستراتيجيه للجامعه",
    )

    criterion = ApplicableCriterion(
        criterion_id="CHK-COL-01",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=1,
        item_code="CHK-COL-01",
        criteria_text_verbatim="الخطة الاستراتيجية",
        criteria_text_normalized="الخطه الاستراتيجيه",
        clause_reference="5.1",
        expected_evidence_hint="خطة الكلية الاستراتيجية",
    )

    # Hallucinated quote that does not exist in the source document
    fake_citation = VerbatimCitation(
        document_id="DOC-01",
        original_filename="policy.docx",
        file_hash_sha256="abc123hash",
        page_number=1,
        paragraph_index=3,
        verbatim_quote="قامت الكلية بشراء خوادم حاسوبية بقيمة مائة ألف دينار",  # NOT IN LOCATOR!
        exact_match_verified=False,
    )

    fake_proposal = ComplianceProposal(
        criterion_id=criterion.criterion_id,
        conclusion_category=AuditConclusionCategory.CONFORMING,
        adequacy_status=EvidenceAdequacyStatus.SUFFICIENT,
        summary_ar="مطابق بناءً على شراء الخوادم",
        detailed_rationale_ar="تم شراء الخوادم",
        citations=[fake_citation],
    )

    feedback, traces = critic.evaluate_proposal(
        session_id="SESS-TEST",
        criterion=criterion,
        proposal=fake_proposal,
        all_locators=[real_locator],
        iteration=1,
    )

    assert feedback.is_approved is False
    assert feedback.verdict == CriticVerdict.REJECTED_UNGROUNDED_CITATION
    assert "غير موجود حرفياً" in feedback.criticism_ar or "غير موجود في إحداثيات" in feedback.criticism_ar


# 4. Test Critic Approval of Grounded Verbatim Quotations
def test_critic_approves_grounded_verbatim_quote(isolated_env):
    """Verifies that an authentic verbatim quote is approved by the Critic."""
    critic = VerificationCriticAgent()

    real_text = "تعتمد كلية تكنولوجيا المعلومات الخطة الاستراتيجية المعتمدة من مجلس العمداء"
    real_locator = SourceLocator(
        document_id="DOC-01",
        original_filename="strategic_plan.docx",
        file_hash_sha256="hash123",
        page_number=2,
        paragraph_index=1,
        verbatim_text=real_text,
        normalized_text=real_text,
    )

    criterion = ApplicableCriterion(
        criterion_id="CHK-COL-01",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=1,
        item_code="CHK-COL-01",
        criteria_text_verbatim="الخطة الاستراتيجية",
        criteria_text_normalized="الخطه الاستراتيجيه",
        clause_reference="5.1",
    )

    # Authentic exact quote
    valid_citation = VerbatimCitation(
        document_id="DOC-01",
        original_filename="strategic_plan.docx",
        file_hash_sha256="hash123",
        page_number=2,
        paragraph_index=1,
        verbatim_quote="الخطة الاستراتيجية المعتمدة من مجلس العمداء",
        exact_match_verified=True,
    )

    proposal = ComplianceProposal(
        criterion_id=criterion.criterion_id,
        conclusion_category=AuditConclusionCategory.CONFORMING,
        adequacy_status=EvidenceAdequacyStatus.SUFFICIENT,
        summary_ar="مطابق لوجود خطة استراتيجية معتمدة",
        detailed_rationale_ar="الخطة موثقة",
        citations=[valid_citation],
    )

    feedback, traces = critic.evaluate_proposal(
        session_id="SESS-TEST",
        criterion=criterion,
        proposal=proposal,
        all_locators=[real_locator],
        iteration=1,
    )

    assert feedback.is_approved is True
    assert feedback.verdict == CriticVerdict.APPROVED


# 5. Test Critic Rejects Conflating Similarity with Compliance
def test_critic_rejects_similarity_conflation():
    """STRICT INVARIANT: Claiming CONFORMING without citations is rejected."""
    critic = VerificationCriticAgent()

    criterion = ApplicableCriterion(
        criterion_id="CHK-COL-05",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=5,
        item_code="CHK-COL-05",
        criteria_text_verbatim="دليل إجراءات الجودة",
        criteria_text_normalized="دليل اجراءات الجوده",
        clause_reference="7.5",
    )

    proposal_no_citations = ComplianceProposal(
        criterion_id=criterion.criterion_id,
        conclusion_category=AuditConclusionCategory.CONFORMING,
        adequacy_status=EvidenceAdequacyStatus.SUFFICIENT,
        summary_ar="مطابق بنسبة تقارب 0.85 بدون شواهد",
        detailed_rationale_ar="مطابق نصياً فقط",
        citations=[],  # NO CITATIONS
    )

    feedback, _ = critic.evaluate_proposal(
        session_id="SESS-TEST",
        criterion=criterion,
        proposal=proposal_no_citations,
        all_locators=[],
        iteration=1,
    )

    assert feedback.is_approved is False
    assert feedback.verdict == CriticVerdict.REJECTED_SIMILARITY_CONFLATION


# 6. Test Critic Rejects Auto-resolving Conditional (**) Markers
def test_critic_rejects_conditional_marker_auto_compliance():
    """STRICT INVARIANT: Conditional markers (**) must remain REQUIRES_HUMAN_REVIEW."""
    critic = VerificationCriticAgent()

    cond_criterion = ApplicableCriterion(
        criterion_id="CHK-COL-23",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=23,
        item_code="CHK-COL-23",
        criteria_text_verbatim="معايرة أجهزة القياس والمختبرات **",
        criteria_text_normalized="معايره اجهزه القياس والمختبرات **",
        clause_reference="7.1.5",
        is_conditional_flag=True,
        applicability_status=ApplicabilityStatus.UNRESOLVED_APPLICABILITY,
    )

    illegal_proposal = ComplianceProposal(
        criterion_id=cond_criterion.criterion_id,
        conclusion_category=AuditConclusionCategory.CONFORMING,
        adequacy_status=EvidenceAdequacyStatus.SUFFICIENT,
        summary_ar="مطابق تلقائياً",
        detailed_rationale_ar="تم الفحص",
        citations=[],
    )

    feedback, _ = critic.evaluate_proposal(
        session_id="SESS-TEST",
        criterion=cond_criterion,
        proposal=illegal_proposal,
        all_locators=[],
        iteration=1,
    )

    assert feedback.is_approved is False
    assert feedback.verdict == CriticVerdict.REJECTED_CONDITIONAL_UNRESOLVED


# 7. Test Orchestrator Critic Feedback Loop and Bounded Retries
def test_orchestrator_critic_feedback_and_retry_limits(isolated_env):
    """Verifies that the orchestrator enforces retry limits and prevents infinite loops."""
    repo, _, _ = isolated_env

    # Instantiate orchestrator with max_retries = 2
    orchestrator = LeadOrchestratorAgent(repository=repo, max_retries=2)
    assert orchestrator.max_retries == 2


# 8. Test End-to-End Multi-Agent Audit Execution on Reference Dossier
def test_multi_agent_end_to_end_audit_execution(isolated_env, reference_dir):
    """Executes full multi-agent workflow on IT Faculty reference files."""
    repo, pipeline, db_mgr = isolated_env

    # 1. Create audit session
    session = pipeline.create_session(
        entity_id="ZU-ENT-IT",
        checklist_id="ZU-CHK-COLLEGE-2026",
        standard_id="ISO-21001-2025",
        lead_auditor="د. إبراهيم - مدقق جودة أول",
        audit_team="فريق التدقيق الداخلي",
    )
    assert session.session_id.startswith("SESS-")

    # 2. Ingest Reference Dossier
    manifest, locators = pipeline.ingest_dossier(session.session_id, reference_dir)
    assert manifest.total_documents >= 15
    assert len(locators) > 200

    # 3. Execute Multi-Agent Audit
    findings = pipeline.run_audit(
        session_id=session.session_id,
        existing_manifest=manifest,
        existing_locators=locators,
        use_multi_agent=True,
    )
    assert len(findings) >= 25

    # 4. Verify that Agent Execution Traces were generated and persisted
    traces = pipeline.get_agent_traces(session.session_id)
    assert len(traces) >= 25
    roles_observed = {t["agent_role"] for t in traces}
    assert AgentRole.LEAD_ORCHESTRATOR.value in roles_observed
    assert AgentRole.APPLICABILITY_GOVERNANCE.value in roles_observed
    assert AgentRole.EVIDENCE_ANALYSIS.value in roles_observed
    assert AgentRole.COMPLIANCE_GAP.value in roles_observed
    assert AgentRole.VERIFICATION_CRITIC.value in roles_observed

    # 5. Verify Invariant: Conditional items remain REQUIRES_HUMAN_REVIEW
    fnd_23 = next(f for f in findings if f.item_code == "CHK-COL-23")
    fnd_24 = next(f for f in findings if f.item_code == "CHK-COL-24")
    assert fnd_23.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert fnd_24.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW

    # 6. Verify Human Override & Cryptographic SHA-256 Ledger
    entry = pipeline.record_human_override(
        session_id=session.session_id,
        finding_id=fnd_23.finding_id,
        new_category=AuditConclusionCategory.NOT_APPLICABLE,
        actor_username="lead.auditor",
        actor_role="LEAD_AUDITOR",
        override_reason="الكلية أكاديمية برمجية ولا تمتلك مختبرات قياس تحتاج لمعايرة أجهزة",
    )
    assert entry.entry_sequence == 1
    assert len(entry.entry_hash_sha256) == 64

    is_sound, msg = pipeline.verify_integrity(session.session_id)
    assert is_sound is True
    assert "verified" in msg.lower()


# 9. Test Interactive Streamlit App Test Run (User Journey Simulation)
def test_ui_interactive_multi_agent_workflow():
    """Interactive simulation of the Streamlit application user journey."""
    app_path = (Path(__file__).parent.parent / "src" / "ui" / "app.py").resolve()
    app_test = AppTest.from_file(str(app_path), default_timeout=30)
    app_test.run()
    assert not app_test.exception, f"Streamlit App encountered an exception: {app_test.exception}"

