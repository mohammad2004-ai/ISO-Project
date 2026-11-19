# Remediation Execution Log

## Environment Baseline
- **PostgreSQL Engine:** PostgreSQL 18.6 (`C:\Program Files\PostgreSQL\18\bin\postgres.exe`)
- **Isolated Test Cluster:** Loopback-only `127.0.0.1:55433`, data directory under `%TEMP%\zu_iso_v1_remedy_20261113\data`, superuser `verify_dba`, runtime app role `zu_iso_test_user`, scanner role hierarchy `zu_iso_scanner_service` (`NOLOGIN`) -> `zu_iso_scanner_worker` (`LOGIN`, trusted identity `'zu-clamav-daemon'` / `'ClamAV'`).
- **Host Safety:** Host PostgreSQL on port `5432` was never stopped, modified, or queried.

## Chronological Changes Applied

1. **`V1-PG-01` Schema & Pre-A12 Migration**
   - Created `database/migrations/PRE_A12_EVIDENCE_VERSIONS_AUDIT_ID_MIGRATION.sql` (adds nullable `evidence_versions.audit_id UUID REFERENCES public.audits(id) ON DELETE RESTRICT` + `idx_evidence_versions_audit_id`).
   - Created `database/migrations/PRE_A12_EVIDENCE_VERSIONS_AUDIT_ID_ROLLBACK.sql` (fail-closed rollback refusing drop if downstream V14/V14.1 functions exist or non-NULL `audit_id` rows exist).
   - Updated `scripts/init_schema_and_seed.sql` to include `audit_id` and `idx_evidence_versions_audit_id` for clean greenfield initialization.

2. **`V1-PG-02` EF Core LINQ Ordinal Translation Fix**
   - Updated `backend/ZU.IsoSystem.Api/Services/AuditService.cs` (`EnsureFrozenScopeSnapshotAsync`) to materialize requirements with `.ToListAsync()` prior to `.OrderBy(r => r.RequirementCode, StringComparer.Ordinal)`.
   - Added `V1_Pg02_ScopeRatify_ExecutesAgainstPostgresWithoutOrdinalTranslationError` in `backend/ZU.IsoSystem.Api.Tests/AuditTransitionTests.cs`.

3. **`V1-PG-03` Task 02-A12 SQL Fixes**
   - Updated `database/migrations/TASK_02_A12_FINAL_MIGRATION.sql` and `database/migrations/TASK_02_A12_FINAL_ROLLBACK.sql`:
     - Declared `v_post_*_oid OID;` variables in Block 2.
     - Cast `a.attname::text` in all `array_agg(...)` calls (`name[] <> text[]` PG18 fix).
     - Replaced `rel.col = ANY((SELECT ...))` with `EXISTS (...) AND array_length(con.conkey, 1) > 1`.

4. **V14.1 SQL, Gateway & Scanner Integration Test PG18 Fixes**
   - Updated `database/migrations/V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql` (`'NonApplicable'` -> `'NotApplicable'`).
   - Updated `database/migrations/V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS.sql` (scan check constraint tokens aligned to `['Failed', 'Quarantined', 'Revoked', 'Superseded']`; replaced `pg_get_function_identity_arguments(p.oid)` with `oidvectortypes(p.proargtypes)`).
   - Updated `backend/ZU.IsoSystem.Api/Services/Security/NpgsqlAuthoritativeSecurityScanGateway.cs` (guarded `pg_has_role(...)` checks with `EXISTS (SELECT 1 FROM pg_roles ...)`).
   - Updated `backend/ZU.IsoSystem.Api.Tests/V14_1_ScannerPostgreSqlIntegrationTests.cs` (`oidvectortypes(p.proargtypes)` lookup and microsecond tick truncation `ticks - (ticks % 10)` for `TIMESTAMPTZ` comparison).

5. **`V1-PG-07` CAP Stage A/B Post-V14.1 Separation & Custom Role GUC**
   - Updated `database/migrations/V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql` to support optional validated `zu.runtime_app_role` GUC alongside default `ARRAY['zu_iso_user', 'zu_iso_test_user']`.
   - Created `database/migrations/V14_CAP_STAGE_AB_POST_V14_1_MIGRATION.sql` (Stage A/B CAP objects preserving V14.1 evidence/scan triggers, with `zu.runtime_app_role` GUC support) and `database/migrations/V14_CAP_STAGE_AB_POST_V14_1_ROLLBACK.sql` (fail-closed rollback refusing drop if CAP tables are non-empty).

6. **`V1-PG-08` Seed Order Hardening**
   - Updated `scripts/seed_synthetic_test_users.sql` with canonical execution sequence documentation and self-healing `DO $$` `COALESCE` credential backfill.

7. **Backend Concurrency Fix & Pre-Hardening Test-Fixture Alignment**
   - Fixed `backend/ZU.IsoSystem.Api/Services/AuditService.cs` (`CreateAuditAsync`): detached `transition` before `audit` on `23505` `uq_transition_idempotency` retry recovery.
   - Aligned pre-hardening tests without relaxing security/DB constraints in:
     - `backend/ZU.IsoSystem.Api.Tests/ApiIntegrationTests.cs` (`T23`, `T25_Login_WithBoundaryWhitespace`)
     - `backend/ZU.IsoSystem.Api.Tests/QualityOfficerTests.cs` (`RemoveOfficer_NewLoginAfterRemoval...` `'4201'` -> `'42015'`)
     - `backend/ZU.IsoSystem.Api.Tests/EvidenceManagementTests.cs` (`EvaluateSufficiency_RejectsNonQualityManagerWith403_AndBlocksUnscannedVersionWith422`)
     - `backend/ZU.IsoSystem.Api.Tests/AuditTransitionTests.cs` (`DisabledTransitions_T03_Through_T09`, `T07_...`, `V1_Pg02_...`)
     - `backend/ZU.IsoSystem.Api.Tests/AuditCyclesAndHierarchyTests.cs` (transition-guarded cleanup)
     - `backend/ZU.IsoSystem.Api.Tests/AuditSchedulingTests.cs` (transition-guarded cleanup)
     - `backend/ZU.IsoSystem.Api.Tests/DashboardAndFilteringTests.cs` (`HealthCenterUnitId` pilot scope + transition-guarded cleanup)

