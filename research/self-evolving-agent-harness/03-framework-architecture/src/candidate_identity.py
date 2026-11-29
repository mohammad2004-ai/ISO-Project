from .canonicalization import digest, check_time
from .schemas import Candidate, Configuration


def make_candidate(config, policy, created_at, parent=None, report=None, rule=None):
    check_time(created_at)
    config = Configuration.model_validate(config.model_dump())
    h = digest(config.model_dump())
    lineage = {'parent_candidate_id': parent.candidate_id if parent else None,
               'parent_candidate_hash': parent.config_hash if parent else None,
               'config_hash': h, 'policy_hash': policy.fingerprint()}
    return Candidate(schema_version='1', candidate_id=digest(lineage), **lineage,
                     configuration=config, created_at=created_at,
                     source_report_id=report.report_id if report else None,
                     source_report_hash=digest(report.model_dump()) if report else None,
                     rule_id=rule.rule_id if rule else None,
                     rationale=rule.rationale if rule else None)
