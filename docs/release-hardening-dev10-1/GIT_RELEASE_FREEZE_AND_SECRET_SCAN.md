# DEV-10.1 — Git Release Freeze, `.gitignore` Hardening, Secret Scan & Reproducible Build

**Repository Root:** `c:\Users\moham\Desktop\ISO Frontend`  
**Inspected Branch:** `main` (`origin/main`) | Local secondary branch present: `task-02-a24-hardening-remediation`  
**Base Commit (`HEAD`):** `ab426c2cd1a368417f5838d8e9f8b994dea39b83`  
**Constraints Respected:** No `git push`, no `git reset`, no destructive tree cleanup, no edits to `secrete/`, no unapproved permanent Git tag creation.

---

## 1. Repository State Prior to Freeze

Inspection of the workspace (`git status --short`) identified:
- `1` modified tracked file (`M README.md`)
- `5` staged additions (`A` files for `DatabaseHardeningRunner*`, `SqlPayloadLexicalScanner*`, `A24_ADV06_REMEDIATED_SOURCE.sql`)
- `70` untracked entries at repository root and subdirectories, including:
  - Application & release-candidate directories (`backend/`, `frontend/`, `database/`, `docs/`, `e2e/`, `scripts/`)
  - Local sensitive / non-release artifacts (`secrete/`, `scratch/`, `database/backups/`, `diag.txt`, `diag.host.26-11-09_20-08-35_88353_5.txt`, root `TASK_*.md` reports, and Arabic PDF book `كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1).pdf`).

---

## 2. `.gitignore` Hardening Applied

To prevent accidental commits of local archives, database dumps, runtime diagnostics, or test runner artifacts, **Section 9** was appended to `.gitignore`:

- `secrete/`
- `scratch/`
- `database/backups/`
- `diag*.txt`
- `playwright-report/`
- `test-results/`
- `*.trx`
- `*.pid`
- `*.tar`
- `*.zip`

Existing rules in `.gitignore` already exclude build directories (`**/[Bb]in/`, `**/[Oo]bj/`), Node dependencies (`**/node_modules/`), evidence storage (`**/storage/evidence/*`), `.env*`, and `appsettings.Local.json` / `appsettings.Secrets.json`.

---

## 3. Isolated Curated Release Tree & Reproducible Build Verification

Without modifying the user's real Git index, HEAD, or working branch, a disposable `GIT_INDEX_FILE` was populated in `$env:TEMP\zu_iso_dev101_git_build` containing strictly curated source, production DDL, migration, documentation, and test files (`backend/`, `frontend/`, `database/` excluding `database/backups/`, `docs/`, `e2e/`, `scripts/`, `README.md`, `.gitignore`, while excluding `bin/`, `obj/`, `node_modules/`, `TestResults/`, `playwright-report/`, `test-results/`, `.vite/`, `dist/`, `*.trx`, `*.log`, `*.pid`, `secrete/`, `scratch/`):

| Artifact Property | Observed Value |
|---|---|
| Curated File Count | `382` files |
| Isolated `git write-tree` SHA | `aa30d556aae68154ec4e87bd70f32b5df5e7e8de` |
| Python `tarfile` Extraction | `PYTHON_TAR_EXTRACT_OK` (`382` extracted files; Python used because Windows `bsdtar` failed on UTF-8 Arabic paths under `docs/`) |
| Extracted Clean `dotnet build -c Release` | `Build succeeded. 0 Warning(s), 0 Error(s)` (`backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj`) |
| Extracted Clean `dotnet publish -c Release` | Succeeded cleanly (`26` published files in `publish_api/`) |
| Temp Archive Workspace Cleanup | Removed cleanly after scan and publish (`zu_iso_dev101_git_build` deleted) |

> [!IMPORTANT]
> On Windows release hosts/CI runners, archives containing UTF-8 non-ASCII documentation paths under `docs/` should be extracted with Git/Python/`zip` rather than legacy Windows `bsdtar` (`tar.exe`), or `docs/` excluded from runtime deployment tarballs.

---

## 4. Regex & Pattern Secret Scan Results on Curated Archive (`382` Files)

All non-binary text files in the extracted `382`-file tree were scanned for private keys (`BEGIN ... KEY`), connection-string passwords, hardcoded test passwords (`DefaultDevKey`, `Admin@2026`, `TestPassword`, `ZuIso@2026!`, `crypt(`), API key tokens (`AIza...`, `sk-...`, `ghp_...`), and embedded PostgreSQL credentials (`postgres:...@`).

| Scope Classification | Match Count | Detailed Findings | Disposition |
|---|---|---|---|
| **Runtime Deployables** (`backend/ZU.IsoSystem.Api/`, `frontend/src/`, `database/production/`) | `1` match (+ `1` schema column name) | Only `backend/ZU.IsoSystem.Api/appsettings.json:10` (`"IsoDatabase": "...Password=YOUR_DATABASE_PASSWORD;Ssl Mode=Prefer;"`) and `database/production/01_PRODUCTION_BASE_SCHEMA_DDL.sql:49` (`password_hash TEXT NULL`). **Zero real passwords, keys, tokens, or secrets.** | **PASS — Safe for production deployment** (operator overrides `ISO_DATABASE_CONNECTION_STRING` and `JWT_SECRET_KEY` via external secrets/environment). |
| **Test Suites & Dev Scripts** (`*.Tests/`, `e2e/`, `scripts/`) | `14` test hits + `scripts/` hits | Test assertions in `AdversarialRemediationTests.cs` (`4`), `Dev101ProductionHardeningTests.cs` (`1`), `EvidenceOptionBAndScannerTests.cs` (`8`), `QualityOfficerTests.cs` (`1`), plus dev-only fixtures in `scripts/add_employee_number_and_auth.sql` (`ZuIso@2026!` PBKDF2 test hash), `scripts/seed_synthetic_test_users.sql`, and `scripts/setup_postgres.sh` (`${ZU_DB_PASSWORD:-zu_iso_password_2026}`). | **SAFE IN REPO DEV SCOPE — EXCLUDE `scripts/` FROM PRODUCTION DEPLOYMENT ARTIFACTS.** Production DB bootstrap MUST use `database/production/` exclusively. |
| **Documentation** (`README.md`, `docs/`) | `3` hits | Documentation references in `README.md` (`1`), `docs/historical-reports/stage-1/STAGE_1B_IMPLEMENTATION_REPORT.md` (`1`), `docs/historical-reports/stage-6/stage-6-3-2-1-final-verification.md` (`1`). | Historical prose references only; zero live production secrets. |

---

## 5. Pending Git Governance Action (External to DEV-10.1 Execution)

Because creating an immutable repository release commit and signed tag on the shared branch is an organizational release-authority action:
1. Release custodian must stage and commit the curated working-tree files on an approved release branch (verifying `secrete/`, `scratch/`, `database/backups/`, `diag*.txt`, and local artifacts stay ignored/untracked).
2. Create an immutable Git tag (e.g., `v1.0.0-rc2-dev10.1`) referencing that exact commit SHA prior to university handover.
3. Build runtime deployment bundles excluding `scripts/` and `*.Tests/` / `e2e/`.

