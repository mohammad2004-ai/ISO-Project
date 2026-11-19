# PostgreSQL Migration Compatibility & Schema Parity Report — V1

**Target Database:** `zu_iso_v1_verify_20261113_2130` (`127.0.0.1:55432`, PostgreSQL `18.6`)  
**Schema Parity Scope:** `IsoDbContext.cs` (`L1-381`, `30` `DbSet<>` entities; zero EF Core `Migrations/` directory) & `Entities.cs` (`L1-1632`, `363` `[Column]` mappings) vs PostgreSQL `information_schema.columns` (`361` columns)

---

## 1. Sequential SQL Execution Matrix (`phase2_migrations.log`)

All bootstrap, seed, remediation, V14, V14.1, DEV04, and DEV06 SQL scripts were executed sequentially against the empty isolated PostgreSQL `18.6` database:

| Seq | Step ID | Script / Action | Exit Code | Duration | Observed Result / Behavior |
|---|---|---|---|---|---|
| 1 | `01a_init_guard_test` | `scripts\init_schema_and_seed.sql` (without session override) | `3` | `129ms` | Security guard triggered as intended: `CRITICAL SECURITY GUARD: Destructive bootstrap script aborted on database "zu_iso_v1_verify_20261113_2130"`. |
| 2 | `01b_init_with_override` | `SET zu.allow_destructive_bootstrap = 'true';` + `scripts\init_schema_and_seed.sql` | `0` | `170ms` | Base schema and seed data applied cleanly. |
| 3 | `02_remediation_1_6` | `remediation_phase_1_6.sql` | `0` | `58ms` | Applied cleanly. |
| 4 | `03_employee_auth` | `add_employee_number_and_auth.sql` | `0` | `65ms` | Applied cleanly. |
| 5 | `04_iso_21001` | `add_iso_21001.sql` | `0` | `159ms` | Applied cleanly. |
| 6 | `05_termination_reason` | `add_termination_reason_to_appointments.sql` | `0` | `53ms` | Applied cleanly. |
| 7 | `06_synthetic_users` | `seed_synthetic_test_users.sql` | `0` | `159ms` | Applied (`INSERT 0 3`). Order dependency observed: running `03_employee_auth` before `06_synthetic_users` leaves synthetic users `samer.khaled`, `layan.ahmad`, and `omar.mahmoud` with `NULL` `employee_number` and `password_hash`. |
| 8 | `07a_task02_a12_apply` | `TASK_02_A12_FINAL_MIGRATION.sql` | `3` | `66ms` | **FAILED (PL/pgSQL compile error):** `ERROR: "v_post_audits_oid" is not a known variable` at `LINE 136` of Block 2 (file `L376`). |
| 9 | `07b_task02_a12_idemp` | `TASK_02_A12_FINAL_MIGRATION.sql` (re-run) | `3` | `57ms` | **FAILED** identically at Block 2 `L376`. |
| 10 | `07c_task02_a12_rollback` | `TASK_02_A12_FINAL_ROLLBACK.sql` | `3` | `63ms` | **FAILED pre-check:** `PRE-ROLLBACK FAILED (PRE-LOCK): Column public.evidence_versions.audit_id nullability mismatch (expected attnotnull=f)` because `evidence_versions.audit_id` does not exist in PG. |
| 11 | `07d_task02_a12_reapply` | `TASK_02_A12_FINAL_MIGRATION.sql` (re-apply) | `3` | `58ms` | **FAILED** identically at Block 2 `L376`. |
| 12 | `08_v14_consolidated` | `V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql` | `0` | `128ms` | Applied cleanly (`COMMIT`). Role grant observation: `L1172` grants CAP tables/functions only to `ARRAY['zu_iso_user', 'zu_iso_test_user']`. `zu_iso_v1_verify_role` worked only because `ALTER DEFAULT PRIVILEGES FOR ROLE verify_dba` pre-granted `SELECT/INSERT/UPDATE/DELETE` on tables and `EXECUTE` on functions. |
| 13 | `09a_v14_1_preflight_guard` | `V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql` | `3` | `157ms` | **ABORTED BY DB NAME GUARD:** `ERROR: PREFLIGHT_ABORT [PRE-ASSERT-01]: Current database is "zu_iso_v1_verify_20261113_2130" (expected "zu_iso_test_db")`. |
| 14 | `09b_v14_1_migration_guard` | `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql` | `3` | `58ms` | **ABORTED BY DB NAME GUARD:** `ERROR: DB_IDENTITY_GUARD_ABORT: Refusing to execute V14.1 migration on database "zu_iso_v1_verify_20261113_2130" (required: "zu_iso_test_db")`. |
| 15 | `10a_dev04_apply` | `DEV04_V1_SCOPE_POLICY_AND_REPORT_MIGRATION.sql` | `0` | `100ms` | Applied cleanly. |
| 16 | `10b_dev04_rollback_empty` | `DEV04_V1_SCOPE_POLICY_AND_REPORT_ROLLBACK.sql` (empty tables) | `0` | `84ms` | Rolled back cleanly on empty tables. |
| 17 | `10c_dev04_reapply` | `DEV04_V1_SCOPE_POLICY_AND_REPORT_MIGRATION.sql` | `0` | `96ms` | Re-applied cleanly. |
| 18 | `11a_dev06_apply` | `DEV06_V1_AI_ADVISORY_TRACEABILITY_MIGRATION.sql` | `0` | `110ms` | Applied cleanly. |
| 19 | `11b_dev06_rollback_empty` | `DEV06_V1_AI_ADVISORY_TRACEABILITY_ROLLBACK.sql` (empty tables) | `0` | `89ms` | Rolled back cleanly on empty tables. |
| 20 | `11c_dev06_reapply` | `DEV06_V1_AI_ADVISORY_TRACEABILITY_MIGRATION.sql` | `0` | `97ms` | Re-applied cleanly. |

Additional Phase 6 rollback check (`P6-10`): executing `DEV04_V1_SCOPE_POLICY_AND_REPORT_ROLLBACK.sql` with persisted policy records aborted cleanly as designed:
`ERROR: ROLLBACK_ABORTED_NON_EMPTY_TABLES: Controlled rollback refused because persisted records exist [quality_policies=2 quality_policy_versions=4 quality_policy_requirement_links=1 quality_policy_audit_links=1]`.

---

## 2. Detailed Root Cause Analysis of SQL Migration Defects

### 2.1 `TASK_02_A12_FINAL_MIGRATION.sql` PL/pgSQL Compilation Defect (P1)
- In `TASK_02_A12_FINAL_MIGRATION.sql`, `v_post_audits_oid` is declared in Block 1 (`L49-53`) but referenced in Block 2 (`L376`: `SELECT c.oid INTO STRICT v_post_audits_oid ...`) without being declared in Block 2.
- Additionally, `L324` and `L423` assume `evidence_versions.audit_id` exists in the schema.
- **Database Consequence Observed in Catalog Audit:** Because `TASK_02_A12_FINAL_MIGRATION.sql` failed before committing FK updates, three audit foreign keys remained `ON DELETE CASCADE` (`confdeltype = 'c'`):
  - `workflow_transitions_audit_id_fkey`
  - `audit_findings_audit_id_fkey`
  - `evidence_requirement_mappings_audit_id_fkey`
  and `audits_previous_audit_id_fkey` remained `ON DELETE SET NULL` (`confdeltype = 'n'`).

### 2.2 `V14_1` Hardcoded Target Database Identity Guard (P1)
- Both `V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql` and `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql` strictly abort unless `current_database() = 'zu_iso_test_db'`.
- Consequently, the `V14_1` migration could not execute against the isolated PostgreSQL `18.6` database `zu_iso_v1_verify_20261113_2130` without mutating repository SQL scripts (explicitly prohibited by task scope).

### 2.3 `V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql` Grant Scope Limitation (P2)
- `V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql` (`L1172`) grants CAP table and function privileges only to `ARRAY['zu_iso_user', 'zu_iso_test_user']`. Any custom least-privilege database role (such as `zu_iso_v1_verify_role` or a newly provisioned environment role) relies on pre-configured default privileges unless `L1172` grants to the configured application role.

---

## 3. Schema Parity Audit (`Entities.cs` vs PostgreSQL Catalog)

Catalog inspection (`phase2_catalog_audit.txt`, `822` lines) verified:
- **PostgreSQL Tables Present:** `30` (matching the `30` `DbSet<>` properties in `IsoDbContext.cs`)
- **Foreign Keys Audited:** `83`
- **PL/pgSQL `fn_*` Functions Audited:** `13` (including `SECURITY DEFINER` on 4 CAP functions)
- **Active Immutability / Integrity Triggers Verified on:** `evidence_versions`, `evidence_requirement_mappings`, `audit_finding_action_events`, `audit_finding_action_projections`, `quality_policies`, `quality_policy_versions`, `official_audit_reports`, and `ai_*` tables.

### Column-Level Parity Result (`Entities.cs` vs `information_schema.columns`)

- **EF Core `[Column]` Mappings Counted:** `363`
- **PostgreSQL Columns Present in `public`:** `361`
- **Extra Columns in PostgreSQL:** `0`
- **Missing Columns in PostgreSQL (`2`):**
  1. `evidence_versions.audit_id` (`Entities.cs:521`, `[Column("audit_id")]`) — **ABSENT FROM ALL SQL SCRIPTS IN THE REPOSITORY.** Neither `init_schema_and_seed.sql`, `V14`, `V14_1`, `DEV04`, nor `DEV06` creates `audit_id` on `evidence_versions`. Only `TASK_02_A12_FINAL_MIGRATION.sql` (`L324`, `L423`) and `TASK_02_A12_FINAL_ROLLBACK.sql` assume it already exists.
  2. `evidence_versions.security_scanned_at_utc` (`Entities.cs:515`, `[Column("security_scanned_at_utc")]`) — Defined in `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql`, which aborted due to the hardcoded `'zu_iso_test_db'` guard.

Because EF Core queries `EvidenceVersion` directly against PostgreSQL, these 2 missing columns directly produce runtime HTTP `500` errors (`42703: column e.audit_id does not exist` / missing column errors) on any endpoint querying `EvidenceVersions`.

