# PostgreSQL Preflight & Safety Isolation Report — V1

**Verification Phase:** Comprehensive PostgreSQL & Backend Integration Verification — V1  
**Target Repository:** `c:\Users\moham\Desktop\ISO Frontend`  
**Target PostgreSQL Engine:** PostgreSQL 18.6 (`x86_64-windows`, compiled by `msvc-19.44.35229`, 64-bit)  
**Final Verdict Classification:** `POSTGRESQL V1 INTEGRATION PARTIALLY VERIFIED — EXPLICIT GAPS REMAIN`

---

## 1. Host & Existing PostgreSQL Inspection (Non-Destructive)

Before initializing any database cluster, the host environment and existing PostgreSQL installation were inspected without contacting or altering the host service:

- **PostgreSQL Client Binary:** `C:\Program Files\PostgreSQL\18\bin\psql.exe`
- **Host Windows PostgreSQL Service:** `postgresql-x64-18` listening on `0.0.0.0:5432` and `::5432` (`OwningProcess=37868`).
- **Isolation Rule Enforced:** Zero connections, queries, schema changes, or configuration changes were executed against port `5432`, database `zu_iso_db`, or database `zu_iso_test_db`.

---

## 2. Isolated Disposable PostgreSQL 18.6 Cluster Setup

A completely separate, disposable cluster was initialized under the user's temporary workspace folder:

- **Cluster Data Directory:** `C:\Users\moham\AppData\Local\Temp\zu_iso_v1_pg18_20261113_2130\data`
- **Initialization Command:** `initdb.exe -A scram-sha-256 --encoding=UTF8 --locale=C -U verify_dba`
- **Network Binding:** Strictly loopback `127.0.0.1:55432`
- **Start Timestamp (`pg_postmaster_start_time`):** `2026-11-13 21:29:46.882731+03`
- **Stop Timestamp:** `2026-11-13 22:10:54+03` (`pg_ctl.exe stop -m fast` -> `server stopped`)

### Verified Server Identity Query Output

- `version()`: `PostgreSQL 18.6 on x86_64-windows, compiled by msvc-19.44.35229, 64-bit`
- `inet_server_addr()`: `127.0.0.1`
- `inet_server_port()`: `55432`
- **Cluster Databases Created:** `postgres`, `template0`, `template1`, `zu_iso_v1_verify_20261113_2130`

### Least-Privilege Verification Role

- **Superuser DBA Role (cluster bootstrap only):** `verify_dba`
- **Application Runtime Role:** `zu_iso_v1_verify_role` created with `LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT`
- **Target Verification Database:** `zu_iso_v1_verify_20261113_2130`

---

## 3. Isolated .NET Backend Launch Configuration

During Phase 4, Phase 5, and Phase 6 API verification, `ZU.IsoSystem.Api` was started against the isolated cluster using process-scoped environment configuration:

- **HTTP Listener:** `http://127.0.0.1:5199`
- **Primary Connection Env (`ISO_DATABASE_CONNECTION_STRING`):** Bound to `127.0.0.1:55432`, database `zu_iso_v1_verify_20261113_2130`, user `zu_iso_v1_verify_role`.
- **Auth Configuration:** `JWT_SECRET_KEY` injected per process; `DEV_AUTH_ALLOW` / `DEV_AUTH_SECRET` observed in `AuthService.cs` (`L1-170`).
- **Scanner Boundary Configuration:** Configured via `UniversityScannerHttpIntegrationSettings.cs` (`ContractStatus="PENDING_UNIVERSITY_INTEGRATION_CONTRACT"`, `RequiredUniversityAuthenticationScheme="UniversityScannerAuth"`, no `UniversityScannerAuth` registered in `Program.cs`).
- **Cross-Restart Check:** First API daemon (`task-10450`) stopped cleanly; fresh API daemon (`task-10500`) started on `http://127.0.0.1:5199` against the same `127.0.0.1:55432` cluster and verified persistent state.

---

## 4. Test Suite Inventory & Safety Guards Encountered

Discovery across `backend\ZU.IsoSystem.Api.Tests\ZU.IsoSystem.Api.Tests.csproj` identified **9 PostgreSQL-dependent test suites** (`[Collection("DatabaseIntegrationTests")]`) totaling **151 tests**:

1. `ApiIntegrationTests` (`25` tests)
2. `AuditCyclesAndHierarchyTests` (`8` tests)
3. `AuditSchedulingTests` (`24` tests)
4. `AuditTransitionTests` (`34` tests)
5. `DashboardAndFilteringTests` (`10` tests)
6. `EvidenceHardeningAndConcurrencyTests` (`11` tests)
7. `EvidenceManagementTests` (`19` tests)
8. `QualityOfficerTests` (`17` tests)
9. `V14_1_ScannerPostgreSqlIntegrationTests` (`3` tests)

### Safety Guard Findings (Hardcoded Test Database Names)

- `TestWebApplicationFactory.cs` (`L1-245`) hardcodes `ApprovedTestDatabaseName="zu_iso_test_db"` and `ApprovedTestUsername="zu_iso_test_user"`. Executing against `zu_iso_v1_verify_20261113_2130` aborted immediately at fixture startup with `FATAL SECURITY BREACH: The configured test database is 'zu_iso_v1_verify_20261113_2130'.`
- `V14_1_ScannerPostgreSqlIntegrationTests.cs` (`L1-280`) rejects any database other than `zu_iso_test_db` or `zu_iso_test_db_*`, aborting with `SAFETY ABORT: Target database 'zu_iso_v1_verify_20261113_2130' is rejected; only 'zu_iso_test_db' or disposable 'zu_iso_test_db_*' is allowed.`
- Both SQL V14.1 scripts (`V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql` and `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql`) similarly hardcode `'zu_iso_test_db'` as the sole allowed target database name, preventing clean execution on timestamped disposable verification databases without modifying scripts.

---

## 5. Clean Shutdown & Post-Run Isolation Verification

- Both temporary daemons (`postgres.exe` isolated cluster `task-10395` and API `task-10500`) were cleanly shut down.
- TCP listener verification confirmed ports `55432` and `5199` are closed and only host PostgreSQL port `5432` (`OwningProcess=37868`) remains listening.
- Repository safety rule preserved: zero modifications made to application code, SQL scripts, tests, configurations, `secrete/`, prior reports, or sibling repository `C:\Users\moham\Desktop\رر`.
