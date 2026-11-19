"""Shared deterministic evidence-signal classification helpers for MAS agents.

Distinguishes verified operational evidence from unapproved drafts, blank
templates, proposed plans, assertion-only text, negative/deficiency statements,
and inter-document conflicts without duplicating keyword logic across agents.
"""

import re
from typing import List, Optional

from pydantic import BaseModel, Field
from rapidfuzz import fuzz

from src.agents.protocols import VerbatimCitation
from src.core.normalization import normalize_arabic_for_search
from src.core.state_types import DocumentRole


_BLANK_TEMPLATE_PATTERNS = (
    re.compile(r"نموذج\s*فارغ"),
    re.compile(r"قالب\s*فارغ"),
    re.compile(r"استمارة\s*فارغة"),
    re.compile(r"\bblank\s+(?:form|template|checklist|sheet)\b", re.IGNORECASE),
    re.compile(r"\btemplate\s+only\b", re.IGNORECASE),
    re.compile(r"_{5,}|\.{6,}|\[\s{3,}\]"),
)

_UNAPPROVED_DRAFT_PATTERNS = (
    re.compile(r"(?:^|\s|\[|\(|/)مسودة(?:\s|$|\]|\)|\.|،)"),
    re.compile(r"غير\s+معتمد(?:ة)?"),
    re.compile(r"غير\s+موقع(?:ة)?"),
    re.compile(r"(?:قيد|تحت)\s+(?:الإعداد|المراجعة|الدراسة|الاعتماد)"),
    re.compile(r"بانتظار\s+الاعتماد"),
    re.compile(r"\b(?:unapproved|unsigned|draft\s+only|working\s+draft|pending\s+approval|not\s+yet\s+approved)\b", re.IGNORECASE),
    re.compile(r"\bdraft\b", re.IGNORECASE),
)

_PROPOSED_PLAN_PATTERNS = (
    re.compile(r"خطة\s+مقترحة"),
    re.compile(r"مقترح\s+(?:خطة|إجراء|تطوير|تحسين|سياسة)"),
    re.compile(r"توصية\s+مقترحة"),
    re.compile(r"\b(?:proposed\s+(?:plan|procedure|policy|draft)|proposal\s+for|planned\s+for)\b", re.IGNORECASE),
)

_NEGATIVE_FINDING_PATTERNS = (
    re.compile(r"(?:لا\s+يوجد|لا\s+توجد|لا\s+تتوفر|لم\s+يتم|لم\s+تتم|لم\s+ينفذ|لم\s+تُعتمد|لم\s+يُعتمد)"),
    re.compile(r"(?:غير\s+متوفر(?:ة)?|غير\s+مطبق(?:ة)?|غير\s+منفذ(?:ة)?|غير\s+مكتمل(?:ة)?)"),
    re.compile(r"(?:نقص\s+في|تقصير\s+في|مخالفة\s+لـ|فشل\s+في|متأخر\s+عن|متجاوز\s+للموعد)"),
    re.compile(
        r"\b(?:no\s+record|not\s+implemented|not\s+available|not\s+provided|"
        r"missing\s+(?:record|signature|evidence|log|plan)|failed\s+to|deficiency|overdue|non-?compliant)\b",
        re.IGNORECASE,
    ),
)

_APPROVAL_AND_PROOF_PATTERNS = (
    re.compile(r"(?<!غير\s)(?<!لم\s)معتمد(?:ة)?"),
    re.compile(r"(?<!غير\s)موقع(?:ة)?"),
    re.compile(r"(?:سجل|كشف|تقرير\s+تشغيلي|محضر\s+اجتماع|قرار\s+(?:إداري|مجلس)|بروتوكول|دليل|سياسة|خطة|إجراء)"),
    re.compile(r"\b(?:approved|signed|ratified|verified|executed|implemented|roster|log|protocol|record|policy|manual|20\d{2})\b", re.IGNORECASE),
)

_ASSERTION_ONLY_PATTERNS = (
    re.compile(r"^(?:نلتزم|تلتزم\s+(?:الوحدة|الجهة|الكلية|الدائرة|المركز)|سيتم\s+تطبيق|نتعهد)"),
    re.compile(r"\b(?:we\s+commit\s+to|will\s+be\s+implemented\s+in\s+the\s+future|intends\s+to)\b", re.IGNORECASE),
)


class EvidenceSignalAssessment(BaseModel):
    """Structured signal summary extracted deterministically from cited text."""

    is_blank_template: bool = False
    is_unapproved_draft: bool = False
    is_proposed_plan: bool = False
    is_negative_finding: bool = False
    is_assertion_only: bool = False
    has_approval_markers: bool = False
    flags: List[str] = Field(default_factory=list)
    summary_notes_ar: Optional[str] = None

    @property
    def blocks_auto_conforming(self) -> bool:
        return (
            self.is_blank_template
            or self.is_unapproved_draft
            or self.is_proposed_plan
            or self.is_negative_finding
            or self.is_assertion_only
        )


def assess_citation_signals(text: str, role: Optional[DocumentRole] = None) -> EvidenceSignalAssessment:
    """Classifies deterministic quality & governance signals for an evidence snippet."""
    cleaned = (text or "").strip()
    if not cleaned:
        return EvidenceSignalAssessment(flags=["EMPTY_TEXT"], summary_notes_ar="نص فارغ")

    is_blank = any(p.search(cleaned) for p in _BLANK_TEMPLATE_PATTERNS)
    is_draft = any(p.search(cleaned) for p in _UNAPPROVED_DRAFT_PATTERNS)
    is_proposed = any(p.search(cleaned) for p in _PROPOSED_PLAN_PATTERNS)
    is_negative = any(p.search(cleaned) for p in _NEGATIVE_FINDING_PATTERNS)
    has_proof = any(p.search(cleaned) for p in _APPROVAL_AND_PROOF_PATTERNS)
    is_assertion = any(p.search(cleaned) for p in _ASSERTION_ONLY_PATTERNS) and not has_proof

    flags: List[str] = []
    notes: List[str] = []
    if is_blank:
        flags.append("BLANK_TEMPLATE")
        notes.append("نموذج/قالب فارغ غير معبأ")
    if is_draft:
        flags.append("UNAPPROVED_DRAFT")
        notes.append("مسودة أو وثيقة غير معتمدة رسمياً")
    if is_proposed and not (has_proof and not is_draft):
        flags.append("PROPOSED_PLAN")
        notes.append("خطة مقترحة دون ما يثبت اعتمادها أو تنفيذها")
    if is_negative:
        flags.append("NEGATIVE_OR_DEFICIENCY")
        notes.append("النص يقرّ بغياب دليل أو وجود نقص/عدم مطابقة")
    if is_assertion:
        flags.append("ASSERTION_ONLY")
        notes.append("تصريح عام/التزام لفظي دون شواهد تنفيذية موثقة")
    if role in (DocumentRole.CHECKLIST, DocumentRole.REFERENCE_STANDARD):
        flags.append(f"NON_OPERATIONAL_ROLE:{role.value}")
        notes.append("نص من قائمة فحص أو معيار مرجعي وليس شاهداً تشغيلياً مستقلاً")

    return EvidenceSignalAssessment(
        is_blank_template=is_blank,
        is_unapproved_draft=is_draft,
        is_proposed_plan=is_proposed and not (has_proof and not is_draft),
        is_negative_finding=is_negative,
        is_assertion_only=is_assertion,
        has_approval_markers=has_proof and not (is_draft or is_blank or is_negative),
        flags=flags,
        summary_notes_ar="؛ ".join(notes) if notes else None,
    )


def detect_conflicting_citations(
    citations: List[VerbatimCitation],
    criterion_text: Optional[str] = None,
) -> Optional[str]:
    """Detects direct conflict when topically relevant direct-evidence citations contradict one another."""
    direct = [
        c for c in citations
        if c.document_role in (DocumentRole.AUDIT_EVIDENCE, DocumentRole.INSTRUCTION_MANUAL)
    ]
    if len(direct) < 2:
        return None

    if criterion_text:
        norm_crit = normalize_arabic_for_search(criterion_text)
        relevant = [
            c for c in direct
            if (fuzz.token_set_ratio(norm_crit, normalize_arabic_for_search(c.verbatim_quote)) / 100.0) >= 0.60
        ]
        # Only declare cross-document conflict when >=2 topically relevant docs disagree
        candidates = relevant if len(relevant) >= 2 else []
    else:
        candidates = direct

    if len(candidates) < 2:
        return None

    positive_docs: List[str] = []
    negative_or_unapproved_docs: List[str] = []

    for cit in candidates:
        sig = assess_citation_signals(cit.verbatim_quote, cit.document_role)
        if sig.is_negative_finding or sig.is_unapproved_draft or sig.is_blank_template:
            negative_or_unapproved_docs.append(f"{cit.original_filename} (ص {cit.page_number})")
        elif sig.has_approval_markers and not sig.blocks_auto_conforming:
            positive_docs.append(f"{cit.original_filename} (ص {cit.page_number})")

    if positive_docs and negative_or_unapproved_docs:
        return (
            "تضارب بين الأدلة المرفوعة: تشير وثيقة ("
            + "، ".join(positive_docs[:2])
            + ") إلى الاعتماد/التنفيذ، بينما تفيد وثيقة أخرى ("
            + "، ".join(negative_or_unapproved_docs[:2])
            + ") بعدم الاكتمال أو كونها مسودة/ناقصة."
        )
    return None

