# TASK V2-11.1 — Native JSON Test Infrastructure Remediation & Full-Stack Verification Report

**Date:** 2026-11-27  
**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `antigravity/v2-11-1-native-json-test-infrastructure`  
**Isolated Worktree:** `c:\Users\moham\Desktop\ISO-V2-11-1`  
**Frozen Baseline SHA:** `88730f88413cbb1dc320b49c7d3075980cf639a1`  
**Code Commit SHA:** `ff8e8b3d4c1aabacbbdf171f218c548cd1104caa`  

---

## 1. Initial Forensic Findings & Root Causes

Running `AuditSchedulingTests` in a clean detached worktree (`c:\Users\moham\Desktop\ISO-V2-11-1`) reproduced the exact startup failure:

> `ZU.IsoSystem.Api.Infrastructure.JsonStorage.JsonStorageConstraintException : UserRoleAssignment 'ab187c55-bd7a-42fc-862d-eb0151bcc32f' references nonexistent OrganizationalUnitId '33333333-3333-3333-3333-333333333333'.`

**Root Causes Identified:**
1. **Untracked `.dump` Dependency:** `TestWebApplicationFactory` and `Program.cs` relied on `database/backups/zu_iso_db.dump` to seed baseline organizational units, standards, audit cycles, and dev/test users. In a clean Git worktree, `zu_iso_db.dump` is absent, leaving `OrganizationalUnits`, `Users`, `IsoStandards`, and `AuditCycles` empty while `TestWebApplicationFactory.EnsureTestFixturesAndBaselineAudits` still inserted `UserRoleAssignment` referencing `33333333-3333-3333-3333-333333333333` (`FAC_IT`).
2. **Missing Baseline ISO Clauses/Requirements & QO Appointment:** Downstream integration/E2E tests expected `ISO_9001_2015` clauses/requirements (`4.1` / `REQ-9001-4.1-A` and `5.2` / `REQ-9001-5.2-A`), `ISO_21001_2025` (0 requirements), `DEAN_QUALITY` (`22222222-...`), `24` direct child units under `PRESIDENCY`, and an active `QualityOfficerAppointment` for `qo.it` (`43108`) on `FAC_IT`.
3. **Dump-Coupled Native JSON Latency Test:** `JsonStorageEngineAndMigrationTests.LatencyBenchmarks_ReadQueryWriteAndConcurrency_MeetSubSecondTargets` called `ResolveDumpPath()` solely to populate test records before benchmarking Native JSON reads/writes.

---

## 2. Files Changed & Reasons

| File | Reason |
|---|---|
| `backend/ZU.IsoSystem.Api/Services/Security/DevelopmentBaselineFixtureSeeder.cs` | Canonical, dump-free, PostgreSQL-free baseline fixture seeder (strictly blocked in `Production` via `DEV_BASELINE_FORBIDDEN_IN_PRODUCTION`); seeds units before role assignments, `ISO_9001_2015` + `4.1`/`5.2` requirements, `ISO_21001_2025`, `CYCLE-2025-2026`, dev accounts, and `FAC_IT` `QualityOfficerAppointment`. |
| `backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonStorageOptions.cs` | Added `GetDefaultApplicationStorageRootPath()` for explicit fail-fast isolation checks. |
| `backend/ZU.IsoSystem.Api/Program.cs` | Invokes `DevelopmentBaselineFixtureSeeder` when `Users.Count == 0` in `Development` with `ZU_ALLOW_DEV_USER_SEED=true` (enabling clean-worktree E2E without `.dump`). |
| `backend/ZU.IsoSystem.Api.Tests/NativeJsonBaselineTestFixture.cs` | Delegates test fixture seeding to `DevelopmentBaselineFixtureSeeder`. |
| `backend/ZU.IsoSystem.Api.Tests/TestWebApplicationFactory.cs` | Removed `ResolveBaselineDumpPath()` / `zu_iso_db.dump` coupling, wired `NativeJsonBaselineTestFixture` + `SyntheticV2TestUsers`, and added fail-fast `TEST_STORAGE_ISOLATION_VIOLATION` guards against targeting the default application storage root. |
| `backend/ZU.IsoSystem.Api.Tests/JsonStorageEngineAndMigrationTests.cs` | Updated `LatencyBenchmarks_ReadQueryWriteAndConcurrency_MeetSubSecondTargets` to seed via `NativeJsonBaselineTestFixture` instead of `zu_iso_db.dump`. |
| `backend/ZU.IsoSystem.Api.Tests/NativeJsonTestInfrastructureTests.cs` | Added tests proving `DevelopmentBaselineFixtureSeeder` aborts in `Production` and `TestWebApplicationFactory` allocates an isolated temp directory distinct from `GetDefaultApplicationStorageRootPath()`. |
| `docs/v2/reviews/TASK_V2-11-1_NATIVE_JSON_TEST_INFRASTRUCTURE_AND_E2E_REPORT.md` | This engineering report. |

---

## 3. Native JSON Fixture Design & Storage Isolation Evidence

- **Per-Factory Temp Root:** Each `TestWebApplicationFactory` allocates `Path.Combine(Path.GetTempPath(), $"zu-iso-test-json-{Guid.NewGuid():N}")` and aborts with `TEST_STORAGE_ISOLATION_VIOLATION` if it ever matches `JsonStorageOptions.GetDefaultApplicationStorageRootPath()`.
- **Strict Referential Ordering:** `DevelopmentBaselineFixtureSeeder` persists all 25 `OrganizationalUnit` records before creating `User`, `UserRoleAssignment`, `QualityOfficerAppointment`, `IsoStandard`, `IsoClause`, `IsoRequirement`, and `AuditCycle` records, preserving all `JsonIntegrityValidator` constraints.
- **Playwright E2E Isolation:** E2E runs used explicit temporary roots (`%TEMP%\zu-iso-e2e-v2111` and `%TEMP%\zu-iso-e2e-v2111-restart`), loopback API `http://127.0.0.1:5299`, and isolated Vite `http://127.0.0.1:5175`.

---

## 4. Verification Commands & Exact Results

| Suite | Command / Environment | Result | Notes |
|---|---|---|---|
| **Backend Complete Suite** (`ff8e8b3d4c1aabacbbdf171f218c548cd1104caa`) | `$env:ZU_AI_PYTHON_EXE="c:\Users\moham\Desktop\ISO Frontend\ai-service\.venv\Scripts\python.exe"; dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --verbosity minimal` | **776 / 777 Passed** (`1` Failed, `0` Skipped, `4m 57s`) | Only failure: `JsonStorageEngineAndMigrationTests.PostgreSqlDumpMigration_RoundTripFromZuIsoDump_ValidatesCountsPrimaryKeysAndIntegrity` (`FileNotFoundException: database/backups/zu_iso_db.dump`), classified as **historical PostgreSQL dump migration coverage** (inapplicable without external `.dump` file). |
| **Frontend Build, Lint & Vitest** (`b47efa50696df1341e349b3b7f73d36e7ff5246d`, unchanged in `ff8e8b3`) | `cd frontend && npm ci && npm run build && npm run lint && npx vitest run` | **Build PASS (`1.19s`, `0` errors), Lint PASS (`0` errors), Vitest PASS (`19/19` files, `106/106` tests, `17.54s`)** | `0` npm vulnerabilities (`npm ci`). |
| **AI Service Tests** (`b47efa50696df1341e349b3b7f73d36e7ff5246d`, unchanged in `ff8e8b3`) | `cd ai-service && "c:\Users\moham\Desktop\ISO Frontend\ai-service\.venv\Scripts\python.exe" -m pytest -q` | **218 passed, 2 skipped, 2 deselected** (`134.61s`) | 4 live-Ollama tests skipped/deselected; existing `.venv` used read-only. |
| **Playwright Non-AI E2E (Full 28-Test Run)** (`b47efa5`) | `npx playwright test tests/01-* ... tests/08-* tests/10-* ... tests/18-*` (`http://127.0.0.1:5175`, `http://127.0.0.1:5299`, `%TEMP%\zu-iso-e2e-v2111`) | **27 / 28 Passed** (`7.8m`) | `01`–`04`, `06`–`08`, `10`–`18` passed (`23/23` rep browser sessions passed in `1.4m`). Only `05-restart-persistence` failed (`facItQo.length === 0`) prior to adding `FAC_IT` `QualityOfficerAppointment` seed. |
| **Playwright E2E Targeted Rerun (`01`, `02`, `03`, `05`)** (`ff8e8b3`) | `npx playwright test tests/01-* tests/02-* tests/03-* tests/05-*` (`%TEMP%\zu-iso-e2e-v2111-restart`) | **10 / 10 Passed** (`2.4m`) | `05-restart-persistence.spec.ts` passed (`9.5s`) after `QualityOfficerAppointment` seed fix. |
| **Playwright AI E2E (`09`)** | `e2e/tests/09-ai-multi-agent-e2e.spec.ts` | **NOT RUN** | Local Ollama server was not running. |

---

## 5. Security, Cleanup & Worktree Verification

- **Original Worktree Untouched:** `git -C "c:\Users\moham\Desktop\ISO Frontend" status -s` -> clean.
- **Default Application Storage Untouched:** All tests ran against `%TEMP%\zu-iso-*` directories.
- **Cleanup Completed:** All temporary E2E processes stopped and `%TEMP%\zu-iso-e2e-v2111*` directories removed.
- **Production Safety:** `DevelopmentBaselineFixtureSeeder` and `SyntheticV2TestUsers` strictly throw if `IHostEnvironment.IsProduction()` is true.

---

## 6. Explicit Verdict

**Verdict:** **`REMEDIATED_AND_VERIFIED_WITH_DOCUMENTED_LEGACY_DUMP_EXCLUSION`**

Native JSON test initialization now runs reproducibly in a clean detached worktree without PostgreSQL or `zu_iso_db.dump` (`776/777` backend tests passing with only the legacy `.dump` migration test failing due to absent `.dump`; `106/106` Vitest; `218` AI pytest; `27/28` + `10/10` E2E).
