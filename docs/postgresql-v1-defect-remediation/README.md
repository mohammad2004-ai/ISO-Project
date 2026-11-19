# ZU-ISO-System — PostgreSQL V1 Defect Remediation & Reverification Deliverables

This folder documents the controlled remediation, real PostgreSQL 18.6 execution, migration rollback/forward testing, full `.NET` + Vitest test verification, and live API runtime verification for all defects recorded in `docs/comprehensive-postgresql-backend-verification/V1_INTEGRATION_DEFECT_REGISTER.csv`, plus additional PostgreSQL 18.6 runtime and migration defects uncovered during execution.

All PostgreSQL tests ran strictly against an isolated disposable PostgreSQL 18.6 instance bound to `127.0.0.1:55433` (`zu_iso_test_db` and disposable scratch databases), leaving host port `5432`, host databases, `secrete/`, and git commit history completely untouched.

## Deliverables Index

1. [README.md](./README.md) — Index and overview of deliverables.
2. [DEFECT_ROOT_CAUSE_AND_CHANGE_PLAN.md](./DEFECT_ROOT_CAUSE_AND_CHANGE_PLAN.md) — Root-cause analysis, governance classification (`V1-PG-06`), and remediation plan for `V1-PG-01`..`V1-PG-09` plus newly discovered PG18 defects.
3. [REMEDIATION_EXECUTION_LOG.md](./REMEDIATION_EXECUTION_LOG.md) — Chronological engineering log of all SQL, C#, test-harness, and script changes.
4. [POSTGRESQL_MIGRATION_REVERIFICATION_REPORT.md](./POSTGRESQL_MIGRATION_REVERIFICATION_REPORT.md) — Canonical migration order, rollback/re-apply results, and PostgreSQL 18.6 schema/trigger/privilege verification.
5. [INTEGRATION_SUITE_REVERIFICATION_REPORT.md](./INTEGRATION_SUITE_REVERIFICATION_REPORT.md) — Full results for all 9 `[Collection("DatabaseIntegrationTests")]` suites (`152/152` passed) and offline unit/mocked `.NET` suite (`313/313` passed).
6. [LIVE_API_AND_E2E_REVERIFICATION_REPORT.md](./LIVE_API_AND_E2E_REVERIFICATION_REPORT.md) — Live `.NET` API endpoint verification, multipart upload, `/scope/ratify`, central QO governance, cross-restart persistence, and frontend Vitest/lint/build results.
7. [VERIFICATION_BEFORE_AFTER_MATRIX.md](./VERIFICATION_BEFORE_AFTER_MATRIX.md) — Side-by-side comparison of pre-remediation vs post-remediation outcomes.
8. [V1_REMEDIATED_DEFECT_REGISTER.csv](./V1_REMEDIATED_DEFECT_REGISTER.csv) — Structured CSV register of all tracked defects and final statuses.
9. [FINAL_VERDICT.md](./FINAL_VERDICT.md) — Final acceptance verdict, evidence summary, and remaining external-contract boundary (`V1-PG-09`).

