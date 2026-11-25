# ZU-AuditIntel — Local Air-Gapped Multi-Agent Advisory Service

Advisory compliance analysis subsystem for ZU-ISO-System using LangGraph, SQLite checkpoints, and local Ollama inference.

> All AI outputs are strictly advisory (`advisory_only=true`, `review_state=PROPOSED_BY_SYSTEM`). Final audit, compliance, evidence-acceptance, and closure authority rests with the Quality Manager.

## Packaging & Local Installation (Offline)

Inside the existing virtual environment (`.venv`):

```powershell
# If setuptools + wheel are present:
.venv\Scripts\pip.exe install --no-index --no-build-isolation --no-deps -e .

# In air-gapped environments where `wheel` is not installed (uses setup.py + pyproject.toml):
.venv\Scripts\python.exe setup.py develop --no-deps
```

## Configuration Reference & Timeout Semantics

The Python service reads configuration in [`config/settings.py`](./config/settings.py) from process environment variables. There is **one explicitly configured primary model** (`ZU_LOCAL_MODEL`) and **no automatic fallback model**.

| Environment Variable | Purpose | Code Default | V2-07 / V2-07.1 Acceptance Profile | Production / Safety Rule |
| :--- | :--- | :--- | :--- | :--- |
| `ZU_API_HOST` | Python FastAPI bind address | `127.0.0.1` | `127.0.0.1` | Must be loopback (`127.0.0.1`, `localhost`, `::1`) |
| `ZU_API_PORT` | Python FastAPI listen port | `8001` | `8001` | Valid port `1`–`65535` |
| `ZU_AI_SERVICE_TOKEN` | Mandatory internal service-to-service header token (`X-ZU-AI-Service-Token`) | `""` (unset) | Provisioned via secure env/secret store | Startup fails closed (exit `2`) if empty |
| `ZU_OLLAMA_HOST` | Local Ollama HTTP endpoint | `http://localhost:11434` | `http://127.0.0.1:11434` | Must be local loopback `http(s)` URL |
| `ZU_LOCAL_MODEL` | Single primary local Ollama model tag | `qwen2.5:3b` | `qwen3:4b-instruct` | Machine-specific installed local model |
| `ZU_LLM_TIMEOUT` | Per-call Ollama HTTP inference timeout (seconds) | `45` | `90` | Bounded per-call HTTP timeout |
| `ZU_ANALYSIS_TIMEOUT_SECONDS` | Overall AI analysis request timeout (seconds) | `90.0` | `180` | Bounded request-level timeout |
| `ZU_ENABLE_CLOUD_API` | Cloud LLM/API kill-switch | `false` | `false` | Must remain `false` (fails closed if `true`) |
| `ZU_MULTI_AGENT_ENABLED` | Enable LangGraph multi-agent workflow | `true` | `true` | Advisory-only (`advisory_only=true`) |
| `ZU_MAX_CONCURRENT_ANALYSES` | Max simultaneous active analysis runs | `1` | `1` (default) | Prevents memory/CPU exhaustion |
| `ZU_MAX_CRITIC_RETRIES` | Max Verification Critic revision iterations | `2` | `2` (default) | Bounded retry ceiling |
| `ZU_DB_PATH` | Local AI-service SQLite / checkpoint database path (does not replace core JSON storage) | `<ai-service-root>/data/zu_audit.db` (`_DEFAULT_ROOT / "data" / "zu_audit.db"`, resolved to an absolute path from `config/settings.py`) | Same absolute default (unless overridden) | Local file path; SQLite WAL mode enabled |

### Timeout Semantics (`ZU_LLM_TIMEOUT` vs. `ZU_ANALYSIS_TIMEOUT_SECONDS`)

- **`ZU_LLM_TIMEOUT` (default `45`s, acceptance `90`s):** Applies to **each individual Ollama HTTP inference call** inside `LocalInferenceEngine`.
- **`ZU_ANALYSIS_TIMEOUT_SECONDS` (default `90.0`s, acceptance `180`s):** Applies to the **overall end-to-end analysis request** across document extraction, retrieval, multi-agent reasoning, and Verification Critic checks.
- **Why the acceptance profile uses larger timeouts:** On CPU-backed local hardware (e.g., `NVIDIA GeForce MX330` `cc=610` skipped by Ollama `0.40.5` `cuda_v13`, causing inference on CPU + system RAM), a quantized `4B` model (`qwen3:4b-instruct`, `Q4_K_M`, `~2381.6 MB`) requires more time per call and across multi-agent turns than smaller or GPU-accelerated setups. Local acceptance timings (`~5s`–`17s` per smoke call; `1.2m`–`1.6m` per live E2E scenario) are engineering baselines only, not production SLAs.

### Verified Local Acceptance Artifact vs. Unaccepted Candidate

- **Verified Primary Model (`V2-07` / `V2-07.1`):** `qwen3:4b-instruct` (`Q4_K_M`, digest `0edcdef34593eac1aa2be9c7d06c432dcf81945adca5eca2f27662c18f168ba0`, `~2381.6 MB`, Ollama `0.40.5`).
- **Unaccepted Smaller Candidate:** `qwen2.5:0.5b` (`Q4_K_M`, digest `a8b0c51577010a279d933d14c2a8ab4b268079d44c5c8830c0a93900f1827c67`, `~379.4 MB`) passed PDF (`09-1`) and unsupported/disabled (`09-3`) scenarios but failed the DOCX real-inference acceptance condition (`09-2`: `usedLlmInference=false`). It is **not** an accepted fallback model.
- **Production Default:** `backend/ZU.IsoSystem.Api/appsettings.Production.json` disables AI by default (`AiServiceSettings.Enabled = false`).

---

## Verified Windows PowerShell Quickstart (`V2-07` / `V2-07.1` Profile)

> Official Launch Path: Always validate and launch via `.venv\Scripts\python.exe -m src.api`. Direct `uvicorn src.api.server:app` invocation is unsupported so external bind overrides cannot bypass loopback and token validation. (On Windows hosts with non-ASCII workspace paths, prefer `python -m src.api` over `zu-auditintel-api.exe`.)

### Stage 1 — Prerequisites

- **Shell:** Windows PowerShell
- **Python:** `Python 3.11.9` (verified) using the existing repository virtual environment at `ai-service\.venv\Scripts\python.exe`
- **Ollama:** Local Ollama installation (`0.40.5` verified) with `qwen3:4b-instruct` installed locally
- **Memory:** Sufficient free system RAM for `.NET` + Vite + Python + `qwen3:4b-instruct` (`~2.4 GB` model footprint; verified on `16 GB` RAM host)
- **Internal Secret:** `ZU_AI_SERVICE_TOKEN` provisioned in your session through an approved secret mechanism (never hardcode or commit a real token)

### Stage 2 — Start or Verify Ollama

Check Ollama CLI availability and local model inventory first:

```powershell
ollama --version
ollama list
ollama show qwen3:4b-instruct
```

Ollama must listen on loopback (`http://127.0.0.1:11434`). On Windows, if the Ollama desktop app or background service is already listening, **do not** start a second daemon. Check whether port `11434` is already listening, and start `ollama serve` only if it is not:

```powershell
$ollamaListening = Get-NetTCPConnection -LocalPort 11434 -State Listen -ErrorAction SilentlyContinue
if (-not $ollamaListening) {
    Start-Process -FilePath "ollama" -ArgumentList "serve" -WindowStyle Hidden
    Start-Sleep -Seconds 3
}
```

### Stage 3 — Configure the Current PowerShell Session (Window A — AI Service)

PowerShell `$env:` variables are **process-scoped** and do **not** transfer between independent terminal windows. Run this setup inside **Window A** (the same PowerShell window where you will run `--check-config` and start `python -m src.api`):

```powershell
if ([string]::IsNullOrWhiteSpace($env:ZU_AI_SERVICE_TOKEN)) {
    throw "ZU_AI_SERVICE_TOKEN is missing. Provision it through the approved secret mechanism."
}

$env:ZU_API_HOST = "127.0.0.1"
$env:ZU_API_PORT = "8001"
$env:ZU_OLLAMA_HOST = "http://127.0.0.1:11434"
$env:ZU_LOCAL_MODEL = "qwen3:4b-instruct"
$env:ZU_LLM_TIMEOUT = "90"
$env:ZU_ANALYSIS_TIMEOUT_SECONDS = "180"
$env:ZU_ENABLE_CLOUD_API = "false"
$env:ZU_MULTI_AGENT_ENABLED = "true"
```

### Stage 4 — Verify Model Inventory via Ollama API

In **Window A**, confirm `$env:ZU_OLLAMA_HOST/api/tags` returns the exact configured primary model (`$env:ZU_LOCAL_MODEL`) and optionally inspect its digest against the verified `V2-07` digest (`0edcdef34593eac1aa2be9c7d06c432dcf81945adca5eca2f27662c18f168ba0`):

```powershell
$tags = Invoke-RestMethod -Uri "$env:ZU_OLLAMA_HOST/api/tags" -TimeoutSec 5
$match = $tags.models | Where-Object { $_.name -eq $env:ZU_LOCAL_MODEL } | Select-Object -First 1
if (-not $match) {
    throw "Configured model '$env:ZU_LOCAL_MODEL' is not installed in Ollama."
}
Write-Host "Found model: $($match.name) | digest=$($match.digest)"
```

### Stage 5 — Verify Python Startup Configuration (Window A)

From `ai-service/` in **Window A** (which already has the Stage 3 environment variables), validate startup configuration and invariants:

```powershell
cd ai-service
.venv\Scripts\python.exe -m src.api --check-config
```

- **What `--check-config` verifies:** Required `ZU_AI_SERVICE_TOKEN`, loopback `ZU_API_HOST`, valid `ZU_API_PORT`, loopback `ZU_OLLAMA_HOST`, `ZU_ENABLE_CLOUD_API=false`, non-empty `ZU_LOCAL_MODEL`, bounded resource limits, and `DEFINITIONS_DIR` / optional `REFERENCE_DIR` checks.
- **What `--check-config` does NOT do:** It does **not** start the HTTP listener, does **not** perform a live SQLite database connection check, and does **not** execute real model inference. Live database connectivity is verified by the authenticated `/ready` endpoint.

### Stage 6 — Start the Python Service (Window A)

In the **same Window A** (so the Stage 3 `$env:` values remain active for this process):

```powershell
.venv\Scripts\python.exe -m src.api
```

### Stage 7 — Verify Service & Inference Readiness (Window B)

Open a **second PowerShell window (Window B)** for verification requests. Because a new PowerShell window does not inherit `$env:` values from Window A, provision `ZU_AI_SERVICE_TOKEN` in Window B via your approved secret mechanism before running authenticated checks:

```powershell
if ([string]::IsNullOrWhiteSpace($env:ZU_AI_SERVICE_TOKEN)) {
    throw "ZU_AI_SERVICE_TOKEN is missing in this window. Provision it through the approved secret mechanism."
}

# 1. Unauthenticated liveness probe (discloses no model tags, host, or tokens)
Invoke-RestMethod -Uri "http://127.0.0.1:8001/health" -TimeoutSec 5

# 2. Authenticated service & SQLite DB readiness
$aiHeaders = @{ "X-ZU-AI-Service-Token" = $env:ZU_AI_SERVICE_TOKEN }
Invoke-RestMethod -Uri "http://127.0.0.1:8001/ready" -Headers $aiHeaders -TimeoutSec 5

# 3. Strict local model inference readiness (returns 503 if Ollama/model is unavailable)
Invoke-RestMethod -Uri "http://127.0.0.1:8001/ready?require_inference=true" -Headers $aiHeaders -TimeoutSec 5
```

| Check | What It Verifies |
| :--- | :--- |
| `--check-config` | Startup configuration and required configuration invariants |
| `/health` | Service process liveness |
| `/ready` | Authenticated service and SQLite database readiness, plus inference status |
| `/ready?require_inference=true` | Strict readiness requiring the configured local model to be available |
| Real AI E2E (`09-ai-multi-agent-e2e.spec.ts`) | Actual inference and application integration behavior |

- When Ollama or `ZU_LOCAL_MODEL` is unavailable, `/ready?require_inference=true` returns HTTP `503`, `/ready` remains available in `degraded_no_inference` mode, analyses honestly return `DEGRADED_NO_LLM` (`used_llm_inference=false`), and core ZU-ISO-System workflows continue operating independently.

### Stage 8 — Run the AI Acceptance Tests

1. **Python offline + unit/contract test suite** (from `ai-service/` in a clean shell without overriding `ZU_LOCAL_MODEL` defaults):
   ```powershell
   .venv\Scripts\python.exe -m pytest -q
   ```
   *(Historical V2-07.1 baseline: `220 passed, 2 deselected` where the `2` deselected tests require optional external `ZU_REFERENCE_DIR` assets. Unit/mock tests do not substitute for live inference.)*

2. **Live AI Playwright E2E acceptance suite (Multi-Window Explicit E2E Topology):**
   Repository launch defaults (`.NET` `localhost:5130`, Vite `5173` / proxy `localhost:5130`) differ from Playwright's isolated E2E defaults (`E2E_API_URL=http://127.0.0.1:5299` in `e2e/helpers/fixtures.ts`, `E2E_BASE_URL=http://127.0.0.1:5174` in `fixtures.ts` & `e2e/playwright.config.ts`). To run `09-ai-multi-agent-e2e.spec.ts` reproducibly without altering source defaults, use this explicit 5-window topology:

   | Component | Default URL / Port | Documented E2E Acceptance URL | Configuration Source | How Port Is Selected | Verification Method |
   | :--- | :--- | :--- | :--- | :--- | :--- |
   | **Ollama** | `http://localhost:11434` | `http://127.0.0.1:11434` | `ZU_OLLAMA_HOST` (`settings.py:223`) | Ollama daemon default `11434` | `Invoke-RestMethod http://127.0.0.1:11434/api/tags` |
   | **Python AI service** | `http://127.0.0.1:8001` | `http://127.0.0.1:8001` | `ZU_API_HOST`, `ZU_API_PORT` (`settings.py:118,121`) | Default `127.0.0.1:8001` | `/health`, `/ready`, `/ready?require_inference=true` |
   | **.NET API** | `http://localhost:5130` | `http://127.0.0.1:5299` | `launchSettings.json:8` (overridden by `ASPNETCORE_URLS` + `--no-launch-profile`) | Explicit override to match `E2E_API_URL` | `Invoke-RestMethod http://127.0.0.1:5299/api/v1/health` |
   | **Vite dev server** | `http://localhost:5173` | `http://127.0.0.1:5174` | `frontend/vite.config.ts:8` (overridden by `--host`/`--port`/`--strictPort`) | CLI flags `--host 127.0.0.1 --port 5174 --strictPort` | `Invoke-WebRequest http://127.0.0.1:5174` |
   | **Vite `/api` proxy** | `http://localhost:5130` | `http://127.0.0.1:5299` | `VITE_API_PROXY_TARGET` (`vite.config.ts:11`) | Env var set before Vite starts | Browser `/api/...` calls proxy to `.NET` `5299` |
   | **Playwright browser URL** | `http://127.0.0.1:5174` | `http://127.0.0.1:5174` | `E2E_BASE_URL` (`fixtures.ts:4`, `playwright.config.ts:44`) | Default or `$env:E2E_BASE_URL` | Playwright page navigation to Vite |
   | **Playwright API helper** | `http://127.0.0.1:5299` | `http://127.0.0.1:5299` | `E2E_API_URL` (`fixtures.ts:3`) | Default or `$env:E2E_API_URL` (independent of Vite proxy) | `apiRequestAsUser(...)` direct HTTP calls |

   - **Window A — Ollama (`127.0.0.1:11434`):** Follow Stage 2 (`qwen3:4b-instruct` installed; do not start a duplicate daemon if `11434` is already listening).
   - **Window B — Python AI Service (`127.0.0.1:8001`):** Follow Stages 3–6 (`--check-config`, then `.venv\Scripts\python.exe -m src.api` with `ZU_LOCAL_MODEL=qwen3:4b-instruct`, `ZU_LLM_TIMEOUT=90`, `ZU_ANALYSIS_TIMEOUT_SECONDS=180`, and `ZU_AI_SERVICE_TOKEN` provisioned securely).
   - **Window C — .NET API (`127.0.0.1:5299`):** From repository root in a new PowerShell window, set isolated storage, matching `AiServiceSettings__ServiceToken`, and `ASPNETCORE_URLS`:
     ```powershell
     if ([string]::IsNullOrWhiteSpace($env:AiServiceSettings__ServiceToken)) {
         throw "AiServiceSettings__ServiceToken is missing. Provision the token matching Window B ZU_AI_SERVICE_TOKEN."
     }
     $env:ASPNETCORE_ENVIRONMENT = "Development"
     $env:ASPNETCORE_URLS = "http://127.0.0.1:5299"
     $env:ZU_JSON_STORAGE_ROOT = "<absolute-isolated-e2e-storage-path>"
     $env:JsonStorage__StorageRootPath = $env:ZU_JSON_STORAGE_ROOT
     $env:AiServiceSettings__Enabled = "true"
     $env:AiServiceSettings__BaseUrl = "http://127.0.0.1:8001"
     $env:AiServiceSettings__TimeoutSeconds = "180"
     dotnet run --project backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj --no-launch-profile
     ```
     *(Never point `ZU_JSON_STORAGE_ROOT` or `JsonStorage__StorageRootPath` to the production JSON storage root.)*
   - **Window D — Vite Dev Server (`127.0.0.1:5174` -> proxy `127.0.0.1:5299`):** From `frontend/` in a new PowerShell window (`VITE_API_PROXY_TARGET` configures Vite's `/api` proxy and is separate from `E2E_API_URL`):
     ```powershell
     $env:VITE_API_PROXY_TARGET = "http://127.0.0.1:5299"
     npm run dev -- --host 127.0.0.1 --port 5174 --strictPort
     ```
   - **Safe Port & Readiness Verification (before running Playwright):**
     ```powershell
     Get-NetTCPConnection -State Listen |
         Where-Object { $_.LocalPort -in @(5130, 5173, 5174, 5299, 8001, 11434) } |
         Select-Object LocalAddress, LocalPort, State, OwningProcess

     Invoke-RestMethod -Uri "http://127.0.0.1:5299/api/v1/health" -TimeoutSec 5
     Invoke-WebRequest -Uri "http://127.0.0.1:5174" -UseBasicParsing -TimeoutSec 5 | Select-Object StatusCode
     Invoke-RestMethod -Uri "http://127.0.0.1:8001/health" -TimeoutSec 5
     ```
     *(Plus Stage 7 authenticated `/ready` and `/ready?require_inference=true` with `X-ZU-AI-Service-Token`.)*
   - **Window E — Playwright (`e2e/`):** From `e2e/` in a new PowerShell window using the **same** isolated storage root as Window C:
     ```powershell
     $env:E2E_API_URL = "http://127.0.0.1:5299"
     $env:E2E_BASE_URL = "http://127.0.0.1:5174"
     $env:E2E_REQUIRE_ISOLATED_JSON = "true"
     $env:ZU_JSON_STORAGE_ROOT = "<absolute-isolated-e2e-storage-path>"
     npx playwright test tests/09-ai-multi-agent-e2e.spec.ts
     ```
     *(Historical V2-07/V2-07.1 baseline: `3/3 passed` in `3.4m` (`task-28828`) when orchestrated against `ZU.IsoSystem.Api.dll --urls http://127.0.0.1:5299`, Vite `--host 127.0.0.1 --port 5174`, `src.api` on `8001`, and Ollama on `11434`. Execution times vary by host CPU/RAM.)*
