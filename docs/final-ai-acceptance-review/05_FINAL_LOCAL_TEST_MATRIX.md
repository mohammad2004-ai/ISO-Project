# Final Local Test Matrix & Release Verification Report — Remediation 08

- **Execution Date:** 2026-11-21
- **Execution Mode:** **LOCAL ONLY** (isolated `%TEMP%` Native JSON stores, evidence directories, SQLite test DBs, and loopback Ollama `qwen3:4b-instruct`; zero remote university hosts touched)

---

## 1. Complete 10-Suite Local Verification Matrix

| # | Suite | Exact Command / Harness | Observed Result |
|---|---|---|---|
| **1** | **New Hash-Resolution Regression Tests** | `$env:ZU_AI_PYTHON_EXE="...\python.exe"; dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --filter "FullyQualifiedName~PhysicalEvidenceAiIngestionTests"` | **`Passed: 11, Failed: 0, Skipped: 0, Total: 11`** (`9.66s`) |
| **2** | **Full `.NET` Test Suite** | `$env:ZU_AI_PYTHON_EXE="...\python.exe"; dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj` | **`Passed: 621, Failed: 0, Skipped: 0, Total: 621`** (`2m 34s`) |
| **3** | **Python Multi-Agent Regression Suite** | `python.exe -m pytest -v tests/test_multi_agent_runtime_verification.py` (in `ai-service/`) | **`11 passed`** (`4.91s`) |
| **4** | **Python Full Offline Suite** | `python.exe -m pytest -v` (in `ai-service/`) | **`206 passed, 3 skipped, 9 failed`** (`99.75s`) — see exact breakdown below |
| **5** | **Python Live Ollama Tests** | `run_live_ollama_pytest.py` (`test_level3_qwen3_4b_live_synthetic_health_center_multi_agent_e2e` & `test_langgraph_real_ollama_integration_contract`) | **`2 passed, 13 deselected`** (`98.68s`) |
| **6** | **React Vitest Suite** | `npm test` in `frontend/` | **`13 test files passed, 81 passed`** (`10.82s`) |
| **7** | **React Production Build** | `npm run build` (`tsc -b && vite build`) in `frontend/` | **`2060 modules transformed, built in 1.17s`** (`exit 0`) |
| **8** | **Frontend Lint** | `npm run lint` (`oxlint`) in `frontend/` | **`0 errors, 44 warnings`** (`203ms` on `53` files, `exit 0`) |
| **9** | **Full Playwright E2E Suite (9 Specs)** | `run_live_4tier_e2e.py` (live Ollama `qwen3:4b-instruct` + FastAPI + `.NET` API + Vite UI) | **`18 passed, 0 failed, 0 skipped`** (`6.3m`; Spec `09` PDF `1.2m` + DOCX `1.1m`) |
| **10** | **Local `.NET` Release & Physical PDF/DOCX Verification** | `rem07_release_and_profiling.py` (`dotnet publish -c Release` + fail-closed checks + live `.bin` PDF/DOCX run) | **Pass** (`publish 11.24s`, live `ai-analyze` **`34,098.31 ms` (`34.10s`)**, `COMPLETED_WITH_LLM`, Critic `APPROVED`) |

### Breakdown of Suite #4 (Python Offline Suite `206 passed, 3 skipped, 9 failed`)

- **All 9 Failures (Pre-Existing External Confidential Fixture Dependency):** Every failure is an explicit assertion requiring the external, gitignored institutional dossier directory `ai-service/LAST DRAFTقوائم الفحص` (`test_end_to_end_audit_pipeline`, `test_procurement_checklist_docx`, `test_it_college_populated_checklist_docx`, `test_dossier_scan_reference_directory`, `test_langgraph_end_to_end_audit_with_reference_dossier`, `test_multi_agent_end_to_end_audit_execution`, `test_searchable_pdf_classification`, `test_searchable_pdf_parsing`, `test_internal_manual_pdf_parsing`).
- **All 3 Skips:**
  1. `test_langgraph_real_ollama_integration_contract` (Ollama intentionally offline during offline pass — **executed and passed** in Suite #5).
  2. `test_level3_qwen3_4b_live_synthetic_health_center_multi_agent_e2e` (Ollama intentionally offline during offline pass — **executed and passed** in Suite #5).
  3. `test_scanned_pdf_graceful_handling` (external institutional scanned PDF not present in repository).

---

## 2. Local Release Build & Live `.bin` Physical Evidence Verification (Suite #10 Details)

1. **`dotnet publish -c Release` & Static Assets:** Published cleanly in `11.24s`; verified `frontend/dist` bundle files (`favicon.svg`, `index.html`, `assets/index-B54FNlbo.css`, `assets/index-BBvQh3Tp.js`).
2. **Fail-Closed `ASPNETCORE_ENVIRONMENT=Production` Probes:**
   - Missing `JWT_SECRET_KEY`: terminated fail-closed (non-zero exit code `3762504530`).
   - Untrusted `Host: evil.example.com`: rejected with HTTP `400`.
   - Default `AiServiceSettings`: returned HTTP `200` with `operationalState = "DISABLED"` and `enabled = false` (`appsettings.Production.json` defaults intact).
3. **Live `.bin` Physical PDF & DOCX Run (`COMPLETED_WITH_LLM`, Zero `SupplementalEvidenceText`):**
   - **PDF (`rem07_rel_evidence.pdf`, `1,660` bytes -> `.bin`):** `TransmissionMode = "Base64File"`, SHA-256 `5daab4bd0991a7ff4e6e477e115577979478b38b708dbde8b5f437a612a80ae1`, locator `(pageNumber=1, paragraphIndex=0)`.
   - **DOCX (`rem07_rel_table.docx`, `1,711` bytes -> `.bin`):** `TransmissionMode = "Base64File"`, SHA-256 `8553138feae20427a012b8642a362257213060c3b7829ef6773526ab92d6d296`, table locator `(tableIndex=0, rowIndex=1, cellIndex=1)`.
   - **Critic Verdict:** `APPROVED`; `extraction_warnings = []`.
   - **Observed Stage Timings:**
     - Upload & `.bin` storage: PDF `314.91 ms`, DOCX `200.03 ms` (`514.94 ms` total).
     - `.NET` metadata/read/hash/Base64 payload prep: PDF `5.641 ms`, DOCX `1.085 ms`.
     - Python FastAPI PDF/DOCX extraction: `33.73 ms`.
     - Agent timings: `APPLICABILITY_GOVERNANCE` `0.03 ms`, `EVIDENCE_ANALYSIS` `1,026.95 ms`, `COMPLIANCE_GAP` (`qwen3:4b-instruct`) `32,393.72 ms`, `VERIFICATION_CRITIC` `1.4 ms`, `FINALIZATION_PERSISTENCE` `0.31 ms` (HTTP/JSON persistence roundtrip overhead `635.75 ms`).
     - Total `POST /api/v1/audits/{id}/ai-analyze` wall time: **`34,098.31 ms` (`34.10s`)**.
