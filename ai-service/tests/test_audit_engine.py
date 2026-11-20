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


def _make_legacy_test_criterion(text: str = "خطة التثقيف الصحي المعتمدة في المركز الصحي") -> ApplicableCriterion:
    from src.core.normalization import normalize_arabic_for_search
    return ApplicableCriterion(
        criterion_id="LEG-CRIT-1",
        template_id="ZU-CHK-ADMIN-2026",
        sequence_order=1,
        item_code="HC-8.5.1",
        criteria_text_verbatim=text,
        criteria_text_normalized=normalize_arabic_for_search(text),
        clause_reference="8.5.1",
        applicability_status=ApplicabilityStatus.APPLICABLE,
    )


def _make_legacy_doc_and_loc(
    doc_id: str,
    filename: str,
    text: str,
    role: DocumentRole = DocumentRole.AUDIT_EVIDENCE,
):
    from src.core.normalization import normalize_arabic_for_search
    doc = DossierDocument(
        document_id=doc_id,
        original_filename=filename,
        file_path=f"/test/{filename}",
        file_hash_sha256="a" * 64,
        file_size_bytes=512,
        document_role=role,
        intake_status=IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
    )
    loc = SourceLocator(
        document_id=doc_id,
        original_filename=filename,
        file_hash_sha256="a" * 64,
        page_number=1,
        paragraph_index=1,
        verbatim_text=text,
        normalized_text=normalize_arabic_for_search(text),
    )
    return doc, loc


def test_legacy_evaluator_high_similarity_and_similarity_independence(monkeypatch):
    """Remediation 02.1 (1, 2, 3, 10): High similarity (0.95) never yields CONFORMING; 0.95 vs 0.20 are identical."""
    evaluator = EvidenceEvaluator()
    crit = _make_legacy_test_criterion()
    doc, loc = _make_legacy_doc_and_loc(
        "DOC-LEG-1",
        "health_plan.pdf",
        "خطة التثقيف الصحي المعتمدة في المركز الصحي لعام 2026 وموقعة رسمياً.",
    )
    manifest = DossierManifest(
        manifest_id="MAN-LEG-1",
        session_id="SESS-LEG-1",
        manifest_hash_sha256="b" * 64,
        total_documents=1,
        documents=[doc],
    )

    # Evaluate identical candidate content with max_sim = 0.95 vs max_sim = 0.20
    monkeypatch.setattr(
        evaluator.retriever,
        "retrieve_candidates",
        lambda c, locs, excluded_document_ids=None: ([loc], 0.95, ["q"]),
    )
    finding_high = evaluator.evaluate_criterion("SESS-LEG-1", crit, manifest, [loc])

    monkeypatch.setattr(
        evaluator.retriever,
        "retrieve_candidates",
        lambda c, locs, excluded_document_ids=None: ([loc], 0.20, ["q"]),
    )
    finding_low = evaluator.evaluate_criterion("SESS-LEG-1", crit, manifest, [loc])

    assert finding_high.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
    assert finding_high.conclusion_category != AuditConclusionCategory.CONFORMING
    assert finding_high.verification_details is not None
    assert finding_high.verification_details.adequacy_status == EvidenceAdequacyStatus.PARTIAL
    assert finding_high.verification_details.candidate_similarity_score == 0.95
    assert finding_high.review_state == HumanReviewState.PROPOSED_BY_SYSTEM

    # Low similarity alone must NOT produce POTENTIAL_NONCONFORMITY; outcomes must be identical
    assert finding_low.conclusion_category == finding_high.conclusion_category
    assert finding_low.verification_details is not None
    assert finding_low.verification_details.adequacy_status == finding_high.verification_details.adequacy_status
    assert finding_low.verification_details.candidate_similarity_score == 0.20
    assert finding_low.review_state == HumanReviewState.PROPOSED_BY_SYSTEM


def test_legacy_evaluator_preserves_content_based_signals_and_role_guards(monkeypatch):
    """Remediation 02.1 (4, 5, 6, 7, 10): Negative evidence, drafts/templates/plans, and non-operational roles."""
    evaluator = EvidenceEvaluator()
    crit = _make_legacy_test_criterion()

    # 4. Explicit negative/deficiency evidence -> POTENTIAL_NONCONFORMITY + INSUFFICIENT
    neg_doc, neg_loc = _make_legacy_doc_and_loc(
        "DOC-NEG",
        "gap_note.txt",
        "لا يوجد سجل معتمد لتطبيق خطة التثقيف الصحي في المركز الصحي حتى تاريخه.",
    )
    neg_manifest = DossierManifest(
        manifest_id="MAN-NEG", session_id="SESS-NEG", manifest_hash_sha256="c" * 64, total_documents=1, documents=[neg_doc]
    )
    monkeypatch.setattr(
        evaluator.retriever, "retrieve_candidates", lambda c, locs, excluded_document_ids=None: ([neg_loc], 0.92, ["q"])
    )
    neg_finding = evaluator.evaluate_criterion("SESS-NEG", crit, neg_manifest, [neg_loc])
    assert neg_finding.conclusion_category == AuditConclusionCategory.POTENTIAL_NONCONFORMITY
    assert neg_finding.verification_details.adequacy_status == EvidenceAdequacyStatus.INSUFFICIENT
    assert neg_finding.review_state == HumanReviewState.PROPOSED_BY_SYSTEM

    # 5. Blank templates, drafts, proposed plans, assertion-only -> REQUIRES_HUMAN_REVIEW + INSUFFICIENT (never CONFORMING)
    non_proof_samples = [
        "نموذج فارغ للتدقيق _____ بدون تعبئة أو توقيع",
        "مسودة أولية غير معتمدة لخطة التثقيف الصحي قيد الإعداد",
        "proposed plan for future health education",
        "نلتزم بتطبيق كافة معايير الجودة في المركز الصحي",
    ]
    for i, sample_text in enumerate(non_proof_samples):
        d, l = _make_legacy_doc_and_loc(f"DOC-NP-{i}", f"np_{i}.docx", sample_text)
        m = DossierManifest(manifest_id=f"MAN-NP-{i}", session_id="SESS-NP", manifest_hash_sha256="d" * 64, total_documents=1, documents=[d])
        monkeypatch.setattr(
            evaluator.retriever, "retrieve_candidates", lambda c, locs, excluded_document_ids=None, _l=l: ([_l], 0.94, ["q"])
        )
        f = evaluator.evaluate_criterion("SESS-NP", crit, m, [l])
        assert f.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
        assert f.verification_details.adequacy_status == EvidenceAdequacyStatus.INSUFFICIENT
        assert f.review_state == HumanReviewState.PROPOSED_BY_SYSTEM

    # 6 & 7. Checklist/reference standards (INSUFFICIENT) and historical reports/website evals (PARTIAL) -> REQUIRES_HUMAN_REVIEW
    for role, expected_adequacy in (
        (DocumentRole.CHECKLIST, EvidenceAdequacyStatus.INSUFFICIENT),
        (DocumentRole.REFERENCE_STANDARD, EvidenceAdequacyStatus.INSUFFICIENT),
        (DocumentRole.AUDIT_REPORT, EvidenceAdequacyStatus.PARTIAL),
        (DocumentRole.WEBSITE_EVALUATION, EvidenceAdequacyStatus.PARTIAL),
    ):
        d, l = _make_legacy_doc_and_loc(
            f"DOC-{role.value}", f"{role.value.lower()}.pdf", "خطة التثقيف الصحي المعتمدة في المركز الصحي", role=role
        )
        m = DossierManifest(manifest_id=f"MAN-{role.value}", session_id="SESS-ROLE", manifest_hash_sha256="e" * 64, total_documents=1, documents=[d])
        monkeypatch.setattr(
            evaluator.retriever, "retrieve_candidates", lambda c, locs, excluded_document_ids=None, _l=l: ([_l], 0.96, ["q"])
        )
        f = evaluator.evaluate_criterion("SESS-ROLE", crit, m, [l])
        assert f.conclusion_category == AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
        assert f.verification_details.adequacy_status == expected_adequacy
        assert f.review_state == HumanReviewState.PROPOSED_BY_SYSTEM


def test_audit_pipeline_legacy_mode_reaches_decoupled_evaluator(tmp_path):
    """Remediation 02.1 (8, 9, 10): AuditPipeline.run_audit(..., use_multi_agent=False) uses decoupled legacy evaluator."""
    from src.core.models import AuditSession
    from src.storage.database import DatabaseManager
    from src.storage.repository import AuditRepository
    from src.workflow.audit_pipeline import AuditPipeline

    db_mgr = DatabaseManager(db_path=tmp_path / "legacy_pipe.db")
    repo = AuditRepository(manager=db_mgr)
    pipeline = AuditPipeline(repository=repo)

    session = pipeline.create_session(
        entity_id="ZU-ENT-HEALTH",
        checklist_id="ZU-CHK-ADMIN-2026",
        standard_id="ISO-21001-2025",
        lead_auditor="مدقق جودة",
    )

    dossier_dir = tmp_path / "synthetic_dossier"
    dossier_dir.mkdir()
    # Create a real text/docx file via python-docx so dossier ingestion works offline without external assets
    import docx as _docx
    doc_file = dossier_dir / "health_education_plan.docx"
    wdoc = _docx.Document()
    wdoc.add_paragraph("خطة التثقيف الصحي المعتمدة والموقعة من مدير المركز الصحي لعام 2026.")
    wdoc.save(str(doc_file))

    pipeline.ingest_dossier(session.session_id, dossier_dir)
    findings = pipeline.run_audit(session.session_id, use_multi_agent=False)

    assert len(findings) > 0
    for f in findings:
        assert f.review_state == HumanReviewState.PROPOSED_BY_SYSTEM
        assert f.conclusion_category != AuditConclusionCategory.CONFORMING
    assert any(f.conclusion_category == AuditConclusionCategory.EVIDENCE_NOT_PROVIDED for f in findings)

