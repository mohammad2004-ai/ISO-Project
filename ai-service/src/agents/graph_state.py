"""
Shared Typed State definition for the ZU-AuditIntel LangGraph Multi-Agent Architecture.
"""
from typing import Annotated, Any, Dict, List, Optional
import operator
from typing_extensions import TypedDict

from src.agents.protocols import (
    AgentTraceEntry,
    ComplianceProposal,
    CriticFeedback,
    VerbatimCitation,
)
from src.core.models import (
    ApplicableCriterion,
    AuditFinding,
    DossierManifest,
    SourceLocator,
)
from src.core.state_types import ApplicabilityStatus


class AuditGraphState(TypedDict, total=False):
    """Shared, strictly-typed LangGraph execution state for auditing a single checklist criterion.
    
    INVARIANTS:
      1. Trace Accumulation: 'traces' uses operator.add so every agent node automatically appends entries.
      2. Human Review Sovereignty: 'human_review_required' flags ungrounded/conditional criteria for human decision.
      3. Non-Destructive State: Checkpoints preserve complete context without mutating historical ledgers.
    """
    # Core identifiers & context
    session_id: str
    criterion: ApplicableCriterion
    dossier_manifest: DossierManifest
    all_locators: List[SourceLocator]

    # Node 1: Applicability & Governance outputs
    applicability_status: ApplicabilityStatus
    applicability_justification: Optional[str]

    # Node 2: Evidence Retrieval & Citation outputs
    retrieved_citations: List[VerbatimCitation]
    candidate_similarity: float
    ocr_pending_docs: List[str]

    # Node 3: Compliance Analysis outputs
    proposal: Optional[ComplianceProposal]

    # Node 4: Critic / Verification outputs
    critic_feedback: Optional[CriticFeedback]
    critic_feedback_history: Annotated[List[CriticFeedback], operator.add]
    critic_feedback_error: Optional[str]
    routing_target: Optional[str]
    retry_count: int
    max_retries: int

    # Node 5: Human Review Gate outputs
    human_review_required: bool
    human_review_reason: Optional[str]

    # Node 6: Finalization & Persistence outputs
    finding: Optional[AuditFinding]
    is_completed: bool
    execution_error: Optional[str]
    agent_errors: Annotated[List[str], operator.add]

    # Accumulated traces across all graph nodes
    traces: Annotated[List[AgentTraceEntry], operator.add]
