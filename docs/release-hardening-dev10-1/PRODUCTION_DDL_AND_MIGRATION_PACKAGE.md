# DEV-10.1 — Seed-Free Production DDL Package & Explicit `zu_iso_db`-Guarded `V14.1` Execution Chain

**Package Location:** `c:\Users\moham\Desktop\ISO Frontend\database\production\`  
**Target PostgreSQL Version:** `18.x` (enforced programmatically at execution time)  
**Target Production Database / Role:** `zu_iso_db` / `zu_iso_user` ONLY

---

## 1. Production Database Deliverables

| File | Bytes | Role | Production Safety Guarantees |
|---|---|---|---|
| `01_PRODUCTION_BASE_SCHEMA_DDL.sql` | `10,975` | Creates `pgcrypto` extension, `14` base tables, `users.employee_number` + `uq_users_employee_number`, `quality_officer_appointments.termination_reason`, and `chk_audits_status`. | Aborts unless `current_database() = 'zu_iso_db'` and PG major version `= 18`; **zero** `DROP TABLE`, **zero** test users/passwords (`ZuIso@2026!`), **zero** sample ISO-9001 clauses, **zero** dev `CYCLE-2025-2026`. |
| `02_PRODUCTION_BASELINE_GRANTS.sql` | `1,304` | Validates role separation (`zu_iso_user` must NOT be superuser or equal to current DBA executor) and grants baseline schema/table/sequence privileges on base tables before migrations. | Aborts on `current_database() IS DISTINCT FROM 'zu_iso_db'` or insecure role elevation. |
| `V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS_PRODUCTION.sql` | `13,173` | DBA production preflight assertions prior to `V14.1` migration. | Identical to canonical `database/migrations/V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql` except database identity guard locked strictly to `'zu_iso_db'` and required runtime role `'zu_iso_user'` (verified via `git diff --no-index`). |
| `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION_PRODUCTION.sql` | `93,238` | `V14.1` immutable evidence & scan ledger migration for `zu_iso_db`. | Identical to canonical migration except DB identity guard locked to `'zu_iso_db'` (verified via `git diff --no-index`). |
| `V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS_PRODUCTION.sql` | `43,643` | DBA postflight verification after `V14.1`. | Identical to canonical postflight except DB identity guard locked to `'zu_iso_db'` (verified via `git diff --no-index`). |
| `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_ROLLBACK_PRODUCTION.sql` | `10,685` | Emergency rollback counterpart for `V14.1` in `zu_iso_db`. | Identical to canonical rollback except DB identity guard locked to `'zu_iso_db'` (verified via `git diff --no-index`). |
| `03_PRODUCTION_POST_MIGRATION_GRANTS_AND_VERIFY.sql` | `3,045` | Grants scoped `SELECT, INSERT, UPDATE` on runtime migration tables + `EXECUTE` on `fn_dev09_get_active_academic_cycle()` to `zu_iso_user` and asserts clean production invariants. | Asserts `46` base tables in `public`, `0` rows in `public.users`, official checklist counts `13` domains / `31` questions / `36` evidence items, and active academic cycle `'2026/2027'`. |

> Original `database/migrations/V14_1_*.sql` files (`zu_iso_test_db` safety guards) remain completely untouched so test tooling keeps failing closed against production DBs.

---

## 2. Exact Verified `15`-Step Fresh Production Bootstrap Chain

Run as PostgreSQL DBA (`postgres` / owner) on a clean cluster where `zu_iso_user` and `zu_iso_scanner_worker` exist with institutional secrets and empty `zu_iso_db` has been created:

| Step | Script | Target DB | Notes |
|---|---|---|---|
| 1 | `database/migrations/V14_1_DBA_CLUSTER_ROLE_PROVISIONING.sql` | `postgres` | Provisions `zu_iso_scanner_service` `NOLOGIN` role & grants membership to scanner worker (`GRANT zu_iso_scanner_service TO zu_iso_scanner_worker;`). |
| 2 | `database/production/01_PRODUCTION_BASE_SCHEMA_DDL.sql` | `zu_iso_db` | Clean `14`-table baseline + `pgcrypto`. |
| 3 | `database/production/02_PRODUCTION_BASELINE_GRANTS.sql` | `zu_iso_db` | Baseline grants + role separation check for `zu_iso_user`. |
| 4 | `database/migrations/PRE_A12_EVIDENCE_VERSIONS_AUDIT_ID_MIGRATION.sql` | `zu_iso_db` | Adds `evidence_versions.audit_id`. |
| 5 | `database/migrations/TASK_02_A12_FINAL_MIGRATION.sql` | `zu_iso_db` | Enforces `ON DELETE RESTRICT` integrity FKs. |
| 6 | `database/production/V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS_PRODUCTION.sql` | `zu_iso_db` | `V14.1` preflight for `zu_iso_db` + `zu_iso_user`. |
| 7 | `database/production/V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION_PRODUCTION.sql` | `zu_iso_db` | Immutability, scan events, trigger hardening. |
| 8 | `database/production/V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS_PRODUCTION.sql` | `zu_iso_db` | Verifies `V14.1` triggers, grants, functions. |
| 9 | `database/migrations/V14_CAP_STAGE_AB_POST_V14_1_MIGRATION.sql` | `zu_iso_db` | Event-sourced CAP ledger & projection. |
| 10 | `database/migrations/DEV04_V1_SCOPE_POLICY_AND_REPORT_MIGRATION.sql` | `zu_iso_db` | Scope snapshots, policies, initial report model. |
| 11 | `database/migrations/DEV06_V1_AI_ADVISORY_TRACEABILITY_MIGRATION.sql` | `zu_iso_db` | AI advisory drafts & decision traceability. |
| 12 | `database/migrations/DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_MIGRATION.sql` | `zu_iso_db` | Official Zarqa University checklist (`13/31/36`) + 10-section report schema. |
| 13 | `database/migrations/DEV08_OPERATIONAL_READINESS_AND_GATE_MIGRATION.sql` | `zu_iso_db` | Operational readiness & closure authorization triggers. |
| 14 | `database/migrations/DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql` | `zu_iso_db` | Cycle `2026/2027` enforcement & provenance constraints. |
| 15 | `database/migrations/DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql` | `zu_iso_db` | Final trust-boundary triggers (`ExternallyVerified` blocked in V1, SHA-256 non-attestation triggers). |
| 16 | `database/production/03_PRODUCTION_POST_MIGRATION_GRANTS_AND_VERIFY.sql` | `zu_iso_db` | Applies runtime grants and asserts `46` tables / `0` users / `13/31/36` checklist / `'2026/2027'`. |

---

## 3. Isolated PG 18.6 Live Verification Results (`127.0.0.1:55442`)

1. **Negative Fail-Closed Guard Proofs:**
   - Executing `01_PRODUCTION_BASE_SCHEMA_DDL.sql` against `arbitrary_db` aborted immediately (`psql` exit code `3`).
   - Executing test-locked `database/migrations/V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql` against `zu_iso_db` aborted immediately (`psql` exit code `3`).
2. **Positive End-to-End Execution Proof:**
   - Full `15`-step migration + step `16` post-verification ran cleanly on disposable `zu_iso_db` (`127.0.0.1:55442`).
   - Verified post-state: `46` tables in `public`, `0` seeded users, `13` official domains, `31` official questions, `36` official evidence items, `fn_dev09_get_active_academic_cycle() = '2026/2027'`.
   - Never run `scripts/*.sql` in production.

