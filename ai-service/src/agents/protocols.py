import uuid
from datetime import datetime, timezone
from enum import Enum
from typing import Any, Dict, List, Optional, Tuple
from pydantic import BaseModel, Field, ValidationError, model_validator

from src.core.models import ApplicableCriterion, SourceLocator
from src.core.state_types import (
    ApplicabilityStatus,
    AuditConclusionCategory,
    DocumentRole,
    EvidenceAdequacyStatus,
    HumanReviewState,
)


class AgentRole(str, Enum):
    LEAD_ORCHESTRATOR = "LEAD_ORCHESTRATOR"
    APPLICABILITY_GOVERNANCE = "APPLICABILITY_GOVERNANCE"
    EVIDENCE_ANALYSIS = "EVIDENCE_ANALYSIS"
    COMPLIANCE_GAP = "COMPLIANCE_GAP"
    VERIFICATION_CRITIC = "VERIFICATION_CRITIC"
    HUMAN_REVIEW_GATE = "HUMAN_REVIEW_GATE"
    FINALIZATION_PERSISTENCE = "FINALIZATION_PERSISTENCE"


class AgentStatus(str, Enum):
    SUCCESS = "SUCCESS"
    RETRY_REQUESTED = "RETRY_REQUESTED"
    REJECTED = "REJECTED"
    ERROR = "ERROR"
    DEGRADED_NO_LLM = "DEGRADED_NO_LLM"


class VerbatimCitation(BaseModel):
    """An evidence citation strictly verified against real document source locators."""
    citation_id: str = Field(default_factory=lambda: f"CIT-{uuid.uuid4().hex[:8]}")
    document_id: str
    original_filename: str
    file_hash_sha256: str
    page_number: int
    paragraph_index: Optional[int] = None
    table_index: Optional[int] = None
    row_index: Optional[int] = None
    cell_index: Optional[int] = None
    verbatim_quote: str = Field(description="Must match word-for-word in the source document")

    exact_match_verified: bool = False
    document_role: DocumentRole = DocumentRole.AUDIT_EVIDENCE


class CriticVerdict(str, Enum):
    APPROVED = "APPROVED"
    REJECTED_UNGROUNDED_CITATION = "REJECTED_UNGROUNDED_CITATION"
    REJECTED_SIMILARITY_CONFLATION = "REJECTED_SIMILARITY_CONFLATION"
    REJECTED_CONDITIONAL_UNRESOLVED = "REJECTED_CONDITIONAL_UNRESOLVED"
    REJECTED_OCR_PENDING_CONFUSION = "REJECTED_OCR_PENDING_CONFUSION"
    REJECTED_HISTORICAL_REPORT_CONFUSION = "REJECTED_HISTORICAL_REPORT_CONFUSION"
    REJECTED_LOGICAL_GAP = "REJECTED_LOGICAL_GAP"
    REJECTED_AGENT_ERROR = "REJECTED_AGENT_ERROR"


class CriticFeedback(BaseModel):
    """Structured review and feedback from VerificationCriticAgent."""
    verdict: CriticVerdict
    is_approved: bool
    criticism_ar: str
    suggested_correction_ar: str
    target_agent: AgentRole
    iteration_number: int = 1

    @model_validator(mode="after")
    def _validate_consistency(self) -> "CriticFeedback":
        if self.iteration_number < 1:
            raise ValueError(f"iteration_number must be >= 1, got {self.iteration_number}")
        if not self.criticism_ar or not self.criticism_ar.strip():
            raise ValueError("criticism_ar must be non-empty")
        if not self.suggested_correction_ar or not self.suggested_correction_ar.strip():
            raise ValueError("suggested_correction_ar must be non-empty")
        if self.verdict == CriticVerdict.APPROVED and not self.is_approved:
            raise ValueError(
                "Contradictory CriticFeedback: verdict=APPROVED cannot have is_approved=False"
            )
        if self.verdict != CriticVerdict.APPROVED and self.is_approved:
            raise ValueError(
                f"Contradictory CriticFeedback: verdict={self.verdict.value} cannot have is_approved=True"
            )
        return self


def validate_critic_feedback(raw_feedback: Any) -> Tuple[Optional[CriticFeedback], Optional[str]]:
    """Strictly validates/coerces a raw critic_feedback value.

    Returns (CriticFeedback, None) if None or valid; returns (None, error_message) on
    malformed, missing-field, or contradictory feedback so callers fail safely instead
    of ignoring or misinterpreting corrupted state.
    """
    if raw_feedback is None:
        return None, None
    try:
        if isinstance(raw_feedback, CriticFeedback):
            # Re-validate to catch instances mutated or built with model_construct
            return CriticFeedback.model_validate(raw_feedback.model_dump()), None
        if isinstance(raw_feedback, dict):
            return CriticFeedback.model_validate(raw_feedback), None
        return (
            None,
            f"Malformed critic_feedback: expected CriticFeedback or dict, got {type(raw_feedback).__name__}",
        )
    except (ValidationError, ValueError) as exc:
        return None, f"Invalid critic_feedback: {exc}"


class ComplianceProposal(BaseModel):
    """Proposed finding formulated by ComplianceGapAnalysisAgent."""
    proposal_id: str = Field(default_factory=lambda: f"PROP-{uuid.uuid4().hex[:8]}")
    criterion_id: str
    conclusion_category: AuditConclusionCategory
    adequacy_status: EvidenceAdequacyStatus
    summary_ar: str
    detailed_rationale_ar: str
    citations: List[VerbatimCitation] = Field(default_factory=list)
    gap_analysis_ar: Optional[str] = None
    confidence_score: float = Field(ge=0.0, le=1.0, default=0.5)
    model_name: Optional[str] = None


class AgentTraceEntry(BaseModel):
    """Detailed audit trace for every agent execution step."""
    trace_id: str = Field(default_factory=lambda: f"TRC-{uuid.uuid4().hex[:8]}")
    session_id: str
    criterion_id: str
    agent_role: AgentRole
    status: AgentStatus
    model_name: Optional[str] = None
    execution_time_ms: float = 0.0
    input_summary: str
    output_summary: str
    critic_verdict: Optional[CriticVerdict] = None
    critic_notes: Optional[str] = None
    created_at: datetime = Field(default_factory=lambda: datetime.now(timezone.utc))


class OrchestratorCycleState(BaseModel):
    """State of an orchestration cycle for a single audit criterion."""
    session_id: str
    criterion: ApplicableCriterion
    all_locators: List[SourceLocator]
    dossier_manifest_hash: str
    ocr_required_filenames: List[str] = Field(default_factory=list)
    iteration: int = 1
    max_retries: int = 2
    traces: List[AgentTraceEntry] = Field(default_factory=list)
    final_proposal: Optional[ComplianceProposal] = None
    is_completed: bool = False
    requires_human_intervention: bool = False
    intervention_reason_ar: Optional[str] = None
