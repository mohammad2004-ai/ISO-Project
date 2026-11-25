# TASK V2-07.2 — Local AI Runtime Quickstart & Environment Reproducibility Report

**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `v2/planning`  
**Starting HEAD:** `4b9aa1b00db9bcc85ba84cf9877c553f833777e1`  
**Frozen V1 Baseline (`main` & `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)  

## Final Acceptance Verdict

**`ACCEPTED — LOCAL AI RUNTIME QUICKSTART REPRODUCIBILITY CLOSED`**

---

## 1. Phase A — Verified Configuration Mapping (`ai-service/config/settings.py`)

| Environment Variable | Purpose | Code Default | V2-07 / V2-07.1 Acceptance Value |
| :--- | :--- | :--- | :--- |
| `ZU_API_HOST` | Python FastAPI bind address (loopback-only) | `127.0.0.1` | `127.0.0.1` |
| `ZU_API_PORT` | Python FastAPI port (`1`–`65535`) | `8001` | `8001` |
| `ZU_AI_SERVICE_TOKEN` | Mandatory `X-ZU-AI-Service-Token` credential | `""` (fail-closed) | Provisioned via approved secret mechanism |
| `ZU_OLLAMA_HOST` | Local loopback Ollama endpoint | `http://localhost:11434` | `http://127.0.0.1:11434` |
| `ZU_LOCAL_MODEL` | Single primary model tag (no fallback) | `qwen2.5:3b` | `qwen3:4b-instruct` |
| `ZU_LLM_TIMEOUT` | Per-call Ollama HTTP inference timeout | `45` s | `90` s |
| `ZU_ANALYSIS_TIMEOUT_SECONDS` | Overall analysis request timeout | `90.0` s | `180` s |
| `ZU_ENABLE_CLOUD_API` | Cloud LLM kill-switch | `false` | `false` |
| `ZU_MULTI_AGENT_ENABLED` | LangGraph multi-agent orchestration flag | `true` | `true` |

---

## 2. Deliverables Updated

1. [`ai-service/README.md`](../../ai-service/README.md): Added complete Configuration Reference, Timeout Semantics (`ZU_LLM_TIMEOUT` vs. `ZU_ANALYSIS_TIMEOUT_SECONDS`), verified `qwen3:4b-instruct` artifact & unaccepted `qwen2.5:0.5b` disposition, and ordered 8-stage Windows PowerShell Quickstart (prerequisites, Ollama desktop/daemon check, session-scoped `$env:` block with secret-free token guard, `/api/tags` digest check, `--check-config`, `python -m src.api` launch, `/health` & `/ready?require_inference=true` readiness checks, and AI test commands).
2. [`ai-service/.env.example`](../../ai-service/.env.example): Preserved code defaults (`ZU_LOCAL_MODEL=qwen2.5:3b`, `ZU_LLM_TIMEOUT=45`, `ZU_ANALYSIS_TIMEOUT_SECONDS=90.0`), added a clearly separated V2-07/V2-07.1 acceptance-profile override block and production safety note, without introducing `ZU_FALLBACK_MODEL` or real secrets.
3. [`docs/v2/V2_RELEASE_HANDOVER_PACKAGE.md`](../V2_RELEASE_HANDOVER_PACKAGE.md): Linked `ai-service/README.md` as the authoritative local quickstart and clarified that AI is optional, disabled by default in `appsettings.Production.json`, and requires university-owned approvals before production activation.

---

## 3. Consistency Audit & Scope Verification

- Zero Python, `.NET`, frontend, E2E, or production `appsettings` files were modified.
- `ZU_FALLBACK_MODEL` and `FALLBACK_MODEL_NAME` remain absent across `ai-service/`, `backend/`, `frontend/`, and `e2e/`.
- No secrets, tokens, private paths, or database/model artifacts were committed.
