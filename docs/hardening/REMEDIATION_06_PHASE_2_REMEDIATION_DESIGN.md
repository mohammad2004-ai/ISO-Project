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
- **R06-01:** Unified `15 MiB` per-file and `30 MiB` cumulative raw evidence limits, `50 MiB` ASGI streaming HTTP body cap (calculated from `30 MiB` raw -> `40 MiB` Base64 + JSON/metadata overhead), and bounded `items`/`evidences` list lengths.
- **R06-02:** Non-blocking-threadpool `asyncio.Semaphore` admission control + bounded waiting queue + dedicated `ThreadPoolExecutor`, returning HTTP `503` on saturation (compatible with `.NET`'s existing retry/circuit-breaker policy, noting `.NET` does not currently parse `Retry-After`).
- **R06-03:** End-to-end deadline and cooperative `threading.Event` cancellation from `.NET CancellationToken` and ASGI `request.is_disconnected()` through `analyze_audit`, `AuditGraphBuilder`, and `LocalInferenceEngine`.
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
   ├─► GET /health, /ready  (unblocked by analysis semaphore; Remediation 05 auth intact)
   │
   └─► POST /api/v1/analyze-item | /api/v1/analyze-audit (async def)
         │
         ├─► Admission Gate: asyncio.Semaphore(MAX_CONCURRENT_ANALYSES) + bounded wait queue
         │     (HTTP 503 + Retry-After if saturated)
         │
         ├─► Disconnect & Deadline Monitor Task (polls request.is_disconnected() + monotonic deadline)
         │     sets threading.Event (cancel_event)
         │
         └─► Dedicated Bounded ThreadPoolExecutor(max_workers=MAX_CONCURRENT_ANALYSES)
               ├─► Bounded Extraction (PDF/DOCX/Text caps -> explicit 422 on exceed)
               ├─► LeadOrchestratorAgent (cached immutable rules, cancel_event checked per item/node)
               ├─► LocalInferenceEngine (shared pooled httpx.Client, timeout = min(LLM_TIMEOUT, remaining_deadline))
               └─► SqliteSaver / MemorySaver (WAL + busy_timeout=10000 when persist_session=True)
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
| `MAX_CONCURRENT_ANALYSES` / `ZU_MAX_CONCURRENT_ANALYSES` | `2` | `1` .. `16` | Max concurrent analyses executing in bounded `ThreadPoolExecutor`. |
| `MAX_WAITING_ANALYSES` / `ZU_MAX_WAITING_ANALYSES` | `4` | `0` .. `32` | Max queued callers waiting on admission semaphore. |
| `ADMISSION_WAIT_TIMEOUT_SECONDS` / `ZU_ADMISSION_WAIT_SECONDS` | `2.0` | `0.0` .. `30.0` | Max async wait before returning HTTP `503`. |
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
| **Saturation** | Retries HTTP `503` up to `MaxRetries` (`RetryBaseDelayMs * attempt`, does **not** read `Retry-After`); trips circuit breaker on repeated `503` | Returns HTTP `503` + `Retry-After: 5` when semaphore/queue saturated | Worker pool stays bounded at `MAX_CONCURRENT_ANALYSES` |
| **Checkpoints** | `PersistSession = false` by default in `AiAdvisoryService` | `MemorySaver` (`false`) vs `SqliteSaver` (`true`) | SQLite uses `WAL` + `busy_timeout=10000` + `close()` in `finally:` |

---

## 6. Detailed Remediation Specifications

### 6.1 R06-01 — Request Governance
- **Target Files:** `ai-service/config/settings.py`, `ai-service/src/api/server.py`, `backend/ZU.IsoSystem.Api/Common/AiServiceSettings.cs`.
- **Overhead Calculation:** `30 MiB` raw binary -> `40 MiB` Base64 (`41,943,040` bytes). Adding up to `200` `CriterionInputPayload` items (~300 KB), `100` `EvidenceInputPayload` metadata envelopes (~150 KB), and policies/notes (~500 KB) yields ~41–42 MiB. A `50 MiB` (`52,428,800` bytes) `MAX_REQUEST_BODY_BYTES` cap provides ~8 MiB headroom above `40 MiB` Base64 while preventing unbounded JSON buffering.
- **Streaming Enforcement:** Add a pure ASGI middleware wrapping `app` inside `create_app` that (a) rejects `Content-Length > MAX_REQUEST_BODY_BYTES` immediately with HTTP `413`, and (b) wraps `receive()` to count incoming `http.request` body chunks and abort with HTTP `413` before FastAPI/Pydantic buffers the full JSON body in RAM.
- **Error Semantics:** `413` for HTTP body > `50 MiB`, per-file decoded bytes > `15 MiB`, or cumulative decoded bytes > `30 MiB`; `422` for `items` > `200`, `evidences` > `100`, or SHA-256 mismatch.
- **Alternatives Considered:** FastAPI route-level size check (rejected: runs *after* Starlette/Pydantic buffers the entire body into RAM).
- **Regression Risks & Rollback:** Valid Health Center audits with >15 MiB single file are already downgraded to `MetadataOnly` by `.NET` (`AiAnalysisService.cs:2064`); rollback via env vars (`ZU_MAX_*`).

### 6.2 R06-02 — Concurrency Governance
- **Comparison of Approaches:**
  1. *Non-blocking admission (`blocking=False`):* Simple, zero queueing delay, but rejects micro-bursts of 2–3 simultaneous requests immediately.
  2. *Async `asyncio.Semaphore` with bounded waiting + dedicated `ThreadPoolExecutor` (Selected):* Does **not** block AnyIO worker threads while waiting; allows a small bounded waiting queue (`MAX_WAITING_REQUESTS=4`) for `ADMISSION_WAIT_TIMEOUT_SECONDS=2.0` before failing fast with HTTP `503`; executes synchronous LangGraph/PDF work in a dedicated bounded `ThreadPoolExecutor(max_workers=MAX_CONCURRENT_ANALYSES)` so `/health` and `/ready` remain completely unblocked.
  3. *Sync `threading.Semaphore` inside `def` route:* Rejected because waiting threads tie up AnyIO's 40-thread pool, starving `/health` and `/ready`.
- **.NET `Retry-After` Verification:** Verified in `AiAnalysisService.cs:967–990` that `.NET` does **not** parse `Retry-After` (uses `RetryBaseDelayMs * attempt` and retries only `502`/`503`/`504`, not `429`). Therefore, Python returns **HTTP `503`** (plus `Retry-After: 5` header for future/external observability) so `.NET`'s existing retry and circuit breaker work seamlessly.
- **`.NET` `AuditLocks` Note:** `AuditLocks` (`AiAnalysisService.cs:1087`) remains per-audit for DB run-number serialization; bounded eviction or `WeakReference` cleanup can be deferred or added safely without changing semantics.

### 6.3 R06-03 — Deadline & Cancellation
- **Contract:** `.NET` already passes `CancellationToken` to `HttpClient.SendAsync`. `.NET` will additionally send `X-Request-Timeout-Seconds` matching `TimeoutSeconds`.
- **Thread-Cancellation Reality:** Cancelling a Python `asyncio` task does **not** terminate an already-running synchronous thread in `ThreadPoolExecutor`. Therefore, cancellation is **cooperative**:
  - An `ExecutionControl(deadline_monotonic, cancel_event: threading.Event)` object is passed into `orchestrate_item` and `LocalInferenceEngine`.
  - While the `async def` handler awaits the `ThreadPoolExecutor` future, a lightweight async watcher polls `await http_request.is_disconnected()` (e.g. every `0.25s`) and monitors the monotonic deadline; on disconnect or deadline expiration, it calls `cancel_event.set()`.
  - `analyze_audit` checks `cancel_event.is_set()` and remaining deadline before each item; `AuditGraphBuilder` checks `cancel_event` at node entry; `LocalInferenceEngine.generate()` passes `timeout=min(self.timeout, remaining_seconds)` to `httpx.Client` so Ollama requests cannot outlive the deadline.
- **Deterministic States:** On deadline expiration -> HTTP `504` (`TIMEOUT`); on client disconnect -> cooperative stop + HTTP `499` / log `CANCELLED`; `.NET` records `TIMEOUT` or `CANCELLED` in `AiAnalysisRun`. `DEGRADED_NO_LLM` fallback when Ollama is offline is unchanged.

### 6.4 R06-04 — Extraction Bounds
- **Target Files:** `ai-service/src/ingestion/pdf_parser.py`, `ai-service/src/ingestion/docx_parser.py`, `ai-service/src/api/server.py`.
- **Policy:** Prefer **explicit rejection** (`ExtractionLimitExceededError` -> HTTP `422` or explicit `EXTRACTION_FAILED` document status with warning, never silent truncation) so evidence is never silently dropped and SHA-256 provenance remains exact.
- **DOCX Merged-Cell Deduplication:** Guard `docx_parser.py` against `python-docx`'s merged-cell repetition by tracking seen `cell._tc` elements or enforcing `MAX_DOCX_CELLS_PER_DOC`.

### 6.5 R06-05 — SQLite Contention
- **Target Files:** `ai-service/src/agents/audit_graph.py` (`create_sqlite_checkpointer`), `ai-service/src/storage/database.py` (`DatabaseManager.get_connection`).
- **Changes:** Execute `PRAGMA journal_mode = WAL;`, `PRAGMA synchronous = NORMAL;`, and `PRAGMA busy_timeout = 10000;` on every connection opened by `create_sqlite_checkpointer` and `DatabaseManager.get_connection`.
- **WAL Limitations Explicitly Recognized:** WAL allows concurrent readers with one writer, **not** multiple simultaneous writers; SQLite still serializes writes. Therefore, WAL + `busy_timeout=10000` must be paired with `MAX_CONCURRENT_ANALYSES=2` (`R06-02`), short transactions, and local-disk-only storage (WAL `-wal`/`-shm` files are unsafe on network filesystems).

### 6.6 R06-06 — Resource Lifecycle & Graceful Shutdown
- **Immutable Registry Caching:** `DeclarativeRegistry.reload()` mutates instance dicts (`loader.py:50,68`), so `create_app()` will load `DeclarativeRegistry` once at startup and extract an **immutable** `tuple` / deep-copied `applicability_rules` snapshot passed to `LeadOrchestratorAgent` (eliminating per-request YAML disk reads).
- **Graph Compilation:** Because `SqliteSaver` holds a per-request SQLite connection (`persist_session=True`), `AuditGraphBuilder` cannot share a single `SqliteSaver`-bound compiled graph across concurrent persistent requests. For `persist_session=False`, a shared `MemorySaver`-less or per-request `MemorySaver` graph is lightweight once `applicability_rules` are cached.
- **Shared `httpx.Client` & Shutdown:** Create an app-scoped `httpx.Client` pool (or `LocalInferenceEngine` shared client) managed by FastAPI `lifespan`, set a global `shutdown_event: threading.Event` on shutdown, close the `ThreadPoolExecutor` cleanly, and configure `uvicorn.run(..., timeout_graceful_shutdown=cfg.UVICORN_GRACEFUL_SHUTDOWN_SECONDS)`.

---

## 7. Implementation Sequence & Dependencies

```text
Step 1: config/settings.py (all R06-* limits & defaults)
   ├──► Step 2: R06-05 (SQLite WAL + busy_timeout in audit_graph.py & database.py)
   ├──► Step 3: R06-04 (Extraction bounds in pdf_parser.py, docx_parser.py, server.py)
   ├──► Step 4: R06-01 (ASGI streaming body cap + 15/30 MiB alignment in server.py)
   ├──► Step 5: R06-06 (Lifespan, cached immutable rules, shared httpx.Client, Uvicorn graceful shutdown)
   └──► Step 6: R06-02 + R06-03 (Async admission semaphore + ThreadPoolExecutor + cooperative cancel_event & deadline across Python & .NET X-Request-Timeout-Seconds)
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
| **R06-02** | Concurrent burst > `MAX_CONCURRENT_ANALYSES + MAX_WAITING_ANALYSES` returns `503` + `Retry-After` without blocking `/health` or `/ready`; `.NET` handles `503` via retry/circuit breaker. |
| **R06-03** | Client disconnect sets `cancel_event` and stops multi-item `analyze_audit` before remaining items; expired deadline returns `504` and bounds `httpx.Client` timeout; `DEGRADED_NO_LLM` still works when Ollama is offline. |
| **R06-04** | Synthetic PDF > `MAX_PDF_PAGES`, DOCX > `MAX_DOCX_PARAGRAPHS`/`MAX_DOCX_CELLS_PER_DOC`, and text > `MAX_TEXT_LINES_PER_DOC` fail explicitly without silent truncation; SHA-256 provenance preserved. |
| **R06-05** | Concurrent `persist_session=True` requests under `WAL` + `busy_timeout=10000` succeed without `database is locked` errors and release connections cleanly. |
| **R06-06** | `lifespan` caches immutable `applicability_rules`, closes shared `httpx.Client` on exit, and drains active work within `timeout_graceful_shutdown`. |

---

## 10. Explicit Unresolved Questions

1. Should `MAX_CONCURRENT_ANALYSES` default to `2` (conservative for 8–16 GB RAM single-node Ollama) or `1` (strictly serialized GPU/CPU inference on constrained university hardware)?
2. On `R06-04` extraction limit exceeded inside a multi-evidence `analyze-audit` batch, should Python fail the whole request with `422`, or mark only the offending `DossierDocument` as `EXTRACTION_FAILED` with an explicit warning while continuing other valid documents? (Design recommends explicit `422` on single-item or per-document `EXTRACTION_FAILED` + warning on batch so one oversized attachment doesn't block all other valid evidence—to be confirmed before Phase 3.)

---

## 11. Phase 3 Readiness Decision

**READY FOR PHASE 3 — Implementation.**

All architectural boundaries, cross-service interactions, concurrency trade-offs, and rollback paths are fully specified with exact file targets and test acceptance criteria.
