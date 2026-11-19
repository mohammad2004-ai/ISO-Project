import pytest
from pathlib import Path

from src.core.models import (
    ApplicableCriterion,
    ChecklistDefinition,
    DossierDocument,
    DossierManifest,
    EntityProfile,
    SourceLocator,
)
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
from src.engine.applicability_resolver import ApplicabilityResolver
from src.engine.candidate_retriever import CandidateRetriever
from src.engine.evidence_evaluator import EvidenceEvaluator
from src.registry.loader import DeclarativeRegistry


@pytest.fixture
def mock_registry(tmp_path):
    # Minimal in-memory registry or using default
    return DeclarativeRegistry()


@pytest.fixture
def it_faculty_entity(mock_registry):
    entity = mock_registry.get_entity("ZU-ENT-IT")
    assert entity is not None, "ZU-ENT-IT must exist in registry"
    return entity


@pytest.fixture
def college_checklist(mock_registry):
    chk = mock_registry.get_checklist("ZU-CHK-COLLEGE-2026")
    assert chk is not None, "ZU-CHK-COLLEGE-2026 must exist in registry"
    return chk


def test_applicability_unresolved_for_conditional_markers(it_faculty_entity, college_checklist, mock_registry):
    """CRITICAL INVARIANT: Conditional markers (**) MUST resolve to UNRESOLVED_APPLICABILITY

    until an auditor records an approved decision.
    """
    resolver = ApplicabilityResolver(mock_registry.get_applicability_rules())
    resolved = resolver.resolve_criteria(it_faculty_entity, college_checklist)

    # Check CHK-COL-23 (Calibration **) and CHK-COL-24 (Safety & Infection **)
    item_calib = next(c for c in resolved if c.item_code == "CHK-COL-23")
    item_infect = next(c for c in resolved if c.item_code == "CHK-COL-24")

    assert item_calib.is_conditional_flag is True
    assert item_calib.applicability_status == ApplicabilityStatus.UNRESOLVED_APPLICABILITY
    assert "غير محسوم" in item_calib.applicability_justification
    assert "PENDING_INSTITUTIONAL_APPROVAL" in item_calib.applicability_justification

    assert item_infect.is_conditional_flag is True
    assert item_infect.applicability_status == ApplicabilityStatus.UNRESOLVED_APPLICABILITY

    # Standard items (e.g. CHK-COL-01 Organizational Structure) must be APPLICABLE
    item_org = next(c for c in resolved if c.item_code == "CHK-COL-01")
    assert item_org.is_conditional_flag is False
    assert item_org.applicability_status == ApplicabilityStatus.APPLICABLE


def test_candidate_retrieval_similarity_decoupled_from_compliance():
    """CRITICAL INVARIANT: Text similarity is strictly candidate retrieval, NOT proof of compliance."""
    retriever = CandidateRetriever(min_similarity_threshold=0.50)

    criterion = ApplicableCriterion(
        criterion_id="CHK-COL-03",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=3,
        item_code="CHK-COL-03",
        criteria_text_verbatim="السياسة التعليمية",
        criteria_text_normalized="السياسه التعليميه",
        clause_reference="5.2",
        expected_evidence_hint="وثيقة السياسة التعليمية المعلنة والمعتمدة",
    )

    mock_locators = [
        SourceLocator(
            document_id="DOC-01",
            original_filename="policy.docx",
            file_hash_sha256="abc123hash",
            page_number=1,
            paragraph_index=2,
            verbatim_text="تعتمد كلية تكنولوجيا المعلومات السياسة التعليمية المقرة من مجلس الجامعة",
            normalized_text="تعتمد كليه تكنولوجيا المعلومات السياسه التعليميه المقره من مجلس الجامعه",
        ),
        SourceLocator(
            document_id="DOC-02",
            original_filename="random.docx",
            file_hash_sha256="def456hash",
            page_number=3,
            paragraph_index=5,
            verbatim_text="تقرير صيانة أجهزة التكييف والإنارة",
            normalized_text="تقرير صيانه اجهزه التكييف والاناره",
        ),
    ]

    candidates, max_sim, queries = retriever.retrieve_candidates(criterion, mock_locators)

    assert len(candidates) == 1
    assert candidates[0].document_id == "DOC-01"
    assert max_sim >= 0.70
    assert 0.0 <= max_sim <= 1.0


def test_missing_evidence_provenance_and_no_fake_locators():
    """CRITICAL INVARIANT: Missing evidence generates EVIDENCE_NOT_PROVIDED and an AbsenceProvenanceRecord.

    It must NEVER fabricate a fake SourceLocator or automatically declare a verified nonconformity.
    """
    evaluator = EvidenceEvaluator()

    criterion = ApplicableCriterion(
        criterion_id="CHK-COL-09",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=9,
        item_code="CHK-COL-09",
        criteria_text_verbatim="إدارة المخاطر والفرص",
        criteria_text_normalized="اداره المخاطر والفرص",
        clause_reference="6.1",
        expected_evidence_hint="سجل رصد وتقييم المخاطر الأكاديمية والتشغيلية",
        applicability_status=ApplicabilityStatus.APPLICABLE,
    )

    empty_manifest = DossierManifest(
        manifest_id="MAN-EMPTY-TEST",
        session_id="SESS-TEST-001",
        manifest_hash_sha256="11223344556677889900aabbccddeeff11223344556677889900aabbccddeeff",
        total_documents=1,
        documents=[
            DossierDocument(
                document_id="DOC-UNRELATED",
                original_filename="unrelated.docx",
                file_path="/test/unrelated.docx",
                file_hash_sha256="hash-unrelated-file-1234",
                file_size_bytes=5000,
                document_role=DocumentRole.AUDIT_EVIDENCE,
                intake_status=IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
            )
        ],
    )

    unrelated_locators = [
        SourceLocator(
            document_id="DOC-UNRELATED",
            original_filename="unrelated.docx",
            file_hash_sha256="hash-unrelated-file-1234",
            page_number=1,
            verbatim_text="قائمة أسماء الحضور في المعرض الفني السنوي",
            normalized_text="قائمه اسماء الحضور في المعرض الفني السنوي",
        )
    ]

    finding = evaluator.evaluate_criterion(
        session_id="SESS-TEST-001",
        criterion=criterion,
        dossier_manifest=empty_manifest,
        all_locators=unrelated_locators,
    )

    # 1. Verification status is ABSENT_FROM_DOSSIER
    assert finding.conclusion_category == AuditConclusionCategory.EVIDENCE_NOT_PROVIDED
    assert finding.verification_details is not None
    assert finding.verification_details.adequacy_status == EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER
    # Must NOT have fabricated any locators
    assert len(finding.verification_details.matched_locators) == 0

    # 2. Absence provenance record must be formally established
    assert finding.absence_provenance is not None
    assert finding.absence_provenance.dossier_manifest_hash == empty_manifest.manifest_hash_sha256
    assert "hash-unrelated-file-1234" in finding.absence_provenance.evaluated_document_hashes
    assert len(finding.absence_provenance.queries_executed) > 0

    # 3. System review state must be PROPOSED_BY_SYSTEM (human auditor has final authority)
    assert finding.review_state == HumanReviewState.PROPOSED_BY_SYSTEM


def test_conditional_item_evaluates_to_requires_human_review():
    """Criteria with UNRESOLVED_APPLICABILITY must produce REQUIRES_HUMAN_REVIEW."""
    evaluator = EvidenceEvaluator()

    conditional_crit = ApplicableCriterion(
        criterion_id="CHK-COL-23",
        template_id="ZU-CHK-COLLEGE-2026",
        sequence_order=23,
        item_code="CHK-COL-23",
        criteria_text_verbatim="آلية إدارة معايرة أجهزة الفحص والقياس**",
        criteria_text_normalized="اليه اداره معايره اجهزه الفحص والقياس",
        clause_reference="7.1.5",
        is_conditional_flag=True,
        applicability_status=ApplicabilityStatus.UNRESOLVED_APPLICABILITY,
        applicability_justification="المعيار موسوم بـ ** ويتطلب قرار مدقق",
    )

    manifest = DossierManifest(
        manifest_id="MAN-TEST",
        session_id="SESS-002",
        manifest_hash_sha256="aa" * 32,
        total_documents=0,
    )

    finding = evaluator.evaluate_criterion(
        session_id="SESS-002",
        criterion=conditional_crit,
        dossier_manifest=manifest,
        all_locators=[],
    )

    assert finding.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert "غير محسوم" in finding.summary_ar
