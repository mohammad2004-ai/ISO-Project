# TASK V2-07.2 — Local AI Runtime Quickstart & Environment Reproducibility Report

**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `v2/planning`  
**Starting HEAD:** `4b9aa1b00db9bcc85ba84cf9877c553f833777e1`  
**Frozen V1 Baseline (`main` & `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)  

## Final Acceptance Verdict

**`ACCEPTED — E2E RUNTIME TOPOLOGY AND LOCAL AI QUICKSTART FULLY REPRODUCIBLE`**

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

---

## 5. Independent Review Corrections — V2-07.2.2

- **Incorrect Previous Variable Name:** `E2E_API_BASE_URL` (zero consumers in `e2e/`, `frontend/`, `backend/`, or `ai-service/`).
- **Correct Actual E2E Variable Name:** `E2E_API_URL` (`e2e/helpers/fixtures.ts:3`, default `http://127.0.0.1:5299`).
- **Files Inspected:** `e2e/helpers/fixtures.ts`, `e2e/helpers/db.ts`, `e2e/playwright.config.ts`, `frontend/vite.config.ts`, `backend/ZU.IsoSystem.Api/Common/AiServiceSettings.cs`, `backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonStorageOptions.cs`, `backend/ZU.IsoSystem.Api/Program.cs`, and `ai-service/README.md`.
- **Files Updated:** `ai-service/README.md` and `docs/v2/reviews/TASK_V2-07.2_LOCAL_AI_RUNTIME_QUICKSTART_REPORT.md`. Zero runtime, config, or test code changed.

### Stage 8 Environment Contract Audit Table

| Variable | Consumer / owner | Source reference | Default | Classification | Documentation action |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `E2E_API_URL` | Playwright API helper (`API_URL`) | `e2e/helpers/fixtures.ts:3` | `http://127.0.0.1:5299` | `SOURCE_VERIFIED_DIRECT` | Replaced `E2E_API_BASE_URL` with `E2E_API_URL` in README Stage 8 |
| `E2E_API_BASE_URL` | None | Repo-wide search (`0` matches in source) | N/A | `UNVERIFIED_NO_CONSUMER` | Removed from README Stage 8 |
| `E2E_BASE_URL` | Playwright config & `BASE_URL` helper | `e2e/helpers/fixtures.ts:4`, `e2e/playwright.config.ts:44` | `http://127.0.0.1:5174` | `SOURCE_VERIFIED_DIRECT` | Documented exact default & browser URL role |
| `VITE_API_PROXY_TARGET` | Vite `/api` dev proxy | `frontend/vite.config.ts:11` | `http://localhost:5130` | `SOURCE_VERIFIED_DIRECT` | Documented source default & distinct proxy role (`127.0.0.1:5299` in isolated E2E) |
| `E2E_REQUIRE_ISOLATED_JSON` | E2E JSON storage isolation guard | `e2e/helpers/db.ts:92` | Unset (`'true'` enables guard) | `SOURCE_VERIFIED_DIRECT` | Documented isolation guard in Stage 8 |
| `ZU_JSON_STORAGE_ROOT` | E2E storage helper & .NET JSON store | `e2e/helpers/db.ts:32`, `JsonStorageOptions.cs:69` | Fallback to `JsonStorage:StorageRootPath` | `SOURCE_VERIFIED_DIRECT` | Documented shared isolated disposable root requirement |
| `JsonStorage__StorageRootPath` | .NET `JsonStorageOptions.StorageRootPath` | `Program.cs:33`, `JsonStorageOptions.cs:16` | `""` | `SOURCE_VERIFIED_FRAMEWORK_BINDING` | Documented .NET `JsonStorage:StorageRootPath` mapping |
| `AiServiceSettings__Enabled` | .NET `AiServiceSettings.Enabled` | `Program.cs:62`, `AiServiceSettings.cs:16` | `false` | `SOURCE_VERIFIED_FRAMEWORK_BINDING` | Documented `false` default & `true` E2E override |
| `AiServiceSettings__BaseUrl` | .NET `AiServiceSettings.BaseUrl` | `Program.cs:62,89`, `AiServiceSettings.cs:5` | `""` | `SOURCE_VERIFIED_FRAMEWORK_BINDING` | Documented `http://127.0.0.1:8001` E2E override |
| `AiServiceSettings__ServiceToken` | .NET `AiServiceSettings.ServiceToken` | `Program.cs:62`, `AiServiceSettings.cs:6` | `""` | `SOURCE_VERIFIED_FRAMEWORK_BINDING` | Documented secure matching token requirement |
| `AiServiceSettings__TimeoutSeconds` | .NET `AiServiceSettings.TimeoutSeconds` | `Program.cs:62`, `AiServiceSettings.cs:9` | `90` | `SOURCE_VERIFIED_FRAMEWORK_BINDING` | Documented `90`s default & `180`s E2E override, distinct from Python timeouts |

- **Static Validation & Limitations:** Verified every Stage 8 variable against source, confirmed `E2E_API_BASE_URL` has zero remaining occurrences across `ai-service/README.md`, and confirmed zero source/test edits; full test suites were not rerun in this documentation-only pass.

---

## 6. Independent Review Corrections — V2-07.2.3

- **Original Port Discrepancy:** Source defaults (`.NET` `launchSettings.json` `http://localhost:5130`, `frontend/vite.config.ts` `5173` + proxy `http://localhost:5130`) differ from Playwright's defaults (`E2E_API_URL=http://127.0.0.1:5299` in `e2e/helpers/fixtures.ts:3`, `E2E_BASE_URL=http://127.0.0.1:5174` in `fixtures.ts:4` & `e2e/playwright.config.ts:44`).
- **Historical V2-07 / V2-07.1 Evidence (`task-28730`, `task-28828`, `task-28816`, `task-28833`):**
  - `task-28730` & `task-28828` launched `dotnet bin\Debug\net10.0\ZU.IsoSystem.Api.dll --urls http://127.0.0.1:5299`, Vite via `npm run dev -- --host 127.0.0.1 --port 5174` with `VITE_API_PROXY_TARGET=http://127.0.0.1:5299`, Python `src.api` on `127.0.0.1:8001`, and Ollama on `127.0.0.1:11434`, achieving `3/3` on `09-ai-multi-agent-e2e.spec.ts`.
  - `task-28816` (`python -m pytest -q`: `220 passed, 2 deselected`) and `task-28833` (`dotnet test`: `761/761`) ran independently.
- **Selected Reproducible E2E Topology & Launch Commands:**
  - Documented the explicit 5-window topology (`Window A` Ollama `127.0.0.1:11434`, `Window B` Python `src.api` `127.0.0.1:8001`, `Window C` `dotnet run --project backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj --no-launch-profile` with `ASPNETCORE_URLS=http://127.0.0.1:5299`, `Window D` `npm run dev -- --host 127.0.0.1 --port 5174 --strictPort` with `VITE_API_PROXY_TARGET=http://127.0.0.1:5299`, `Window E` `npx playwright test tests/09-ai-multi-agent-e2e.spec.ts` from `e2e/`).
  - Verified Vite CLI flags (`--host`, `--port`, `--strictPort`) via `npx vite --help` and `.NET` `/api/v1/health` route in `HealthController.cs:21`.
- **Files Changed:** `ai-service/README.md` and `docs/v2/reviews/TASK_V2-07.2_LOCAL_AI_RUNTIME_QUICKSTART_REPORT.md`. Zero source, config, launch-profile, or test files changed.
- **Remaining Limitations:** Local laptop timings are engineering baselines only; full test suites were not rerun in this documentation-only pass.
