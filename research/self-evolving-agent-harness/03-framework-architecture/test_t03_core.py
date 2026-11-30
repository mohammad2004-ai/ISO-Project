import pytest,hmac
from t03_core import *
from head_anchor import TestAnchorStore

def test_snapshot():
    x={'P':{'a':['x']}}; s=Snapshot.capture(x); x['P']['a'].append('y'); s.restore()['P']['a'].append('z'); assert s.restore()=={'P':{'a':['x']}}
    with pytest.raises(ValueError): Snapshot(payload=b'{}',sha256=s.sha256).restore()
def test_admission():
    assert not Admission().readiness()['ready']
    with pytest.raises(PermissionError): Admission().admit(None)
def test_trust():
    key=b'x'*32; t=Trust({('a','report'):key}); p=b'fixture'; sig=hmac.digest(key,canonical(['a','report',digest(p)]),'sha256').hex(); t.verify('a','report',p,sig)
    with pytest.raises(PermissionError): t.verify('a','report',b'changed',sig)
    with pytest.raises(PermissionError): Trust({}).verify('a','report',p,sig)
def test_gates():
    g=[Gate(gate=f'G{i}',outcome='PASS',reason='fixture',evidence='a'*64) for i in range(1,6)]; require_gates(g)
    with pytest.raises(ValueError): require_gates(g[:-1])
    with pytest.raises(ValueError): require_gates(g+[g[0]])
    with pytest.raises(ValueError): require_gates(g,True)
def test_registry(tmp_path):
    p=tmp_path/'registry.db'; store=TestAnchorStore(tmp_path/'anchor.db'); r=Registry(p,store,'r'); r.bootstrap(); s=Snapshot.capture({'P':{}}); h=r.append('candidate',{'hash':s.sha256}); assert Registry(p,store,'r').verify()==h
    assert r.rollback(s,s.sha256)=={'P':{}}
    with pytest.raises(ValueError): r.rollback(s,'b'*64)
    r.db.execute('UPDATE journal SET body=? WHERE seq=1',(b'bad',)); r.db.commit()
    with pytest.raises(ValueError): r.verify()
def test_approval():
    g=[Gate(gate=f'G{i}',outcome='PASS',reason='fixture',evidence='a'*64) for i in range(1,6)]; a=Approval(candidate_hash='a'*64,run_id='r',evaluation_hash='b'*64,gates_hash=digest(canonical([x.model_dump() for x in g])),approver='a',timestamp='2026-11-29T00:00:00Z',decision='approve',rationale='fixture'); key=b'x'*32; sig=hmac.digest(key,canonical(['a','approval',digest(canonical(a.model_dump()))]),'sha256').hex(); gate=approve_synthetic(a,g,Trust({('a','approval'):key}),sig,'a'*64,'r','b'*64); require_gates(g+[gate],True)
    with pytest.raises(PermissionError): approve_synthetic(a,g,Trust({}),sig,'a'*64,'r','b'*64)

def test_immutable_candidate():
    x={'P':{'a':'x'},'R':{'top_k':1},'V':{}}
    c=ImmutableCandidate.capture('a'*64,x); x['P']['a']='changed'
    assert c.configuration()['P']['a']=='x'
    with pytest.raises(TypeError): c.P[0][1]='changed'
    with pytest.raises(ValueError): c.P=()
    c.configuration()['P']['a']='changed'; assert c.P==(('a','x'),)

@pytest.mark.parametrize('split',['validation','regression_safety','held_out_test'])
def test_capability_denial(split):
    b=CapabilityBroker(); t=b.issue('optimizer',123,'r')
    b.authorize(t,123,'r','development')
    with pytest.raises(PermissionError): b.authorize(t,123,'r',split)
    with pytest.raises(PermissionError): b.authorize(t,124,'r','development')
    with pytest.raises(PermissionError): b.authorize(t,123,'other','development')
    b.revoke(t)
    with pytest.raises(PermissionError): b.authorize(t,123,'r','development')

@pytest.mark.parametrize('sql',["DELETE FROM journal WHERE seq=1","DELETE FROM journal WHERE seq=2","UPDATE journal SET hash='bad' WHERE seq=1","UPDATE journal SET body=(SELECT body FROM journal WHERE seq=2) WHERE seq=1"])
def test_registry_adversarial(tmp_path,sql):
    r=Registry(tmp_path/'r.db',TestAnchorStore(tmp_path/'anchor.db'),'r'); r.bootstrap(); r.append('one',{}); head=r.append('two',{}); r.db.execute(sql); r.db.commit()
    with pytest.raises(ValueError): r.verify()

def test_lifecycle():
    g=tuple(Gate(gate=f'G{i}',outcome='PASS',reason='fixture',evidence='a'*64) for i in range(1,6))
    e=Evaluation(run_id='r',candidate_hash='a'*64,manifest_hash='b'*64,gates=g)
    l=Lifecycle(e); l.request_approval()
    a=ApprovalRecord(candidate_hash=e.candidate_hash,run_id=e.run_id,evaluation_hash=e.fingerprint(),gates_hash=digest(canonical([x.model_dump() for x in g])),approver='a',timestamp='2026-11-29T00:00:00Z',decision='approve',rationale='fixture',manifest_hash=e.manifest_hash)
    key=b'x'*32; sig=hmac.digest(key,canonical(['a','approval',digest(canonical(a.model_dump()))]),'sha256').hex()
    with pytest.raises(ValueError): l.freeze(a.model_copy(update={'manifest_hash':'c'*64}),Trust({('a','approval'):key}),sig)
    assert l.freeze(a,Trust({('a','approval'):key}),sig).gate=='G6'; assert l.state=='FROZEN'
    with pytest.raises(ValueError): Evaluation(run_id='r',candidate_hash='a'*64,manifest_hash='b'*64,gates=g[:-1])

def test_strict_contract():
    with pytest.raises(ValueError): SandboxProfile(cpu_ms=True,memory_bytes=1,max_pids=1,wall_ms=1,output_bytes=1,storage_bytes=1)
    with pytest.raises(ValueError): ArtifactReference(artifact_id='../escape',sha256='a'*64)

def test_d01_reference():
    import os
    from d01_reference import load_reference
    schema,validator=load_reference(os.environ['D01_REFERENCE_ZIP'])
    props=schema['$defs']['document']['properties']
    assert set(props['document_status']['enum'])==validator.DOCUMENT_STATUSES
    assert 'approved_operational' in validator.DOCUMENT_STATUSES
    assert 'approved_operational' not in props['doc_type']['enum']
