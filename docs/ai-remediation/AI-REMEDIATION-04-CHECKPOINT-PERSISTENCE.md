# ZU-ISO-System — Remediation 04: LangGraph Checkpoint Persistence & Data Lifecycle Integrity

**Task ID:** 74032  
**Priority:** P1 — Data Persistence / Privacy Integrity  
**Baseline Commit:** `e5af3940002d9607ce6102e5dc5d678769097c26` (`main`)

---

## 1. Root-Cause Analysis

Prior to this remediation, `ai-service/src/api/server.py::_build_orchestrator()` instantiated a durable SQLite LangGraph checkpointer (`create_sqlite_checkpointer(db_path=checkpoint_db_path)`) unconditionally on every request—even when `persist_session=False`.

Although `AuditRepository` and `persist_traces` were disabled when `persist_session=False`, `LeadOrchestratorAgent.orchestrate_item()` passed `dossier_manifest` and `all_locators` (including `SourceLocator.verbatim_text`, which contains extracted evidence text) into the LangGraph `StateGraph` and invoked it with a `thread_id`. As a result, `SqliteSaver` created/updated the SQLite checkpoint database on disk and persisted evidence-derived graph state despite the caller explicitly requesting non-persistent execution.

Additionally, `_build_orchestrator()` creates a fresh orchestrator per HTTP request, and `create_sqlite_checkpointer()` opened a `sqlite3.connect(..., check_same_thread=False)` handle without closing it after the request lifecycle completed.

---

## 2. Persistence Boundary Contract (`persist_session`)

### 2.1 `persist_session=False` (Ephemeral / Non-Persistent Execution)
- **Guarantees:**
  - `SqliteSaver` is **never** instantiated or invoked.
  - The configured SQLite checkpoint database file is **never** created or modified.
  - Graph state, `dossier_manifest`, `all_locators` (`SourceLocator.verbatim_text`), and intermediate agent states are held strictly in memory via LangGraph's `MemorySaver` for the duration of the single execution and discarded when the request finishes.
- **Disabled storage mechanisms:**
  - Durable LangGraph SQLite checkpointer (`zu_langgraph_checkpoints.db` / configured `checkpoint_db_path`).
  - `AuditRepository` session, finding, and agent-trace persistence (`repository=None`, `persist_traces=False`).
- **API contract:** Both `POST /api/v1/analyze-item` (default `persist_session: bool = False`) and `POST /api/v1/analyze-audit` (default `persist_session: bool = True`) honor `request.persist_session` consistently without altering existing request/response defaults or schemas.

### 2.2 `persist_session=True` (Durable Persistent Execution)
- **Enabled storage mechanisms:**
  - Durable LangGraph SQLite checkpointer (`SqliteSaver` via `create_sqlite_checkpointer(db_path=checkpoint_db_path)`), storing thread execution checkpoints.
  - `AuditRepository` persistence for `AuditSession`, `AuditFinding`, and `AgentTraceEntry` records.
- **Transient vs. Durable Distinction:**
  - `MemorySaver` provides per-request in-memory graph state execution only (no disk I/O).
  - `SqliteSaver` + `AuditRepository` provide durable disk-backed persistence across requests when `persist_session=True`.

---

## 3. Checkpointer Resource Lifecycle

- In `ai-service/src/agents/audit_graph.py`, `create_sqlite_checkpointer(db_path)` preserves its existing signature and behavior for direct callers (`LeadOrchestratorAgent(use_sqlite_checkpointer=True)` and tests), while `close_checkpointer(checkpointer)` safely closes `checkpointer.conn` when present.
- In `ai-service/src/agents/orchestrator.py`, `LeadOrchestratorAgent.close()` delegates to `close_checkpointer(self.checkpointer)`.
- In `ai-service/src/api/server.py`, `_orchestrator_scope(...)` wraps `_build_orchestrator(...)` in a `try ... finally: orchestrator.close()` context manager for both `/api/v1/analyze-item` and `/api/v1/analyze-audit`. When `persist_session=True`, the SQLite connection is deterministically closed at the end of the request; when `persist_session=False`, `MemorySaver` has no `.conn` handle and `close_checkpointer` is a safe no-op.

---

## 4. Modified Files

| File | Change |
| :--- | :--- |
| `ai-service/src/api/server.py` | Selected `MemorySaver()` when `persist_session=False` and `create_sqlite_checkpointer(...)` only when `persist_session=True`; wrapped endpoint execution in `_orchestrator_scope(...)` to close owned SQLite connections in `finally:`. |
| `ai-service/src/agents/audit_graph.py` | Added `close_checkpointer(checkpointer)` to safely close SQLite checkpointer connections. |
| `ai-service/src/agents/orchestrator.py` | Added `LeadOrchestratorAgent.close()` delegating to `close_checkpointer(self.checkpointer)`. |
| `ai-service/tests/test_checkpoint_persistence_boundary.py` | Added 5 filesystem/database-level regression tests for non-persistent single/batch execution, evidence marker non-leakage, persistent execution + connection release, and SHA-256 rejection. |
| `docs/ai-remediation/AI-REMEDIATION-04-CHECKPOINT-PERSISTENCE.md` | This remediation report. |

---

## 5. Unresolved Governance Decision: Checkpoint Retention & Deletion Policy

When `persist_session=True`, LangGraph checkpoints written to SQLite contain serialized graph state (including evidence locators) and are retained indefinitely in the checkpoint SQLite database. **No approved retention period, TTL, or automated purge policy currently exists.** Establishing a checkpoint retention window or deletion schedule remains an **unresolved governance decision** for institutional data owners and is intentionally not fabricated or auto-deleted by this remediation.

---

## 6. Verification & Test Results

- **Focused checkpoint & FastAPI tests:**
  ```powershell
  cd ai-service
  & "C:\Users\moham\Desktop\رر\.venv\Scripts\python.exe" -m pytest tests/test_checkpoint_persistence_boundary.py tests/test_fastapi_service.py -v
  ```
  Result: **12 passed, 0 failed, 0 skipped (11.69 s)**.

- **Full AI-service pytest suite (`tests/`):**
  ```powershell
  cd ai-service
  & "C:\Users\moham\Desktop\رر\.venv\Scripts\python.exe" -m pytest tests/ -q
  ```
  Result: **104 passed, 3 skipped, 10 failed (82.12 s)**.  
  All 10 failures are pre-existing environment-dependent tests requiring the excluded external institutional dossier directory (`LAST DRAFTقوائم الفحص` / `ZU_REFERENCE_DIR`). All 104 repository-contained tests passed.
