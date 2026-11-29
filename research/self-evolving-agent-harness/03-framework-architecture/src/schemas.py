from typing import Annotated, Literal
from pydantic import BaseModel, ConfigDict, StringConstraints, field_validator

ID = Annotated[str, StringConstraints(min_length=1, pattern=r'^[A-Za-z0-9][A-Za-z0-9_.:-]*$')]
Hash = Annotated[str, StringConstraints(pattern=r'^[0-9a-f]{64}$')]
Scalar = str | bool | int | float
Domain = Literal['P', 'R', 'V']

class Strict(BaseModel):
    model_config = ConfigDict(extra='forbid', strict=True, frozen=True, allow_inf_nan=False, revalidate_instances='always')

class Configuration(Strict):
    P: dict[ID, str]
    R: dict[ID, bool | int | float]
    V: dict[ID, bool | int | float]

class Ref(Strict):
    artifact_id: ID
    sha256: Hash

class Change(Strict):
    domain: Domain
    key: ID
    value: Scalar

class FailureReport(Strict):
    schema_version: Literal['1']
    report_id: ID
    source_run_id: ID
    candidate_id: ID
    source_split: Literal['development']
    data_origin: Literal['synthetic']
    development_split_hash: Hash
    case_ids: list[ID]
    trace_refs: list[Ref]
    observed_failure: Annotated[str, StringConstraints(min_length=1)]
    suspected_cause: str | None
    evidence_refs: list[Ref]
    category: ID
    created_at: str
    proposed_change_requests: list[Change]

class Candidate(Strict):
    schema_version: Literal['1']
    candidate_id: Hash
    parent_candidate_id: Hash | None
    parent_candidate_hash: Hash | None
    configuration: Configuration
    created_at: str
    config_hash: Hash
    policy_hash: Hash
    source_report_id: ID | None
    source_report_hash: Hash | None
    rule_id: ID | None
    rationale: str | None
