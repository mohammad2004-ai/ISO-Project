# ZU-ISO-System — Remediation 01: Evidence Provenance & SHA-256 Integrity

**Remediation ID:** `AI-REMEDIATION-01`  
**Target Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `main`  
**Starting Commit:** `85c3f8b2eeac4c0da7664063b831dd2ca407186f`  
**Date:** `2026-11-19`

---

## 1. Executive Summary

A forensic review of the .NET-to-Python Multi-Agent System (MAS) integration revealed a critical evidence-provenance defect: document metadata (document code, title, category, version, revision reason, and validation notes) was serialized into the `text` field of `FastApiEvidencePayload`, and the Python ingestion pipeline fell back to `ev.text` whenever binary extraction returned zero locators (such as scanned/OCR-pending PDFs, unsupported formats, or failed extractions). Additionally, both the .NET payload builder and Python API permitted all-zero (`0000...0000`) or missing SHA-256 fingerprints to bypass integrity verification.

This remediation separates document metadata from actual evidence text across both systems, eliminates the `ev.text` fallback when `content_base64` is supplied, and enforces strict non-zero 64-character hexadecimal SHA-256 verification on all submitted file bytes and explicit text-only evidence.

---

## 2. Root Cause Analysis (Exact Paths & Line References)

1. **Metadata Conflation in .NET (`backend/ZU.IsoSystem.Api/Services/AiAnalysisService.cs`)**:
   - Lines `1940–1949` and `2064`: `BuildEvidencePayloadsAsync` constructed `metaSb` containing `DocumentCode`, `Title`, `Category`, `VersionNumber`, `RevisionReason`, and `ValidationNotes`, and assigned `metaSb.ToString().Trim()` to `FastApiEvidencePayload.Text` for all evidence items—including `MetadataOnly`, `Skipped` (SHA-256 mismatch), `Base64File` (PDF/DOCX), and oversized files.
   - Line `2006`: For `.txt`/`.md`/`.csv`/`.json` files, raw UTF-8 text was appended onto `metaSb`, mixing metadata and source content.
2. **Zero/Missing SHA-256 Bypass in .NET (`backend/ZU.IsoSystem.Api/Services/AiAnalysisService.cs`)**:
   - Line `1991`: `if (expectedSha.Length == 64 && !string.Equals(expectedSha, computedSha, ...))` skipped verification whenever `ver.Sha256Hash` was missing or malformed.
   - Lines `2035–2037`: Missing or invalid stored hashes were replaced with a fabricated zero placeholder (`new string('0', 64)`).
3. **Ingestion Fallback in Python MAS (`ai-service/src/api/server.py`)**:
   - Lines `482–485` (pre-remediation): In `_build_manifest_and_locators`, when `ev.content_base64 is not None` produced `extracted_locs == []` (e.g., `OCR_REQUIRED` scanned PDF or `EXTRACTION_FAILED`), execution fell through to `ev.text` and created `SourceLocator` entries from metadata.
   - Line `66`: `EvidenceInputPayload.sha256_hash` defaulted to `"0" * 64`.
   - Line `257`: `_decode_and_extract_evidence_bytes` explicitly bypassed SHA-256 verification when `expected_sha == ("0" * 64)` or `expected_sha` was empty.
   - Line `491`: Text-only evidence fabricated a replacement hash from `ev.document_id` when `ev.sha256_hash` was missing.

---

## 3. Before / After Data Flow

### Before
```text
.NET EvidenceVersion (metadata + file/OCR/mismatch)
  └─► FastApiEvidencePayload.Text = "[metadata] + optional text"
  └─► FastApiEvidencePayload.Sha256Hash = "0000...0000" (if missing)
        │
        ▼
Python _build_manifest_and_locators
  ├─► _decode_and_extract_evidence_bytes (skips SHA check if all-zero)
  │     └─► Scanned PDF -> [] locators
  └─► Falls back to ev.text (metadata!) -> creates SourceLocator -> CandidateRetriever -> Citation!
```

### After
```text
.NET BuildEvidencePayloadsAsync
  ├─► Invalid/missing/all-zero stored SHA OR SHA mismatch:
  │     └─► TransmissionMode = "Skipped", ContentBase64 = null, Text = "", Metadata = {...}
  ├─► Valid stored SHA + verified bytes:
  │     └─► ContentBase64 = base64(bytes), Text = "", Metadata = {...}, Sha256Hash = expectedSha
  └─► Explicit QM supplemental text / policy text:
        └─► Text = noteText, Sha256Hash = SHA256(UTF8(noteText)), ContentBase64 = null
        │
        ▼
Python _build_manifest_and_locators
  ├─► content_base64 != None:
  │     ├─► _validate_sha256_or_raise (rejects missing/malformed/all-zero/mismatch -> HTTP 422)
  │     ├─► OCR_REQUIRED -> locators = [] + OCR warning preserved
  │     └─► ALWAYS `continue` (zero fallback to ev.text or metadata)
  ├─► content_base64 == None & text.strip() != "":
  │     └─► _validate_sha256_or_raise + verify SHA256(UTF8(text)) -> HTTP 422 on mismatch
  └─► content_base64 == None & text.strip() == "" (MetadataOnly / Skipped):
        └─► Provenance DossierDocument (EXTRACTION_FAILED) + warning; ZERO SourceLocators
```

---

## 4. Files Changed

| File | Reason |
| :--- | :--- |
| `backend/ZU.IsoSystem.Api/Services/AiAnalysisService.cs` | Added `FastApiEvidenceMetadata` and `Metadata` property on `FastApiEvidencePayload`; added `IsValidSha256Hex`; separated metadata from `Text`; excluded unverified/zero-SHA/mismatched files from sending `content_base64` or `Text`. |
| `ai-service/src/api/server.py` | Added `metadata` field on `EvidenceInputPayload`; removed `"0"*64` default; added `_is_valid_sha256` and `_validate_sha256_or_raise`; enforced strict SHA-256 verification for both binary uploads and text-only evidence; eliminated fallback from `content_base64` to `ev.text`; preserved provenance-only records with zero `SourceLocator`s. |
| `ai-service/tests/test_evidence_provenance_and_integrity.py` | Added 10 regression tests covering scanned PDFs with metadata, SHA-256 mismatches, missing/malformed/all-zero SHA-256, metadata-only payloads not reaching `CandidateRetriever`, valid supplemental notes, and decoy filename/metadata exclusion. |
| `ai-service/tests/test_fastapi_service.py` | Updated two existing offline-fallback/session-persistence test payloads to include valid UTF-8 SHA-256 hashes for their text-only evidence. |
| `ai-service/tests/test_packaging_and_config.py` | Updated HTTP smoke test payload to supply the real SHA-256 hash of its text evidence instead of `"a" * 64`. |
| `ai-service/tests/test_multi_agent_integration_matrix.py` | Updated Level 2 and Level 3 integration test payloads to supply valid UTF-8 SHA-256 hashes for their text evidence. |
| `backend/ZU.IsoSystem.Api.Tests/Dev06AiMasIntegrationTests.cs` | Added `NetPayloadBuilder_SeparatesMetadataFromText_AndRejectsZeroOrMismatchedSha256` and `NetToPythonAiService_EndToEnd_ScannedPdfAndMetadataOnlyNeverBecomeVerifiedCitations`. |
| `docs/ai-remediation/AI-REMEDIATION-01-EVIDENCE-PROVENANCE.md` | Created this remediation report. |

---

## 5. Security Invariants Enforced

1. **Metadata-to-Citation Isolation**: Document code, title, category, filename, revision reason, and validation notes are stored in `metadata` and can never produce a `SourceLocator`, reach `CandidateRetriever`, or become a verified citation.
2. **No Fallback on Failed/OCR Extraction**: When `content_base64` is supplied, `_build_manifest_and_locators` uses only locators genuinely extracted from those bytes and never falls back to `ev.text`.
3. **Zero-Placeholder Prohibition**: `"0" * 64` is rejected by both `.NET` (`IsValidSha256Hex`) and `Python` (`_validate_sha256_or_raise`).
4. **Strict Fingerprint Verification**: Both uploaded file bytes and explicit text-only evidence (e.g., Quality Manager supplemental notes) must carry a valid 64-character hex SHA-256 matching their UTF-8/binary content; otherwise HTTP `422` is raised in Python and content is skipped in `.NET`.
5. **Advisory-Only Governance Preserved**: All findings remain `advisory_only=true` / `PROPOSED_BY_SYSTEM`; `ROLE_QUALITY_MANAGER` retains exclusive decision authority.

---

## 6. Regression Tests Added

- **Python (`ai-service/tests/test_evidence_provenance_and_integrity.py`)**:
  - `test_scanned_pdf_with_metadata_produces_no_locators_and_preserves_ocr_warning`
  - `test_sha256_mismatch_rejected_for_bytes_and_text_with_no_locators`
  - `test_missing_malformed_and_zero_sha256_rejected_for_bytes_and_text` (5 parameterized invalid hashes: `""`, `"   "`, `"0"*64`, `"abc123"`, `"z"*64`)
  - `test_metadata_only_payload_produces_no_locators_and_never_reaches_candidate_retriever`
  - `test_valid_text_only_supplemental_evidence_produces_locators`
  - `test_valid_pdf_and_docx_extract_real_content_without_metadata_pollution`
- **.NET (`backend/ZU.IsoSystem.Api.Tests/Dev06AiMasIntegrationTests.cs`)**:
  - `NetPayloadBuilder_SeparatesMetadataFromText_AndRejectsZeroOrMismatchedSha256`
  - `NetToPythonAiService_EndToEnd_ScannedPdfAndMetadataOnlyNeverBecomeVerifiedCitations`

---

## 7. Exact Test Commands & Actual Results

- **Python Provenance Regression Suite**:
  ```powershell
  Set-Location ai-service
  & "C:\Users\moham\Desktop\رر\.venv\Scripts\python.exe" -m pytest tests\test_evidence_provenance_and_integrity.py
  ```
  Result: **10 passed** in 3.53s.

- **Python Core, Service, Packaging & Multi-Agent Suites**:
  ```powershell
  & "C:\Users\moham\Desktop\رر\.venv\Scripts\python.exe" -m pytest tests\test_evidence_provenance_and_integrity.py tests\test_fastapi_service.py tests\test_critic_feedback_and_reliability.py tests\test_packaging_and_config.py tests\test_startup_imports.py tests\test_agents_individual_matrix.py tests\test_multi_agent_integration_matrix.py tests\test_arabic_normalization.py tests\test_declarative_registry.py tests\test_hasher.py tests\test_ledger_tampering.py tests\test_storage.py tests\test_exporters.py
  ```
  Result: **71 passed, 1 skipped, 1 failed** (`test_streamlit_apptest_run` timed out at Streamlit's 3s threshold under heavy batch load; re-running `pytest tests\test_startup_imports.py` standalone passed **5/5**).

- **.NET AI Integration Suite**:
  ```powershell
  dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --filter "FullyQualifiedName~Dev06AiMasIntegrationTests"
  ```
  Result: **9 passed, 0 failed, 0 skipped** in 18s.

- **Full .NET Backend Suite**:
  ```powershell
  dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj
  ```
  Result: **560 passed, 0 failed, 0 skipped** in 2 m 5 s.

---

## 8. Failed, Skipped, or Unavailable Tests

- **Skipped**: `test_level3_qwen3_4b_live_synthetic_health_center_multi_agent_e2e` (in `test_multi_agent_integration_matrix.py`) was skipped because local Ollama (`127.0.0.1:11434` / `qwen3:4b-instruct`) was offline during test execution.
- **Transient Load Timeout**: `test_streamlit_apptest_run` timed out at 3s when run inside the 73-test batch, and passed 5/5 when run in `pytest tests\test_startup_imports.py`.
- **External Reference-Asset Tests (Not Run)**: Legacy tests in `test_docx_parser.py`, `test_pdf_parser.py`, `test_dossier_scanner.py`, and `test_ocr_classifier.py` requiring external private files in `LAST DRAFTقوائم الفحص` (`ZU_REFERENCE_DIR`) were not included in the automated pass because private university documents are intentionally excluded from Git.

---

## 9. Remaining Limitations

- Live LLM inference tests require an active loopback Ollama daemon with the target model pulled.
- Scanned PDFs remain marked `OCR_REQUIRED` and require external OCR preprocessing or Quality Manager supplemental notes with valid SHA-256 before text citations can be generated.

---

## 10. Commit & GitHub Confirmation

- **Repository:** `https://github.com/mohammad2004-ai/ISO-Project.git`
- **Branch:** `main`
- **Commit Message:** `fix(ai-service): enforce evidence provenance and hash integrity`
- **Commit SHA & Push Status:** Confirmed on `origin/main` after validation.

---

## 11. `secrete/` Directory Confirmation

Explicit confirmation: the `secrete/` directory was **never inspected, read, modified, copied, staged, uploaded, renamed, or deleted**, and remains completely untouched on disk and excluded via `.gitignore`.

---

## 12. Remediation 01.1 — Test Portability & Stability

**Baseline Commit:** `40612ce916bee14d49292fc5b9b9eb06a4734e38`

### 12.1 Issues Addressed

1. **Machine-Specific Python Path in `.NET` E2E Tests**:
   `backend/ZU.IsoSystem.Api.Tests/Dev06AiMasIntegrationTests.cs` previously contained a developer-specific fallback path (`C:\Users\moham\Desktop\رر\.venv\Scripts\python.exe`) in `LivePythonSubprocess_HealthReadiness_And_AnalyzeAudit_DegradedNoInference_PersistsStructuredHistory` and `NetToPythonAiService_EndToEnd_ScannedPdfAndMetadataOnlyNeverBecomeVerifiedCitations`.
2. **Transient Streamlit AppTest Timeout Under Batch Load**:
   `ai-service/tests/test_startup_imports.py::test_streamlit_apptest_run` called `at.run()` with Streamlit's 3-second default timeout, causing a transient timeout during the 73-test batch run despite passing standalone.

### 12.2 Corrections Implemented

- **Deterministic Python Interpreter Resolution (`ResolvePythonInterpreter`)**:
  1. Checks `ZU_AI_PYTHON_EXE` environment variable first. If supplied, validates that the file exists and passes dependency probing (`import fastapi, langgraph, pymupdf, docx`), failing immediately via `Assert.Fail(...)` with a clear diagnostic if invalid (never silently falling back).
  2. Checks repository-relative virtual environments: `ai-service/.venv/Scripts/python.exe` and `ai-service/.venv/bin/python`.
  3. Probes `PATH` candidates (`python`, `python3`, and `py -3` on Windows) for an interpreter with required `ai-service` dependencies.
  4. Validates the resolved interpreter before launching `src.api`, keeping `WorkingDirectory` at `ai-service/` and preserving all isolated environment variables, loopback binding, temporary SQLite DB, readiness probe, timeout, and process cleanup.
  5. Because `xunit` `2.9.3` (without `SkippableFact` or new NuGet dependencies) does not support native runtime dynamic skipping, missing or invalid Python configuration fails explicitly with setup instructions (`Set ZU_AI_PYTHON_EXE or create 'ai-service/.venv' and install 'ai-service/requirements.txt'`).
- **Streamlit AppTest Timeout (`ai-service/tests/test_startup_imports.py`)**:
  Updated `at.run()` to `at.run(timeout=15.0)` while preserving `assert len(at.exception) == 0`.

### 12.3 Exact Files Changed

- `backend/ZU.IsoSystem.Api.Tests/Dev06AiMasIntegrationTests.cs`
- `ai-service/tests/test_startup_imports.py`
- `docs/ai-remediation/AI-REMEDIATION-01-EVIDENCE-PROVENANCE.md`

### 12.4 Validation Commands & Observed Outcomes

- **.NET AI Integration Tests** (with `ZU_AI_PYTHON_EXE` configured):
  ```powershell
  dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --filter "FullyQualifiedName~Dev06AiMasIntegrationTests"
  ```
  Result: **9 passed, 0 failed, 0 skipped** (18s).
- **.NET Invalid `ZU_AI_PYTHON_EXE` Diagnostic Check**:
  ```powershell
  $env:ZU_AI_PYTHON_EXE = "C:\nonexistent\python.exe"
  dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~NetToPythonAiService_EndToEnd_ScannedPdfAndMetadataOnlyNeverBecomeVerifiedCitations"
  ```
  Result: **1 failed** (expected explicit diagnostic: `Configured ZU_AI_PYTHON_EXE='C:\nonexistent\python.exe' does not point to an existing executable (working directory: '...\ai-service').`).
- **Full .NET Backend Suite** (with `ZU_AI_PYTHON_EXE` configured):
  ```powershell
  dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj
  ```
  Result: **560 passed, 0 failed, 0 skipped** (1m 26s).
- **Full Python Batch Run** (from `ai-service`):
  ```powershell
  pytest tests/test_evidence_provenance_and_integrity.py tests/test_fastapi_service.py tests/test_critic_feedback_and_reliability.py tests/test_packaging_and_config.py tests/test_startup_imports.py tests/test_agents_individual_matrix.py tests/test_multi_agent_integration_matrix.py tests/test_arabic_normalization.py tests/test_declarative_registry.py tests/test_hasher.py tests/test_ledger_tampering.py tests/test_storage.py tests/test_exporters.py
  ```
  Result: **72 passed, 1 skipped** in 38.28s. `test_streamlit_apptest_run` **PASSED** inside the full batch. Only `test_level3_qwen3_4b_live_synthetic_health_center_multi_agent_e2e` was skipped because local Ollama was offline.
- **Standalone Python Startup Suite**:
  ```powershell
  pytest tests/test_startup_imports.py
  ```
  Result: **5 passed, 0 failed, 0 skipped** in 4.23s.

### 12.5 Follow-Up Commit

- **Commit Message:** `test(ai-service): stabilize provenance integration checks`
- **Branch:** `main` (`origin/main`)
- **Commit SHA:** Recorded on `origin/main` as the direct child of `40612ce916bee14d49292fc5b9b9eb06a4734e38`.

