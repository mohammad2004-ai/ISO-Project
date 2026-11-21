"""Level 1 — Independent Unit & Failure Matrix Tests for All 5 Agents + LocalInferenceEngine."""

import time
from types import SimpleNamespace
from unittest.mock import MagicMock

import pytest

from src.agents.applicability_agent import ApplicabilityGovernanceAgent
from src.agents.compliance_agent import ComplianceGapAnalysisAgent
from src.agents.critic_agent import VerificationCriticAgent
from src.agents.evidence_agent import EvidenceAnalysisCitationAgent
from src.agents.inference.local_engine import (
    AirGapViolationError,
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
    HumanReviewState,
    IntakeExtractionStatus,
)
from src.registry.loader import DeclarativeRegistry


def _make_criterion(
    item_code: str = "HC-8.5.1-01",
    text: str = "توفير خطة سنوية معتمدة للتثقيف الصحي في المركز الصحي",
    clause: str = "8.5.1",
    conditional: bool = False,
    app_status: ApplicabilityStatus = ApplicabilityStatus.APPLICABLE,
    justification: str | None = None,
    rule_id: str | None = None,
) -> ApplicableCriterion:
    return ApplicableCriterion(
        criterion_id=f"CRIT-{item_code}",
        template_id="ZU-CHK-HC-2026",
        sequence_order=1,
        item_code=item_code,
        criteria_text_verbatim=text,
        criteria_text_normalized=normalize_arabic_for_search(text),
        clause_reference=clause,
        is_conditional_flag=conditional,
        applicability_status=app_status,
        applicability_justification=justification,
        applicability_rule_id=rule_id,
    )


def _make_doc_and_locator(
    doc_id: str,
    filename: str,
    text: str,
    *,
    role: DocumentRole = DocumentRole.AUDIT_EVIDENCE,
    intake_status: IntakeExtractionStatus = IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
    page: int = 1,
    para: int = 1,
) -> tuple[DossierDocument, SourceLocator]:
    sha = f"{doc_id.lower().replace('-', '')}".ljust(64, "a")[:64]
    doc = DossierDocument(
        document_id=doc_id,
        original_filename=filename,
        file_path=f"synthetic/{filename}",
        file_hash_sha256=sha,
        file_size_bytes=max(64, len(text.encode("utf-8"))),
        document_role=role,
        intake_status=intake_status,
        page_count=page,
        paragraph_count=1,
    )
    loc = SourceLocator(
        document_id=doc_id,
        original_filename=filename,
        file_hash_sha256=sha,
        page_number=page,
        paragraph_index=para,
        verbatim_text=text,
        normalized_text=normalize_arabic_for_search(text),
    )
    return doc, loc


# ---------------------------------------------------------------------------
# 1. ApplicabilityGovernanceAgent
# ---------------------------------------------------------------------------
def test_applicability_agent_loads_rules_enforces_conditional_exempt_and_error_guards():
    rules = DeclarativeRegistry().get_applicability_rules()
    agent = ApplicabilityGovernanceAgent(applicability_rules=rules)

    # Conditional (**) pending rule stays UNRESOLVED_APPLICABILITY even if initially set APPLICABLE
    cond_crit = _make_criterion(
        item_code="HC-COND-1",
        text="خطط السلامة ومكافحة العدوى **",
        conditional=True,
        app_status=ApplicabilityStatus.APPLICABLE,
    )
    assessed_cond, traces_cond = agent.evaluate_item_with_trace("SESS-APP-1", cond_crit)
    assert assessed_cond is not None
    assert assessed_cond.applicability_status == ApplicabilityStatus.UNRESOLVED_APPLICABILITY
    assert "RULE-INFECT-01" in (assessed_cond.applicability_justification or "")
    assert traces_cond[0].status == AgentStatus.SUCCESS

    # EXEMPT_DOCUMENTED without justification downgrades safely to UNRESOLVED_APPLICABILITY
    unjustified_exempt = _make_criterion(
        item_code="HC-EX-NOJUST",
        app_status=ApplicabilityStatus.EXEMPT_DOCUMENTED,
        justification="   ",
    )
    assessed_ex = agent.assess_item(unjustified_exempt)
    assert assessed_ex.applicability_status == ApplicabilityStatus.UNRESOLVED_APPLICABILITY

    # None / empty text produces explicit ERROR trace cleanly
    null_res, null_traces = agent.evaluate_item_with_trace("SESS-APP-1", None)
    assert null_res is None
    assert null_traces[0].status == AgentStatus.ERROR


# ---------------------------------------------------------------------------
# 2. EvidenceAnalysisCitationAgent
# ---------------------------------------------------------------------------
def test_evidence_agent_filters_non_evidence_deduplicates_bounds_llm_and_traps_errors():
    crit = _make_criterion()
    doc_chk, loc_chk = _make_doc_and_locator(
        "DOC-CHK",
        "checklist.docx",
        crit.criteria_text_verbatim,
        role=DocumentRole.CHECKLIST,
    )
    long_text = (
        "خطة التثقيف الصحي المعتمدة لعام 2026 موقعة من مدير المركز الصحي "
        + "وتتضمن جدول المحاضرات الشهرية والتوعية الوقائية للطلبة والعاملين في الحرم الجامعي "
        + "مع تحديد مواعيد الورش التوعوية حول الصحة العامة ومكافحة العدوى والتعامل مع الحالات الطارئة "
        + "وتوثيق قوائم الحضور والتقييم الدوري لفعالية البرامج التثقيفية ومؤشرات الأداء الفصلية المعتمدة "
        + "وإعداد التقارير الدورية ورفعها إلى وحدة ضمان الجودة بالجامعة للمتابعة المستمرة والتحقق التشغيلي."
    )
    doc_ev1, loc_ev1 = _make_doc_and_locator("DOC-EV1", "health_plan.pdf", long_text, page=1, para=1)
    doc_ev2, loc_ev2 = _make_doc_and_locator("DOC-EV2", "blank_form.docx", "نموذج فارغ للتثقيف الصحي بدون توقيع أو تعبئة _____", page=1, para=2)
    doc_scan, _ = _make_doc_and_locator(
        "DOC-SCAN",
        "scanned_log.pdf",
        "",
        intake_status=IntakeExtractionStatus.OCR_REQUIRED,
    )

    manifest = DossierManifest(
        manifest_id="MAN-EV-1",
        session_id="SESS-EV-1",
        manifest_hash_sha256="b" * 64,
        total_documents=4,
        documents=[doc_chk, doc_ev1, doc_ev2, doc_scan],
    )

    # Hallucinated LLM quote is discarded in favor of exact verbatim locator text
    mock_engine = MagicMock(spec=LocalInferenceEngine)
    mock_engine.model_name = "qwen3:4b-instruct"
    mock_engine.check_health.return_value = SimpleNamespace(is_connected=True, is_model_ready=True)
    mock_engine.generate.return_value = EngineResponse(
        raw_text="اقتباس مختلق غير موجود في الوثيقة إطلاقاً",
        parsed_json=None,
        model_name="qwen3:4b-instruct",
        duration_ms=5.0,
    )

    from src.engine.candidate_retriever import CandidateRetriever
    ev_agent = EvidenceAnalysisCitationAgent(
        candidate_retriever=CandidateRetriever(min_similarity_threshold=0.45),
        inference_engine=mock_engine,
    )
    citations, max_sim, ocr_files, traces = ev_agent.analyze_evidence(
        session_id="SESS-EV-1",
        criterion=crit,
        dossier_manifest=manifest,
        all_locators=[loc_chk, loc_ev1, loc_ev1, loc_ev2],  # Intentional duplicate loc_ev1
    )

    assert max_sim >= 0.45
    assert ocr_files == ["scanned_log.pdf"]
    assert all(c.document_id != "DOC-CHK" for c in citations)
    # Deduplicated identical locator
    assert sum(1 for c in citations if c.document_id == "DOC-EV1") == 1
    ev1_cit = next(c for c in citations if c.document_id == "DOC-EV1")
    assert ev1_cit.exact_match_verified is True
    assert ev1_cit.verbatim_quote == long_text
    assert traces[0].status == AgentStatus.SUCCESS
    assert traces[0].model_name == "RULE_GUARD_NO_LLM"  # LLM returned hallucinated text so was NOT used

    # Invalid None criterion -> ERROR trace, no exception
    bad_cits, bad_sim, _, bad_traces = ev_agent.analyze_evidence("SESS-EV-1", None, manifest, [])
    assert bad_cits == [] and bad_sim == 0.0
    assert bad_traces[0].status == AgentStatus.ERROR


# ---------------------------------------------------------------------------
# 3. ComplianceGapAnalysisAgent
# ---------------------------------------------------------------------------
def test_compliance_agent_blocks_false_conforming_on_drafts_blank_negative_and_conflict():
    crit = _make_criterion()
    agent = ComplianceGapAnalysisAgent(
        inference_engine=LocalInferenceEngine(host="http://127.0.0.1:19991", model_name="qwen3:4b-instruct")
    )

    # A. Blank template must NOT produce CONFORMING even at similarity=0.95
    blank_cit = VerbatimCitation(
        document_id="DOC-BLANK",
        original_filename="template.docx",
        file_hash_sha256="1" * 64,
        page_number=1,
        verbatim_quote="نموذج فارغ لخطة التثقيف الصحي في المركز الصحي _____",
        exact_match_verified=True,
        document_role=DocumentRole.AUDIT_EVIDENCE,
    )
    prop_blank, _ = agent.formulate_proposal("S-COMP", crit, [blank_cit], 0.95, [])
    assert prop_blank.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert prop_blank.adequacy_status == EvidenceAdequacyStatus.INSUFFICIENT

    # B. Unapproved draft must NOT produce CONFORMING
    draft_cit = VerbatimCitation(
        document_id="DOC-DRAFT",
        original_filename="draft_plan.docx",
        file_hash_sha256="2" * 64,
        page_number=1,
        verbatim_quote="مسودة غير معتمدة خطة التثقيف الصحي في المركز الصحي",
        exact_match_verified=True,
        document_role=DocumentRole.AUDIT_EVIDENCE,
    )
    prop_draft, _ = agent.formulate_proposal("S-COMP", crit, [draft_cit], 0.92, [])
    assert prop_draft.conclusion_category != AuditConclusionCategory.CONFORMING

    # C. Negative/deficiency statement must propose POTENTIAL_NONCONFORMITY, not CONFORMING
    neg_cit = VerbatimCitation(
        document_id="DOC-NEG",
        original_filename="memo.pdf",
        file_hash_sha256="3" * 64,
        page_number=1,
        verbatim_quote="لا توجد خطة سنوية للتثقيف الصحي في المركز الصحي للعام الحالي ولم يتم إعدادها",
        exact_match_verified=True,
        document_role=DocumentRole.AUDIT_EVIDENCE,
    )
    prop_neg, _ = agent.formulate_proposal("S-COMP", crit, [neg_cit], 0.90, [])
    assert prop_neg.conclusion_category == AuditConclusionCategory.POTENTIAL_NONCONFORMITY

    # D. Conflicting citations (one approved, one missing/unapproved) -> REQUIRES_HUMAN_REVIEW + conflict note
    pos_cit = VerbatimCitation(
        document_id="DOC-POS",
        original_filename="approved_plan.pdf",
        file_hash_sha256="4" * 64,
        page_number=1,
        verbatim_quote="خطة التثقيف الصحي المعتمدة والموقعة لعام 2026 في المركز الصحي",
        exact_match_verified=True,
        document_role=DocumentRole.AUDIT_EVIDENCE,
    )
    prop_conf, _ = agent.formulate_proposal("S-COMP", crit, [pos_cit, neg_cit], 0.90, [])
    assert prop_conf.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert "تضارب" in (prop_conf.gap_analysis_ar or "")

    # E. Even when a stubbed LLM aggressively returns CONFORMING on a conflicting dossier, hard invariant blocks it
    aggressive_engine = MagicMock(spec=LocalInferenceEngine)
    aggressive_engine.model_name = "qwen3:4b-instruct"
    aggressive_engine.check_health.return_value = SimpleNamespace(is_connected=True, is_model_ready=True)
    aggressive_engine.generate.return_value = EngineResponse(
        raw_text='{"category":"CONFORMING"}',
        parsed_json={
            "category": "CONFORMING",
            "summary_ar": "مطابق بالكامل",
            "detailed_rationale_ar": "مبرر",
            "gap_analysis_ar": "",
        },
        model_name="qwen3:4b-instruct",
        duration_ms=10.0,
    )
    llm_agent = ComplianceGapAnalysisAgent(inference_engine=aggressive_engine)
    prop_blocked, _ = llm_agent.formulate_proposal("S-COMP", crit, [pos_cit, neg_cit], 0.90, [])
    assert prop_blocked.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert "تضارب" in (prop_blocked.gap_analysis_ar or "")

    # F. Null criterion produces explicit ERROR trace
    prop_err, tr_err = agent.formulate_proposal("S-COMP", None, [], 0.0, [])
    assert prop_err.model_name == "AGENT_ERROR_GUARD"
    assert tr_err[0].status == AgentStatus.ERROR


# ---------------------------------------------------------------------------
# 4. VerificationCriticAgent
# ---------------------------------------------------------------------------
def test_critic_agent_enforces_ocr_pending_logical_gap_conflict_and_role_rules():
    critic = VerificationCriticAgent()
    crit = _make_criterion()
    _, loc_pos = _make_doc_and_locator(
        "DOC-P",
        "approved.pdf",
        "خطة التثقيف الصحي المعتمدة لعام 2026 في المركز الصحي",
    )
    _, loc_neg = _make_doc_and_locator(
        "DOC-N",
        "audit_note.pdf",
        "لا توجد خطة للتثقيف الصحي ولم يتم اعتمادها حتى تاريخه",
    )
    _, loc_draft = _make_doc_and_locator(
        "DOC-D",
        "draft.docx",
        "مسودة غير معتمدة خطة التثقيف الصحي",
    )
    _, loc_chk = _make_doc_and_locator(
        "DOC-C",
        "checklist.docx",
        crit.criteria_text_verbatim,
    )

    cit_pos = VerbatimCitation(
        document_id="DOC-P",
        original_filename="approved.pdf",
        file_hash_sha256=loc_pos.file_hash_sha256,
        page_number=1,
        paragraph_index=1,
        verbatim_quote=loc_pos.verbatim_text,
        exact_match_verified=True,
        document_role=DocumentRole.AUDIT_EVIDENCE,
    )
    cit_neg = VerbatimCitation(
        document_id="DOC-N",
        original_filename="audit_note.pdf",
        file_hash_sha256=loc_neg.file_hash_sha256,
        page_number=1,
        paragraph_index=1,
        verbatim_quote=loc_neg.verbatim_text,
        exact_match_verified=True,
        document_role=DocumentRole.AUDIT_EVIDENCE,
    )
    cit_draft = VerbatimCitation(
        document_id="DOC-D",
        original_filename="draft.docx",
        file_hash_sha256=loc_draft.file_hash_sha256,
        page_number=1,
        paragraph_index=1,
        verbatim_quote=loc_draft.verbatim_text,
        exact_match_verified=True,
        document_role=DocumentRole.AUDIT_EVIDENCE,
    )
    cit_chk = VerbatimCitation(
        document_id="DOC-C",
        original_filename="checklist.docx",
        file_hash_sha256=loc_chk.file_hash_sha256,
        page_number=1,
        paragraph_index=1,
        verbatim_quote=loc_chk.verbatim_text,
        exact_match_verified=True,
        document_role=DocumentRole.CHECKLIST,
    )

    # 1. REJECTED_OCR_PENDING_CONFUSION (omits OCR warning while declaring absence)
    p_no_ocr_note = ComplianceProposal(
        criterion_id=crit.criterion_id,
        conclusion_category=AuditConclusionCategory.EVIDENCE_NOT_PROVIDED,
        adequacy_status=EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER,
        summary_ar="لم يتم تقديم أي دليل.",
        detailed_rationale_ar="الملف خالٍ من الشواهد.",
        citations=[],
    )
    fb_ocr, _ = critic.evaluate_proposal("S1", crit, p_no_ocr_note, [], ocr_pending_docs=["scan1.pdf"])
    assert fb_ocr.is_approved is False
    assert fb_ocr.verdict == CriticVerdict.REJECTED_OCR_PENDING_CONFUSION

    # 2. REJECTED_SIMILARITY_CONFLATION on checklist echo claiming CONFORMING
    p_chk = ComplianceProposal(
        criterion_id=crit.criterion_id,
        conclusion_category=AuditConclusionCategory.CONFORMING,
        adequacy_status=EvidenceAdequacyStatus.SUFFICIENT,
        summary_ar="مطابق لأن القائمة تحتوي النص.",
        detailed_rationale_ar="تطابق لفظي.",
        citations=[cit_chk],
    )
    fb_chk, _ = critic.evaluate_proposal("S1", crit, p_chk, [loc_chk])
    assert fb_chk.verdict == CriticVerdict.REJECTED_SIMILARITY_CONFLATION

    # 3. REJECTED_LOGICAL_GAP on conflicting citations claiming CONFORMING
    p_conflict = ComplianceProposal(
        criterion_id=crit.criterion_id,
        conclusion_category=AuditConclusionCategory.CONFORMING,
        adequacy_status=EvidenceAdequacyStatus.SUFFICIENT,
        summary_ar="مطابق.",
        detailed_rationale_ar="تجاهل التعارض.",
        citations=[cit_pos, cit_neg],
    )
    fb_conf, _ = critic.evaluate_proposal("S1", crit, p_conflict, [loc_pos, loc_neg])
    assert fb_conf.verdict == CriticVerdict.REJECTED_LOGICAL_GAP

    # 4. REJECTED_LOGICAL_GAP on unapproved draft claiming CONFORMING
    p_draft = ComplianceProposal(
        criterion_id=crit.criterion_id,
        conclusion_category=AuditConclusionCategory.CONFORMING,
        adequacy_status=EvidenceAdequacyStatus.SUFFICIENT,
        summary_ar="مطابق من المسودة.",
        detailed_rationale_ar="مسودة.",
        citations=[cit_draft],
    )
    fb_draft, _ = critic.evaluate_proposal("S1", crit, p_draft, [loc_draft])
    assert fb_draft.verdict == CriticVerdict.REJECTED_LOGICAL_GAP

    # 5. REJECTED_LOGICAL_GAP on category vs adequacy contradiction
    p_mismatch = ComplianceProposal(
        criterion_id=crit.criterion_id,
        conclusion_category=AuditConclusionCategory.CONFORMING,
        adequacy_status=EvidenceAdequacyStatus.INSUFFICIENT,
        summary_ar="مطابق رغم عدم كفاية الدليل.",
        detailed_rationale_ar="متناقض.",
        citations=[cit_pos],
    )
    fb_mismatch, _ = critic.evaluate_proposal("S1", crit, p_mismatch, [loc_pos])
    assert fb_mismatch.verdict == CriticVerdict.REJECTED_LOGICAL_GAP

    # 6. REJECTED_AGENT_ERROR on None criterion
    fb_null, tr_null = critic.evaluate_proposal("S1", None, p_conflict, [])
    assert fb_null.verdict == CriticVerdict.REJECTED_AGENT_ERROR
    assert tr_null[0].status == AgentStatus.ERROR


# ---------------------------------------------------------------------------
# 5. LeadOrchestratorAgent + LocalInferenceEngine JSON Resilience
# ---------------------------------------------------------------------------
def test_orchestrator_persist_traces_false_isolation_and_failure_boundary(monkeypatch):
    orch = LeadOrchestratorAgent(
        repository=None,
        persist_traces=False,
        inference_engine=LocalInferenceEngine(host="http://127.0.0.1:19991", model_name="qwen3:4b-instruct"),
    )
    entity = EntityProfile(
        entity_id="HEALTH_CENTER",
        name_ar="المركز الصحي",
        name_en="Health Center",
        entity_type=EntityType.HEALTH_FACILITY,
    )
    checklist = ChecklistDefinition(
        checklist_id="ZU-CHK-HC-UNIT",
        title_ar="فحص المركز الصحي",
        version="2026.1",
        applicable_entity_types=[EntityType.HEALTH_FACILITY],
        items=[
            {"sequence_order": 1, "item_code": "HC-1", "criteria_text_verbatim": "خطة التثقيف الصحي المعتمدة", "clause_reference": "8.5.1"},
            {"sequence_order": 2, "item_code": "HC-2", "criteria_text_verbatim": "آلية إدارة معايرة أجهزة الفحص والقياس**", "clause_reference": "7.1.5", "is_conditional_flag": True},
        ],
    )
    doc, loc = _make_doc_and_locator("DOC-OK", "plan.pdf", "خطة التثقيف الصحي المعتمدة 2026")
    manifest = DossierManifest(
        manifest_id="MAN-ORCH",
        session_id="SESS-NO-PERSIST",
        manifest_hash_sha256="c" * 64,
        total_documents=1,
        documents=[doc],
    )

    # Should NOT crash with AttributeError on None repository when persist_traces=False
    findings, traces = orch.execute_audit("SESS-NO-PERSIST", entity, checklist, manifest, [loc])
    assert len(findings) == 2
    assert findings[0].conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert findings[1].conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert any(t.agent_role == AgentRole.LEAD_ORCHESTRATOR for t in traces)

    # Repeated invocation with default thread_id does NOT leak traces across runs
    _, traces_r1 = orch.orchestrate_item("SESS-REP", _make_criterion(item_code="HC-REP"), manifest, [loc])
    time.sleep(0.002)
    _, traces_r2 = orch.orchestrate_item("SESS-REP", _make_criterion(item_code="HC-REP"), manifest, [loc])
    assert len(traces_r1) == len(traces_r2)

    # Fault in one criterion is isolated so batch still returns all items cleanly
    orig_invoke = orch.graph.invoke

    def fail_on_first_invoke(state, config=None):
        if state["criterion"].item_code == "HC-1":
            raise RuntimeError("simulated node crash")
        return orig_invoke(state, config=config)

    monkeypatch.setattr(orch.graph, "invoke", fail_on_first_invoke)
    fault_findings, fault_traces = orch.execute_audit("SESS-FAULT", entity, checklist, manifest, [loc])
    assert len(fault_findings) == 2
    assert fault_findings[0].conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert fault_findings[0].epistemic_breakdown is not None
    assert len(fault_findings[0].epistemic_breakdown.agent_errors) == 1
    assert any(t.status == AgentStatus.ERROR for t in fault_traces)


def test_local_inference_engine_json_extraction_and_error_guards(monkeypatch):
    # Reject invalid scheme / external endpoint
    with pytest.raises(AirGapViolationError):
        LocalInferenceEngine(host="ftp://127.0.0.1:11434")

    # Think tags + markdown code fence + Arabic JSON extraction
    wrapped = '<think>\nreasoning step\n</think>\n```json\n{"category": "OBSERVATION", "summary_ar": "ملاحظة تجريبية"}\n```'
    parsed = LocalInferenceEngine._extract_json_payload(wrapped)
    assert parsed == {"category": "OBSERVATION", "summary_ar": "ملاحظة تجريبية"}

    assert LocalInferenceEngine._extract_json_payload("not json at all") is None


def test_deterministic_fallback_never_produces_conforming_or_varies_by_similarity():
    """Remediation 02 (A & B): High similarity (0.95) must not yield CONFORMING, and 0.95 vs 0.20 must be identical."""
    offline_engine = LocalInferenceEngine(model_name="qwen2.5:3b", host="http://127.0.0.1:19996")
    comp = ComplianceGapAnalysisAgent(inference_engine=offline_engine)

    crit = _make_criterion(text="وجود خطة تدريبية سنوية معتمدة للكوادر الطبية")
    valid_cit = VerbatimCitation(
        document_id="DOC-TRN-01",
        original_filename="training_plan_2026.pdf",
        file_hash_sha256="a" * 64,
        page_number=1,
        verbatim_quote="خطة تدريبية سنوية معتمدة للكوادر الطبية وموقعة لعام 2026.",
        document_role=DocumentRole.AUDIT_EVIDENCE,
        exact_match_verified=True,
    )

    prop_high, traces_high = comp.formulate_proposal("SESS-SIM-HIGH", crit, [valid_cit], 0.95, [])
    prop_low, traces_low = comp.formulate_proposal("SESS-SIM-LOW", crit, [valid_cit], 0.20, [])

    assert prop_high.model_name == "RULE_GUARD_HUMAN_REVIEW_REQUIRED"
    assert prop_high.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert prop_high.adequacy_status != EvidenceAdequacyStatus.SUFFICIENT
    assert prop_high.conclusion_category not in (
        AuditConclusionCategory.CONFORMING,
        AuditConclusionCategory.OBSERVATION,
        AuditConclusionCategory.POTENTIAL_NONCONFORMITY,
    )

    # Similarity independence: identical conclusion, adequacy, and confidence regardless of 0.95 vs 0.20
    assert prop_high.conclusion_category == prop_low.conclusion_category
    assert prop_high.adequacy_status == prop_low.adequacy_status
    assert prop_high.confidence_score == prop_low.confidence_score
    assert prop_high.model_name == prop_low.model_name


def test_content_based_safeguards_preserve_non_proof_and_role_protections():
    """Remediation 02 (C): Checklist templates and reference standards cannot produce CONFORMING."""
    offline_engine = LocalInferenceEngine(model_name="qwen2.5:3b", host="http://127.0.0.1:19996")
    comp = ComplianceGapAnalysisAgent(inference_engine=offline_engine)
    crit = _make_criterion(text="تطبيق معايير السلامة الحيوية")

    for role in (DocumentRole.CHECKLIST, DocumentRole.REFERENCE_STANDARD, DocumentRole.AUDIT_REPORT, DocumentRole.WEBSITE_EVALUATION):
        cit = VerbatimCitation(
            document_id=f"DOC-{role.value}",
            original_filename="ref.pdf",
            file_hash_sha256="d" * 64,
            page_number=1,
            verbatim_quote="تطبيق معايير السلامة الحيوية وفق الدليل المرجعي.",
            document_role=role,
            exact_match_verified=True,
        )
        prop, _ = comp.formulate_proposal(f"SESS-{role.value}", crit, [cit], 0.98, [])
        assert prop.conclusion_category != AuditConclusionCategory.CONFORMING


def test_configured_similarity_threshold_is_enforced_across_retriever_and_agent(monkeypatch):
    """Remediation 02 (D): CandidateRetriever and EvidenceAnalysisCitationAgent honor settings.CANDIDATE_SIMILARITY_THRESHOLD."""
    from config.settings import settings
    from src.engine.candidate_retriever import CandidateRetriever

    # 1. Default retriever uses configured setting (0.65)
    default_retriever = CandidateRetriever()
    assert default_retriever.min_similarity_threshold == settings.CANDIDATE_SIMILARITY_THRESHOLD == 0.65

    # 2. Explicit constructor override takes precedence
    override_retriever = CandidateRetriever(min_similarity_threshold=0.82)
    assert override_retriever.min_similarity_threshold == 0.82

    # 3. Invalid thresholds fail loudly
    for bad in (-0.1, 1.01, float("nan"), float("inf"), True, "0.65"):
        with pytest.raises(ValueError):
            CandidateRetriever(min_similarity_threshold=bad)  # type: ignore[arg-type]

    # 4. Changing settings.CANDIDATE_SIMILARITY_THRESHOLD changes effective retrieval in both retriever & agent
    crit = _make_criterion(text="خطة التثقيف الصحي المعتمدة للمركز الصحي")
    # Overlap ~0.60-0.67: let's use a locator whose token_set_ratio with crit is between 0.50 and 0.85
    doc, loc = _make_doc_and_locator(
        "DOC-THR",
        "partial_plan.pdf",
        "خطة التثقيف السنوية في الجامعة",
    )
    manifest = DossierManifest(
        manifest_id="MAN-THR",
        session_id="SESS-THR",
        manifest_hash_sha256="e" * 64,
        total_documents=1,
        documents=[doc],
    )
    offline_engine = LocalInferenceEngine(model_name="qwen2.5:3b", host="http://127.0.0.1:19996")
    ev_agent = EvidenceAnalysisCitationAgent(inference_engine=offline_engine)

    # With high threshold 0.90 -> candidate excluded
    monkeypatch.setattr(settings, "CANDIDATE_SIMILARITY_THRESHOLD", 0.90)
    locs_high, max_sim, _ = default_retriever.retrieve_candidates(crit, [loc])
    assert locs_high == []
    assert 0.40 <= max_sim < 0.90
    cits_high, _, _, _ = ev_agent.analyze_evidence("SESS-THR-H", crit, manifest, [loc])
    assert cits_high == []

    # With lower threshold 0.50 -> candidate included
    monkeypatch.setattr(settings, "CANDIDATE_SIMILARITY_THRESHOLD", 0.50)
    locs_low, _, _ = default_retriever.retrieve_candidates(crit, [loc])
    assert len(locs_low) == 1
    cits_low, _, _, _ = ev_agent.analyze_evidence("SESS-THR-L", crit, manifest, [loc])
    assert len(cits_low) == 1


