# Integration & Unit Test Suite Reverification Report

**Execution Target:** Disposable PostgreSQL 18.6 (`127.0.0.1:55433`, `zu_iso_test_db` restored from pristine canonical dump `pristine_zu_iso_test_db.dump`)  
**Total Backend Tests Run After Final Edit:** **465 / 465 Passed (0 Failed, 0 Skipped)**

---

## 1. Full Offline `.NET` Suite

Command: `dotnet test backend\ZU.IsoSystem.Api.Tests\ZU.IsoSystem.Api.Tests.csproj --no-build --filter <excluding 9 DatabaseIntegrationTests classes>`

- **Passed:** `313`
- **Failed:** `0`
- **Skipped:** `0`
- Includes SQL lexical scanner checks across migration payloads (`SqlPayloadLexicalScannerTests`), `AdversarialRemediationTests`, `EvidenceOptionBAndScannerTests`, `DatabaseHardeningRunnerTests`, `Dev04*`, `Dev06AiMasIntegrationTests`, `JwtConfigurationTests`, and `AuditReportServiceTests`.

## 2. All 9 PostgreSQL `[Collection("DatabaseIntegrationTests")]` Suites

Executed sequentially against `zu_iso_test_db` (`zu_iso_test_user` + `zu_iso_scanner_worker` + `ZU_V14_1_DISPOSABLE_TEST_DB=true`):

| # | Test Class | Passed | Failed | Skipped | Exit Code | Key Validations Covered |
|---|---|---:|---:|---:|---:|---|
| 1 | `V14_1_ScannerPostgreSqlIntegrationTests` | 3 | 0 | 0 | 0 | `fn_record_authoritative_security_scan` privilege isolation, trusted scanner identity, `security_scanned_at_utc` |
| 2 | `EvidenceHardeningAndConcurrencyTests` | 11 | 0 | 0 | 0 | Real PG `evidence_versions.audit_id`, storage budget concurrency, Option B scan-state gates |
| 3 | `EvidenceManagementTests` | 19 | 0 | 0 | 0 | Multipart upload, duplicate SHA-256 detection, V1 QM sufficiency exclusivity + unscanned `422` block |
| 4 | `QualityOfficerTests` | 17 | 0 | 0 | 0 | Central QM QO appoint/remove across `FAC_IT`, history lineage, token invalidation & re-login (`42015`) |
| 5 | `AuditTransitionTests` | 35 | 0 | 0 | 0 | Lifecycle transitions (`T-01`, `T-02`, `T-07`, disabled states), idempotency, **`V1-PG-02` `/scope/ratify` PG regression** |
| 6 | `ApiIntegrationTests` | 25 | 0 | 0 | 0 | Health check, auth employee-number logins (4/5/6-digit & whitespace), unit listing, dashboard metrics |
| 7 | `AuditCyclesAndHierarchyTests` | 8 | 0 | 0 | 0 | Audit cycles, unit hierarchy sub-units, cycle conflict idempotency |
| 8 | `AuditSchedulingTests` | 24 | 0 | 0 | 0 | Audit scheduling, conflict detection, **concurrent identical request `23505` recovery (`AuditService.cs:270` fix)** |
| 9 | `DashboardAndFilteringTests` | 10 | 0 | 0 | 0 | Dashboard metric deltas, `HEALTH_CENTER` pilot scoping, status/unit filtering, 10x concurrent request burst |
| **Total** | **9 / 9 PostgreSQL Suites** | **152** | **0** | **0** | **0** | **100% Pass Rate** |

