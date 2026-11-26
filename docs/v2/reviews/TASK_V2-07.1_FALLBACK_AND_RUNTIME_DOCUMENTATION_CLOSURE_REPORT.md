# TASK V2-07.1 — Fallback and Runtime Documentation Closure Report

**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `v2/planning`  
**Starting HEAD:** `28dfcab3e7d96e33992616b08926b61f3cb36ed7`  
**Frozen V1 Baseline (`main` & `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)  

## Final Acceptance Verdict

**`ACCEPTED — V2-07 FALLBACK AND DOCUMENTATION CLOSED`**

---

## 1. Repository-Wide Fallback Source Audit (Phase A)

Searched across `ai-service/`, `backend/`, `frontend/`, and `e2e/` (`*.py`, `*.cs`, `*.ts`, `*.tsx`, `*.md`, `*.json`, `*.example`, `*.txt`) for `FALLBACK_MODEL_NAME`, `ZU_FALLBACK_MODEL`, `fallback_model`, `fallbackModel`, `FALLBACK_MODEL`, `LOCAL_MODEL_NAME`, `used_llm_inference`, `COMPLETED_WITH_LLM`, and `DEGRADED_NO_LLM`:

| File | Symbol | Actual Observed Behavior |
| :--- | :--- | :--- |
| `ai-service/config/settings.py` (pre-V2-07.1 L228-229) | `FALLBACK_MODEL_NAME`, `ZU_FALLBACK_MODEL` | Defined on `Settings`, **zero call sites** in `ai-service/src/`, `backend/`, `frontend/`, or `e2e/` |
| `ai-service/.env.example` (pre-V2-07.1 L16) | `ZU_FALLBACK_MODEL=qwen2.5:1.5b` | Template entry for unused setting |
| `ai-service/README.md` (pre-V2-07.1 L42) | `ZU_FALLBACK_MODEL` | Documented unused variable |
| `ai-service/src/api/server.py` (L1966, L2122, L2195) | `active_model` | Resolved strictly as `model_override or os.environ.get("ZU_LOCAL_MODEL") or active_config.LOCAL_MODEL_NAME` |
| `ai-service/src/api/server.py` (L1287-1335) | `used_llm_inference`, `execution_status` | Sets `COMPLETED_WITH_LLM` only when `used_llm_inference=True` and no `DEGRADED_NO_LLM`/`ERROR`; otherwise `DEGRADED_NO_LLM` |

**Audit Conclusion:** Automatic fallback model switching was never implemented anywhere in code.

---

## 2. Engineering Decision — **Option B: Explicitly Deprecate and Remove Unused Fallback Setting**

- **Decision:** Chose **Option B** (removed `FALLBACK_MODEL_NAME` from `ai-service/config/settings.py`, removed `ZU_FALLBACK_MODEL` from `ai-service/.env.example` and `ai-service/README.md`, and updated all V2-07 reports).
- **Why Option A Was Rejected:** No fallback path existed in `LocalInferenceEngine` or `audit_graph.py`, and the smaller local candidate (`qwen2.5:0.5b`) failed the DOCX real LLM inference condition in Scenario `09-2` (`usedLlmInference=false`, `task-28724`). Automatically switching to an unaccepted smaller model would risk silent grounding degradation.

---

## 3. Exact Files Changed

- **Python Config & Tests:** `ai-service/config/settings.py`, `ai-service/.env.example`, `ai-service/README.md`, `ai-service/tests/test_packaging_and_config.py` (`test_single_primary_model_no_fallback_and_honest_unavailability`)
- **Documentation Reconciled:** `docs/v2/V2_RELEASE_HANDOVER_PACKAGE.md`, `docs/v2/reviews/TASK_V2-07_PHASE0_AI_RUNTIME_FORENSIC_REPORT.md`, `docs/v2/reviews/TASK_V2-07_LOCAL_AI_RUNTIME_RECOVERY_REPORT.md`, `docs/v2/reviews/TASK_V2-07_MULTI_AGENT_AND_GROUNDING_ACCEPTANCE_REPORT.md`, `docs/v2/reviews/TASK_V2-07_PYTHON_TEST_AND_E2E_REPORT.md`, `docs/v2/reviews/TASK_V2-07_DEFECT_REGISTER.md`, `docs/v2/reviews/TASK_V2-07_FINAL_ACCEPTANCE_REPORT.md`, `docs/v2/reviews/TASK_V2-07.1_FALLBACK_AND_RUNTIME_DOCUMENTATION_CLOSURE_REPORT.md`

---

## 4. Actual Model Configuration & Reconciled Timing Evidence

- **Accepted Primary Model:** `qwen3:4b-instruct` (`Q4_K_M`, digest `0edcdef34593eac1aa2be9c7d06c432dcf81945adca5eca2f27662c18f168ba0`, `2381.6 MB`, Ollama `0.40.5`, CPU+RAM execution since CUDA `cc=610` on `MX330` is skipped).
- **Unaccepted Smaller Candidate:** `qwen2.5:0.5b` (`Q4_K_M`, digest `a8b0c51577010a279d933d14c2a8ab4b268079d44c5c8830c0a93900f1827c67`, `379.4 MB`) — passed `09-1` & `09-3` (`2/3`), failed DOCX `09-2` (`usedLlmInference=false`).
- **Timing Reconciliation (`LocalInferenceEngine` smoke tests vs. E2E):**
  - `task-28714` (`qwen3:4b-instruct`): cold from disk `wall_s=17.12s` (`time.perf_counter()`) / `engine_ms=17116.9ms` (`EngineResponse.duration_ms`); warm `wall_s=5.29s` / `engine_ms=4954.7ms` (`~4.95s`).
  - `task-28820` (`qwen3:4b-instruct` V2-07.1 rerun, cached): first call `wall_s=6.23s` / `engine_ms=6224.8ms`; warm `wall_s=5.02s` / `engine_ms=5021.8ms`.
  - `task-28828` (Full Playwright `09` E2E with `qwen3:4b-instruct`, `ZU_FALLBACK_MODEL` unset): PDF `1.6m`, DOCX `1.2m`, Unsupported/Disabled/Closed `34.7s` (`3.4m` total).

---

## 5. Post-Edit Verification Results

| Suite | Result | Duration |
| :--- | :--- | :---: |
| **Python AI Suite (`python -m pytest -q`, `task-28816`)** | **220 / 220 Selected Passed** (`2` deselected optional `REFERENCE_DIR` tests) | `170.79 s` |
| **Playwright AI E2E (`09-ai-multi-agent-e2e.spec.ts`, `task-28828`)** | **3 / 3 Passed** (`0` failed, `0` skipped, `ZU_FALLBACK_MODEL` unset) | `3.4 m` |
| **Backend (`dotnet test`, `task-28833`)** | **761 / 761 Passed** (`0` failed, `0` skipped) | `4 m 27 s` |
| **Frontend / Non-AI E2E Scope** | No `.NET` business logic, frontend, or non-AI E2E files were modified; `V2-07` baselines (`npm run build` + `oxlint` + `86/86` Vitest + `22/22` non-AI Playwright) remain valid. | — |
