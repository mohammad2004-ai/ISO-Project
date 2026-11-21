# Remediation 07 — Physical Evidence Content Ingestion & AI Grounding: Executive Summary & Verdict

- **Verification Date:** 2026-11-21
- **Baseline Commit:** `9b75db5d5d8b28fa5a780c5825c2a92eaa753023` (`main`)
- **Environment Scope:** **LOCAL ONLY** (isolated `%TEMP%` Native JSON roots, evidence directories, SQLite test databases, and local loopback Ollama `qwen3:4b-instruct`; zero remote university hosts touched)
- **Overall Verdict:** **`PASS — ALL 18 ACCEPTANCE GATES SATISFIED`**
- **Actual Future University Deployment / Remote Host Smoke Test:** **`OUT OF SCOPE / NOT ATTEMPTED IN THIS LOCAL REMEDIATION`**

---

## 1. Distinction Between Baseline & Remediation 07 Verification

| Milestone | What Was Proven | Condition / Difference |
|---|---|---|
| **Baseline Commit (`9b75db5d`)** | Live 4-tier React -> .NET -> FastAPI -> LangGraph -> Ollama `qwen3:4b-instruct` -> Native JSON QM decision persistence (`17/17` Playwright, `610/610` .NET). | Physical `.bin` files were classified `MetadataOnly` because `AiAdvisoryService` read `.bin` from `StoragePath`; Playwright `09` supplied `SupplementalEvidenceText` (`Utf8Text`) for live LLM grounding. |
| **Remediation 07 (Current)** | **Physical uploaded PDF and DOCX files stored opaquely as `.bin`** are resolved via server-validated metadata (`EvidenceVersionMetadataResolver`), hash-verified and signature-verified on read, transmitted via `Base64File`, parsed into grounded `SourceLocator`s by FastAPI (`parse_pdf_file` / `parse_docx_file`), retrieved by `CandidateRetriever`, reasoned over by `qwen3:4b-instruct`, verified by `VerificationCriticAgent` (`APPROVED`), and persisted to Native JSON across reloads. | Executed with **empty `SupplementalEvidenceText` (`""`)** across both Playwright E2E (`18/18` in `7.1m`) and local Release verification (`37.99s`). |

---

## 2. Key Technical Outcomes

1. **Opaque `.bin` Storage Design Preserved:** `EvidenceService.UploadVersionAsync` continues writing `{unitId:N}/{year}/{versionId:N}.bin`. No schema migration or storage naming change was needed.
2. **Centralized Fail-Closed Metadata Resolution (`EvidenceVersionMetadataResolver.cs`):** Resolves `sanitizedOriginalFileName`, `detectedMime`, and `sha256` from persisted validation metadata; enforces extension ↔ MIME consistency, missing/corrupt metadata fail-closed behavior, magic-byte re-verification, double SHA-256 checking, and cancellation propagation.
3. **Format Capabilities & Honest Boundaries:**
   - **PDF (`application/pdf`):** Supported (`Base64File`) via `parse_pdf_file`; scanned/blank PDFs still report `OCR_REQUIRED` without fabrication.
   - **DOCX (`application/vnd.openxmlformats-officedocument.wordprocessingml.document`):** Supported (`Base64File`) via `parse_docx_file` with exact `(table_index, row_index, cell_index)` provenance (`evidence_agent.py` updated to preserve `(row_index, cell_index)` in citation deduplication).
   - **XLSX, PNG, JPG/JPEG:** Accepted on upload, strictly `MetadataOnly` in AI payloads with explicit non-extractable notices (no OCR or spreadsheet parser claimed).
4. **V1 Governance & Production Config Intact:** `ROLE_QUALITY_MANAGER` sole V1 operational role, `HEALTH_CENTER` sole pilot unit, strictly `advisoryOnly=true` / `ProposedByAi`, `appsettings.Production.json` defaults (`Enabled: false`, `BaseUrl: ""`) unmodified, and zero `secrete/` files or real institutional data used.

---

## 3. Verification Suite Summary

| Tier / Suite | Command / Harness | Observed Result |
|---|---|---|
| **.NET 10 Full Suite** | `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj` (`ZU_AI_PYTHON_EXE` set) | **`Passed: 619, Failed: 0, Skipped: 0`** (`1m 46s`; includes all 610 baseline + 9 `PhysicalEvidenceAiIngestionTests`) |
| **Python Offline Suite** | `pytest -v` in `ai-service/` | **`206 passed, 9 failed, 3 skipped`** (`82.87s`; all 9 failures are absent external `LAST DRAFTقوائم الفحص` fixture paths) |
| **Python Live Ollama** | `run_live_ollama_pytest.py` (`qwen3:4b-instruct`) | **`2 passed, 13 deselected`** (`87.11s`) |
| **Frontend Suite** | `npm test`, `npm run build`, `npm run lint` | Vitest **`81 passed` (`13` files, `34.45s`)**, Vite build **`11.06s`**, `oxlint` **`0 errors`** (`44 warnings`) |
| **Playwright 4-Tier E2E** | `run_live_4tier_e2e.py` (specs `01`–`09`, live Ollama `qwen3:4b-instruct`) | **`18 passed, 0 failed, 0 skipped`** (`7.1m`; spec `09` PDF `2.1m` + DOCX `1.2m` with zero supplemental text) |
| **Local Release Verification** | `dotnet publish -c Release` + `rem07_release_and_profiling.py` | **Pass** — fail-closed JWT & `DISABLED` default AI verified; live `.bin` PDF & DOCX `COMPLETED_WITH_LLM` / `APPROVED` in **`37.99s`** |

---

## 4. Document Index

- [`01_ROOT_CAUSE_AND_BACKEND_FIX.md`](./01_ROOT_CAUSE_AND_BACKEND_FIX.md) — Opaque `.bin` mismatch root cause, `EvidenceVersionMetadataResolver`, `AiAnalysisService` & `SubmissionService` changes.
- [`02_EVIDENCE_METADATA_AND_SECURITY_VALIDATION.md`](./02_EVIDENCE_METADATA_AND_SECURITY_VALIDATION.md) — Upload vs extraction format allowlists, fail-closed checks, hashing, and governance gates.
- [`03_PDF_DOCX_EXTRACTION_AND_PROVENANCE.md`](./03_PDF_DOCX_EXTRACTION_AND_PROVENANCE.md) — FastAPI PDF/DOCX extraction, table-cell `(row_index, cell_index)` provenance, `OCR_REQUIRED`, and Critic checks.
- [`04_LIVE_FOUR_TIER_PHYSICAL_EVIDENCE_E2E.md`](./04_LIVE_FOUR_TIER_PHYSICAL_EVIDENCE_E2E.md) — Live UI E2E scenarios for physical PDF and DOCX with empty `SupplementalEvidenceText`, reload persistence, and Local Release parity.
- [`05_TEST_MATRIX_AND_PROFILING.md`](./05_TEST_MATRIX_AND_PROFILING.md) — Complete 10-stage local Release profiling breakdown and full test matrix.
