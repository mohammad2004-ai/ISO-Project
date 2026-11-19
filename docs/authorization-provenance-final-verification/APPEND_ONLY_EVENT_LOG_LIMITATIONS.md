# Append-Only Gate Event Log (`audit_authorization_gate_events`) — Enforcement & Limitations

**Table Audited:** `public.audit_authorization_gate_events`  
**Verification Cluster:** PostgreSQL 18.6 on `127.0.0.1:55440`, database `zu_iso_test_db`  
**Migrations Governing Table:**  
- [DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/database/migrations/DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql) (`trg_dev09_prevent_gate_event_mutation`, `fn_dev09_prevent_gate_event_mutation`)  
- [DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/database/migrations/DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql) (`trg_dev091_prevent_gate_event_truncate`, `chk_audit_auth_gate_events_no_external_v1`, `REVOKE UPDATE, DELETE, TRUNCATE ... FROM PUBLIC` and app/scanner roles)

---

## 1. Grant State Observed in `information_schema.role_table_grants`

Observed directly on `127.0.0.1:55440` (`zu_iso_test_db`):

| Grantee | Privileges on `public.audit_authorization_gate_events` |
|---|---|
| `postgres` (table owner & cluster superuser) | `SELECT`, `INSERT`, `UPDATE`, `DELETE`, `TRUNCATE`, `REFERENCES`, `TRIGGER` |
| `zu_iso_test_user` (ordinary app runtime login) | `SELECT`, `INSERT` only |
| `zu_iso_user` (read/base role) | `SELECT`, `INSERT` (`REVOKE UPDATE, DELETE, TRUNCATE` applied) |

---

## 2. Empirical `psql` Verification by Role

### 2.1 Ordinary Application Role (`zu_iso_test_user` — `NOSUPERUSER`, Non-Owner)

| Operation Tested | Observed `SQLSTATE` | Exact PostgreSQL Error Message |
|---|---|---|
| `UPDATE public.audit_authorization_gate_events SET change_reason='tampered' WHERE ...` | **`42501`** | `permission denied for table audit_authorization_gate_events` |
| `DELETE FROM public.audit_authorization_gate_events WHERE ...` | **`42501`** | `permission denied for table audit_authorization_gate_events` |
| `TRUNCATE TABLE public.audit_authorization_gate_events;` | **`42501`** | `permission denied for table audit_authorization_gate_events` |
| `ALTER TABLE public.audit_authorization_gate_events DISABLE TRIGGER ALL;` | **`42501`** | `must be owner of table audit_authorization_gate_events` |
| `SET session_replication_role = 'replica';` | **`42501`** | `permission denied to set parameter "session_replication_role"` |
| `INSERT` with `new_provenance_status = 'ExternallyVerified'` | **`23514`** | `new row for relation "audit_authorization_gate_events" violates check constraint "chk_audit_auth_gate_events_no_external_v1"` |

Also covered automatically inside C# integration test `Dev09PostgreSqlProvenanceIntegrationTests.PostgreSql_Dev091_RejectsExternallyVerified_InsertAndUpdate_AndEnforcesEventLogAppPrivileges`.

### 2.2 Table Owner / Cluster Superuser (`postgres`) Under Normal Sessions

| Operation Tested | Observed `SQLSTATE` | Exact PostgreSQL Error Message |
|---|---|---|
| `UPDATE public.audit_authorization_gate_events SET change_reason='owner_tamper' WHERE ...` | **`23514`** | `DEV09_GATE_EVENT_IMMUTABLE: audit_authorization_gate_events rows are append-only and cannot be UPDATEd.` |
| `DELETE FROM public.audit_authorization_gate_events WHERE ...` | **`23514`** | `DEV09_GATE_EVENT_IMMUTABLE: audit_authorization_gate_events rows are append-only and cannot be DELETEd.` |
| `TRUNCATE TABLE public.audit_authorization_gate_events;` | **`23514`** | `DEV09_GATE_EVENT_IMMUTABLE: audit_authorization_gate_events rows are append-only and cannot be TRUNCATEd.` (enforced by DEV-09.1 `trg_dev091_prevent_gate_event_truncate`) |

### 2.3 Documented Privileged DBA / Superuser Bypass Boundary (Empirically Tested & Rolled Back)

PostgreSQL triggers enforce immutability across normal sessions (including accidental owner `UPDATE`/`DELETE`/`TRUNCATE`), but PostgreSQL does **not** make any table cryptographically immutable against its **table owner** or a **cluster superuser**:

| Bypass Mechanism | Required Privilege | Observed Behavior in Rolled-Back `psql` Transaction |
|---|---|---|
| `ALTER TABLE public.audit_authorization_gate_events DISABLE TRIGGER ALL;` | Table owner or superuser | Disables `trg_dev09_prevent_gate_event_mutation` and `trg_dev091_prevent_gate_event_truncate`; `UPDATE 1` succeeded inside transaction before `ROLLBACK;` restored `'Initial test event'`. |
| `SET LOCAL session_replication_role = 'replica';` | Superuser (PostgreSQL denies non-superusers with `42501`) | Suppresses standard `ORIGIN` triggers; `DELETE 1` (`remaining_in_tx = 0`) succeeded inside transaction before `ROLLBACK;` restored `remaining_after_rollback = 1`. |

*(Note: Even under `session_replication_role = 'replica'`, table `CHECK` constraint `chk_audit_auth_gate_events_no_external_v1` remains active, though an owner/superuser with DDL privileges could `DROP CONSTRAINT`.)*

---

## 3. External Tamper-Evidence Status in V1

- **External Audit Sink:** **None in V1.** ZU-ISO-System does not ship events to an external WORM object store, remote syslog/SIEM collector, or hash-chained external ledger.
- **Operational Mitigation Recommended for Production:** Run application runtime strictly under the non-owner, `NOSUPERUSER` application role (`zu_iso_user` / `zu_iso_test_user`), restrict DBA/superuser credentials to controlled break-glass accounts, enable PostgreSQL `pgaudit` DDL/role-change logging to off-host storage, and take regular off-host immutable backups.

