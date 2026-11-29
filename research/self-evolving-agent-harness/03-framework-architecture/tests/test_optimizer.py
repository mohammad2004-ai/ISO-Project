import pytest
from examples.demo import fixtures, STAMP
from src.schemas import Candidate, Configuration, FailureReport, Change
from src.candidate_policy import CandidatePolicy
from src.candidate_identity import make_candidate
from src.candidate_validator import validate
from src.candidate_generator import generate
from src.canonicalization import digest, load_json


def test_valid():
    b,r,p=fixtures(); c,=generate(b,r,p,STAMP); assert validate(c,p,b)==c

@pytest.mark.parametrize('key',['unknown','model_identity','checkpoint','evaluation_rules','safety_policies','agent_topology','production_settings'])
def test_forbidden(key):
    b,r,p=fixtures(); d=b.model_dump(); d['configuration'][key]={}
    with pytest.raises(ValueError): Candidate.model_validate(d)

@pytest.mark.parametrize('value',[3,'__import__("os")',True,2.0])
def test_invalid_value(value):
    b,r,p=fixtures(); d=b.configuration.model_dump(); d['R']['top_k']=value
    with pytest.raises(ValueError): validate(make_candidate(Configuration.model_validate(d),p,STAMP),p)

def test_missing_policy():
    b,r,p=fixtures()
    with pytest.raises(ValueError): generate(b,r,None,STAMP)

def test_hash():
    assert digest({'b':2,'a':1})==digest({'a':1,'b':2})
    b,r,p=fixtures(); c,=generate(b,r,p,STAMP); assert c.config_hash!=b.config_hash
    with pytest.raises(ValueError): validate(c.model_copy(update={'config_hash':'0'*64}),p,b)

def test_lineage():
    b,r,p=fixtures(); c,=generate(b,r,p,STAMP)
    assert (c.parent_candidate_id,c.parent_candidate_hash)==(b.candidate_id,b.config_hash)
    with pytest.raises(ValueError): validate(c,p)

def test_baseline_unchanged():
    b,r,p=fixtures(); before=b.model_dump_json(); generate(b,r,p,STAMP); assert b.model_dump_json()==before
    with pytest.raises(ValueError): b.config_hash='0'*64

def test_noop():
    b,r,p=fixtures(); rule=p.rules[0].model_copy(update={'change':Change(domain='R',key='top_k',value=1)})
    p=p.model_copy(update={'rules':[rule]}); b=make_candidate(b.configuration,p,STAMP); r=r.model_copy(update={'candidate_id':b.candidate_id}); assert generate(b,r,p,STAMP)==()
    with pytest.raises(ValueError): validate(make_candidate(b.configuration,p,STAMP,b,r,rule),p,b)

def test_duplicate_and_determinism():
    b,r,p=fixtures(); p=p.model_copy(update={'rules':[p.rules[0],p.rules[0].model_copy(update={'rule_id':'r2'})]}); b=make_candidate(b.configuration,p,STAMP); r=r.model_copy(update={'candidate_id':b.candidate_id}); a=generate(b,r,p,STAMP); assert len(a)==1 and a==generate(b,r,p,STAMP)

@pytest.mark.parametrize('split',['test','held-out','validation','regression','safety'])
def test_split(split):
    b,r,p=fixtures()
    with pytest.raises(ValueError): generate(b,r.model_copy(update={'source_split':split}),p,STAMP)

def test_invalid_report():
    b,r,p=fixtures()
    with pytest.raises(ValueError): generate(b,r.model_copy(update={'observed_failure':''}),p,STAMP)

def test_bypass():
    b,r,p=fixtures(); r=r.model_copy(update={'proposed_change_requests':[Change(domain='V',key='disable_evidence_integrity',value=True)]})
    with pytest.raises(ValueError): generate(b,r,p,STAMP)
    d=p.model_dump(); d['allowed']['V']['disable_evidence_integrity']=[True]
    with pytest.raises(ValueError): CandidatePolicy.model_validate(d).check()

def test_duplicate_json():
    with pytest.raises(ValueError): load_json('{"P":{},"P":{}}')
