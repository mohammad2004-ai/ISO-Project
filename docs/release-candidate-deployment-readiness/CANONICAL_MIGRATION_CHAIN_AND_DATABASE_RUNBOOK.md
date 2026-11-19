# ZU-ISO-System — Canonical Migration Chain & Database Runbook (DEV-10)

**Target Engine:** PostgreSQL 18+ (verified on PostgreSQL 18.6 x86_64)  
**Migration Model:** Manual, operator/DBA-controlled SQL scripts (no EF Core runtime auto-migration in `Program.cs`)

---

## 1. Critical Production Findings Before Execution

1. **Hardcoded `zu_iso_test_db` Guard in V14.1 Scripts:**
   - The following 5 files in `database/migrations/` contain `IF current_database() IS DISTINCT FROM 'zu_iso_test_db' THEN RAISE EXCEPTION ...`:
     - `V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql`
     - `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql`
     - `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_ROLLBACK.sql`
     - `V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS.sql`
     - `V14_1_PRE_AND_POSTFLIGHT_CHECKS.sql`
   - Consequence: Executing them directly against a database named `zu_iso_db` will abort at step 0 unless the DBA/release engineer applies an authorized database-name parameterization update for production cutover.
2. **Dev/Test Seed Separation in `scripts/`:**
   - `scripts/init_schema_and_seed.sql` combines **3 distinct parts**:
     - Lines `7–32`: Guarded destructive `DROP TABLE IF EXISTS ... CASCADE` (blocked automatically unless database name contains `test`, `dev`, or `local`).
     - Lines `35–234`: Canonical base DDL (`pgcrypto` + 14 core tables + indexes).
     - Lines `235–279`: Synthetic/development seed data (`[حساب تجريبي للتطوير]`, `ISO_9001_2015`, `CYCLE-2025-2026`).
   - `scripts/add_employee_number_and_auth.sql` mixes DDL (`employee_number` column + unique partial index `uq_users_employee_number`) with dev/test password hashes (`ZuIso@2026!`) for test employee numbers `41082`, `42015`, `43108`, `48920`, `44521`, `45632`.
   - `scripts/seed_synthetic_test_users.sql` inserts synthetic accounts (`samer.khaled`, `layan.ahmad`, `omar.mahmoud`).
   - **Rule:** Never execute dev seed inserts or test password resets against production `zu_iso_db`. Run **DDL-only** for production schema initialization, then onboard real Zarqa University accounts and organizational units via controlled SQL/admin provisioning.
3. **Superseded & Milestone-Specific Scripts (Do NOT Misuse):**
   - `database/migrations/V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql` is **superseded / excluded** and must **NOT** be executed in the canonical V14.1+ chain.
   - `database/migrations/V14_1_PRE_AND_POSTFLIGHT_CHECKS.sql` checks that zero CAP/AI tables exist; executing it **after** `V14_CAP_STAGE_AB_POST_V14_1_MIGRATION.sql` or `DEV06` intentionally fails with `CHECK_ABORT: Excluded CAP/AI table(s) detected (7).` (observed on port `55441`). Only run it immediately adjacent to V14.1, or rely on `V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS.sql` at step 6e below.

---

## 2. Canonical Execution Order (Clean Empty Database)

### Step A — Cluster-Level Roles (DBA / Superuser Context, `postgres` DB)
1. Provision least-privilege logins/roles (exact passwords/roles managed in university secrets):
   - Application login (`zu_iso_user`, `NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT`) — owns or holds scoped DML grants on `zu_iso_db`, **must NOT** be granted `zu_iso_scanner_service`.
   - Dedicated scanner login (e.g., `zu_iso_scanner_worker` with `INHERIT`, separate password).
2. Run `database/migrations/V14_1_DBA_CLUSTER_ROLE_PROVISIONING.sql` (provisions `NOLOGIN` capability role `zu_iso_scanner_service`).
3. Bind scanner capability role: `GRANT zu_iso_scanner_service TO <university_scanner_login_role>;`.

### Step B — Base Schema DDL (Database-Local)
4. Base DDL equivalent to `scripts/init_schema_and_seed.sql` **lines 1–234 DDL only** (in production `zu_iso_db`, exclude `DROP TABLE` and lines `235–279` test seeds).
5. `scripts/remediation_phase_1_6.sql` (`chk_audits_status` check constraint).
6. Employee-number schema DDL from `scripts/add_employee_number_and_auth.sql` (`employee_number` column + `uq_users_employee_number` — omit test password `UPDATE`s in production).
7. `scripts/add_termination_reason_to_appointments.sql` (`termination_reason` column).
8. Optional baseline standards catalog (`scripts/add_iso_21001.sql` inserts `ISO_21001_2025` active with 0 requirements; no synthetic clauses fabricated).
9. Grant baseline schema/table/sequence privileges on `public` to the application runtime role before migrations.

### Step C — Chronological Hardening & Feature Migrations (`database/migrations/`)
Execute with `psql -v ON_ERROR_STOP=1`:

| Seq | File | Transaction | Purpose & Notes |
| :-: | :--- | :--- | :--- |
| 1 | `PRE_A12_EVIDENCE_VERSIONS_AUDIT_ID_MIGRATION.sql` | `BEGIN;...COMMIT;` | Ensures `evidence_versions.audit_id` & index `idx_evidence_versions_audit_id` |
| 2 | `TASK_02_A12_FINAL_MIGRATION.sql` | `BEGIN;...COMMIT;` | Enforces canonical `ON DELETE RESTRICT` FKs on `audits` children |
| 3 | `V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql` | PL/pgSQL assertions | V14.1 preflight checks (*requires authorized DB-name adaptation if target DB is not `zu_iso_test_db`*) |
| 4 | `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql` | `BEGIN;...COMMIT;` | Non-CAP evidence lifecycle, `evidence_security_scan_events`, `trusted_security_scanner_identities`, `SECURITY DEFINER fn_record_authoritative_security_scan(...)`, scope/historical tables (*requires authorized DB-name adaptation if target DB is not `zu_iso_test_db`*) |
| 5 | `V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS.sql` | PL/pgSQL assertions | Verifies V14.1 triggers, scan privileges, and FK invariants prior to CAP (*same DB-name note*) |
| 6 | `V14_CAP_STAGE_AB_POST_V14_1_MIGRATION.sql` | `BEGIN;...COMMIT;` | CAP append-only event store `audit_finding_action_events` & `audit_finding_action_projections` |
| 7 | `DEV04_V1_SCOPE_POLICY_AND_REPORT_MIGRATION.sql` | `BEGIN;...COMMIT;` | `audit_scope_snapshots`, quality policies & version links, `official_audit_reports` |
| 8 | `DEV06_V1_AI_ADVISORY_TRACEABILITY_MIGRATION.sql` | `BEGIN;...COMMIT;` | Advisory AI traceability tables (`ai_analysis_runs`, `ai_finding_drafts`, `ai_agent_traces`, `ai_draft_review_decisions`) |
| 9 | `DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_MIGRATION.sql` | `BEGIN;...COMMIT;` | Independent university checklist (`13` domains, `31` questions, `36` required evidence items, `90` links, `7` historical items) + 10-section report tables + `audit_authorization_gates` |
| 10 | `DEV08_OPERATIONAL_READINESS_AND_GATE_MIGRATION.sql` | `BEGIN;...COMMIT;` | Diagnostic vs formal audit gate & `TOP-0365` / `2025/2026` cycle protections |
| 11 | `DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql` | `BEGIN;...COMMIT;` | `institutional_cycle_config`, `audit_authorization_gate_events`, SHA-256 & provenance triggers, report snapshot freeze |
| 12 | `DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql` | `BEGIN;...COMMIT;` | Final provenance boundary: blocks `ExternallyVerified` on both `INSERT` & `UPDATE` in V1, locks cycle config, protects ledger `TRUNCATE` |

### Step D — Post-Migration Runtime Grants & Scanner Identity Binding
Grant scoped `SELECT, INSERT, UPDATE` (no `DELETE`) on DEV-04/06 tables to application role, `GRANT EXECUTE ON FUNCTION public.fn_dev09_get_active_academic_cycle()`, and register the approved scanner login in `public.trusted_security_scanner_identities` (`is_active = TRUE`, `bound_db_role = '<scanner_login>'`).

---

## 3. DEV-10 Live PostgreSQL 18.6 Verification Evidence

Executed on isolated disposable cluster (`127.0.0.1:55441`, `$env:TEMP\zu_iso_dev10_pg18`):
- **Clean chain execution:** Completed with `0` errors; verified `46` base tables in schema `public`.
- **DEV-09.1 idempotency check:** Re-applying `DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql` succeeded (`exit 0`).
- **DEV-09.1 rollback & re-apply:** Executed `DEV09_1_PROVENANCE_BOUNDARY_HARDENING_ROLLBACK.sql` -> re-applied `DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql` cleanly (`exit 0`, `46` tables preserved).
- **Post-cleanup verification:** Cluster stopped, ports `55441`/`5299`/`5174` closed (`PORTS_LISTENING=0`), disposable temp directories removed (`PG18_EXISTS=False`). Production/host port `5432` untouched.

