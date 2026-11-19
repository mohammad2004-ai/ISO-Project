from enum import Enum


class EntityType(str, Enum):
    ACADEMIC_FACULTY = "ACADEMIC_FACULTY"
    ACADEMIC_DEPARTMENT = "ACADEMIC_DEPARTMENT"
    ADMINISTRATIVE_UNIT = "ADMINISTRATIVE_UNIT"
    DEANSHIP = "DEANSHIP"
    SPECIALIZED_CENTER = "SPECIALIZED_CENTER"
    HEALTH_FACILITY = "HEALTH_FACILITY"

    @property
    def ar_label(self) -> str:
        labels = {
            "ACADEMIC_FACULTY": "كلية أكاديمية",
            "ACADEMIC_DEPARTMENT": "قسم أكاديمي",
            "ADMINISTRATIVE_UNIT": "وحدة / دائرة إدارية",
            "DEANSHIP": "عمادة",
            "SPECIALIZED_CENTER": "مركز متخصص",
            "HEALTH_FACILITY": "مرفق صحي / عيادة",
        }
        return labels.get(self.value, self.value)


class ApplicabilityStatus(str, Enum):
    APPLICABLE = "APPLICABLE"
    EXEMPT_DOCUMENTED = "EXEMPT_DOCUMENTED"
    UNRESOLVED_APPLICABILITY = "UNRESOLVED_APPLICABILITY"

    @property
    def ar_label(self) -> str:
        labels = {
            "APPLICABLE": "منطبق",
            "EXEMPT_DOCUMENTED": "معفى موثق",
            "UNRESOLVED_APPLICABILITY": "غير محسوم - يتطلب قرار مدقق",
        }
        return labels.get(self.value, self.value)


class IntakeExtractionStatus(str, Enum):
    SUBMITTED_AND_EXTRACTED = "SUBMITTED_AND_EXTRACTED"
    NOT_SUBMITTED = "NOT_SUBMITTED"
    OCR_REQUIRED = "OCR_REQUIRED"
    EXTRACTION_FAILED = "EXTRACTION_FAILED"

    @property
    def ar_label(self) -> str:
        labels = {
            "SUBMITTED_AND_EXTRACTED": "تم الاستخراج بنجاح",
            "NOT_SUBMITTED": "غير مرفوع بالنظام",
            "OCR_REQUIRED": "ملف ممسوح ضوئياً - يتطلب معالجة ضوئية",
            "EXTRACTION_FAILED": "فشل في معالجة الملف",
        }
        return labels.get(self.value, self.value)


class EvidenceAdequacyStatus(str, Enum):
    SUFFICIENT = "SUFFICIENT"
    PARTIAL = "PARTIAL"
    INSUFFICIENT = "INSUFFICIENT"
    ABSENT_FROM_DOSSIER = "ABSENT_FROM_DOSSIER"

    @property
    def ar_label(self) -> str:
        labels = {
            "SUFFICIENT": "كافٍ ومكتمل",
            "PARTIAL": "جزئي أو ناقص",
            "INSUFFICIENT": "غير كافٍ",
            "ABSENT_FROM_DOSSIER": "غير متوفر بالملف المرفوع",
        }
        return labels.get(self.value, self.value)


class AuditConclusionCategory(str, Enum):
    CONFORMING = "CONFORMING"
    POTENTIAL_NONCONFORMITY = "POTENTIAL_NONCONFORMITY"
    VERIFIED_NONCONFORMITY = "VERIFIED_NONCONFORMITY"
    EVIDENCE_NOT_PROVIDED = "EVIDENCE_NOT_PROVIDED"
    OPPORTUNITY_FOR_IMPROVEMENT = "OPPORTUNITY_FOR_IMPROVEMENT"
    OBSERVATION = "OBSERVATION"
    NOT_APPLICABLE = "NOT_APPLICABLE"
    REQUIRES_HUMAN_REVIEW = "REQUIRES_HUMAN_REVIEW"

    @property
    def ar_label(self) -> str:
        labels = {
            "CONFORMING": "مطابق",
            "POTENTIAL_NONCONFORMITY": "حالة عدم مطابقة محتملة",
            "VERIFIED_NONCONFORMITY": "حالة عدم مطابقة مؤكدة",
            "EVIDENCE_NOT_PROVIDED": "أدلة غير متوفرة بالنظام",
            "OPPORTUNITY_FOR_IMPROVEMENT": "فرصة تحسين",
            "OBSERVATION": "ملاحظة",
            "NOT_APPLICABLE": "غير منطبق",
            "REQUIRES_HUMAN_REVIEW": "يتطلب مراجعة بشرية",
        }
        return labels.get(self.value, self.value)


class HumanReviewState(str, Enum):
    PROPOSED_BY_SYSTEM = "PROPOSED_BY_SYSTEM"
    CONFIRMED_BY_AUDITOR = "CONFIRMED_BY_AUDITOR"
    OVERRIDDEN_BY_AUDITOR = "OVERRIDDEN_BY_AUDITOR"
    REJECTED = "REJECTED"

    @property
    def ar_label(self) -> str:
        labels = {
            "PROPOSED_BY_SYSTEM": "اقتراح أولي من النظام",
            "CONFIRMED_BY_AUDITOR": "معتمد من المدقق",
            "OVERRIDDEN_BY_AUDITOR": "معدّل بقرار المدقق",
            "REJECTED": "مرفوض",
        }
        return labels.get(self.value, self.value)


class GovernanceStatus(str, Enum):
    OFFICIALLY_APPROVED = "OFFICIALLY_APPROVED"
    DOCUMENTED_IN_WORKING_DRAFT = "DOCUMENTED_IN_WORKING_DRAFT"
    PROPOSED_UNVERIFIED = "PROPOSED_UNVERIFIED"

    @property
    def ar_label(self) -> str:
        labels = {
            "OFFICIALLY_APPROVED": "معتمد رسمياً",
            "DOCUMENTED_IN_WORKING_DRAFT": "مسودة عمل غير معتمدة رسمياً",
            "PROPOSED_UNVERIFIED": "مقترح غير معتمد",
        }
        return labels.get(self.value, self.value)


class DocumentRole(str, Enum):
    CHECKLIST = "CHECKLIST"
    AUDIT_REPORT = "AUDIT_REPORT"
    WEBSITE_EVALUATION = "WEBSITE_EVALUATION"
    REFERENCE_STANDARD = "REFERENCE_STANDARD"
    INSTRUCTION_MANUAL = "INSTRUCTION_MANUAL"
    AUDIT_EVIDENCE = "AUDIT_EVIDENCE"

    @property
    def ar_label(self) -> str:
        labels = {
            "CHECKLIST": "قائمة فحص",
            "AUDIT_REPORT": "تقرير تدقيق",
            "WEBSITE_EVALUATION": "تقييم موقع إلكتروني",
            "REFERENCE_STANDARD": "معيار مرجعي",
            "INSTRUCTION_MANUAL": "دليل إجراءات",
            "AUDIT_EVIDENCE": "وثيقة دعم / دليل تدقيق",
        }
        return labels.get(self.value, self.value)
