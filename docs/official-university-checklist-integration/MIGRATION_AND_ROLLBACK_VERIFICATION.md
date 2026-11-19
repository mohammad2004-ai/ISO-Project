# DEV-07 Migration & Rollback Verification Report

**Target Engine:** PostgreSQL 18.6 (disposable isolated instance on `127.0.0.1:55436`, database `zu_iso_test_db`)  
**Migration Script:** [DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_MIGRATION.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/database/migrations/DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_MIGRATION.sql)  
**Rollback Script:** [DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_ROLLBACK.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/database/migrations/DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_ROLLBACK.sql)

---

## 1. Forward Migration & Idempotency Verification

1. **Initial Schema Creation & Catalog Seed:**
   Executed with `psql -v ON_ERROR_STOP=1` as DBA (`verify_dba`):
   - Created 12 tables, partial & regular unique indexes, `CHECK` constraints, 2 altered tables (`audit_findings`, `official_audit_reports`), `fn_dev07_prevent_destructive_delete()` trigger function, 7 `BEFORE DELETE` triggers, and least-privilege `GRANT` statements for `zu_iso_test_user` / `zu_iso_user`.
   - Seed counts observed directly via `INSERT` and `SELECT count(*)` queries:
     - `institutional_checklists`: **1**
     - `institutional_audit_domains`: **13** (`9` `Shared` `A01`–`A09` + `4` `UnitSpecific` `HEALTH_CENTER` `H01`–`H04`)
     - `institutional_checklist_questions`: **31** (`24` Shared + `7` `HEALTH_CENTER`)
     - `institutional_required_evidence_items`: **36** (`28` Shared + `8` `HEALTH_CENTER`)
     - `institutional_question_required_evidence`: **90** domain-scoped M:N links
     - `institutional_historical_records`: **7** (`TOP-0365`, `TOP-0367`, `TOP-0563`, `TOP-0564`, `TOP-0585`, `TOP-0876`, `TOP-1556`)
2. **Pass 2 Idempotency Check:** Re-ran `DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_MIGRATION.sql` immediately against the already-migrated database:
   - Exited `0` with `ON_ERROR_STOP=1`.
   - Seed `INSERT ... ON CONFLICT (id) DO NOTHING` produced `INSERT 0 0` across all 6 tables (zero duplicate rows).

---

## 2. Fail-Closed Non-Empty Data Rollback Guard Verification

Executed `DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_ROLLBACK.sql` when persisted test operational records existed after integration tests:
- **Observed Result:** Aborted cleanly inside transaction with exit code `3`:
  `ERROR: DEV07_ROLLBACK_ABORTED_NON_EMPTY_DATA: Persisted DEV-07 operational records exist [audit_checklist_assessments=1 audit_checklist_evidence_slot_observations=1 audit_checklist_finding_links=1 audit_authorization_gates=1 official_audit_report_recommendations=1 audit_findings.checklist_question_id=1].`
- Proves the rollback script cannot silently destroy recorded audit work.

---

## 3. Clean Rollback & Re-Application Verification

Executed `DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_ROLLBACK.sql` on the pristine migrated database (`0` operational DEV-07 rows):
- **Observed Result:** Exited `0`: dropped all 7 triggers, `fn_dev07_prevent_destructive_delete()`, `official_audit_reports` DEV-07 columns/constraints, `audit_findings.checklist_question_id` (`iso_requirement_id` restored to `NOT NULL`), and all 12 `institutional_*` / `audit_checklist_*` / `audit_authorization_gates` / `official_audit_report_recommendations` tables.
- Post-rollback `to_regclass(...)` checks returned `NULL` across all inspected DEV-07 tables (`||||`).
- Re-applied `DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_MIGRATION.sql` cleanly (`INSERT 0 1`, `INSERT 0 13`, `INSERT 0 31`, `INSERT 0 36`, `INSERT 0 90`, `INSERT 0 7`) followed by a second idempotent re-run (`INSERT 0 0`), confirming clean round-trip reversibility.

