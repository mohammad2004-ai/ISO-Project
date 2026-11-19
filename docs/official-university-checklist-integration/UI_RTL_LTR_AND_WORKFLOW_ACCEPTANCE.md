# UI Arabic RTL / English LTR & Workflow Acceptance Report (DEV-07)

**Frontend Build & Static Verification:**
- `npx tsc -b --noEmit`: **0 errors**
- `npm run lint` (`oxlint`, 40 files): **0 errors** (30 pre-existing/advisory React hook warnings)
- `npm run build` (`vite v8.3.5`): **Succeeded cleanly**
- `Vitest`: **9 test files, 60 / 60 tests passed**

---

## 1. UI Components Added & Extended

| Component | Path | Capability |
|---|---|---|
| Checklist Workspace Modal | [AuditChecklistModal.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AuditChecklistModal.tsx) | Displays all 13 domains (`A01`–`A09` Shared, `H01`–`H04` Health Center), 31 questions, 36 evidence slots, completeness counters, Current Audit Authorization Gate panel, and read-only Historical HC Baseline drawer (`TOP-0563`, `TOP-0365`, etc.). |
| Question Card | [ChecklistQuestionCard.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/ChecklistQuestionCard.tsx) | Enforces `NotAssessed` / `مطابق` / `غير مطابق` (zero `NotApplicable` option), observation input, finding creation/CAP navigation, and linked evidence slots. |
| Evidence Slot Card | [ChecklistEvidenceSlotCard.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/ChecklistEvidenceSlotCard.tsx) | Manages slot condition (`NotSubmitted`..`Verified`), auditor note, linking/unlinking uploaded `evidence_versions`. |
| Official Report Modal | [AuditReportModal.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AuditReportModal.tsx) | Remediated Section 5 NC-only view, Section 6 Observations, inline QM Section 7 standalone recommendation builder, Section 8 5-tier scale (`ممتاز`..`ضعيف`), Section 10 book signatory roles, collapsible 13/31 `ChecklistAppendix`, PDF/DOCX export buttons. |
| Findings & CAP Modal | [AuditFindingsCapModal.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AuditFindingsCapModal.tsx) | Supports optional `checklistQuestionId` alongside nullable `isoRequirementId`, displaying linked checklist question code badges on findings. |
| Standards Catalog Viewer | [StandardsCatalogView.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/standards/StandardsCatalogView.tsx) | Added read-only Zarqa Official Book Checklist Catalog panel showing 13 domains / 31 questions / 36 evidence items distinctly from ISO normative clauses. |
| Audits Action Table | [QualityManagerAuditList.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/QualityManagerAuditList.tsx) | Added `Checklist` (`قائمة التحقق`) action trigger and `data-audit-id` row attribute. |

---

## 2. Playwright Live Chromium Acceptance (`13 / 13` Passed)

Executed against live React/Vite (`5174`) → ASP.NET Core 10 (`5299`) → PostgreSQL 18.6 (`55436`):

- `01-auth-and-governance.spec.ts`: **5/5 passed** (login, reload persistence, non-QM `403` guard, Quality Officer remove/appoint handover, non-pilot unit `403`).
- `02-standards-and-scope.spec.ts`: **3/3 passed** (ISO 21001 honest empty state, PENDING decree rejection, scope snapshot SHA-256).
- `03-health-center-full-workflow-and-scanner.spec.ts`: **1/1 passed** (`Draft` → `Ready` → `EvidenceCollection` → fail-closed scanner → sequential CAP ledger → policies → finalized PDF/DOCX report → `Closed`).
- `04-rtl-ltr-visual.spec.ts`: **2/2 passed** (`desktop-1440` and `laptop-1024`, full RTL Arabic & LTR English switch, zero document horizontal overflow).
  - *Visual Inspection Observation:* Inspected `rtl-audits-desktop-1440.png` and `ltr-standards-desktop-1440.png`. In Arabic RTL at `1440px`, the 6 action buttons in the Audits table row (`قائمة التحقق`, `النطاق`, `AI استشاري`, `الملاحظات و CAP`, etc.) stay inside the table's `overflow-x-auto` container with zero page-level overflow (`04-rtl-ltr-visual.spec.ts` passed).
- `06-official-checklist-and-report-alignment.spec.ts`: **1/1 passed** (verified `A01`..`A09` + `H01`..`H04`, absence of `NotApplicable`, Historical Baseline `TOP-0365` & `TOP-0563`, `400` rejection of `TOP-0365` at Authorization Gate, valid `ZU-PRG-E2E-*` acceptance, `A01-Q01 = مطابق` saved as `1 / 31`, Section 5 `0 NCs` despite logged Observation, standalone Section 7 recommendation added with `0` NCs, `مقبول` 5-tier grade + `ممثل الجهة` signatory + `ChecklistAppendix` rendered, live `.pdf` and `.docx` downloads succeeded cleanly).
- `05-restart-persistence.spec.ts`: **1/1 passed** (executed after killing and restarting the ASP.NET Core API process against the same PostgreSQL `55436` database).

