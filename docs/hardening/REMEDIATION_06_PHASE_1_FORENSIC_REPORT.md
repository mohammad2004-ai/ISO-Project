# REMEDIATION 06 — PHASE 1: AI Service Resource Governance & Operational Isolation
## Read-Only Forensic Investigation Report

**Project:** ZU-ISO-System  
**Repository:** `mohammad2004-ai/ISO-Project` (`main`)  
**Baseline Commit:** `309f803cfaa5e21a7c726c66d84183a8ce039be5`  
**Execution Mode:** STRICT READ-ONLY (no repository files modified)

---

## 6.1 Executive Summary

The ZU-ISO-System AI integration has strong **security, provenance, and persistence boundaries** (Remediation 01–05): loopback-only enforcement, constant-time service-token authentication (`X-ZU-AI-Service-Token`), SHA-256 evidence verification, `MemorySaver` isolation for `persist_session=False`, and `.NET` circuit-breaker/advisory-only isolation.

However, **resource governance and operational isolation are largely unguarded** at the Python AI service boundary:
- **Request & Parsing Bounds:** `.NET` enforces a 15 MiB per-file and 30 MiB cumulative evidence budget, whereas Python enforces 25 MiB per file with **no cumulative request body limit**, **no max item/evidence list count**, and **no PDF/DOCX page, block, table, or text extraction caps**.
- **Concurrency & Backpressure:** FastAPI synchronous `def` endpoints run on AnyIO's default 40-thread pool with **no concurrency semaphore, queue bound, or Uvicorn `limit_concurrency`**.
- **Timeout & Cancellation:** `.NET` enforces a per-attempt HTTP timeout (`90s` default) and propagates `CancellationToken` to `HttpClient`, but Python has **no server-side request deadline** and **no disconnect/cancellation check**; timed-out `.NET` calls leave orphaned synchronous LangGraph/Ollama computations running to completion.
- **SQLite & Lifecycle:** `create_sqlite_checkpointer` opens SQLite without WAL mode or an elevated `busy_timeout`, and `_build_orchestrator` reloads `DeclarativeRegistry` and recompiles `AuditGraphBuilder` on every HTTP request.

**Phase 2 Readiness:** **READY FOR PHASE 2 — Remediation Design.**

---

## 6.2 Architecture & Execution Flow

1. **Caller -> .NET (`AiAdvisoryController.TriggerAiAnalysis`, `backend/ZU.IsoSystem.Api/Controllers/AiAdvisoryController.cs:79–132`):**  
   Authorized `ROLE_QUALITY_MANAGER` posts `ai-analyze` with ASP.NET Core `CancellationToken`.
2. **.NET Orchestration (`AiAdvisoryService.RunAdvisoryAnalysisAsync`, `AiAnalysisService.cs:1220–1450`):**  
   Gathers applicable requirements, `Passed` evidence versions, active policies, and optional QM notes; streams files up to `MaxEvidencePayloadBytes` (15 MiB/file) and `remainingBudgetBytes` (30 MiB cumulative); persists `AiAnalysisRun` (`RUNNING`); calls `_aiClient.AnalyzeAuditAsync(payload, cancellationToken)` outside `AuditLocks`.
3. **.NET HTTP Client (`AiAnalysisClient.SendWithBoundedRetriesAsync`, `AiAnalysisService.cs:813–1015`):**  
   `HttpClient.Timeout` is `InfiniteTimeSpan` (`Program.cs:95`); per-attempt `CancellationTokenSource` enforces `TimeoutSeconds` (`90s` default) linked to `callerCancellationToken`; sends `X-Correlation-ID` and `X-ZU-AI-Service-Token`; retries (`MaxRetries=1` default) on `HttpRequestException` or HTTP `502`/`503`/`504`.
4. **Python FastAPI (`server.py:955–1070`):**  
   `Depends(_require_internal_service_auth)` verifies `X-ZU-AI-Service-Token` in constant time (`server.py:768–790`). `_orchestrator_scope` builds a fresh `LeadOrchestratorAgent` (and `SqliteSaver` if `persist_session=True`, `MemorySaver` if `False`). `_build_manifest_and_locators` base64-decodes, verifies SHA-256, writes temp files, and extracts PDF/DOCX/text. `analyze_audit` loops sequentially over `request.items`, calling `orchestrate_item` -> `self.graph.invoke(...)` -> `LocalInferenceEngine.generate(...)` (`httpx.Client(timeout=45.0)`). `_orchestrator_scope` closes any SQLite checkpointer connection in `finally:`.

---

## 6.3 Findings Register

| ID | Severity | Classification | Target & Line Range | Summary |
|---|---|---|---|---|
| **R06-01** | **High** | Confirmed Missing Safeguard / Cross-Service Mismatch | `ai-service/src/api/server.py:62, 140–176, 287–291, 502–531`; `AiServiceSettings.cs:13`; `AiAnalysisService.cs:2008–2009` | **Unbounded Cumulative Request Size & Collection Counts:** Python caps individual `content_base64` decoded bytes at 25 MiB (`_MAX_EVIDENCE_PAYLOAD_BYTES`) while `.NET` caps at 15 MiB/file and 30 MiB cumulative. Python has no cumulative payload/body cap and no `max_length` on `items` or `evidences`. Multiple large payloads can exhaust RAM (base64 + decoded bytes + temp file + `SourceLocator` copies). |
| **R06-02** | **High** | Confirmed Missing Safeguard | `ai-service/src/api/server.py:955, 1030, 1192–1197`; `AiAnalysisService.cs:1087, 1363` | **No Concurrency Limits or Backpressure:** FastAPI sync `def` routes use AnyIO's 40-thread pool with no semaphore, queue limit, or Uvicorn `limit_concurrency`. Concurrent requests can saturate CPU, RAM, and Ollama simultaneously. `.NET` `AuditLocks` (`ConcurrentDictionary<Guid, SemaphoreSlim>`) only serializes DB writes per `auditId` (never evicted), not AI service calls. |
| **R06-03** | **High** | Confirmed Design Weakness / Missing Safeguard | `ai-service/src/api/server.py:955–1070`; `orchestrator.py:144`; `local_engine.py:225`; `AiAnalysisService.cs:814, 977–982, 1416–1430` | **No Server-Side Timeout or Cancellation Propagation:** `.NET` aborts its HTTP call after `TimeoutSeconds` (90s) or client cancel and marks the run `TIMEOUT`/`CANCELLED`, but Python has no request deadline, never checks `request.is_disconnected()`, and runs `for item in request.items:` synchronously to completion—leaving orphaned CPU/Ollama/SQLite work. |
| **R06-04** | **Medium** | Confirmed Missing Safeguard | `ai-service/src/ingestion/pdf_parser.py:57–85`; `docx_parser.py:47–80`; `server.py:440–457` | **Unbounded Document Extraction:** `parse_pdf_file` extracts every page and block; `parse_docx_file` extracts every paragraph and `tbl.rows`×`row.cells` (including duplicate merged cells); text extraction splits every line with no page, block, or character cap. |
| **R06-05** | **Medium** | Confirmed Design Weakness | `ai-service/src/agents/audit_graph.py:699–704`; `database.py:18–25` | **SQLite Checkpointer Lock Contention Risk:** `create_sqlite_checkpointer` opens `sqlite3.connect(path, check_same_thread=False)` without `PRAGMA journal_mode = WAL` or elevated `busy_timeout` (relies on 5.0s default). Concurrent `persist_session=True` requests risk `database is locked`. |
| **R06-06** | **Low** | Confirmed Design Weakness | `ai-service/src/api/server.py:788–810, 1192–1197`; `local_engine.py:153, 225` | **Per-Request Graph/Registry Recompilation & Default Shutdown:** `_build_orchestrator` reloads `DeclarativeRegistry` and compiles `AuditGraphBuilder` on every request; `LocalInferenceEngine` creates a new `httpx.Client` per call; `uvicorn.run` has no `timeout_graceful_shutdown` or lifespan draining hook. |
| **R06-07** | **Informational** | Verified Healthy Control | `server.py:768–880`; `AiAnalysisService.cs:618–900` | **Security, Persistence & Circuit Breaker Controls Intact:** Remediation 04 (`MemorySaver` when `persist_session=False`, `close_checkpointer` in `finally:`) and Remediation 05 (`X-ZU-AI-Service-Token`, `/health` redaction, strict loopback, no module-level `app`) are verified intact. |

---

## 6.4 Resource Governance Matrix

| Resource | Existing Control | Enforcement Point | Identified Gap | Evidence |
|---|---|---|---|---|
| **Request size** | None in Python; 30 MiB raw evidence budget in `.NET` | `.NET` `BuildEvidencePayloadsAsync` | No Python cumulative HTTP body or JSON size cap; no `max_length` on `items`/`evidences` | `server.py:62, 140–176`; `AiAnalysisService.cs:2009` |
| **File size** | 15 MiB/file (`.NET`), 25 MiB/file (Python) | `.NET` stream loop; Python `_decode_and_extract_evidence_bytes` | Mismatched limits (15 vs 25 MiB); base64 + raw bytes + temp file held simultaneously | `AiServiceSettings.cs:13`; `server.py:62, 287–291, 341–343` |
| **Concurrency** | AnyIO 40-thread pool; `.NET` `AuditLocks` (DB writes only) | FastAPI sync dispatch; `.NET` `AiAdvisoryService` | No global/per-endpoint concurrency cap or backpressure; `AuditLocks` never evicted | `server.py:955, 1030, 1192`; `AiAnalysisService.cs:1087, 1363` |
| **CPU** | None | None | Unbounded concurrent PDF/DOCX parsing + RapidFuzz + graph compilation per request | `pdf_parser.py:57–85`; `docx_parser.py:47–80`; `orchestrator.py:88–101` |
| **Memory** | Per-file stream cap in `.NET` | `.NET` `BuildEvidencePayloadsAsync` | Unbounded `SourceLocator` lists, base64 strings, and extracted text in Python RAM | `server.py:280, 508–598`; `orchestrator.py:133` |
| **Inference** | `LOCAL_LLM_TIMEOUT=45s` per HTTP call; `MAX_CRITIC_RETRIES=2` | `LocalInferenceEngine.generate` | No per-request or Ollama-level concurrency cap; sequential item loop can run arbitrarily long | `local_engine.py:225`; `settings.py:137–142`; `server.py:1039` |
| **Timeouts** | `.NET` `TimeoutSeconds=90s`, `HealthTimeoutSeconds=5s`, `ConnectTimeoutSeconds=5s` | `.NET` `AiAnalysisClient` + `SocketsHttpHandler` | No Python request-level deadline or `timeout_graceful_shutdown` | `AiServiceSettings.cs:6–8`; `AiAnalysisService.cs:814, 977`; `Program.cs:95–104` |
| **Cancellation** | `.NET` `CancellationToken` cancels `HttpClient.SendAsync` | `.NET` `AiAdvisoryController` -> `AiAnalysisClient` | Python never checks `is_disconnected()` and cannot cancel in-flight `graph.invoke` / `httpx` | `AiAdvisoryController.cs:83`; `AiAnalysisService.cs:977, 1416`; `server.py:955–1070` |
| **Checkpoints** | `MemorySaver` if `persist_session=False`; `SqliteSaver` + `close()` if `True` | `server.py:_orchestrator_scope`; `audit_graph.py` | `SqliteSaver` lacks WAL/`busy_timeout`; checkpoint DB retention policy unresolved (out of scope) | `server.py:799–825`; `audit_graph.py:699–714` |

---

## 6.5 Cross-Service Contract Analysis

- **Timeout & Retry:** `.NET` `HttpClient.Timeout` is `InfiniteTimeSpan`, delegating timeouts to per-attempt `attemptCts` (`90s` for `/api/v1/analyze-audit`, `5s` for `/health` and `/ready`). Retries (`MaxRetries=1`) occur only on `HttpRequestException` or `502`/`503`/`504`—not on `OperationCanceledException`/timeout.
- **Cancellation Gap:** When `.NET` cancels `attemptCts` (timeout or client disconnect), `.NET` logs `TIMEOUT` or `CANCELLED` in `AiAnalysisRun`, but Python continues running the synchronous `def` endpoint to completion.
- **Payload Mismatch:** `.NET` caps per-file at `15 MiB` (`AiServiceSettings.MaxEvidencePayloadBytes`) and cumulative raw evidence at `30 MiB`; Python caps per-file at `25 MiB` (`_MAX_EVIDENCE_PAYLOAD_BYTES`) and has no cumulative cap.

---

## 6.6 Test Coverage Assessment

- **Verified Existing Coverage:**
  - `test_trust_boundary_and_loopback.py`, `test_packaging_and_config.py`: Auth (`401`/`503`), `/health` redaction, loopback (`0.0.0.0` rejected), startup CLI validation.
  - `test_checkpoint_persistence_boundary.py`: `persist_session=False` vs `True` and SQLite connection closure.
  - `Dev06AiMasIntegrationTests.cs`: `.NET` `503` retry, timeout, malformed JSON, `advisory_only=false` rejection, circuit breaker open/close, and `OperationCanceledException` persistence.
- **Missing Coverage (Gaps):**
  1. Oversized cumulative Python request body / list count (`>max_items`, `>max_evidences`, `>max_total_bytes`) returning `413`/`422`.
  2. Unbounded PDF/DOCX extraction limits (page/block/paragraph/cell caps).
  3. Concurrent `/api/v1/analyze-audit` saturation / semaphore backpressure (`429`/`503` Retry-After or bounded queue).
  4. Python request deadline / disconnect cancellation behavior.
  5. Concurrent `persist_session=True` SQLite checkpoint write contention under WAL/`busy_timeout`.

---

## 6.7 Risk Prioritization

1. **P1 (High):** **R06-01** (Unbounded cumulative request/collection size) & **R06-02** (No concurrency/backpressure limit) & **R06-03** (Orphaned execution after `.NET` timeout/disconnect). Together, these allow a small burst of legitimate or oversized requests to exhaust Python memory/CPU and stall Ollama.
2. **P2 (Medium):** **R06-04** (Unbounded PDF/DOCX extraction) & **R06-05** (SQLite checkpointer WAL/`busy_timeout` contention).
3. **P3 (Low):** **R06-06** (Per-request registry/graph compilation, `httpx.Client` reuse, graceful shutdown timeout).

---

## 6.8 Remediation Recommendations (For Phase 2 Design)

1. **Bounded Request & Extraction Governance (`server.py`, `config/settings.py`, `pdf_parser.py`, `docx_parser.py`):**
   - Add configurable limits in `Settings`: `MAX_REQUEST_BODY_BYTES` (e.g., 45 MiB to align with `.NET` 30 MiB raw + base64 overhead), `MAX_ITEMS_PER_REQUEST`, `MAX_EVIDENCES_PER_REQUEST`, `MAX_PDF_PAGES`, `MAX_LOCATORS_PER_DOCUMENT`.
   - Enforce HTTP body size before full JSON parsing (via ASGI middleware/content-length + streaming cap) and collection `max_length` / extraction caps with explicit `413`/`422` or deterministic truncation warnings.
   - *Regressions to guard:* Valid Health Center audit payloads must stay well under caps; SHA-256 provenance must remain exact.
2. **Concurrency Gate & Backpressure (`server.py`, `config/settings.py`):**
   - Add a bounded `threading.Semaphore` / `asyncio.Semaphore` (e.g. `ZU_MAX_CONCURRENT_ANALYSES`, default 2–4 for single-node local Ollama) with short acquire timeout; fail fast with HTTP `503` + `Retry-After` (which `.NET` circuit breaker / retry already handles cleanly!).
   - *Regressions to guard:* `/health` and `/ready` must remain unblocked by analysis semaphore.
3. **Server-Side Execution Deadline & Cancellation (`server.py`, `orchestrator.py`, `local_engine.py`, `AiAnalysisService.cs`):**
   - Pass an explicit deadline / `X-Request-Timeout-Seconds` (or enforce `ZU_ANALYSIS_TIMEOUT_SECONDS` in Python) and check deadline + client disconnect (`request.is_disconnected()`) between `analyze_audit` items and before `LocalInferenceEngine.generate()`.
   - *Regressions to guard:* Do not break `DEGRADED_NO_LLM` fallback when Ollama is offline.
4. **SQLite Checkpointer WAL & `busy_timeout` + Cached Graph/Registry (`audit_graph.py`, `server.py`):**
   - Enable `PRAGMA journal_mode = WAL;` and `PRAGMA busy_timeout = 10000;` in `create_sqlite_checkpointer` and `DatabaseManager.get_connection`.
   - Cache immutable `DeclarativeRegistry` applicability rules at app startup (`create_app`) and configure `timeout_graceful_shutdown` in `uvicorn.run`.

---

## 6.9 Phase 2 Readiness Decision

**READY FOR PHASE 2 — Remediation Design.**

All critical boundaries, cross-service contracts, timeout/cancellation paths, and resource limits have been directly inspected and verified in source code with zero ambiguities remaining.
