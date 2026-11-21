# UAT Area B — Health Center Submission Workflow Validation

**Roles Under Test:** `ROLE_QUALITY_MANAGER` (`41082`) and `ROLE_HEALTH_CENTER_REP` (Assigned Candidates `46201`, `46202`)
**Verification Sources:** Playwright E2E spec [`07-health-center-submission-workflow.spec.ts`](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/07-health-center-submission-workflow.spec.ts), Vitest components [`HealthCenterRepSection.test.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/officers/__tests__/HealthCenterRepSection.test.tsx), [`SubmissionWorkflow.test.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/submissions/__tests__/SubmissionWorkflow.test.tsx), [`HealthCenterRequirementsGuide.test.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/submissions/__tests__/HealthCenterRequirementsGuide.test.tsx), and `.NET` authorization tests (`621/621`).

---

## B1. Representative Assignment & Role Isolation

1. **QM Assigns Rep 1 (`46201`) via UI (`07-health-center-submission-workflow.spec.ts:169-183`):**
   - Navigating to `[data-testid="nav-submission-officer-tab"]` opens `HealthCenterRepSection`.
   - Starting from `[data-testid="hc-rep-unassigned-state"]`, QM selects candidate `46201`, supplies a mandatory reason (short reasons validated in UI), submits assignment, and immediately sees `[data-testid="hc-rep-current-name"]` updated.
2. **Rep 1 Enters Isolated Portal Only (`07-health-center-submission-workflow.spec.ts:209-230`):**
   - Rep 1 logs in and lands exclusively in `[data-testid="hc-submissions-workspace"]`.
   - QM navigation items (`عمليات التدقيق / Audits`, `مسؤولو الجودة`) do not render in Rep 1's UI (`count == 0`).
   - Direct API probes using Rep 1 credentials to `GET /api/v1/audits` and `GET /api/v1/health-center-rep` are rejected with HTTP `403`.

---

## B2. Submission Lifecycle, Revision Loop & Evidence Promotion

1. **QM Creates Request & Rep 1 Prepares Draft + Rev 1 (`07-health-center-submission-workflow.spec.ts:185-251`):**
   - QM creates a submission request in `[data-testid="qm-submissions-view"]` (`POST /api/v1/submissions`, `200 OK`).
   - Rep 1 opens the package, enters an executive summary draft, saves (`تم حفظ المسودة بنجاح`), uploads clean PDF `hc-rev1-*.pdf`, and confirms final submission.
   - UI displays `[data-testid="hc-submission-locked-banner"]`, locking Rep 1 edits while QM reviews.
2. **QM Returns for Correction -> Rep 1 Views Feedback & Submits Rev 2 (`07-health-center-submission-workflow.spec.ts:253-295`):**
   - QM starts review, supplies mandatory return comment, and transitions package to `ReturnedForCorrection`.
   - Rep 1 logs in, observes `[data-testid="hc-return-comment-banner"]` showing the exact QM comment alongside immutable `[data-testid="submission-revision-1"]`, updates summary, uploads `hc-rev2-*.pdf`, and submits Revision 2 (`Resubmitted`).
   - Bilingual toggle (`English` -> `dir="ltr"` -> `العربية` -> `dir="rtl"`) verified inside Rep 1's portal (`Health Center Submission Officer Portal`).
3. **QM Accepts & Promotes Scanned Attachment Without Altering Audit Lifecycle (`07-health-center-submission-workflow.spec.ts:297-334`):**
   - QM accepts Revision 2 (`AcceptedForAuditReview`). Direct state verification confirms the open `HEALTH_CENTER` audit status and official report count remain completely unchanged by acceptance of the unit submission.
   - After authoritative scanner passes `hc-rev2-*.pdf`, QM clicks `ترحيل للأدلة الرسمية / Promote to Evidence` cleanly (`تم ترحيل المرفق بنجاح`).

---

## B3. Representative Replacement, Revocation & Stale JWT Termination

1. **Transactional Replacement of Rep 1 by Rep 2 (`07-health-center-submission-workflow.spec.ts:336-376`):**
   - QM replaces Rep 1 (`46201`) with Rep 2 (`46202`) in `HealthCenterRepSection`; assignment history panel displays both historical and current appointments.
   - Rep 1's previously captured JWT immediately receives HTTP `403` on `GET /api/v1/submissions`, and Rep 1 relogin fails with HTTP `401`.
   - Rep 2 (`46202`) logs in, views `hc-submissions-workspace`, and sees the active submission request intact.
2. **Revocation & Submission Record Preservation (`07-health-center-submission-workflow.spec.ts:378-400`):**
   - QM revokes Rep 2 with mandatory reason, returning `HealthCenterRepSection` to `[data-testid="hc-rep-unassigned-state"]`.
   - Rep 2's captured JWT immediately fails with HTTP `403`, while existing submission packages remain preserved and accessible to QM.
