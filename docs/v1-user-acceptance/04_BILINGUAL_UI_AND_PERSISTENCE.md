# UAT Areas D & E — Bilingual UI (Arabic RTL / English LTR) & Cross-Restart Persistence

**Verification Sources:** Playwright E2E specs [`01`](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/01-auth-and-governance.spec.ts), [`04`](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/04-rtl-ltr-visual.spec.ts), [`05`](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/05-restart-persistence.spec.ts), [`06`](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/06-official-checklist-and-report-alignment.spec.ts), [`07`](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/07-health-center-submission-workflow.spec.ts), [`09`](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/09-ai-multi-agent-e2e.spec.ts), orchestrated with a real `.NET` process termination & cold restart in `run_live_4tier_e2e.py`.

---

## UAT Area D — Bilingual UI & Visual Usability (RTL & LTR)

1. **Dual-Direction Switching (`dir="rtl"` / `dir="ltr"`):**
   - Default authenticated interface initializes in Arabic (`dir="rtl"`).
   - Language switcher (`تبديل اللغة / Toggle Language` for QM in Spec `04`; `English / العربية` inside `HealthCenterSubmissionsWorkspace` in Spec `07`) toggles `document.documentElement.dir` symmetrically between `"rtl"` and `"ltr"` and switches UI chrome, labels, status badges, and report headers accurately (`04-rtl-ltr-visual.spec.ts:32-78`, `07-health-center-submission-workflow.spec.ts:288-293`).
2. **All Navigation Tabs Checked at `desktop-1440` (`1440x900`) & `laptop-1024` (`1024x768`):**
   - Tested all 6 primary QM workspace views in both Arabic RTL and English LTR:
     1. `Dashboard` (`لوحة تحكم`)
     2. `Audits` (`عمليات التدقيق`)
     3. `Standards` (`المعايير القياسية`)
     4. `Policies` (`السياسات`)
     5. `Health Center Submission Officer` (`المكلّف برفع تقارير المركز الصحي`)
     6. `Units` (`الهيكل المؤسسي`)
   - Every view and viewport passed `document.documentElement.scrollWidth <= window.innerWidth + 2` (zero horizontal overflow) with zero console errors, zero uncaught page errors, and zero unexpected HTTP 5xx/404 responses (`04-rtl-ltr-visual.spec.ts:36-80`).
3. **Interactive Modals & Technical Identifiers (`dir="ltr"`):**
   - `AuditReportModal` supports `AR`, `EN`, and `Bilingual` preview toggles and maintains readable alignment for 10 report sections (`03`, `06`).
   - `AiReviewPanelModal` isolates technical metadata (`State: READY`, `State: DISABLED`, SHA-256 hashes, file names, trace IDs) cleanly inside `dir="ltr"` monospace elements without breaking surrounding RTL Arabic prose (`AiReviewPanelModal.tsx:249, 322, 345-349`).
4. **Empty, Loading, Error & Disabled States:**
   - Honest empty catalog message for `ISO_21001_2025` (`0` requirements, disabled `Ratify Catalog`).
   - Loading guard on Dashboard Urgent Review click (`disabled` + `Loading / جاري التحميل`) preventing duplicate fetches (`08-urgent-review-workflow.spec.ts:81-98`).
   - Empty rationale guard disabling `Confirm Reject` and `Save Override` until user supplies justification (`09-ai-multi-agent-e2e.spec.ts:325-329, 530-535`).
   - Disabled `Finalize Official Report` while authorization gate is pending (`03-health-center-full-workflow-and-scanner.spec.ts:522`).

---

## UAT Area E — Persistence & Cross-Restart Recovery

1. **In-Session Page Reload & Re-Navigation Persistence:**
   - Logged-in QM session persists across browser reload (`01-auth-and-governance.spec.ts:60-61`).
   - Created audits, scope snapshots (`audit_scope_snapshots`), AI run provenance (`ai_analysis_runs`, `ai_analysis_run_evidence_versions`), immutable `aiSummaryAr`, grounded PDF locators, `EditAndAccept` wording, and QM decision history (`ai_draft_review_decisions`) remain intact after closing modals, reloading the browser, switching tabs, and reopening (`09-ai-multi-agent-e2e.spec.ts:356-385`).
2. **Genuine Backend Process Termination & Cold Restart (`PID 6444 -> 41076`):**
   - During the live 4-tier Playwright run (`run_live_4tier_e2e.py`), after specs `01` through `04` completed, the `.NET` API server process (`PID 6444`) was terminated cleanly via `kill_tree` and a brand-new `.NET` process (`PID 41076`) was cold-started against the same isolated `%TEMP%` Native JSON root and opaque `.bin` evidence store.
   - `05-restart-persistence.spec.ts` immediately logged in against the newly restarted backend process (`PID 41076`) and confirmed persistence of:
     - Closed audit status (`Closed`) and final compliance rating (`Compliant`)
     - Finalized official report (`Finalized SHA-256` present, finalization button locked)
     - Security-scanned `Passed` evidence, `Sufficient` evaluation, and binary `%PDF-` file stream on disk (`/api/v1/evidence/versions/{v1Id}/download`)
     - Sequential CAP state (`Closed`, step `#5 · ActionVerifiedAndClosed`)
     - Scope SHA-256 snapshot and Policy `v2.0` audit link
     - Preserved historical Quality Officer records
