import pytest
from head_anchor import Registry, TestAnchorStore, HeadAnchor, ZERO

@pytest.fixture
def setup(tmp_path):
    store = TestAnchorStore(tmp_path/'anchor.db')
    path = tmp_path/'journal.db'
    r = Registry(path,store,'stream')
    r.bootstrap()
    return r,store,path

def test_restart(setup):
    r,s,p = setup
    assert r.verify() == ZERO
    h = r.append('event',{})
    r.close()
    assert Registry(p,TestAnchorStore(s.path),'stream').verify() == h

@pytest.mark.parametrize('sql', ['DELETE FROM journal WHERE seq=2','DELETE FROM journal WHERE seq=1',"UPDATE journal SET hash='bad' WHERE seq=1", "UPDATE journal SET body=X'00' WHERE seq=1",'UPDATE journal SET seq=3 WHERE seq=1','UPDATE journal SET seq=seq+10'])
def test_tamper(setup,sql):
    r,s,p = setup
    r.append('one',{}); r.append('two',{})
    r.db.execute(sql); r.db.commit(); r.close()
    with pytest.raises(ValueError): Registry(p,s,'stream').verify()

def test_missing_and_bootstrap(tmp_path):
    s = TestAnchorStore(tmp_path/'a.db'); r = Registry(tmp_path/'j.db',s,'stream')
    with pytest.raises(ValueError): r.verify()
    r.bootstrap()
    with pytest.raises(ValueError): r.bootstrap()
    r.append('one',{})
    with pytest.raises(ValueError): r.bootstrap()

def test_stale_cas(setup):
    r,s,p = setup
    old = s.read('stream'); r.append('one',{})
    with pytest.raises(ValueError): s.compare_and_set(old,HeadAnchor('stream',1,'a'*64,1))

def test_fault(setup,monkeypatch):
    r,s,p = setup
    def fail(*args): raise OSError('injected')
    monkeypatch.setattr(s,'compare_and_set',fail)
    with pytest.raises(OSError): r.append('one',{})
    r.close(); r = Registry(p,s,'stream')
    with pytest.raises(ValueError): r.verify()
    with pytest.raises(ValueError): r.append('two',{})
    assert s.read('stream').last_sequence == 0

@pytest.mark.parametrize('sql', ['DELETE FROM anchors',"UPDATE anchors SET hash='bad'"])
def test_anchor_damage(setup,sql):
    import sqlite3
    r,s,p = setup
    with sqlite3.connect(s.path) as db: db.execute(sql)
    with pytest.raises(ValueError): r.verify()
