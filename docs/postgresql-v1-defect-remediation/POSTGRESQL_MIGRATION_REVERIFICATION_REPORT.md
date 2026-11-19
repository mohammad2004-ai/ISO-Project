# PostgreSQL Migration Reverification Report

**Target Database Engine:** PostgreSQL 18.6 (isolated instance `127.0.0.1:55433`, `zu_iso_test_db`)  
**Result:** ALL CANONICAL MIGRATIONS, PREFLIGHT/POSTFLIGHT ASSERTIONS, AND ROLLBACK/RE-APPLY CHECKS PASSED (`EXIT 0`)

---

## 1. Verified Canonical Migration Execution Pipeline

1. **Greenfield Schema & Seed Ordering (`V1-PG-08`, `V1-PG-01`):**
   - `scripts/init_schema_and_seed.sql` (includes `evidence_versions.audit_id` & `idx_evidence_versions_audit_id`)
   - `scripts/remediation_phase_1_6.sql`
   - `scripts/seed_synthetic_test_users.sql` (self-healing if executed out of order)
   - `scripts/add_employee_number_and_auth.sql` -> verified `6/6` users populated (`qm.dev=41082`, `auditor.lead=42015`, `qo.it=43108`, `samer.khaled=48920`, `layan.ahmad=44521`, `omar.mahmoud=45632`).
   - `scripts/add_termination_reason_to_appointments.sql` & `scripts/add_iso_21001.sql`
2. **Pre-A12 Schema Migration (`V1-PG-01`):**
   - `database/migrations/PRE_A12_EVIDENCE_VERSIONS_AUDIT_ID_MIGRATION.sql` applied cleanly.
3. **Task 02-A12 Referential Hardening (`V1-PG-03`):**
   - `database/migrations/TASK_02_A12_FINAL_MIGRATION.sql` -> `TASK_02_A12_FINAL_ROLLBACK.sql` -> re-apply `TASK_02_A12_FINAL_MIGRATION.sql` all exited `0` on PG 18.6, enforcing `ON DELETE RESTRICT` on the 5 inbound `audits` foreign keys (`workflow_transitions_audit_id_fkey`, `audit_findings_audit_id_fkey`, `evidence_requirement_mappings_audit_id_fkey`, `evidence_versions_audit_id_fkey`, `audits_previous_audit_id_fkey`).
4. **V14.1 Non-CAP Evidence & Security Scan Authority (`V1-PG-04`):**
   - `database/migrations/V14_1_DBA_CLUSTER_ROLE_PROVISIONING.sql` + scanner worker role `zu_iso_scanner_worker` + trusted scanner registry (`'zu-clamav-daemon'` / `'ClamAV'`).
   - `database/migrations/V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql` passed.
   - `database/migrations/V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql` applied cleanly (`'NotApplicable'` check fixed).
   - `database/migrations/V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS.sql` exited `0` with `NOTICE: POSTFLIGHT_PASS`.
5. **Post-V14.1 CAP Stage A/B & Feature Schemas (`V1-PG-07`):**
   - `database/migrations/V14_CAP_STAGE_AB_POST_V14_1_MIGRATION.sql` applied cleanly without overwriting V14.1 evidence/scan triggers.
   - `database/migrations/DEV04_V1_SCOPE_POLICY_AND_REPORT_MIGRATION.sql` & `database/migrations/DEV06_V1_AI_ADVISORY_TRACEABILITY_MIGRATION.sql` applied with least-privilege grants for `zu_iso_test_user`.

## 2. Rollback & Custom Role (`zu.runtime_app_role`) Scratch Verification

Executed on disposable scratch database `zu_iso_rollback_scratch` (subsequently dropped along with temporary role `zu_iso_custom_app`):

| Check | Expected Outcome | Observed Result |
|---|---|---|
| `PRE_A12_EVIDENCE_VERSIONS_AUDIT_ID_ROLLBACK.sql` (non-NULL `audit_id` rows) | Fail-closed abort | `EXIT 3`: `PRE_A12_ROLLBACK_DATA_LOSS_ABORT` |
| `PRE_A12_EVIDENCE_VERSIONS_AUDIT_ID_ROLLBACK.sql` (on V14.1 DB) | Fail-closed abort | `EXIT 3`: `PRE_A12_ROLLBACK_BLOCKED` |
| `PRE_A12_EVIDENCE_VERSIONS_AUDIT_ID_ROLLBACK.sql` (empty `audit_id` pre-A12 DB) | Clean drop & re-apply | `EXIT 0`, `remaining_audit_id_cols = 0`, re-apply `COMMIT` |
| `V14_CAP_STAGE_AB_POST_V14_1_ROLLBACK.sql` | Clean drop preserving V14.1 | `EXIT 0`, CAP tables/triggers/functions dropped |
| `V14_CAP_STAGE_AB_POST_V14_1_MIGRATION.sql` with `zu.runtime_app_role = 'zu_iso_custom_app'` | Least-privilege CAP grants + 3 V14.1 `evidence_versions` triggers intact | `can_si_events = t`, `no_upd_events = t`, `can_exec_cap = t`, `v14_1_ev_triggers = 3` |
| Scanner separation rejection (`zu.runtime_app_role = 'zu_iso_scanner_service'`) | Fail-closed abort | `EXIT 3`: `CAP_ROLE_SEPARATION_VIOLATION` |

