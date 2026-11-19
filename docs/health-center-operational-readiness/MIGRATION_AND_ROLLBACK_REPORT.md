# DEV-08 Migration & Rollback Verification Report

**Migration Script:** `database/migrations/DEV08_OPERATIONAL_READINESS_AND_GATE_MIGRATION.sql`  
**Rollback Script:** `database/migrations/DEV08_OPERATIONAL_READINESS_AND_GATE_ROLLBACK.sql`  
**Target Verified Engine:** PostgreSQL `18.6 on x86_64-windows, compiled by msvc-19.44.35229, 64-bit` (`127.0.0.1:55438`, `zu_iso_test_db`, completely disposable & torn down post-verification).

---

## 1. Purpose & Schema/Behavior Changes Introduced by DEV-08

1. **`chk_audit_findings_req_or_question` on `public.audit_findings` (`DEV08-01`):**
   - Tightened from inclusive `OR` (`iso_requirement_id IS NOT NULL OR checklist_question_id IS NOT NULL`) to strict exclusive-OR:
     `CHECK ((iso_requirement_id IS NOT NULL) <> (checklist_question_id IS NOT NULL))`.
   - Eliminates ambiguous finding rows carrying both an ISO clause ID and an institutional checklist question ID simultaneously.
2. **Authorization Gate Reference & Historical Exclusion Constraints on `public.audit_authorization_gates` (`DEV08-02`):**
   - `chk_audit_auth_gate_no_historical_cycle`: blocks `TOP-0365`, `TOP0365`, `2025-2026`, and `2025/2026` in both `programme_reference_code` and `cycle_label`.
   - `chk_audit_auth_gate_ref_required`: requires non-empty `>= 6`-char mixed-alphanumeric `programme_reference_code`, rejects trivial placeholders (`PENDING`, `TBD`, `NONE`, `NULL`, `N/A`, `NA`, `TEST`, `DEMO`, `TEMP`, `DUMMY`, `FAKE`, `DEFAULT`, `PLACEHOLDER`, `UNKNOWN`, `DRAFT`, `000000`), and requires non-null `authorized_by_user_id` & `authorized_at_utc` whenever `authorization_status = 'AuthorizedByReference'`.
3. **Fail-Closed Triggers (`DEV08-02`):**
   - `trg_audit_auth_gate_no_diagnostic_promotion` (`public.audit_authorization_gates` -> `public.fn_dev08_prevent_diagnostic_promotion()`): blocks any exit/promotion out of `DiagnosticPreAuditOnly` (`SQLSTATE 23514`).
   - `trg_official_report_require_authorized_gate` (`public.official_audit_reports` -> `public.fn_dev08_require_authorized_gate_for_report()`): blocks inserting or updating a `Finalized` report unless the audit's gate is `AuthorizedByReference` with valid non-placeholder/non-historical reference (`SQLSTATE 23514`).
   - `trg_audit_closure_require_authorized_gate` (`public.audits` -> `public.fn_dev08_require_authorized_gate_for_closure()`): blocks transitioning `audits.current_status = 'Closed'` unless the audit's gate is `AuthorizedByReference` with valid non-placeholder/non-historical reference (`SQLSTATE 23514`).

---

## 2. Canonical Apply, Idempotency, Rollback & Lexical Scanner Verification

| Verification Step | Target | Outcome | Details |
| :--- | :--- | :---: | :--- |
| Lexical Safety Check (`SqlPayloadLexicalScanner`) | `DEV08_OPERATIONAL_READINESS_AND_GATE_MIGRATION.sql` | **Passed** | Covered by offline `DatabaseHardeningRunnerTests` & `SqlPayloadLexicalScannerTests` |
| Pass 1 Greenfield Canonical Apply | `zu_iso_test_db` (`127.0.0.1:55438`) | **Committed (`exit 0`)** | Applied cleanly after `PRE_A12`, `TASK_02_A12`, `V14_1` pre/main/post, `V14_CAP_STAGE_AB`, `DEV04`, `DEV06`, `DEV07` |
| Pass 2 Idempotency Replay | `zu_iso_test_db` (`127.0.0.1:55438`) | **Committed (`exit 0`)** | Re-ran `ON_ERROR_STOP=1` with zero errors |
| Controlled Rollback Execution | `zu_iso_test_db` (`127.0.0.1:55438`) | **Committed (`exit 0`)** | Cleanly dropped DEV-08 triggers, functions, and gate CHECK constraints and restored prior `chk_audit_findings_req_or_question` |
| Re-Apply After Rollback | `zu_iso_test_db` (`127.0.0.1:55438`) | **Committed (`exit 0`)** | Restored all 3 DEV-08 triggers (`tgenabled = 'O'`) and all 3 DEV-08 constraints |
| Live PG SQL-Level Constraint/Trigger Bypass Rejection | `Dev08PostgreSqlGateIntegrationTests` | **Passed (`SQLSTATE 23514`)** | Confirmed direct SQL dual-source finding, direct SQL report finalization without gate, direct SQL `Closed` without gate, and direct SQL `DiagnosticPreAuditOnly -> AuthorizedByReference` update all throw `SQLSTATE 23514` |

