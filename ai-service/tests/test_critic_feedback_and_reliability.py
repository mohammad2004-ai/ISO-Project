"""Regression tests for critic_feedback contracts, error propagation, epistemic separation, and model attribution."""

from unittest.mock import MagicMock

import pytest
from pydantic import ValidationError

from src.agents.audit_graph import AuditGraphBuilder
from src.agents.compliance_agent import ComplianceGapAnalysisAgent
from src.agents.critic_agent import VerificationCriticAgent
from src.agents.inference.local_engine import EngineResponse, LocalInferenceEngine
from src.agents.orchestrator import LeadOrchestratorAgent
from src.agents.protocols import (
    AgentRole,
    AgentStatus,
    ComplianceProposal,
    CriticFeedback,
    CriticVerdict,
    VerbatimCitation,
    validate_critic_feedback,
)
from src.core.models import ApplicableCriterion, DossierDocument, DossierManifest, SourceLocator
from src.core.normalization import normalize_arabic_for_search
from src.core.state_types import (
    ApplicabilityStatus,
    AuditConclusionCategory,
    DocumentRole,
    EvidenceAdequacyStatus,
    HumanReviewState,
    IntakeExtractionStatus,
)
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository


def _sample_criterion(item_code: str = "CHK-1", conditional: bool = False) -> ApplicableCriterion:
    text = "وجود خطة استراتيجية موثقة للكلية" + (" (**)" if conditional else "")
    return ApplicableCriterion(
        criterion_id=f"CRIT-{item_code}",
        template_id="TPL-TEST",
        sequence_order=1,
        item_code=item_code,
        criteria_text_verbatim=text,
        criteria_text_normalized=normalize_arabic_for_search(text),
        clause_reference="ISO21001:4.1",
        applicability_status=(
            ApplicabilityStatus.UNRESOLVED_APPLICABILITY if conditional else ApplicabilityStatus.APPLICABLE
        ),
        is_conditional_flag=conditional,
    )


def _sample_manifest_and_locator(text: str = "اعتمد مجلس الكلية الخطة الاستراتيجية المحدثة للأعوام 2025-2029."):
    doc_hash = "b" * 64
    doc = DossierDocument(
        document_id="DOC-STRAT",
        session_id="SESS-CRITIC-TEST",
        file_path="evidence/plan.pdf",
        relative_path="plan.pdf",
        original_filename="plan.pdf",
        file_type="PDF",
        file_size_bytes=512,
        file_hash_sha256=doc_hash,
        intake_status=IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
        document_role=DocumentRole.AUDIT_EVIDENCE,
    )
    manifest = DossierManifest(
        manifest_id="MAN-TEST",
        session_id="SESS-CRITIC-TEST",
        total_documents=1,
        manifest_hash_sha256="c" * 64,
        documents=[doc],
    )
    loc = SourceLocator(
        document_id="DOC-STRAT",
        original_filename="plan.pdf",
        file_hash_sha256=doc_hash,
        page_number=2,
        paragraph_index=1,
        verbatim_text=text,
        normalized_text=normalize_arabic_for_search(text),
    )
    return manifest, [loc]


def test_critic_feedback_rejects_contradictory_and_invalid_models():
    with pytest.raises(ValidationError):
        CriticFeedback(
            verdict=CriticVerdict.APPROVED,
            is_approved=False,
            criticism_ar="متناقض",
            suggested_correction_ar="تصحيح",
            target_agent=AgentRole.COMPLIANCE_GAP,
        )

    with pytest.raises(ValidationError):
        CriticFeedback(
            verdict=CriticVerdict.REJECTED_LOGICAL_GAP,
            is_approved=True,
            criticism_ar="متناقض",
            suggested_correction_ar="تصحيح",
            target_agent=AgentRole.COMPLIANCE_GAP,
        )

    with pytest.raises(ValidationError):
        CriticFeedback(
            verdict=CriticVerdict.APPROVED,
            is_approved=True,
            criticism_ar="   ",
            suggested_correction_ar="لا يوجد",
            target_agent=AgentRole.LEAD_ORCHESTRATOR,
            iteration_number=0,
        )


def test_validate_critic_feedback_handles_malformed_dict_and_mutated_construct():
    assert validate_critic_feedback(None) == (None, None)

    valid_dict = {
        "verdict": "REJECTED_LOGICAL_GAP",
        "is_approved": False,
        "criticism_ar": "فجوة في التقييم",
        "suggested_correction_ar": "إعادة التقييم",
        "target_agent": "COMPLIANCE_GAP",
        "iteration_number": 1,
    }
    parsed, err = validate_critic_feedback(valid_dict)
    assert err is None
    assert isinstance(parsed, CriticFeedback)
    assert parsed.verdict == CriticVerdict.REJECTED_LOGICAL_GAP

    # Malformed scalar
    parsed_bad, err_bad = validate_critic_feedback("not-a-feedback")
    assert parsed_bad is None
    assert err_bad is not None

    # Dict missing fields
    parsed_missing, err_missing = validate_critic_feedback({"verdict": "APPROVED"})
    assert parsed_missing is None
    assert err_missing is not None

    # Bypassed via model_construct
    contradictory = CriticFeedback.model_construct(
        verdict=CriticVerdict.REJECTED_UNGROUNDED_CITATION,
        is_approved=True,
        criticism_ar="تم التلاعب",
        suggested_correction_ar="رفض",
        target_agent=AgentRole.EVIDENCE_ANALYSIS,
        iteration_number=1,
    )
    parsed_mut, err_mut = validate_critic_feedback(contradictory)
    assert parsed_mut is None
    assert err_mut is not None


def test_critic_blocks_empty_quote_and_hash_mismatch():
    critic = VerificationCriticAgent()
    crit = _sample_criterion()
    _, locs = _sample_manifest_and_locator()
    loc = locs[0]

    # Empty string previously passed `"" in loc.verbatim_text`
    empty_cit = VerbatimCitation(
        document_id=loc.document_id,
        original_filename=loc.original_filename,
        file_hash_sha256=loc.file_hash_sha256,
        page_number=loc.page_number,
        paragraph_index=loc.paragraph_index,
        verbatim_quote="   ",
        exact_match_verified=True,
        document_role=DocumentRole.AUDIT_EVIDENCE,
    )
    prop_empty = ComplianceProposal(
        criterion_id=crit.criterion_id,
        conclusion_category=AuditConclusionCategory.CONFORMING,
        adequacy_status=EvidenceAdequacyStatus.SUFFICIENT,
        summary_ar="ملخص",
        detailed_rationale_ar="مبرر",
        citations=[empty_cit],
    )
    fb_empty, _ = critic.evaluate_proposal("S1", crit, prop_empty, locs)
    assert fb_empty.is_approved is False
    assert fb_empty.verdict == CriticVerdict.REJECTED_UNGROUNDED_CITATION
    assert fb_empty.target_agent == AgentRole.EVIDENCE_ANALYSIS

    # Hash mismatch must also fail verification
    bad_hash_cit = VerbatimCitation(
        document_id=loc.document_id,
        original_filename=loc.original_filename,
        file_hash_sha256="f" * 64,
        page_number=loc.page_number,
        paragraph_index=loc.paragraph_index,
        verbatim_quote=loc.verbatim_text,
        exact_match_verified=True,
        document_role=DocumentRole.AUDIT_EVIDENCE,
    )
    prop_bad_hash = prop_empty.model_copy(update={"citations": [bad_hash_cit]})
    fb_hash, _ = critic.evaluate_proposal("S1", crit, prop_bad_hash, locs)
    assert fb_hash.is_approved is False
    assert fb_hash.verdict == CriticVerdict.REJECTED_UNGROUNDED_CITATION


def test_critic_handles_none_proposal_with_error_trace():
    critic = VerificationCriticAgent()
    crit = _sample_criterion()
    fb, traces = critic.evaluate_proposal("S1", crit, None, [])
    assert fb.is_approved is False
    assert fb.verdict == CriticVerdict.REJECTED_AGENT_ERROR
    assert traces[0].status == AgentStatus.ERROR
    assert traces[0].model_name == "RULE_GUARD_NO_LLM"


def test_langgraph_routes_evidence_target_feedback_back_to_evidence_node(tmp_path):
    db_mgr = DatabaseManager(db_path=tmp_path / "route_ev.db")
    repo = AuditRepository(manager=db_mgr)
    builder = AuditGraphBuilder(repository=repo, max_retries=2)
    crit = _sample_criterion()
    manifest, locs = _sample_manifest_and_locator(
        text="وجود خطة استراتيجية موثقة للكلية ومعتمدة للأعوام 2025-2029."
    )

    call_counts = {"evidence": 0, "critic": 0}
    orig_evidence = builder.evidence_agent.analyze_evidence
    orig_critic = builder.critic_agent.evaluate_proposal

    def wrapped_evidence(**kwargs):
        call_counts["evidence"] += 1
        return orig_evidence(**kwargs)

    def wrapped_critic(**kwargs):
        call_counts["critic"] += 1
        if call_counts["critic"] == 1:
            fb = CriticFeedback(
                verdict=CriticVerdict.REJECTED_UNGROUNDED_CITATION,
                is_approved=False,
                criticism_ar="يجب إعادة التحقق من الاستشهادات في وكيل الأدلة.",
                suggested_correction_ar="إعادة سحب النص الحرفي بدقة.",
                target_agent=AgentRole.EVIDENCE_ANALYSIS,
                iteration_number=1,
            )
            return fb, [
                builder.critic_agent.create_trace(
                    session_id=kwargs["session_id"],
                    criterion_id=crit.criterion_id,
                    status=AgentStatus.RETRY_REQUESTED,
                    input_summary="iter 1 mock ungrounded",
                    output_summary="rejected -> EVIDENCE_ANALYSIS",
                    duration_ms=1.0,
                    critic_verdict=fb.verdict,
                    critic_notes=fb.criticism_ar,
                    used_llm=False,
                )
            ]
        return orig_critic(**kwargs)

    builder.evidence_agent.analyze_evidence = wrapped_evidence
    builder.critic_agent.evaluate_proposal = wrapped_critic
    graph = builder.compile()

    result = graph.invoke(
        {
            "session_id": "SESS-EV-ROUTE",
            "criterion": crit,
            "dossier_manifest": manifest,
            "all_locators": locs,
            "critic_feedback_history": [],
            "agent_errors": [],
            "retry_count": 0,
            "max_retries": 2,
            "traces": [],
        },
        config={"configurable": {"thread_id": "TH-EV-ROUTE"}},
    )
    assert call_counts["evidence"] == 2
    assert call_counts["critic"] == 2
    assert len(result["critic_feedback_history"]) == 2
    assert result["critic_feedback"].is_approved is True
    assert result["finding"].advisory_only is True
    assert result["finding"].review_state == HumanReviewState.PROPOSED_BY_SYSTEM


def test_langgraph_escalates_on_repeated_identical_critic_rejection(tmp_path):
    db_mgr = DatabaseManager(db_path=tmp_path / "repeat_esc.db")
    repo = AuditRepository(manager=db_mgr)
    builder = AuditGraphBuilder(repository=repo, max_retries=5)
    crit = _sample_criterion()
    manifest, locs = _sample_manifest_and_locator(
        text="وجود خطة استراتيجية موثقة للكلية ومعتمدة للأعوام 2025-2029."
    )

    critic_calls = {"n": 0}

    def always_same_rejection(**kwargs):
        critic_calls["n"] += 1
        fb = CriticFeedback(
            verdict=CriticVerdict.REJECTED_SIMILARITY_CONFLATION,
            is_approved=False,
            criticism_ar="تكرار الخلط بين التشابه والدليل.",
            suggested_correction_ar="خفض التصنيف.",
            target_agent=AgentRole.COMPLIANCE_GAP,
            iteration_number=kwargs.get("iteration", 1),
        )
        return fb, [
            builder.critic_agent.create_trace(
                session_id=kwargs["session_id"],
                criterion_id=crit.criterion_id,
                status=AgentStatus.RETRY_REQUESTED,
                input_summary="repeat test",
                output_summary="rejected repeat",
                duration_ms=1.0,
                critic_verdict=fb.verdict,
                critic_notes=fb.criticism_ar,
                used_llm=False,
            )
        ]

    builder.critic_agent.evaluate_proposal = always_same_rejection
    graph = builder.compile()
    result = graph.invoke(
        {
            "session_id": "SESS-REPEAT",
            "criterion": crit,
            "dossier_manifest": manifest,
            "all_locators": locs,
            "critic_feedback_history": [],
            "agent_errors": [],
            "retry_count": 0,
            "max_retries": 5,
            "traces": [],
        },
        config={"configurable": {"thread_id": "TH-REPEAT"}},
    )
    # Escalates after detecting consecutive identical rejection at iter 2 instead of spinning 5 times
    assert critic_calls["n"] == 2
    assert result["human_review_required"] is True
    assert result["finding"].conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert result["finding"].review_state == HumanReviewState.PROPOSED_BY_SYSTEM


def test_malformed_critic_feedback_causes_explicit_agent_error_and_escalation():
    comp = ComplianceGapAnalysisAgent()
    crit = _sample_criterion()
    bad_fb = CriticFeedback.model_construct(
        verdict=CriticVerdict.APPROVED,
        is_approved=False,
        criticism_ar="متناقض",
        suggested_correction_ar="تصحيح",
        target_agent=AgentRole.COMPLIANCE_GAP,
        iteration_number=1,
    )
    proposal, traces = comp.formulate_proposal(
        session_id="S-BAD",
        criterion=crit,
        citations=[],
        max_similarity=0.0,
        ocr_pending_files=[],
        critic_feedback=bad_fb,
    )
    assert proposal.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert proposal.model_name == "AGENT_ERROR_GUARD"
    assert traces[0].status == AgentStatus.ERROR
    assert traces[0].critic_verdict == CriticVerdict.REJECTED_AGENT_ERROR


def test_truthful_model_attribution_and_failed_llm_error_handling():
    mock_engine = MagicMock(spec=LocalInferenceEngine)
    mock_engine.model_name = "qwen2.5:3b"
    mock_engine.check_health.return_value = MagicMock(is_connected=True, is_model_ready=True)

    comp = ComplianceGapAnalysisAgent(inference_engine=mock_engine)
    crit = _sample_criterion()
    _, locs = _sample_manifest_and_locator()
    loc = locs[0]
    cit = VerbatimCitation(
        document_id=loc.document_id,
        original_filename=loc.original_filename,
        file_hash_sha256=loc.file_hash_sha256,
        page_number=loc.page_number,
        paragraph_index=loc.paragraph_index,
        verbatim_quote=loc.verbatim_text,
        exact_match_verified=True,
        document_role=DocumentRole.AUDIT_EVIDENCE,
    )

    # 1) Deterministic absence rule when LLM is online MUST NOT claim qwen2.5:3b in trace
    prop_zero, traces_zero = comp.formulate_proposal("S1", crit, [], 0.0, [])
    assert prop_zero.model_name == "DETERMINISTIC_ABSENCE_RULE"
    assert traces_zero[0].model_name == "RULE_GUARD_NO_LLM"

    # 2) Malformed JSON from LLM -> DEGRADED_NO_LLM, RULE_GUARD_NO_LLM trace (never claims LLM model)
    mock_engine.generate.return_value = EngineResponse(
        model_name="qwen2.5:3b",
        raw_text="NOT JSON AT ALL",
        parsed_json=None,
        duration_ms=10.0,
    )
    prop_bad_json, traces_bad_json = comp.formulate_proposal("S2", crit, [cit], 0.9, [])
    assert traces_bad_json[0].status == AgentStatus.DEGRADED_NO_LLM
    assert traces_bad_json[0].model_name == "RULE_GUARD_NO_LLM"
    assert prop_bad_json.model_name.startswith("RULE_GUARD")

    # 3) Unexpected LLM runtime exception -> AgentStatus.ERROR + REQUIRES_HUMAN_REVIEW (never masked as CONFORMING/SUCCESS)
    mock_engine.generate.side_effect = RuntimeError("corrupted tensor stream")
    prop_err, traces_err = comp.formulate_proposal("S3", crit, [cit], 0.9, [])
    assert traces_err[0].status == AgentStatus.ERROR
    assert traces_err[0].model_name == "RULE_GUARD_NO_LLM"
    assert prop_err.model_name == "AGENT_ERROR_GUARD"
    assert prop_err.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert "corrupted tensor stream" in (traces_err[0].critic_notes or "")


def test_epistemic_separation_and_advisory_invariants(tmp_path):
    db_mgr = DatabaseManager(db_path=tmp_path / "epistemic.db")
    repo = AuditRepository(manager=db_mgr)
    offline_engine = LocalInferenceEngine(model_name="qwen2.5:3b", host="http://127.0.0.1:19996")
    orch = LeadOrchestratorAgent(repository=repo, inference_engine=offline_engine)

    crit = _sample_criterion()
    manifest, locs = _sample_manifest_and_locator(
        text="وجود خطة استراتيجية موثقة للكلية ومعتمدة للأعوام 2025-2029."
    )
    finding, _ = orch.orchestrate_item(
        session_id="SESS-EPIS",
        criterion=crit,
        dossier_manifest=manifest,
        all_locators=locs,
    )
    assert finding.advisory_only is True
    assert finding.review_state == HumanReviewState.PROPOSED_BY_SYSTEM
    assert finding.epistemic_breakdown is not None
    assert len(finding.epistemic_breakdown.verified_facts) == 1
    assert "plan.pdf" in finding.epistemic_breakdown.verified_facts[0]
    assert locs[0].file_hash_sha256[:12] in finding.epistemic_breakdown.verified_facts[0]
    assert len(finding.epistemic_breakdown.uncertainties) >= 1
    assert len(finding.epistemic_breakdown.agent_errors) >= 1  # FK error reported honestly (session not pre-saved)

