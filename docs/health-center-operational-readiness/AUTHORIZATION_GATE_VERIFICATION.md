# Authorization & Historical Gate Verification (Workstream C)

**Phase:** DEV-08 — Health Center Operational Readiness & Authorization Gate  
**Status:** Enforced across UI, API (`AuditAuthorizationGatePolicy`), Application Services, and PostgreSQL 18.6 Check Constraints & Triggers.

---

## 1. Authorization States & Transition Policy

Every audit has an institutional authorization gate record in `public.audit_authorization_gates` defaulting to `PendingCurrentAuthorization` with `historical_reference_code = 'TOP-0365 (2025/2026 - Historical Baseline Only)'`.

| State | Meaning | Can Finalize Official Report (`FinalizeOfficialReportAsync`)? | Can Close Audit (`T-10` `ReadyForClosure -> Closed`)? | Can Promote to `AuthorizedByReference`? |
| :--- | :--- | :---: | :---: | :--- |
| `PendingCurrentAuthorization` | Default initial state; no 2026/2027 programme decree recorded | **NO** (`409 AUDIT_AUTHORIZATION_REQUIRED` + PG `23514`) | **NO** (`409 AUDIT_AUTHORIZATION_REQUIRED` + PG `23514`) | Only when QM submits a valid non-historical, non-placeholder reference code |
| `DiagnosticPreAuditOnly` | Explicit internal diagnostic rehearsal / readiness mode | **NO** (`409 AUDIT_AUTHORIZATION_REQUIRED` + PG `23514`) | **NO** (`409 AUDIT_AUTHORIZATION_REQUIRED` + PG `23514`) | **NEVER** — permanently locked (`409 Conflict` + PG trigger `trg_audit_auth_gate_no_diagnostic_promotion`) |
| `AuthorizedByReference` | Current-cycle decree reference recorded by Quality Manager (`>= 6` chars, alphanumeric, non-placeholder, non-`2025/2026`, non-`TOP-0365`) | **YES** (after T-10 / report prerequisites also pass) | **YES** (when all T-10 gates pass) | Already authorized; cannot be downgraded once a finalized official report exists (`409 Conflict`) |

---

## 2. Historical Record Isolation (`TOP-0365` / `2025-2026`)

1. **Read-Only Historical Archive (`institutional_historical_records`):**
   - `7` seeded historical baseline records remain strictly read-only provenance records.
   - No API endpoint accepts historical record IDs as current evidence (`evidence_versions`) or current authorization.
2. **Historical Programme Rejection:**
   - Verified both in C# (`AuditAuthorizationGatePolicy.ContainsHistoricalTop0365Or20252026`) and PostgreSQL CHECK constraint `chk_audit_auth_gate_no_historical_cycle`:
     - Any `programme_reference_code` or `cycle_label` normalizing to contain `TOP-0365`, `TOP0365`, `2025-2026`, or `2025/2026` is rejected (`400 BadRequest` at API; SQLSTATE `23514` at DB).
3. **Placeholder Reference Rejection:**
   - Verified both in C# (`AuditAuthorizationGatePolicy.ValidateProgrammeReferenceCode`) and PostgreSQL CHECK constraint `chk_audit_auth_gate_ref_required`:
     - Rejects empty strings, lengths `< 6`, numeric-only strings (e.g. `"123456"`), alphabetic-only strings, and placeholders (`PENDING`, `TBD`, `NONE`, `NULL`, `N/A`, `NA`, `TEST`, `DEMO`, `TEMP`, `DUMMY`, `FAKE`, `DEFAULT`, `PLACEHOLDER`, `UNKNOWN`, `DRAFT`, `000000`).
     - Requires non-null `authorized_by_user_id` and `authorized_at_utc`.

---

## 3. Defense-in-Depth PostgreSQL Constraints & Triggers Verified on PG 18.6 (`55438`)

Catalog verification executed against live PostgreSQL 18.6 confirmed all objects active (`tgenabled = 'O'`):

1. **`chk_audit_auth_gate_no_historical_cycle`** (`CHECK` on `public.audit_authorization_gates`)
2. **`chk_audit_auth_gate_ref_required`** (`CHECK` on `public.audit_authorization_gates`)
3. **`chk_audit_findings_req_or_question`** (`CHECK ((iso_requirement_id IS NOT NULL) <> (checklist_question_id IS NOT NULL))` on `public.audit_findings`)
4. **`trg_audit_auth_gate_no_diagnostic_promotion`** (`BEFORE UPDATE` on `public.audit_authorization_gates` -> `fn_dev08_prevent_diagnostic_promotion()`, raises SQLSTATE `23514` on any exit from `DiagnosticPreAuditOnly`)
5. **`trg_official_report_require_authorized_gate`** (`BEFORE INSERT OR UPDATE` on `public.official_audit_reports` -> `fn_dev08_require_authorized_gate_for_report()`, raises SQLSTATE `23514` if `report_status = 'Finalized'` without `AuthorizedByReference` + valid ref)
6. **`trg_audit_closure_require_authorized_gate`** (`BEFORE UPDATE` on `public.audits` -> `fn_dev08_require_authorized_gate_for_closure()`, raises SQLSTATE `23514` if `current_status = 'Closed'` without `AuthorizedByReference` + valid ref)

---

## 4. Negative Gate Verification Summary

All negative paths were verified in unit tests (`Dev08OperationalReadinessGateTests`), live PostgreSQL integration tests (`Dev08PostgreSqlGateIntegrationTests`), React component tests (`AuditReportModal.test.tsx`), and Playwright E2E (`03-health-center-full-workflow-and-scanner.spec.ts`, `06-official-checklist-and-report-alignment.spec.ts`):
- Rejecting `"TOP-0365"` and `"2025/2026"` via API (`400 BadRequest`) -> Verified.
- Rejecting `"PENDING"` / `"TBD"` / `"123456"` via API (`400 BadRequest`) -> Verified.
- Blocking report finalization while `PendingCurrentAuthorization` -> UI disabled (`data-testid="report-auth-gate-warning"`), API `409 AUDIT_AUTHORIZATION_REQUIRED`, direct SQL `23514` -> Verified.
- Blocking report finalization & closure while `DiagnosticPreAuditOnly` -> API `409 AUDIT_AUTHORIZATION_REQUIRED`, direct SQL `23514` -> Verified.
- Blocking silent `DiagnosticPreAuditOnly -> AuthorizedByReference` promotion -> API `409 Conflict`, direct SQL `23514` -> Verified.
- Blocking formal closure (`T-10` `ReadyForClosure -> Closed`) without authorization -> API `409 AUDIT_AUTHORIZATION_REQUIRED`, direct SQL `23514` -> Verified.

