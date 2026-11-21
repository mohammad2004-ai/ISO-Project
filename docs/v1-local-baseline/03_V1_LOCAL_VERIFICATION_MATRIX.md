# V1 Local Verification Matrix — Remediation 09

- **Verification Date:** 2026-11-21
- **Python Environment:** `Python 3.11.9` (`C:\Users\moham\Desktop\رر\.venv\Scripts\python.exe`), `pytest 9.2.0`
- **Execution Mode:** **LOCAL ONLY** (isolated `tmp_path` / `%TEMP%` Native JSON stores, SQLite test DBs, and loopback Ollama `qwen3:4b-instruct`; zero remote university hosts touched)

---

## 1. Before vs. After Python Offline Suite Comparison

| Metric | Before Remediation 09 (Commit `68ab8778`) | After Remediation 09 |
|---|---|---|
| **Command** | `pytest -v` in `ai-service/` | `pytest -v` in `ai-service/` |
| **Collected / Selected** | `218` items | `221` collected, **`2` deselected** (`@pytest.mark.external_fixtures`), **`219` selected** |
| **Passed** | `206` | **`217`** (`+11`: 9 fixed external-folder failures + `test_scanned_pdf_graceful_handling` now active + `test_external_fixture_resolver_opt_in_and_structure_validation`) |
| **Failed** | `9` (missing `LAST DRAFTقوائم الفحص`) | **`0`** |
| **Skipped** | `3` (2 offline Ollama + 1 absent external scanned PDF) | **`2`** (strictly the 2 live Ollama probes because Ollama is stopped during offline run) |
| **Not Executed / Deselected** | `0` | **`2`** (`test_external_reference_dossier_corpus_inventory`, `test_external_calibration_scanned_pdf_corpus` deselected cleanly by `-m "not external_fixtures"`) |
| **Duration** | `99.75s` | **`91.44s`** (`exit 0`) |

---

## 2. Full Local Verification Matrix Across All Tiers

| # | Suite | Exact Command / Harness | Passed | Failed | Skipped | Deselected / Not Executed | Duration / Notes |
|---|---|---|---|---|---|---|---|
| **1** | **Targeted Remediated Python Modules** | `pytest -v tests/test_ocr_classifier.py tests/test_pdf_parser.py tests/test_docx_parser.py tests/test_dossier_scanner.py tests/test_audit_pipeline.py tests/test_langgraph_multi_agent.py tests/test_multi_agent_system.py tests/test_external_reference_corpus.py` | **29** | **0** | **1** (offline Ollama) | **2** (`external_fixtures`) | **`30.88s`** (`exit 0`) |
| **2** | **Full Default Python Offline Suite** | `pytest -v` in `ai-service/` | **217** | **0** | **2** (offline Ollama) | **2** (`external_fixtures`) | **`91.44s`** (`exit 0`) |
| **3a** | **External Fixture Tests (Opt-In Unset)** | `pytest -v -m external_fixtures` (no `ZU_EXTERNAL_FIXTURES_ENABLED`) | **0** | **0** | **2** (explicit opt-in skip) | **219** | **`1.69s`** (`exit 0`) |
| **3b** | **External Fixture Tests (Enabled, Dir Absent)** | `ZU_EXTERNAL_FIXTURES_ENABLED=true pytest -v -m external_fixtures` | **0** | **0** | **2** (explicit missing-dir skip) | **219** | **`1.63s`** (`exit 0`) |
| **3c** | **External Fixture Tests (Valid Mounted Corpus)** | Opt-in external institutional directory | **0** | **0** | **0** | **Not executed (blocked: optional external institutional corpus absent in repo)** | Documented activation via `ZU_EXTERNAL_FIXTURES_ENABLED=true` + `ZU_REFERENCE_DIR` / `ZU_CALIBRATION_DIR` |
| **4** | **Python Multi-Agent, Provenance & Extraction Regressions** | `pytest -v tests/test_multi_agent_runtime_verification.py tests/test_evidence_provenance_and_integrity.py tests/test_extraction_governance.py` | **31** | **0** | **0** | **0** | **`8.03s`** (`exit 0`) |
| **5** | **Python Live Ollama Tests (`qwen3:4b-instruct`)** | `run_live_ollama_pytest.py` | **2** | **0** | **0** | **13** | **`93.17s`** (`exit 0`) |
| **6** | **Full `.NET 10` Test Suite (incl. `PhysicalEvidenceAiIngestionTests`)** | `$env:ZU_AI_PYTHON_EXE="...\python.exe"; dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj` | **621** | **0** | **0** | **0** | **`1m 52s`** (`exit 0`) |
| **7** | **Frontend Vitest Suite** | `npm test` (`vitest run`) in `frontend/` | **81** (13 files) | **0** | **0** | **0** | **`55.09s`** (`exit 0`) |
| **8** | **Frontend Production Build** | `npm run build` (`tsc -b && vite build`) | Pass (`2060` modules) | — | — | — | **`2.41s`** (`exit 0`) |
| **9** | **Frontend Lint** | `npm run lint` (`oxlint`, 53 files, 116 rules) | Pass (`0` errors, `44` warnings) | — | — | — | **`265ms`** (`exit 0`) |
| **10** | **Playwright 4-Tier E2E Suite (Specs 01–09)** | `run_live_4tier_e2e.py` (Ollama `qwen3:4b-instruct` + FastAPI + `.NET` + Vite) | **18** | **0** | **0** | **0** | **`5.8m`** (`exit 0`) |
| **11** | **Isolated Local `.NET` Release Build & Physical PDF/DOCX Live Run** | `rem07_release_and_profiling.py` (`dotnet publish -c Release` + Production fail-closed checks + `.bin` PDF/DOCX live analyze) | Pass | — | — | — | Publish **`14.38s`**; `ai-analyze` **`36,118.21 ms`** (`COMPLETED_WITH_LLM`, Critic `APPROVED`) |

---

## 3. Exact Classification of Skipped / Non-Executed Items

- **No silent passes remain:** `test_ignore_office_lock_file` and `test_scanned_pdf_graceful_handling` now fail if their synthetic fixture file is missing instead of silently skipping or succeeding as a no-op.
- **Offline Ollama skips (`2` in default offline suite):** Explicitly covered and verified in Suite #5 (`run_live_ollama_pytest.py`: `2 passed`).
- **External corpus probes (`2` deselected by default):** Explicitly gated by `@pytest.mark.external_fixtures` and verified to skip transparently when absent/disabled; cannot run on live institutional documents without an explicitly mounted `ZU_REFERENCE_DIR` / `ZU_CALIBRATION_DIR`.
