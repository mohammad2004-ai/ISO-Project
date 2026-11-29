from .schemas import Configuration, FailureReport
from .candidate_identity import make_candidate
from .candidate_validator import require_policy, validate
from .canonicalization import canonical, check_time


def generate(baseline, report, policy, created_at):
    policy = require_policy(policy)
    baseline = validate(baseline, policy)
    report = FailureReport.model_validate(report.model_dump())
    check_time(report.created_at)
    if report.candidate_id != baseline.candidate_id or not report.case_ids:
        raise ValueError('report does not refer to baseline/cases')
    for request in report.proposed_change_requests:
        policy.check_change(request)
    results = {}
    for rule in sorted(policy.rules, key=lambda r: r.rule_id):
        if rule.category != report.category:
            continue
        change = rule.change
        if report.proposed_change_requests and not any(canonical(x.model_dump()) == canonical(change.model_dump()) for x in report.proposed_change_requests):
            continue
        config = baseline.configuration.model_dump()
        if change.key not in config[change.domain]:
            raise ValueError('rule targets absent baseline key')
        if canonical(config[change.domain][change.key]) == canonical(change.value):
            continue
        config[change.domain][change.key] = change.value
        candidate = make_candidate(Configuration.model_validate(config), policy, created_at, baseline, report, rule)
        candidate = validate(candidate, policy, baseline)
        results.setdefault(candidate.config_hash, candidate)
    return tuple(results.values())
