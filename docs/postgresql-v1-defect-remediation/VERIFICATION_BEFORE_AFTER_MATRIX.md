# Verification Before / After Matrix

| Verification Dimension | Before Remediation (Baseline PG Phase) | After Remediation (PG 18.6 Reverification) |
|---|---|---|
| `evidence_versions.audit_id` (`V1-PG-01`) | Missing in all SQL files (`42703` HTTP 500 across evidence, reports, dashboard) | Created via `PRE_A12_EVIDENCE_VERSIONS_AUDIT_ID_MIGRATION.sql` & `scripts/init_schema_and_seed.sql`; live `/upload`, `/versions`, `/report`, `/dashboard/metrics` return HTTP `200`; fail-closed rollback verified |
| `POST /api/v1/audits/{id}/scope/ratify` (`V1-PG-02`) | HTTP 500 `InvalidOperationException` (`StringComparer.Ordinal` LINQ translation) | `.OrderBy` runs in memory after `.ToListAsync()`; PG integration test (`AuditTransitionTests`) & live API return `400 T04_CATALOG_NOT_RATIFIED` cleanly without HTTP 500 |
| `TASK_02_A12_FINAL_MIGRATION.sql` & Rollback (`V1-PG-03`) | Exited `3` (`v_post_audits_oid` undeclared; PG18 `name[] <> text[]`; composite FK check bug) | Forward -> Rollback -> Re-Apply all exit `0` on PG 18.6; all 5 inbound `audits` FKs hardened (`ON DELETE RESTRICT`) |
| V14.1 Preflight / Migration / Postflight (`V1-PG-04`, `V1-PG-05`) | Blocked (`zu_iso_v1_verify_*`); PG18 token & `oidvectortypes` mismatches; `pg_has_role` crash if `zu_iso_user` absent | Executed cleanly on disposable PG 18.6 `zu_iso_test_db` (`NOTICE: POSTFLIGHT_PASS`), guarded `pg_has_role`, aligned `'NotApplicable'` |
| Quality Officer Cross-Unit Governance (`V1-PG-06`) | Flagged as open question regarding `HEALTH_CENTER` vs university-wide scope | Confirmed `FalsePositive_Or_CompliantByDesign` (central university-wide QO appoint/remove across `FAC_IT` verified by `17/17` tests & live API `201`/`200`) |
| CAP Privilege Scope & Post-V14.1 Separation (`V1-PG-07`) | Hardcoded `ARRAY['zu_iso_user', 'zu_iso_test_user']` + full `V14_CONSOLIDATED` overwrote V14.1 triggers | Validated `zu.runtime_app_role` GUC + `V14_CAP_STAGE_AB_POST_V14_1_MIGRATION.sql` / `_ROLLBACK.sql` verified preserving V14.1 triggers |
| Seed Execution Order (`V1-PG-08`) | Out-of-order execution left synthetic users with NULL `employee_number` & `password_hash` | Canonical ordering documented + self-healing `COALESCE` block in `scripts/seed_synthetic_test_users.sql`; `6/6` seeded users verified |
| Concurrent Audit Idempotency Recovery (`V1-PG-10` / `AuditService.cs:270`) | Detached principal `audit` before dependent `transition` on `23505` -> HTTP 500 `InvalidOperationException` | Dependent `transition` detached first; `AuditSchedulingTests` (`24/24`) & `DashboardAndFilteringTests` (`10/10`) pass 100% |
| PostgreSQL Integration Suites (9 suites) | `0/9` runnable cleanly (`151` tests excluded/failing on baseline) | **`9/9` suites (`152/152` tests) PASSED** on real PG 18.6 (`127.0.0.1:55433`) |
| Offline `.NET` Unit/Mocked Tests | `313/313` passed | **`313/313` PASSED** (total backend: **`465/465` PASSED**) |
| Frontend Checks (`frontend/`) | `56/56` Vitest | **`56/56` Vitest PASSED**, **`0` oxlint errors**, **`vite build` PASSED** |
| External University Scanner Contract (`V1-PG-09`) | Pending external contract (fails closed HTTP `403`) | Unchanged (`Pending External Contract`; fail-closed preserved) |

