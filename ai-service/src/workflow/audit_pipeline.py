import os
import uuid
from datetime import date, datetime, timezone
from pathlib import Path
from typing import Any, Dict, List, Optional, Tuple, Union

from config.logging_config import logger
from src.core.exceptions import RegistryError, StorageError
from src.core.models import (
    ApplicableCriterion,
    AuditFinding,
    AuditSession,
    ChecklistDefinition,
    DossierManifest,
    EntityProfile,
    ReviewAuditTrailEntry,
    SourceLocator,
)
from src.core.state_types import (
    AuditConclusionCategory,
    DocumentRole,
    HumanReviewState,
)
from config.settings import settings
from src.agents.orchestrator import LeadOrchestratorAgent
from src.engine.applicability_resolver import ApplicabilityResolver
from src.engine.candidate_retriever import CandidateRetriever
from src.engine.evidence_evaluator import EvidenceEvaluator
from src.ingestion.dossier_scanner import scan_and_ingest_directory
from src.registry.loader import DeclarativeRegistry, registry as default_registry
from src.storage.repository import AuditRepository


class AuditPipeline:
    """Orchestrates the complete internal audit workflow from intake to human review."""

    def __init__(
        self,
        registry: Optional[DeclarativeRegistry] = None,
        repository: Optional[AuditRepository] = None,
        resolver: Optional[ApplicabilityResolver] = None,
        retriever: Optional[CandidateRetriever] = None,
        evaluator: Optional[EvidenceEvaluator] = None,
        orchestrator: Optional[LeadOrchestratorAgent] = None,
    ):
        self.registry = registry or default_registry
        self.repository = repository or AuditRepository()
        self.resolver = resolver or ApplicabilityResolver(self.registry.get_applicability_rules())
        self.retriever = retriever or CandidateRetriever()
        self.evaluator = evaluator or EvidenceEvaluator(self.retriever)
        self.orchestrator = orchestrator or LeadOrchestratorAgent(repository=self.repository)


    def create_session(
        self,
        entity_id: str,
        checklist_id: str,
        standard_id: str = "ISO-21001-2025",
        standard_edition: str = "2025",
        lead_auditor: str = "رئيس فريق التدقيق الداخلي",
        audit_team: Optional[str] = "فريق الجودة والاعتماد الأكاديمي",
        audit_type: str = "دوري",
        session_id: Optional[str] = None,
    ) -> AuditSession:
        """Initializes and persists a new audit session for a target entity."""
        entity = self.registry.get_entity(entity_id)
        if not entity:
            raise RegistryError(f"Entity not found in registry: {entity_id}")

        checklist = self.registry.get_checklist(checklist_id)
        if not checklist:
            raise RegistryError(f"Checklist not found in registry: {checklist_id}")

        sess_id = session_id or f"SESS-{uuid.uuid4().hex[:8]}"
        session = AuditSession(
            session_id=sess_id,
            entity_id=entity_id,
            checklist_id=checklist_id,
            checklist_version=checklist.version,
            standard_id=standard_id,
            standard_edition=standard_edition,
            audit_type=audit_type,
            audit_date=date.today(),
            lead_auditor=lead_auditor,
            audit_team=audit_team,
            status="DRAFT",
            created_at=datetime.now(timezone.utc),
        )

        self.repository.save_audit_session(session)
        logger.info(f"Initialized audit session '{sess_id}' for entity '{entity.name_ar}'.")
        return session

    def ingest_dossier(
        self,
        session_id: str,
        dossier_path: Union[str, Path],
        role: DocumentRole = DocumentRole.AUDIT_EVIDENCE,
    ) -> Tuple[DossierManifest, List[SourceLocator]]:
        """Scans and extracts documents from a dossier directory, ignoring lock files."""
        path = Path(dossier_path)
        if not path.is_dir():
            raise FileNotFoundError(f"Dossier directory not found: {dossier_path}")

        manifest, locators = scan_and_ingest_directory(path, session_id=session_id)
        self.repository.save_dossier_manifest(manifest, locators)

        # Update session with manifest link
        sess_data = self.repository.get_audit_session(session_id)
        if sess_data:
            session = AuditSession(**sess_data)
            session.dossier_manifest_id = manifest.manifest_id
            self.repository.save_audit_session(session)

        return manifest, locators

    def run_audit(
        self,
        session_id: str,
        dossier_path: Optional[Union[str, Path]] = None,
        existing_manifest: Optional[DossierManifest] = None,
        existing_locators: Optional[List[SourceLocator]] = None,
        use_multi_agent: Optional[bool] = None,
    ) -> List[AuditFinding]:
        """Executes evaluation across the multi-agent system (or legacy pipeline if disabled)."""
        sess_dict = self.repository.get_audit_session(session_id)
        if not sess_dict:
            raise StorageError(f"Session '{session_id}' not found in database.")

        entity = self.registry.get_entity(sess_dict["entity_id"])
        checklist = self.registry.get_checklist(sess_dict["checklist_id"])
        if not entity or not checklist:
            raise RegistryError("Entity or Checklist missing from registry.")

        # Step 1: Ensure dossier is ingested
        manifest = existing_manifest
        locators = existing_locators or []

        if not manifest and dossier_path:
            manifest, locators = self.ingest_dossier(session_id, dossier_path)
        elif not manifest:
            manifest = DossierManifest(
                manifest_id=f"MAN-{uuid.uuid4().hex[:8]}",
                session_id=session_id,
                manifest_hash_sha256="0" * 64,
                total_documents=0,
                created_at=datetime.now(timezone.utc),
                documents=[],
            )
            self.repository.save_dossier_manifest(manifest, [])

        is_multi_agent = settings.MULTI_AGENT_ENABLED if use_multi_agent is None else use_multi_agent

        if is_multi_agent:
            # Step 2: Execute Multi-Agent Audit via LeadOrchestratorAgent
            findings, _traces = self.orchestrator.execute_audit(
                session_id=session_id,
                entity=entity,
                checklist=checklist,
                dossier_manifest=manifest,
                all_locators=locators,
            )
        else:
            # Legacy sequential rule-engine execution
            resolved_criteria = self.resolver.resolve_criteria(entity, checklist)
            findings: List[AuditFinding] = []
            for crit in resolved_criteria:
                finding = self.evaluator.evaluate_criterion(
                    session_id=session_id,
                    criterion=crit,
                    dossier_manifest=manifest,
                    all_locators=locators,
                )
                findings.append(finding)
            self.repository.save_audit_findings(findings)

        # Mark session active
        session = AuditSession(**sess_dict)
        session.status = "COMPLETED_INITIAL_EVALUATION"
        session.dossier_manifest_id = manifest.manifest_id
        self.repository.save_audit_session(session)

        logger.info(
            f"Audit evaluation completed for session '{session_id}' (Multi-Agent={is_multi_agent}): "
            f"{len(findings)} findings generated."
        )
        return findings

    def get_agent_traces(self, session_id: str) -> List[Dict[str, Any]]:
        """Returns all agent execution traces for the specified session."""
        return self.repository.get_agent_traces_for_session(session_id)


    def record_human_override(
        self,
        session_id: str,
        finding_id: str,
        new_category: AuditConclusionCategory,
        actor_username: str,
        actor_role: str,
        override_reason: str,
        previous_category: Optional[AuditConclusionCategory] = None,
    ) -> ReviewAuditTrailEntry:
        """Applies a human auditor decision and records it in the hash-chained ledger."""
        if previous_category is None:
            findings = self.repository.list_findings_for_session(session_id)
            current_fnd = next((f for f in findings if f["finding_id"] == finding_id), None)
            if current_fnd:
                previous_category = AuditConclusionCategory(current_fnd["conclusion_category"])
            else:
                previous_category = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW

        return self.repository.record_review_override(
            session_id=session_id,
            finding_id=finding_id,
            previous_category=previous_category,
            new_category=new_category,
            actor_username=actor_username,
            actor_role=actor_role,
            override_reason=override_reason,
        )

    def get_findings(self, session_id: str) -> List[Dict[str, Any]]:
        return self.repository.list_findings_for_session(session_id)

    def verify_integrity(self, session_id: str) -> Tuple[bool, Optional[str]]:
        return self.repository.verify_session_audit_trail(session_id)
