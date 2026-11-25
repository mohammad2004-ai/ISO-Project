# TASK V2-07.2 — Local AI Runtime Quickstart & Environment Reproducibility Report

**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `v2/planning`  
**Starting HEAD:** `4b9aa1b00db9bcc85ba84cf9877c553f833777e1`  
**Frozen V1 Baseline (`main` & `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)  

## Final Acceptance Verdict

**`ACCEPTED — V2-07 LOCAL RUNTIME DOCUMENTATION FULLY CLOSED`**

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

---

## 4. Independent Review Corrections — V2-07.2.1

1. **Correction A (`--check-config` vs. `/ready` Semantics):** Clarified in `ai-service/README.md` (Stage 5 & Stage 7 comparison table) that `python -m src.api --check-config` validates startup configuration invariants only without starting the HTTP listener, without checking live SQLite database connectivity, and without running model inference. Live SQLite DB readiness is checked by authenticated `GET /ready`, and strict model readiness by `GET /ready?require_inference=true`.
2. **Correction B (Process-Scoped PowerShell Environments Across Windows):** Updated Stages 3–8 in `ai-service/README.md` to explicitly distinguish **Window A** (Python AI service) from **Window B** (readiness probes and `.NET` / Vite / Playwright orchestration), warning that PowerShell `$env:` variables do not transfer across separate terminal windows and separating Python `ZU_*` settings from `.NET` `AiServiceSettings__*` and Playwright/Vite environment variables.
3. **Correction C (`ZU_DB_PATH` Default Construction):** Corrected the `ai-service/README.md` configuration table from `./data/zu_audit.db` to `<ai-service-root>/data/zu_audit.db` (`_DEFAULT_ROOT / "data" / "zu_audit.db"` resolved to an absolute path in `config/settings.py`), preserving the note that this SQLite store is local AI-service/checkpoint storage and does not replace core JSON operational storage.
4. **Files Updated:** `ai-service/README.md` and `docs/v2/reviews/TASK_V2-07.2_LOCAL_AI_RUNTIME_QUICKSTART_REPORT.md`. (`ai-service/.env.example` and `docs/v2/V2_RELEASE_HANDOVER_PACKAGE.md` required no edits.)
5. **Validation & Limitations:** Verified against `ai-service/config/settings.py` and `ai-service/src/api/server.py`, and confirmed clean diff (`STATUS=0` post-commit) with zero source or test code changes; full Python/.NET/frontend/Playwright suites were not rerun in this documentation-only pass.
