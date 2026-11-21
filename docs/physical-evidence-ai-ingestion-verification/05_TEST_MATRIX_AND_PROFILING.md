# Full Local Test Matrix & 10-Stage Profiling Report — Remediation 07

- **Verification Date:** 2026-11-21
- **Model & Runtime:** Local Ollama `qwen3:4b-instruct` (`ZU_LLM_TIMEOUT=120`, `ZU_ANALYSIS_TIMEOUT_SECONDS=240`)

---

## 1. Complete Local Verification Matrix

| Suite | Command | Exact Result Summary | Notes |
|---|---|---|---|
| **.NET 10 Full Suite** | `$env:ZU_AI_PYTHON_EXE="...\python.exe"; dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj` | **`Passed: 619, Failed: 0, Skipped: 0, Total: 619`** (`1m 46s`) | Includes all 610 existing tests plus 9 new tests in `PhysicalEvidenceAiIngestionTests.cs` covering all Section 6 matrix rows + live FastAPI PDF/DOCX extraction. |
| **Python Offline Suite** | `pytest -v` in `ai-service/` | **`206 passed, 9 failed, 3 skipped`** (`82.87s`) | All 9 failures are pre-existing tests requiring the absent external `ai-service/LAST DRAFTقوائم الفحص` fixture directory; all multi-agent, ingestion, governance, and 2 new Rem-07 provenance/table-cell tests passed. |
| **Python Live Ollama Tests** | `run_live_ollama_pytest.py` (`test_level3_qwen3_4b...` + `test_langgraph_real_ollama...`) | **`2 passed, 13 deselected`** (`87.11s`) | Real local Ollama `qwen3:4b-instruct` inference verified. |
| **Frontend Unit & Build** | `npm test`, `npm run build`, `npm run lint` | Vitest: **`13 test files passed, 81 passed`** (`34.45s`); Vite build: **`built in 11.06s`**; `oxlint`: **`0 errors`**, `44 warnings` (`200ms`) | Bundle artifacts: `index.html`, `favicon.svg`, `assets/index-B54FNlbo.css`, `assets/index-BBvQh3Tp.js`. |
| **Playwright Full 9-Spec E2E** | `run_live_4tier_e2e.py` (specs `01`–`09`, live stack + Ollama) | **`18 passed, 0 failed, 0 skipped`** (`7.1m`) | Includes updated `09-ai-multi-agent-e2e.spec.ts` Test 17 (`2.1m` physical `.bin` PDF) and Test 18 (`1.2m` physical `.bin` DOCX table cell), both with empty `SupplementalEvidenceText`. |
| **Local Release Verification** | `dotnet publish -c Release` + `rem07_release_and_profiling.py` | **Pass** (`publish 2.32s`, live analyze `37.99s`) | Executed under `ASPNETCORE_ENVIRONMENT=Production` in isolated `%TEMP%` workspace. Remote university host not accessed. |

---

## 2. 10-Stage Profiling Results (Local Release Build + Live Ollama `qwen3:4b-instruct`)

Captured during the isolated Local Release verification run (`rem07_release_and_profiling.py` in `%TEMP%`) using a newly uploaded searchable PDF (`1,660` bytes -> `.bin`) and a table-cell DOCX (`1,711` bytes -> `.bin`) attached to the same audit run with zero `SupplementalEvidenceText`:

| Stage | Component & Operation | Measured Duration |
|---|---|---|
| **1. File upload & storage** | `.NET` `EvidenceService.UploadVersionAsync` (`FileValidator`, `.bin` write, JSON persistence) | **PDF:** `364.62 ms` / **DOCX:** `253.73 ms` (**Combined:** `618.35 ms`) |
| **2. Evidence payload metadata resolution** | `.NET` `EvidenceVersionMetadataResolver.Resolve` | **PDF:** `2.090 ms` / **DOCX:** `0.057 ms` |
| **3. Physical file storage read** | `.NET` `_storage.OpenReadAsync` bounded `80 KiB` chunked stream read of `.bin` | **PDF:** `2.821 ms` / **DOCX:** `0.796 ms` |
| **4. Hash & signature verification** | `.NET` `SHA256.HashData` compare + `HasValidFileSignature` | **PDF:** `0.462 ms` / **DOCX:** `0.019 ms` |
| **5. Base64 encoding** | `.NET` `Convert.ToBase64String` | **PDF:** `0.620 ms` / **DOCX:** `0.012 ms` |
| **6. FastAPI ingestion/parser** | Python `_build_manifest_and_locators` (`base64` decode, SHA-256 verify, `parse_pdf_file` + `parse_docx_file`) | **`26.17 ms`** (PDF + DOCX combined) |
| **7. Candidate retrieval** | `EvidenceAnalysisCitationAgent` + `CandidateRetriever` (`RapidFuzz`) | **`1,038.60 ms`** |
| **8. Compliance LLM inference** | `ComplianceGapAnalysisAgent` -> Ollama `qwen3:4b-instruct` CPU inference | **`36,286.91 ms`** (**`95.51%`** of `ai-analyze` wall time) |
| **9. Critic verification** | `VerificationCriticAgent.evaluate_proposal` | **`0.59 ms`** (`APPROVED`) |
| **10. Final persistence & HTTP round-trip** | `FINALIZATION_PERSISTENCE` node (`0.15 ms`) + `.NET` Native JSON `AiAnalysisRuns` / `AiFindingDrafts` / `AiAgentTraces` commit & HTTP overhead (`633.07 ms`) | **`633.22 ms`** |
| **Total `POST /api/v1/audits/{id}/ai-analyze` Wall Time** | Complete end-to-end 4-tier physical `.bin` PDF+DOCX live analysis | **`37,993.03 ms` (`37.99s`)** |

---

## 3. Resource Governance & Limitations

1. **Bounded Streaming & Memory Safety:** Physical `.bin` streams continue reading through a fixed `81,920`-byte buffer enforcing both `MaxEvidencePayloadBytes` and `MaxCumulativeEvidenceBytes` before array materialization and immediately honouring `CancellationToken` (`OperationCanceledException` cancels cleanly before any HTTP payload is transmitted).
2. **Dominant Bottleneck Remains Local CPU LLM Inference:** Stages 1–6 (physical upload, metadata resolution, `.bin` disk read, hashing, Base64 encoding, and Python PDF/DOCX extraction) account for **`< 1%`** (`33.8 ms` during analyze) of total `ai-analyze` latency, while local CPU Ollama inference dominates (`95.51%`).
3. **Known Scope Limits (Unchanged by Design):**
   - Scanned/image-only PDFs return `OCR_REQUIRED` (no active OCR engine).
   - `.xlsx` and image formats remain `MetadataOnly`.
   - External university host deployment and live host smoke tests were not executed (local-only remediation).
