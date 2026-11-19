# Release Final Preflight — Exact Manifest & SHA-256 Tree Reconciliation

**Reconciliation Date:** `2026-11-14`  
**Methodology:** Isolated `GIT_INDEX_FILE` staging & `git write-tree` + disk filesystem reconciliation (`0` changes to `.git/index`).

---

## 1. Exact File Count Reconciliation (`398` Pre-Preflight -> `404` Post-Preflight)

| Manifest Category | Previous Custody Gate (`398`) | Release Final Preflight (`404`) | Included in Proposed Source Commit? | Included in Runtime Bundle? |
|---|---:|---:|---|---|
| Root repo config (`README.md`, `.gitignore`) | `2` | `2` | **YES** | No (`README.md` doc only) |
| `backend/ZU.IsoSystem.Api/` (excl. `bin`/`obj`) | `74` | `74` | **YES** | **YES** (compiled `25` publish files; `appsettings.Development.json`, `.http`, `launchSettings.json` excluded) |
| `backend/ZU.IsoSystem.Api.Tests/` | `29` | `29` | **YES** | **NO** |
| `frontend/` (excl. `node_modules`/`dist`/`.vite`) | `52` | `52` | **YES** | **YES** (compiled `4` `frontend/dist/` files) |
| `database/production/` | `7` | `7` | **YES** | **YES** (DBA package) |
| `database/migrations/` | `25` | `25` | **YES** | **YES** (DBA package) |
| `database/scripts/adversarial/` | `4` | `4` | **YES** | **NO** |
| `e2e/` | `12` | `12` | **YES** | **NO** |
| `scripts/` (dev seed/reset helpers) | `7` | `7` | **YES** | **NO (strictly excluded)** |
| **Subtotal Code / Config / DB / Tests** | **`212`** | **`212`** | **`212` Intentional** | — |
| `docs/` (through `docs/release-custody-gate/`) | `186` | `186` | **YES** | **NO** |
| `docs/release-final-preflight/` (this phase's deliverables) | `0` | `6` | **YES** | **NO** |
| **Subtotal Documentation (`docs/`)** | **`186`** | **`192`** | **`192` Intentional** | — |
| **TOTAL CURATED RELEASE COMMIT FILES** | **`398`** | **`404`** | **`404` Total** | — |

---

## 2. Explicit Inventory of Excluded Root & Sensitive Items (`0` In Proposed Index)

The following files exist in the local workspace and were intentionally **excluded** from the `212 + 192 = 404` curated commit manifest (and left untouched on disk):

### 2.1 `14` Root Historical Markdown Reports (Excluded by Default From Clean Release Commit)
1. `CLEANUP_CHANGELOG.md` (`15,341` bytes)
2. `FINAL_CLEANUP_ACCEPTANCE_REPORT.md` (`7,557` bytes)
3. `FORENSIC_FILE_INVENTORY.md` (`23,106` bytes)
4. `SECURITY_CLEANUP_REPORT.md` (`9,448` bytes)
5. `TASK_03_B9_V1_TEST_ALIGNMENT_REPORT.md` (`18,285` bytes)
6. `TASK_03_B10_V14_FORENSIC_PREFLIGHT_REPORT.md` (`27,480` bytes)
7. `TASK_03_B10_1_NON_CAP_MIGRATION_AND_HISTORY_PROTECTION_PLAN.md` (`42,580` bytes)
8. `TASK_03_B10_2_FINAL_V14_1_CORRECTED_EXECUTION_SPECIFICATION.md` (`46,218` bytes)
9. `TASK_03_B10_3_FINAL_V14_1_EXECUTION_BLOCKER_RESOLUTION.md` (`44,594` bytes)
10. `TASK_03_B10_4_FINAL_V14_1_SQL_INTEGRITY_AND_RUNTIME_SAFETY_REPORT.md` (`65,737` bytes)
11. `TASK_03_B10_5_FINAL_EVIDENCE_RUNTIME_AND_V14_1_ALIGNMENT_REPORT.md` (`50,172` bytes)
12. `TASK_03_B10_6_FINAL_SECURITY_SCAN_AUTHORITY_AND_IMPLEMENTATION_CONTRACT.md` (`52,291` bytes)
13. `UNUSED_FILES_AND_DEPENDENCY_REPORT.md` (`8,024` bytes)
14. `V1_SCOPE_ALIGNMENT_REPORT.md` (`9,932` bytes)

### 2.2 University Reference Book PDF (`1` file — Excluded by Default From Source Commit)
- `كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1).pdf` (`396,258` bytes)

### 2.3 Sensitive / Diagnostic / Ignored Artifacts (Strictly Excluded & `.gitignore`-Blocked)
- `/secrete/` (confidential university archive + `3` `.zip` archives)
- `/scratch/`
- `/database/backups/`
- `/diag.txt` (`67,453` bytes) & `/diag.host.26-11-09_20-08-35_88353_5.txt` (`40,128` bytes)
- `**/[Bb]in/`, `**/[Oo]bj/`, `node_modules/`, `dist/`, `.vite/`, `TestResults/`, `e2e/playwright-report/`, `e2e/test-results/`, `*.trx`, `*.pid`, `*.log`, `*.env*`, `appsettings.Local.json`, `appsettings.Secrets.json`

---

## 3. Recomputed Git Tree SHAs (Never Reused From Pre-Edit State)

Because `backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj`, `backend/ZU.IsoSystem.Api/Program.cs`, and `3` test files changed during this final preflight, all tree SHAs were **recomputed fresh**:

- **Recomputed `CODE_CONFIG_DB_TEST_TREE_SHA` (`212` files):** `87493fba7712466e9dbf2dd3cc864de10ac0a896` *(recomputed directly via isolated `GIT_INDEX_FILE` + `git write-tree`; replaces prior `b7b68862553f5f4def2b670745effc7595f8d183`)*
- **Recomputed `398`-file Tree SHA (`212` + `186` prior `docs/`):** `3a3bb0775da11e02a1d9466ad3a60d914222b479`
- **Post-Documentation `404`-file Tree SHA (`212` + `192` `docs/` including `docs/release-final-preflight/`):** Recomputed via isolated `git write-tree` after all `6` deliverables in `docs/release-final-preflight/` are finalized on disk (reported cleanly in final verification output without circular self-reference).
