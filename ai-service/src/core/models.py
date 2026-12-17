from datetime import date, datetime, timezone
from typing import Any, Dict, List, Optional
from pydantic import BaseModel, Field

from src.core.state_types import (
    ApplicabilityStatus,
    AuditConclusionCategory,
    DocumentRole,
    EntityType,
    EvidenceAdequacyStatus,
    GovernanceStatus,
    HumanReviewState,
    IntakeExtractionStatus,
)


class SourceLocator(BaseModel):
    """Immutable exact provenance tracker pointing to an extracted document segment."""

    document_id: str = Field(description="Unique ID of the parent document")
    original_filename: str = Field(description="Original filename at intake")
    file_hash_sha256: str = Field(description="SHA-256 hash of the parent file")
    page_number: Optional[int] = Field(default=1, description="1-indexed page number where available")
    table_index: Optional[int] = Field(default=None, description="0-indexed table index in document")
    row_index: Optional[int] = Field(default=None, description="0-indexed row index in table")
    cell_index: Optional[int] = Field(default=None, description="0-indexed cell index in row")
    paragraph_index: Optional[int] = Field(default=None, description="0-indexed paragraph index in document")
    verbatim_text: str = Field(description="Exact unmodified raw text extracted from source")
    normalized_text: str = Field(description="Orthographically normalized text for retrieval")


class AbsenceProvenanceRecord(BaseModel):
    """Formal provenance tracking record for EVIDENCE_NOT_PROVIDED findings.

    Proves that an evidence item was missing by documenting the exact session manifest,
    the evaluated document hashes, and the search queries that yielded zero qualifying matches.
    Guarantees no fake SourceLocators are created for absent documentation.
    """

    absence_record_id: str
    session_id: str
    criterion_id: str
    expected_requirement_id: Optional[str] = None
    dossier_manifest_hash: str = Field(description="SHA-256 of the entire submitted session dossier manifest")
    evaluated_document_hashes: List[str] = Field(default_factory=list, description="List of file hashes scanned")
    queries_executed: List[str] = Field(default_factory=list, description="Keywords/tokens used in search")
    max_similarity_observed: float = Field(default=0.0, description="Highest similarity score seen across dossier")
    evaluated_at: datetime = Field(default_factory=lambda: datetime.now(timezone.utc))
    audit_conclusion: str = "EVIDENCE_NOT_PROVIDED"
    explanatory_rationale: str = Field(
        default="لم يتم تقديم وثائق تثبت تطبيق المعيار ضمن ملف الأدلة المرفوع بالنظام"
    )


class DossierDocument(BaseModel):
    """Metadata and extraction status for a single ingested document."""

    document_id: str
    original_filename: str
    file_path: str
    file_hash_sha256: str
    file_size_bytes: int
    document_role: DocumentRole = DocumentRole.AUDIT_EVIDENCE
    intake_status: IntakeExtractionStatus = IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED
    page_count: int = 1
    table_count: int = 0
    paragraph_count: int = 0
    ocr_status_message: Optional[str] = None
    ingested_at: datetime = Field(default_factory=lambda: datetime.now(timezone.utc))


class DossierManifest(BaseModel):
    """Immutable snapshot of all documents submitted for an audit session."""

    manifest_id: str
    session_id: str
    manifest_hash_sha256: str = Field(description="Deterministic hash over sorted child document hashes")
    total_documents: int = 0
    created_at: datetime = Field(default_factory=lambda: datetime.now(timezone.utc))
    documents: List[DossierDocument] = Field(default_factory=list)


class ApplicableCriterion(BaseModel):
    """An authoritative audit checklist item bound to an audit session."""

    criterion_id: str
    template_id: str
    sequence_order: int
    item_code: str
    criteria_text_verbatim: str
    criteria_text_normalized: str
    clause_reference: str
    is_conditional_flag: bool = False
    applicability_rule_id: Optional[str] = None
    expected_evidence_hint: Optional[str] = None
    applicability_status: ApplicabilityStatus = ApplicabilityStatus.APPLICABLE
    applicability_justification: Optional[str] = None


class ExpectedEvidenceRequirement(BaseModel):
    """A specific evidence artifact expected to substantiate an audit criterion."""

    requirement_id: str
    criterion_id: str
    title_ar: str
    is_mandatory: bool = True
    evidence_type_hint: Optional[str] = None


class EvidenceVerification(BaseModel):
    """Results of searching and assessing evidence for a single criterion."""

    verification_id: str
    criterion_id: str
    candidate_similarity_score: float = Field(ge=0.0, le=1.0, description="RapidFuzz token score (similarity, NOT compliance)")
    adequacy_status: EvidenceAdequacyStatus
    verification_notes: str
    matched_locators: List[SourceLocator] = Field(default_factory=list)


class EpistemicBreakdown(BaseModel):
    """Explicit separation between verified facts, unsupported claims, uncertainties, and errors."""

    verified_facts: List[str] = Field(default_factory=list)
    unsupported_claims: List[str] = Field(default_factory=list)
    uncertainties: List[str] = Field(default_factory=list)
    agent_errors: List[str] = Field(default_factory=list)
    advisory_notice: str = (
        "مخرجات النظام استشارية فقط؛ الصلاحية النهائية لاعتماد نتائج التدقيق محفوظة لمدقق الجودة البشري."
    )


class AuditFinding(BaseModel):
    """A formal audit finding representing the evaluation of a checklist criterion."""

    finding_id: str
    session_id: str
    criterion_id: str
    item_code: str
    criteria_text: str
    clause_reference: str
    conclusion_category: AuditConclusionCategory
    summary_ar: str
    verification_details: Optional[EvidenceVerification] = None
    absence_provenance: Optional[AbsenceProvenanceRecord] = None
    review_state: HumanReviewState = HumanReviewState.PROPOSED_BY_SYSTEM
    advisory_only: bool = True
    epistemic_breakdown: Optional[EpistemicBreakdown] = None
    critic_verdict: Optional[str] = None
    critic_notes: Optional[str] = None
    auditor_decision_rationale: Optional[str] = None
    auditor_username: Optional[str] = None
    reviewed_at: Optional[datetime] = None


class ReviewAuditTrailEntry(BaseModel):
    """Append-only, SHA-256 hash-chained ledger entry for human auditor overrides."""

    entry_id: str
    session_id: str
    finding_id: str
    entry_sequence: int
    previous_category: AuditConclusionCategory
    new_category: AuditConclusionCategory
    actor_username: str
    actor_role: str
    override_reason: str
    timestamp_utc: str
    previous_entry_hash: str
    entry_hash_sha256: str


class EntityProfile(BaseModel):
    """Declarative profile for an organizational unit at Zarqa University."""

    entity_id: str
    name_ar: str
    name_en: str
    entity_type: EntityType
    parent_id: Optional[str] = "ZU-ROOT"
    is_active: bool = True
    operational_profile: Dict[str, Any] = Field(default_factory=dict)
    assigned_checklists: List[Dict[str, str]] = Field(default_factory=list)


class ChecklistDefinition(BaseModel):
    """Declarative definition of an internal audit checklist template."""

    checklist_id: str
    title_ar: str
    version: str
    applicable_entity_types: List[EntityType] = Field(default_factory=list)
    governance_status: GovernanceStatus = GovernanceStatus.DOCUMENTED_IN_WORKING_DRAFT
    items: List[Dict[str, Any]] = Field(default_factory=list)


class ReferenceStandard(BaseModel):
    """Declarative definition of a reference management standard."""

    standard_id: str
    standard_name_ar: str
    standard_name_en: str
    edition_year: str
    governance_status: GovernanceStatus = GovernanceStatus.DOCUMENTED_IN_WORKING_DRAFT
    clauses: List[Dict[str, str]] = Field(default_factory=list)


class AuditSession(BaseModel):
    """An internal audit session instance."""

    session_id: str
    entity_id: str
    checklist_id: str
    checklist_version: str
    standard_id: str
    standard_edition: str
    audit_type: str = "دوري"
    audit_date: date = Field(default_factory=date.today)
    lead_auditor: str = "غير محدد"
    audit_team: Optional[str] = None
    dossier_manifest_id: Optional[str] = None
    status: str = "DRAFT"
    created_at: datetime = Field(default_factory=lambda: datetime.now(timezone.utc))
