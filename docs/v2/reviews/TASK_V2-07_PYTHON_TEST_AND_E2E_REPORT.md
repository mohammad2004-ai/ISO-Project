# TASK V2-07 — Python Test and Full E2E Regression Report

---

## 1. Python AI Test Suite (`ai-service/.venv`, `task-28719`)

- **Command:** `python -m pytest -q` (from `ai-service/`, clean environment)
- **Result:** **`219 passed, 2 deselected`** (`0` failed, `150.40s` / `0:02:30`)
- **Coverage Categories:**
  1. **Deterministic Offline & Structural Tests:** `test_packaging_and_config.py` (17), `test_startup_imports.py` (5), `test_declarative_registry.py` (2), `test_arabic_normalization.py` (5), `test_hasher.py` (3), `test_pdf_parser.py` (2), `test_docx_parser.py` (3), `test_extraction_governance.py` (10), `test_ocr_classifier.py` (2), `test_storage.py` (2), `test_ledger_tampering.py` (1), `test_exporters.py` (2), `test_trust_boundary_and_loopback.py` (16), `test_resource_governance.py` (8), `test_resource_lifecycle_and_shutdown.py` (16), `test_sqlite_contention.py` (6), `test_checkpoint_persistence_boundary.py` (5), `test_cooperative_cancellation.py` (21), `test_concurrency_and_admission.py` (13).
  2. **Mock-Based / Service Contract Tests:** `test_fastapi_service.py` (7), `test_critic_feedback_and_reliability.py` (9), `test_evidence_provenance_and_integrity.py` (10), `test_agents_individual_matrix.py` (9), `test_langgraph_multi_agent.py` (11), `test_multi_agent_integration_matrix.py` (4), `test_multi_agent_runtime_verification.py` (11), `test_multi_agent_system.py` (9), `test_audit_engine.py` (7), `test_audit_pipeline.py` (1), `test_dossier_scanner.py` (1), `test_external_reference_corpus.py` (1).
  3. **Deselected (`2`):** Optional external reference-asset tests requiring `LAST DRAFTقوائم الفحص` (`ZU_REFERENCE_DIR`), absent in standalone workspace.
  4. **Actual Local-Runtime Tests:** `LocalInferenceEngine` cold/warm smoke tests (`task-28714`) and live Playwright AI E2E (`09-ai-multi-agent-e2e.spec.ts`, `task-28730`).

---

## 2. Full System Regression (V2-07 Final Pass)

| Suite | Scope | Exact Result | Duration | Task ID |
| :--- | :--- | :--- | :---: | :---: |
| **Python AI Suite** | `ai-service` (`python -m pytest -q`) | **219 / 219 Selected Passed** (`2` deselected optional ref-asset) | `150.40 s` | `task-28719` |
| **Playwright AI E2E (`09`)** | `09-ai-multi-agent-e2e.spec.ts` (live `.NET` + `src.api` + Ollama `qwen3:4b-instruct`) | **3 / 3 Passed** (`0` failed, `0` skipped) | `3.3 m` | `task-28730` |
| **Backend (`dotnet test`)** | Full `ZU.IsoSystem.Api.Tests` suite | **761 / 761 Passed** (`0` failed, `0` skipped) | `4 m 21 s` | `task-28746` |
| **Frontend Build** | `cd frontend && npm run build` | **Passed** (`0` TS errors) | `8.98 s` | `task-28758` |
| **Frontend Lint** | `cd frontend && npm run lint` (`oxlint`) | **Passed** (`0` errors) | `< 1 s` | `task-28758` |
| **Frontend Vitest** | `cd frontend && npx vitest run` (`15` files) | **86 / 86 Passed** (`0` failed) | `38.05 s` | `task-28758` |
| **Playwright Non-AI (`01`–`08`, `10`–`14`)** | All non-AI V1 & V2 specs against isolated JSON storage | **22 / 22 Passed** (`0` failed, `0` skipped) | `5.1 m` | `task-28762` |
