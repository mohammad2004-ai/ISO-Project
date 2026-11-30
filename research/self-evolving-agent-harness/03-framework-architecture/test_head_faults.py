import sqlite3
from concurrent.futures import ThreadPoolExecutor
from threading import Event
import pytest
from head_anchor import Registry, TestAnchorStore, ZERO

@pytest.mark.parametrize('point,seq,anchor_seq,pending', [
    ('bootstrap_pending',0,None,1), ('bootstrap_anchor',0,0,1),
    ('bootstrap_clear',0,0,1), ('append_pending',1,0,1),
    ('append_anchor',1,1,1), ('append_clear',1,1,1), ('append_done',1,1,0),
])
def test_fault_reopen(tmp_path,point,seq,anchor_seq,pending):
    p=tmp_path/'j'; a=tmp_path/'a'; s=TestAnchorStore(a)
    def fault(name):
        if name==point: raise OSError('injected')
    r=Registry(p,s,'s',fault=fault)
    with pytest.raises(OSError,match='injected'):
        r.bootstrap()
        r.append('one',{})
    r.close(); r=Registry(p,TestAnchorStore(a),'s')
    assert r.db.execute('SELECT count(*) FROM journal').fetchone()==(seq,)
    assert r.db.execute('SELECT pending FROM identity').fetchone()==(pending,)
    if anchor_seq is None:
        with pytest.raises(ValueError,match='missing anchor'): s.read('s')
    else: assert s.read('s').last_sequence==anchor_seq
    if pending:
        with pytest.raises(ValueError): r.verify()
        with pytest.raises(ValueError): r.append('blocked',{})
        with pytest.raises(ValueError): r.bootstrap()
    else: assert r.verify()==s.read('s').last_hash
    r.close()

def test_concurrent(tmp_path):
    p=tmp_path/'j'; s=TestAnchorStore(tmp_path/'a'); r=Registry(p,s,'s'); r.bootstrap(); r.close()
    entered=Event(); release=Event()
    def fault(point):
        if point=='append_pending':
            entered.set(); assert release.wait(10)
    def writer():
        r=Registry(p,s,'s',fault=fault)
        try: return r.append('first',{})
        finally: r.close()
    with ThreadPoolExecutor(1) as pool:
        f=pool.submit(writer)
        try:
            assert entered.wait(10)
            r=Registry(p,s,'s')
            try:
                with pytest.raises(ValueError,match='pending'): r.append('second',{})
            finally: r.close()
        finally: release.set()
        h=f.result(timeout=10)
    r=Registry(p,s,'s'); assert r.verify()==h; assert s.read('s').last_sequence==1
    assert r.db.execute('SELECT count(*) FROM journal').fetchone()==(1,)
    r.close()

@pytest.mark.parametrize('mode',['wrong_stream','read','cas','swap'])
def test_independent_failures(tmp_path,monkeypatch,mode):
    p=tmp_path/'j'; s=TestAnchorStore(tmp_path/'a'); r=Registry(p,s,'s'); r.bootstrap(); r.append('one',{}); r.append('two',{})
    before=r.db.execute('SELECT * FROM journal ORDER BY seq').fetchall()
    def unavailable(*args): raise OSError('unavailable')
    if mode=='wrong_stream':
        r.close(); r=Registry(p,s,'other')
    elif mode=='read': monkeypatch.setattr(s,'read',unavailable)
    elif mode=='cas': monkeypatch.setattr(s,'compare_and_set',unavailable)
    else:
        with r.db:
            r.db.execute('UPDATE journal SET seq=3 WHERE seq=1'); r.db.execute('UPDATE journal SET seq=1 WHERE seq=2'); r.db.execute('UPDATE journal SET seq=2 WHERE seq=3')
        before=r.db.execute('SELECT * FROM journal ORDER BY seq').fetchall()
    with pytest.raises((ValueError,OSError)): r.append('blocked',{})
    after=r.db.execute('SELECT * FROM journal ORDER BY seq').fetchall()
    assert after==before if mode!='cas' else after[:2]==before and len(after)==3
    r.close(); r=Registry(p,s,'other' if mode=='wrong_stream' else 's')
    with pytest.raises((ValueError,OSError)): r.verify()
    r.close()
