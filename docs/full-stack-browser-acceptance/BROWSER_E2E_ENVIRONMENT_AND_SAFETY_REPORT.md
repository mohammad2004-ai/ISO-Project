# Browser E2E Environment & Safety Report

**Phase:** Full-Stack Browser E2E & Quality Manager Acceptance  
**Target Stack:** React + TypeScript (`Vite 8.3.5`) → ASP.NET Core (`.NET 10`) → EF Core / Npgsql → PostgreSQL `18.6`  
**Execution Date:** 2026-11-14  
**Isolation Outcome:** **SAFE ISOLATION MAINTAINED (Host `5432` & `zu_iso_db` Never Touched)**

---

## 1. Isolated Environment Topology

| Component | Isolated Endpoint / Path | Process / Identity Verification | Production Isolation Guard |
|---|---|---|---|
| **PostgreSQL Server** | `127.0.0.1:55434` (`PostgreSQL 18.6 on x86_64-windows, compiled by msvc-19.44.35229, 64-bit`) | `SELECT version(), inet_server_addr(), inet_server_port(), current_database();` → `127.0.0.1`, `55434`, `zu_iso_test_db` | Dedicated temp data dir `%TEMP%\zu_iso_v1_browser_20261114\data`; loopback-only; host port `5432` listener (`PID 37868`) untouched |
| **Application DB Role** | `zu_iso_test_user` | `TestWebApplicationFactory` runtime check `SELECT current_user, current_database()` (`zu_iso_test_user` / `zu_iso_test_db`) | Distinct from `zu_iso_user` and `postgres`; zero crossover with `zu_iso_scanner_service` |
| **Scanner DB Role** | `zu_iso_scanner_worker` → `zu_iso_scanner_service` (`NOLOGIN NOINHERIT`) | Granted `WITH INHERIT TRUE` and `SET LOCAL ROLE zu_iso_scanner_service` compatibility on disposable cluster | Registered in `trusted_security_scanner_identities` (`zu-clamav-daemon` / `ClamAV`) strictly on disposable `zu_iso_test_db` |
| **DBA Restore Role** | `verify_dba` | Owner of `zu_iso_test_db` restored from `%TEMP%\zu_iso_v1_browser_20261114\pristine_browser_zu_iso_test_db.dump` | Scoped exclusively to port `55434` |
| **ASP.NET Core API** | `http://127.0.0.1:5299` | Process-scoped env vars (`ASPNETCORE_ENVIRONMENT=Development`, `ISO_DATABASE_CONNECTION_STRING`, `JWT_SECRET_KEY`, `EvidenceSettings__EvidenceRootPath=%TEMP%\zu_iso_v1_browser_20261114\storage`) | Production `appsettings.json` (`Port=5432;Database=zu_iso_db`) unchanged |
| **React Dev Server** | `http://127.0.0.1:5174` (`Vite 8.3.5`) | `VITE_API_PROXY_TARGET=http://127.0.0.1:5299` (`--host 127.0.0.1 --port 5174 --strictPort`) | `frontend/vite.config.ts` default untouched |
| **Playwright Harness** | `e2e/` (`@playwright/test ^1.59.0`, `pg ^8.16.0`) | Isolated project outside `frontend/package.json`; headless Chromium (`workers: 1`, `retries: 0`) | `e2e/helpers/db.ts` hard-aborts if `PG_PORT === 5432 || PG_DATABASE === 'zu_iso_db'` |

---

## 2. Database & Migration Baseline on Port `55434`

1. The disposable cluster database `zu_iso_test_db` on `127.0.0.1:55434` runs the verified 32-table PostgreSQL `18.6` schema with all canonical migrations (`PRE_A12`, `TASK_02_A12`, `V14_1`, `V14_CAP_STAGE_AB_POST_V14_1`, `DEV04`, `DEV06`) and least-privilege constraints intact.
2. Pristine clean-DB baseline (`pristine_browser_zu_iso_test_db.dump`) starts with `audits = 0`, `evidence_versions = 0`, `catalog_ratifications = 0`, `quality_policies = 0`, `iso_standards` containing empty unratified `ISO_21001_2025` (`0` requirements) and unratified `ISO_9001_2015` (`5` requirements), plus synthetic test user accounts (`41082` QM, `42015` Lead Auditor, `43108` IT QO, `45632` Omar Mahmoud).
3. Only inside the disposable `zu_iso_test_db`, `ensureSyntheticE2eStandard()` inserts test-only fixture `E2E_SYNTH_2026` (`e2e00001-0000-0000-0000-000000000001`, clauses/requirements `E2E-4.1` / `SYNTH-REQ-01` & `SYNTH-REQ-02`) strictly to exercise scope classification, SHA-256 snapshot locking, and audit lifecycle flows without inventing official `ISO_21001_2025` clauses.

---

## 3. Repeatable E2E Harness Design (`e2e/`)

- `e2e/package.json`: Isolated devDependencies `@playwright/test ^1.59.0` and `pg ^8.16.0` (zero runtime dependency leaked to production frontend/backend).
- `e2e/playwright.config.ts`: Serial execution (`fullyParallel: false`, `workers: 1`, `retries: 0`), `baseURL: http://127.0.0.1:5174`, `retain-on-failure` traces/videos, `only-on-failure` screenshots, HTML + JSON + list reporters.
- `e2e/helpers/fixtures.ts`: Console/pageerror/HTTP `>= 400` telemetry collector (`attachTelemetry`, failing on any unexpected error status or `5xx` while allowing explicitly expected negative test probes or the intentional pre-event CAP projection `404`).
- `e2e/helpers/db.ts`: Environment safety guards + `zu_iso_scanner_worker` test-double helper (`simulateAuthoritativeScannerPassed`) clearly labeled as simulated.

---

## 4. Clean Teardown & Isolation Verification

All temporary daemons (`5174` Vite, `5299` .NET API, `55434` isolated PostgreSQL `18.6`) and `%TEMP%\zu_iso_v1_browser_20261114` are terminated and removed at phase completion, with zero listening sockets remaining on `5174`, `5299`, or `55434` and host port `5432` completely untouched.

