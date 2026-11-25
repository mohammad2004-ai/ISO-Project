# TASK V2-07 — Local AI Runtime Recovery Report

**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `v2/planning`  
**Service:** `ai-service` (`ZU-AuditIntel`, `src.api`)  

---

## 1. Environment & Packaging Integrity

- **Python Interpreter:** `ai-service/.venv/Scripts/python.exe` (`Python 3.11.9`)
- **Key Verified Packages:** `fastapi 0.165.0`, `uvicorn` (via `src.api`), `langgraph 1.0.10`, `langgraph-checkpoint 2.1.2`, `langgraph-checkpoint-sqlite 2.0.11`, `langchain-core 1.8.4`, `pydantic`, `httpx 0.28.1`, `PyMuPDF`, `python-docx`, `rapidfuzz`, `pytest 9.2.0`
- **Entry Point:** `python -m src.api` (config check: `python -m src.api --check-config`), preserving loopback bind validation (`127.0.0.1:8001`), `ZU_ENABLE_CLOUD_API=false`, and fail-closed `ZU_AI_SERVICE_TOKEN` requirement.

---

## 2. Ollama Daemon & Local Model Provisioning

- **Ollama Version:** `0.40.5` (`127.0.0.1:11434`)
- **Hardware Execution Path:** Windows 11 Pro (`15.73 GB` RAM), `NVIDIA GeForce MX330` (`2048 MiB` VRAM, Pascal `cc=610`). Ollama `0.40.5` (`cuda_v13`) skips Pascal `cc=610` and runs inference on CPU + system RAM.
- **Locally Installed Models (`/api/tags`):**
  1. `qwen3:4b-instruct` — Digest: `0edcdef34593eac1aa2be9c7d06c432dcf81945adca5eca2f27662c18f168ba0`, Size: `2381.6 MB`, Family: `qwen3`, Params: `4.0B`, Quantization: `Q4_K_M`
  2. `qwen2.5:0.5b` — Digest: `a8b0c51577010a279d933d14c2a8ab4b268079d44c5c8830c0a93900f1827c67`, Size: `379.4 MB`, Family: `qwen2`, Params: `494.03M`, Quantization: `Q4_K_M`
- **Live Model Selection (Single Primary Model — Option B, `V2-07.1`):** `ZU_LOCAL_MODEL=qwen3:4b-instruct`, `ZU_LLM_TIMEOUT=90`, `ZU_ANALYSIS_TIMEOUT_SECONDS=180`. Automatic fallback (`FALLBACK_MODEL_NAME` / `ZU_FALLBACK_MODEL`) was never implemented in `LocalInferenceEngine` and has been removed. `qwen3:4b-instruct` achieved `3/3` on `09-ai-multi-agent-e2e.spec.ts` (`task-28730` & `task-28828`); `qwen2.5:0.5b` passed `09-1` and `09-3` (`2/3`) but failed DOCX `09-2` (`usedLlmInference=false`) and is NOT an accepted fallback model.

---

## 3. Startup, Health, Readiness & Smoke Test Evidence

- **Fail-Closed Startup (`--check-config`):**
  - Unset `ZU_AI_SERVICE_TOKEN` -> exit code `2` (rejected).
  - `ZU_ENABLE_CLOUD_API=true` -> exit code `2` (rejected).
  - External `ZU_OLLAMA_HOST=http://8.8.8.8:11434` -> exit code `2` (rejected).
  - Valid loopback + token -> exit code `0`.
- **Health & Readiness Endpoints:**
  - Unauthenticated `GET /health` -> `200 OK` (`status: "healthy"`, `process_healthy: true`, `advisory_only: true`, `air_gapped: true`, `configured_model: null`, `ollama_host: null`, `available_models: []`).
  - Unauthenticated / invalid-token `GET /ready` -> `401 Unauthorized`.
  - Authenticated `GET /ready?require_inference=true` -> `200 OK` (`inference_ready: true`, `db_ready: true`, `configured_model: "qwen3:4b-instruct"`).
- **LocalInferenceEngine Smoke Tests (Distinct from Full E2E Durations):**
  - `qwen3:4b-instruct` (`task-28714`, cold from disk): `wall_s=17.12s` (`time.perf_counter()`), `engine_ms=17116.9ms` (`EngineResponse.duration_ms`), `39` tokens, valid JSON.
  - `qwen3:4b-instruct` (`task-28714`, warm): `wall_s=5.29s`, `engine_ms=4954.7ms` (`~4.95s`), `39` tokens, valid JSON.
  - `qwen3:4b-instruct` (`task-28820`, V2-07.1 post-edit rerun while model cached): `wall_s=6.23s` (`engine_ms=6224.8ms`) first call, `wall_s=5.02s` (`engine_ms=5021.8ms`) warm call, `39` tokens, valid JSON.
  - `qwen2.5:0.5b` (`task-28714`, unaccepted smaller candidate): `wall_s=1.19s` (`engine_ms=1187.5ms`) cold, `wall_s=0.84s` (`engine_ms=839.8ms`) warm, `28` tokens, valid JSON.
