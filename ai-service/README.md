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
| `ZU_DB_PATH` | Local SQLite repository path | `./data/zu_audit.db` | `./data/zu_audit.db` | Local file path; WAL mode enabled |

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

### Stage 3 — Configure the Current PowerShell Session

Set the V2-07/V2-07.1 verified acceptance profile for the **current PowerShell process and its child processes only** (unless you intentionally configure persistent environment variables outside the repository):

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

Confirm `$env:ZU_OLLAMA_HOST/api/tags` returns the exact configured primary model (`$env:ZU_LOCAL_MODEL`) and optionally inspect its digest against the verified `V2-07` digest (`0edcdef34593eac1aa2be9c7d06c432dcf81945adca5eca2f27662c18f168ba0`):

```powershell
$tags = Invoke-RestMethod -Uri "$env:ZU_OLLAMA_HOST/api/tags" -TimeoutSec 5
$match = $tags.models | Where-Object { $_.name -eq $env:ZU_LOCAL_MODEL } | Select-Object -First 1
if (-not $match) {
    throw "Configured model '$env:ZU_LOCAL_MODEL' is not installed in Ollama."
}
Write-Host "Found model: $($match.name) | digest=$($match.digest)"
```

### Stage 5 — Verify Python Startup Configuration

From `ai-service/`, validate air-gap, loopback, database initialization, and token invariants (this validates startup configuration only; it does **not** execute model inference):

```powershell
cd ai-service
.venv\Scripts\python.exe -m src.api --check-config
```

Expected exit code: `0` (`Configuration OK (host=127.0.0.1, port=8001, ...)`). Exit code `2` indicates fail-closed rejection (missing token, non-loopback host, or `ZU_ENABLE_CLOUD_API=true`).

### Stage 6 — Start the Python Service

In its own PowerShell window (with the Stage 3 environment variables active in that shell):

```powershell
cd ai-service
.venv\Scripts\python.exe -m src.api
```

### Stage 7 — Verify Service & Inference Readiness

From a second PowerShell window (with `$env:ZU_AI_SERVICE_TOKEN` set, without printing the token):

```powershell
# 1. Unauthenticated liveness probe (discloses no model tags, host, or tokens)
Invoke-RestMethod -Uri "http://127.0.0.1:8001/health" -TimeoutSec 5

# 2. Authenticated service & SQLite DB readiness
$aiHeaders = @{ "X-ZU-AI-Service-Token" = $env:ZU_AI_SERVICE_TOKEN }
Invoke-RestMethod -Uri "http://127.0.0.1:8001/ready" -Headers $aiHeaders -TimeoutSec 5

# 3. Strict local model inference readiness (returns 503 if Ollama/model is unavailable)
Invoke-RestMethod -Uri "http://127.0.0.1:8001/ready?require_inference=true" -Headers $aiHeaders -TimeoutSec 5
```

- When Ollama or `ZU_LOCAL_MODEL` is unavailable, `/ready?require_inference=true` returns HTTP `503`, `/ready` remains available in `degraded_no_inference` mode, analyses honestly return `DEGRADED_NO_LLM` (`used_llm_inference=false`), and core ZU-ISO-System workflows continue operating independently.

### Stage 8 — Run the AI Acceptance Tests

1. **Python offline + unit/contract test suite** (from `ai-service/`):
   ```powershell
   .venv\Scripts\python.exe -m pytest -q
   ```
   *(Historical V2-07.1 baseline: `220 passed, 2 deselected` where the `2` deselected tests require optional external `ZU_REFERENCE_DIR` assets. Unit/mock tests do not substitute for live inference.)*

2. **Live AI Playwright E2E acceptance suite** (from repository root, requiring live Ollama + `qwen3:4b-instruct`, Python `src.api`, `.NET` `ZU.IsoSystem.Api` with matching `AiServiceSettings__Enabled=true`, `BaseUrl=http://127.0.0.1:8001`, `ServiceToken`, `TimeoutSeconds=180`, Vite dev server, and isolated JSON storage):
   ```powershell
   npx playwright test e2e/tests/09-ai-multi-agent-e2e.spec.ts
   ```
   *(Historical V2-07.1 baseline: `3/3 passed` in `3.4m`. Execution times vary by host CPU/RAM.)*
