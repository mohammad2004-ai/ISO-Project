# REMEDIATION 06 — PHASE 2: Resource Governance & Operational Isolation
## Remediation Design Specification (Design Only — No Implementation)

**Project:** ZU-ISO-System  
**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `remediation-06/phase-2-design`  
**Baseline Commit:** `309f803cfaa5e21a7c726c66d84183a8ce039be5`  
**Phase 1 Report:** [REMEDIATION_06_PHASE_1_FORENSIC_REPORT.md](./REMEDIATION_06_PHASE_1_FORENSIC_REPORT.md)

---

## 1. Executive Design Summary

This document specifies the Phase 2 remediation design for all six confirmed findings (`R06-01` through `R06-06`) identified in the Phase 1 forensic investigation, while preserving all verified controls (`R06-07`: Remediation 04 `persist_session` isolation, Remediation 05 `X-ZU-AI-Service-Token` authentication and loopback enforcement, V1 `ROLE_QUALITY_MANAGER` + `HEALTH_CENTER` scope, and advisory-only outputs).

The design establishes deterministic, fail-closed resource boundaries across the `.NET` -> FastAPI -> LangGraph -> Ollama -> SQLite pipeline:
- **R06-01:** Unified `15 MiB` per-file and `30 MiB` cumulative raw evidence limits, a hard `50 MiB` ASGI streaming body ceiling, and bounded `items`/`evidences` collections. The body ceiling is an independent final limit; remaining capacity after Base64 evidence is not guaranteed metadata capacity.
- **R06-02:** Explicit bounded admission using `asyncio.Queue(maxsize=4)` and fixed workers backed by a dedicated `ThreadPoolExecutor`; default analysis concurrency is `1`. Queue-full requests fail fast with HTTP `503`.
- **R06-03:** Deadline signaling and cooperative `threading.Event` cancellation. Cancellation is checked between items/nodes and around inference calls; a running Python thread or in-flight Ollama generation is not claimed to be forcibly terminated.

- **R06-04:** Configurable PDF, DOCX, and text extraction bounds with explicit rejection over silent truncation.
- **R06-05:** SQLite `WAL` mode + `busy_timeout = 10000` on `zu_langgraph_checkpoints.db` and `zu_audit.db`, paired with concurrency bounding.
- **R06-06:** Startup caching of immutable `applicability_rules`, FastAPI `lifespan` resource management (`httpx.Client` pool + shutdown event), and Uvicorn `timeout_graceful_shutdown`.

---

## 2. Findings-to-Remediation Traceability Matrix

| Finding ID | Severity | Source Evidence | Target Components | Design Section |
|---|---|---|---|---|
| **R06-01** | High | `server.py:62,140–176,287–291,502–531`; `AiServiceSettings.cs:13`; `AiAnalysisService.cs:2008–2009` | `settings.py`, `server.py`, `AiServiceSettings.cs`, `AiAnalysisService.cs` | §6.1 |
| **R06-02** | High | `server.py:955,1030,1192–1197`; `AiAnalysisService.cs:1087,1363` | `settings.py`, `server.py`, `AiAnalysisService.cs` | §6.2 |
| **R06-03** | High | `server.py:955–1070`; `orchestrator.py:144`; `local_engine.py:225`; `AiAnalysisService.cs:814,977–982` | `server.py`, `orchestrator.py`, `audit_graph.py`, `local_engine.py`, `AiAnalysisService.cs` | §6.3 |
| **R06-04** | Medium | `pdf_parser.py:57–85`; `docx_parser.py:47–80`; `server.py:440–457` | `settings.py`, `pdf_parser.py`, `docx_parser.py`, `server.py` | §6.4 |
| **R06-05** | Medium | `audit_graph.py:699–704`; `database.py:18–25` | `audit_graph.py`, `database.py`, `settings.py` | §6.5 |
| **R06-06** | Low | `server.py:788–810,1192–1197`; `local_engine.py:153,225`; `loader.py` | `server.py`, `local_engine.py`, `orchestrator.py` | §6.6 |

---

## 3. Proposed Architecture

```text
[.NET AiAdvisoryController (CancellationToken)]
   │
   ▼  (15 MiB/file, 30 MiB cumulative raw, 90s attemptCts)
[.NET AiAnalysisClient] ──(X-ZU-AI-Service-Token, X-Correlation-ID, X-Request-Timeout-Seconds)──►
   │
   ▼
[Python ASGI Body-Size Middleware (<= 50 MiB streaming)]
   │
   ├─► GET /health, /ready  (outside analysis queue; Remediation 05 auth intact)
   │
   └─► POST /api/v1/analyze-item | /api/v1/analyze-audit (async def)
         │
         ├─► Admission: asyncio.Queue(maxsize=MAX_WAITING_ANALYSES)
         │     (put_nowait; HTTP 503 + Retry-After if full)
         │
         ├─► Fixed worker set (MAX_CONCURRENT_ANALYSES) + dedicated ThreadPoolExecutor
         │
         ├─► Disconnect & Deadline Monitor Task (polls request.is_disconnected() + monotonic deadline)
         │     sets threading.Event (cancel_event); queued cancelled jobs are skipped
         │
         └─► Worker executes bounded synchronous analysis in ThreadPoolExecutor
               ├─► Bounded Extraction (PDF/DOCX/Text caps -> explicit status handling)
               ├─► LeadOrchestratorAgent (cached immutable rules, cooperative cancellation checks)
               ├─► LocalInferenceEngine (shared pooled httpx.Client; per-operation timeout + absolute deadline checks)
               └─► SqliteSaver / MemorySaver (WAL + busy_timeout when persist_session=True)
```

```

---

## 4. Configuration Specification

All limits are configurable via `ai-service/config/settings.py` (`ZU_*` environment variables) with safe defaults:

| Key (`Settings` / Env Var) | Default | Valid Range | Purpose |
|---|---|---|---|
| `MAX_EVIDENCE_PAYLOAD_BYTES` / `ZU_MAX_EVIDENCE_BYTES` | `15728640` (15 MiB) | `65536` .. `52428800` | Authoritative per-file decoded limit (matches `.NET` `15 MiB`). |
| `MAX_CUMULATIVE_EVIDENCE_BYTES` / `ZU_MAX_CUMULATIVE_EVIDENCE_BYTES` | `31457280` (30 MiB) | `65536` .. `104857600` | Cumulative decoded evidence limit per request (matches `.NET` `30 MiB`). |
| `MAX_REQUEST_BODY_BYTES` / `ZU_MAX_REQUEST_BODY_BYTES` | `52428800` (50 MiB) | `>= MAX_CUMULATIVE_EVIDENCE_BYTES` | Streaming HTTP body cap (`30 MiB` raw -> `40 MiB` Base64 + `10 MiB` JSON/criteria overhead). |
| `MAX_ITEMS_PER_REQUEST` / `ZU_MAX_ITEMS_PER_REQUEST` | `200` | `1` .. `1000` | Max `CriterionInputPayload` entries in `/api/v1/analyze-audit`. |
| `MAX_EVIDENCES_PER_REQUEST` / `ZU_MAX_EVIDENCES_PER_REQUEST` | `100` | `1` .. `500` | Max `EvidenceInputPayload` entries per request. |
| `MAX_CONCURRENT_ANALYSES` / `ZU_MAX_CONCURRENT_ANALYSES` | `1` | `1` .. `16` | Fixed number of analysis workers and executor threads; increase only after target-hardware load testing. |
| `MAX_WAITING_ANALYSES` / `ZU_MAX_WAITING_ANALYSES` | `4` | `0` .. `32` | Exact `asyncio.Queue.maxsize`; enqueue uses `put_nowait`, so no unbounded coroutines wait for queue capacity. |
| `ANALYSIS_REQUEST_TIMEOUT_SECONDS` / `ZU_ANALYSIS_TIMEOUT_SECONDS` | `90.0` | `5.0` .. `600.0` | Server-side execution deadline (clamped by `X-Request-Timeout-Seconds`). |
| `MAX_PDF_PAGES` / `ZU_MAX_PDF_PAGES` | `150` | `1` .. `2000` | Max PDF pages per file. |
| `MAX_LOCATORS_PER_DOCUMENT` / `ZU_MAX_LOCATORS_PER_DOC` | `5000` | `10` .. `50000` | Max extracted locators (blocks/paragraphs/cells/lines) per document. |
| `MAX_EXTRACTED_CHARS_PER_DOC` / `ZU_MAX_EXTRACTED_CHARS_PER_DOC` | `500000` | `1000` .. `5000000` | Max extracted characters per document. |
| `MAX_TOTAL_EXTRACTED_CHARS` / `ZU_MAX_TOTAL_EXTRACTED_CHARS` | `2000000` | `10000` .. `20000000` | Max total extracted characters across all documents in one request. |
| `SQLITE_BUSY_TIMEOUT_MS` / `ZU_SQLITE_BUSY_TIMEOUT_MS` | `10000` | `1000` .. `60000` | `PRAGMA busy_timeout` for both `zu_audit.db` and `zu_langgraph_checkpoints.db`. |
| `UVICORN_GRACEFUL_SHUTDOWN_SECONDS` / `ZU_GRACEFUL_SHUTDOWN_SECONDS` | `30` | `5` .. `120` | `timeout_graceful_shutdown` passed to `uvicorn.run`. |

---

## 5. Cross-Service Contract

| Aspect | .NET (`AiAnalysisClient` / `AiAdvisoryService`) | Python (`FastAPI` / `server.py`) | LangGraph / Ollama / SQLite |
|---|---|---|---|
| **Auth & Loopback** | Sends `X-ZU-AI-Service-Token` + `X-Correlation-ID`; validates loopback `BaseUrl` | Constant-time auth check before admission/parsing | Loopback Ollama enforced via `is_loopback_host` |
| **Per-File / Cumulative** | `15 MiB` / file; `30 MiB` cumulative raw | `15 MiB` / file; `30 MiB` cumulative raw; `50 MiB` HTTP body | Extraction bounded before `AuditGraphState` |
| **Timeout** | `TimeoutSeconds` (`90s`) via `attemptCts`; sends `X-Request-Timeout-Seconds` | Effective deadline = `min(ANALYSIS_REQUEST_TIMEOUT_SECONDS, header)` | `LocalInferenceEngine` uses `min(LOCAL_LLM_TIMEOUT, remaining_deadline)` |
| **Cancellation** | `CancellationToken` cancels `HttpClient`; persists `CANCELLED`/`TIMEOUT` | Async disconnect watcher sets `cancel_event` (`threading.Event`) | Checked between items, nodes, and before Ollama POST |
| **Saturation** | Retries HTTP `503` up to `MaxRetries` (`RetryBaseDelayMs * attempt`, does **not** read `Retry-After`); trips circuit breaker on repeated `503` | Returns HTTP `503` + `Retry-After: 5` when bounded queue is full | Fixed workers and queue cap admitted work at `MAX_CONCURRENT_ANALYSES + MAX_WAITING_ANALYSES` |
| **Checkpoints** | `PersistSession = false` by default in `AiAdvisoryService` | `MemorySaver` (`false`) vs `SqliteSaver` (`true`) | SQLite uses `WAL` + `busy_timeout=10000` + `close()` in `finally:` |

---

## 6. Detailed Remediation Specifications

### 6.1 R06-01 — Request Governance
- **Target Files:** `ai-service/config/settings.py`, `ai-service/src/api/server.py`, `backend/ZU.IsoSystem.Api/Common/AiServiceSettings.cs`.
- **Size Arithmetic:** Base64 length is `4 * ceil(raw_bytes / 3)`. Exactly `30 MiB` raw evidence becomes exactly `40 MiB` (`41,943,040` bytes). The `50 MiB` request-body limit leaves at most `10 MiB` for JSON syntax, evidence metadata, criteria, policies, notes, and other fields. This is a hard aggregate ceiling, **not** proof that every maximum collection count plus every maximum metadata field fits simultaneously. Acceptance must measure representative serialized Health Center payloads and include a boundary fixture with the largest supported valid combination. Do not silently raise the cap if that fixture fails; review the actual contract and memory budget first.
- **Streaming Enforcement:** Add pure ASGI middleware wrapping `app` inside `create_app`: reject `Content-Length > MAX_REQUEST_BODY_BYTES` immediately with HTTP `413`, and count actual incoming `http.request` chunks when length is absent or untrusted. The middleware must emit one valid `413` response before forwarding body data to FastAPI/Pydantic; it must not buffer the body itself or raise an uncaught exception after response transmission begins. Test content-length, chunked/streamed bodies, and disconnect during upload.
- **Error Semantics:** `413` for HTTP body > `50 MiB`, per-file decoded bytes > `15 MiB`, or cumulative decoded bytes > `30 MiB`; `422` for `items` > `200`, `evidences` > `100`, or SHA-256 mismatch.
- **Alternatives Considered:** Route-level size check is rejected because it occurs after framework body parsing/buffering.
- **Regression Risks & Rollback:** Preserve existing .NET metadata-only downgrade behavior for over-limit files; any limit increase requires a measured memory-budget review.

### 6.2 R06-02 — Concurrency Governance
- **Selected Admission Model:** Use fixed async worker tasks consuming `asyncio.Queue(maxsize=MAX_WAITING_ANALYSES)`. Each endpoint creates a job/future and calls `put_nowait`; if full, return HTTP `503` immediately with `Retry-After: 5`. Do not create unbounded coroutines waiting on `Queue.put()`.
- **Execution Model:** `MAX_CONCURRENT_ANALYSES` fixed workers submit synchronous extraction/LangGraph work to a dedicated `ThreadPoolExecutor(max_workers=MAX_CONCURRENT_ANALYSES)`. The queue holds only waiting jobs; workers own active jobs. Default `MAX_CONCURRENT_ANALYSES=1`, `MAX_WAITING_ANALYSES=4`, so at most one analysis is active plus four queued. A request disconnected while queued is marked cancelled and skipped when dequeued. `/health` and `/ready` do not enter this queue.
- **Queue Lifecycle:** Create queue, workers, and executor in FastAPI lifespan. On shutdown, stop accepting new jobs, mark queued/active jobs cancelled, drain within the graceful-shutdown budget, then close owned resources. A running thread is not force-killed; see R06-03 and R06-06.
- **.NET Retry Behavior:** .NET does not parse `Retry-After`; it uses its own retry delay and retries HTTP `503`. Keep `503` for compatibility and include `Retry-After: 5` for observability/future clients; do not claim .NET currently honors the header.
- **AuditLocks Note:** The existing per-audit .NET `AuditLocks` dictionary lifecycle is not changed by this remediation and remains a separate follow-up concern.

### 6.3 R06-03 — Deadline & Cancellation
- **Contract:** .NET sends `X-Request-Timeout-Seconds` matching its per-attempt timeout. Python clamps this value to its configured maximum and computes an absolute `time.monotonic()` deadline.
- **Cooperative Cancellation:** Pass an `ExecutionControl(deadline_monotonic, cancel_event: threading.Event)` through `analyze_audit`, `orchestrate_item`, graph nodes, and `LocalInferenceEngine`. Check cancellation/deadline before each item, at graph-node entry/exit, before starting inference, and immediately after inference returns. The async request handler runs a disconnect/deadline monitor and sets the event when the caller disconnects or deadline expires.
- **Hard-Limit Caveat:** Setting a `threading.Event` does not interrupt a synchronous function already executing in a worker thread. An in-flight synchronous `httpx.Client` request cannot be assumed to stop immediately because the event was set. Clamp each Ollama HTTP operation's connect/read/write/pool timeouts to the remaining budget, check the absolute monotonic deadline after the call, and stop before subsequent graph nodes/items. HTTPX phase timeouts alone do not prove a strict wall-clock deadline if a peer continues making progress. Do not claim the Ollama server stopped generation unless an integration test against the deployed version proves it; otherwise classify in-flight generation cancellation as best-effort and bounded by the configured HTTP operation timeout.
- **Request/Worker Ownership:** If the handler returns `504` or the client disconnects while a worker thread is running, the worker slot remains occupied until the underlying thread exits. Never release admission capacity merely because the awaiting coroutine was cancelled. Queued cancelled jobs are skipped. This prevents orphaned work bypassing the concurrency cap.
- **HTTP Semantics:** Deadline expiry returns `504` when a response can still be delivered. A disconnected client cannot be relied upon to receive `499`; record cancellation/deadline state in structured logs and the existing .NET run lifecycle. Preserve `DEGRADED_NO_LLM` behavior when Ollama is offline.

### 6.4 R06-04 — Extraction Bounds
- **Target Files:** `ai-service/src/ingestion/pdf_parser.py`, `ai-service/src/ingestion/docx_parser.py`, `ai-service/src/api/server.py`.
- **Batch Policy (Resolved):** In `/api/v1/analyze-audit`, isolate an extraction-limit failure to the offending evidence document: mark it `EXTRACTION_FAILED`, include a stable machine-readable reason and human-readable warning, retain original metadata and verified SHA-256 provenance, and continue other valid evidence. The failed document is excluded from text-derived analysis and must not be represented as successfully analyzed, compliant, or non-compliant. For `/api/v1/analyze-item`, return deterministic `422` when evidence cannot be safely extracted.
- **No Silent Truncation:** Exceeding a configured page/locator/character limit is an explicit extraction failure, not partial text presented as complete evidence. Keep parser exceptions typed and map them consistently at the API boundary.
- **DOCX Merged-Cell Deduplication:** Guard `docx_parser.py` against `python-docx` merged-cell repetition by tracking seen `cell._tc` elements while still enforcing paragraph/cell/locator limits.

### 6.5 R06-05 — SQLite Contention
- **Target Files:** `ai-service/src/agents/audit_graph.py` (`create_sqlite_checkpointer`), `ai-service/src/storage/database.py` (`DatabaseManager.get_connection`).
- **Connection Configuration:** Set `journal_mode=WAL` once during controlled database initialization for each local database and verify the returned mode. Apply `busy_timeout=10000` to every newly opened connection; apply `synchronous=NORMAL` to each connection as required by SQLite semantics. Do not blindly toggle journal mode on every connection open if that creates avoidable locking.
- **WAL Limitations:** WAL allows concurrent readers with one writer, **not** multiple simultaneous writers; SQLite still serializes writes. Pair WAL and `busy_timeout` with default `MAX_CONCURRENT_ANALYSES=1`, short transactions, and local-disk-only storage (`-wal`/`-shm` files are unsuitable for network filesystems). These settings reduce contention; they do not guarantee zero `database is locked` errors. Keep explicit busy/locked error handling and test both databases independently.

### 6.6 R06-06 — Resource Lifecycle & Graceful Shutdown
- **Immutable Registry Caching:** Load `DeclarativeRegistry` once at startup and pass an immutable tuple/deep-copied applicability-rules snapshot to orchestrators; do not share the mutable registry instance.
- **Graph Compilation:** Do not share a graph bound to a per-request `SqliteSaver` connection. Preserve per-request checkpoint ownership for `persist_session=True`; cache only immutable/thread-safe components.
- **Shared HTTP Client & Shutdown:** Create an app-scoped, thread-safe `httpx.Client` pool managed by FastAPI lifespan; define ownership and close it exactly once after active workers drain. On shutdown, stop admission, set a service shutdown event and each active job's cancellation event, skip queued jobs, and wait up to `UVICORN_GRACEFUL_SHUTDOWN_SECONDS`. Configure `uvicorn.run(..., timeout_graceful_shutdown=...)` as an additional server-level bound. A Python thread already executing synchronous work cannot be forcefully terminated by `ThreadPoolExecutor.shutdown`; document and test actual shutdown behavior rather than claiming the timeout kills that thread.

## 7. Implementation Sequence & Dependencies

```text
Step 1: config/settings.py (all R06-* limits & defaults)
   ├──► Step 2: R06-05 (SQLite WAL + busy_timeout in audit_graph.py & database.py)
   ├──► Step 3: R06-04 (Extraction bounds in pdf_parser.py, docx_parser.py, server.py)
   ├──► Step 4: R06-01 (ASGI streaming body cap + 15/30 MiB alignment in server.py)
   ├──► Step 5: R06-06 (Lifespan, cached immutable rules, shared httpx.Client, Uvicorn graceful shutdown)
   └──► Step 6: R06-02 + R06-03 (bounded asyncio.Queue + fixed workers + ThreadPoolExecutor + cooperative cancel_event & deadline across Python & .NET X-Request-Timeout-Seconds)
```

---

## 8. Regression & Rollback Strategy

- Every new limit is driven by `Settings` (`ZU_*` env vars) with safe defaults exceeding normal Health Center payloads (`15 MiB` file, `30 MiB` cumulative, `150` PDF pages, `200` items).
- Remediation 04 (`persist_session=False` -> `MemorySaver`) and Remediation 05 (`X-ZU-AI-Service-Token`, `/health` redaction, loopback-only, no module-level `app`) remain untouched.
- **Rollback:** Each step is isolated behind `Settings` defaults and modular helpers; reverting a single commit or tuning env limits restores prior bounds without schema/DB changes.

---

## 9. Test & Acceptance Matrix

| Area | Unit / Integration / Adversarial Tests Required |
|---|---|
| **R06-01** | Streaming ASGI middleware rejects `Content-Length > MAX_REQUEST_BODY_BYTES` and chunked body > cap with `413`; per-file > `15 MiB` -> `413`; cumulative > `30 MiB` -> `413`; `items > 200` / `evidences > 100` -> `422`. |
| **R06-02** | Burst above `MAX_CONCURRENT_ANALYSES + MAX_WAITING_ANALYSES` is rejected with `503`; queue depth never exceeds its bound; cancelled queued jobs are skipped; `/health` and `/ready` remain responsive; worker capacity is not released while a cancelled caller's thread is still running. |
| **R06-03** | Disconnect/deadline sets `cancel_event`; queued work is skipped; active multi-item work stops before the next item/node after the current blocking operation returns; in-flight Ollama cancellation is measured separately and not falsely reported as force-cancelled; deadline response is `504` when deliverable; `DEGRADED_NO_LLM` still works. |
| **R06-04** | Synthetic PDF/DOCX/text beyond each bound marks only the offending batch document `EXTRACTION_FAILED`, excludes its content from analysis, continues valid documents, and preserves original hash/provenance; single-item endpoint returns `422`. |
| **R06-05** | Independently stress `zu_audit.db` and `zu_langgraph_checkpoints.db` with concurrent readers/writers under WAL; verify busy timeout, connection closure, and explicit lock-timeout handling. Do not require zero lock errors without proving workload/transaction assumptions. |
| **R06-06** | `lifespan` caches immutable `applicability_rules`, closes the shared `httpx.Client` exactly once, stops admission, signals active/queued work, and demonstrates bounded shutdown behavior without claiming running threads are killed. |

---

## 10. Resolved Policy Decisions (Phase 2.1 Design Closure)

The two previously open policy questions are closed as follows:

1. **Default analysis concurrency = `1`.** `ZU_MAX_CONCURRENT_ANALYSES` remains configurable, but the default is strictly serialized. Increasing it to `2` or higher requires repeatable load testing on actual target university hardware, including Ollama latency, peak memory, CPU/GPU utilization, and queue saturation. Do not assume parallel inference capacity.
2. **Batch extraction failure is document-scoped.** In `analyze-audit`, mark only the offending evidence document `EXTRACTION_FAILED`, attach a stable reason code and explicit warning, preserve source identity/hash metadata, exclude unavailable content from analysis, and continue with other valid documents. The single-item endpoint returns `422` when evidence cannot be safely extracted. No partial extraction may be represented as complete evidence.

Additional implementation invariants:
- The `50 MiB` HTTP body ceiling is a hard aggregate limit. The `40 MiB` Base64 calculation is exact for `30 MiB` raw input, but the remaining `10 MiB` is not a blanket guarantee for all maximum metadata/list combinations. Acceptance requires serialized boundary fixtures representative of actual Health Center requests.
- The bounded `asyncio.Queue` has an exact maximum depth; enqueue uses `put_nowait` and rejects immediately with `503` when full. Do not replace it with unbounded coroutines waiting to acquire a semaphore.
- Cancellation is cooperative. The active worker retains its concurrency slot until its underlying thread exits. No claim of immediate termination of an in-flight Ollama generation is allowed without an integration test proving it for the deployed Ollama version.
- SQLite WAL and `busy_timeout` reduce contention but do not promise zero lock errors. Journal mode is initialized/verified in a controlled manner; busy timeout is applied to every connection.

## 11. Phase 3 Readiness Decision

**READY FOR PHASE 3 — IMPLEMENTATION, SUBJECT TO EXPLICIT APPROVAL OF THIS CLOSED DESIGN.**

The policy questions are resolved, and the design now states explicit limits on queue admission, cooperative cancellation, evidence-failure isolation, SQLite contention claims, and graceful shutdown. This documentation-only closure does not authorize source-code, configuration, migration, or production-database changes. Phase 3 remains a separate implementation authorization.
