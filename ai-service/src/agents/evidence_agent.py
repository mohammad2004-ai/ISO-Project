import time
from typing import Any, List, Optional, Tuple

from config.logging_config import logger
from src.core.cancellation import AnalysisCancelledError
from src.agents.base_agent import BaseAgent
from src.agents.evidence_signals import assess_citation_signals
from src.agents.inference.local_engine import EngineUnavailableError, LocalInferenceEngine
from src.agents.protocols import (
    AgentRole,
    AgentStatus,
    AgentTraceEntry,
    CriticVerdict,
    VerbatimCitation,
    validate_critic_feedback,
)
from src.core.models import ApplicableCriterion, DossierManifest, SourceLocator
from src.core.state_types import DocumentRole, IntakeExtractionStatus
from src.engine.candidate_retriever import CandidateRetriever


class EvidenceAnalysisCitationAgent(BaseAgent):
    """Autonomous agent responsible for discovering, analyzing, and verifying verbatim citations from uploaded dossiers.
    
    STRICT INTEGRITY INVARIANTS:
      1. Quotation Veracity: Every citation MUST exist verbatim in the source locator.
      2. No Checklist Echoes: Excludes checklist templates and reference standards from direct operational proof.
      3. Scanned PDF Protection: Flags OCR-pending files rather than falsely declaring absence of evidence.
    """

    def __init__(
        self,
        candidate_retriever: Optional[CandidateRetriever] = None,
        inference_engine: Optional[LocalInferenceEngine] = None,
    ):
        super().__init__(
            role=AgentRole.EVIDENCE_ANALYSIS,
            inference_engine=inference_engine,
            allowed_tools=[
                "retrieve_lexical_candidates",
                "verify_verbatim_quote",
                "inspect_document_metadata",
            ],
        )
        self.retriever = candidate_retriever or CandidateRetriever()

    def analyze_evidence(
        self,
        session_id: str,
        criterion: ApplicableCriterion,
        dossier_manifest: DossierManifest,
        all_locators: List[SourceLocator],
        critic_feedback: Optional[Any] = None,
    ) -> Tuple[List[VerbatimCitation], float, List[str], List[AgentTraceEntry]]:
        """Searches, extracts, and validates citations for a target criterion."""
        start_time = time.perf_counter()
        traces: List[AgentTraceEntry] = []

        parsed_feedback, feedback_err = validate_critic_feedback(critic_feedback)
        if feedback_err:
            duration = (time.perf_counter() - start_time) * 1000.0
            traces.append(
                self.create_trace(
                    session_id=session_id,
                    criterion_id=criterion.criterion_id if criterion else "UNKNOWN",
                    status=AgentStatus.ERROR,
                    input_summary=f"Criterion: {getattr(criterion, 'item_code', 'UNKNOWN')}, Invalid critic_feedback",
                    output_summary=f"Rejected invalid critic_feedback: {feedback_err[:200]}",
                    duration_ms=duration,
                    critic_verdict=CriticVerdict.REJECTED_AGENT_ERROR,
                    critic_notes=feedback_err,
                    used_llm=False,
                )
            )
            return [], 0.0, [], traces

        if criterion is None or not (criterion.criteria_text_verbatim or "").strip() or dossier_manifest is None:
            duration = (time.perf_counter() - start_time) * 1000.0
            err_msg = "Invalid criterion or dossier_manifest supplied to EvidenceAnalysisCitationAgent."
            traces.append(
                self.create_trace(
                    session_id=session_id,
                    criterion_id=getattr(criterion, "criterion_id", "UNKNOWN") if criterion else "UNKNOWN",
                    status=AgentStatus.ERROR,
                    input_summary="Invalid/empty evidence retrieval input",
                    output_summary=err_msg,
                    duration_ms=duration,
                    critic_verdict=CriticVerdict.REJECTED_AGENT_ERROR,
                    critic_notes=err_msg,
                    used_llm=False,
                )
            )
            return [], 0.0, [], traces

        # 1. Identify document roles and OCR-required documents
        role_by_doc_id = {doc.document_id: doc.document_role for doc in dossier_manifest.documents}
        ocr_required = [
            doc.original_filename
            for doc in dossier_manifest.documents
            if doc.intake_status == IntakeExtractionStatus.OCR_REQUIRED
        ]

        # Exclude checklist forms and reference standards from candidate search
        excluded_ids = {
            doc.document_id
            for doc in dossier_manifest.documents
            if doc.document_role in (DocumentRole.CHECKLIST, DocumentRole.REFERENCE_STANDARD)
        }

        # 2. Retrieve lexical candidate locators
        try:
            candidates, max_sim, queries = self.retriever.retrieve_candidates(
                criterion=criterion,
                dossier_locators=all_locators,
                excluded_document_ids=excluded_ids,
            )
        except AnalysisCancelledError:
            raise
        except Exception as exc:
            duration = (time.perf_counter() - start_time) * 1000.0
            err_msg = f"Candidate retrieval failed: {exc}"
            logger.error(f"[EvidenceAgent] {err_msg}")
            traces.append(
                self.create_trace(
                    session_id=session_id,
                    criterion_id=criterion.criterion_id,
                    status=AgentStatus.ERROR,
                    input_summary=f"Criterion: {criterion.item_code}",
                    output_summary=err_msg[:300],
                    duration_ms=duration,
                    critic_verdict=CriticVerdict.REJECTED_AGENT_ERROR,
                    critic_notes=err_msg,
                    used_llm=False,
                )
            )
            return [], 0.0, ocr_required, traces

        citations: List[VerbatimCitation] = []
        status = AgentStatus.SUCCESS
        used_llm_quote = False
        error_notes: Optional[str] = None

        # 3. Filter substantive candidates (> 10 non-whitespace characters)
        substantive = [c for c in candidates if len(c.verbatim_text.strip()) > 10]

        # 4. Formulate verified citations (cap per-item LLM quote calls to top 2 long locators; deduplicate)
        seen_citation_keys = set()
        llm_quote_calls = 0
        flagged_non_proof_count = 0

        for loc in substantive:
            doc_role = role_by_doc_id.get(loc.document_id, DocumentRole.AUDIT_EVIDENCE)
            verbatim = (loc.verbatim_text or "").strip()
            if not verbatim:
                continue

            # Attempt local LLM extraction only on long paragraphs (>350 chars) where sentence narrowing helps
            extracted_quote = verbatim
            if self.is_llm_available() and len(verbatim) > 350 and llm_quote_calls < 2:
                llm_quote_calls += 1
                try:
                    retry_hint = ""
                    if parsed_feedback and not parsed_feedback.is_approved:
                        retry_hint = f"\nتنبيه الناقد السابق: {parsed_feedback.suggested_correction_ar}\n"
                    prompt = (
                        f"استخرج فقط الجملة الحرفية التي تدعم معيار التدقيق التالي دون أي تغيير أو تحريف:\n"
                        f"المعيار: {criterion.criteria_text_verbatim}\n"
                        f"{retry_hint}"
                        f"النص المصدر:\n{verbatim}\n"
                        f"أعد الجملة الحرفية فقط:"
                    )
                    resp = self._call_local_llm(prompt=prompt)
                    candidate_quote = resp.raw_text.strip().strip('"').strip("'")
                    # STRICT INVARIANT: Must be a non-blank exact substring of the locator text
                    if candidate_quote and candidate_quote in verbatim and len(candidate_quote) > 10:
                        extracted_quote = candidate_quote
                        used_llm_quote = True
                except EngineUnavailableError:
                    if status == AgentStatus.SUCCESS:
                        status = AgentStatus.DEGRADED_NO_LLM
                except AnalysisCancelledError:
                    raise
                except Exception as exc:
                    status = AgentStatus.ERROR
                    error_notes = f"Evidence LLM extraction failure: {exc}"
                    logger.error(f"[EvidenceAgent] {error_notes}")

            # Strictly verify non-blank verbatim presence and matching hash
            is_verified = (
                bool(extracted_quote.strip())
                and bool(loc.file_hash_sha256)
                and (extracted_quote in loc.verbatim_text)
            )
            dedup_key = (
                loc.document_id,
                loc.file_hash_sha256,
                loc.page_number,
                loc.paragraph_index,
                loc.table_index,
                loc.row_index,
                getattr(loc, "cell_index", None),
                extracted_quote,
            )
            if dedup_key in seen_citation_keys:
                continue
            seen_citation_keys.add(dedup_key)

            sig = assess_citation_signals(extracted_quote, doc_role)
            if sig.blocks_auto_conforming:
                flagged_non_proof_count += 1

            citations.append(
                VerbatimCitation(
                    document_id=loc.document_id,
                    original_filename=loc.original_filename,
                    file_hash_sha256=loc.file_hash_sha256,
                    page_number=loc.page_number,
                    paragraph_index=loc.paragraph_index,
                    table_index=loc.table_index,
                    row_index=loc.row_index,
                    cell_index=getattr(loc, "cell_index", None),
                    verbatim_quote=extracted_quote,
                    exact_match_verified=is_verified,
                    document_role=doc_role,
                )
            )

        duration = (time.perf_counter() - start_time) * 1000.0
        retry_label = (
            f", CriticRetry={parsed_feedback.verdict.value}"
            if parsed_feedback and not parsed_feedback.is_approved
            else ""
        )
        trace = self.create_trace(
            session_id=session_id,
            criterion_id=criterion.criterion_id,
            status=status,
            input_summary=(
                f"Criterion: {criterion.item_code} ({criterion.criteria_text_verbatim[:60]}), "
                f"Total locators scanned: {len(all_locators)}{retry_label}"
            ),
            output_summary=(
                f"Found {len(citations)} verified citations. Max similarity: {max_sim:.2f}. "
                f"OCR pending files: {len(ocr_required)}. Draft/Blank/Negative signals: {flagged_non_proof_count}"
            ),
            duration_ms=duration,
            critic_verdict=parsed_feedback.verdict if parsed_feedback else None,
            critic_notes=error_notes or (parsed_feedback.criticism_ar if parsed_feedback and not parsed_feedback.is_approved else None),
            used_llm=used_llm_quote,
        )
        traces.append(trace)

        return citations, max_sim, ocr_required, traces
