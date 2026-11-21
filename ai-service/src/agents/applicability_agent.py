import time
from typing import Any, Dict, List, Mapping, Optional, Sequence, Tuple

from config.logging_config import logger
from src.core.cancellation import AnalysisCancelledError
from src.agents.base_agent import BaseAgent
from src.agents.inference.local_engine import EngineUnavailableError, LocalInferenceEngine
from src.agents.protocols import AgentRole, AgentStatus, AgentTraceEntry
from src.core.models import ApplicableCriterion, ChecklistDefinition, EntityProfile
from src.core.normalization import normalize_arabic_for_search
from src.core.state_types import ApplicabilityStatus, GovernanceStatus


class ApplicabilityGovernanceAgent(BaseAgent):
    """Autonomous agent responsible for determining audit scope, applicability, and institutional governance rules.
    
    INVARIANTS:
      - Conditional markers (**) MUST be categorized as UNRESOLVED_APPLICABILITY unless officially approved.
      - Never assumes unapproved rules are effective without official governance confirmation.
    """

    def __init__(
        self,
        applicability_rules: Optional[Sequence[Mapping[str, Any]]] = None,
        inference_engine: Optional[LocalInferenceEngine] = None,
    ):
        super().__init__(
            role=AgentRole.APPLICABILITY_GOVERNANCE,
            inference_engine=inference_engine,
            allowed_tools=["query_registry", "check_governance_status", "check_operational_profile"],
        )
        self.rules: Sequence[Mapping[str, Any]] = (
            applicability_rules if applicability_rules is not None else ()
        )
        self._rules_by_id: Dict[Any, Mapping[str, Any]] = {
            r.get("rule_id"): r for r in self.rules if "rule_id" in r
        }

    def assess_item(self, criterion: ApplicableCriterion) -> ApplicableCriterion:
        """Assesses applicability for a single criterion using configured governance rules and markers."""
        verbatim = (criterion.criteria_text_verbatim or "").strip()
        if not verbatim:
            raise ValueError(f"Criterion {criterion.criterion_id} has empty criteria_text_verbatim.")

        is_cond = criterion.is_conditional_flag or ("**" in verbatim)
        criterion.is_conditional_flag = is_cond

        if is_cond:
            rule = self._find_rule(criterion.applicability_rule_id, verbatim)
            if rule:
                gov_status = rule.get("governance_status", "PENDING_INSTITUTIONAL_APPROVAL")
                rule_code = rule.get("rule_id", "UNKNOWN-RULE")
                if gov_status == GovernanceStatus.OFFICIALLY_APPROVED.value:
                    if criterion.applicability_status in (
                        ApplicabilityStatus.APPLICABLE,
                        ApplicabilityStatus.EXEMPT_DOCUMENTED,
                    ):
                        status = criterion.applicability_status
                        justification = (
                            criterion.applicability_justification
                            or f"محسوم بموجب القاعدة المؤسسية المعتمدة {rule_code}"
                        )
                    else:
                        status = ApplicabilityStatus.UNRESOLVED_APPLICABILITY
                        justification = (
                            f"القاعدة المعتمدة ({rule_code}) تتطلب التحقق من تصنيف الوحدة التنظيمية؛ "
                            f"{rule.get('resolution_instruction_ar', 'يتطلب قرار مدقق.')}"
                        )
                else:
                    status = ApplicabilityStatus.UNRESOLVED_APPLICABILITY
                    justification = (
                        f"معيار غير محسوم الانطباق وموسوم بعلامة الشرطية (**). القاعدة المقترحة ({rule_code}) "
                        f"بحالة ({gov_status}) ولم تُعتمد رسمياً بعد. "
                        f"{rule.get('resolution_instruction_ar', 'يتطلب قراراً مسجلاً من المدقق.')}"
                    )
            else:
                status = ApplicabilityStatus.UNRESOLVED_APPLICABILITY
                justification = (
                    f"معيار غير محسوم الانطباق ({verbatim}). "
                    "المعيار موسوم بعلامة الشرطية (**) دون وجود قاعدة استثناء معتمدة. "
                    "يتطلب قراراً مسجلاً من المدقق لتوثيق الانطباق أو الإعفاء."
                )
        elif criterion.applicability_status == ApplicabilityStatus.EXEMPT_DOCUMENTED:
            if not (criterion.applicability_justification or "").strip():
                status = ApplicabilityStatus.UNRESOLVED_APPLICABILITY
                justification = "إعفاء مسجل بدون مبرر موثق؛ يتطلب توثيق مسوّغ الإعفاء من المدقق البشري."
            else:
                status = ApplicabilityStatus.EXEMPT_DOCUMENTED
                justification = criterion.applicability_justification or "معفى رسمياً ومستثنى"
        else:
            status = criterion.applicability_status or ApplicabilityStatus.APPLICABLE
            justification = criterion.applicability_justification or "معيار منطبق"

        criterion.applicability_status = status
        criterion.applicability_justification = justification
        return criterion

    def evaluate_item_with_trace(
        self,
        session_id: str,
        criterion: Optional[ApplicableCriterion],
    ) -> Tuple[Optional[ApplicableCriterion], List[AgentTraceEntry]]:
        """Assesses a single criterion and returns (updated_criterion, traces) with explicit error trapping."""
        start_time = time.perf_counter()
        if criterion is None:
            duration = (time.perf_counter() - start_time) * 1000.0
            return None, [
                self.create_trace(
                    session_id=session_id,
                    criterion_id="UNKNOWN",
                    status=AgentStatus.ERROR,
                    input_summary="criterion=None",
                    output_summary="Invalid null criterion passed to ApplicabilityGovernanceAgent",
                    duration_ms=duration,
                    critic_notes="criterion input is None",
                    used_llm=False,
                )
            ]

        try:
            assessment = self.assess_item(criterion)
            duration = (time.perf_counter() - start_time) * 1000.0
            trace = self.create_trace(
                session_id=session_id,
                criterion_id=criterion.criterion_id,
                status=AgentStatus.SUCCESS,
                input_summary=f"Item {criterion.item_code}: {criterion.criteria_text_verbatim[:60]}",
                output_summary=(
                    f"Applicability: {assessment.applicability_status.value} "
                    f"(is_conditional={assessment.is_conditional_flag})"
                ),
                duration_ms=duration,
                used_llm=False,
            )
            return assessment, [trace]
        except AnalysisCancelledError:
            raise
        except Exception as exc:
            duration = (time.perf_counter() - start_time) * 1000.0
            err_msg = f"Applicability evaluation failed for {getattr(criterion, 'criterion_id', 'UNKNOWN')}: {exc}"
            logger.error(f"[ApplicabilityAgent] {err_msg}")
            trace = self.create_trace(
                session_id=session_id,
                criterion_id=getattr(criterion, "criterion_id", "UNKNOWN"),
                status=AgentStatus.ERROR,
                input_summary=f"Item {getattr(criterion, 'item_code', 'UNKNOWN')}",
                output_summary=err_msg[:300],
                duration_ms=duration,
                critic_notes=err_msg,
                used_llm=False,
            )
            return None, [trace]

    def resolve_criteria(
        self,
        session_id: str,
        entity: EntityProfile,
        checklist: ChecklistDefinition,
    ) -> Tuple[List[ApplicableCriterion], List[AgentTraceEntry]]:
        """Evaluates each checklist item against the entity's profile and governance rules."""
        start_time = time.perf_counter()
        resolved: List[ApplicableCriterion] = []
        traces: List[AgentTraceEntry] = []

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

            # Rule evaluation
            if is_cond:
                rule = self._find_rule(rule_id, verbatim)
                if rule:
                    gov_status = rule.get("governance_status", "PENDING_INSTITUTIONAL_APPROVAL")
                    rule_code = rule.get("rule_id", "UNKNOWN-RULE")

                    if gov_status == GovernanceStatus.OFFICIALLY_APPROVED.value:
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
                        app_status = ApplicabilityStatus.UNRESOLVED_APPLICABILITY
                        justification = (
                            f"المعيار غير محسوم الانطباق وموسوم بعلامة الشرطية (**). القاعدة المقترحة ({rule_code}) "
                            f"بحالة ({gov_status}) ولم تُعتمد رسمياً بعد من إدارة الجودة بالجامعة. "
                            f"{rule.get('resolution_instruction_ar', 'يتطلب قراراً مسجلاً من المدقق.')}"
                        )
                else:
                    app_status = ApplicabilityStatus.UNRESOLVED_APPLICABILITY
                    justification = (
                        "المعيار موسوم بعلامة الشرطية (**) دون وجود قاعدة استثناء موثقة. "
                        "يتطلب قراراً مسجلاً من المدقق لتوثيق الانطباق أو الإعفاء."
                    )
            else:
                exemptions = entity.operational_profile.get("documented_exemptions", [])
                if code in exemptions or clause in exemptions:
                    app_status = ApplicabilityStatus.EXEMPT_DOCUMENTED
                    justification = f"معفى رسمياً وفق الملف التشغيلي الموثق للجهة ({entity.name_ar})"
                else:
                    app_status = ApplicabilityStatus.APPLICABLE
                    justification = "معيار عام منطبق على الكيان وفق نوعه ومجال عمله"

            crit = ApplicableCriterion(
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
            resolved.append(crit)

        duration = (time.perf_counter() - start_time) * 1000.0
        trace = self.create_trace(
            session_id=session_id,
            criterion_id="ALL_CRITERIA",
            status=AgentStatus.SUCCESS,
            input_summary=f"Entity: {entity.name_ar} ({entity.entity_id}), Checklist: {checklist.checklist_id}",
            output_summary=f"Resolved {len(resolved)} criteria. Applicable: {sum(1 for c in resolved if c.applicability_status == ApplicabilityStatus.APPLICABLE)}, Unresolved: {sum(1 for c in resolved if c.applicability_status == ApplicabilityStatus.UNRESOLVED_APPLICABILITY)}, Exempt: {sum(1 for c in resolved if c.applicability_status == ApplicabilityStatus.EXEMPT_DOCUMENTED)}",
            duration_ms=duration,
        )
        traces.append(trace)
        return resolved, traces

    def _find_rule(self, rule_id: Optional[str], verbatim: str) -> Optional[Mapping[str, Any]]:
        if rule_id and rule_id in self._rules_by_id:
            return self._rules_by_id[rule_id]
        for r in self.rules:
            for affected in r.get("criteria_affected", []):
                if affected in verbatim or verbatim in affected:
                    return r
        return None
