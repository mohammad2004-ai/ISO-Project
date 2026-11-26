# TASK V2-07 — Phase 0 AI Runtime Forensic Report

**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `v2/planning`  
**Initial HEAD:** `3cda023553f23a758efcf61989162c72a5034447`  
**Frozen V1 Baseline (`main` & `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`  

---

## 1. Previous Failure Context (`09-ai-multi-agent-e2e.spec.ts` — `0/3`, `task-28320`)

In V2-06, `09-ai-multi-agent-e2e.spec.ts` was documented as externally blocked (`0/3`) while all `22/22` non-AI Playwright specs passed. Forensic inspection at V2-07 startup identified four compounding runtime causes:

| Component | Observed Baseline State | Root Cause | Impact |
| :--- | :--- | :--- | :--- |
| **Ollama Daemon** | `ollama.exe` v0.40.5 installed, `127.0.0.1:11434` **DOWN** (`PORT_11434_LISTEN=False`) | Daemon was not started in the background | All `/api/tags` and `/api/chat` / `/api/generate` inference probes failed connection |
| **Local Model Inventory** | `qwen3:4b-instruct` (`0edcdef34593...`, `2381.6 MB`, `Q4_K_M`) & `qwen2.5:0.5b` (`a8b0c5157701...`, `379.4 MB`, `Q4_K_M`) | `settings.py` defaults to `qwen2.5:3b` / `qwen2.5:1.5b`, neither of which is installed locally | Strict readiness (`?require_inference=true`) and `LocalInferenceEngine` reject default tag unless `ZU_LOCAL_MODEL` / `ZU_FALLBACK_MODEL` point to an installed local model |
| **Python FastAPI Service** | `.venv` (`Python 3.11.9`) intact, `127.0.0.1:8001` **DOWN** (`PORT_8001_LISTEN=False`) | `python -m src.api` was not running and `ZU_AI_SERVICE_TOKEN` was unset (`--check-config` exits `2` fail-closed) | `.NET` `AiAnalysisService` could not reach `http://127.0.0.1:8001` |
| **.NET `AiServiceSettings`** | `appsettings.json` sets `"BaseUrl": ""` (`appsettings.Production.json` sets `"Enabled": false`, `"BaseUrl": ""`) | Non-AI E2E environment did not inject `AiServiceSettings__Enabled=true`, `BaseUrl`, or `ServiceToken` | AI UI stayed in disabled/unavailable state (`Scenario 09-1` & `09-2` could not invoke LLM) |

---

## 2. Local Environment & Hardware Constraints

- **OS:** Microsoft Windows 11 Pro (`10.0.26200`)
- **Python Environment:** `ai-service/.venv` (`Python 3.11.9`), dependencies installed (`fastapi 0.165.0`, `langgraph 1.0.10`, `langgraph-checkpoint-sqlite 2.0.11`, `httpx 0.28.1`, `pytest 9.2.0`)
- **System Memory:** `15.73 GB` total physical RAM (`4.28 GB` free at baseline)
- **GPU & Compute Capability:** `NVIDIA GeForce MX330` (`2048 MiB` VRAM, `1969 MiB` free, Pascal `cc=610`) + `Intel(R) Iris(R) Xe Graphics`
- **Critical Hardware Finding:** Ollama `0.40.5` (`cuda_v13`) logs `skipping CUDA device — compute capability not in compiled architectures (device="NVIDIA GeForce MX330" cc=610)` and executes inference on **CPU + system RAM**.
- **Timeline & Experimental Comparison (`task-28714` vs. `task-28724` vs. `task-28730`):**
  1. **Initial Code Defaults:** `settings.py` defaulted to `qwen2.5:3b` (primary) and declared an unused `FALLBACK_MODEL_NAME=qwen2.5:1.5b` (`ZU_FALLBACK_MODEL`), neither installed locally.
  2. **Initial Remediation Proposal:** Early Phase 0 proposed testing `qwen2.5:0.5b` (`379.4 MB`, `Q4_K_M`, `1.19s` cold / `0.84s` warm) as primary due to `4.28 GB` free RAM.
  3. **Experimental E2E Result (`task-28724`):** `qwen2.5:0.5b` passed `09-1` (PDF) and `09-3` (unsupported/disabled/closed) (`2/3`), but failed DOCX `09-2` (`usedLlmInference=false`).
  4. **Final Accepted Primary Model:** `qwen3:4b-instruct` (`2381.6 MB`, `Q4_K_M`, digest `0edcdef34593eac1aa2be9c7d06c432dcf81945adca5eca2f27662c18f168ba0`) passed `09-ai-multi-agent-e2e.spec.ts` **`3/3`**.
  5. **Deprecated Fallback (`V2-07.1` Option B):** `FALLBACK_MODEL_NAME` / `ZU_FALLBACK_MODEL` had zero code call sites and `qwen2.5:0.5b` did not meet DOCX grounding acceptance; `FALLBACK_MODEL_NAME` was removed.

---

## 3. Required Remediation & Scope Boundaries

1. Keep Ollama daemon running on `127.0.0.1:11434` during local AI verification.
2. Configure single primary model `ZU_LOCAL_MODEL=qwen3:4b-instruct` via runtime environment variables — preserving `settings.py` air-gap loopback enforcement (`ZU_ENABLE_CLOUD_API=false`) and `appsettings.Production.json` (`Enabled: false`).
3. Start `python -m src.api` with `ZU_AI_SERVICE_TOKEN` and verify `/health`, `/ready`, and `/ready?require_inference=true`.
4. Launch `.NET` API with `AiServiceSettings__Enabled=true`, `AiServiceSettings__BaseUrl=http://127.0.0.1:8001`, and matching `ServiceToken` in isolated E2E test scope, then run `09-ai-multi-agent-e2e.spec.ts` (`3/3` target) and the full Python `pytest` suite.
5. Verify AI-disabled and offline degraded modes, recovery, and full non-AI + backend + frontend regression.
