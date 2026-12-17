import uuid
from datetime import datetime, timezone
from typing import List, Optional

from config.logging_config import logger
from src.agents.evidence_signals import assess_citation_signals, detect_conflicting_citations
from src.agents.protocols import VerbatimCitation
from src.core.models import (
    AbsenceProvenanceRecord,
    ApplicableCriterion,
    AuditFinding,
    DossierManifest,
    EvidenceVerification,
    SourceLocator,
)
from src.core.state_types import (
    ApplicabilityStatus,
    AuditConclusionCategory,
    DocumentRole,
    EvidenceAdequacyStatus,
    HumanReviewState,
    IntakeExtractionStatus,
)
from src.engine.candidate_retriever import CandidateRetriever


class EvidenceEvaluator:
    """Evaluates candidate evidence against audit criteria following the five-layer audit result model.

    CRITICAL RULES:
      1. NEVER equate missing evidence with a verified nonconformity.
         Missing evidence in the uploaded dossier generates an EVIDENCE_NOT_PROVIDED conclusion
         accompanied by an AbsenceProvenanceRecord, never a fake locator or an unverified nonconformity.
      2. High text similarity is only candidate retrieval, not proof of compliance.
         All system-generated conclusions are PROPOSED_BY_SYSTEM and require human auditor confirmation.
      3. UNRESOLVED_APPLICABILITY criteria strictly default to REQUIRES_HUMAN_REVIEW.
    """

    def __init__(self, candidate_retriever: Optional[CandidateRetriever] = None):
        self.retriever = candidate_retriever or CandidateRetriever()

    def evaluate_criterion(
        self,
        session_id: str,
        criterion: ApplicableCriterion,
        dossier_manifest: DossierManifest,
        all_locators: List[SourceLocator],
    ) -> AuditFinding:
        finding_id = f"FND-{uuid.uuid4().hex[:8]}"
        all_file_hashes = [d.file_hash_sha256 for d in dossier_manifest.documents]

        # Case 1: Criterion is conditionally unresolved (e.g. marker **)
        if criterion.applicability_status == ApplicabilityStatus.UNRESOLVED_APPLICABILITY:
            return AuditFinding(
                finding_id=finding_id,
                session_id=session_id,
                criterion_id=criterion.criterion_id,
                item_code=criterion.item_code,
                criteria_text=criterion.criteria_text_verbatim,
                clause_reference=criterion.clause_reference,
                conclusion_category=AuditConclusionCategory.REQUIRES_HUMAN_REVIEW,
                summary_ar=(
                    f"معيار غير محسوم الانطباق ({criterion.criteria_text_verbatim}). "
                    f"{criterion.applicability_justification or 'يتطلب قراراً موثقاً من المدقق.'}"
                ),
                review_state=HumanReviewState.PROPOSED_BY_SYSTEM,
                auditor_decision_rationale=None,
            )

        # Case 2: Criterion is documented as exempt
        if criterion.applicability_status == ApplicabilityStatus.EXEMPT_DOCUMENTED:
            return AuditFinding(
                finding_id=finding_id,
                session_id=session_id,
                criterion_id=criterion.criterion_id,
                item_code=criterion.item_code,
                criteria_text=criterion.criteria_text_verbatim,
                clause_reference=criterion.clause_reference,
                conclusion_category=AuditConclusionCategory.NOT_APPLICABLE,
                summary_ar=f"معيار غير منطبق رسمياً: {criterion.applicability_justification}",
                review_state=HumanReviewState.PROPOSED_BY_SYSTEM,
                auditor_decision_rationale="إعفاء تشغيلي موثق رسمياً",
            )

        # Case 3: Applicable criterion -> search for candidates in dossier (excluding checklist questions and standards)
        role_by_doc_id = {doc.document_id: doc.document_role for doc in dossier_manifest.documents}
        ocr_required_docs = [doc.original_filename for doc in dossier_manifest.documents if doc.intake_status == IntakeExtractionStatus.OCR_REQUIRED]
        checklist_or_std_doc_ids = {
            doc.document_id for doc in dossier_manifest.documents
            if doc.document_role in (DocumentRole.CHECKLIST, DocumentRole.REFERENCE_STANDARD)
        }

        candidates, max_sim, queries = self.retriever.retrieve_candidates(
            criterion, all_locators, excluded_document_ids=checklist_or_std_doc_ids
        )

        # Case 3A: No qualifying candidates found -> EVIDENCE_NOT_PROVIDED
        if not candidates:
            absence_record = AbsenceProvenanceRecord(
                absence_record_id=f"ABS-{uuid.uuid4().hex[:8]}",
                session_id=session_id,
                criterion_id=criterion.criterion_id,
                dossier_manifest_hash=dossier_manifest.manifest_hash_sha256,
                evaluated_document_hashes=all_file_hashes,
                queries_executed=queries,
                max_similarity_observed=max_sim,
                evaluated_at=datetime.now(timezone.utc),
                audit_conclusion="EVIDENCE_NOT_PROVIDED",
                explanatory_rationale=(
                    "لم يتم تقديم أدلة تثبت استيفاء هذا المعيار ضمن ملف الأدلة المرفوع بالنظام. "
                    "تم توثيق عملية البحث عبر سجل إثبات الغياب دون افتراض وجود وثائق غير مرفوعة. "
                    "لا يُعد ذلك تلقائياً حالة عدم مطابقة مؤكدة، بل يتطلب تحققاً ميدانياً من المدقق."
                ),
            )

            return AuditFinding(
                finding_id=finding_id,
                session_id=session_id,
                criterion_id=criterion.criterion_id,
                item_code=criterion.item_code,
                criteria_text=criterion.criteria_text_verbatim,
                clause_reference=criterion.clause_reference,
                conclusion_category=AuditConclusionCategory.EVIDENCE_NOT_PROVIDED,
                summary_ar="لم تتوفر وثائق كافية لإثبات تطبيق المعيار ضمن الملف المرفوع (يتطلب مراجعة أو تدقيق ميداني)",
                verification_details=EvidenceVerification(
                    verification_id=f"VER-{uuid.uuid4().hex[:8]}",
                    criterion_id=criterion.criterion_id,
                    candidate_similarity_score=max_sim,
                    adequacy_status=EvidenceAdequacyStatus.ABSENT_FROM_DOSSIER,
                    verification_notes=(
                        f"تم فحص {len(all_file_hashes)} ملف في الملف المرفوع. "
                        f"أعلى نسبة تطابق للمصطلحات كانت ({max_sim:.2f}) وهي دون حد الدلالة."
                    ),
                    matched_locators=[],
                ),
                absence_provenance=absence_record,
                review_state=HumanReviewState.PROPOSED_BY_SYSTEM,
            )

        # Case 3B: Candidates found -> Assess adequacy based on document roles and substantive text
        role_by_doc_id = {doc.document_id: doc.document_role for doc in dossier_manifest.documents}
        ocr_required_docs = [doc.original_filename for doc in dossier_manifest.documents if doc.intake_status == IntakeExtractionStatus.OCR_REQUIRED]

        # Filter out trivial fragments (e.g., short labels <= 10 chars like 'البرامج', 'الوسائط')
        substantive_candidates = [
            c for c in candidates 
            if len(c.verbatim_text.strip()) > 10
        ]

        if not substantive_candidates:
            # All candidates were trivial labels or empty echoes -> treat as missing operational evidence
            absence_record = AbsenceProvenanceRecord(
                absence_record_id=f"ABS-{uuid.uuid4().hex[:8]}",
                session_id=session_id,
                criterion_id=criterion.criterion_id,
                dossier_manifest_hash=dossier_manifest.manifest_hash_sha256,
                evaluated_document_hashes=all_file_hashes,
                queries_executed=queries,
                max_similarity_observed=max_sim,
                evaluated_at=datetime.now(timezone.utc),
                audit_conclusion="EVIDENCE_NOT_PROVIDED",
                explanatory_rationale=(
                    "المطابقات النصية المرصودة كانت مقتصرة على عناوين خلايا قصيرة أو مصطلحات عامة دون وثائق إثبات تشغيلية. "
                    "تم تصنيف النتيجة كعدم توفر أدلة كافية بالنظام لحين التحقق الميداني."
                ),
            )
            ocr_warn = f" (تنبيه: يتضمن ملف الأدلة وثائق ممسوحة ضوئياً بحاجة لمعالجة OCR: {', '.join(ocr_required_docs[:2])})" if ocr_required_docs else ""
            return AuditFinding(
                finding_id=finding_id,
                session_id=session_id,
                criterion_id=criterion.criterion_id,
                item_code=criterion.item_code,
                criteria_text=criterion.criteria_text_verbatim,
                clause_reference=criterion.clause_reference,
                conclusion_category=AuditConclusionCategory.EVIDENCE_NOT_PROVIDED,
                summary_ar=f"لم تتوفر وثائق تشغيلية كافية لإثبات تطبيق المعيار ضمن الملف المرفوع رقمياً.{ocr_warn}",
                verification_details=EvidenceVerification(
                    verification_id=f"VER-{uuid.uuid4().hex[:8]}",
                    criterion_id=criterion.criterion_id,
                    candidate_similarity_score=max_sim,
                    adequacy_status=EvidenceAdequacyStatus.INSUFFICIENT,
                    verification_notes=(
                        f"تم رصد {len(candidates)} مرشح نصي ولكنها مقتصرة على عناوين أو مجتزآت غير كافية لإثبات الامتثال."
                    ),
                    matched_locators=candidates,
                ),
                absence_provenance=absence_record,
                review_state=HumanReviewState.PROPOSED_BY_SYSTEM,
            )

        candidate_roles = [role_by_doc_id.get(c.document_id, DocumentRole.AUDIT_EVIDENCE) for c in substantive_candidates]
        only_checklist_or_standards = all(r in (DocumentRole.CHECKLIST, DocumentRole.REFERENCE_STANDARD) for r in candidate_roles)
        has_audit_report = any(r == DocumentRole.AUDIT_REPORT for r in candidate_roles)
        has_website_eval = any(r == DocumentRole.WEBSITE_EVALUATION for r in candidate_roles)
        has_direct_evidence = any(r in (DocumentRole.AUDIT_EVIDENCE, DocumentRole.INSTRUCTION_MANUAL) for r in candidate_roles)

        direct_candidates = [
            c for c in substantive_candidates
            if role_by_doc_id.get(c.document_id, DocumentRole.AUDIT_EVIDENCE) in (
                DocumentRole.AUDIT_EVIDENCE,
                DocumentRole.INSTRUCTION_MANUAL,
            )
        ]
        direct_signals = [
            assess_citation_signals(
                c.verbatim_text,
                role_by_doc_id.get(c.document_id, DocumentRole.AUDIT_EVIDENCE),
            )
            for c in direct_candidates
        ]
        all_direct_non_proof = bool(direct_signals) and all(s.blocks_auto_conforming for s in direct_signals)
        has_negative_signal = any(s.is_negative_finding for s in direct_signals)
        combined_signal_note = "؛ ".join(
            dict.fromkeys(s.summary_notes_ar for s in direct_signals if s.summary_notes_ar)
        )

        conflict_cits = [
            VerbatimCitation(
                document_id=c.document_id,
                original_filename=c.original_filename,
                file_hash_sha256=c.file_hash_sha256,
                page_number=c.page_number,
                paragraph_index=c.paragraph_index,
                verbatim_quote=c.verbatim_text,
                document_role=role_by_doc_id.get(c.document_id, DocumentRole.AUDIT_EVIDENCE),
                exact_match_verified=True,
            )
            for c in substantive_candidates
        ]
        conflict_msg = detect_conflicting_citations(conflict_cits, criterion.criteria_text_verbatim)

        ocr_warning = f" (تنبيه: يتضمن ملف الأدلة وثائق ممسوحة ضوئياً بحاجة لمعالجة OCR: {', '.join(ocr_required_docs[:2])})" if ocr_required_docs else ""

        if only_checklist_or_standards:
            # Echo against the checklist template or standard itself -> NOT independent proof of compliance
            adequacy = EvidenceAdequacyStatus.INSUFFICIENT
            conclusion = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
            summary = (
                f"المواضع النصية المسترجعة (درجة التقارب الاسترشادية: {max_sim:.2f}) مأخوذة من استمارة قائمة الفحص أو المعيار المرجعي وليست وثائق إثبات تشغيلية مستقلة. "
                f"تتطلب تقديم أدلة تطبيقية وقرار مدقق.{ocr_warning}"
            )
        elif has_audit_report and not has_direct_evidence:
            # Found in a previous audit report -> reference material, NOT automatically verified ground truth
            adequacy = EvidenceAdequacyStatus.PARTIAL
            conclusion = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
            summary = (
                f"عُثر على إشارة في تقرير تدقيق سابق (أصل مرجعي للاسترشاد، درجة التقارب الاسترشادية: {max_sim:.2f}). "
                f"تقارير التدقيق السابقة هي أصول مرجعية ولا تُعد دليلاً قطعياً تلقائياً على الامتثال؛ يتطلب مراجعة وقرار المدقق.{ocr_warning}"
            )
        elif has_website_eval and not has_direct_evidence:
            # Found in a website evaluation checklist -> checks web publishing, not operational compliance
            adequacy = EvidenceAdequacyStatus.PARTIAL
            conclusion = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
            summary = (
                f"عُثر على قرائن في نموذج تقييم معلومات الموقع الإلكتروني (درجة التقارب الاسترشادية: {max_sim:.2f}). "
                f"تقييم الموقع يثبت النشر الإلكتروني ولا يُغني عن الوثائق التشغيلية المعتمدة لنظام الجودة؛ يتطلب مراجعة وقرار المدقق.{ocr_warning}"
            )
        elif conflict_msg:
            adequacy = EvidenceAdequacyStatus.PARTIAL
            conclusion = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
            summary = (
                f"رُصد تضارب بين الوثائق المرفوعة حول تطبيق المعيار؛ يتطلب مراجعة مدقق الجودة. "
                f"({conflict_msg}){ocr_warning}"
            )
        elif has_direct_evidence and all_direct_non_proof and has_negative_signal:
            adequacy = EvidenceAdequacyStatus.INSUFFICIENT
            conclusion = AuditConclusionCategory.POTENTIAL_NONCONFORMITY
            summary = (
                f"النصوص المسترجعة تشير إلى عدم تطبيق أو نقص في متطلبات المعيار ({combined_signal_note or 'نقص دليل'}). "
                f"عدم مطابقة محتملة بانتظار قرار المدقق.{ocr_warning}"
            )
        elif has_direct_evidence and all_direct_non_proof:
            adequacy = EvidenceAdequacyStatus.INSUFFICIENT
            conclusion = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
            summary = (
                f"الوثيقة المرفوعة ليست دليلاً تشغيلياً معتمداً ({combined_signal_note or 'مسودة/قالب/مقترح'})؛ "
                f"يتطلب مراجعة مدقق الجودة.{ocr_warning}"
            )
        elif has_direct_evidence:
            adequacy = EvidenceAdequacyStatus.PARTIAL
            conclusion = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
            summary = (
                f"تم استرجاع {len(substantive_candidates)} موضع نصي مرشح في وثائق الأدلة التشغيلية "
                f"(درجة التقارب الاسترشادية: {max_sim:.2f})؛ يتطلب التحقق الموضوعي من الكفاية والتطبيق الفعلي بواسطة مدقق الجودة.{ocr_warning}"
            )
        else:
            adequacy = EvidenceAdequacyStatus.INSUFFICIENT
            conclusion = AuditConclusionCategory.REQUIRES_HUMAN_REVIEW
            summary = (
                f"لم يتوفر دليل تشغيلي مباشر كافٍ للحكم الآلي؛ يتطلب مراجعة مدقق الجودة.{ocr_warning}"
            )

        verification = EvidenceVerification(
            verification_id=f"VER-{uuid.uuid4().hex[:8]}",
            criterion_id=criterion.criterion_id,
            candidate_similarity_score=max_sim,
            adequacy_status=adequacy,
            verification_notes=(
                f"تم رصد {len(candidates)} مرشح استدلال. "
                "تنبيه: درجة التطابق تعكس تقارب النصوص وليست دليلاً قطعياً على استيفاء متطلبات الآيزو."
            ),
            matched_locators=candidates,
        )

        return AuditFinding(
            finding_id=finding_id,
            session_id=session_id,
            criterion_id=criterion.criterion_id,
            item_code=criterion.item_code,
            criteria_text=criterion.criteria_text_verbatim,
            clause_reference=criterion.clause_reference,
            conclusion_category=conclusion,
            summary_ar=summary,
            verification_details=verification,
            absence_provenance=None,
            review_state=HumanReviewState.PROPOSED_BY_SYSTEM,
        )
