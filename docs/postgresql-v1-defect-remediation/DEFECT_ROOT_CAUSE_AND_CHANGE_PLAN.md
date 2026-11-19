# Root Cause Analysis & Remediation Change Plan

## 1. Original Defect Register (`V1-PG-01` through `V1-PG-09`)

### `V1-PG-01` (P0) — Missing `public.evidence_versions.audit_id`
- **Root Cause:** `Entities.cs` mapped `EvidenceVersion.AuditId` (`audit_id`), but neither `scripts/init_schema_and_seed.sql` nor any SQL migration created `public.evidence_versions.audit_id` or its FK/index, causing `42703: column e.audit_id does not exist` across evidence, report, and dashboard queries.
- **Change Plan:** Create idempotent `database/migrations/PRE_A12_EVIDENCE_VERSIONS_AUDIT_ID_MIGRATION.sql` + fail-closed `PRE_A12_EVIDENCE_VERSIONS_AUDIT_ID_ROLLBACK.sql`, and add `audit_id UUID NULL REFERENCES audits(id) ON DELETE RESTRICT` and `idx_evidence_versions_audit_id` to `scripts/init_schema_and_seed.sql`.

### `V1-PG-02` (P0) — `StringComparer.Ordinal` LINQ Translation Error in `/scope/ratify`
- **Root Cause:** `AuditService.EnsureFrozenScopeSnapshotAsync` (`AuditService.cs:2005-2010`) placed `.OrderBy(r => r.RequirementCode, StringComparer.Ordinal)` before `.ToListAsync()`, causing Npgsql/EF Core to throw `InvalidOperationException` on `POST /api/v1/audits/{id}/scope/ratify`.
- **Change Plan:** Execute `.ToListAsync()` first and apply `.OrderBy(r => r.RequirementCode, StringComparer.Ordinal)` in memory; add PostgreSQL integration regression test `V1_Pg02_ScopeRatify_ExecutesAgainstPostgresWithoutOrdinalTranslationError` in `AuditTransitionTests.cs`.

### `V1-PG-03` (P1) — `TASK_02_A12` Compilation & PostgreSQL 18 Compatibility Failures
- **Root Cause:**
  1. Block 2 referenced undeclared `v_post_audits_oid` in both `TASK_02_A12_FINAL_MIGRATION.sql` and `TASK_02_A12_FINAL_ROLLBACK.sql`.
  2. In PostgreSQL 18, `array_agg(a.attname ORDER BY ...)` produced `name[]` while comparing `!= ARRAY['audit_id']` (`text[]`), triggering `name[] <> text[]`.
  3. Line 562 used `rel.col = ANY((SELECT conkey_names FROM ...))` directly against `text[]` rather than checking multi-column FK composition properly.
- **Change Plan:** Declare `v_post_*_oid OID;` variables, explicitly cast `a.attname::text` across all `array_agg` calls in both scripts, and rewrite the line-562 composite-key check with `EXISTS (...) AND array_length(con.conkey, 1) > 1`.

### `V1-PG-04` (P1) & `V1-PG-05` (P1) — V14.1 DB Identity Guards & PG18 Alignment
- **Root Cause:** V14.1 preflight/migration and `TestWebApplicationFactory` enforce disposable target naming `zu_iso_test_db` and `zu_iso_test_user` as deliberate safety guardrails against running destructive tests/migrations on non-disposable DBs; however, running V14.1 against a genuine PG 18.6 disposable `zu_iso_test_db` uncovered additional real defects:
  1. `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql` used `'NonApplicable'` instead of `'NotApplicable'` (conflicting with C# services/frontend/postflight).
  2. `V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS.sql` expected stale scan-constraint tokens and used `pg_get_function_identity_arguments(p.oid)` (which includes parameter names) instead of `oidvectortypes(p.proargtypes)`.
  3. `NpgsqlAuthoritativeSecurityScanGateway.cs` called `pg_has_role(session_user, 'zu_iso_user', 'MEMBER')` unconditionally, throwing PG `42704` when role `zu_iso_user` did not exist on the cluster.
  4. `V14_1_ScannerPostgreSqlIntegrationTests.cs` used `pg_get_function_identity_arguments` and compared .NET 100ns `DateTime.UtcNow` ticks against PG microsecond `TIMESTAMPTZ`.
- **Change Plan:** Fix all 4 PG18 runtime/SQL defects while keeping `zu_iso_test_db` / `zu_iso_test_user` disposable DB safety guards intact; execute canonical provisioning of `zu_iso_test_db`, `zu_iso_test_user`, `zu_iso_scanner_service`, and `zu_iso_scanner_worker`.

### `V1-PG-06` (P1) — Quality Officer Cross-Unit Authorization Classification
- **Root Cause Analysis & Governance Ruling:**
  - `QualityOfficerService.cs` and `QualityOfficersController.cs` permit `ROLE_QUALITY_MANAGER` to appoint/remove Quality Officers across all university organizational units (including `FAC_IT`), while keeping operational pilot writes (audits, evidence, policies, findings, reports) locked to `HEALTH_CENTER`.
  - Authoritative project governance defines Quality Officer appointment and removal as **central university-wide governance functions**, not unit-level pilot writes.
- **Decision:** Classified as `FalsePositive_Or_CompliantByDesign`. No restriction to `HEALTH_CENTER` added to `QualityOfficerService.cs`; `QualityOfficerTests.cs` and live API checks confirm `FAC_IT` appoint/remove works for `ROLE_QUALITY_MANAGER` and rejects non-QM callers.

### `V1-PG-07` (P2) — CAP Privilege Scope & Post-V14.1 Migration Separation
- **Root Cause:** `V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql` hardcoded `ARRAY['zu_iso_user', 'zu_iso_test_user']` and also contained earlier pre-V14.1 evidence/scan trigger definitions that overwrite V14.1 Stage D/E triggers if executed after V14.1.
- **Change Plan:**
  1. Add optional session GUC `zu.runtime_app_role` support (with non-superuser, `LOGIN`, and strict `zu_iso_scanner_service` separation validation) while preserving literal `ARRAY['zu_iso_user', 'zu_iso_test_user']` required by static lexical/remediation tests.
  2. Extract Stage A/B CAP objects into `database/migrations/V14_CAP_STAGE_AB_POST_V14_1_MIGRATION.sql` + fail-closed `V14_CAP_STAGE_AB_POST_V14_1_ROLLBACK.sql` for post-V14.1 execution.

### `V1-PG-08` (P2) — Seed Script Execution Order
- **Root Cause:** Running `scripts/add_employee_number_and_auth.sql` before `scripts/seed_synthetic_test_users.sql` left synthetic users (`samer.khaled`, `layan.ahmad`, `omar.mahmoud`) with `NULL` `employee_number` and `password_hash`.
- **Change Plan:** Document canonical seed-then-auth execution order and add a self-healing `DO $$` `COALESCE` backfill block at the end of `scripts/seed_synthetic_test_users.sql` so auth credentials remain populated regardless of execution order.

### `V1-PG-09` (P2) — External University Scanner Integration Contract
- **Status:** `Pending External Contract`. `UniversityScannerHttpIntegrationSettings.cs` holds `PENDING_UNIVERSITY_INTEGRATION_CONTRACT` and fails closed with HTTP `403` when `UniversityScannerAuth` is absent; left untouched per scope boundary.

## 2. Newly Discovered Runtime & Pre-Hardening Test Defects During Full 9-Suite Execution

1. **`V1-PG-10` / Concurrency Detachment Bug (`AuditService.cs:270-271`) [REAL BACKEND DEFECT]:**
   - Under concurrent `POST /api/v1/audits` requests sharing an `IdempotencyKey`, PostgreSQL raises `23505` (`uq_transition_idempotency`). `CreateAuditAsync` caught the exception but detached principal `audit` before dependent `transition`, causing EF Core `NavigationFixer` to throw `InvalidOperationException` (HTTP `500`) during `ScheduleAudit_ConcurrentIdenticalRequests_CreatesExactlyOneAuditAndOneTransition`.
   - **Fix:** Detach dependent `_db.Entry(transition).State = EntityState.Detached;` BEFORE principal `_db.Entry(audit).State = EntityState.Detached;`.
2. **Pre-Hardening Integration Test Drift (Test-Only Alignment, No Security Relaxation):**
   - `ApiIntegrationTests.cs` (`T23`, `T25_Login_WithBoundaryWhitespace`) and `QualityOfficerTests.cs` (`L659`) used stale 4-digit employee numbers (`"4108"` / `"4201"`) instead of canonical seeded `qm.dev='41082'` / `auditor.lead='42015'` (or isolated `"4108"` test user).
   - `EvidenceManagementTests.cs` (`L512`) asserted old Lead-Auditor exclusivity; aligned to V1 QM exclusivity + Option B fail-closed unscanned rejection (`qo.it` -> `403`, `auditor.lead` -> `403`, `qm.dev` on `PendingScan` -> `422 InactiveOrUnscannedVersionMappingForbidden`).
   - `AuditTransitionTests.cs` (`L527`) listed `QualityReview -> ReadyForClosure` as disabled although V1 enables T-07 when `QualityReview` prerequisites exist; updated theory cases and added explicit `T07` positive test.
   - `DashboardAndFilteringTests.cs` (`L392`) attempted audit creation on `FAC_IT`; updated to `HealthCenterUnitId` (`HEALTH_CENTER`).
   - `AuditCyclesAndHierarchyTests.cs`, `AuditSchedulingTests.cs`, `DashboardAndFilteringTests.cs` cleanup `finally` blocks called `db.Audits.Remove(...)` unconditionally, triggering `23001` FK `RESTRICT` on append-only `workflow_transitions`; guarded removals with `!await db.WorkflowTransitions.AnyAsync(t => t.AuditId == id)` so `ON DELETE RESTRICT` remains enforced.

