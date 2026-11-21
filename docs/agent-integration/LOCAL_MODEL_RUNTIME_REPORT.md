> [!IMPORTANT]
> **2026-11-21 Post-Remediation 06 Verification Reconciliation:** Updated baseline on `main` (2026-11-21) supersedes the 2026-11-13 timings: (1) CPU/hybrid `qwen3:4b-instruct` runs on real Health Center DOCX dossiers (`TOP-0585` + `TOP-0564`) and synthetic E2E benchmarks take ~`38–84s` per LLM-evaluated criterion (`99.5%` LLM-bound per Stage 5 profiling), requiring `ZU_LLM_TIMEOUT >= 120`, `ZU_ANALYSIS_TIMEOUT_SECONDS >= 240`, and `.NET AiServiceSettings:TimeoutSeconds >= 240`; (2) `settings.FALLBACK_MODEL_NAME` (`qwen2.5:1.5b`) has no runtime implementation in `ai-service/src/`; and (3) real read-only Health Center `secrete/` files were tested safely in isolated `%TEMP%` FastAPI probes (`hashes_unchanged=true`). Authoritative current reports: [`02_LIVE_OLLAMA_AND_HEALTH_CENTER_DATASET_REPORT.md`](../multi-agent-runtime-verification/02_LIVE_OLLAMA_AND_HEALTH_CENTER_DATASET_REPORT.md) & [`05_PROFILING_AND_OPTIMIZATION_GATE_REPORT.md`](../multi-agent-runtime-verification/05_PROFILING_AND_OPTIMIZATION_GATE_REPORT.md).

# LOCAL MODEL RUNTIME REPORT (`qwen3:4b-instruct` via Ollama)

**Date:** 2026-11-13  
**Inference Runtime:** Local Ollama Daemon on `http://127.0.0.1:11434` (`ollama serve`)  
**Selected Model:** `qwen3:4b-instruct` (Ollama ID `0edcdef34593`, 2.5 GB on disk, 3.5 GB loaded in memory via `llamacpp`, `84%/16% CPU/GPU` split, `4096` context window)

---

## 1. Air-Gap & Local Environment Verification

- `ollama list` confirmed two locally downloaded models: `qwen3:4b-instruct` (2.5 GB) and `qwen2.5:0.5b` (397 MB). No additional model was downloaded, and `LocalInferenceEngine._enforce_airgap` blocks all non-loopback hosts (`localhost` / `127.0.0.1` / `::1` only).
- **Zero Data Leakage Compliance:** All Level 3 runtime tests and probes used synthetic non-sensitive Health Center JSON/text fixtures constructed in test code. No document from `C:\Users\moham\Desktop\ISO Frontend\secrete\` was read, indexed, or transmitted to Ollama.

---

## 2. Live Model Performance & JSON Reliability Observations

- **CPU/GPU Throughput Characteristic:** In earlier runtime profiling of `qwen3:4b-instruct` on this host, unconstrained generation averaged ~7.9 tokens/sec (`~37s` for 291 tokens with `think=False`, `~42s` with default thinking enabled), which risks hitting the default `LOCAL_LLM_TIMEOUT = 45s` (`config\settings.py`) if prompts request verbose multi-paragraph Arabic JSON.
- **Hardening Applied:**
  1. `LocalInferenceEngine.generate()` passes `"think": False` (`src\agents\inference\local_engine.py`) and optional `"num_predict"` inside `options`, alongside balanced JSON extraction after stripping `<think>...</think>` blocks and Markdown code fences.
  2. `ComplianceGapAnalysisAgent` instructs single-sentence concise Arabic JSON fields bounded by `num_predict=350`, reducing single-item live compliance latency to **~25.4 seconds**.
  3. Recommended runtime configuration for live local CPU-assisted inference matches `.NET`'s `AiServiceSettings.TimeoutSeconds = 90` (`ZU_LLM_TIMEOUT=90` or `120` in slower CPU environments, vs Python default `45`).

---

## 3. Verified Live E2E Runtime Measurements

### A. Live Single-Item Health Center FastAPI Telemetry Probe (`SESS-PROBE-QWEN3`)
Executed `GET /health`, `GET /ready`, and `POST /api/v1/analyze-audit` against live `ollama serve` with `LOCAL_MODEL_NAME="qwen3:4b-instruct"`:

- **`/health`:** `status="healthy"`, `inference_ready=true`, `air_gapped=true`, `configured_model="qwen3:4b-instruct"`, `ollama_connected=true`, `ollama_model_ready=true`.
- **`/ready`:** `status="ready"`, `service_ready=true`, `db_ready=true`, `inference_ready=true`.
- **`POST /api/v1/analyze-audit`:**
  - HTTP `200`, Total wall-clock elapsed: **`26684.45 ms`** (~26.68s)
  - `execution_status`: `"COMPLETED_WITH_LLM"`, `degraded_mode`: `false`, `used_llm_inference`: `true`, `advisory_only`: `true`
  - `used_model_names`: `["RULE_GUARD_NO_LLM", "qwen3:4b-instruct"]`
  - `agent_errors_count`: `0`
  - Per-agent trace breakdown (`traces_count = 5`):
    1. `APPLICABILITY_GOVERNANCE`: `SUCCESS`, `RULE_GUARD_NO_LLM`, `0.03 ms`
    2. `EVIDENCE_ANALYSIS`: `SUCCESS`, `RULE_GUARD_NO_LLM`, `1219.68 ms` (1 verified citation, similarity `0.98`)
    3. `COMPLIANCE_GAP`: `SUCCESS`, `qwen3:4b-instruct`, `25362.62 ms` (`CONFORMING`, confidence `0.85`)
    4. `VERIFICATION_CRITIC`: `SUCCESS`, `RULE_GUARD_NO_LLM`, `0.18 ms` (`Critic Verdict: APPROVED`)
    5. `FINALIZATION_PERSISTENCE`: `SUCCESS`, `RULE_GUARD_NO_LLM`, `0.07 ms` (`ReviewState=PROPOSED_BY_SYSTEM`)
  - Epistemic verification: `verified_facts` contains verbatim SHA-256 locator quote (`hc_infection_sop_2026.pdf`, page 1); `unsupported_claims: []`, `uncertainties: []`, `agent_errors: []`.
- *Operational Note Observed:* When `TestClient` exited immediately before closing its SQLite checkpointer handle (`cp.db`), `tempfile.TemporaryDirectory` cleanup on Windows raised a teardown `PermissionError` on the temporary `cp.db` file (request itself succeeded with HTTP 200; persistent runtime deployments and `pytest` `tmp_path` do not delete active checkpoint DBs mid-process).

### B. Live Two-Item Synthetic Health Center Test (`test_level3_qwen3_4b_live_synthetic_health_center_multi_agent_e2e`)
- Verified BOTH an approved SOP (`8.5.1-01` -> `APPROVED`, `PROPOSED_BY_SYSTEM`) AND an unapproved draft (`8.2.1-02` `hc_complaints_draft.docx` -> **blocked from `CONFORMING`**, `advisory_only=True`, `PROPOSED_BY_SYSTEM`).
- Reported `execution_status == "COMPLETED_WITH_LLM"`, `used_llm_inference == True`, `"qwen3:4b-instruct" in used_model_names`, `agent_errors_count == 0`.
- Also verified simulated read-timeout handling (`httpx.ReadTimeout` -> `EngineUnavailableError`).
- Also verified `test_langgraph_real_ollama_integration_contract` (in `tests\test_langgraph_multi_agent.py`) passing live inference against local `qwen3:4b-instruct` when `qwen2.5:3b` is not present.

