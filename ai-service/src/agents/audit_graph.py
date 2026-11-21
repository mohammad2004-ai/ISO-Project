"""
Modern LangGraph Multi-Agent Architecture for ZU-AuditIntel.
Implements StateGraph with functional agent nodes, conditional routing, retry bounds,
and dedicated SQLite/in-memory checkpointing.
"""
from datetime import datetime
import os
from pathlib import Path
import sqlite3
import time
from typing import Any, Dict, List, Mapping, Optional, Sequence, Tuple

from langgraph.checkpoint.base import BaseCheckpointSaver
from langgraph.checkpoint.memory import MemorySaver
from langgraph.checkpoint.sqlite import SqliteSaver
from langgraph.graph import END, START, StateGraph

from config.logging_config import logger
from config.settings import settings
from src.storage.database import DEFAULT_SQLITE_BUSY_TIMEOUT_MS, configure_sqlite_wal_connection
from src.agents.applicability_agent import ApplicabilityGovernanceAgent
from src.agents.compliance_agent import ComplianceGapAnalysisAgent
from src.agents.critic_agent import VerificationCriticAgent
from src.agents.evidence_agent import EvidenceAnalysisCitationAgent
from src.agents.graph_state import AuditGraphState
from src.agents.inference.local_engine import LocalInferenceEngine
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
from src.core.models import (
    ApplicableCriterion,
    AuditFinding,
    DossierManifest,
    EpistemicBreakdown,
    EvidenceVerification,
    SourceLocator,
)
from src.core.normalization import normalize_arabic_for_search
from src.core.state_types import (
    ApplicabilityStatus,
    AuditConclusionCategory,
    EvidenceAdequacyStatus,
    HumanReviewState,
)
from src.registry.loader import DeclarativeRegistry
from src.storage.repository import AuditRepository


class AuditGraphBuilder:
    """Constructs, compiles, and manages the LangGraph multi-agent workflow for ZU-AuditIntel."""

    def __init__(
        self,
        inference_engine: Optional[LocalInferenceEngine] = None,
        repository: Optional[AuditRepository] = None,
        checkpointer: Optional[BaseCheckpointSaver] = None,
        max_retries: int = 2,
        applicability_rules: Optional[Sequence[Mapping[str, Any]]] = None,
        cancellation: Optional[Any] = None,
    ):
        self.engine = inference_engine or LocalInferenceEngine(cancellation=cancellation)
        self.repo = repository
        self.checkpointer = checkpointer or MemorySaver()
        self.max_retries = max_retries
        self.cancellation = cancellation

        if applicability_rules is None:
            try:
                applicability_rules = DeclarativeRegistry().get_applicability_rules()
            except Exception as exc:
                logger.warning(f"[AuditGraphBuilder] Could not load default applicability_rules: {exc}")
                applicability_rules = []

        # Sub-agents encapsulated within graph nodes
        self.applicability_agent = ApplicabilityGovernanceAgent(
            applicability_rules=applicability_rules,
            inference_engine=self.engine,
        )
        self.evidence_agent = EvidenceAnalysisCitationAgent(inference_engine=self.engine)
        self.compliance_agent = ComplianceGapAnalysisAgent(inference_engine=self.engine)
        self.critic_agent = VerificationCriticAgent(
            inference_engine=self.engine,
            cancellation=cancellation,
        )

        self._compiled_graph = None

    def _check_cancelled(self) -> None:
        if self.cancellation is not None:
            self.cancellation.raise_if_cancelled()

    # -------------------------------------------------------------------------
    # NODE 1: Applicability & Governance
    # -------------------------------------------------------------------------
    def applicability_governance_node(self, state: AuditGraphState) -> Dict[str, Any]:
        """Node 1: Evaluates organizational applicability, exemptions, and conditional (**) markers."""
        self._check_cancelled()
        criterion: ApplicableCriterion = state["criterion"]
        session_id: str = state["session_id"]

        assessment, agent_traces = self.applicability_agent.evaluate_item_with_trace(
            session_id=session_id,
            criterion=criterion,
        )
        errors = self._extract_error_messages(agent_traces)
        if assessment is None or errors:
            err_msg = "; ".join(errors) or "ApplicabilityGovernanceAgent failed to assess criterion."
            return {
                "applicability_status": ApplicabilityStatus.UNRESOLVED_APPLICABILITY,
                "applicability_justification": err_msg,
                "human_review_required": True,
                "human_review_reason": err_msg,
                "execution_error": err_msg,
                "agent_errors": errors or [err_msg],
                "traces": agent_traces,
            }

        is_unresolved = assessment.applicability_status == ApplicabilityStatus.UNRESOLVED_APPLICABILITY
        reason = assessment.applicability_justification if is_unresolved else None

        return {
            "applicability_status": assessment.applicability_status,
            "applicability_justification": assessment.applicability_justification,
            "human_review_required": is_unresolved,
            "human_review_reason": reason,
            "traces": agent_traces,
        }

    # -------------------------------------------------------------------------
    # CONDITIONAL EDGE 1: Routing after Applicability
    # -------------------------------------------------------------------------
    @staticmethod
    def route_after_applicability(state: AuditGraphState) -> str:
        """Determines path based on applicability outcome."""
        if state.get("execution_error") or state.get("agent_errors"):
            return "human_review_gate"
        status = state.get("applicability_status")
        if status == ApplicabilityStatus.UNRESOLVED_APPLICABILITY:
            return "human_review_gate"
        elif status == ApplicabilityStatus.EXEMPT_DOCUMENTED:
            return "finalization_persistence"
        return "evidence_retrieval_citation"

    # -------------------------------------------------------------------------
    # NODE 2: Evidence Retrieval & Citation
    # -------------------------------------------------------------------------
    def _extract_error_messages(self, traces: List[AgentTraceEntry]) -> List[str]:
        errs: List[str] = []
        for t in traces:
            if t.status == AgentStatus.ERROR:
                note = t.critic_notes or t.output_summary
                errs.append(f"[{t.agent_role.value}] {note}")
        return errs

    def evidence_retrieval_citation_node(self, state: AuditGraphState) -> Dict[str, Any]:
        """Node 2: Discovers verbatim candidates, validates exact matches, and checks OCR status."""
        self._check_cancelled()
        session_id: str = state["session_id"]
        criterion: ApplicableCriterion = state["criterion"]
        dossier_manifest: DossierManifest = state["dossier_manifest"]
        all_locators: List[SourceLocator] = state["all_locators"]
        raw_feedback = state.get("critic_feedback")

        parsed_feedback, feedback_err = validate_critic_feedback(raw_feedback)
        if feedback_err:
            logger.error(f"[LangGraph:Evidence] Invalid critic_feedback in state: {feedback_err}")

        citations, max_sim, ocr_pending, agent_traces = self.evidence_agent.analyze_evidence(
            session_id=session_id,
            criterion=criterion,
            dossier_manifest=dossier_manifest,
            all_locators=all_locators,
            critic_feedback=raw_feedback,
        )

        new_errors = self._extract_error_messages(agent_traces)
        out: Dict[str, Any] = {
            "retrieved_citations": citations,
            "candidate_similarity": max_sim,
            "ocr_pending_docs": ocr_pending,
            "traces": agent_traces,
        }
        if feedback_err:
            out["critic_feedback_error"] = feedback_err
            out["execution_error"] = feedback_err
        if new_errors:
            out["agent_errors"] = new_errors
        return out

    # -------------------------------------------------------------------------
    # NODE 3: Compliance Gap Analysis
    # -------------------------------------------------------------------------
    def compliance_analysis_node(self, state: AuditGraphState) -> Dict[str, Any]:
        """Node 3: Formulates a compliance finding proposal with local LLM or rule guard."""
        self._check_cancelled()
        session_id: str = state["session_id"]
        criterion: ApplicableCriterion = state["criterion"]
        citations: List[VerbatimCitation] = state.get("retrieved_citations", [])
        ocr_pending: List[str] = state.get("ocr_pending_docs", [])
        raw_feedback = state.get("critic_feedback")

        _, feedback_err = validate_critic_feedback(raw_feedback)
        if feedback_err:
            logger.error(f"[LangGraph:Compliance] Invalid critic_feedback in state: {feedback_err}")

        proposal, agent_traces = self.compliance_agent.formulate_proposal(
            session_id=session_id,
            criterion=criterion,
            citations=citations,
            max_similarity=state.get("candidate_similarity", 0.0),
            ocr_pending_files=ocr_pending,
            critic_feedback=raw_feedback,
        )

        new_errors = self._extract_error_messages(agent_traces)
        out: Dict[str, Any] = {
            "proposal": proposal,
            "traces": agent_traces,
        }
        if feedback_err:
            out["critic_feedback_error"] = feedback_err
            out["execution_error"] = feedback_err
        if new_errors:
            out["agent_errors"] = new_errors
        return out

    # -------------------------------------------------------------------------
    # NODE 4: Verification Critic
    # -------------------------------------------------------------------------
    def critic_verification_node(self, state: AuditGraphState) -> Dict[str, Any]:
        """Node 4: Adversarially evaluates proposal for verbatim grounding, similarity decoupling, and conditional markers."""
        self._check_cancelled()
        session_id: str = state["session_id"]
        criterion: ApplicableCriterion = state["criterion"]
        proposal: Optional[ComplianceProposal] = state.get("proposal")
        all_locators: List[SourceLocator] = state["all_locators"]
        retry_count: int = state.get("retry_count", 0)
        prior_feedback = state.get("critic_feedback")
        prior_history: List[CriticFeedback] = state.get("critic_feedback_history", [])

        feedback, agent_traces = self.critic_agent.evaluate_proposal(
            session_id=session_id,
            criterion=criterion,
            proposal=proposal,
            all_locators=all_locators,
            iteration=retry_count + 1,
            prior_feedback=prior_feedback,
            prior_feedback_history=prior_history,
            ocr_pending_docs=state.get("ocr_pending_docs", []),
        )

        # Defensively validate feedback produced by agent/mock before committing to state
        validated_feedback, fb_err = validate_critic_feedback(feedback)
        if fb_err or validated_feedback is None:
            err_text = fb_err or "VerificationCriticAgent returned None feedback"
            logger.error(f"[LangGraph:Critic] {err_text}")
            validated_feedback = CriticFeedback(
                verdict=CriticVerdict.REJECTED_AGENT_ERROR,
                is_approved=False,
                criticism_ar=f"فشل التحقق من مخرجات وكيل النقد: {err_text}",
                suggested_correction_ar="إحالة المعيار للمراجعة البشرية مع توثيق خطأ وكيل النقد.",
                target_agent=AgentRole.HUMAN_REVIEW_GATE,
                iteration_number=max(1, retry_count + 1),
            )
            agent_traces = list(agent_traces) + [
                AgentTraceEntry(
                    session_id=session_id,
                    criterion_id=criterion.criterion_id,
                    agent_role=AgentRole.VERIFICATION_CRITIC,
                    status=AgentStatus.ERROR,
                    model_name="RULE_GUARD_NO_LLM",
                    execution_time_ms=0.0,
                    input_summary=f"Critic output validation failed at iter {retry_count + 1}",
                    output_summary=err_text[:300],
                    critic_verdict=CriticVerdict.REJECTED_AGENT_ERROR,
                    critic_notes=err_text,
                )
            ]

        new_retry_count = retry_count
        if not validated_feedback.is_approved:
            new_retry_count += 1

        new_errors = self._extract_error_messages(agent_traces)
        out: Dict[str, Any] = {
            "critic_feedback": validated_feedback,
            "critic_feedback_history": [validated_feedback],
            "retry_count": new_retry_count,
            "traces": agent_traces,
        }
        if fb_err:
            out["critic_feedback_error"] = fb_err
            out["execution_error"] = fb_err
        if new_errors:
            out["agent_errors"] = new_errors
        return out

    # -------------------------------------------------------------------------
    # CONDITIONAL EDGE 2: Routing after Critic
    # -------------------------------------------------------------------------
    def route_after_critic(self, state: AuditGraphState) -> str:
        """Evaluates whether to approve, route back to target agent, or escalate to human review gate."""
        feedback, fb_err = validate_critic_feedback(state.get("critic_feedback"))
        if fb_err or feedback is None:
            logger.error(f"[LangGraph:Critic] Malformed critic_feedback blocked routing: {fb_err}")
            return "human_review_gate"

        if state.get("execution_error") or state.get("agent_errors"):
            logger.warning("[LangGraph:Critic] Agent/execution error detected; escalating to human_review_gate.")
            return "human_review_gate"

        if feedback.is_approved:
            return "finalization_persistence"

        if feedback.verdict == CriticVerdict.REJECTED_AGENT_ERROR:
            return "human_review_gate"

        history = state.get("critic_feedback_history", [])
        if len(history) >= 2:
            prev = history[-2]
            curr = history[-1]
            if (
                not prev.is_approved
                and not curr.is_approved
                and prev.verdict == curr.verdict
                and prev.target_agent == curr.target_agent
            ):
                logger.warning(
                    f"[LangGraph:Critic] Repeated identical rejection ({curr.verdict.value} -> {curr.target_agent.value}); "
                    "escalating to human_review_gate to avoid non-convergent retry."
                )
                return "human_review_gate"

        retry_count = state.get("retry_count", 0)
        max_retries = state.get("max_retries", self.max_retries)

        if retry_count <= max_retries:
            if feedback.target_agent == AgentRole.EVIDENCE_ANALYSIS:
                logger.info(
                    f"[LangGraph:Critic] Proposal rejected ({feedback.verdict.value}). "
                    f"Routing to evidence_retrieval_citation (attempt {retry_count}/{max_retries})."
                )
                return "evidence_retrieval_citation"
            if feedback.target_agent == AgentRole.COMPLIANCE_GAP:
                logger.info(
                    f"[LangGraph:Critic] Proposal rejected ({feedback.verdict.value}). "
                    f"Retrying compliance_analysis (attempt {retry_count}/{max_retries})."
                )
                return "compliance_analysis"

        logger.warning(
            f"[LangGraph:Critic] Escalating to Human Review Gate (retry_count={retry_count}, "
            f"max_retries={max_retries}, target={feedback.target_agent.value})."
        )
        return "human_review_gate"

    # -------------------------------------------------------------------------
    # NODE 5: Human Review Gate
    # -------------------------------------------------------------------------
    def human_review_gate_node(self, state: AuditGraphState) -> Dict[str, Any]:
        """Node 5: Explicit governance checkpoint. Freezes finding to REQUIRES_HUMAN_REVIEW."""
        self._check_cancelled()
        start_time = time.perf_counter()
        session_id: str = state["session_id"]
        criterion: ApplicableCriterion = state["criterion"]
        feedback, feedback_err = validate_critic_feedback(state.get("critic_feedback"))
        proposal: Optional[ComplianceProposal] = state.get("proposal")
        reason: Optional[str] = state.get("human_review_reason")
        exec_error: Optional[str] = state.get("execution_error") or state.get("critic_feedback_error") or feedback_err
        agent_errors: List[str] = list(state.get("agent_errors", []))

        if not reason:
            if exec_error or agent_errors:
                detail = exec_error or "; ".join(agent_errors)
                reason = (
                    f"تعذر إتمام التقييم التلقائي بشكل آمن بسبب خطأ تنفيذي/بنيوي ({detail[:180]}). "
                    "أحيل للمدقق البشري للبت النهائي."
                )
            elif criterion.is_conditional_flag and criterion.applicability_status == ApplicabilityStatus.UNRESOLVED_APPLICABILITY:
                reason = (
                    f"معيار غير محسوم الانطباق ({criterion.criteria_text_verbatim}). "
                    "المعيار موسوم بعلامة الشرطية (**) دون وجود قاعدة استثناء موثقة. "
                    "يتطلب قراراً مسجلاً من المدقق لتوثيق الانطباق أو الإعفاء."
                )
            elif feedback and not feedback.is_approved:
                reason = (
                    f"إحالة للحوكمة البشرية بعد رفض الناقد ({feedback.verdict.value}): "
                    f"{feedback.criticism_ar}. أحيل للمدقق البشري للبت النهائي."
                )
            else:
                reason = "يتطلب مراجعة واعتماد المدقق البشري عملاً بضوابط الحوكمة."

        # Preserve only strictly verified citations
        safe_citations = [c for c in (proposal.citations if proposal else []) if c.exact_match_verified]
        adjusted_proposal = ComplianceProposal(
            criterion_id=criterion.criterion_id,
            conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
            adequacy_status=EvidenceAdequacyStatus.PARTIAL if safe_citations else EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER,
            summary_ar=reason,
            detailed_rationale_ar=reason,
            citations=safe_citations,
            gap_analysis_ar=exec_error or (feedback.criticism_ar if feedback and not feedback.is_approved else None),
            model_name="RULE_GUARD_NO_LLM",
        )

        elapsed_ms = (time.perf_counter() - start_time) * 1000.0
        trace = AgentTraceEntry(
            session_id=session_id,
            criterion_id=criterion.criterion_id,
            agent_role=AgentRole.HUMAN_REVIEW_GATE,
            status=AgentStatus.SUCCESS,
            model_name="RULE_GUARD_NO_LLM",
            execution_time_ms=elapsed_ms,
            input_summary=f"Escalation for {criterion.item_code}",
            output_summary=f"Gate Active: {reason[:80]}",
        )

        return {
            "human_review_required": True,
            "human_review_reason": reason,
            "proposal": adjusted_proposal,
            "traces": [trace],
        }

    def _build_epistemic_breakdown(
        self,
        state: AuditGraphState,
        traces: List[AgentTraceEntry],
        proposal: Optional[ComplianceProposal],
        app_status: ApplicabilityStatus,
        persistence_errors: List[str],
    ) -> EpistemicBreakdown:
        verified_facts: List[str] = []
        unsupported_claims: List[str] = []
        uncertainties: List[str] = []
        agent_errors: List[str] = list(state.get("agent_errors", [])) + list(persistence_errors)

        for err_field in ("execution_error", "critic_feedback_error"):
            val = state.get(err_field)
            if val and val not in agent_errors:
                agent_errors.append(val)

        if proposal:
            for c in proposal.citations:
                if c.exact_match_verified and c.verbatim_quote.strip():
                    verified_facts.append(
                        f"[{c.original_filename} | ص {c.page_number} | SHA256:{c.file_hash_sha256[:12]}] \"{c.verbatim_quote}\""
                    )
                else:
                    unsupported_claims.append(
                        f"اقتباس غير محقق التطابق من {c.original_filename} (ص {c.page_number})."
                    )

            if proposal.conclusion_category == AuditConclusionCategory.EVIDENCE_NOT_PROVIDED:
                unsupported_claims.append(
                    "لم تثبت شواهد تشغيلية حرفية كافية داخل الملف المرفوع لإعلان المطابقة."
                )

        for hist in state.get("critic_feedback_history", []):
            if not hist.is_approved:
                unsupported_claims.append(f"[رفض الناقد - {hist.verdict.value}] {hist.criticism_ar}")

        ocr_docs = state.get("ocr_pending_docs", [])
        if ocr_docs:
            uncertainties.append(
                f"توجد ملفات ممسوحة ضوئياً تحتاج OCR لم تُستخرج نصوصها بالكامل: {', '.join(ocr_docs)}"
            )

        if app_status == ApplicabilityStatus.UNRESOLVED_APPLICABILITY:
            uncertainties.append("معيار شرطي (**) غير محسوم الانطباق بدون اعتماد قاعدة استثناء.")

        if state.get("human_review_reason"):
            uncertainties.append(f"قرار معلق للمراجعة البشرية: {state['human_review_reason']}")

        if proposal and proposal.model_name and (
            proposal.model_name.startswith("RULE_GUARD")
            or proposal.model_name.startswith("DETERMINISTIC")
        ):
            uncertainties.append(
                f"تم التقييم بالمسار الحتمي البديل ({proposal.model_name}) دون استدلال النموذج اللغوي المحلي؛ يخضع لمراجعة المدقق."
            )

        for t in traces:
            if t.status == AgentStatus.DEGRADED_NO_LLM:
                note = f"[{t.agent_role.value}] وضع التقييم الحتمي البديل دون LLM ({t.critic_notes or t.output_summary})"
                if note not in uncertainties:
                    uncertainties.append(note)
            elif t.status == AgentStatus.ERROR:
                err_note = f"[{t.agent_role.value}] {t.critic_notes or t.output_summary}"
                if err_note not in agent_errors:
                    agent_errors.append(err_note)

        return EpistemicBreakdown(
            verified_facts=verified_facts,
            unsupported_claims=unsupported_claims,
            uncertainties=uncertainties,
            agent_errors=agent_errors,
        )

    # -------------------------------------------------------------------------
    # NODE 6: Finalization & Audit Persistence
    # -------------------------------------------------------------------------
    def finalization_persistence_node(self, state: AuditGraphState) -> Dict[str, Any]:
        """Node 6: Synthesizes final formal AuditFinding and persists execution traces."""
        self._check_cancelled()
        start_time = time.perf_counter()
        session_id: str = state["session_id"]
        criterion: ApplicableCriterion = state["criterion"]
        proposal: Optional[ComplianceProposal] = state.get("proposal")
        sim_score: float = state.get("candidate_similarity", 0.0)
        app_status: ApplicabilityStatus = state.get("applicability_status", ApplicabilityStatus.APPLICABLE)
        parsed_feedback, _ = validate_critic_feedback(state.get("critic_feedback"))
        critic_verdict_str = parsed_feedback.verdict.value if parsed_feedback else None
        critic_notes_str = parsed_feedback.criticism_ar if parsed_feedback else None

        # Handle exempt criterion case directly
        if app_status == ApplicabilityStatus.EXEMPT_DOCUMENTED:
            finding = AuditFinding(
                finding_id=f"FND-{criterion.criterion_id}-{session_id[:8]}",
                session_id=session_id,
                criterion_id=criterion.criterion_id,
                item_code=criterion.item_code,
                criteria_text=criterion.criteria_text_verbatim,
                clause_reference=criterion.clause_reference,
                conclusion_category=AuditConclusionCategory.NOT_APPLICABLE,
                summary_ar=f"معيار معفى ومستثنى بناءً على طبيعة عمل الوحدة التنظيمية ({state.get('applicability_justification', 'معفى')}).",
                review_state=HumanReviewState.PROPOSED_BY_SYSTEM,
                advisory_only=True,
                critic_verdict=critic_verdict_str,
                critic_notes=critic_notes_str,
            )
        elif proposal:
            matched_locators = [
                SourceLocator(
                    document_id=c.document_id,
                    original_filename=c.original_filename,
                    file_hash_sha256=c.file_hash_sha256,
                    page_number=c.page_number,
                    paragraph_index=c.paragraph_index,
                    table_index=c.table_index,
                    row_index=c.row_index,
                    cell_index=c.cell_index,
                    verbatim_text=c.verbatim_quote,
                    normalized_text=normalize_arabic_for_search(c.verbatim_quote),
                )
                for c in proposal.citations
                if c.exact_match_verified and c.verbatim_quote.strip()
            ]

            verification = EvidenceVerification(
                verification_id=f"VERIF-{criterion.criterion_id}",
                criterion_id=criterion.criterion_id,
                candidate_similarity_score=sim_score,
                adequacy_status=proposal.adequacy_status,
                verification_notes=proposal.detailed_rationale_ar,
                matched_locators=matched_locators,
            )

            finding = AuditFinding(
                finding_id=f"FND-{criterion.criterion_id}-{session_id[:8]}",
                session_id=session_id,
                criterion_id=criterion.criterion_id,
                item_code=criterion.item_code,
                criteria_text=criterion.criteria_text_verbatim,
                clause_reference=criterion.clause_reference,
                conclusion_category=proposal.conclusion_category,
                summary_ar=proposal.summary_ar,
                verification_details=verification,
                review_state=HumanReviewState.PROPOSED_BY_SYSTEM,
                advisory_only=True,
                critic_verdict=critic_verdict_str,
                critic_notes=critic_notes_str,
            )
        else:
            finding = AuditFinding(
                finding_id=f"FND-{criterion.criterion_id}-{session_id[:8]}",
                session_id=session_id,
                criterion_id=criterion.criterion_id,
                item_code=criterion.item_code,
                criteria_text=criterion.criteria_text_verbatim,
                clause_reference=criterion.clause_reference,
                conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
                summary_ar="تعذر اكتمال مسار التقييم التلقائي؛ يتطلب فحص المدقق.",
                review_state=HumanReviewState.PROPOSED_BY_SYSTEM,
                advisory_only=True,
                critic_verdict=critic_verdict_str,
                critic_notes=critic_notes_str,
            )

        prior_errors = list(state.get("agent_errors", []))
        if state.get("execution_error") and state["execution_error"] not in prior_errors:
            prior_errors.append(state["execution_error"])

        elapsed_ms = (time.perf_counter() - start_time) * 1000.0
        final_trace = AgentTraceEntry(
            session_id=session_id,
            criterion_id=criterion.criterion_id,
            agent_role=AgentRole.FINALIZATION_PERSISTENCE,
            status=AgentStatus.ERROR if prior_errors else AgentStatus.SUCCESS,
            model_name="RULE_GUARD_NO_LLM",
            execution_time_ms=elapsed_ms,
            input_summary=f"Finalizing {criterion.item_code}",
            output_summary=f"Finding: {finding.conclusion_category.value} (ReviewState={finding.review_state.value})",
            critic_notes="; ".join(prior_errors)[:300] if prior_errors else None,
        )

        all_traces = list(state.get("traces", [])) + [final_trace]
        persistence_errors: List[str] = []

        # Persist traces into repository if available (never mask failure silently)
        if self.repo:
            try:
                self.repo.save_agent_traces(all_traces)
            except Exception as exc:
                err_msg = f"Failed to persist traces to database: {exc}"
                logger.error(f"[LangGraph] {err_msg}")
                persistence_errors.append(err_msg)
                final_trace.status = AgentStatus.ERROR
                final_trace.critic_notes = (
                    f"{final_trace.critic_notes}; {err_msg}" if final_trace.critic_notes else err_msg
                )[:300]

        finding.epistemic_breakdown = self._build_epistemic_breakdown(
            state=state,
            traces=all_traces,
            proposal=proposal,
            app_status=app_status,
            persistence_errors=persistence_errors,
        )

        out: Dict[str, Any] = {
            "finding": finding,
            "is_completed": True,
            "traces": [final_trace],
        }
        if persistence_errors:
            out["execution_error"] = "; ".join(persistence_errors)
            out["agent_errors"] = persistence_errors
        return out

    # -------------------------------------------------------------------------
    # Graph Construction & Compilation
    # -------------------------------------------------------------------------
    def build_graph(self) -> StateGraph:
        """Constructs the full LangGraph state machine."""
        builder = StateGraph(AuditGraphState)

        # Add the 6 independent nodes
        builder.add_node("applicability_governance", self.applicability_governance_node)
        builder.add_node("evidence_retrieval_citation", self.evidence_retrieval_citation_node)
        builder.add_node("compliance_analysis", self.compliance_analysis_node)
        builder.add_node("critic_verification", self.critic_verification_node)
        builder.add_node("human_review_gate", self.human_review_gate_node)
        builder.add_node("finalization_persistence", self.finalization_persistence_node)

        # Edges and conditional routing
        builder.add_edge(START, "applicability_governance")

        builder.add_conditional_edges(
            "applicability_governance",
            self.route_after_applicability,
            {
                "human_review_gate": "human_review_gate",
                "finalization_persistence": "finalization_persistence",
                "evidence_retrieval_citation": "evidence_retrieval_citation",
            },
        )

        builder.add_edge("evidence_retrieval_citation", "compliance_analysis")
        builder.add_edge("compliance_analysis", "critic_verification")

        builder.add_conditional_edges(
            "critic_verification",
            self.route_after_critic,
            {
                "finalization_persistence": "finalization_persistence",
                "evidence_retrieval_citation": "evidence_retrieval_citation",
                "compliance_analysis": "compliance_analysis",
                "human_review_gate": "human_review_gate",
            },
        )

        builder.add_edge("human_review_gate", "finalization_persistence")
        builder.add_edge("finalization_persistence", END)

        return builder

    def compile(self):
        """Compiles the StateGraph with the configured checkpointer."""
        if not self._compiled_graph:
            builder = self.build_graph()
            self._compiled_graph = builder.compile(checkpointer=self.checkpointer)
        return self._compiled_graph

    @property
    def compiled_graph(self):
        if not self._compiled_graph:
            return self.compile()
        return self._compiled_graph


def create_sqlite_checkpointer(
    db_path: Optional[str] = None,
    *,
    busy_timeout_ms: int = DEFAULT_SQLITE_BUSY_TIMEOUT_MS,
) -> SqliteSaver:
    """Creates a dedicated SQLite checkpointer for LangGraph execution state.

    CRITICAL DISTINCTION:
      This SQLite database stores thread execution states and resumption checkpoints.
      It is strictly decoupled from the domain audit findings and SHA-256 review ledger.
    """
    timeout_ms = int(busy_timeout_ms)
    if timeout_ms < 0:
        raise ValueError(f"Invalid busy_timeout_ms={busy_timeout_ms!r}: must be >= 0.")

    path = db_path or str(Path(settings.DATABASE_PATH).parent / "zu_langgraph_checkpoints.db")
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    conn = sqlite3.connect(
        path,
        check_same_thread=False,
        timeout=max(0.001, timeout_ms / 1000.0),
    )
    try:
        configure_sqlite_wal_connection(
            conn,
            busy_timeout_ms=timeout_ms,
            enable_foreign_keys=False,
            ensure_wal=True,
            db_label=f"checkpoint database '{path}'",
        )
        saver = SqliteSaver(conn)
        saver.setup()
        return saver
    except Exception:
        try:
            conn.close()
        except Exception:
            pass
        raise


def close_checkpointer(checkpointer: Any) -> None:
    """Safely close any SQLite connection owned by a LangGraph checkpointer."""
    if checkpointer is None:
        return
    conn = getattr(checkpointer, "conn", None)
    if conn is not None:
        try:
            conn.close()
        except Exception:
            pass
