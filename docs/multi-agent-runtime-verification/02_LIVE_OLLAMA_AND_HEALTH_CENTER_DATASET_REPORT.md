# Live Local Ollama & Real Health Center Dataset Verification (Phases D & E)

**Verification Date:** 2026-11-21  
**Git Baseline Commit:** `main` (`55c9444ac7e7bc13f029e90783d0fba42dd08338` + local verification fixes)  
**Inference Host:** Local loopback Ollama daemon (`0.40.5` on `http://localhost:11434`)  
**Cloud Fallback:** Strictly disabled (`ZU_ENABLE_CLOUD_API=false`)

---

## 1. Phase D — Local Ollama Model Inventory & Readiness Check

### 1.1 Downloaded vs. Configured Models
- **Local models available in Ollama:**
  - `qwen3:4b-instruct` (4.0B `Q4_K_M`, ready for Arabic/ISO multi-agent reasoning)
  - `qwen2.5:0.5b` (494.03M `Q4_K_M`)
- **Python code default (`ai-service/config/settings.py:225-230`):**
  - `LOCAL_MODEL_NAME` defaults to `"qwen2.5:3b"` (overridable via `ZU_LOCAL_MODEL`).
  - `FALLBACK_MODEL_NAME` (`"qwen2.5:1.5b"`) is **configured in `settings.py` only** and has zero runtime references across `ai-service/src/`.
- **Default startup readiness probe (`GET /ready?require_inference=true` with unset `ZU_LOCAL_MODEL`):**
  - Returned **`HTTP 503`** reporting `model 'qwen2.5:3b' is not downloaded` (fail-closed behavior verified).
- **Configured readiness probe (`ZU_LOCAL_MODEL=qwen3:4b-instruct`, `ZU_LLM_TIMEOUT=90`):**
  - `GET /health` -> **`HTTP 200`**: `status="healthy"`, `inference_ready=true`, `air_gapped=true`, `multi_agent_enabled=true`, `ollama_connected=true`, `ollama_model_ready=true`, `configured_model="qwen3:4b-instruct"`.
  - `GET /ready?require_inference=true` -> **`HTTP 200`**: `status="ready"`, `service_ready=true`, `db_ready=true`, `inference_ready=true`.

### 1.2 Live Ollama Contract & End-to-End Pytest Verification
Running live Ollama integration tests against headless `ollama serve` with `ZU_LOCAL_MODEL=qwen3:4b-instruct`:
- Initial run with `ZU_LLM_TIMEOUT=90` and default `ANALYSIS_REQUEST_TIMEOUT_SECONDS=90.0`:
  - `test_langgraph_real_ollama_integration_contract` **PASSED**
  - `test_level3_qwen3_4b_live_synthetic_health_center_multi_agent_e2e` hit **`HTTP 504 Gateway Timeout`** at the `90s` request budget on a two-item cold CPU inference batch.
- Re-run matching adequate CPU inference headroom (`ZU_LLM_TIMEOUT=120`, `ZU_ANALYSIS_TIMEOUT_SECONDS=240`):
  - **Command:** `pytest -v tests/test_multi_agent_integration_matrix.py tests/test_langgraph_multi_agent.py -k "test_level3_qwen3_4b_live_synthetic_health_center_multi_agent_e2e or test_langgraph_real_ollama_integration_contract"`
  - **Outcome:** **`2 passed, 13 deselected, 6 warnings in 108.14s (0:01:48)`**.

> [!IMPORTANT]
> Because `qwen3:4b-instruct` executes on local CPU/hybrid hardware at ~35–51s per LLM-invoking criterion, deployments using `qwen3:4b-instruct` for multi-criterion batches MUST override `ZU_LLM_TIMEOUT >= 120`, `ZU_ANALYSIS_TIMEOUT_SECONDS >= 240`, and `.NET` `AiServiceSettings:TimeoutSeconds >= 240` (vs default `90s` / `45s`).

---

## 2. Phase E — Real Health Center (`secrete/`) Dataset Verification

All three read-only Health Center files in `secrete/` were verified against their SHA-256 baseline digests before and after direct ingestion parser runs and FastAPI Base64 multi-agent execution (zero files copied into tracked workspace paths; disposable SQLite storage created exclusively in `%TEMP%`).

### 2.1 Integrity & Ingestion Parser Results

| Asset Code | Original Filename | Size (Bytes) | SHA-256 Digest (Pre = Post Identical) | `infer_document_role` | Extraction / OCR Classification |
|---|---|---|---|---|---|
| `TOP-0564` | `تقرير التدقيق الداخلي مركز صحي 2026ر.docx` | `80316` | `228181cea321f6e638014467a8fc5685d3274cd85183aaea8225c8263a45e032` | `AUDIT_REPORT` | `62` locators (`4` tables, `22` paragraphs) via `parse_docx_file` |
| `TOP-0585` | `الخطة التحسينية للمركز الصحي بناءا على ملاخظات التدقيق الداخلي.docx` | `78970` | `548706332c14f5a852a518c910a1738f8c6fb153553b295dbcb1c24fc478942a` | `AUDIT_EVIDENCE` | `24` locators (`1` table, `4` paragraphs) via `parse_docx_file` |
| `TOP-0563` | `المركز الصحي.pdf` | `719177` | `fffa4337b05ac8f748ce76a679ddbbf48ac02b4c61c7f849298812885e072153` | `AUDIT_EVIDENCE` | `is_text_searchable=false` (`8` streams checked, `0` text streams, `4` pages, `0` locators), status `OCR_REQUIRED` |

**Integrity Result:** `hashes_unchanged = true` across all three files.

### 2.2 Live FastAPI & Degraded Mode Scenarios on Real Documents

Real Base64-encoded Health Center payloads (`X-ZU-AI-Service-Token`, `python -m src.api`, `ZU_LOCAL_MODEL=qwen3:4b-instruct`, `ZU_ANALYSIS_TIMEOUT_SECONDS=180` or equivalent worker window) executed four scenarios after resolving the DOCX table cell coordinate collision defect discovered in Initial Phase E:

| Scenario | Payload | HTTP | `execution_status` | `used_llm_inference` | Category & Advisory Boundary | Critic Verdict / Traces | Wall Time |
|---|---|---|---|---|---|---|---|
| `E1_TOP0564_only` | `TOP-0564` (`AUDIT_REPORT`) alone vs ISO `9.2` | `200` | `DEGRADED_NO_LLM` (`RULE_GUARD_NO_LLM`) | `false` | `REQUIRES_HUMAN_REVIEW`, `advisory_only=true`, `5` matched locators, `first_locator_norm_differs=true` | `APPROVED`, `5` traces (`0` false retries after fix) | `0.14 s` |
| `E2_TOP0585_plus_TOP0564` | `TOP-0585` (`AUDIT_EVIDENCE`) + `TOP-0564` (`AUDIT_REPORT`) vs ISO `10.2` | `200` | `COMPLETED_WITH_LLM` (`qwen3:4b-instruct`) | `true` | `OBSERVATION`, `advisory_only=true`, `4` matched locators from `TOP-0585`, `first_locator_norm_differs=true` | `APPROVED`, `5` traces (`COMPLIANCE_GAP=50,921.98 ms`, `VERIFICATION_CRITIC=0.16 ms`) | `51.07 s` |
| `E3_TOP0563_PDF` | `TOP-0563` (scanned PDF) vs ISO `9.2` | `200` | `DEGRADED_NO_LLM` (`RULE_GUARD_NO_LLM`) | `false` | `EVIDENCE_NOT_PROVIDED`, `extraction_warnings` surfaced OCR-required notice, `0` fabricated locators | `APPROVED`, `5` traces | `0.14 s` |
| `E4_offline_unreachable_ollama` | `TOP-0585` + `TOP-0564` with `ZU_OLLAMA_HOST=http://127.0.0.1:59999` | `200` | `DEGRADED_NO_LLM` (`RULE_GUARD_NO_LLM`) | `false` | `REQUIRES_HUMAN_REVIEW`, fail-closed without hallucination, `agent_errors_count=0` | `APPROVED`, `5` traces | `1.16 s` |

### 2.3 Key Governance & Runtime Findings Confirmed on Real Files
1. **Scanned PDF Honesty:** `TOP-0563` (`المركز الصحي.pdf`, 4 pages) has zero extractable text streams (`OCR_REQUIRED`). The pipeline flagged extraction warnings and concluded `EVIDENCE_NOT_PROVIDED` without fabricating quotes or claiming verified nonconformity.
2. **Historical Audit Report Safeguard:** When `TOP-0564` (`AUDIT_REPORT`) was supplied alone in `E1`, `ComplianceGapAnalysisAgent` refused to infer conformance automatically and emitted `REQUIRES_HUMAN_REVIEW` under `RULE_GUARD_NO_LLM`.
3. **DOCX Table Cell Bug Exposed & Fixed:** Before the fix to `critic_agent.py` and `candidate_retriever.py`, `TOP-0564` and `TOP-0585` DOCX tables triggered false `REJECTED_UNGROUNDED_CITATION` loops (`9` traces instead of `5`) and pushed `E2` into an `HTTP 504` (`98.38s`). Fixing `(row_index, cell_index)` key lookup eliminated all false rejections and restored `E2` to `HTTP 200` (`51.07s`).
