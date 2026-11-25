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
- **Live Model Selection:** `ZU_LOCAL_MODEL=qwen3:4b-instruct`, `ZU_FALLBACK_MODEL=qwen2.5:0.5b`, `ZU_LLM_TIMEOUT=90`, `ZU_ANALYSIS_TIMEOUT_SECONDS=180`. (`qwen3:4b-instruct` achieved `3/3` on `09-ai-multi-agent-e2e.spec.ts` including DOCX table-cell provenance; `qwen2.5:0.5b` passed `2/3` but failed structured LLM grounding on DOCX `09-2`.)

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
- **LocalInferenceEngine Smoke Tests (`task-28714`):**
  - `qwen2.5:0.5b`: cold `1.19s` (`1187.5ms`), warm `0.84s` (`839.8ms`), valid structured JSON (`28` tokens).
  - `qwen3:4b-instruct`: cold `17.12s` (`17116.9ms`), warm `5.29s` (`4954.7ms`), valid structured JSON (`39` tokens).
