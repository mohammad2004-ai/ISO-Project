from src.schemas import Configuration, FailureReport
from src.candidate_policy import CandidatePolicy
from src.candidate_identity import make_candidate
from src.candidate_generator import generate

STAMP = '2026-11-29T00:00:00Z'

def fixtures():
    policy = CandidatePolicy.model_validate({'schema_version':'1','policy_id':'synthetic-policy','purpose':'synthetic_test','allowed':{'P':{'evidence_instruction':['fixture A','fixture B']},'R':{'top_k':[1,2]},'V':{'additional_review_threshold':[0.1,0.2]}},'rules':[{'rule_id':'r1','category':'synthetic-category','change':{'domain':'R','key':'top_k','value':2},'rationale':'Synthetic rule demonstration'}]}).check()
    config = Configuration(P={'evidence_instruction':'fixture A'},R={'top_k':1},V={'additional_review_threshold':0.1})
    baseline = make_candidate(config,policy,STAMP)
    report = FailureReport(schema_version='1',report_id='synthetic-report',source_run_id='synthetic-run',candidate_id=baseline.candidate_id,source_split='development',data_origin='synthetic',development_split_hash='a'*64,case_ids=['synthetic-case'],trace_refs=[],observed_failure='Synthetic observation',suspected_cause=None,evidence_refs=[],category='synthetic-category',created_at=STAMP,proposed_change_requests=[])
    return baseline, report, policy

if __name__ == '__main__':
    b,r,p = fixtures()
    for c in generate(b,r,p,STAMP):
        print(c.model_dump_json(indent=2))
