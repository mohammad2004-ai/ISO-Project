"""Synthetic external-head protocol. Local test store is NOT INSTITUTIONALLY TRUSTED."""
import sqlite3
from dataclasses import dataclass
from typing import Protocol
import hashlib
import json

ZERO = '0' * 64

def canonical(value):
    return json.dumps(value, sort_keys=True, separators=(',', ':'), allow_nan=False).encode()

@dataclass(frozen=True)
class HeadAnchor:
    stream_id: str
    last_sequence: int
    last_hash: str
    generation: int

    def __post_init__(self):
        if (not isinstance(self.stream_id, str) or not self.stream_id.strip()
            or type(self.last_sequence) is not int or self.last_sequence < 0
            or type(self.generation) is not int or self.generation != self.last_sequence
            or not isinstance(self.last_hash, str) or len(self.last_hash) != 64
            or any(c not in '0123456789abcdef' for c in self.last_hash)
            or (self.last_sequence == 0) != (self.last_hash == ZERO)):
            raise ValueError('invalid anchor')

class AnchorStore(Protocol):
    def read(self, stream_id: str) -> HeadAnchor: ...
    def create_if_absent(self, anchor: HeadAnchor) -> None: ...
    def compare_and_set(self, expected: HeadAnchor, new: HeadAnchor) -> None: ...

class TestAnchorStore:
    """Separate durable SQLite fixture; NOT INSTITUTIONALLY TRUSTED."""
    __test__ = False
    def __init__(self, path):
        self.path = path
        with sqlite3.connect(path) as db:
            db.execute('CREATE TABLE IF NOT EXISTS anchors (id TEXT PRIMARY KEY, seq INTEGER, hash TEXT, gen INTEGER)')

    def read(self, stream_id):
        with sqlite3.connect(self.path) as db:
            row = db.execute('SELECT id,seq,hash,gen FROM anchors WHERE id=?', (stream_id,)).fetchone()
        if row is None:
            raise ValueError('missing anchor')
        return HeadAnchor(*row)

    def create_if_absent(self, anchor):
        if anchor.last_sequence != 0:
            raise ValueError('not genesis')
        with sqlite3.connect(self.path) as db:
            db.execute('INSERT INTO anchors VALUES (?,?,?,?)', tuple(vars(anchor).values()))

    def compare_and_set(self, expected, new):
        if new.stream_id != expected.stream_id or new.generation != expected.generation + 1:
            raise ValueError('nonmonotonic anchor')
        with sqlite3.connect(self.path) as db:
            cur = db.execute('UPDATE anchors SET seq=?,hash=?,gen=? WHERE id=? AND seq=? AND hash=? AND gen=?',
                (new.last_sequence,new.last_hash,new.generation,expected.stream_id,expected.last_sequence,expected.last_hash,expected.generation))
            if cur.rowcount != 1:
                raise ValueError('CAS conflict')

class Registry:
    """DB-first protocol with durable pending marker; no automatic recovery."""
    def __init__(self, path, store: AnchorStore, stream_id: str, *, fault=None):
        self._fault = fault or (lambda point: None)
        if store is None:
            raise ValueError('anchor store required')
        self.store, self.stream_id = store, stream_id
        self.db = sqlite3.connect(path, timeout=10)
        self.db.execute('CREATE TABLE IF NOT EXISTS journal (seq INTEGER PRIMARY KEY, body BLOB NOT NULL, hash TEXT NOT NULL)')
        self.db.execute('CREATE TABLE IF NOT EXISTS identity (id TEXT PRIMARY KEY, pending INTEGER NOT NULL)')
        self.db.commit()

    def close(self):
        self.db.close()

    def bootstrap(self):
        with self.db:
            self.db.execute('BEGIN IMMEDIATE')
            if self.db.execute('SELECT count(*) FROM journal').fetchone()[0] or self.db.execute('SELECT count(*) FROM identity').fetchone()[0]:
                raise ValueError('not a fresh registry')
            self.db.execute('INSERT INTO identity VALUES (?,1)', (self.stream_id,))
        self._fault("bootstrap_pending")
        genesis = HeadAnchor(self.stream_id,0,ZERO,0)
        self.store.create_if_absent(genesis)
        self._fault("bootstrap_anchor")
        self._finalize(genesis, "bootstrap_clear")

    def _check_identity(self, pending):
        if self.db.execute('SELECT id,pending FROM identity').fetchall() != [(self.stream_id,pending)]:
            raise ValueError('identity mismatch or pending recovery')

    def _journal_head(self):
        head, seq = ZERO, 0
        for i,(n,body,h) in enumerate(self.db.execute('SELECT seq,body,hash FROM journal ORDER BY seq'),1):
            if n != i or hashlib.sha256(canonical([head,n,body.hex()])).hexdigest() != h:
                raise ValueError('journal integrity failure')
            head, seq = h, n
        return HeadAnchor(self.stream_id,seq,head,seq)

    def _verify(self):
        self._check_identity(0)
        expected = self._journal_head()
        if self.store.read(self.stream_id) != expected:
            raise ValueError('external head mismatch')
        return expected

    def _finalize(self, expected, fault_point):
        with self.db:
            self.db.execute('BEGIN IMMEDIATE')
            self._check_identity(1)
            if self._journal_head() != expected:
                raise ValueError('finalization journal mismatch')
            if self.store.read(self.stream_id) != expected:
                raise ValueError('external head mismatch')
            cur = self.db.execute('UPDATE identity SET pending=0 WHERE id=? AND pending=1', (self.stream_id,))
            if cur.rowcount != 1:
                raise ValueError('finalization identity rowcount mismatch')
            self._fault(fault_point)

    def verify(self):
        with self.db:
            self.db.execute('BEGIN IMMEDIATE')
            return self._verify().last_hash

    def append(self, kind, payload):
        with self.db:
            self.db.execute('BEGIN IMMEDIATE')
            old = self._verify()
            seq = old.last_sequence + 1
            body = canonical({'kind':kind,'payload':payload})
            h = hashlib.sha256(canonical([old.last_hash,seq,body.hex()])).hexdigest()
            self.db.execute('INSERT INTO journal VALUES (?,?,?)',(seq,body,h))
            self.db.execute('UPDATE identity SET pending=1')
        self._fault("append_pending")
        new = HeadAnchor(self.stream_id,seq,h,old.generation+1)
        self.store.compare_and_set(old,new)
        self._fault("append_anchor")
        self._finalize(new, "append_clear")
        self._fault("append_done")
        return h

    def rollback(self,snapshot,expected_hash):
        if snapshot.sha256 != expected_hash:
            raise ValueError('rollback mismatch')
        value = snapshot.restore()
        self.append('rollback',{'restored_hash':expected_hash})
        return value
