from typing import Any, Dict, List, Optional

from config.logging_config import logger
from src.core.models import ApplicableCriterion, ChecklistDefinition, EntityProfile
from src.core.normalization import normalize_arabic_for_search
from src.core.state_types import ApplicabilityStatus, GovernanceStatus


class ApplicabilityResolver:
    """Resolves whether checklist items are APPLICABLE, EXEMPT_DOCUMENTED, or UNRESOLVED_APPLICABILITY.

    Non-negotiable Architectural Rule:
      Conditional marker (**) MUST be treated as UNRESOLVED_APPLICABILITY until an auditor records
      a justified decision. The system must NEVER automatically exempt an entity or assume unapproved
      rules are effective.
    """

    def __init__(self, applicability_rules: Optional[List[Dict[str, Any]]] = None):
        self.rules = applicability_rules or []
        self._rules_by_id = {r.get("rule_id"): r for r in self.rules if "rule_id" in r}

    def resolve_criteria(
        self,
        entity: EntityProfile,
        checklist: ChecklistDefinition,
    ) -> List[ApplicableCriterion]:
        resolved: List[ApplicableCriterion] = []

        for item in checklist.items:
            seq = item.get("sequence_order", 0)
            code = item.get("item_code", f"CHK-{seq:02d}")
            verbatim = item.get("criteria_text_verbatim", "")
            clause = item.get("clause_reference", "General")
            hint = item.get("expected_evidence_hint")
            is_cond = item.get("is_conditional_flag", False) or ("**" in verbatim)
            rule_id = item.get("applicability_rule_id")

            criterion_id = f"{checklist.checklist_id}-{code}"
            normalized_text = normalize_arabic_for_search(verbatim)

            # Check if this item is conditional
            if is_cond:
                rule = self._find_rule(rule_id, verbatim)
                if rule:
                    gov_status = rule.get("governance_status", "PENDING_INSTITUTIONAL_APPROVAL")
                    rule_code = rule.get("rule_id", "UNKNOWN-RULE")

                    # Check if the rule is officially approved
                    if gov_status == GovernanceStatus.OFFICIALLY_APPROVED.value:
                        # Even if officially approved, verify against entity operational profile
                        target_types = rule.get("target_entity_types", [])
                        exempt_types = rule.get("exempt_entity_types_proposed", [])
                        entity_type_str = entity.entity_type.value

                        if entity_type_str in exempt_types:
                            app_status = ApplicabilityStatus.EXEMPT_DOCUMENTED
                            justification = (
                                f"معفى بموجب القاعدة المعتمدة {rule_code}: "
                                f"{rule.get('proposed_meaning_ar', '')}"
                            )
                        elif entity_type_str in target_types:
                            app_status = ApplicabilityStatus.APPLICABLE
                            justification = f"منطبق بموجب القاعدة المعتمدة {rule_code}"
                        else:
                            app_status = ApplicabilityStatus.UNRESOLVED_APPLICABILITY
                            justification = (
                                f"القاعدة المعتمدة {rule_code} لا تحدد تصنيف هذا الكيان بشكل قاطع. "
                                "يتطلب قرار مدقق."
                            )
                    else:
                        # Rule is not officially approved -> UNRESOLVED_APPLICABILITY
                        app_status = ApplicabilityStatus.UNRESOLVED_APPLICABILITY
                        justification = (
                            f"المعيار غير محسوم الانطباق وموسوم بعلامة الشرطية (**). القاعدة المقترحة ({rule_code}) "
                            f"بحالة ({gov_status}) ولم تُعتمد رسمياً بعد من إدارة الجودة بالجامعة. "
                            f"{rule.get('resolution_instruction_ar', 'يتطلب قراراً مسجلاً من المدقق.')}"
                        )
                else:
                    # Conditional marker present without specific rule
                    app_status = ApplicabilityStatus.UNRESOLVED_APPLICABILITY
                    justification = (
                        "المعيار موسوم بعلامة الشرطية (**) دون وجود قاعدة استثناء موثقة. "
                        "يتطلب قراراً مسجلاً من المدقق لتوثيق الانطباق أو الإعفاء."
                    )
            else:
                # Standard item -> check entity operational profile for documented exemptions
                exemptions = entity.operational_profile.get("documented_exemptions", [])
                if code in exemptions or clause in exemptions:
                    app_status = ApplicabilityStatus.EXEMPT_DOCUMENTED
                    justification = f"معفى رسمياً وفق الملف التشغيلي الموثق للجهة ({entity.name_ar})"
                else:
                    app_status = ApplicabilityStatus.APPLICABLE
                    justification = "معيار عام منطبق على الكيان وفق نوعه ومجال عمله"

            resolved.append(
                ApplicableCriterion(
                    criterion_id=criterion_id,
                    template_id=checklist.checklist_id,
                    sequence_order=seq,
                    item_code=code,
                    criteria_text_verbatim=verbatim,
                    criteria_text_normalized=normalized_text,
                    clause_reference=clause,
                    is_conditional_flag=is_cond,
                    applicability_rule_id=rule_id,
                    expected_evidence_hint=hint,
                    applicability_status=app_status,
                    applicability_justification=justification,
                )
            )

        logger.info(
            f"Resolved applicability for entity '{entity.name_ar}' on checklist '{checklist.checklist_id}': "
            f"{len(resolved)} criteria processed."
        )
        return resolved

    def _find_rule(self, rule_id: Optional[str], verbatim: str) -> Optional[Dict[str, Any]]:
        if rule_id and rule_id in self._rules_by_id:
            return self._rules_by_id[rule_id]
        for r in self.rules:
            for affected in r.get("criteria_affected", []):
                if affected in verbatim or verbatim in affected:
                    return r
        return None
