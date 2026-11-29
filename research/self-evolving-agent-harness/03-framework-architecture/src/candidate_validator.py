from .schemas import Candidate
from .candidate_policy import CandidatePolicy
from .canonicalization import digest, check_time


def require_policy(policy):
    if policy is None:
        raise ValueError('policy required')
    return CandidatePolicy.model_validate(policy.model_dump()).check()


def validate(candidate, policy, parent=None):
    policy = require_policy(policy)
    c = Candidate.model_validate(candidate.model_dump())
    check_time(c.created_at)
    policy.check_config(c.configuration)
    if c.config_hash != digest(c.configuration.model_dump()) or c.policy_hash != policy.fingerprint():
        raise ValueError('hash mismatch')
    lineage = {k: getattr(c, k) for k in ('parent_candidate_id','parent_candidate_hash','config_hash','policy_hash')}
    if c.candidate_id != digest(lineage):
        raise ValueError('identity mismatch')
    if parent is None:
        if c.parent_candidate_id is not None or c.parent_candidate_hash is not None or any(x is not None for x in (c.source_report_id,c.source_report_hash,c.rule_id,c.rationale)):
            raise ValueError('invalid baseline lineage')
    else:
        parent = validate(parent, policy)
        if (c.parent_candidate_id,c.parent_candidate_hash) != (parent.candidate_id,parent.config_hash):
            raise ValueError('parent mismatch')
        if c.config_hash == parent.config_hash:
            raise ValueError('no-op')
        before, after = parent.configuration.model_dump(), c.configuration.model_dump()
        if any(set(before[d]) != set(after[d]) for d in before):
            raise ValueError('configuration keys changed')
        if not all(x is not None for x in (c.source_report_id,c.source_report_hash,c.rule_id,c.rationale)):
            raise ValueError('missing provenance')
        rules = [r for r in policy.rules if r.rule_id == c.rule_id]
        if len(rules) != 1 or c.rationale != rules[0].rationale:
            raise ValueError('unknown rule')
        change = rules[0].change
        before[change.domain][change.key] = change.value
        if digest(before) != c.config_hash:
            raise ValueError('candidate not explained by rule')
    return c
