"""Deterministic tests for R06-05: SQLite WAL Mode, Busy Timeout & Contention Governance."""
from contextlib import closing
from datetime import date
import sqlite3
import threading
import time

import pytest
from langgraph.checkpoint.sqlite import SqliteSaver

from src.agents.audit_graph import close_checkpointer, create_sqlite_checkpointer
from src.core.models import AuditSession
from src.storage.database import DatabaseManager, configure_sqlite_wal_connection
from src.storage.repository import AuditRepository


def test_domain_database_wal_pragmas_no_repeat_transition_and_repo_rw(tmp_path, monkeypatch):
    db_path = tmp_path / "audit_wal.db"
    executed_sql: list[str] = []
    orig_connect = sqlite3.connect

    class _TracingConn(sqlite3.Connection):
        def execute(self, sql, *args, **kwargs):
            executed_sql.append(str(sql).strip())
            return super().execute(sql, *args, **kwargs)

    monkeypatch.setattr(sqlite3, "connect", lambda *a, **kw: orig_connect(*a, factory=_TracingConn, **kw))

    mgr = DatabaseManager(db_path=db_path)
    init_wal_sets = [s for s in executed_sql if "journal_mode" in s.lower() and "wal" in s.lower()]
    assert len(init_wal_sets) == 1

    executed_sql.clear()
    with closing(mgr.get_connection()) as c1, closing(mgr.get_connection()) as c2:
        for conn in (c1, c2):
            assert str(conn.execute("PRAGMA journal_mode;").fetchone()[0]).lower() == "wal"
            assert int(conn.execute("PRAGMA busy_timeout;").fetchone()[0]) == 10000
            assert int(conn.execute("PRAGMA synchronous;").fetchone()[0]) == 1
            assert int(conn.execute("PRAGMA foreign_keys;").fetchone()[0]) == 1

    # Ordinary get_connection() calls must NOT issue PRAGMA journal_mode = WAL
    conn_wal_sets = [s for s in executed_sql if "journal_mode" in s.lower() and "=" in s]
    assert conn_wal_sets == []

    # Normal repository reads & writes work
    repo = AuditRepository(manager=mgr)
    sess = AuditSession(
        session_id="SESS-WAL-1",
        entity_id="HEALTH_CENTER",
        checklist_id="ZU-CHK-HC-2026",
        checklist_version="2026.1",
        standard_id="ZU-STD-ISO21001",
        standard_edition="2025",
        lead_auditor="مدقق جودة",
        audit_date=date(2026, 11, 21),
    )
    repo.save_audit_session(sess)
    saved = repo.get_audit_session("SESS-WAL-1")
    assert saved is not None
    assert saved["session_id"] == "SESS-WAL-1"


def test_wal_verification_failure_raises_and_closes_connection(tmp_path, monkeypatch):
    class _FakeRow(tuple):
        pass

    class _FakeCursor:
        def __init__(self, val):
            self._val = val

        def fetchone(self):
            return _FakeRow((self._val,))

    class _BadWalConn:
        def execute(self, sql, *args, **kwargs):
            if "journal_mode" in sql.lower():
                return _FakeCursor("delete")
            return _FakeCursor(1)

    with pytest.raises(sqlite3.OperationalError, match="Failed to enable SQLite WAL mode"):
        configure_sqlite_wal_connection(_BadWalConn(), ensure_wal=True, db_label="fake.db")

    # Verify DatabaseManager closes its real SQLite connection when WAL verification fails
    opened = []
    orig_connect = sqlite3.connect

    def _spy_connect(*args, **kwargs):
        c = orig_connect(*args, **kwargs)
        opened.append(c)
        return c

    import src.storage.database as db_mod
    monkeypatch.setattr(db_mod.sqlite3, "connect", _spy_connect)
    monkeypatch.setattr(
        db_mod,
        "configure_sqlite_wal_connection",
        lambda *a, **kw: (_ for _ in ()).throw(sqlite3.OperationalError("forced wal verify error")),
    )
    with pytest.raises(sqlite3.OperationalError, match="forced wal verify error"):
        DatabaseManager(db_path=tmp_path / "wal_fail.db")
    assert len(opened) == 1
    with pytest.raises(sqlite3.ProgrammingError):
        opened[0].execute("SELECT 1")


def test_checkpoint_database_wal_pragmas_setup_no_repeat_transition_and_cleanup(tmp_path, monkeypatch):
    cp_path = tmp_path / "zu_langgraph_checkpoints.db"
    executed_sql: list[str] = []
    orig_connect = sqlite3.connect

    class _TracingConn(sqlite3.Connection):
        def execute(self, sql, *args, **kwargs):
            executed_sql.append(str(sql).strip())
            return super().execute(sql, *args, **kwargs)

    monkeypatch.setattr(sqlite3, "connect", lambda *a, **kw: orig_connect(*a, factory=_TracingConn, **kw))

    cp1 = create_sqlite_checkpointer(str(cp_path))
    try:
        assert str(cp1.conn.execute("PRAGMA journal_mode;").fetchone()[0]).lower() == "wal"
        assert int(cp1.conn.execute("PRAGMA busy_timeout;").fetchone()[0]) == 10000
        assert int(cp1.conn.execute("PRAGMA synchronous;").fetchone()[0]) == 1
        assert len([s for s in executed_sql if "journal_mode" in s.lower() and "=" in s]) == 1

        # Verify setup() succeeded and checkpoint write/read works
        cfg = {"configurable": {"thread_id": "t-wal-1", "checkpoint_ns": ""}}
        cp1.put(
            cfg,
            {"v": 1, "id": "cp-1", "ts": "2026-11-21T00:00:00Z", "channel_values": {}, "channel_versions": {}, "versions_seen": {}},
            {"source": "input", "step": 0, "writes": {}},
            {},
        )
        assert cp1.get_tuple(cfg) is not None

        # Second checkpointer for the same file skips redundant journal_mode=WAL transition
        executed_sql.clear()
        cp2 = create_sqlite_checkpointer(str(cp_path))
        try:
            assert str(cp2.conn.execute("PRAGMA journal_mode;").fetchone()[0]).lower() == "wal"
            assert int(cp2.conn.execute("PRAGMA busy_timeout;").fetchone()[0]) == 10000
            assert int(cp2.conn.execute("PRAGMA synchronous;").fetchone()[0]) == 1
            assert [s for s in executed_sql if "journal_mode" in s.lower() and "=" in s] == []
        finally:
            close_checkpointer(cp2)
    finally:
        close_checkpointer(cp1)

    # All connections closed -> temp DB and WAL sidecars clean up cleanly
    for suffix in ("", "-wal", "-shm"):
        p = tmp_path / f"zu_langgraph_checkpoints.db{suffix}"
        if p.exists():
            p.unlink()
    assert not cp_path.exists()


def test_checkpoint_setup_failure_closes_connection(tmp_path, monkeypatch):
    cp_path = tmp_path / "fail_setup.db"
    created_conns: list[sqlite3.Connection] = []
    orig_connect = sqlite3.connect

    def _spy_connect(*args, **kwargs):
        c = orig_connect(*args, **kwargs)
        created_conns.append(c)
        return c

    monkeypatch.setattr(sqlite3, "connect", _spy_connect)
    monkeypatch.setattr(SqliteSaver, "setup", lambda self: (_ for _ in ()).throw(sqlite3.OperationalError("setup boom")))

    with pytest.raises(sqlite3.OperationalError, match="setup boom"):
        create_sqlite_checkpointer(str(cp_path))

    assert len(created_conns) == 1
    with pytest.raises(sqlite3.ProgrammingError):
        created_conns[0].execute("SELECT 1")


def test_domain_database_reader_writer_contention_and_short_lock_timeout(tmp_path):
    db_path = tmp_path / "domain_contention.db"
    mgr = DatabaseManager(db_path=db_path)

    # Seed committed row
    with closing(mgr.get_connection()) as seed_conn:
        seed_conn.execute(
            "INSERT INTO audit_sessions (session_id, entity_id, checklist_id, checklist_version, standard_id, standard_edition, audit_date, created_at) "
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
            ("S-SEED", "HC", "CHK", "1", "STD", "2025", "2026-11-21", "2026-11-21T00:00:00Z"),
        )
        seed_conn.commit()

    # 1. Concurrent reader succeeds while writer holds an uncommitted write lock under WAL
    writer1 = mgr.get_connection()
    writer1.isolation_level = None
    writer1.execute("BEGIN IMMEDIATE;")
    writer1.execute(
        "INSERT INTO audit_sessions (session_id, entity_id, checklist_id, checklist_version, standard_id, standard_edition, audit_date, created_at) "
        "VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
        ("S-W1", "HC", "CHK", "1", "STD", "2025", "2026-11-21", "2026-11-21T00:00:01Z"),
    )

    try:
        with closing(mgr.get_connection()) as reader:
            rows = reader.execute("SELECT session_id FROM audit_sessions ORDER BY session_id").fetchall()
            assert [r[0] for r in rows] == ["S-SEED"]

        # 2. Second writer waits cleanly within busy_timeout=10000 and succeeds once writer1 commits
        w2_error: list[BaseException] = []
        w2_started = threading.Event()

        def _writer2():
            try:
                with closing(mgr.get_connection()) as w2:
                    w2_started.set()
                    w2.execute(
                        "INSERT INTO audit_sessions (session_id, entity_id, checklist_id, checklist_version, standard_id, standard_edition, audit_date, created_at) "
                        "VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                        ("S-W2", "HC", "CHK", "1", "STD", "2025", "2026-11-21", "2026-11-21T00:00:02Z"),
                    )
                    w2.commit()
            except BaseException as exc:
                w2_error.append(exc)

        t2 = threading.Thread(target=_writer2)
        t2.start()
        assert w2_started.wait(timeout=5.0)
        time.sleep(0.05)  # give writer2 time to enter SQLite busy wait
        writer1.execute("COMMIT;")
        t2.join(timeout=5.0)
        assert not t2.is_alive()
        assert w2_error == []
    finally:
        try:
            writer1.execute("ROLLBACK;")
        except Exception:
            pass
        writer1.close()

    with closing(mgr.get_connection()) as verify_conn:
        ids = [r[0] for r in verify_conn.execute("SELECT session_id FROM audit_sessions ORDER BY session_id").fetchall()]
        assert ids == ["S-SEED", "S-W1", "S-W2"]

    # 3. Deterministic lock-timeout using test-only shortened busy_timeout_ms=50
    short_mgr = DatabaseManager(db_path=db_path, busy_timeout_ms=50)
    blocker = mgr.get_connection()
    blocker.isolation_level = None
    blocker.execute("BEGIN IMMEDIATE;")
    try:
        with closing(short_mgr.get_connection()) as impatient:
            with pytest.raises(sqlite3.OperationalError, match="locked"):
                impatient.execute(
                    "INSERT INTO audit_sessions (session_id, entity_id, checklist_id, checklist_version, standard_id, standard_edition, audit_date, created_at) "
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                    ("S-FAIL", "HC", "CHK", "1", "STD", "2025", "2026-11-21", "2026-11-21T00:00:03Z"),
                )
    finally:
        blocker.execute("ROLLBACK;")
        blocker.close()


def test_checkpoint_database_reader_writer_contention_and_short_lock_timeout(tmp_path):
    cp_path = tmp_path / "cp_contention.db"
    cp = create_sqlite_checkpointer(str(cp_path))
    try:
        cfg_seed = {"configurable": {"thread_id": "cp-seed", "checkpoint_ns": ""}}
        cp.put(
            cfg_seed,
            {"v": 1, "id": "id-seed", "ts": "2026-11-21T00:00:00Z", "channel_values": {}, "channel_versions": {}, "versions_seen": {}},
            {"source": "input", "step": 0, "writes": {}},
            {},
        )

        # Hold write lock on raw WAL connection while another connection reads committed checkpoint
        w1 = sqlite3.connect(str(cp_path), check_same_thread=False)
        w1.isolation_level = None
        w1.execute("PRAGMA busy_timeout = 10000;")
        w1.execute("BEGIN IMMEDIATE;")
        w1.execute(
            "INSERT INTO checkpoints (thread_id, checkpoint_ns, checkpoint_id, type, checkpoint, metadata) "
            "VALUES (?, ?, ?, ?, ?, ?)",
            ("cp-w1", "", "id-w1", "msgpack", b"{}", b"{}"),
        )

        try:
            # Concurrent read succeeds under WAL
            got = cp.get_tuple(cfg_seed)
            assert got is not None and got.checkpoint["id"] == "id-seed"

            # Second checkpointer writer waits within busy_timeout=10000 and succeeds when w1 commits
            w2_error: list[BaseException] = []
            w2_started = threading.Event()
            cfg_w2 = {"configurable": {"thread_id": "cp-w2", "checkpoint_ns": ""}}

            def _cp_writer2():
                cp2 = create_sqlite_checkpointer(str(cp_path))
                try:
                    w2_started.set()
                    cp2.put(
                        cfg_w2,
                        {"v": 1, "id": "id-w2", "ts": "2026-11-21T00:00:02Z", "channel_values": {}, "channel_versions": {}, "versions_seen": {}},
                        {"source": "input", "step": 0, "writes": {}},
                        {},
                    )
                except BaseException as exc:
                    w2_error.append(exc)
                finally:
                    close_checkpointer(cp2)

            t2 = threading.Thread(target=_cp_writer2)
            t2.start()
            assert w2_started.wait(timeout=5.0)
            time.sleep(0.05)
            w1.execute("COMMIT;")
            t2.join(timeout=5.0)
            assert not t2.is_alive()
            assert w2_error == []
            assert cp.get_tuple(cfg_w2) is not None
        finally:
            try:
                w1.execute("ROLLBACK;")
            except Exception:
                pass
            w1.close()

        # Deterministic shortened lock-timeout raises sqlite3.OperationalError cleanly
        blocker = sqlite3.connect(str(cp_path), check_same_thread=False)
        blocker.isolation_level = None
        blocker.execute("BEGIN IMMEDIATE;")
        try:
            # Configure short-timeout connection on already-WAL checkpoint DB and attempt write
            short_cp = create_sqlite_checkpointer(str(cp_path), busy_timeout_ms=50)
            try:
                with pytest.raises(sqlite3.OperationalError, match="locked"):
                    short_cp.put(
                        {"configurable": {"thread_id": "cp-timeout", "checkpoint_ns": ""}},
                        {"v": 1, "id": "id-to", "ts": "2026-11-21T00:00:03Z", "channel_values": {}, "channel_versions": {}, "versions_seen": {}},
                        {"source": "input", "step": 0, "writes": {}},
                        {},
                    )
            finally:
                close_checkpointer(short_cp)
        finally:
            blocker.execute("ROLLBACK;")
            blocker.close()
    finally:
        close_checkpointer(cp)
