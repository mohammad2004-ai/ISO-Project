import time
from typing import List, Optional, Tuple

from config.logging_config import logger
from src.agents.base_agent import BaseAgent
from src.agents.evidence_signals import assess_citation_signals, detect_conflicting_citations
from src.agents.inference.local_engine import EngineUnavailableError, LocalInferenceEngine
from src.agents.protocols import (
    AgentRole,
    AgentStatus,
    AgentTraceEntry,
    ComplianceProposal,
    CriticFeedback,
    CriticVerdict,
    VerbatimCitation,
    validate_critic_feedback,
)
from src.core.models import ApplicableCriterion
from src.core.state_types import (
    AuditConclusionCategory,
    DocumentRole,
    EvidenceAdequacyStatus,
)


class ComplianceGapAnalysisAgent(BaseAgent):
    """Autonomous agent responsible for evaluating evidence against ISO 21001 / ISO 9001 standard clauses and formulating compliance conclusions with gap analysis.
    
    INVARIANTS:
      1. Similarity Decoupling: Never treats similarity score alone as proof of compliance.
      2. Grounded Reasoning: Rationale must stem exclusively from verified citations.
      3. Critic Receptivity: Adjusts analysis when CriticFeedback is provided.
    """

    def __init__(self, inference_engine: Optional[LocalInferenceEngine] = None):
        super().__init__(
            role=AgentRole.COMPLIANCE_GAP,
            inference_engine=inference_engine,
            allowed_tools=["evaluate_iso_clause", "formulate_gap_rationale"],
        )

    def _build_critic_prompt_block(self, critic_feedback: Optional[CriticFeedback]) -> str:
        """Builds an explicit remediation instruction block when CriticFeedback rejected a prior draft."""
        parsed, err = validate_critic_feedback(critic_feedback)
        if err:
            raise ValueError(err)
        if not parsed or parsed.is_approved:
            return ""
        return (
            "\n\n[تنبيه إلزامي من وكيل النقد والتحقق - يجب تصحيح المسودة السابقة]:\n"
            f"- رمز الرفض: {parsed.verdict.value}\n"
            f"- رقم المحاولة: {parsed.iteration_number}\n"
            f"- سبب الرفض: {parsed.criticism_ar}\n"
            f"- التصحيح المطلوب: {parsed.suggested_correction_ar}\n"
            "التزم حصراً بالاقتباسات الحرفية الموثقة، ولا تصنف البند كـ CONFORMING إذا افتقر إلى دليل تشغيلي مباشر وحرفي."
        )

    def _apply_critic_feedback_remediation(
        self,
        proposal: ComplianceProposal,
        critic_feedback: Optional[CriticFeedback],
    ) -> ComplianceProposal:
        """Enforces hard governance corrections on a proposal when prior CriticFeedback was rejected."""
        parsed, err = validate_critic_feedback(critic_feedback)
        if err:
            return proposal.model_copy(
                update={
                    "conclusion_category": AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
                    "adequacy_status": (
                        EvidenceAdequacyStatus.PARTIAL if proposal.citations else EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER
                    ),
                    "gap_analysis_ar": err,
                    "confidence_score": min(proposal.confidence_score, 0.3),
                    "model_name": "AGENT_ERROR_GUARD",
                }
            )
        critic_feedback = parsed
        if not critic_feedback or critic_feedback.is_approved:
            return proposal

        verdict = critic_feedback.verdict
        corrected_citations = list(proposal.citations)
        corrected_category = proposal.conclusion_category
        corrected_adequacy = proposal.adequacy_status
        remediation_note = (
            f"[تمت إعادة التقييم استجابةً لملاحظة الناقد ({verdict.value})]: "
            f"{critic_feedback.suggested_correction_ar}"
        )

        if verdict == CriticVerdict.REJECTED_CONDITIONAL_UNRESOLVED:
            corrected_category = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
            corrected_adequacy = (
                EvidenceAdequacyStatus.PARTIAL
                if corrected_citations
                else EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER
            )
        elif verdict == CriticVerdict.REJECTED_UNGROUNDED_CITATION:
            corrected_citations = [c for c in corrected_citations if c.exact_match_verified]
            if not corrected_citations or corrected_category == AuditConclusionCategory.CONFORMING:
                corrected_category = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
                corrected_adequacy = (
                    EvidenceAdequacyStatus.PARTIAL
                    if corrected_citations
                    else EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER
                )
        elif verdict == CriticVerdict.REJECTED_SIMILARITY_CONFLATION:
            if not corrected_citations:
                corrected_category = AuditConclusionCategory.EVIDENCE_NOT_PROVIDED
                corrected_adequacy = EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER
            elif corrected_category == AuditConclusionCategory.CONFORMING:
                corrected_category = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
                corrected_adequacy = EvidenceAdequacyStatus.PARTIAL
        elif verdict == CriticVerdict.REJECTED_HISTORICAL_REPORT_CONFUSION:
            only_reports = bool(corrected_citations) and all(
                c.document_role == DocumentRole.AUDIT_REPORT for c in corrected_citations
            )
            if only_reports or corrected_category == AuditConclusionCategory.CONFORMING:
                corrected_category = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
                corrected_adequacy = EvidenceAdequacyStatus.PARTIAL
        elif verdict in (
            CriticVerdict.REJECTED_OCR_PENDING_CONFUSION,
            CriticVerdict.REJECTED_LOGICAL_GAP,
            CriticVerdict.REJECTED_AGENT_ERROR,
        ):
            if (
                verdict == CriticVerdict.REJECTED_AGENT_ERROR
                or corrected_category == AuditConclusionCategory.CONFORMING
                or (
                    verdict == CriticVerdict.REJECTED_OCR_PENDING_CONFUSION
                    and corrected_category == AuditConclusionCategory.VERIFIED_NONCONFORMITY
                )
            ):
                corrected_category = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
                corrected_adequacy = (
                    EvidenceAdequacyStatus.PARTIAL
                    if corrected_citations
                    else EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER
                )
            elif verdict == CriticVerdict.REJECTED_LOGICAL_GAP and corrected_category == AuditConclusionCategory.EVIDENCE_NOT_PROVIDED:
                corrected_adequacy = EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER

        updated_summary = (proposal.summary_ar or "").strip() or critic_feedback.suggested_correction_ar
        if verdict == CriticVerdict.REJECTED_OCR_PENDING_CONFUSION and "OCR" not in updated_summary.upper():
            updated_summary = f"{updated_summary} (تنبيه: توجد ملفات ممسوحة ضوئياً تتطلب OCR).".strip()

        existing_rationale = (proposal.detailed_rationale_ar or "").strip()
        updated_rationale = (
            f"{existing_rationale}\n{remediation_note}".strip()
            if existing_rationale
            else remediation_note
        )
        updated_gap = (
            f"{proposal.gap_analysis_ar}\n{remediation_note}".strip()
            if proposal.gap_analysis_ar
            else critic_feedback.criticism_ar
        )
        return proposal.model_copy(
            update={
                "citations": corrected_citations,
                "conclusion_category": corrected_category,
                "adequacy_status": corrected_adequacy,
                "summary_ar": updated_summary,
                "detailed_rationale_ar": updated_rationale,
                "gap_analysis_ar": updated_gap,
                "confidence_score": min(proposal.confidence_score, 0.7),
            }
        )

    def formulate_proposal(
        self,
        session_id: str,
        criterion: ApplicableCriterion,
        citations: List[VerbatimCitation],
        max_similarity: float,
        ocr_pending_files: List[str],
        critic_feedback: Optional[CriticFeedback] = None,
    ) -> Tuple[ComplianceProposal, List[AgentTraceEntry]]:
        """Synthesizes verified evidence citations into a formal compliance proposal."""
        start_time = time.perf_counter()
        traces: List[AgentTraceEntry] = []
        status = AgentStatus.SUCCESS
        error_note: Optional[str] = None
        used_llm = False

        if criterion is None or not (criterion.criteria_text_verbatim or "").strip():
            duration = (time.perf_counter() - start_time) * 1000.0
            err_msg = "Invalid or empty criterion supplied to ComplianceGapAnalysisAgent."
            crit_id = getattr(criterion, "criterion_id", "UNKNOWN") if criterion else "UNKNOWN"
            proposal = ComplianceProposal(
                criterion_id=crit_id,
                conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
                adequacy_status=EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER,
                summary_ar="تعذر تحليل الامتثال بسبب نقص أو خلل في بيانات المعيار؛ يتطلب مراجعة المدقق البشري.",
                detailed_rationale_ar=err_msg,
                citations=[],
                gap_analysis_ar=err_msg,
                confidence_score=0.0,
                model_name="AGENT_ERROR_GUARD",
            )
            traces.append(
                self.create_trace(
                    session_id=session_id,
                    criterion_id=crit_id,
                    status=AgentStatus.ERROR,
                    input_summary="Invalid/empty criterion",
                    output_summary=err_msg,
                    critic_verdict=CriticVerdict.REJECTED_AGENT_ERROR,
                    critic_notes=err_msg,
                    duration_ms=duration,
                    used_llm=False,
                    model_name_override="AGENT_ERROR_GUARD",
                )
            )
            return proposal, traces

        parsed_feedback, feedback_err = validate_critic_feedback(critic_feedback)
        if feedback_err:
            duration = (time.perf_counter() - start_time) * 1000.0
            proposal = ComplianceProposal(
                criterion_id=criterion.criterion_id,
                conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
                adequacy_status=EvidenceAdequacyStatus.PARTIAL if citations else EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER,
                summary_ar="تم تعليق التقييم التلقائي لوجود خلل في بنية ملاحظات وكيل النقد؛ يتطلب مراجعة المدقق البشري.",
                detailed_rationale_ar=f"خطأ في التحقق من ملاحظات وكيل النقد: {feedback_err}",
                citations=[c for c in citations if c.exact_match_verified],
                gap_analysis_ar=feedback_err,
                confidence_score=0.2,
                model_name="AGENT_ERROR_GUARD",
            )
            traces.append(
                self.create_trace(
                    session_id=session_id,
                    criterion_id=criterion.criterion_id,
                    status=AgentStatus.ERROR,
                    input_summary=f"Criterion: {criterion.item_code}, Invalid critic_feedback",
                    output_summary=f"Blocked unsafe remediation: {feedback_err[:200]}",
                    critic_verdict=CriticVerdict.REJECTED_AGENT_ERROR,
                    critic_notes=feedback_err,
                    duration_ms=duration,
                    used_llm=False,
                    model_name_override="AGENT_ERROR_GUARD",
                )
            )
            return proposal, traces

        critic_feedback = parsed_feedback
        is_retry = critic_feedback is not None and not critic_feedback.is_approved

        # Invariant check: If critic gave feedback, log iteration context and sanitize citations if needed
        working_citations = list(citations)
        if is_retry and critic_feedback is not None:
            logger.info(
                f"[ComplianceAgent] Re-evaluating {criterion.item_code} following Critic Feedback "
                f"({critic_feedback.verdict.value}): {critic_feedback.criticism_ar}"
            )
            if critic_feedback.verdict == CriticVerdict.REJECTED_UNGROUNDED_CITATION:
                working_citations = [c for c in working_citations if c.exact_match_verified]

        # Case A: Zero verified substantive citations
        if not working_citations:
            ocr_warn = (
                f" (تنبيه: يتضمن الملف وثائق ممسوحة ضوئياً تتطلب OCR: {', '.join(ocr_pending_files[:2])})"
                if ocr_pending_files
                else ""
            )
            proposal = ComplianceProposal(
                criterion_id=criterion.criterion_id,
                conclusion_category=AuditConclusionCategory.EVIDENCE_NOT_PROVIDED,
                adequacy_status=EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER,
                summary_ar=f"لم تتوفر وثائق كافية لإثبات تطبيق المعيار ضمن الملف المرفوع رقمياً.{ocr_warn}",
                detailed_rationale_ar=(
                    "لم يتم رصد شواهد تشغيلية كافية ضمن ملف التدقيق لإثبات استيفاء هذا البند. "
                    "تم تصنيف النتيجة كعدم توفر أدلة بالنظام بانتظار التحقق الميداني من المدقق."
                ),
                citations=[],
                confidence_score=0.9,
                model_name="DETERMINISTIC_ABSENCE_RULE",
            )
            proposal = self._apply_critic_feedback_remediation(proposal, critic_feedback)
            duration = (time.perf_counter() - start_time) * 1000.0
            traces.append(
                self.create_trace(
                    session_id=session_id,
                    criterion_id=criterion.criterion_id,
                    status=status,
                    input_summary=(
                        f"Criterion: {criterion.item_code}, 0 citations"
                        + (f", CriticRetry={critic_feedback.verdict.value}" if is_retry and critic_feedback else "")
                    ),
                    output_summary=f"Result: {proposal.conclusion_category.value}",
                    critic_verdict=critic_feedback.verdict if is_retry and critic_feedback else None,
                    critic_notes=critic_feedback.criticism_ar if is_retry and critic_feedback else None,
                    duration_ms=duration,
                    used_llm=False,
                )
            )
            return proposal, traces

        # Case B: Citations exist -> Check document roles & deterministic content signals
        has_direct_evidence = any(
            c.document_role in (DocumentRole.AUDIT_EVIDENCE, DocumentRole.INSTRUCTION_MANUAL)
            for c in working_citations
        )
        has_audit_report = any(c.document_role == DocumentRole.AUDIT_REPORT for c in working_citations)
        has_website_eval = any(c.document_role == DocumentRole.WEBSITE_EVALUATION for c in working_citations)

        direct_citations = [
            c for c in working_citations
            if c.document_role in (DocumentRole.AUDIT_EVIDENCE, DocumentRole.INSTRUCTION_MANUAL)
        ]
        # Focus signal checks on topically relevant direct citations (>= 0.60 similarity when criterion text exists)
        from rapidfuzz import fuzz as _rfuzz
        from src.core.normalization import normalize_arabic_for_search as _norm_ar

        norm_crit = _norm_ar(criterion.criteria_text_verbatim)
        relevant_direct = [
            c for c in direct_citations
            if (_rfuzz.token_set_ratio(norm_crit, _norm_ar(c.verbatim_quote)) / 100.0) >= 0.60
        ] or direct_citations
        direct_signals = [assess_citation_signals(c.verbatim_quote, c.document_role) for c in relevant_direct]
        conflict_msg = detect_conflicting_citations(working_citations, criterion_text=criterion.criteria_text_verbatim)
        all_direct_non_proof = bool(direct_signals) and all(s.blocks_auto_conforming for s in direct_signals)
        has_negative_signal = any(s.is_negative_finding for s in direct_signals)
        signal_notes_list = [s.summary_notes_ar for s in direct_signals if s.summary_notes_ar]
        combined_signal_note = " | ".join(dict.fromkeys(signal_notes_list)) if signal_notes_list else None

        # Attempt Local LLM Reasoning if available
        llm_reasoning_success = False
        proposal = None

        if self.is_llm_available() and has_direct_evidence:
            try:
                critic_block = self._build_critic_prompt_block(critic_feedback)
                system_prompt = (
                    "أنت مدقق جودة داخلي (ISO 21001:2025) في جامعة الزرقاء. "
                    "لا تصنف المسودة غير المعتمدة أو القالب الفارغ أو الخطة المقترحة كـ CONFORMING. "
                    "أعد كائن JSON مقتضباً (جملة واحدة موجزة لكل حقل نصي) بالحقول: "
                    "category (CONFORMING|OBSERVATION|POTENTIAL_NONCONFORMITY|REQUIRES_HUMAN_REVIEW), "
                    "summary_ar, detailed_rationale_ar, gap_analysis_ar."
                    + (" يجب معالجة ملاحظات وكيل النقد بالكامل." if critic_block else "")
                )
                evidence_text = "\n".join(
                    f"- من وثيقة ({c.original_filename} صفحة {c.page_number}): \"{c.verbatim_quote}\""
                    for c in working_citations[:3]
                )
                warnings_block = ""
                if conflict_msg:
                    warnings_block += f"\n- تنبيه تضارب أدلة: {conflict_msg}"
                if combined_signal_note:
                    warnings_block += f"\n- ملاحظات جودة الوثائق: {combined_signal_note}"
                if ocr_pending_files:
                    warnings_block += f"\n- ملفات تتطلب OCR: {', '.join(ocr_pending_files[:3])}"

                prompt = (
                    f"معيار التدقيق: [{criterion.item_code}] {criterion.criteria_text_verbatim}\n"
                    f"البند المرجعي: {criterion.clause_reference}\n"
                    f"الأدلة المستخرجة حرفياً:\n{evidence_text}\n"
                    f"{warnings_block}\n\n"
                    "قيم مدى كفاية هذا الدليل لتحقيق المعيار واذكر مبرراتك وفجوات التطبيق إن وجدت."
                    f"{critic_block}"
                )
                resp = self._call_local_llm(
                    prompt=prompt,
                    system_prompt=system_prompt,
                    format_json=True,
                    num_predict=350,
                )
                if resp.parsed_json and isinstance(resp.parsed_json, dict):
                    cat_str = str(resp.parsed_json.get("category", "OBSERVATION")).upper().strip()
                    if cat_str in AuditConclusionCategory.__members__:
                        cat = AuditConclusionCategory[cat_str]
                    else:
                        cat = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
                        error_note = f"LLM returned unrecognized category {cat_str!r}; escalated to REQUIRES_HUMAN_REVIEW."

                    gap_text = resp.parsed_json.get("gap_analysis_ar")
                    summary_text = str(resp.parsed_json.get("summary_ar") or "").strip() or "تحليل استشاري للأدلة المستخرجة عبر النموذج المحلي"
                    rationale_text = str(resp.parsed_json.get("detailed_rationale_ar") or "").strip() or summary_text

                    # Hard institutional safety invariants over LLM output
                    if cat == AuditConclusionCategory.CONFORMING and (conflict_msg or all_direct_non_proof):
                        cat = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
                        guard_reason = conflict_msg or combined_signal_note or "الأدلة المرفوعة مسودة أو قالب غير كافٍ لإثبات المطابقة"
                        gap_text = f"{gap_text}\n[قيد حوكمة]: {guard_reason}".strip() if gap_text else f"[قيد حوكمة]: {guard_reason}"

                    proposal = ComplianceProposal(
                        criterion_id=criterion.criterion_id,
                        conclusion_category=cat,
                        adequacy_status=EvidenceAdequacyStatus.SUFFICIENT if cat == AuditConclusionCategory.CONFORMING else EvidenceAdequacyStatus.PARTIAL,
                        summary_ar=summary_text,
                        detailed_rationale_ar=rationale_text,
                        citations=working_citations,
                        gap_analysis_ar=gap_text,
                        confidence_score=0.85 if cat == AuditConclusionCategory.CONFORMING else 0.72,
                        model_name=self.engine.model_name,
                    )
                    llm_reasoning_success = True
                    used_llm = True
                else:
                    status = AgentStatus.DEGRADED_NO_LLM
                    error_note = "Local LLM returned non-JSON or unparseable payload; deterministic rule guard applied."
                    logger.warning(f"[ComplianceAgent] {error_note} (item={criterion.item_code})")
            except EngineUnavailableError:
                status = AgentStatus.DEGRADED_NO_LLM
                error_note = "Local LLM unavailable; deterministic rule guard applied."
                logger.warning(f"[ComplianceAgent] LLM unavailable for {criterion.item_code}, falling back to rule guard.")
            except Exception as exc:
                status = AgentStatus.ERROR
                error_note = f"Compliance LLM agent failure: {exc}"
                logger.error(f"[ComplianceAgent] Unexpected failure for {criterion.item_code}: {exc}")

        # Safe handling for unexpected non-availability agent errors
        if not llm_reasoning_success and status == AgentStatus.ERROR:
            proposal = ComplianceProposal(
                criterion_id=criterion.criterion_id,
                conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
                adequacy_status=EvidenceAdequacyStatus.PARTIAL,
                summary_ar="تعذر إتمام تحليل الامتثال بسبب خطأ فني في وكيل التحليل؛ يتطلب مراجعة المدقق البشري.",
                detailed_rationale_ar=error_note or "خطأ غير متوقع في وكيل تحليل الامتثال.",
                citations=working_citations,
                gap_analysis_ar=error_note,
                confidence_score=0.25,
                model_name="AGENT_ERROR_GUARD",
            )
        # Deterministic Rule Guard (when LLM offline / degraded or roles require caution)
        elif not llm_reasoning_success:
            if has_audit_report and not has_direct_evidence:
                proposal = ComplianceProposal(
                    criterion_id=criterion.criterion_id,
                    conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
                    adequacy_status=EvidenceAdequacyStatus.PARTIAL,
                    summary_ar=f"عُثر على إشارة في تقرير تدقيق سابق (أصل مرجعي للاسترشاد) بنسبة تقارب ({max_similarity:.2f}).",
                    detailed_rationale_ar="تقارير التدقيق التاريخية هي أصول للاسترشاد ولا تُعد دليلاً تشغيلياً تلقائياً؛ يتطلب مراجعة وقرار المدقق.",
                    citations=working_citations,
                    confidence_score=0.7,
                    model_name="RULE_GUARD_HISTORICAL_REPORT",
                )
            elif has_website_eval and not has_direct_evidence:
                proposal = ComplianceProposal(
                    criterion_id=criterion.criterion_id,
                    conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
                    adequacy_status=EvidenceAdequacyStatus.PARTIAL,
                    summary_ar=f"عُثر على قرائن في نموذج تقييم الموقع الإلكتروني ({max_similarity:.2f}).",
                    detailed_rationale_ar="تقييم الموقع يثبت النشر الإلكتروني ولا يُغني عن الوثائق التشغيلية المعتمدة؛ يتطلب قرار المدقق.",
                    citations=working_citations,
                    confidence_score=0.7,
                    model_name="RULE_GUARD_WEBSITE_EVAL",
                )
            elif conflict_msg:
                proposal = ComplianceProposal(
                    criterion_id=criterion.criterion_id,
                    conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
                    adequacy_status=EvidenceAdequacyStatus.PARTIAL,
                    summary_ar=f"رُصد تضارب بين الوثائق المرفوعة حول تطبيق المعيار؛ يتطلب مراجعة المدقق البشري.",
                    detailed_rationale_ar=conflict_msg,
                    citations=working_citations,
                    gap_analysis_ar=conflict_msg,
                    confidence_score=0.55,
                    model_name="RULE_GUARD_CONFLICTING_EVIDENCE",
                )
            elif has_direct_evidence and all_direct_non_proof and has_negative_signal:
                proposal = ComplianceProposal(
                    criterion_id=criterion.criterion_id,
                    conclusion_category=AuditConclusionCategory.POTENTIAL_NONCONFORMITY,
                    adequacy_status=EvidenceAdequacyStatus.INSUFFICIENT,
                    summary_ar=f"النصوص المستخرجة تشير إلى عدم تطبيق أو نقص في متطلبات المعيار ({combined_signal_note or 'نقص دليل'}).",
                    detailed_rationale_ar="الوثائق المرفوعة تصرّح بغياب التطبيق أو عدم اكتمال الدليل ولا تثبت المطابقة.",
                    citations=working_citations,
                    gap_analysis_ar=combined_signal_note,
                    confidence_score=0.7,
                    model_name="RULE_GUARD_NEGATIVE_EVIDENCE",
                )
            elif has_direct_evidence and all_direct_non_proof:
                proposal = ComplianceProposal(
                    criterion_id=criterion.criterion_id,
                    conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
                    adequacy_status=EvidenceAdequacyStatus.INSUFFICIENT,
                    summary_ar=f"الوثيقة المرفوعة ليست دليلاً تشغيلياً معتمداً ({combined_signal_note or 'مسودة/قالب/مقترح'})؛ يتطلب مراجعة المدقق.",
                    detailed_rationale_ar="النموذج الفارغ أو المسودة غير المعتمدة أو الخطة المقترحة أو التصريح العام لا يثبت الامتثال التلقائي.",
                    citations=working_citations,
                    gap_analysis_ar=combined_signal_note,
                    confidence_score=0.6,
                    model_name="RULE_GUARD_UNVERIFIED_DRAFT_OR_TEMPLATE",
                )
            elif has_direct_evidence and max_similarity >= 0.75:
                proposal = ComplianceProposal(
                    criterion_id=criterion.criterion_id,
                    conclusion_category=AuditConclusionCategory.CONFORMING,
                    adequacy_status=EvidenceAdequacyStatus.SUFFICIENT,
                    summary_ar=f"تم رصد قرائن وثائقية تدعم المعيار في المستندات التشغيلية بنسبة تقارب ({max_similarity:.2f}).",
                    detailed_rationale_ar="الشواهد المرفوعة تتطابق مع المتطلبات المحددة للبند وتوفر إثباتاً تشغيلياً أولياً يخضع لاعتماد المدقق.",
                    citations=working_citations,
                    confidence_score=0.8,
                    model_name="RULE_GUARD_DIRECT_EVIDENCE_HIGH",
                )
            elif has_direct_evidence and max_similarity >= 0.50:
                proposal = ComplianceProposal(
                    criterion_id=criterion.criterion_id,
                    conclusion_category=AuditConclusionCategory.OBSERVATION,
                    adequacy_status=EvidenceAdequacyStatus.PARTIAL,
                    summary_ar=f"تم رصد أدلة جزئية بنسبة تقارب ({max_similarity:.2f}). يُقترح تسجيلها كملاحظة تحسين.",
                    detailed_rationale_ar="توجد أدلة جزئية ولكنها قد لا تغطي كافة متطلبات البند التنفيذي؛ يتطلب التحقق الميداني.",
                    citations=working_citations,
                    confidence_score=0.65,
                    model_name="RULE_GUARD_DIRECT_EVIDENCE_PARTIAL",
                )
            else:
                proposal = ComplianceProposal(
                    criterion_id=criterion.criterion_id,
                    conclusion_category=AuditConclusionCategory.POTENTIAL_NONCONFORMITY,
                    adequacy_status=EvidenceAdequacyStatus.INSUFFICIENT,
                    summary_ar=f"الأدلة المرفوعة ضعيفة المطابقة نصياً ({max_similarity:.2f}). عدم مطابقة محتملة.",
                    detailed_rationale_ar="الأدلة المسترجعة لا تقدم ما يثبت تطبيق متطلبات البند.",
                    citations=working_citations,
                    confidence_score=0.6,
                    model_name="RULE_GUARD_WEAK_EVIDENCE",
                )

        proposal = self._apply_critic_feedback_remediation(proposal, critic_feedback)

        duration = (time.perf_counter() - start_time) * 1000.0
        combined_notes = " | ".join(
            part for part in [
                error_note,
                critic_feedback.criticism_ar if is_retry and critic_feedback else None,
            ] if part
        ) or None
        traces.append(
            self.create_trace(
                session_id=session_id,
                criterion_id=criterion.criterion_id,
                status=status,
                input_summary=(
                    f"Criterion: {criterion.item_code}, Citations: {len(working_citations)}, Model: {proposal.model_name}"
                    + (f", CriticRetry={critic_feedback.verdict.value}" if is_retry and critic_feedback else "")
                ),
                output_summary=f"Conclusion: {proposal.conclusion_category.value}, Confidence: {proposal.confidence_score}",
                critic_verdict=critic_feedback.verdict if is_retry and critic_feedback else None,
                critic_notes=combined_notes,
                duration_ms=duration,
                used_llm=used_llm,
            )
        )
        return proposal, traces
