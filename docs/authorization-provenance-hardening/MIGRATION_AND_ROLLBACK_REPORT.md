# DEV-09 — Migration and Rollback Verification Report

**Forward Migration:** `database/migrations/DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql`  
**Rollback Script:** `database/migrations/DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_ROLLBACK.sql`

---

## 1. Lexical & Safety Verification

`Dev09AuthorizationProvenanceTests.Dev09_MigrationAndRollbackScripts_ArePresent_Transactional_AndLexicallySafe` verified both scripts:
- Pass `SqlPayloadLexicalScanner.ScanAndValidate(...)` with zero unsafe DDL, dynamic SQL hazards, or lexical violations.
- Wrap all changes cleanly in `BEGIN; ... COMMIT;`.
- Pin `SET search_path = pg_catalog, pg_temp` on every PL/pgSQL function.
- Preserve existing historical rows in `audit_cycles`, `audits`, `audit_authorization_gates`, and `institutional_historical_records`.

---

## 2. Live PostgreSQL 18.6 Execution Sequence Verified

Executed against disposable isolated PostgreSQL 18.6 cluster (`127.0.0.1:55439`, `zu_iso_test_db`) initialized cleanly from `scripts/*.sql` and all prior migrations (`PRE_A12`, `TASK_02_A12_FINAL`, `V14_1_NON_CAP`, `V14_CAP_STAGE_AB_POST_V14_1`, `DEV04`, `DEV06`, `DEV07`, `DEV08`):

1. **Pass 1 (Clean Apply):** Applied cleanly with `ON_ERROR_STOP=1` (`exit 0`). Seeded `ACTIVE_ACADEMIC_CYCLE = '2026/2027'`, created `audit_authorization_gate_events`, altered `audit_authorization_gates` & `official_audit_reports`, created triggers, and granted least-privilege rights (`SELECT, INSERT` on `audit_authorization_gate_events` and `SELECT` on `institutional_cycle_config` to `zu_iso_user`; `SELECT, UPDATE` on `institutional_cycle_config` to `zu_iso_test_user`).
2. **Pass 2 (Idempotency Re-Apply):** Re-ran `DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql` directly on the already-migrated DB with `ON_ERROR_STOP=1` (`exit 0`, zero duplicate-object failures).
3. **Pass 3 (Rollback to DEV-08 Baseline):** Executed `DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_ROLLBACK.sql` cleanly (`exit 0`). Dropped DEV-09 triggers/functions/constraints/columns/tables and restored DEV-08 trigger functions (`fn_dev08_prevent_diagnostic_promotion`, `fn_dev08_require_authorized_gate_for_report`, `fn_dev08_require_authorized_gate_for_closure`).
4. **Pass 4 (Re-Apply After Rollback):** Re-executed `DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql` cleanly (`exit 0`) and verified zero residual drift across fresh DB resets for both `.NET` PG integration runs and Playwright E2E.

