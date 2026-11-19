# ZU-ISO-System — Release Candidate Source Manifest (DEV-10)

**Generated:** 2026-11-14  
**Phase:** DEV-10 — Release Candidate Freeze & Deployment Readiness  
**Repository:** `C:\Users\moham\Desktop\ISO Frontend`

---

## 1. Git Baseline & Working-Tree Audit

| Metric | Observed Value |
| :--- | :--- |
| Current Branch | `main` (`## main...origin/main`) |
| Additional Local Branch | `task-02-a24-hardening-remediation` |
| `git rev-parse HEAD` | `ab426c2cd1a368417f5838d8e9f8b994dea39b83` |
| Working-Tree Status | `M README.md`, 6 staged `A` files, and the V1 application directories (`backend/`, `frontend/`, `database/migrations/`, `scripts/`, `e2e/`, `docs/`, `.gitignore`) are **untracked (`??`)** relative to `HEAD` |

> [!IMPORTANT]
> **Source Freeze Finding:** A raw `git checkout ab426c2cd1a368417f5838d8e9f8b994dea39b83` does **NOT** reconstruct a buildable V1 release candidate. Creating a curated release commit and immutable release tag (excluding local secrets, backups, scratch artifacts, and build outputs) is a mandatory pre-cutover prerequisite.

---

## 2. Clean Release Candidate Content Inventory (Include in Release Tag)

| Component | Path | Technology / Runtime | Notes |
| :--- | :--- | :--- | :--- |
| Backend Web API | `backend/ZU.IsoSystem.Api/` | .NET 10 (`net10.0`) | Controllers, domain services, configuration models, Npgsql data/gateway layer, `Infrastructure/Migrations/` utilities |
| Backend Test Suite | `backend/ZU.IsoSystem.Api.Tests/` | xUnit / `net10.0` | `489` unique tests (`331` offline + `158` PostgreSQL integration across `12` `[Collection("DatabaseIntegrationTests")]` classes) |
| Frontend Web Application | `frontend/` | React 19.3.1 / TypeScript 7 / Vite 8.3.5 | RTL/LTR UI, Vitest suite (`9` files, `63` tests), `oxlint` config |
| SQL Migrations & Guard Scripts | `database/migrations/` | PostgreSQL 18+ SQL | `25` files (canonical chain, pre/postflight assertions, rollbacks, DBA role provisioning, superseded V14 reference) |
| Database Scripts | `scripts/` | PostgreSQL 18+ SQL & Bash | `init_schema_and_seed.sql`, `remediation_phase_1_6.sql`, `add_employee_number_and_auth.sql`, `add_iso_21001.sql`, `add_termination_reason_to_appointments.sql`, `seed_synthetic_test_users.sql`, `setup_postgres.sh` (test seeds must NOT execute against production) |
| Browser Acceptance Suite | `e2e/` | Playwright `1.59.0` + `pg` `8.16.0` | `6` ordered specs (`01`–`06`), `13` Chromium browser tests |
| Documentation & Runbooks | `docs/` | Markdown & CSV | Phase reports (`DEV-07`, `DEV-08`, `DEV-09`, `DEV-09.1`) and DEV-10 release package under `docs/release-candidate-deployment-readiness/` |
| Git Ignore Policy | `.gitignore` | Git | Ignores `bin/`, `obj/`, `node_modules/`, `dist/`, `TestResults/`, `storage/evidence/*`, `*.env*`, `appsettings.{Local,Secrets}.json`, `*.log` |

---

## 3. Excluded Artifacts (Must NEVER Be Packaged or Committed to Production Release)

| Path / Pattern | Reason for Exclusion | Current `.gitignore` Coverage |
| :--- | :--- | :--- |
| `secrete/` | Sensitive local workspace directory (untouched during DEV-10; verified still present) | **Not ignored** — must exclude manually during `git add` |
| `scratch/`, `diag*.txt`, root `TASK_*.md`, `CLEANUP_*.md`, root PDFs | Development scratch scripts, diagnostics, legacy task notes, reference PDF | **Not ignored** — must exclude manually during `git add` |
| `database/backups/` | Local/development database dumps | **Not ignored** — must exclude manually during `git add` |
| `backend/**/bin/`, `backend/**/obj/`, `**/TestResults/` | Build & test binaries / TRX files | Covered by `.gitignore` |
| `frontend/node_modules/`, `frontend/dist/`, `e2e/node_modules/`, `e2e/test-results/`, `e2e/playwright-report/` | Installed JS dependencies, compiled static output, Playwright test artifacts | `node_modules/`, `dist/`, `test-results/`, `playwright-report/` covered by `.gitignore` |
| `*.env*`, `appsettings.Local.json`, `appsettings.Secrets.json` | Local runtime secrets | Covered by `.gitignore` |
| `storage/evidence/*`, `App_Data/` | Runtime uploaded evidence files and workspace files | `storage/evidence/*` covered (`!/.gitkeep`) |

---

## 4. Clean-Copy Build & Publish Verification (`DEV-10`)

A clean release-candidate subset (`backend/`, `database/migrations/`, `scripts/`, `.gitignore`, `README.md` with all `bin/`, `obj/`, `TestResults/`, `.vs/`, `scratch/`, `diag*.txt`, `secrete/`, and `database/backups/` stripped) was copied to `$env:TEMP\zu_iso_dev10_clean_rc` and built independently:

| Check | Result | Observed Details |
| :--- | :--- | :--- |
| Clean `dotnet build` (`ZU.IsoSystem.Api.Tests.csproj -c Release`) | **PASS** | `0 Error(s)`, `1 Warning(s)` (`CS8625` non-blocking nullable test literal in `SqlPayloadLexicalScannerTests.cs:180`), `ZU.IsoSystem.Api.dll` compiled with `0` warnings |
| Clean `dotnet publish` (`ZU.IsoSystem.Api.csproj -c Release`) | **PASS** | Output contained `appsettings.json`, `appsettings.Development.json`, `ZU.IsoSystem.Api.deps.json`, `ZU.IsoSystem.Api.runtimeconfig.json`, `ZU.IsoSystem.Api.staticwebassets.endpoints.json`, `Npgsql*.dll`, `Microsoft.IdentityModel.JsonWebTokens.dll`; **zero** `.sql`, `.dump`, or `storage/` directories bundled |
| Clean `dotnet test --no-build --list-tests` | **PASS** | `489` unique test methods discovered |
| Frontend `npm run lint` (`oxlint`) | **PASS (with warnings)** | `0 errors`, `30 warnings` across `40` files in `163ms` |
| Frontend `npm run build` (`tsc -b && vite build`) | **PASS** | `0 errors`, `2052` modules transformed in `858ms`; emits standard Vite chunk-size advisory warning (`index-C9EBPxUK.js` `655.26 kB` > `500 kB`) |

---

## 5. Pre-Tag Release Freeze Actions

1. Add explicit ignore entries or stage strictly curated paths (`backend/`, `frontend/`, `database/migrations/`, `scripts/`, `e2e/`, `docs/`, `.gitignore`, `README.md`), verifying `secrete/`, `scratch/`, `database/backups/`, and `diag*.txt` are absent from the index.
2. Create an annotated release-candidate commit and tag (for example `v1.0.0-rc1`) and generate SHA-256 checksums for the published `.NET` bundle and `frontend/dist/` archive.

