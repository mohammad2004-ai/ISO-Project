from typing import Literal
from .schemas import Strict, ID, Scalar, Change, Configuration
from .canonicalization import canonical, digest

# Fixed safety/evaluation/model settings are never represented as tunable keys.
# Explicit technical vocabulary; values must come from the external policy.
SUPPORTED = {'P': {'evidence_instruction', 'retrieval_instruction'},
             'R': {'top_k', 'min_similarity'},
             'V': {'additional_review_threshold'}}

class Rule(Strict):
    rule_id: ID
    category: ID
    change: Change
    rationale: str

class CandidatePolicy(Strict):
    schema_version: Literal['1']
    policy_id: ID
    purpose: Literal['synthetic_test']
    allowed: dict[Literal['P', 'R', 'V'], dict[ID, list[Scalar]]]
    rules: list[Rule]

    def check(self):
        if set(self.allowed) != set(SUPPORTED):
            raise ValueError('all domains required')
        for domain, keys in self.allowed.items():
            for key, values in keys.items():
                if key not in SUPPORTED[domain] or not values:
                    raise ValueError('unsupported key or empty allowlist')
                expected = str if domain == 'P' else (int if key == 'top_k' else float)
                if any(type(v) is not expected for v in values):
                    raise ValueError('invalid policy value type')
                if len({canonical(v) for v in values}) != len(values):
                    raise ValueError('duplicate policy value')
        if len({r.rule_id for r in self.rules}) != len(self.rules):
            raise ValueError('duplicate rule ID')
        for rule in self.rules:
            self.check_change(rule.change)
        return self

    def check_change(self, change):
        values = self.allowed.get(change.domain, {}).get(change.key, [])
        if not any(canonical(v) == canonical(change.value) for v in values):
            raise ValueError('change outside policy')

    def check_config(self, config):
        for domain, keys in config.model_dump().items():
            for key, value in keys.items():
                self.check_change(Change(domain=domain, key=key, value=value))

    def fingerprint(self):
        return digest(self.model_dump())
