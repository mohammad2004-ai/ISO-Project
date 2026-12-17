# Unused Files and Dependency Analysis Report — ZU-ISO-System

**Generated**: November 5, 2026  
**Repository**: Zarqa University ISO Management System (`ZU-ISO-System`)  
**Auditor**: Senior Repository Forensics Engineer  
**Objective**: Comprehensive dependency tracing and rigorous evidence supporting all deletion and cleanup candidates.

---

## 1. Executive Summary

Every candidate file identified for removal was subjected to static dependency analysis, cross-file symbol indexing, and build/runtime validation.

Strict forensic rules were enforced:
- No file was classified as `DELETE` based merely on its filename or lack of presence in current UI routes.
- Every deletion is supported by multiple lines of verifiable evidence: static symbol searches, zero imports across the repository, zero build errors upon removal, and 100% green test execution.
- A complete external backup of the repository was created at `c:\Users\moham\Desktop\ISO_Frontend_Backup_PreCleanup_20261105\` prior to any deletion.

---

## 2. Detailed Audit of Deletion Candidates

### 2.1. `Invoke-RestMethod` (Root Directory)
- **Original Path**: `c:\Users\moham\Desktop\ISO Frontend\Invoke-RestMethod`
- **File Properties**: 0 bytes, no extension, created 11/1/2026 9:54:09 PM.
- **Dependency Analysis**:
  - Global codebase regex search: Zero incoming references.
  - Shell scripts & configuration: Zero references.
- **Evidence of Non-Use**:
  - The file is an empty 0-byte file created accidentally via a PowerShell CLI syntax redirection error in a terminal session.
- **Validation**:
  - Removal verified via file deletion; zero build or runtime impact on .NET API, tests, or frontend.
- **Disposition**: **DELETED**.

---

### 2.2. `frontend/src/components/modals/DevLoginModal.tsx`
- **Original Path**: `c:\Users\moham\Desktop\ISO Frontend\frontend\src\components\modals\DevLoginModal.tsx`
- **File Properties**: 127 lines, 4,057 bytes.
- **Dependency Analysis**:
  - Grep across `frontend/src/`: Zero import statements.
  - Grep across `frontend/src/App.tsx`: Zero references.
  - Grep across test files: Zero references.
- **Evidence of Non-Use**:
  - `DevLoginModal.tsx` was a development-only modal created during initial prototyping for switching between `qm.dev`, `qo.it`, and `auditor.lead`.
  - In Stage 5, the project implemented the dedicated, production-ready `LoginPage.tsx` (`src/components/auth/LoginPage.tsx`), which performs standard institutional authentication via Employee Number + Password.
  - `DevLoginModal.tsx` was abandoned in `src/components/modals/` with zero references in `App.tsx` or any active component.
- **Validation**:
  - Removed file. Ran `npm run lint` (0 errors), `npm run build` (successful compilation), and `npm test` (all 46 tests passed).
- **Disposition**: **DELETED**.

---

### 2.3. `frontend/src/assets/react.svg`
- **Original Path**: `c:\Users\moham\Desktop\ISO Frontend\frontend\src\assets\react.svg`
- **File Properties**: 4,126 bytes.
- **Dependency Analysis**:
  - Grep across `frontend/`: Zero imports or URL references.
- **Evidence of Non-Use**:
  - Default boilerplate asset created by `@vitejs/plugin-react` scaffolding. The application does not display the React logo.
- **Validation**:
  - Production build completed cleanly with no missing asset warnings.
- **Disposition**: **DELETED**.

---

### 2.4. `frontend/src/assets/hero.png`
- **Original Path**: `c:\Users\moham\Desktop\ISO Frontend\frontend\src\assets\hero.png`
- **File Properties**: 13,057 bytes.
- **Dependency Analysis**:
  - Grep across `frontend/`: Zero imports, CSS url() references, or JSX `<img>` tags.
- **Evidence of Non-Use**:
  - Unused placeholder hero image from early template design. The active UI uses pure Tailwind CSS layout components and Lucide icons.
- **Validation**:
  - Production build completed cleanly with no missing asset warnings.
- **Disposition**: **DELETED**.

---

### 2.5. `frontend/src/assets/vite.svg`
- **Original Path**: `c:\Users\moham\Desktop\ISO Frontend\frontend\src\assets\vite.svg`
- **File Properties**: 8,709 bytes.
- **Dependency Analysis**:
  - Grep across `frontend/src/`: Zero imports.
  - `index.html` originally had `<link rel="icon" type="image/svg+xml" href="/vite.svg" />`. However, in Vite, `/vite.svg` is resolved from `frontend/public/`, NOT from `src/assets/`! The file in `src/assets/vite.svg` was completely unused and never served.
- **Evidence of Non-Use**:
  - Dead boilerplate icon in `src/assets/`.
- **Validation**:
  - `index.html` updated to point to the actual public asset `/favicon.svg`. Removal of `src/assets/vite.svg` verified with clean build.
- **Disposition**: **DELETED**.

---

### 2.6. `frontend/public/icons.svg`
- **Original Path**: `c:\Users\moham\Desktop\ISO Frontend\frontend\public\icons.svg`
- **File Properties**: 5,031 bytes.
- **Dependency Analysis**:
  - Grep across `frontend/`: Zero `<use href="...icons.svg#...">` references. Zero CSS references.
- **Evidence of Non-Use**:
  - SVG sprite containing generic Bootstrap/Material icons. All icons across the ZU-ISO-System frontend are rendered natively via `lucide-react` React components (`ShieldCheck`, `ClipboardList`, `Building2`, `Users`, `CheckCircle2`, `AlertCircle`, etc.).
- **Validation**:
  - Removal tested; all screens and tests render 100% of icons correctly without missing glyphs.
- **Disposition**: **DELETED**.

---

### 2.7. Root `node_modules/` Directory
- **Original Path**: `c:\Users\moham\Desktop\ISO Frontend\node_modules`
- **Directory Properties**: Contains `.vite` and `.vitest-cache`.
- **Dependency Analysis**:
  - There is NO `package.json` in the root repository folder. The project package file resides exclusively at `frontend/package.json`.
- **Evidence of Non-Use / Accidental Generation**:
  - The root `node_modules` directory was created when a developer inadvertently ran `npx vite` or `npx vitest` from the workspace root instead of from the `frontend/` directory.
- **Validation**:
  - Removed root `node_modules`. All frontend builds and test executions run strictly inside `frontend/` using `frontend/node_modules/`.
- **Disposition**: **DELETED**.

---

### 2.8. `scratch/bin/` and `scratch/obj/` Directories
- **Original Paths**:
  - `c:\Users\moham\Desktop\ISO Frontend\scratch\bin`
  - `c:\Users\moham\Desktop\ISO Frontend\scratch\obj`
- **Directory Properties**: Contains compiled .NET binary outputs (`GeneratePasswordHash.dll`, `GeneratePasswordHash.exe`, `project.assets.json`).
- **Dependency Analysis**:
  - Build outputs of the scratch console app `GeneratePasswordHash.csproj`.
- **Evidence of Non-Use**:
  - Generated build outputs that must never be tracked in source control.
- **Validation**:
  - Removed and permanently excluded via root `.gitignore`.
- **Disposition**: **DELETED**.

---

## 3. Preservation of Historical & Architectural Artifacts

The following candidate groups were suspected of being unused, but forensic investigation determined they must be **PRESERVED**:

| Path / Artifact | Forensic Finding | Action Taken |
|---|---|---|
| **48 Root Markdown Reports** | Historical milestone reports, audit records, and governance reviews from Stages 1–6. | **MOVED TO `docs/historical-reports/`** (Zero data loss). |
| `كتاب تعليمات التدقيق...pdf` | Zarqa University Internal Audit Manual; basis for ISO 21001 audit workflows. | **MOVED TO `docs/reference/`** (Zero data loss). |
| `database/backups/*.dump` | Operational (`zu_iso_db.dump`) and test (`zu_iso_test_db.dump`) database dumps. | **PRESERVED IN `database/backups/`** (Zero modification). |
| `database/migrations/*.sql` | Task 02-A12 approved migration and rollback scripts. | **PRESERVED IN `database/migrations/`** (Zero modification). |
| `database/scripts/adversarial/*.sql` | Test fixtures required by `SqlPayloadLexicalScannerTests`. | **PRESERVED IN `database/scripts/adversarial/`**. |
| `scratch/*.png` & `*.mjs` | Developer visual audits and integration test scripts. | **PRESERVED IN `scratch/`**. |

