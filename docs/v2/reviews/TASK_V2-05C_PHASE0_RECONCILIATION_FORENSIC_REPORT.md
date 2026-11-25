# TASK V2-05-C — Phase 0 Reconciliation Forensic Report

**Branch:** `v2/planning`  
**Starting Commit:** `6308b99186f82701ad832e3b1b66e590bdffaa4c`  
**Frozen V1 Baseline (`main` / `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)

---

## 1. Detected Discrepancies Across V2-05 Reports & Code

| # | Discrepancy | Source(s) | Severity | Actual Verified Truth & Required Correction |
| :-: | :--- | :--- | :-: | :--- |
| 1 | **Two conflicting 7-unit admin/service entity lists** (`COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH` vs. `IT_CENTER`, `ADMISSIONS_REG`, `LABS`, `FACILITIES`) | `TASK_V2-05_FINAL_COMPLETION_REPORT.md` L21 vs. `EntityScopeResolver.cs`, `V2EntityExperienceRegistry.cs`, `SyntheticV2TestUsers.cs` | **High** | `IT_CENTER`, `ADMISSIONS_REG`, `LABS`, `FACILITIES` do **not** exist anywhere in code, seeders, or DB. The authoritative 7 admin/service codes are `HEALTH_CENTER`, `LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN`. Corrected `TASK_V2-05_FINAL_COMPLETION_REPORT.md`. |
| 2 | **Organizational-unit total count (`24` vs `25`)** | `TASK_V2-05_FINAL_COMPLETION_REPORT.md` L21 (`24` = `23` + `PRESIDENCY`) vs. `TASK_V2-05_DATABASE_MIGRATION_AND_SEED_REPORT.md` L14 (`25` = `23` + `PRESIDENCY` + `DEAN_QUALITY`) | **Medium** | Actual DB contains **25 active `OrganizationalUnits`**: **23** operational auditable entities + **2** non-operational structural/governance units (`PRESIDENCY` parent + `DEAN_QUALITY` child). `AuditCyclesAndHierarchyTests.cs:77` asserts `24` direct children under `PRESIDENCY` (`23` operational + `DEAN_QUALITY`). |
| 3 | **Health Center Representative `9907` identity conflation** (`syn.rep.hc.07` vs `samer.khaled`) | `TASK_V2-05B_..._REPORT.md` L122 (`9907 / samer.khaled`) vs. `SyntheticV2TestUsers.cs` L48 (`syn.rep.hc.07`) | **Medium** | `9907` is strictly synthetic **`syn.rep.hc.07`** (`ROLE_UNIT_REPRESENTATIVE`, `HEALTH_CENTER`). `samer.khaled` (`48920`, `ROLE_HEALTH_CENTER_REP`) is the separate V1 baseline submission officer. Corrected `TASK_V2-05B_..._REPORT.md`. |
| 4 | **Legacy Playwright specs `01`–`09` excluded from V2-05/05A/05B runs** | `TASK_V2-05_FINAL_COMPLETION_REPORT.md`, `V2-05A`, `V2-05B` | **High** | Executed full Playwright suite (`01`–`13`). Found `01-auth-and-governance.spec.ts` Test 5 still using `FAC_IT` (now an operational college in V2) for non-operational unit testing; updated to `PRESIDENCY` (`UnitType = "Presidency"`) and verified **21/21 non-AI Playwright tests pass** when `ZU_JSON_STORAGE_ROOT` matches `JsonStorage__StorageRootPath`. Spec `09` (3 tests) remains externally blocked by offline Ollama/AI runtime. |
