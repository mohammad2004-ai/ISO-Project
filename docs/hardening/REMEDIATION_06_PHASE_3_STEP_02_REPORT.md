# REMEDIATION 06 — PHASE 3 / STEP 02
## Bounded Concurrency & Admission Control Implementation Report

**Project:** ZU-ISO-System  
**Branch:** `remediation-06/phase-2-design`  
**Baseline:** `841dc2820fc4a8038956e4ca9ffa02b67cbd4ad1`  
**Scope:** R06-02 — Bounded Concurrency & Admission Control  
**Status:** Implemented and locally validated

---

## 1. Implemented Changes

### Configuration (`ai-service/config/settings.py`, `ai-service/.env.example`)
- Added validated R06-02 settings:
  - `MAX_CONCURRENT_ANALYSES` (`ZU_MAX_CONCURRENT_ANALYSES`, default `1`, valid `1..16`)
  - `MAX_WAITING_ANALYSES` (`ZU_MAX_WAITING_ANALYSES`, default `4`, valid `0..64`)
  - `ADMISSION_WAIT_TIMEOUT_SECONDS` (`ZU_ADMISSION_WAIT_SECONDS`, default `2.0`, valid `0.0..60.0`)
  - `RETRY_AFTER_SECONDS` (`ZU_RETRY_AFTER_SECONDS`, default `5`, valid `1..120`)
  - `SHUTDOWN_DRAIN_TIMEOUT_SECONDS` (`ZU_SHUTDOWN_DRAIN_SECONDS`, default `15.0`, valid `1.0..120.0`)

### Admission Controller & Executor Lifecycle (`ai-service/src/api/server.py`)
- Implemented `_AnalysisPermit`, `_WaitTicket`, and `_AnalysisAdmissionController`:
  - Uses `collections.deque[_WaitTicket]` with explicit zero-capacity handling (`if self._max_waiting == 0 or len(self._waiters) >= self._max_waiting:` -> immediate HTTP `503` + `Retry-After`).
  - Converted `POST /api/v1/analyze-item` and `POST /api/v1/analyze-audit` to `async def` routes backed by `admission.acquire()` and `admission.run_admitted(...)`.
  - Runs synchronous evidence decoding, extraction, LangGraph execution, Ollama inference, and repository persistence inside a dedicated bounded `ThreadPoolExecutor(max_workers=MAX_CONCURRENT_ANALYSES)`.
  - **Executor-bound permit release:** `permit.release` is scheduled onto the owning event loop exclusively via `cf_future.add_done_callback(...)` -> `loop.call_soon_threadsafe(permit.release)`. Cancelling the HTTP route or wrapper task never releases a permit while the executor thread is still running.
  - Kept `GET /health` and `GET /ready` completely independent of `_AnalysisAdmissionController` and the analysis executor.
  - Preserved Remediation 04 (`persist_session`), Remediation 05 (`X-ZU-AI-Service-Token`, `/health` redaction, loopback-only), and R06-01 (request body/file/collection limits).
- Wired FastAPI `lifespan` to run `await admission.shutdown()` (rejecting new arrivals and queued waiters with HTTP `503`, draining active work asynchronously up to `SHUTDOWN_DRAIN_TIMEOUT_SECONDS` without blocking the ASGI event loop, and calling `executor.shutdown(wait=False, cancel_futures=True)`).
- Configured `timeout_graceful_shutdown` in `uvicorn.run(...)` inside `main()`.

### Known Shutdown / Process-Termination Limitation
- Python cannot forcibly terminate an already-running synchronous OS thread if an active analysis outlives `SHUTDOWN_DRAIN_TIMEOUT_SECONDS`. When the drain timeout expires, the active permit is **not** prematurely released, no new analyses are admitted, and Uvicorn's `timeout_graceful_shutdown` bounds server exit before OS process termination reclaims any remaining worker thread. If the owning event loop closes before the worker thread finishes, `_on_executor_done` catches `loop.is_closed()` / `RuntimeError` cleanly without crashing the worker thread.

---

## 2. Tests Added (`ai-service/tests/test_concurrency_and_admission.py`)

Added 13 deterministic tests (using `threading.Event` / `asyncio.Event` barriers) covering:
1. Zero-capacity queue (`MAX_WAITING_ANALYSES=0`) rejecting immediately with HTTP `503` + `Retry-After`.
2. Serialization (`MAX_CONCURRENT_ANALYSES=1`, `MAX_WAITING_ANALYSES=4`), queue saturation (`503 + Retry-After`), and `/health` + `/ready` isolation.
3. HTTP caller cancellation while executor work remains active (permit retained until worker completes).
4. Wrapper `asyncio.Task` cancellation while executor work remains active (permit retained until worker completes).
5. `executor.submit()` failure releasing the permit immediately, immediate callable completion scheduling `call_soon_threadsafe(permit.release)`, and idempotent double-release guard.
6. Queue wait timeout (`503`) and exception inside active analysis releasing the permit.
7. Shutdown with a worker outliving `SHUTDOWN_DRAIN_TIMEOUT_SECONDS` (queued waiter rejected `503`, active permit retained until worker finishes, and clean event-loop closure handling).
8. Auth (`401`) and R06-01 (`422`) ordering before consuming admission slots.
9. Configuration validation (`ConfigurationError`) for invalid R06-02 settings (5 parametrized cases).

---

## 3. Exact Validation Commands & Observed Results

- **R06-02 concurrency & admission suite:**
  ```powershell
  cd ai-service
  & "C:\Users\moham\Desktop\رر\.venv\Scripts\python.exe" -m pytest tests/test_concurrency_and_admission.py -v
  ```
  Result: **13 passed, 0 failed, 0 skipped, 6 warnings in 9.54 s**.

- **R06-02 + R06-01 + Remediation 04/05 + FastAPI/Packaging Python suites:**
  ```powershell
  cd ai-service
  & "C:\Users\moham\Desktop\رر\.venv\Scripts\python.exe" -m pytest tests/test_concurrency_and_admission.py tests/test_resource_governance.py tests/test_trust_boundary_and_loopback.py tests/test_checkpoint_persistence_boundary.py tests/test_packaging_and_config.py tests/test_fastapi_service.py -q
  ```
  Result: **66 passed, 0 failed, 0 skipped, 6 warnings in 49.91 s**.

- **Full `.NET` backend suite (`ZU.IsoSystem.Api.Tests`):**
  ```powershell
  $env:ZU_AI_PYTHON_EXE = "C:\Users\moham\Desktop\رر\.venv\Scripts\python.exe"
  dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj
  ```
  Result: **Passed! — Failed: 0, Passed: 609, Skipped: 0, Total: 609, Duration: 3 m 20 s**.
