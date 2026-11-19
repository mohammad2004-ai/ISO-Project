# DEV-09.1 Migration & Rollback Verification Report

**Migration Script:** [DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/database/migrations/DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql)  
**Rollback Script:** [DEV09_1_PROVENANCE_BOUNDARY_HARDENING_ROLLBACK.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/database/migrations/DEV09_1_PROVENANCE_BOUNDARY_HARDENING_ROLLBACK.sql)  
**Target Environment:** Disposable PostgreSQL 18.6 cluster on `127.0.0.1:55440`, database `zu_iso_test_db`.

---

## 1. Schema, Constraint & Trigger Changes in DEV-09.1

1. **Pre-Tightening Data Assertion:** Aborts with `23514 DEV091_EXISTING_EXTERNALLY_VERIFIED_DATA` if any `'ExternallyVerified'` row exists in `audit_authorization_gates`, `official_audit_reports`, or `audit_authorization_gate_events`.
2. **CHECK Constraints Tightened (`'ExternallyVerified'` removed in V1):**
   - `audit_authorization_gates`: `chk_audit_auth_gate_provenance_enum`, `chk_audit_auth_gate_authorized_provenance` (requires `provenance_status = 'QmAttestedWithSupportingDocument'`).
   - `official_audit_reports`: `chk_official_report_finalized_auth_snapshot` (requires `authorization_provenance_snapshot = 'QmAttestedWithSupportingDocument'`).
   - `audit_authorization_gate_events`: `chk_audit_auth_gate_events_no_external_v1` (disallows `'ExternallyVerified'` in `previous_provenance_status` and `new_provenance_status`).
3. **Trigger Functions Hardened (`SET search_path = pg_catalog, pg_temp` preserved):**
   - `fn_dev09_enforce_auth_gate_invariants()`: explicitly raises `23514 DEV091_EXTERNAL_VERIFICATION_UNSUPPORTED` on any `INSERT` or `UPDATE` with `NEW.provenance_status = 'ExternallyVerified'`, and requires `'QmAttestedWithSupportingDocument'` when `authorization_status = 'AuthorizedByReference'`.
   - `fn_dev08_require_authorized_gate_for_report()`: requires `g.provenance_status = 'QmAttestedWithSupportingDocument'`.
   - `fn_dev08_require_authorized_gate_for_closure()`: requires `g.provenance_status = 'QmAttestedWithSupportingDocument'`.
4. **Statement-Level `TRUNCATE` Protection & Privilege Hardening:**
   - Adds `trg_dev091_prevent_gate_event_truncate` (`BEFORE TRUNCATE ON public.audit_authorization_gate_events FOR EACH STATEMENT EXECUTE FUNCTION public.fn_dev09_prevent_gate_event_mutation()`).
   - Executes `REVOKE UPDATE, DELETE, TRUNCATE ON TABLE public.audit_authorization_gate_events FROM PUBLIC` and known app/scanner roles (`zu_iso_test_user`, `zu_iso_user`, `zu_iso_scanner_service`, `zu_iso_scanner_worker`).

---

## 2. Four-Pass Execution Results (`psql -v ON_ERROR_STOP=1`)

| Pass | Action | Result | Observed Verification Output |
|---|---|---|---|
| **Pass 1** | Fresh schema bootstrap + 6 baseline scripts + all chronological migrations ending with `DEV09_1` | **Passed** | `RESET_COMPLETE: zu_iso_test_db on 127.0.0.1:55440 ready` |
| **Pass 2** | Idempotency re-run of `DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql` | **Passed** | Clean `BEGIN` -> `COMMIT` with zero errors |
| **Pass 3** | Rollback via `DEV09_1_PROVENANCE_BOUNDARY_HARDENING_ROLLBACK.sql` | **Passed** | Restored DEV-09 constraints (`chk_audit_auth_gate_provenance_enum`, `chk_audit_auth_gate_authorized_provenance`, `chk_official_report_finalized_auth_snapshot`), dropped `trg_dev091_prevent_gate_event_truncate`, dropped `chk_audit_auth_gate_events_no_external_v1`, and restored DEV-09 trigger function bodies |
| **Pass 4** | Re-apply `DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql` after rollback | **Passed** | Verified both `chk_audit_auth_gate_provenance_enum` / `chk_audit_auth_gate_authorized_provenance` exclude `'ExternallyVerified'` and both triggers (`trg_dev09_prevent_gate_event_mutation`, `trg_dev091_prevent_gate_event_truncate`) are active on `public.audit_authorization_gate_events` |

