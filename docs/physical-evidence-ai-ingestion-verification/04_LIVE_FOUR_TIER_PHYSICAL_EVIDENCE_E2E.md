# Live 4-Tier Physical Evidence Ingestion E2E Verification

- **Spec File:** [`e2e/tests/09-ai-multi-agent-e2e.spec.ts`](../../e2e/tests/09-ai-multi-agent-e2e.spec.ts)
- **Test Helpers:** [`e2e/helpers/fixtures.ts`](../../e2e/helpers/fixtures.ts) (`createSearchableArabicPdfBuffer`, `createMinimalDocxWithTableBuffer`)
- **Stack Under Test:** React (`Vite`) -> `.NET 10` (`ZU.IsoSystem.Api`, Native JSON) -> Python `FastAPI` -> `LangGraph` -> Local Ollama (`qwen3:4b-instruct`)

---

## 1. Scenario A: Physical Searchable PDF Upload (`.bin`) -> Live Ollama -> Reload Persistence

1. **Setup & Upload via Real React UI:**
   - Schedules a disposable `HEALTH_CENTER` audit on the synthetic standard `E2E_SYNTH_2026`, ratifies scope (`SYNTH-REQ-01` Applicable, `SYNTH-REQ-02` NotApplicable), transitions to `EvidenceCollection`.
   - Generates a synthetic searchable Arabic + ASCII PDF (`hc-ai-evidence-<runTag>.pdf`) embedding `"متطلب اختباري اصطناعي أول للتغطية بالأدلة معتمد في المركز الصحي"` and unique token `"PHYSICAL-PDF-GROUNDING-PROOF-<runTag>"` via a `/ToUnicode` CMap.
   - Uploads the PDF through `#evidence-file-input` in `EvidenceWorkspaceModal` and runs `simulateAuthoritativeScannerPassed`.
   - Asserts in Native JSON `evidence_versions.json` and `evidence_requirement_mappings.json` that `lifecycleStatus == "Active"`, `fileSecurityScanStatus == "Passed"`, `storagePath` ends with `.bin`, and mapping `isActive == true`.

2. **Live Analysis With Zero Supplemental Text:**
   - Verifies `State: READY` in `AiReviewPanelModal`.
   - Asserts the supplemental textarea is empty (`""`) and asserts on the captured `POST /api/v1/audits/{id}/ai-analyze` request JSON that `supplementalEvidenceText` is empty.
   - Verifies response (`HTTP 200`):
     - `advisoryOnly === true`, `usedLlmInference === true`, `degradedMode === false`, `executionStatus === "COMPLETED_WITH_LLM"`
     - `evaluatedEvidenceVersions` contains the uploaded version with `originalFileName === "hc-ai-evidence-<runTag>.pdf"`, `transmissionMode === "Base64File"`, matching `sha256Hash`
     - `extractionWarnings` contains zero `.bin` warnings
     - `drafts[0].criticVerdict === "APPROVED"`
     - `drafts[0].matchedLocators` includes `documentId == versionId`, `originalFilename == "hc-ai-evidence-<runTag>.pdf"`, matching `fileHashSha256`, `pageNumber == 1`, and `verbatimText` containing `"PHYSICAL-PDF-GROUNDING-PROOF-<runTag>"`

3. **Governance, Sequential QM Decisions & Reload Persistence:**
   - Confirms `0` formal `audit_findings` auto-created and audit status remains `EvidenceCollection`.
   - Exercises sequential `Reject` (confirming mandatory reason button guard) -> `EditAndAccept` with edited summary and rationale.
   - Reloads the browser page, re-opens the AI Review Panel, and confirms `EditedAndAccepted`, edited summary, rationale, rendered grounded PDF citation (`hc-ai-evidence-<runTag>.pdf` and `PHYSICAL-PDF-GROUNDING-PROOF-<runTag>`), immutable `aiSummaryAr`, `ai_draft_review_decisions` entries, and unchanged `.bin` evidence hash.

---

## 2. Scenario B: Physical DOCX Table-Cell Upload (`.bin`) -> Live 4-Tier Provenance

1. **Setup & Upload via Real React UI:**
   - Uploads synthetic OpenXML `.docx` (`hc-table-evidence-<runTag>.docx`) containing a 2x2 `<w:tbl>` whose cell `(tableIndex=0, rowIndex=1, cellIndex=1)` contains the Arabic requirement text and `"PHYSICAL-DOCX-TABLE-CELL-PROOF-<runTag>"`.
   - Confirms `.bin` physical storage on disk, `Passed` scan status, and `Active` mapping.

2. **Live Analysis & Table Coordinate Assertions:**
   - Executes live AI analysis with empty `SupplementalEvidenceText`.
   - Verifies `HTTP 200`, `COMPLETED_WITH_LLM`, `Base64File` transmission for `hc-table-evidence-<runTag>.docx`, and zero `.bin` warnings.
   - Verifies `drafts[0].matchedLocators` carries `originalFilename == "hc-table-evidence-<runTag>.docx"`, matching `fileHashSha256`, `tableIndex === 0`, `rowIndex === 1`, `cellIndex === 1`, and `verbatimText` containing `"PHYSICAL-DOCX-TABLE-CELL-PROOF-<runTag>"`.
   - Verifies `drafts[0].criticVerdict === "APPROVED"` with zero `REJECTED_UNGROUNDED_CITATION` entries in `agentTraces`.

---

## 3. Local Release Parity Verification (Published Build)

- Executed `rem07_release_and_profiling.py` against `dotnet publish -c Release` (`ZU.IsoSystem.Api.dll`) under `ASPNETCORE_ENVIRONMENT=Production` on local loopback (`Host: iso.zu.edu.jo`) with both physical PDF (`rem07_rel_evidence.pdf`, `sha256: 5daab4bd0991a7ff4e6e477e115577979478b38b708dbde8b5f437a612a80ae1`) and physical DOCX (`rem07_rel_table.docx`, `sha256: 44eef5f791a6291fd73ae82de43275cf0a72b2d9969126d94efcb3453479d8b2`) stored in `.bin` files.
- Verified `COMPLETED_WITH_LLM`, `usedLlmInference=true`, `extractionWarnings=[]`, `criticVerdict="APPROVED"`, and both physical locators extracted and grounded cleanly without supplemental text.
- Fail-closed production checks verified: missing `JWT_SECRET_KEY` exits non-zero (`3762504530`), untrusted `Host` returns `400`, default `appsettings.Production.json` keeps `AiServiceSettings.Enabled=false` (`operationalState="DISABLED"`).
- Actual remote university host deployment/smoke testing remains out of scope for this local remediation.
