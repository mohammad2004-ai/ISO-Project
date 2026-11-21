import time
from typing import Any, List, Optional, Tuple

from config.logging_config import logger
from src.agents.base_agent import BaseAgent
from src.agents.evidence_signals import assess_citation_signals, detect_conflicting_citations
from src.agents.inference.local_engine import LocalInferenceEngine
from src.agents.protocols import (
    AgentRole,
    AgentStatus,
    AgentTraceEntry,
    ComplianceProposal,
    CriticFeedback,
    CriticVerdict,
    validate_critic_feedback,
)
from src.core.models import ApplicableCriterion, SourceLocator
from src.core.state_types import (
    ApplicabilityStatus,
    AuditConclusionCategory,
    DocumentRole,
    EvidenceAdequacyStatus,
)


class VerificationCriticAgent(BaseAgent):
    """Adversarial and audit-integrity verification agent.
    
    RESPONSIBILITY:
      Acts as an uncompromising Quality Assurance and Anti-Hallucination auditor.
      Validates every proposal against strict empirical standards before approving.
    
    STRICT VERIFICATION CRITERIA:
      1. Verbatim Quotation: Every single quote MUST match character-for-character and hash in the source locator.
      2. Decoupled Similarity: Rejects compliance claims based solely on similarity scores without evidence.
      3. Conditional Governance: Rejects any attempt to resolve conditional (**) items without approval.
      4. Historical Audit Reports: Rejects treating past audit reports as ground-truth compliance.
      5. Scanned Document Caveat: Ensures OCR-pending files are flagged and not dismissed as absent evidence.
      6. Feedback Continuity: Detects malformed/contradictory feedback or repeated identical rejections.
    """

    def __init__(
        self,
        inference_engine: Optional[LocalInferenceEngine] = None,
        cancellation: Optional[Any] = None,
    ):
        super().__init__(
            role=AgentRole.VERIFICATION_CRITIC,
            inference_engine=inference_engine,
            allowed_tools=[
                "verify_verbatim_grounding",
                "audit_integrity_rules",
                "enforce_non_negotiables",
            ],
        )
        self.cancellation = cancellation

    def _check_cancelled(self) -> None:
        if self.cancellation is not None:
            self.cancellation.raise_if_cancelled()

    def evaluate_proposal(
        self,
        session_id: str,
        criterion: Optional[ApplicableCriterion],
        proposal: Optional[ComplianceProposal],
        all_locators: List[SourceLocator],
        iteration: int = 1,
        prior_feedback: Optional[Any] = None,
        prior_feedback_history: Optional[List[CriticFeedback]] = None,
        ocr_pending_docs: Optional[List[str]] = None,
    ) -> Tuple[CriticFeedback, List[AgentTraceEntry]]:
        """Scrutinizes the proposal and yields an approval or actionable rejection with feedback."""
        self._check_cancelled()
        start_time = time.perf_counter()
        traces: List[AgentTraceEntry] = []
        safe_iteration = max(1, int(iteration) if isinstance(iteration, int) else 1)

        if criterion is None:
            feedback = CriticFeedback(
                verdict=CriticVerdict.REJECTED_AGENT_ERROR,
                is_approved=False,
                criticism_ar="تعذر التحقق بسبب غياب بيانات معيار التدقيق (criterion is None).",
                suggested_correction_ar="إحالة المعيار للمراجعة البشرية مع توثيق خطأ المعطيات.",
                target_agent=AgentRole.HUMAN_REVIEW_GATE,
                iteration_number=safe_iteration,
            )
            fallback_crit = ApplicableCriterion(
                criterion_id="UNKNOWN",
                template_id="UNKNOWN",
                sequence_order=0,
                item_code="UNKNOWN",
                criteria_text_verbatim="UNKNOWN",
                criteria_text_normalized="UNKNOWN",
                clause_reference="UNKNOWN",
            )
            return self._record_and_return(
                session_id, fallback_crit, feedback, start_time, traces, status_override=AgentStatus.ERROR
            )

        if proposal is None:
            feedback = CriticFeedback(
                verdict=CriticVerdict.REJECTED_AGENT_ERROR,
                is_approved=False,
                criticism_ar="تعذر وصول مسودة تقييم الامتثال (proposal is None) إلى وكيل النقد.",
                suggested_correction_ar="إحالة المعيار للمراجعة البشرية مع توثيق خطأ وكيل التحليل.",
                target_agent=AgentRole.HUMAN_REVIEW_GATE,
                iteration_number=safe_iteration,
            )
            return self._record_and_return(
                session_id, criterion, feedback, start_time, traces, status_override=AgentStatus.ERROR
            )

        parsed_prior, prior_err = validate_critic_feedback(prior_feedback)
        if prior_err:
            feedback = CriticFeedback(
                verdict=CriticVerdict.REJECTED_AGENT_ERROR,
                is_approved=False,
                criticism_ar=f"تم رصد تقييم نقدي سابق غير صالح أو متناقض: {prior_err}",
                suggested_correction_ar="إيقاف التكرار التلقائي وإحالة البند للمراجعة البشرية.",
                target_agent=AgentRole.HUMAN_REVIEW_GATE,
                iteration_number=safe_iteration,
            )
            return self._record_and_return(
                session_id, criterion, feedback, start_time, traces, status_override=AgentStatus.ERROR
            )

        def _finalize_rejection(feedback: CriticFeedback) -> Tuple[CriticFeedback, List[AgentTraceEntry]]:
            is_repeated = (
                parsed_prior is not None
                and not parsed_prior.is_approved
                and parsed_prior.verdict == feedback.verdict
                and parsed_prior.target_agent == feedback.target_agent
            ) or any(
                (not h.is_approved and h.verdict == feedback.verdict and h.target_agent == feedback.target_agent)
                for h in (prior_feedback_history or [])
            )
            if is_repeated and safe_iteration >= 2:
                feedback = feedback.model_copy(
                    update={
                        "criticism_ar": f"[تكرار نفس المخالفة عبر المحاولات] {feedback.criticism_ar}",
                    }
                )
            return self._record_and_return(session_id, criterion, feedback, start_time, traces)

        # 1. Rule Check: Conditional Marker (**) Protection
        if criterion.is_conditional_flag or ("**" in criterion.criteria_text_verbatim):
            if criterion.applicability_status == ApplicabilityStatus.UNRESOLVED_APPLICABILITY:
                if proposal.conclusion_category != AuditConclusionCategory.REQUIRES_HUMAN_REVIEW:
                    feedback = CriticFeedback(
                        verdict=CriticVerdict.REJECTED_CONDITIONAL_UNRESOLVED,
                        is_approved=False,
                        criticism_ar="المعيار موسوم بعلامة الشرطية (**) ولم تُعتمد قاعدته رسمياً؛ لا يجوز تصنيفه كمطابق أو معفى تلقائياً.",
                        suggested_correction_ar="تحويل تصنيف المعيار إلزامياً إلى REQUIRES_HUMAN_REVIEW بانتظار قرار مبرر من المدقق البشري.",
                        target_agent=AgentRole.COMPLIANCE_GAP,
                        iteration_number=safe_iteration,
                    )
                    return _finalize_rejection(feedback)

        # 2. Rule Check: Verbatim Quotation Integrity (Anti-Hallucination)
        locator_map = {
            (
                loc.document_id,
                loc.page_number,
                loc.paragraph_index,
                loc.table_index,
                loc.row_index,
                getattr(loc, "cell_index", None),
            ): loc
            for loc in all_locators
        }

        for cit in proposal.citations:
            self._check_cancelled()
            if not cit.verbatim_quote or not cit.verbatim_quote.strip():
                feedback = CriticFeedback(
                    verdict=CriticVerdict.REJECTED_UNGROUNDED_CITATION,
                    is_approved=False,
                    criticism_ar=(
                        f"الاقتباس المقدم للمستند {cit.original_filename} فارغ ولا يحتوي على نص حرفي موثق."
                    ),
                    suggested_correction_ar="استبدال الاقتباس الفارغ باقتباس حرفي فعلي أو إزالته.",
                    target_agent=AgentRole.EVIDENCE_ANALYSIS,
                    iteration_number=safe_iteration,
                )
                return _finalize_rejection(feedback)

            key = (
                cit.document_id,
                cit.page_number,
                cit.paragraph_index,
                cit.table_index,
                cit.row_index,
                getattr(cit, "cell_index", None),
            )
            loc = locator_map.get(key)
            if not loc or (cit.verbatim_quote not in loc.verbatim_text):
                # Fallback check by document_id and page (requiring verbatim containment if multiple locators share page)
                locs_on_page = [
                    l for l in all_locators
                    if l.document_id == cit.document_id and l.page_number == cit.page_number
                ]
                matching_on_page = [l for l in locs_on_page if cit.verbatim_quote in l.verbatim_text]
                if matching_on_page:
                    loc = matching_on_page[0]
                elif not loc and locs_on_page:
                    loc = locs_on_page[0]

            if not loc:
                feedback = CriticFeedback(
                    verdict=CriticVerdict.REJECTED_UNGROUNDED_CITATION,
                    is_approved=False,
                    criticism_ar=f"الاقتباس المزعوم منسوب لموقع غير موجود في إحداثيات المستند: {cit.original_filename} (ص {cit.page_number}).",
                    suggested_correction_ar="حذف الاستشهاد غير الموثق وإعادة التقييم بناءً على المصادر المستخرجة فعلياً فقط.",
                    target_agent=AgentRole.EVIDENCE_ANALYSIS,
                    iteration_number=safe_iteration,
                )
                return _finalize_rejection(feedback)

            if not cit.file_hash_sha256 or (loc.file_hash_sha256 and cit.file_hash_sha256 != loc.file_hash_sha256):
                feedback = CriticFeedback(
                    verdict=CriticVerdict.REJECTED_UNGROUNDED_CITATION,
                    is_approved=False,
                    criticism_ar=(
                        f"تضارب في البصمة الرقمية SHA-256 للاقتباس المنسوب إلى {cit.original_filename} "
                        f"(المتوقع: {loc.file_hash_sha256[:12]}، المستلم: {(cit.file_hash_sha256 or '')[:12]})."
                    ),
                    suggested_correction_ar="إعادة استخراج الاقتباسات من المصدر الموثق بنفس البصمة الرقمية.",
                    target_agent=AgentRole.EVIDENCE_ANALYSIS,
                    iteration_number=safe_iteration,
                )
                return _finalize_rejection(feedback)

            # Strict substring presence check
            if cit.verbatim_quote not in loc.verbatim_text:
                feedback = CriticFeedback(
                    verdict=CriticVerdict.REJECTED_UNGROUNDED_CITATION,
                    is_approved=False,
                    criticism_ar=(
                        f"النص المقتبس (\"{cit.verbatim_quote[:50]}...\") غير موجود حرفياً في الوثيقة "
                        f"({cit.original_filename} صفحة {cit.page_number}). تم رفض الاقتباس حمايةً لنزاهة التدقيق."
                    ),
                    suggested_correction_ar="الاعتماد فقط على النصوص الحرفية المقتبسة بدون أي تعديل أو هلوسة.",
                    target_agent=AgentRole.EVIDENCE_ANALYSIS,
                    iteration_number=safe_iteration,
                )
                return _finalize_rejection(feedback)

        # 3. Rule Check: Conflation of Text Similarity / Non-Operational Echoes with Compliance Proof
        if proposal.conclusion_category == AuditConclusionCategory.CONFORMING and not proposal.citations:
            feedback = CriticFeedback(
                verdict=CriticVerdict.REJECTED_SIMILARITY_CONFLATION,
                is_approved=False,
                criticism_ar="تم اقتراح حالة المطابقة (CONFORMING) دون وجود اقتباسات شواهد تشغيلية موثقة.",
                suggested_correction_ar="نسبة التشابه النصي آلية فهرسة فقط وليست دليلاً على الامتثال؛ يجب تقديم شواهد أو خفض التصنيف.",
                target_agent=AgentRole.COMPLIANCE_GAP,
                iteration_number=safe_iteration,
            )
            return _finalize_rejection(feedback)

        only_checklist_or_std = bool(proposal.citations) and all(
            c.document_role in (DocumentRole.CHECKLIST, DocumentRole.REFERENCE_STANDARD)
            for c in proposal.citations
        )
        if only_checklist_or_std and proposal.conclusion_category == AuditConclusionCategory.CONFORMING:
            feedback = CriticFeedback(
                verdict=CriticVerdict.REJECTED_SIMILARITY_CONFLATION,
                is_approved=False,
                criticism_ar="الاستشهاد مقتصر على قائمة الفحص أو المعيار المرجعي نفسه وليس دليلاً تشغيلياً مستقلاً.",
                suggested_correction_ar="استبعاد أصداء قائمة الفحص وخفض التصنيف إلى REQUIRES_HUMAN_REVIEW أو EVIDENCE_NOT_PROVIDED.",
                target_agent=AgentRole.COMPLIANCE_GAP,
                iteration_number=safe_iteration,
            )
            return _finalize_rejection(feedback)

        # 4. Rule Check: Historical Audit Report Conflation
        only_audit_reports = bool(proposal.citations) and all(
            c.document_role == DocumentRole.AUDIT_REPORT for c in proposal.citations
        )
        if only_audit_reports and proposal.conclusion_category == AuditConclusionCategory.CONFORMING:
            feedback = CriticFeedback(
                verdict=CriticVerdict.REJECTED_HISTORICAL_REPORT_CONFUSION,
                is_approved=False,
                criticism_ar="الاستشهاد مقتصر على تقرير تدقيق تاريخي؛ تقارير التدقيق السابقة أصول استرشادية ولا تُعد دليلاً تشغيلياً تلقائياً.",
                suggested_correction_ar="تحويل تصنيف النتيجة إلى REQUIRES_HUMAN_REVIEW ليقرر المدقق مدى كفاية الاستشهاد التاريخي.",
                target_agent=AgentRole.COMPLIANCE_GAP,
                iteration_number=safe_iteration,
            )
            return _finalize_rejection(feedback)

        # 5. Rule Check: OCR-Pending Scanned Document Confusion
        pending_ocr = [doc for doc in (ocr_pending_docs or []) if doc]
        if pending_ocr:
            combined_text = f"{proposal.summary_ar or ''} {proposal.detailed_rationale_ar or ''}"
            mentions_ocr = "OCR" in combined_text.upper() or "ممسوحة" in combined_text or "مصورة" in combined_text
            if proposal.conclusion_category == AuditConclusionCategory.VERIFIED_NONCONFORMITY and not proposal.citations:
                feedback = CriticFeedback(
                    verdict=CriticVerdict.REJECTED_OCR_PENDING_CONFUSION,
                    is_approved=False,
                    criticism_ar=(
                        f"لا يجوز الجزم بعدم المطابقة المؤكدة مع وجود وثائق مصورة تتطلب OCR ({', '.join(pending_ocr[:2])})."
                    ),
                    suggested_correction_ar="الإشارة الصريحة إلى الوثائق المحتاجة لـ OCR وتحويل النتيجة إلى REQUIRES_HUMAN_REVIEW أو EVIDENCE_NOT_PROVIDED.",
                    target_agent=AgentRole.COMPLIANCE_GAP,
                    iteration_number=safe_iteration,
                )
                return _finalize_rejection(feedback)
            if proposal.conclusion_category == AuditConclusionCategory.EVIDENCE_NOT_PROVIDED and not mentions_ocr:
                feedback = CriticFeedback(
                    verdict=CriticVerdict.REJECTED_OCR_PENDING_CONFUSION,
                    is_approved=False,
                    criticism_ar=(
                        f"تم إعلان غياب الدليل دون التنبيه على وجود ملفات ممسوحة ضوئياً تحتاج OCR ({', '.join(pending_ocr[:2])})."
                    ),
                    suggested_correction_ar="توثيق تنبيه OCR صراحةً في الملخص والمبررات قبل تثبيت EVIDENCE_NOT_PROVIDED.",
                    target_agent=AgentRole.COMPLIANCE_GAP,
                    iteration_number=safe_iteration,
                )
                return _finalize_rejection(feedback)

        # 6. Rule Check: Logical Consistency, Conflicting Evidence, and Draft/Blank/Negative Guards
        if not (proposal.summary_ar or "").strip():
            feedback = CriticFeedback(
                verdict=CriticVerdict.REJECTED_LOGICAL_GAP,
                is_approved=False,
                criticism_ar="ملخص التحليل فارغ ولا يحتوي على تبرير استشاري واضح.",
                suggested_correction_ar="صياغة ملخص عربي واضح ومبني على الاقتباسات الموثقة.",
                target_agent=AgentRole.COMPLIANCE_GAP,
                iteration_number=safe_iteration,
            )
            return _finalize_rejection(feedback)

        if (
            proposal.conclusion_category == AuditConclusionCategory.CONFORMING
            and proposal.adequacy_status in (EvidenceAdequacyStatus.INSUFFICIENT, EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER)
        ) or (
            proposal.conclusion_category == AuditConclusionCategory.EVIDENCE_NOT_PROVIDED
            and proposal.adequacy_status == EvidenceAdequacyStatus.SUFFICIENT
        ):
            feedback = CriticFeedback(
                verdict=CriticVerdict.REJECTED_LOGICAL_GAP,
                is_approved=False,
                criticism_ar=(
                    f"تضارب منطقي بين فئة الاستنتاج ({proposal.conclusion_category.value}) "
                    f"وحالة كفاية الدليل ({proposal.adequacy_status.value})."
                ),
                suggested_correction_ar="مواءمة فئة الاستنتاج وحالة كفاية الدليل أو الإحالة للمراجعة البشرية.",
                target_agent=AgentRole.COMPLIANCE_GAP,
                iteration_number=safe_iteration,
            )
            return _finalize_rejection(feedback)

        conflict_msg = detect_conflicting_citations(
            proposal.citations,
            criterion_text=criterion.criteria_text_verbatim,
        )
        if conflict_msg and proposal.conclusion_category == AuditConclusionCategory.CONFORMING:
            feedback = CriticFeedback(
                verdict=CriticVerdict.REJECTED_LOGICAL_GAP,
                is_approved=False,
                criticism_ar=f"لا يجوز إعلان المطابقة في ظل وجود أدلة متعارضة: {conflict_msg}",
                suggested_correction_ar="تحويل النتيجة إلى REQUIRES_HUMAN_REVIEW مع توثيق تعارض الأدلة.",
                target_agent=AgentRole.COMPLIANCE_GAP,
                iteration_number=safe_iteration,
            )
            return _finalize_rejection(feedback)

        direct_cits = [
            c for c in proposal.citations
            if c.document_role in (DocumentRole.AUDIT_EVIDENCE, DocumentRole.INSTRUCTION_MANUAL)
        ]
        if direct_cits and proposal.conclusion_category == AuditConclusionCategory.CONFORMING:
            signals = []
            for c in direct_cits:
                self._check_cancelled()
                signals.append(assess_citation_signals(c.verbatim_quote, c.document_role))
            if all(s.blocks_auto_conforming for s in signals):
                notes = "؛ ".join(s.summary_notes_ar for s in signals if s.summary_notes_ar)
                feedback = CriticFeedback(
                    verdict=CriticVerdict.REJECTED_LOGICAL_GAP,
                    is_approved=False,
                    criticism_ar=(
                        f"الاقتباسات الداعمة لا تثبت الامتثال التشغيلي ({notes or 'مسودة أو قالب فارغ أو تصريح عام'})."
                    ),
                    suggested_correction_ar="خفض التصنيف من CONFORMING إلى REQUIRES_HUMAN_REVIEW أو POTENTIAL_NONCONFORMITY.",
                    target_agent=AgentRole.COMPLIANCE_GAP,
                    iteration_number=safe_iteration,
                )
                return _finalize_rejection(feedback)

        # All checks passed successfully!
        feedback = CriticFeedback(
            verdict=CriticVerdict.APPROVED,
            is_approved=True,
            criticism_ar="الاستنتاج مدعوم باقتباسات حرفية موثقة ومتوافق مع قواعد الحوكمة والنزاهة المؤسسية.",
            suggested_correction_ar="لا يتطلب تعديل.",
            target_agent=AgentRole.LEAD_ORCHESTRATOR,
            iteration_number=safe_iteration,
        )
        return self._record_and_return(session_id, criterion, feedback, start_time, traces)

    def _record_and_return(
        self,
        session_id: str,
        criterion: ApplicableCriterion,
        feedback: CriticFeedback,
        start_time: float,
        traces: List[AgentTraceEntry],
        status_override: Optional[AgentStatus] = None,
    ) -> Tuple[CriticFeedback, List[AgentTraceEntry]]:
        duration = (time.perf_counter() - start_time) * 1000.0
        status = status_override or (
            AgentStatus.SUCCESS if feedback.is_approved else AgentStatus.RETRY_REQUESTED
        )
        trace = self.create_trace(
            session_id=session_id,
            criterion_id=criterion.criterion_id,
            status=status,
            input_summary=f"Audit criterion {criterion.item_code}, iteration {feedback.iteration_number}",
            output_summary=f"Critic Verdict: {feedback.verdict.value}, Approved: {feedback.is_approved}",
            duration_ms=duration,
            critic_verdict=feedback.verdict,
            critic_notes=feedback.criticism_ar,
            used_llm=False,
        )
        traces.append(trace)
        return feedback, traces
