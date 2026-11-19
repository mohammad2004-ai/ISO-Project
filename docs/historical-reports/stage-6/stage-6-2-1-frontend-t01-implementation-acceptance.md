# Stage 6.2.1 — Frontend T-01 Promotion Workflow Implementation Acceptance Report

**Project:** Zarqa University ISO System (`ZU-ISO-System`)  
**Stage:** 6.2.1 — Frontend T-01 Promotion Workflow Implementation  
**Status:** COMPLETE & VERIFIED  
**Date:** 2026-10-31  

---

## 1. Executive Summary

In accordance with the accepted **Stage 6.2.0 Architecture & Readiness Review**, Stage 6.2.1 implements the frontend promotion workflow for transition **`T-01` (`Draft` ➔ `Ready`)**.

This transition is strictly reserved for the Quality Manager (`ROLE_QUALITY_MANAGER`) and adheres to all institutional governance, technical idempotency, and UI invariants. Transitions `T-02` through `T-10` remain explicitly disabled on both the backend and frontend.

All changes were confined strictly to the **6 authorized files**. Zero backend code was altered, zero database migrations or schema alterations were performed, zero operational data was modified, and zero Git commands were executed.

---

## 2. Authorized Scope & Modified Files

| # | File Path | Type | Role in Stage 6.2.1 |
|---|---|---|---|
| 1 | [`frontend/src/types/api.ts`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/types/api.ts) | Modified | Added `TransitionAuditRequest` (`toStatus`, `reason?`, `idempotencyKey`). |
| 2 | [`frontend/src/services/api.ts`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/services/api.ts) | Modified | Added `transitionAudit(auditId, request)` sending `POST /api/v1/audits/{id}/transitions` with `Idempotency-Key` header and structured error extraction (`status`, `errorCode`). |
| 3 | [`frontend/src/components/modals/PromoteAuditModal.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/modals/PromoteAuditModal.tsx) | New | Standalone two-step modal for T-01 promotion with lead auditor validation, trimmed reason validation (5–500 chars), live counter, reference copy, idempotency preservation, and localized error handling. |
| 4 | [`frontend/src/components/audits/QualityManagerAuditList.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/QualityManagerAuditList.tsx) | Modified | Added `isQualityManager` and `onPromoteAudit` props; conditionally renders the "اعتماد الجاهزية" (Promote) action button only when `isQualityManager && a.currentStatus === 'Draft'`. |
| 5 | [`frontend/src/App.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/App.tsx) | Modified | Added `auditToPromote` state, derived `isQualityManager` from authenticated roles, wired `onPromoteAudit` and `PromoteAuditModal`, and implemented authoritative timeline & list synchronization via `handlePromoteSuccess`. |
| 6 | [`frontend/src/components/modals/PromoteAuditModal.test.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/modals/PromoteAuditModal.test.tsx) | New | 12 automated unit and integration tests covering role visibility, modal steps, lead auditor guards, reason validation, idempotency retry reuse, duplicate submit prevention, and specific backend error code translations. |

> [!IMPORTANT]
> **Strict Isolation Confirmation:**  
> - Backend files modified: **0**  
> - Database schema changes / migrations: **0**  
> - Operational database changes (`zu_iso_db`): **0**  
> - Git commands executed: **0**

---

## 3. Detailed Implementation Walkthrough

### 3.1 Role & Status Visibility (`QualityManagerAuditList.tsx`)
The action button "اعتماد الجاهزية" (Promote Readiness) is rendered exclusively in the actions column when both conditions are satisfied:
1. `isQualityManager === true` (derived in `App.tsx` via `currentUser?.roles.includes('ROLE_QUALITY_MANAGER') ?? false`).
2. `audit.currentStatus === 'Draft'`.

For all other statuses (`Ready`, `EvidenceCollection`, `Assessment`, etc.) or for users with different roles (e.g. Lead Auditor, Quality Officer), the button is completely absent from the UI. Transitions `T-02` through `T-10` have zero actionable buttons or menu entries.

### 3.2 Two-Step Promotion Modal (`PromoteAuditModal.tsx`)

#### Step 1: Precondition Check & Justification Input
- **Audit Reference Context:** Displays organizational unit name (`nameAr` / `nameEn`), unit code, ISO standard, audit cycle code, planned dates, and current status badge (`Draft`).
- **Prerequisite Validation (Lead Auditor):** Proactively checks `audit.leadAuditorUserId`. If absent, an amber alert notifies the user that a Lead Auditor must be assigned first, and the "المتابعة للمراجعة" (Proceed to Review) button is disabled, avoiding unnecessary 400 network roundtrips.
- **Reason / Justification Validation:**
  - Enforces minimum 5 characters and maximum 500 characters after whitespace trimming.
  - Live character counter with visual feedback (`0 / 500`).
  - Whitespace-only strings are rejected as invalid.
- **Copy Audit Reference:** Quick-copy icon button to copy the audit cycle and unit code to clipboard.

#### Step 2: Governance Review & Final Confirmation
- **Read-Only Summary:** Displays the target transition (`Draft` ➔ `Ready`), organizational unit, ISO standard, assigned Lead Auditor, and the exact justification entered in Step 1.
- **Reason Preservation:** The "رجوع للتعديل" (Back to Edit) button returns to Step 1 while preserving the user's entered text intact.
- **Submission Protection:**
  - The confirm button ("تأكيد اعتماد الجاهزية") enters a disabled loading state (`جاري الاعتماد...`) with an animated spinner.
  - Duplicate clicks are ignored while `submitting` is true.
  - The modal cannot be dismissed via Esc or backdrop clicks during submission.

### 3.3 Technical Idempotency & Error Handling (`services/api.ts`)
- **Key Generation:** A unique idempotency key is generated when the modal opens using `crypto.randomUUID()` (with a cryptographically sound fallback) prefixed with `T01_<auditId>_`.
- **Retry Preservation:** If a network failure occurs or a transient error is returned, the **exact same key** is retained across subsequent retry clicks of that attempt. This enables the backend idempotency engine to either complete the operation or return the replayed outcome without generating a `409 IDEMPOTENCY_KEY_PAYLOAD_MISMATCH`.
- **Dual-Layer Transmission:** Sent both in the JSON payload body (`idempotencyKey`) and via the HTTP header (`Idempotency-Key`).
- **Localized Error Code Mapping:**
  - `400 LEAD_AUDITOR_REQUIRED`: "لا يمكن ترقية التدقيق إلى Ready دون تعيين مدقق رئيس نشط أولاً."
  - `400 TRANSITION_PRECONDITIONS_NOT_MET`: "لم يتم استيفاء الشروط المسبقة للاعتماد."
  - `403 FORBIDDEN_TRANSITION_ROLE`: "ليس لديك الصلاحية لاعتماد جاهزية هذا التدقيق (يتطلب مدير الجودة)."
  - `404 AUDIT_NOT_FOUND`: "لم يتم العثور على سجل التدقيق المطلوب."
  - `409 INVALID_STATUS_TRANSITION`: "تعارض في حالة التدقيق الحالية."
  - `409 TRANSITION_DISABLED`: "عملية الانتقال المطلوبة غير مفعلة حالياً في النظام."
  - `409 IDEMPOTENCY_KEY_PAYLOAD_MISMATCH`: "تعارض في مفتاح العملية: المفتاح مستخدم مسبقاً بمعاملات غير متطابقة."
  - Network Failure: "تعذر الاتصال بالخادم. يرجى التحقق من اتصال الإنترنت والمحاولة مجدداً."

### 3.4 Authoritative Timeline Synchronization (`App.tsx`)
When the promotion succeeds, `handlePromoteSuccess(updatedDetail: AuditDetail)` performs authoritative state updates:
1. **Audits List Update:** Replaces the target item in the `audits` state with the updated status (`currentStatus = 'Ready'`).
2. **Selected Timeline Update:** If the audit details drawer is open for this audit (`selectedAuditDetail?.id === updatedDetail.id`), the state is directly replaced with `updatedDetail`. Because `updatedDetail.transitions` contains the database-persisted transition records returned by the backend, the timeline renders **100% authoritative database history** with zero synthetic or optimistic items.
3. **Active Details Synchronization:** Synchronizes `activeDetailsAudit` so that header badges and metadata reflect the new status immediately.
4. **Background Refresh:** Triggers a silent `fetchAudits()` to reconcile any concurrent changes without interrupting the user.

---

## 4. Automated Test Verification Results

### 4.1 Vitest Test Suite Output
The test suite was executed via `npm run test` (`vitest run --config vitest.config.ts`):

```text
 RUN  v5.0.5 C:/Users/moham/Desktop/ISO Frontend/frontend

 ✓ src/components/modals/RemoveOfficerModal.test.tsx (10 tests) 533ms
 ✓ src/AppOfficersWorkflow.test.tsx (4 tests) 690ms
 ✓ src/components/modals/PromoteAuditModal.test.tsx (12 tests) 773ms

 Test Files  3 passed (3)
      Tests  26 passed (26)
   Start at  13:00:13
   Duration  2.24s (environment 48%, tests 34%, import 9%, setup 6%, transform 3%)
```

### 4.2 Test Coverage Details for `PromoteAuditModal.test.tsx`

| # | Test Title | Invariant Tested | Result |
|---|---|---|---|
| 1 | `Does not render when isOpen is false or audit is null` | Modal closed & null guard | Passed |
| 2 | `Opens in Step 1 and displays complete audit details and status flow` | Step 1 data rendering, badges, status transition arrow | Passed |
| 3 | `Validates reason field: disables Proceed when empty, whitespace-only, or < 5 characters` | Trimmed reason validation (5–500 chars), live counter | Passed |
| 4 | `Guards against missing Lead Auditor: displays prerequisite warning and disables Proceed button` | Lead auditor precondition alert & button lock | Passed |
| 5 | `Transitions to Step 2 for decision review without making any API call` | Zero API calls before Step 2 final confirmation | Passed |
| 6 | `Preserves the entered reason when returning from Step 2 to Step 1` | Reason state preservation on "Back to Edit" | Passed |
| 7 | `Sends exact T-01 payload (toStatus="Ready", reason, idempotencyKey) on confirm` | Exact API payload & parameters | Passed |
| 8 | `Uses the exact same idempotency key across retries of the same attempt after failure` | Idempotency key preservation across retry attempts | Passed |
| 9 | `Prevents duplicate submissions and displays loading spinner while submitting` | Double-submit lock & spinner | Passed |
| 10 | `Displays specific translated error messages for 400, 403, and 409 backend responses` | Specific translation of backend error codes | Passed |
| 11 | `Displays specific message for 409 IDEMPOTENCY_KEY_PAYLOAD_MISMATCH` | Idempotency payload mismatch translation | Passed |
| 12 | `Renders Promote button ONLY for Quality Manager and when currentStatus === "Draft"` | Visibility restriction to QM role and Draft status | Passed |

---

## 5. Production Build Verification

Executed `npm run build` (`tsc -b && vite build`):

```text
> frontend@0.0.0 build
> tsc -b && vite build

vite v8.3.5 building client environment for production...
transforming...
✓ 2037 modules transformed.
rendering chunks...
computing gzip size...
dist/index.html                   0.97 kB │ gzip:   0.57 kB
dist/assets/index-BV4F7jO7.css   48.15 kB │ gzip:   9.05 kB
dist/assets/index-CgVtATuZ.js   365.18 kB │ gzip: 100.39 kB

✓ built in 556ms
```
- **TypeScript Compilation:** 0 errors, 0 warnings.
- **Vite Bundle:** Successful production build in 556ms.

---

## 6. Strict Compliance Invariant Checklist

| Invariant | Requirement | Status | Evidence |
|---|---|---|---|
| **Scope Boundary** | Modify only 6 specified files | Verified | Only the 6 authorized frontend files were touched. |
| **Backend Integrity** | Zero backend changes | Verified | `backend/` codebase completely untouched. |
| **Database Integrity** | Zero schema or migration changes | Verified | Zero EF migrations, zero SQL scripts executed. |
| **Operational Data** | `zu_iso_db` untouched | Verified | Operational database untouched; tests ran against mocks. |
| **Git Safety** | Zero Git commands executed | Verified | Zero `git` commands executed across the entire workflow. |
| **Lifecycle Containment** | T-02..T-10 disabled | Verified | Only T-01 is exposed or implemented. |
| **Role Invariant** | Exclusive to `ROLE_QUALITY_MANAGER` | Verified | Enforced via `isQualityManager` derived from validated JWT roles. |
| **Authoritative State** | No synthetic timeline entries | Verified | State updated strictly from backend `AuditDetailDto` response. |

---

## 7. Conclusion

Stage 6.2.1 is **fully implemented, tested, and verified**.  
The frontend T-01 promotion workflow adheres strictly to all institutional rules, UX specifications, and technical standards.

Awaiting user approval before proceeding to any subsequent stage (e.g. Stage 6.2.2 Final Verification or Stage 6.3).

