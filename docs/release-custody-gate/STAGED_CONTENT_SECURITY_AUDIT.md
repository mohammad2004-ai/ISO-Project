# Release Custody Gate — Staged Source & Runtime Deployable Security Audit

**Audit Method:** Two separate pattern and content scans executed against a clean `git write-tree` / `git archive` export (`FULL_CURATED_PRE_CUSTODY_TREE_SHA=25be7fc006ec1583b1856ff6470e1fab3ca68ed5`, `391` pre-custody files) in `$env:TEMP\zu_iso_custody_gate\extracted`.  
**Patterns Checked:** Private key blocks (`BEGIN ... KEY`), connection-string passwords, test passwords (`ZuIso@2026!`, `DefaultDevKey`, `Admin@2026`, `TestPassword`, `Dev09TestPass!2026`, `ZuIsoTestScan#2026`, `ZuIsoTestDba#2026`, `zu_iso_password_2026`), PBKDF2 test hashes (`AQAAAAIAAYag`), API token prefixes (`AIza...`, `sk-...`, `ghp_...`), and URI credentials (`postgres:...@`).

---

## 1. Summary Comparison: Proposed Commit Contents vs. Runtime Deployables

| Scope Audited | Total Matches | Live Secrets Found | Verdict |
|---|---|---|---|
| **A. Runtime Deployables & Production Database Package** (`backend/ZU.IsoSystem.Api/`, `frontend/`, `database/production/`, `database/migrations/`) | `2` benign matches | **0 real secrets / keys / passwords** | **CLEAN PASS** |
| **B. Dev-Only & Test-Only Files Included in Repo Commit** (`*.Tests/`, `e2e/`, `scripts/`, `database/scripts/`) | `40` test/dev fixture matches | **0 production secrets** (synthetic test credentials only; strictly excluded from runtime bundle) | **PASS FOR SOURCE REPO — EXCLUDED FROM RUNTIME BUNDLE** |
| **C. Documentation Archive** (`docs/`, `README.md`) | `21` prose matches pre-custody (`1` key-pattern mention in `GIT_RELEASE_FREEZE_AND_SECRET_SCAN.md` explaining scan regex) | **0 live credentials** | **CLEAN PASS** |
| **D. Sensitive Local Directories (`secrete/`, `scratch/`, `database/backups/`, `/diag*.txt`)** | N/A — **0 files present in curated tree** | Excluded by `.gitignore` + explicit staging boundary | **ABSENT FROM RELEASE TREE** |

---

## 2. Exact Findings Inspection

### 2.1 Runtime Deployables & Production Database Scope (`2` non-secret hits)
1. **`backend/ZU.IsoSystem.Api/appsettings.json` (Line `10`):**
   `"IsoDatabase": "Host=localhost;Port=5432;Database=zu_iso_db;Username=zu_iso_user;Password=YOUR_DATABASE_PASSWORD;Ssl Mode=Prefer;"`
   - Confirmed placeholder text `YOUR_DATABASE_PASSWORD`; no real password present.
2. **`database/production/01_PRODUCTION_BASE_SCHEMA_DDL.sql` (Line `7`):**
   `--   * Zero synthetic users, test hashes (ZuIso@2026!), sample ISO-9001 clauses,`
   - Header comment explicitly documenting policy prohibiting synthetic hashes (`ZuIso@2026!`) in production DDL.

Checked `backend/ZU.IsoSystem.Api/appsettings.Development.json`, `backend/ZU.IsoSystem.Api/appsettings.Production.json`, `backend/ZU.IsoSystem.Api/Properties/launchSettings.json`, and `backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.http`: **zero JWT secrets, API keys, DB passwords, or private keys**. Startup fails closed (`Program.cs` L98–115) if `JwtSettings:SecretKey` / `JWT_SECRET_KEY` is absent or `< 32` UTF-8 bytes.

### 2.2 Test-Only & Development-Only Repo Files (`40` non-production matches across `10` files)
- Unit/Integration test files (`AdversarialRemediationTests.cs`: `4`, `ApiIntegrationTests.cs`: `8`, `Dev101ProductionHardeningTests.cs`: `1`, `EvidenceOptionBAndScannerTests.cs`: `8`, `QualityOfficerTests.cs`: `2`) contain disposable in-memory/test-DB strings for isolated `.NET` xUnit suites.
- E2E suite (`e2e/helpers/db.ts`: `2`, `e2e/helpers/fixtures.ts`: `4`) contains test defaults that throw immediately if pointed at port `5432` or `zu_iso_db`.
- Dev-only database scripts (`scripts/add_employee_number_and_auth.sql`: `7`, `scripts/seed_synthetic_test_users.sql`: `3`, `scripts/setup_postgres.sh`: `1`) contain synthetic test-user seed data (`ZuIso@2026!`) and dev fallback password (`${ZU_DB_PASSWORD:-zu_iso_password_2026}`). **None of `scripts/`, `*.Tests/`, `e2e/`, or `database/scripts/` are compiled into or packaged with runtime deployment artifacts.**

---

## 3. Confirmation of Absent Items

Verified via `git write-tree` / `git archive` inspection (`391` curated files before custody docs + `7` custody docs = `398`):
- `secrete/`: **ABSENT**
- `scratch/`: **ABSENT**
- `database/backups/`: **ABSENT**
- `diag*.txt`: **ABSENT**
- `appsettings.Local.json` / `appsettings.Secrets.json` / `.env*`: **ABSENT**
- Real production credentials / signing certificates / AI keys: **ABSENT**

