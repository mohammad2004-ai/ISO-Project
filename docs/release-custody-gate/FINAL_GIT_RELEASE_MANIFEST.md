# Release Custody Gate — Final Git Release Manifest

**Repository Root:** `c:\Users\moham\Desktop\ISO Frontend`  
**Current Branch / Tracking:** `main...origin/main` (local secondary branch `task-02-a24-hardening-remediation` present)  
**Current `HEAD` Commit:** `ab426c2cd1a368417f5838d8e9f8b994dea39b83` (`reset: initialize clean ZU-ISO-system repository`, `2026-10-28`)  
**Audited Working-Tree State:** Uncommitted RC workspace (`0` Git mutations executed during custody gate)

---

## 1. Pre-Release Git Inspection Findings

| Git Command | Observed Result | Custody Significance |
|---|---|---|
| `git ls-files` | `6` index entries (`README.md` + `5` files) | Repository currently tracks only `README.md` in `HEAD`; the `5` files (`DatabaseHardeningRunner*.cs`, `SqlPayloadLexicalScanner*.cs`, `A24_ADV06_REMEDIATED_SOURCE.sql`) were added via `git add -N` (`intent-to-add`). |
| `git diff --cached --name-status` | Empty (`0` entries) | **Zero bytes are currently staged in the Git index.** |
| `git status --porcelain` | `X=' ' Y='M'`: `README.md`; `X=' ' Y='A'`: `5` intent-to-add files; `??`: `16` root items + subtree files | Full RC source, migrations, production DDL, frontend, E2E, scripts, and `docs/` await explicit release-custodian staging and commit. |
| `git diff --check` | Exit code `2` (trailing whitespace on `README.md:3` markdown break `  ` and `SqlPayloadLexicalScanner.cs:217` doc comment `/// `; CRLF/LF warnings only) | Non-functional whitespace notices recorded honestly; source untouched per governance freeze. |
| `git check-ignore -v` & `.gitignore` hardening | Scoped Section 9 rules verified | Removed overly broad global `*.zip` and `*.tar` rules so legitimate project archives (e.g., `assets/sample.zip`) are not hidden, while scoping `/secrete/`, `/scratch/`, `/database/backups/`, `/diag*.txt`, `e2e/playwright-report/`, `e2e/test-results/`, `*.trx`, `*.pid`, `/release-artifacts/*.tar`, `/release-artifacts/*.zip`. |

---

## 2. Proposed Release Source Commit Manifest (`398` Curated Files)

The deterministic non-documentation code/config/DB/test baseline contains **`212` files** (`GIT tree SHA: b7b68862553f5f4def2b670745effc7595f8d183`), paired with **`186` files** under `docs/` (`179` prior docs + `7` custody-gate deliverables = **`398` total files**).

### 2.1 Root Governance & Repository Config (`2` files)
- `.gitignore` (root ignore configuration + `frontend/.gitignore` + `e2e/.gitignore`)
- `README.md`

### 2.2 Backend Runtime & Configuration (`backend/ZU.IsoSystem.Api/`, `74` files — included in commit, compiled into runtime)
- Project & hosting templates: `ZU.IsoSystem.Api.csproj`, `Program.cs`, `appsettings.json`, `appsettings.Development.json`, `appsettings.Production.json`, `Properties/AssemblyInfo.cs`, `Properties/launchSettings.json` (dev launch profile only, omitted from `dotnet publish`), `ZU.IsoSystem.Api.http` (dev HTTP scratch file, omitted from `dotnet publish`)
- `Common/`: `AiServiceSettings.cs`, `EvidenceExceptions.cs`
- `Controllers/` (`14` files): `AiAdvisoryController.cs`, `AuditCyclesController.cs`, `AuditReportsController.cs`, `AuditsController.cs`, `AuthController.cs`, `CapController.cs`, `DashboardController.cs`, `EvidenceController.cs`, `HealthController.cs`, `InstitutionalChecklistController.cs`, `OrganizationController.cs`, `PoliciesController.cs`, `QualityOfficersController.cs`, `StandardsController.cs`
- `Data/` (`2` files): `InstitutionalChecklistCatalogSeed.cs`, `IsoDbContext.cs`
- `Infrastructure/` (`3` files): `Concurrency/DeterministicLockKeyProvider.cs`, `Migrations/DatabaseHardeningRunner.cs`, `Migrations/SqlPayloadLexicalScanner.cs`
- `Models/Configuration/` (`5` files): `EvidenceSettings.cs`, `HostingSecuritySettings.cs`, `InstitutionalAuthorizationSettings.cs`, `SecurityScannerDatabaseSettings.cs`, `UniversityScannerHttpIntegrationSettings.cs`
- `Models/DTOs/` (`10` files): `AiAdvisoryDtos.cs`, `AuditDtos.cs`, `AuditReportDtos.cs`, `AuthDtos.cs`, `CommonDtos.cs`, `DashboardDtos.cs`, `EvidenceDtos.cs`, `InstitutionalChecklistDtos.cs`, `PolicyDtos.cs`, `QualityOfficerDtos.cs`
- `Models/Entities/` (`2` files): `Entities.cs`, `InstitutionalChecklistEntities.cs`
- `Services/` (`22` core + subfolder files): `AiAnalysisService.cs`, `AuditReportService.cs`, `AuditService.cs`, `AuthService.cs`, `CapService.cs`, `DashboardService.cs`, `EvidenceService.cs`, `IAuditService.cs`, `IAuthService.cs`, `ICapService.cs`, `IDashboardService.cs`, `IEvidenceService.cs`, `IInstitutionalChecklistService.cs`, `InstitutionalChecklistService.cs`, `IQualityOfficerService.cs`, `PolicyService.cs`, `QualityOfficerService.cs`, `Compliance/AuditAuthorizationGatePolicy.cs`, `Compliance/InstitutionalCompliancePolicy.cs`, `Reporting/OfficialAuditReportDocxExporter.cs`, `Reporting/OfficialAuditReportPdfExporter.cs`, `Security/IAuthoritativeSecurityScanGateway.cs`, `Security/NpgsqlAuthoritativeSecurityScanGateway.cs`, `Security/QualityManagerAuthorizationGuard.cs`, `Storage/IEvidenceStorageProvider.cs`, `Storage/LocalFileSystemStorageProvider.cs`, `Validation/FileValidator.cs`, `Validation/IFileValidator.cs` *(all compiled/published into `ZU.IsoSystem.Api.dll`)*

### 2.3 Frontend Application & Build Configuration (`frontend/`, `52` files)
- Config & entry (`10` files): `.gitignore`, `.oxlintrc.json`, `index.html`, `package.json`, `package-lock.json`, `postcss.config.js`, `public/favicon.svg`, `README.md`, `tailwind.config.js`, `tsconfig.app.json`, `tsconfig.json`, `tsconfig.node.json`, `vite.config.ts`, `vitest.config.ts`
- Runtime source (`frontend/src/` components, services, types, `main.tsx`, `App.tsx`, `index.css`, `App.css`) + `9` Vitest `*.test.tsx` / `setupTests.ts` files (`63` tests; Vitest specs are excluded by Vite/TypeScript production bundling when emitting `frontend/dist/`).

### 2.4 Clean Production DDL Package (`database/production/`, `7` files — REQUIRED for production bootstrap)
- `database/production/01_PRODUCTION_BASE_SCHEMA_DDL.sql`
- `database/production/02_PRODUCTION_BASELINE_GRANTS.sql`
- `database/production/03_PRODUCTION_POST_MIGRATION_GRANTS_AND_VERIFY.sql`
- `database/production/V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS_PRODUCTION.sql`
- `database/production/V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION_PRODUCTION.sql`
- `database/production/V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS_PRODUCTION.sql`
- `database/production/V14_1_NON_CAP_EVIDENCE_AND_HISTORY_ROLLBACK_PRODUCTION.sql`

### 2.5 Canonical Chronological Migrations & Rollbacks (`database/migrations/`, `25` files)
1. `V14_1_DBA_CLUSTER_ROLE_PROVISIONING.sql`
2. `PRE_A12_EVIDENCE_VERSIONS_AUDIT_ID_MIGRATION.sql` (+ `_ROLLBACK.sql`)
3. `TASK_02_A12_FINAL_MIGRATION.sql` (+ `_ROLLBACK.sql`)
4. `V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql` *(test-DB-locked original)*
5. `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql` (+ `_ROLLBACK.sql`, *_PRE_AND_POSTFLIGHT_CHECKS.sql*, *_POSTFLIGHT_ASSERTIONS.sql*)
6. `V14_CAP_STAGE_AB_POST_V14_1_MIGRATION.sql` (+ `_ROLLBACK.sql`)
7. `DEV04_V1_SCOPE_POLICY_AND_REPORT_MIGRATION.sql` (+ `_ROLLBACK.sql`)
8. `DEV06_V1_AI_ADVISORY_TRACEABILITY_MIGRATION.sql` (+ `_ROLLBACK.sql`)
9. `DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_MIGRATION.sql` (+ `_ROLLBACK.sql`)
10. `DEV08_OPERATIONAL_READINESS_AND_GATE_MIGRATION.sql` (+ `_ROLLBACK.sql`)
11. `DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql` (+ `_ROLLBACK.sql`)
12. `DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql` (+ `_ROLLBACK.sql`)
- Also preserved for legacy reference: `V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql` *(do not execute separately alongside individual steps)*.

### 2.6 Test-Only & Development-Only Repo Files (`52` files in repo; **EXCLUDED from runtime deployment bundle**)
- **Backend tests (`backend/ZU.IsoSystem.Api.Tests/`, `29` files):** All `25` xUnit test classes (`495` tests), `Infrastructure/InMemoryIsoDbContext.cs`, `TestAuthHelper.cs`, `TestWebApplicationFactory.cs`, `ZU.IsoSystem.Api.Tests.csproj`.
- **Browser E2E suite (`e2e/`, `12` files):** `.gitignore`, `helpers/db.ts`, `helpers/fixtures.ts`, `package.json`, `package-lock.json`, `playwright.config.ts`, `tests/01`–`06`.
- **Adversarial DB fixtures/sources (`database/scripts/adversarial/`, `4` files):** `A24_ADV06_REMEDIATED_SOURCE.sql`, `A24_ADV14_REMEDIATED_SOURCE.sql`, `A24_ADV39_FINAL_IMPLEMENTATION.sql`, `A24_ADV47_48_REMEDIATED_SOURCE.sql`.
- **Development-only seed/bootstrap scripts (`scripts/`, `7` files):** `init_schema_and_seed.sql`, `remediation_phase_1_6.sql`, `add_employee_number_and_auth.sql`, `add_iso_21001.sql`, `add_termination_reason_to_appointments.sql`, `seed_synthetic_test_users.sql`, `setup_postgres.sh`. **NEVER deploy `scripts/` to production.**

### 2.7 Release & Engineering Documentation (`docs/`, `186` files)
- Architecture, analysis, reference, frontend design, historical stage/DEV-01–09.1 reports (`161` files), `docs/release-candidate-deployment-readiness/` (`9` files), `docs/release-hardening-dev10-1/` (`9` files), and `docs/release-custody-gate/` (`7` files).

---

## 3. Files Strictly Excluded From the Release Source Commit & Build Bundles

| Excluded Path / Group | Reason for Exclusion | Enforcement |
|---|---|---|
| `/secrete/` (contains customer archive files & 3 `.zip` archives) | Institutional confidential documents / non-code university archive; must never enter Git history or runtime bundles | `.gitignore` (`/secrete/`) |
| `/scratch/` | Local disposable operator helper scripts | `.gitignore` (`/scratch/`) |
| `/database/backups/` | Local PG backup/dump files | `.gitignore` (`/database/backups/`) |
| `/diag.txt`, `/diag.host.26-11-09_20-08-35_88353_5.txt` | Local host troubleshooting logs | `.gitignore` (`/diag*.txt`) |
| Build/Dependency/Runner artifacts (`**/bin/`, `**/obj/`, `node_modules/`, `dist/`, `.vite/`, `TestResults/`, `e2e/playwright-report/`, `e2e/test-results/`, `*.trx`, `*.pid`) | Generated build caches, package caches, or ephemeral test outputs | `.gitignore`, `frontend/.gitignore`, `e2e/.gitignore` |
| Local env/override files (`*.env*`, `appsettings.Local.json`, `appsettings.Secrets.json`, `**/storage/evidence/*`) | Runtime secrets & persisted evidence uploads | `.gitignore` |
| **Root Historical Working Docs & Reference PDF (`15` items — custodian decision note)** | `CLEANUP_CHANGELOG.md`, `FINAL_CLEANUP_ACCEPTANCE_REPORT.md`, `FORENSIC_FILE_INVENTORY.md`, `SECURITY_CLEANUP_REPORT.md`, `TASK_03_B9_*.md`, `TASK_03_B10_*.md` (`8` reports), `UNUSED_FILES_AND_DEPENDENCY_REPORT.md`, `V1_SCOPE_ALIGNMENT_REPORT.md`, and `كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1).pdf` already live at root rather than `docs/`. Proposed release staging **excludes** these root working files from the clean source commit unless custodian explicitly elects to keep/move them; none were deleted from disk. | Explicit exclusion in proposed `git add` staging list |

