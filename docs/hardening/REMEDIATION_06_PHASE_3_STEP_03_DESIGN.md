# REMEDIATION 06 — PHASE 3 / STEP 03 (R06-03)
## Cooperative Cancellation & Orphaned Work Prevention — Investigation & Design

**Project:** ZU-ISO-System  
**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `remediation-06/phase-2-design`  
**Baseline Commit:** `28f7b9c9b7eb36eb494aca74c2aab8a61bf6a0ed`  
**Execution Mode:** Forensic Investigation & Design Only (No Source Code Modified)

---

## 1. Current Lifecycle & Root-Cause Analysis

### 1.1 Observed End-to-End Request Lifecycle
1. **ASGI / Event Loop (`ai-service/src/api/server.py`):**
   - `RequestBodyLimitMiddleware` (`lines 70–139`) enforces the 50 MiB body cap.
   - `Depends(_require_internal_service_auth)` (`lines 1135–1147`) verifies `X-ZU-AI-Service-Token`.
   - `_validate_request_collection_limits(...)` enforces `MAX_ITEMS_PER_REQUEST` (`200`) and `MAX_EVIDENCES_PER_REQUEST` (`100`).
   - `admission.acquire()` (`lines 983–1022`) acquires an `_AnalysisPermit`.
   - `admission.run_admitted(permit, sync_fn)` (`lines 1024–1059`) submits `sync_fn` to `ThreadPoolExecutor` (`cf_future`), binds `permit.release` to `cf_future.add_done_callback(...) -> loop.call_soon_threadsafe(permit.release)`, and awaits `asyncio.shield(asyncio.wrap_future(cf_future))`.
2. **Synchronous Executor Worker (`server.py`, `orchestrator.py`, `audit_graph.py`, `local_engine.py`):**
   - `_orchestrator_scope` builds `LeadOrchestratorAgent` (with `MemorySaver` if `persist_session=False`, or `SqliteSaver` if `persist_session=True`).
   - `_build_manifest_and_locators` (`server.py:502–610`) decodes Base64 payloads, verifies SHA-256, writes temp files (`tempfile.TemporaryDirectory`), and calls `parse_pdf_file` / `parse_docx_file`.
   - When `persist_session=True`, `_ensure_session_persisted` writes the session and manifest to SQLite.
   - `analyze_audit` (`lines 1455–1499`) loops synchronously `for item in request.items:`, invoking `orchestrator.orchestrate_item(...)` -> `self.graph.invoke(...)` -> 6 LangGraph nodes -> `LocalInferenceEngine.generate(...)` (`httpx.Client(timeout=45.0)`).
   - When `persist_session=True`, `save_audit_findings` and `save_agent_traces` persist outputs; `_orchestrator_scope` closes `SqliteSaver.conn` in `finally:`.

### 1.2 Root Cause of Orphaned Work
Once `cf_future = self._executor.submit(sync_fn)` starts on the worker thread, **no cancellation signal exists** inside `sync_fn`, `_build_manifest_and_locators`, `orchestrate_item`, `AuditGraphBuilder`, or `LocalInferenceEngine`. If the HTTP client disconnects, the route task is cancelled, or `admission.shutdown()` expires its drain timeout, the worker thread continues decoding every remaining document, looping through every remaining checklist item, executing LangGraph retries, and issuing new 45-second blocking Ollama HTTP requests until the entire batch finishes.

---

## 2. Cancellation Propagation Architecture

### 2.1 `CancellationContext` Abstraction
Introduce a lightweight, thread-safe `CancellationContext` (in `ai-service/src/core/cancellation.py`):
- `cancel_event: threading.Event`
- `correlation_id: str`
- `session_id: str`
- `reason: Optional[str]` (`"client_disconnected"`, `"route_cancelled"`, `"server_shutdown"`, `"request_timeout"`, `"explicit_cancel"`)
- `cancelled_at_utc: Optional[datetime]`
- `deadline_monotonic: Optional[float]` (if a server-side deadline is configured)
- Thread-safe, idempotent `cancel(reason: str) -> bool` (guarded by `threading.Lock`: records first `reason` + `cancelled_at_utc` and sets `cancel_event`), `is_cancelled() -> bool` (`cancel_event.is_set()` or deadline exceeded), and `raise_if_cancelled() -> None` (raises `AnalysisCancelledError(reason, correlation_id, session_id)`).

### 2.2 Propagation Without Breaking LangGraph Checkpointing
- **`AuditGraphState` (`graph_state.py`) MUST NOT store `CancellationContext` or `threading.Event`:** `SqliteSaver` serializes `AuditGraphState` via `JsonPlusSerializer`; `threading.Event` is not serializable.
- Instead, pass `cancellation: Optional[CancellationContext] = None` as a runtime parameter to:
  - `_build_manifest_and_locators(..., cancellation=ctx)` -> `parse_pdf_file(..., cancellation=ctx)` / `parse_docx_file(..., cancellation=ctx)`
  - `LeadOrchestratorAgent.orchestrate_item(..., cancellation=ctx)`
  - `AuditGraphBuilder` (which is already instantiated **per request** inside `LeadOrchestratorAgent.__init__`, `orchestrator.py:94`) via an internal attribute `self._cancellation` set for the duration of `orchestrate_item` and cleared in `finally:`
  - `LocalInferenceEngine.generate(..., cancellation=ctx)`

---

## 3. Cancellation State Machine

```text
  [ACTIVE_RUNNING] ──(cancel_event not set, deadline not expired)──► [COMPLETED]
         │
         ├──[Client Disconnect (is_disconnected)]──► reason="client_disconnected" ──┐
         ├──[Route CancelledError]─────────────────► reason="route_cancelled"     ──┤
         ├──[Server Shutdown]──────────────────────► reason="server_shutdown"     ──┼─► [CANCELLING]
         └──[Deadline Expired]─────────────────────► reason="request_timeout"     ──┘      │
                                                                                           ▼
                                                       Worker hits next checkpoint -> raises AnalysisCancelledError
                                                                                           │
                                                                                           ▼
                                                       _orchestrator_scope finally closes SQLite/temp resources
                                                                                           │
                                                                                           ▼
                                                       cf_future finishes -> _on_executor_done -> permit.release()
```

- **Idempotency:** Subsequent calls to `ctx.cancel(...)` return `False` and preserve the original `reason` and `cancelled_at_utc`.
- **Distinct Termination Causes:**
  - *Client disconnect* -> `reason="client_disconnected"`
  - *Explicit application / route cancellation* -> `reason="route_cancelled"` / `"explicit_cancel"`
  - *Server shutdown* -> `reason="server_shutdown"`
  - *Internal deadline* -> `reason="request_timeout"`
  - *Normal completion* -> `is_cancelled() == False`, `200 OK`

---

## 4. HTTP Disconnect Detection Findings

- In ASGI/FastAPI/Starlette, client disconnect after the request body is consumed does **not** guarantee immediate `CancelledError` on `await asyncio.shield(async_fut)` across all servers/transports.
- **Safe Disconnect Monitoring:** Inside `run_admitted(...)` (which runs *after* Pydantic has already consumed and parsed the request body, so it never interferes with `RequestBodyLimitMiddleware` or body reading), if an optional `http_request: Optional[Request]` is supplied:
  - Spawn **one** bounded async monitor task per active request (at most `MAX_CONCURRENT_ANALYSES` tasks—never unbounded) that polls `await http_request.is_disconnected()` every `0.25s` (or checks `deadline_monotonic`) while `async_fut` is pending, calling `cancel_ctx.cancel("client_disconnected")` if disconnected.
  - Cancel and await the monitor task cleanly in `run_admitted`'s `finally:` block.
- On `asyncio.CancelledError` in the route/awaiter: call `cancel_ctx.cancel("route_cancelled")` and detach cleanly (never claiming HTTP 499 delivery after disconnect).

---

## 5. LangGraph & Agent Integration Strategy

- **Safe Checkpoints:**
  1. In `orchestrate_item(...)` before `self.graph.invoke(...)`.
  2. At the start of each LangGraph node (`applicability_governance_node`, `evidence_retrieval_citation_node`, `compliance_analysis_node`, `critic_verification_node`, `human_review_gate_node`, `finalization_persistence_node`) via `self._check_cancelled()`.
  3. At the top of `for item in request.items:` in `analyze_audit` (`server.py:1455`) and `execute_audit` (`orchestrator.py:181`).
- **Preventing False Success:** In `analyze_audit` (`server.py:1467`) and `execute_audit` (`orchestrator.py:191`), `except AnalysisCancelledError: raise` **must** precede `except Exception as exc:` so cancellation is **never** caught as a per-item error and returned as a `200 OK` `REQUIRES_HUMAN_REVIEW` finding.
- If the HTTP caller is still connected when `AnalysisCancelledError` surfaces (e.g., `server_shutdown` or `request_timeout`), FastAPI returns HTTP `503` (shutdown) or `504` (timeout) — never `200 OK`.

---

## 6. Ollama Inference Cancellation Capabilities & Limitations

- `LocalInferenceEngine.generate()` (`local_engine.py:225`) uses synchronous `httpx.Client(timeout=float(self.timeout))` with `POST {self.host}/api/generate` (`"stream": False`).
- **Realistic Limitation (Documented Explicitly):**
  - Setting `threading.Event` does **not** interrupt an already-blocked synchronous `httpx.Client.post()` socket read.
  - Ollama's non-streaming `/api/generate` endpoint does not provide a separate cancel-by-ID API in this integration.
- **Safe Mitigation:**
  1. Check `cancellation.raise_if_cancelled()` **before** `self.check_health()` and **before** `client.post(...)`.
  2. Clamp the `httpx.Client(timeout=...)` to `min(float(self.timeout), remaining_deadline)` when a deadline is configured, so an Ollama call cannot outlive the request deadline.
  3. Check `cancellation.raise_if_cancelled()` **immediately after** `client.post(...)` returns (before JSON parsing / returning `EngineResponse`), preventing wasted downstream agent/critic work.
  4. Preserve `DEGRADED_NO_LLM` fallback when Ollama is unreachable (`check_health()` fails).

---

## 7. Evidence Extraction Cancellation & Resource Cleanup

- Check `cancellation.raise_if_cancelled()` in:
  - `_build_manifest_and_locators` before processing each `EvidenceInputPayload` (between documents).
  - `parse_pdf_file` (`pdf_parser.py:57`) before each page.
  - `parse_docx_file` (`docx_parser.py:48, 70`) before each paragraph and table.
  - Text line loop (`server.py:443`) periodically (e.g. every 500 lines).
- **Resource Leak Fix in `pdf_parser.py`:** Currently `pdf_parser.py:49–84` calls `doc.close()` only at line 84. Wrapping `doc = pymupdf.open(str(p))` in `try ... finally: doc.close()` guarantees the PDF file handle is closed even when `AnalysisCancelledError` is raised mid-document.
- `tempfile.TemporaryDirectory` (`server.py:341`) already uses `with`, guaranteeing temp directory/file deletion when `AnalysisCancelledError` unwinds.

---

## 8. Persistence & Audit Integrity

- **`persist_session=False`:** `MemorySaver` only; zero SQLite writes; `orchestrator.close()` runs in `_orchestrator_scope`'s `finally:`.
- **`persist_session=True`:**
  - If cancelled *before* `save_audit_findings` / `save_agent_traces`, `AnalysisCancelledError` unwinds `_execute_item` / `_execute_audit` **without** writing partial finding sets.
  - `_orchestrator_scope`'s `finally:` closes the `SqliteSaver` SQLite connection cleanly.
  - Existing `AuditSession` / `AuditFinding` / `AgentTraceEntry` schemas and Remediation 04 invariants remain unchanged.

---

## 9. R06-02 Compatibility Analysis

- `_AnalysisAdmissionController` tracks active `CancellationContext`s in `self._active_contexts: set[CancellationContext]` (added when `run_admitted` starts, removed in `_on_executor_done` / before `permit.release()`).
- During `admission.shutdown()`, after `_shutting_down = True` and draining `_waiters`, `shutdown()` calls `ctx.cancel("server_shutdown")` on every active context so active workers exit promptly at their next cancellation checkpoint.
- **Critical R06-02 invariant preserved:** Calling `ctx.cancel(...)` does **not** release the `_AnalysisPermit`; `permit.release()` remains bound **exclusively** to `cf_future.add_done_callback(...) -> loop.call_soon_threadsafe(permit.release)`.

---

## 10. Configuration Changes (Optional / Minimal)

No breaking configuration changes required. Optionally add:
- `DISCONNECT_POLL_INTERVAL_SECONDS` (`ZU_DISCONNECT_POLL_INTERVAL_SECONDS`, default `0.25`, valid `0.05..5.0`)
- `ANALYSIS_REQUEST_TIMEOUT_SECONDS` (`ZU_ANALYSIS_TIMEOUT_SECONDS`, default `90.0`, valid `5.0..600.0`) to align server-side deadline with `.NET` `TimeoutSeconds = 90`.

---

## 11. Deterministic Test Plan (`ai-service/tests/test_cooperative_cancellation.py`)

Using `threading.Event` / `asyncio.Event` barriers (no sleep-only assumptions):
1. Cancellation before executor submission (pre-cancelled `CancellationContext`).
2. Cancellation immediately after executor submission (before `_build_manifest_and_locators`).
3. Cancellation between LangGraph nodes (verify subsequent nodes and `finalization_persistence` do not run).
4. Cancellation before Ollama inference (`LocalInferenceEngine.generate()` raises `AnalysisCancelledError` without issuing `POST /api/generate`).
5. Cancellation while an Ollama HTTP request is in progress (post-response check raises `AnalysisCancelledError` immediately after `httpx.Client.post` returns, proving application-level vs transport-level behavior).
6. Cancellation between evidence documents (2nd document never decoded/extracted).
7. Cancellation during `admission.shutdown()` (`ctx.cancel("server_shutdown")` stops multi-item loop cleanly).
8. Repeated cancellation calls (`ctx.cancel()` is idempotent, preserves first reason/timestamp).
9. Cancellation racing with normal completion (no permit double-release or negative active count).
10. Temp file & `pymupdf` handle cleanup on mid-PDF cancellation (`TemporaryDirectory` removed, file handle closed).
11. Persistence consistency when `persist_session=True` and cancelled mid-batch (no partial findings saved, SQLite connection closed).
12. Permit retention until actual executor callable exits (R06-02 invariant preserved).
13. No `200 OK` false-success response after cancellation.

---

## 12. Risks & Unresolved Limitations

- **Blocking Ollama call:** An in-flight `httpx.Client.post()` to Ollama cannot be aborted mid-socket-read by `threading.Event`; it stops at the clamped deadline (`min(LOCAL_LLM_TIMEOUT, remaining_deadline)`) or when the response returns.
- **CPU-bound single-page parse:** Cancellation is checked between pages/paragraphs/tables, not inside C-level MuPDF `get_text("blocks")` for a single page.

---

## 13. Expected Implementation Files

- `ai-service/src/core/cancellation.py` (new: `CancellationContext`, `AnalysisCancelledError`)
- `ai-service/config/settings.py` (optional `DISCONNECT_POLL_INTERVAL_SECONDS`, `ANALYSIS_REQUEST_TIMEOUT_SECONDS`)
- `ai-service/src/api/server.py` (disconnect/shutdown cancellation wiring, `_build_manifest_and_locators` & `analyze_audit` checks)
- `ai-service/src/agents/orchestrator.py` & `ai-service/src/agents/audit_graph.py` (node/item checkpoints, `except AnalysisCancelledError: raise`)
- `ai-service/src/agents/inference/local_engine.py` (pre/post-inference cancellation checks + remaining-deadline timeout clamping)
- `ai-service/src/ingestion/pdf_parser.py` & `docx_parser.py` (per-page/paragraph/table checks + `try/finally: doc.close()` in `pdf_parser.py`)
- `ai-service/tests/test_cooperative_cancellation.py` (new deterministic test suite)
- `docs/hardening/REMEDIATION_06_PHASE_3_STEP_03_REPORT.md` (implementation report after validation)

---

## 14. Explicit Scope Boundaries

- No source code modified in this design phase.
- Preserves R06-01, R06-02, Remediation 04, Remediation 05, and V1 scope (`ROLE_QUALITY_MANAGER`, `HEALTH_CENTER`, advisory-only outputs).
- R06-04 (extraction bounds), R06-05 (SQLite WAL/`busy_timeout`), and R06-06 (lifecycle/caching) remain out of scope for Step 03.

---

## 15. Design Review Clarifications (Verified Against Installed Runtime)

### 15.1 Ollama & HTTPX Timeout Semantics (Verified `httpx 0.28.1`)
- **Cooperative vs. Transport Interruption:** `LocalInferenceEngine.generate()` (`ai-service/src/agents/inference/local_engine.py:225`) uses synchronous `httpx.Client(timeout=float(self.timeout))` calling `POST {self.host}/api/generate` with `"stream": False`. Setting `threading.Event` does **not** forcibly interrupt an already-blocked synchronous socket read, and Ollama's non-streaming `/api/generate` does not provide a cancel-by-ID endpoint in this integration.
- **Accurate HTTPX Timeout Semantics:** In `httpx`, `timeout` governs individual network inactivity operations (connect, read, write, pool—with read timeout applied per received data chunk), **not** as a strict total wall-clock bound for the entire Ollama response. Accordingly, total residual execution duration for an in-flight call is not guaranteed by HTTPX timeout alone, and the R06-02 `_AnalysisPermit` remains occupied until the callable actually exits.
- **`AnalysisCancelledError` Propagation in `LocalInferenceEngine.generate()` (`local_engine.py:201, 251–256`):** The first cancellation checkpoint (`cancellation.raise_if_cancelled()`) runs **before `self.check_health()`** (since `check_health()` performs an HTTP `GET /api/tags` call), and `except AnalysisCancelledError: raise` precedes `except Exception as ex:` so pre- and post-inference cancellation checkpoints are never wrapped into `EngineUnavailableError` or converted into a fallback finding.

### 15.2 Evidence Extraction, Audit Session & Complete Atomic Persistence Lifecycle (`persist_session=True`)
- **Extraction Cancellation & Cleanup (`server.py:_decode_and_extract_evidence_bytes`, `pdf_parser.py`, `docx_parser.py`):**
  - `except AnalysisCancelledError: raise` must precede `except (IngestionError, Exception)` (PDF) and `except (IngestionError, OfficeLockFileIgnoredError, Exception)` (DOCX) in `_decode_and_extract_evidence_bytes` so cancellation is never converted into `EXTRACTION_FAILED` warnings.
  - `pymupdf.open()` in `pdf_parser.py` is wrapped in `try ... finally: doc.close()`; `tempfile.TemporaryDirectory` (`with` block) cleans up temp directories/files on unwind.
- **API-Owned Repository & Disabling Graph-Level Persistence (`server.py:1357, 1446`, `orchestrator.py:96`, `audit_graph.py:601–603`):**
  - `_build_orchestrator()` passes `repository=None` and `persist_traces=False` to `LeadOrchestratorAgent` (and `AuditGraphBuilder`), disabling mid-graph `finalization_persistence_node()` writes (`audit_graph.py:603`) and avoiding FK failures (`agent_execution_traces.session_id -> audit_sessions.session_id`).
  - `server.py` holds its own API-owned `api_repo = _get_repository()` when `persist_session=True` (never relying on `orchestrator.repository`).
- **Complete Atomic Bundle (`repository.py:29–250`, `schema.sql`):**
  - Add `AuditRepository.save_completed_session_bundle(session, manifest, locators, findings, traces)` using **one** `with self.db.get_connection() as conn:` transaction (never calling public `save_*` methods that open separate connections and commit independently).
  - Persists these exact eight existing tables in order: `audit_sessions`, `dossier_manifests`, `dossier_documents`, `extracted_locators`, `audit_findings`, `absence_provenance_records`, `finding_evidence_links`, and `agent_execution_traces`, preserving existing field mappings, `ON CONFLICT` behavior, and FK relationships. Any failure rolls back every row.
  - `audit_review_history` is **intentionally excluded** from this initial analysis bundle because it records subsequent human review events and must remain untouched by this workflow.
- **All-Thread Checkpoint Cleanup (`SqliteSaver.delete_thread`):** `_execute_item` and `_execute_audit` record every per-item `thread_id` in `created_thread_ids: List[str]` before calling `orchestrate_item(...)`. On `AnalysisCancelledError` or failed persistence in `persist_session=True` mode, cleanup invokes `checkpointer.delete_thread(tid)` per `thread_id` (guarded per-thread in `try/except`) before `_orchestrator_scope` closes `SqliteSaver.conn`. `delete_thread` performs logical SQLite row deletion, not physical WAL sanitization.

### 15.3 ASGI Disconnect Monitoring (`fastapi 0.162.5`, `starlette 1.10.0`)
- **Verified `Request.is_disconnected()` Implementation (`starlette.requests.Request`):** Uses `with anyio.CancelScope() as cs: cs.cancel(); message = await self._receive()`, setting `self._is_disconnected = True` if `message.get("type") == "http.disconnect"`.
- **Receive-Consumer Safety & Cleanup:** Started in `run_admitted` only after FastAPI/Pydantic consumes the request body; cancelled and awaited (`suppress(asyncio.CancelledError)`) in `run_admitted`'s `finally:` block across normal completion, route cancellation, exceptions, and shutdown.

### 15.4 Per-Request Context Wiring, State Machine & Exception Boundaries
- **Per-Request `CancellationContext` Wiring (No `AuditGraphState`, No Global State):**
  - `_build_orchestrator(..., cancellation=ctx)` instantiates a dedicated per-request `LocalInferenceEngine(..., cancellation=ctx)`, `LeadOrchestratorAgent(..., cancellation=ctx)`, `AuditGraphBuilder(..., cancellation=ctx)`, and sub-agents (`ApplicabilityGovernanceAgent`, `EvidenceAnalysisCitationAgent`, `ComplianceGapAnalysisAgent`, `VerificationCriticAgent`). Each request owns isolated instances—zero shared mutable global state and zero `threading.Event` serialization in `AuditGraphState`.
- **Active-Context Registry & Executor Submission Failure:**
  - `_AnalysisAdmissionController` maintains `self._active_contexts: Dict[str, CancellationContext]` (bounded by `MAX_CONCURRENT_ANALYSES`), registering `ctx` before `self._executor.submit(sync_fn)` and deregistering in `_on_executor_done` via `loop.call_soon_threadsafe`.
  - If `self._executor.submit(sync_fn)` raises before a `Future` exists, `self._active_contexts.pop(ctx_key, None)` removes the context and `permit.release()` releases the permit immediately.
  - During `admission.shutdown()`, `shutdown()` signals `ctx.cancel("server_shutdown")` for all active contexts without releasing permits prematurely.
- **Monotonic State Transitions & Separate Persistence / Cleanup Tracking:**
  - Execution/cancellation state (`CancellationContext.state`):
    - `ACTIVE -> CANCELLED` (cancellation wins before commit; cleanup failure never converts `CANCELLED` into `FAILED`).
    - `ACTIVE -> FAILED` (unexpected worker exception before commit).
    - `ACTIVE -> COMMITTING -> COMPLETED` (terminal success after `try_begin_commit()`).
    - `ACTIVE -> COMMITTING -> FAILED` (durable persistence failure when `persist_session=True`).
  - Durable persistence outcome (`CancellationContext.persistence_outcome`, kept semantically separate from `state`):
    - `"NOT_REQUESTED"` when `persist_session=False` and execution reaches `COMPLETED` (never represented as `"COMMITTED"`).
    - `"COMMITTED"` when `persist_session=True` and `save_completed_session_bundle(...)` commits.
    - `"FAILED"` when `persist_session=True` and `save_completed_session_bundle(...)` fails.
    - `"ABORTED_BY_CANCELLATION"` when cancelled before commit (`ACTIVE -> CANCELLED`).
  - `cancel()` never overwrites `COMMITTING` or `COMPLETED`. Checkpoint cleanup success/failure (`cleanup_succeeded`, `cleanup_errors`) is also tracked separately from `CancellationContext.state`.
- **Mandatory `except AnalysisCancelledError: raise` Boundaries:** `local_engine.py:251`, `server.py:351, 400, 1467`, `applicability_agent.py:131`, `evidence_agent.py:116, 178`, `compliance_agent.py:407`, and `orchestrator.py:191`.
- **R06-02 Invariant Preserved:** `permit.release()` remains bound exclusively to `cf_future.add_done_callback(...) -> loop.call_soon_threadsafe(permit.release)` (plus `submit()` failure rollback).

### 15.5 Additional Deterministic Tests for Clarified Races
- `AnalysisCancelledError` propagating through `LocalInferenceEngine.generate()` without becoming `EngineUnavailableError` or a fallback finding.
- Cancellation inside PDF extraction and DOCX extraction propagating without `EXTRACTION_FAILED`, closing `pymupdf` handles, and removing temp directories.
- Atomic rollback on persistence failure (including `absence_provenance_records` and `finding_evidence_links`) using the separate API-owned `AuditRepository`.
- Cancellation cleanup failure (`delete_thread` raising) while still closing `SqliteSaver` and keeping `CancellationContext.state == "CANCELLED"`.
- `ACTIVE -> CANCELLED` vs. `ACTIVE -> COMMITTING` race (and `ACTIVE -> COMMITTING -> FAILED` on persistence failure).
- Active-context deregistration and permit release when `executor.submit()` raises before a `Future` exists.
- Per-request `CancellationContext` isolation across two sequential/concurrent requests (no leaked cancellation state).
- Monitor-task `.done()` cleanup across `200`, `422`/`500`, `CancelledError`, and `shutdown()`.

