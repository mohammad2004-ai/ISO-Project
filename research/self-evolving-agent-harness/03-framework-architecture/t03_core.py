"""Synthetic-only control plane. No worker execution capability."""
import hashlib, hmac, json, os, sqlite3
from typing import Literal, Annotated
from pydantic import BaseModel, ConfigDict, StringConstraints, Field

Hash = Annotated[str, StringConstraints(pattern=r'^[0-9a-f]{64}$')]
Positive = Annotated[int, Field(gt=0)]
class Strict(BaseModel):
    model_config = ConfigDict(strict=True, extra='forbid', frozen=True, allow_inf_nan=False)

def canonical(value):
    return json.dumps(value, sort_keys=True, separators=(',', ':'), allow_nan=False).encode()
def digest(value):
    return hashlib.sha256(value).hexdigest()

class Snapshot(Strict):
    payload: bytes
    sha256: Hash
    @classmethod
    def capture(cls, value):
        raw = canonical(value)
        return cls(payload=raw, sha256=digest(raw))
    def restore(self):
        if digest(self.payload) != self.sha256:
            raise ValueError('snapshot mismatch')
        return json.loads(self.payload)

class SandboxProfile(Strict):
    cpu_ms: Positive
    memory_bytes: Positive
    max_pids: Positive
    wall_ms: Positive
    output_bytes: Positive
    storage_bytes: Positive

class RunSpec(Strict):
    run_id: str
    candidate_id: Hash
    candidate_hash: Hash
    parent_id: Hash | None
    parent_hash: Hash | None
    policy_hash: Hash
    dataset_hash: Hash
    split_hash: Hash
    split: Literal['development','validation','regression_safety','held_out_test']
    evaluator_version: str
    environment_hash: Hash
    seed: int
    model_id: str
    checkpoint: Hash
    protocol_hash: Hash
    max_calls: Positive
    max_tokens: Positive
    sandbox: SandboxProfile
    origin: Literal['synthetic']

class Admission:
    def readiness(self):
        return {'ready': False, 'reason': 'No verified per-run isolation backend; CPU/memory/PID and other controls not established'}
    def admit(self, spec: RunSpec):
        raise PermissionError(self.readiness()['reason'])

class Trust:
    """Explicit symmetric test trust; keys never supplied by message sender."""
    def __init__(self, keys):
        self._keys = {k: bytes(v) for k,v in keys.items() if len(v)>=32}
    def verify(self, signer, purpose, payload, signature):
        key = self._keys.get((signer,purpose))
        if key is None or not hmac.compare_digest(hmac.digest(key, canonical([signer,purpose,digest(payload)]),'sha256').hex(),signature):
            raise PermissionError('untrusted provenance')

class Gate(Strict):
    gate: Literal['G1','G2','G3','G4','G5','G6']
    outcome: Literal['PASS','FAIL','NOT EVALUABLE']
    reason: Annotated[str,StringConstraints(min_length=1)]
    evidence: Hash | None

def require_gates(gates, human=False):
    expected = {'G1','G2','G3','G4','G5'} | ({'G6'} if human else set())
    if len(gates)!=len(expected) or {g.gate for g in gates}!=expected or any(g.outcome!='PASS' or g.evidence is None for g in gates):
        raise ValueError('missing or nonpassing gate')

class Registry:
    """Trusted single-service SQLite journal; external head pin needed for truncation detection."""
    def __init__(self,path):
        self.db=sqlite3.connect(path)
        self.db.execute('CREATE TABLE IF NOT EXISTS journal (seq INTEGER PRIMARY KEY, body BLOB NOT NULL, hash TEXT NOT NULL)')
        self.db.commit()
    def verify(self, expected_head=None):
        head='0'*64
        for i,(seq,body,h) in enumerate(self.db.execute('SELECT seq,body,hash FROM journal ORDER BY seq'),1):
            if seq!=i or digest(canonical([head,seq,body.hex()]))!=h:
                raise ValueError('journal integrity failure')
            head=h
        if expected_head is not None and head!=expected_head:
            raise ValueError('head mismatch')
        return head
    def append(self,kind,payload):
        with self.db:
            self.db.execute('BEGIN IMMEDIATE')
            head=self.verify()
            seq=self.db.execute('SELECT count(*) FROM journal').fetchone()[0]+1
            body=canonical({'kind':kind,'payload':payload})
            h=digest(canonical([head,seq,body.hex()]))
            self.db.execute('INSERT INTO journal VALUES (?,?,?)',(seq,body,h))
        return h
    def rollback(self,snapshot,expected_hash):
        if snapshot.sha256!=expected_hash:
            raise ValueError('rollback mismatch')
        value=snapshot.restore()
        self.append('rollback',{'restored_hash':expected_hash})
        return value

class Approval(Strict):
    candidate_hash: Hash
    run_id: str
    evaluation_hash: Hash
    gates_hash: Hash
    approver: str
    timestamp: str
    decision: Literal['approve','reject']
    rationale: Annotated[str,StringConstraints(min_length=1)]

def approve_synthetic(approval, gates, trust, signature, candidate_hash, run_id, evaluation_hash):
    require_gates(gates)
    if (approval.candidate_hash,approval.run_id,approval.evaluation_hash,approval.gates_hash)!=(candidate_hash,run_id,evaluation_hash,digest(canonical([g.model_dump() for g in gates]))) or approval.decision!='approve':
        raise ValueError('approval mismatch')
    trust.verify(approval.approver,'approval',canonical(approval.model_dump()),signature)
    return Gate(gate='G6',outcome='PASS',reason='synthetic authenticated approval',evidence=digest(canonical(approval.model_dump())))

# Additional immutable control-plane contracts; no worker launcher.
from datetime import datetime, timezone
from secrets import token_hex
from types import MappingProxyType
from pydantic import model_validator

class ArtifactReference(Strict):
    artifact_id: Annotated[str, StringConstraints(pattern=r'^[A-Za-z0-9_-]+$')]
    sha256: Hash

class ResourceUsage(Strict):
    calls: Annotated[int, Field(ge=0)]
    input_tokens: Annotated[int, Field(ge=0)] | None
    output_tokens: Annotated[int, Field(ge=0)] | None
    wall_ms: Annotated[int, Field(ge=0)]
    peak_memory_bytes: Positive | None

class TraceRecord(Strict):
    run_id: str
    event: str
    timestamp: datetime
    artifacts: tuple[ArtifactReference, ...]

class FailureReport(Strict):
    run_id: str
    split: Literal['development']
    origin: Literal['synthetic']
    candidate_hash: Hash
    observations: tuple[str, ...]

class ExecutionResult(Strict):
    status: Literal['rejected','failed','interrupted','completed']
    usage: ResourceUsage
    artifacts: tuple[ArtifactReference, ...]
    failures: tuple[str, ...]

class RunManifest(Strict):
    spec: RunSpec
    started: datetime
    ended: datetime
    result: ExecutionResult
    @model_validator(mode='after')
    def times(self):
        if any(t.utcoffset() != timezone.utc.utcoffset(t) for t in (self.started,self.ended)) or self.ended < self.started:
            raise ValueError('invalid UTC interval')
        return self

class VersionRecord(Strict):
    candidate_hash: Hash
    parent_hash: Hash | None
    manifest_hash: Hash
    configuration: Snapshot

class RollbackRecord(Strict):
    previous_hash: Hash
    restored_hash: Hash
    manifest_hash: Hash

class ApprovalRecord(Approval):
    manifest_hash: Hash

class ImmutableCandidate(Strict):
    candidate_id: Hash
    P: tuple[tuple[str,str], ...]
    R: tuple[tuple[str,int|float|bool], ...]
    V: tuple[tuple[str,int|float|bool], ...]
    @classmethod
    def capture(cls, candidate_id, config):
        if set(config) != {'P','R','V'}:
            raise ValueError('invalid domains')
        return cls(candidate_id=candidate_id, **{k:tuple(sorted(v.items())) for k,v in config.items()})
    def configuration(self):
        return {k:dict(getattr(self,k)) for k in ('P','R','V')}

class CapabilityBroker:
    """Trusted broker simulation. PID must come from authenticated transport in future backend."""
    def __init__(self):
        self._grants = {}
    def issue(self, role, pid, run_id):
        if role not in ('optimizer','evaluator') or type(pid) is not int or pid<=0:
            raise ValueError('invalid principal')
        token=token_hex(32)
        self._grants[token]=(role,pid,run_id)
        return token
    def authorize(self, token, peer_pid, run_id, split):
        grant=self._grants.get(token)
        if grant is None or grant[1:]!=(peer_pid,run_id):
            raise PermissionError('invalid capability binding')
        allowed={'development'} if grant[0]=='optimizer' else {'development','validation','regression_safety'}
        if split not in allowed:
            raise PermissionError('split denied')
    def revoke(self, token):
        self._grants.pop(token,None)

class Evaluation(Strict):
    run_id: str
    candidate_hash: Hash
    manifest_hash: Hash
    gates: tuple[Gate,...]
    @model_validator(mode='after')
    def structure(self):
        if len(self.gates)!=5 or {g.gate for g in self.gates}!={f'G{i}' for i in range(1,6)}:
            raise ValueError('exactly G1-G5 required')
        if any(g.outcome=='PASS' and g.evidence is None for g in self.gates):
            raise ValueError('missing evidence')
        return self
    def fingerprint(self):
        return digest(canonical(self.model_dump()))

class Lifecycle:
    """Synthetic control-plane only; no operational freeze or execution."""
    def __init__(self, evaluation):
        self.evaluation=evaluation
        self.state='EVALUATED'
    def request_approval(self):
        require_gates(self.evaluation.gates)
        self.state='PENDING_HUMAN_APPROVAL'
    def freeze(self, approval, trust, signature):
        if self.state!='PENDING_HUMAN_APPROVAL' or approval.manifest_hash!=self.evaluation.manifest_hash:
            raise ValueError('approval state or manifest mismatch')
        e=self.evaluation
        gate=approve_synthetic(approval,e.gates,trust,signature,e.candidate_hash,e.run_id,e.fingerprint())
        self.state='FROZEN'
        return gate
