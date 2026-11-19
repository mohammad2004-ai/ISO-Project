# DEV-09 — Full Test & Browser E2E Verification Report

**Verification Date:** 2026-11-14  
**Database Target:** Disposable Isolated PostgreSQL 18.6 (`127.0.0.1:55439`, `zu_iso_test_db` — torn down cleanly after verification; port `5432` / `zu_iso_db` untouched).

---

## 1. Reconciled .NET Automated Test Totals (487 / 487 Unique Tests Passed)

Reconciled programmatically across `.trx` XML files (`dev09_offline.trx`, `dev09_pg_main.trx`, `dev09_pg_v14.trx`) and `dotnet test --no-build --list-tests`:

- **Total Discovered Tests (`--list-tests`):** `487`
- **Combined Executed `.trx` Rows:** `487` (`487` unique `testId`s, `0` duplicates, `0` skipped, `0` failed)

### 1.1 Offline .NET Suite (`dev09_offline.trx` — 330 Passed, 0 Failed, 0 Skipped)

| Test Class | Count |
|---|---:|
| `AdversarialRemediationTests` | 118 |
| `SqlPayloadLexicalScannerTests` | 115 |
| `EvidenceOptionBAndScannerTests` | 28 |
| `JwtConfigurationTests` | 16 |
| `DatabaseHardeningRunnerTests` | 14 |
| `Dev04WorkflowPoliciesAndReportsTests` | 8 |
| `Dev06AiMasIntegrationTests` | 7 |
| `Dev07OfficialChecklistTests` | 7 |
| `Dev09AuthorizationProvenanceTests` | 5 |
| `QualityManagerUiCompletionTests` | 5 |
| `V1Priority5And6Tests` | 4 |
| `Dev08OperationalReadinessGateTests` | 3 |
| **Offline Subtotal** | **330** |

### 1.2 Live PostgreSQL 18.6 Integration Suite (`dev09_pg_main.trx` + `dev09_pg_v14.trx` — 157 Passed, 0 Failed, 0 Skipped)

| Test Class | Result File | Count |
|---|---|---:|
| `AuditTransitionTests` | `dev09_pg_main.trx` | 36 |
| `ApiIntegrationTests` | `dev09_pg_main.trx` | 25 |
| `AuditSchedulingTests` | `dev09_pg_main.trx` | 24 |
| `EvidenceManagementTests` | `dev09_pg_main.trx` | 19 |
| `QualityOfficerTests` | `dev09_pg_main.trx` | 17 |
| `EvidenceHardeningAndConcurrencyTests` | `dev09_pg_main.trx` | 11 |
| `DashboardAndFilteringTests` | `dev09_pg_main.trx` | 10 |
| `AuditCyclesAndHierarchyTests` | `dev09_pg_main.trx` | 8 |
| `Dev07PostgreSqlChecklistIntegrationTests` | `dev09_pg_main.trx` | 2 |
| `Dev08PostgreSqlGateIntegrationTests` | `dev09_pg_main.trx` | 1 |
| `Dev09PostgreSqlProvenanceIntegrationTests` | `dev09_pg_main.trx` | 1 |
| `V14_1_ScannerPostgreSqlIntegrationTests` | `dev09_pg_v14.trx` | 3 |
| **PostgreSQL Integration Subtotal** | | **157** |

*(Note: `V14_1_ScannerPostgreSqlIntegrationTests` was executed on a freshly reset baseline with 1 prerequisite audit & evidence document and 0 version/mapping/scan-event rows; the 11 main PG suites ran after a clean DB reset, followed by a `psql` superuser trigger check confirming `SQLSTATE 23514` on `UPDATE`/`DELETE` to `audit_authorization_gate_events`.)*

---

## 2. Frontend Unit, Lint & Production Build Verification

- **`npm --prefix frontend run test` (`Vitest` v5.0.5):** **9 test files, 63 tests passed, 0 failed** (`5.97s`), including updated `AuditChecklistModal.test.tsx` (3 tests) and `AuditReportModal.test.tsx` (4 tests).
- **`npm --prefix frontend run lint` (`oxlint`):** **0 errors** across 40 files (30 pre-existing non-blocking warnings).
- **`npm --prefix frontend run build` (`tsc -b && vite build`):** **Succeeded (`0` errors, built in `858ms`)**.

---

## 3. Full-Stack Playwright Chromium E2E Verification (`13 / 13` Passed)

Executed against live React UI (`127.0.0.1:5174`) -> `.NET 10 API` (`127.0.0.1:5299`) -> `PostgreSQL 18.6` (`127.0.0.1:55439`, freshly reset before Part 1, with API daemon restarted cleanly before Spec 05):

| Spec | Scope | Passed / Total |
|---|---|---:|
| `01-auth-and-governance.spec.ts` | Invalid login, QM reload/logout, role boundaries (`403`), exclusive QO handover lineage, non-pilot read-only mode | 5 / 5 |
| `02-standards-and-scope.spec.ts` | Honest empty ISO 21001:2025, `PENDING` decree rejection on ISO 9001:2015, synthetic catalog scope freeze | 3 / 3 |
| `03-health-center-full-workflow-and-scanner.spec.ts` | Full `Draft -> Closed` `HEALTH_CENTER` workflow with simulated scanner, sequential CAP, policy links, staged provenance gate, finalized report | 1 / 1 |
| `04-rtl-ltr-visual.spec.ts` | Arabic RTL & English LTR visual layout check at `1440px` and `1024px` | 2 / 2 |
| `06-official-checklist-and-report-alignment.spec.ts` | 13-domain / 31-question official checklist, `TOP-0365` rejection, full DEV-09 provenance gate, 10-section report, PDF & DOCX exports | 1 / 1 |
| `05-restart-persistence.spec.ts` *(post API restart)* | Cross-restart verification of closed audit, files on disk, QO state, CAP ledger, finalized report snapshot | 1 / 1 |
| **Combined Playwright E2E** | **All 6 Spec Files (`results-pre-restart.json` + `results-post-restart.json`)** | **13 / 13** |

