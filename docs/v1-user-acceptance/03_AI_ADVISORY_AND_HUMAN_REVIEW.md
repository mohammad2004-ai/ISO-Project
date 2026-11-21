# UAT Area C — AI Advisory & Human Review Validation (C1 Disabled & C2 Enabled)

**Verification Sources:** Playwright E2E spec [`09-ai-multi-agent-e2e.spec.ts`](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/09-ai-multi-agent-e2e.spec.ts) (Tests 1, 2, and 3), local Release verification (`rem07_release_and_profiling.py`), Python offline suite (`217 passed`), Python live Ollama suite (`2 passed`), `.NET` [`PhysicalEvidenceAiIngestionTests.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/PhysicalEvidenceAiIngestionTests.cs), and Vitest [`V1WorkflowAndAi.test.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/V1WorkflowAndAi.test.tsx).

---

## C1. AI Disabled / Unavailable Mode Verification

1. **Production Safe Default (`rem07_release_and_profiling.py`):**
   - Booting the published `.NET` Release binary with default [`appsettings.Production.json`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/appsettings.Production.json) (`AiServiceSettings.Enabled=false`) returns HTTP `200` on AI status probe with `operationalState: "DISABLED"` and `enabled: false` (`prod_fail_closed_checks` passed in Release check).
2. **Live Browser UI Resilience Under Disabled AI State (`09-ai-multi-agent-e2e.spec.ts:550-581`):**
   - When `/api/v1/audits/{id}/ai-status` reports `isOnline: false`, `operationalState: "DISABLED"`, [`AiReviewPanelModal`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AiReviewPanelModal.tsx) clearly displays `خدمة AI غير متصلة — يمكنك متابعة المراجعة والتدقيق يدوياً` (`State: DISABLED`) and disables the `Run Advisory Analysis` trigger button.
   - Closing the modal and opening `EvidenceWorkspaceModal` on the same audit confirms normal manual evidence upload, mapping, review, and workflow transitions proceed completely unaffected.
   - Complemented by Vitest unit coverage in `V1WorkflowAndAi.test.tsx` (`AiReviewPanelModal degrades gracefully when local AI service is offline`).

---

## C2. AI Enabled Mode Verification (Live 4-Tier Multi-Agent Pipeline + Ollama `qwen3:4b-instruct`)

1. **Explicit QM Trigger & Zero Supplemental Text (`09-ai-multi-agent-e2e.spec.ts:238-262, 412-432`):**
   - AI analysis never executes implicitly on page load; it requires QM opening `AiReviewPanelModal`, seeing `State: READY`, and clicking `تشغيل التحليل الاستشاري / Run Advisory Analysis`.
   - Browser request payload verified in both PDF (Test 1) and DOCX (Test 2) E2E tests to send empty `SupplementalEvidenceText`, forcing extraction strictly from the uploaded `.bin` physical evidence files.
2. **Physical PDF & DOCX Extraction Provenance (`.bin` -> `Base64File`):**
   - [`EvidenceVersionMetadataResolver`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/EvidenceVersionMetadataResolver.cs) validates original filenames, extension-to-MIME rules, magic bytes, and both `sha256` and `sourceSha256` digests independently (`621/621` `.NET` suite).
   - **Test 1 (PDF):** Extracts physical `.pdf` stored as `.bin`, transmits `Base64File`, yields `executionStatus: "COMPLETED_WITH_LLM"`, `usedLlmInference: true`, Critic `APPROVED`, `pageNumber: 1`, matching `originalFilename` and SHA-256, containing exact token `PHYSICAL-PDF-GROUNDING-PROOF-*`.
   - **Test 2 (DOCX Table Cell):** Extracts physical `.docx` table stored as `.bin`, transmits `Base64File`, yields Critic `APPROVED` without retry loops (`REJECTED_UNGROUNDED_CITATION` absent from traces), and cites exact table coordinates `tableIndex: 0`, `rowIndex: 1`, `cellIndex: 1`, containing `PHYSICAL-DOCX-TABLE-CELL-PROOF-*`.
   - **Release Live Verification (`rem07_release_and_profiling.py`):** Confirms identical `COMPLETED_WITH_LLM`, PDF (`pageNumber: 1, paragraphIndex: 0`), DOCX (`tableIndex: 0, rowIndex: 1, cellIndex: 1`), `Critic: APPROVED`, and `40.89s` wall latency on the published Release binary.
3. **Non-Extractable Format Non-Fabrication (`09-ai-multi-agent-e2e.spec.ts:465-525`):**
   - Uploading valid `.jpg` evidence (`hc-photo-evidence-*.jpg`) transmits strictly as `MetadataOnly` (`evaluatedEvidenceVersions[].transmissionMode === "MetadataOnly"`), renders explicit extraction warning in `AiReviewPanelModal` naming `.jpg`, and produces zero locators referencing the `.jpg` version.
4. **Multi-Agent Traceability & Human-in-the-Loop Governance (`09-ai-multi-agent-e2e.spec.ts:296-387, 527-547`):**
   - `Agent Traces` toggle displays multi-agent execution sequence (`APPLICABILITY_GOVERNANCE`, `EVIDENCE_ANALYSIS`, `COMPLIANCE_GAP`, `VERIFICATION_CRITIC`, `FINALIZATION_PERSISTENCE`) with model attribution and execution timings.
   - AI outputs remain `advisoryOnly: true`: `audits.json` remains in `EvidenceCollection` and `audit_findings.json` remains `0` across AI execution.
   - `Reject` requires non-empty rejection reason (`Confirm Reject` button disabled while blank); `Override` requires non-empty rationale (`Save Override` disabled while blank); `EditAndAccept` records edited summary while preserving immutable original `aiSummaryAr`.
   - All decisions persist to `ai_draft_review_decisions.json` across modal close and full browser reload.
5. **Closed Audit Read-Only Lock (`09-ai-multi-agent-e2e.spec.ts:624-652`):**
   - Opening `AiReviewPanelModal` on a `Closed` audit renders `عملية التدقيق مغلقة رسمياً (Closed)` and disables `Run Advisory Analysis` as well as QM draft decision buttons.
