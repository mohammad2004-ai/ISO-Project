# DEV-09 — Database Constraint & Immutability Report

**Target Engine:** PostgreSQL 18.6  
**Migration:** `database/migrations/DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql`

---

## 1. Schema Additions & Constraints

### `public.institutional_cycle_config`
- Stores `ACTIVE_ACADEMIC_CYCLE = '2026/2027'`, `is_active = TRUE`.
- Constraint `chk_institutional_cycle_config_format`: enforces `^\d{4}/\d{4}$` and blocks `%2025/2026%` and `%2024/2025%` when `config_key = 'ACTIVE_ACADEMIC_CYCLE'`.

### `public.audit_authorization_gates` (11 New Columns, 5 New Constraints)
- Columns: `issuing_authority`, `document_title`, `issue_date`, `applicable_unit_code`, `source_document_id`, `source_document_sha256`, `provenance_status`, `attested_by_user_id` (`ON DELETE RESTRICT`), `attested_at_utc`, `attestation_statement`, `revision_number`.
- `chk_audit_auth_gate_provenance_enum`: enforces the 6 valid `provenance_status` values.
- `chk_audit_auth_gate_sha256_hex`: validates optional 64-char hex digest `^[0-9a-fA-F]{64}$`.
- `chk_audit_auth_gate_authorized_provenance`: forbids `authorization_status = 'AuthorizedByReference'` unless `provenance_status IN ('QmAttestedWithSupportingDocument', 'ExternallyVerified')` and all required provenance & QM attestation columns are populated and non-trivial.
- `chk_audit_auth_gate_no_placeholder_ref` & `chk_audit_auth_gate_no_placeholder_doc_id`: block `TOP-0365`, `TOP0365`, `PLACEHOLDER`, `TBD`, `PENDING`, `TEST`, `DUMMY`, `000000`, `XXXXXX`, etc.

### `public.official_audit_reports` (11 Snapshot Columns + Constraint)
- Columns: `authorization_gate_id`, `authorization_status_snapshot`, `authorization_ref_snapshot`, `authorization_cycle_snapshot`, `authorization_unit_snapshot`, `authorization_provenance_snapshot`, `authorization_issuing_authority_snapshot`, `authorization_doc_title_snapshot`, `authorization_source_doc_id_snapshot`, `authorization_source_sha256_snapshot`, `authorization_attested_at_snapshot`.
- `chk_official_report_finalized_auth_snapshot`: guarantees a `Finalized` official report always carries a non-null, internally consistent provenance snapshot.

---

## 2. Triggers & Immutability Enforcement (`SQLSTATE 23514`)

| Trigger / Function | Table | Enforcement Guarantee |
|---|---|---|
| `trg_dev09_prevent_gate_event_mutation` / `fn_dev09_prevent_gate_event_mutation()` | `audit_authorization_gate_events` | Blocks `UPDATE` and `DELETE` even for superuser (`DEV09_GATE_EVENT_IMMUTABLE`, `SQLSTATE 23514`). Combined with `GRANT SELECT, INSERT` only for `zu_iso_user` & `zu_iso_test_user` (returning `42501` at role privilege layer before trigger execution). |
| `trg_dev09_enforce_auth_gate_invariants` / `fn_dev09_enforce_auth_gate_invariants()` | `audit_authorization_gates` | Enforces `DEV09_GATE_FROZEN_AFTER_FINALIZATION` (zero updates of any column once a `Finalized` report exists), `DEV08_DIAGNOSTIC_PROMOTION_FORBIDDEN`, `DEV09_UNIT_MISMATCH`, `DEV09_HISTORICAL_REF_FORBIDDEN`, `DEV09_HISTORICAL_CYCLE_FORBIDDEN`, exact match against `fn_dev09_get_active_academic_cycle()`, and `DEV09_PROVENANCE_REQUIRED`. |
| `trg_official_report_require_authorized_gate` / `fn_dev08_require_authorized_gate_for_report()` | `official_audit_reports` | Blocks `Finalized` report without active-cycle, unit-matched, provenance-verified gate (`DEV08_REPORT_FINALIZATION_REQUIRES_CURRENT_AUTHORIZATION`) or if snapshot fields diverge from gate (`DEV09_REPORT_SNAPSHOT_MISMATCH`). |
| `trg_audit_closure_require_authorized_gate` / `fn_dev08_require_authorized_gate_for_closure()` | `audits` | Blocks transition to `Closed` without matching active-cycle provenance gate and consistent finalized report snapshot (`DEV08_AUDIT_CLOSURE_REQUIRES_CURRENT_AUTHORIZATION`, `DEV09_CLOSURE_SNAPSHOT_MISMATCH`). |
| `trg_dev09_prevent_audit_scope_mutation_after_report` / `fn_dev09_prevent_audit_scope_mutation_after_report()` | `audits` | Freezes `organizational_unit_id` and `audit_cycle_id` once a `Finalized` official report exists (`DEV09_AUDIT_SCOPE_FROZEN_AFTER_FINALIZATION`). |

All PostgreSQL functions set `SET search_path = pg_catalog, pg_temp` for `SqlPayloadLexicalScanner` and search-path hardening compliance.

---

## 3. Direct Database Verification Evidence

- `Dev09PostgreSqlProvenanceIntegrationTests` confirmed `SQLSTATE 23514` on un-provenanced `AuthorizedByReference` insert, wrong cycle (`2027/2028`), wrong unit, post-finalization gate mutation, post-finalization audit scope mutation, mismatched finalized report snapshot, and `SQLSTATE 42501` (`insufficient_privilege`) for ordinary app role `UPDATE`/`DELETE` on `audit_authorization_gate_events`.
- Direct `psql` execution as `postgres` superuser on disposable PostgreSQL 18.6 (`127.0.0.1:55439`) confirmed trigger blocking with `SQLSTATE 23514` (`DEV09_GATE_EVENT_IMMUTABLE`) for both `UPDATE` and `DELETE` on `audit_authorization_gate_events`.

