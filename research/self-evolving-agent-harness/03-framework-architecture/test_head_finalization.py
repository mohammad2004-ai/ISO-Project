import sqlite3
import pytest
from head_anchor import Registry, TestAnchorStore


@pytest.mark.parametrize('phase,sql', [
    ('append', "UPDATE journal SET body=X'00'"),
    ('append', "UPDATE journal SET hash='bad'"),
    ('append', 'DELETE FROM journal'),
    ('append', 'UPDATE journal SET seq=2'),
    ('bootstrap', "INSERT INTO journal VALUES (1,X'00','bad')"),
    ('bootstrap', "INSERT INTO identity VALUES ('other',1)"),
])
def test_tamper(tmp_path, phase, sql):
    p = tmp_path/'j'; s = TestAnchorStore(tmp_path/'a')
    def fault(point):
        if point == phase+'_anchor':
            with sqlite3.connect(p) as db:
                db.execute(sql)
    r = Registry(p,s,'s',fault=fault)
    if phase == 'append':
        r.bootstrap()
    with pytest.raises(ValueError):
        r.bootstrap() if phase == 'bootstrap' else r.append('event',{})
    r.close()
    r = Registry(p,s,'s')
    assert r.db.execute("SELECT pending FROM identity WHERE id='s'").fetchone() == (1,)
    assert s.read('s').last_sequence == (phase == 'append')
    with pytest.raises(ValueError): r.verify()
    with pytest.raises(ValueError): r.append('blocked',{})
    r.close()


@pytest.mark.parametrize('phase', ['bootstrap','append'])
def test_anchor_unavailable(tmp_path, phase, monkeypatch):
    p = tmp_path/'j'; s = TestAnchorStore(tmp_path/'a')
    def unavailable(*args): raise OSError('unavailable')
    def fault(point):
        if point == phase+'_anchor': monkeypatch.setattr(s,'read',unavailable)
    r = Registry(p,s,'s',fault=fault)
    if phase == 'append': r.bootstrap()
    with pytest.raises(OSError):
        r.bootstrap() if phase == 'bootstrap' else r.append('event',{})
    r.close(); r = Registry(p,TestAnchorStore(tmp_path/'a'),'s')
    assert r.db.execute('SELECT pending FROM identity').fetchone() == (1,)
    with pytest.raises(ValueError): r.verify()
    with pytest.raises(ValueError): r.append('blocked',{})
    r.close()


@pytest.mark.parametrize('sql', [
    'DELETE FROM identity',
    "UPDATE identity SET id='other'",
    'UPDATE identity SET pending=2',
    "INSERT INTO identity VALUES ('other',1)",
])
def test_identity_mismatch(tmp_path, sql):
    p = tmp_path/'j'; s = TestAnchorStore(tmp_path/'a')
    def fault(point):
        if point == 'bootstrap_anchor':
            with sqlite3.connect(p) as db: db.execute(sql)
    r = Registry(p,s,'s',fault=fault)
    with pytest.raises(ValueError): r.bootstrap()
    r.close(); r = Registry(p,s,'s')
    with pytest.raises(ValueError): r.verify()
    with pytest.raises(ValueError): r.append('blocked',{})
    r.close()


def test_zero_rowcount(tmp_path):
    p = tmp_path/'j'; s = TestAnchorStore(tmp_path/'a')
    def fault(point):
        if point == 'bootstrap_anchor':
            with sqlite3.connect(p) as db:
                db.execute('CREATE TRIGGER ignore_clear BEFORE UPDATE ON identity BEGIN SELECT RAISE(IGNORE); END')
    r = Registry(p,s,'s',fault=fault)
    with pytest.raises(ValueError,match='rowcount'): r.bootstrap()
    r.close(); r = Registry(p,s,'s')
    assert r.db.execute('SELECT pending FROM identity').fetchone() == (1,)
    with pytest.raises(ValueError): r.verify()
    with pytest.raises(ValueError): r.append('blocked',{})
    r.close()


def test_success(tmp_path):
    p = tmp_path/'j'; s = TestAnchorStore(tmp_path/'a')
    r = Registry(p,s,'s'); r.bootstrap(); h = r.append('event',{}); r.close()
    r = Registry(p,s,'s'); assert r.verify() == h; r.close()


@pytest.mark.parametrize('phase', ['bootstrap','append'])
def test_anchor_changed(tmp_path, phase):
    p = tmp_path/'j'; a = tmp_path/'a'; s = TestAnchorStore(a)
    def fault(point):
        if point == phase+'_anchor':
            with sqlite3.connect(a) as db:
                db.execute("UPDATE anchors SET seq=2,gen=2,hash=?", ('a'*64,))
    r = Registry(p,s,'s',fault=fault)
    if phase == 'append': r.bootstrap()
    with pytest.raises(ValueError,match='external head mismatch'):
        r.bootstrap() if phase == 'bootstrap' else r.append('event',{})
    r.close(); r = Registry(p,TestAnchorStore(a),'s')
    assert r.db.execute('SELECT pending FROM identity').fetchone() == (1,)
    assert r.store.read('s').last_sequence == 2
    with pytest.raises(ValueError): r.verify()
    with pytest.raises(ValueError): r.append('blocked',{})
    r.close()
