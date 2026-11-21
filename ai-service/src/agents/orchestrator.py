"""
Central Orchestrator Agent for ZU-AuditIntel powered by LangGraph.
Executes the StateGraph multi-agent workflow, coordinates state persistence,
and enforces human auditor supremacy.
"""
from datetime import datetime
from pathlib import Path
import time
from typing import Any, Dict, List, Mapping, Optional, Sequence, Tuple

from langgraph.checkpoint.base import BaseCheckpointSaver
from langgraph.checkpoint.memory import MemorySaver

from config.logging_config import logger
from config.settings import settings
from src.agents.applicability_agent import ApplicabilityGovernanceAgent
from src.agents.audit_graph import AuditGraphBuilder, close_checkpointer, create_sqlite_checkpointer
from src.core.cancellation import AnalysisCancelledError
from src.agents.base_agent import BaseAgent
from src.agents.compliance_agent import ComplianceGapAnalysisAgent
from src.agents.critic_agent import VerificationCriticAgent
from src.agents.evidence_agent import EvidenceAnalysisCitationAgent
from src.agents.graph_state import AuditGraphState
from src.agents.inference.local_engine import LocalInferenceEngine
from src.agents.protocols import (
    AgentRole,
    AgentStatus,
    AgentTraceEntry,
    CriticVerdict,
)
from src.core.models import (
    ApplicableCriterion,
    AuditFinding,
    ChecklistDefinition,
    DossierManifest,
    EntityProfile,
    EpistemicBreakdown,
    SourceLocator,
)
from src.core.state_types import AuditConclusionCategory, HumanReviewState
from src.registry.loader import DeclarativeRegistry
from src.storage.repository import AuditRepository


class LeadOrchestratorAgent(BaseAgent):
    """Lead Orchestrator executing the LangGraph Multi-Agent Architecture for ZU-AuditIntel.
    
    RESPONSIBILITIES:
      1. Compiles and executes the LangGraph StateGraph across all 6 specialized nodes.
      2. Manages execution thread checkpoints (via SQLite or Memory checkpointer).
      3. Coordinates state transitions, critic loops, and human review gates.
      4. Persists findings and audit traces to the repository.
      5. Never simulates fake LLM responses when the local model is offline.
    """

    def __init__(
        self,
        repository: Optional[AuditRepository] = None,
        inference_engine: Optional[LocalInferenceEngine] = None,
        checkpointer: Optional[BaseCheckpointSaver] = None,
        max_retries: Optional[int] = None,
        use_sqlite_checkpointer: bool = False,
        persist_traces: bool = True,
        cancellation: Optional[Any] = None,
        applicability_rules: Optional[Sequence[Mapping[str, Any]]] = None,
    ):
        engine = inference_engine or LocalInferenceEngine(cancellation=cancellation)
        super().__init__(
            role=AgentRole.LEAD_ORCHESTRATOR,
            inference_engine=engine,
            allowed_tools=[
                "dispatch_langgraph_workflow",
                "checkpoint_execution_state",
                "evaluate_critic_feedback",
                "enforce_human_review_gate",
                "persist_findings_and_traces",
            ],
        )
        self.persist_traces = persist_traces
        self.repository = (repository or AuditRepository()) if persist_traces else repository
        self.max_retries = max_retries if max_retries is not None else settings.MAX_CRITIC_RETRIES
        self.cancellation = cancellation

        # Configure LangGraph Checkpointer
        if checkpointer:
            self.checkpointer = checkpointer
        elif use_sqlite_checkpointer:
            self.checkpointer = create_sqlite_checkpointer()
        else:
            self.checkpointer = MemorySaver()

        resolved_rules: Sequence[Mapping[str, Any]]
        if applicability_rules is None:
            try:
                resolved_rules = DeclarativeRegistry().get_applicability_rules()
            except Exception:
                resolved_rules = ()
        else:
            resolved_rules = applicability_rules

        # Build and compile LangGraph StateGraph
        self.graph_builder = AuditGraphBuilder(
            inference_engine=engine,
            repository=self.repository if persist_traces else None,
            checkpointer=self.checkpointer,
            max_retries=self.max_retries,
            applicability_rules=resolved_rules,
            cancellation=cancellation,
        )
        self.graph = self.graph_builder.compile()

        # Expose sub-agents for modular compatibility
        self.applicability_agent = self.graph_builder.applicability_agent
        self.evidence_agent = self.graph_builder.evidence_agent
        self.compliance_agent = self.graph_builder.compliance_agent
        self.critic_agent = self.graph_builder.critic_agent

    def close(self) -> None:
        """Release any durable checkpointer connection owned by this orchestrator."""
        close_checkpointer(self.checkpointer)

    def orchestrate_item(
        self,
        session_id: str,
        criterion: ApplicableCriterion,
        dossier_manifest: DossierManifest,
        all_locators: List[SourceLocator],
        thread_id: Optional[str] = None,
    ) -> Tuple[AuditFinding, List[AgentTraceEntry]]:
        """Executes the LangGraph StateGraph for a single audit criterion with checkpointing."""
        if self.cancellation is not None:
            self.cancellation.raise_if_cancelled()
        if criterion is None:
            raise ValueError("criterion must not be None when calling orchestrate_item().")
        if dossier_manifest is None:
            raise ValueError("dossier_manifest must not be None when calling orchestrate_item().")

        thread = thread_id or f"{session_id}_{criterion.criterion_id}_{time.time_ns()}"

        initial_state: AuditGraphState = {
            "session_id": session_id,
            "criterion": criterion,
            "dossier_manifest": dossier_manifest,
            "all_locators": all_locators or [],
            "critic_feedback_history": [],
            "agent_errors": [],
            "retry_count": 0,
            "max_retries": self.max_retries,
            "traces": [],
        }

        config = {"configurable": {"thread_id": thread}}
        logger.debug(f"[LeadOrchestrator:LangGraph] Invoking graph for item {criterion.item_code} (thread={thread})")

        result_state = self.graph.invoke(initial_state, config=config)

        finding = result_state.get("finding")
        traces = result_state.get("traces", [])

        if not finding:
            raise RuntimeError(f"LangGraph execution did not produce an AuditFinding for item {criterion.item_code}")

        return finding, traces

    def execute_audit(
        self,
        session_id: str,
        entity: EntityProfile,
        checklist: ChecklistDefinition,
        dossier_manifest: DossierManifest,
        all_locators: List[SourceLocator],
    ) -> Tuple[List[AuditFinding], List[AgentTraceEntry]]:
        """Coordinates end-to-end execution across all checklist criteria using LangGraph."""
        session_start = time.perf_counter()
        all_traces: List[AgentTraceEntry] = []
        findings: List[AuditFinding] = []

        logger.info(
            f"[LeadOrchestrator:LangGraph] Initiating Multi-Agent StateGraph Audit for session '{session_id}' "
            f"(Entity: {entity.name_ar}, Max Critic Retries: {self.max_retries})"
        )

        # Stage 1: Resolve applicable criteria
        resolved_criteria, app_traces = self.applicability_agent.resolve_criteria(
            session_id=session_id,
            entity=entity,
            checklist=checklist,
        )
        all_traces.extend(app_traces)

        # Stage 2: Execute LangGraph for each criterion with per-item failure isolation
        for crit in resolved_criteria:
            if self.cancellation is not None:
                self.cancellation.raise_if_cancelled()
            try:
                finding, item_traces = self.orchestrate_item(
                    session_id=session_id,
                    criterion=crit,
                    dossier_manifest=dossier_manifest,
                    all_locators=all_locators,
                )
                findings.append(finding)
                all_traces.extend(item_traces)
            except AnalysisCancelledError:
                raise
            except Exception as exc:
                err_msg = f"Failed to orchestrate item {crit.item_code}: {exc}"
                logger.error(f"[LeadOrchestrator:LangGraph] {err_msg}")
                err_trace = self.create_trace(
                    session_id=session_id,
                    criterion_id=crit.criterion_id,
                    status=AgentStatus.ERROR,
                    input_summary=f"Orchestrating {crit.item_code}",
                    output_summary=err_msg[:300],
                    duration_ms=0.0,
                    critic_verdict=CriticVerdict.REJECTED_AGENT_ERROR,
                    critic_notes=err_msg,
                    used_llm=False,
                )
                all_traces.append(err_trace)
                findings.append(
                    AuditFinding(
                        finding_id=f"FND-{crit.criterion_id}-{session_id[:8]}",
                        session_id=session_id,
                        criterion_id=crit.criterion_id,
                        item_code=crit.item_code,
                        criteria_text=crit.criteria_text_verbatim,
                        clause_reference=crit.clause_reference,
                        conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
                        summary_ar=f"تعذر إتمام التقييم التلقائي للبند ({crit.item_code})؛ يتطلب مراجعة المدقق البشري.",
                        review_state=HumanReviewState.PROPOSED_BY_SYSTEM,
                        advisory_only=True,
                        epistemic_breakdown=EpistemicBreakdown(agent_errors=[err_msg]),
                    )
                )

        # Persist findings and traces only when trace persistence is enabled and repository is wired
        if self.persist_traces and self.repository:
            self.repository.save_audit_findings(findings)
            self.repository.save_agent_traces(all_traces)

        has_errors = any(t.status == AgentStatus.ERROR for t in all_traces) or any(
            bool(f.epistemic_breakdown and f.epistemic_breakdown.agent_errors) for f in findings
        )
        total_duration = (time.perf_counter() - session_start) * 1000.0
        orch_trace = self.create_trace(
            session_id=session_id,
            criterion_id="SESSION_TOTAL",
            status=AgentStatus.ERROR if has_errors else AgentStatus.SUCCESS,
            input_summary=f"Processed {len(resolved_criteria)} criteria for {entity.name_ar} via LangGraph",
            output_summary=f"Generated {len(findings)} findings. Traces recorded: {len(all_traces)}. Errors detected: {has_errors}",
            duration_ms=total_duration,
            used_llm=False,
        )
        all_traces.append(orch_trace)
        if self.persist_traces and self.repository:
            self.repository.save_agent_traces([orch_trace])

        logger.info(
            f"[LeadOrchestrator:LangGraph] Completed StateGraph Audit for session '{session_id}' in {total_duration:.1f}ms. "
            f"Findings: {len(findings)}, Traces: {len(all_traces)}"
        )
        return findings, all_traces

    def get_checkpoint_state(self, thread_id: str) -> Optional[Dict[str, Any]]:
        """Retrieves checkpointed state from LangGraph for auditing or resumption."""
        state_tuple = self.graph.get_state({"configurable": {"thread_id": thread_id}})
        if state_tuple and state_tuple.values:
            return state_tuple.values
        return None
