# TASK V2-02-IMP-06.7 — G5 Cross-Platform JSON Storage Path Remediation Report

**Final Verdict:** `RESOLVED — G5 CROSS-PLATFORM PATH DEFECT FIXED`

---

## 1. Root-Cause Analysis & Production-vs-Test Impact

- **Observed Mismatch:** `Stage5LegacyAuditChecklistBackfillTests.Scenarios_19_To_24` (`:534`) and `Scenario_26` (`:812`) threw `KeyNotFoundException: The given key 'state/audits.json' was not present in the dictionary`.
- **Root Cause:** On Windows, `Path.GetRelativePath(root, file)` returns backslash-separated relative paths (`state\audits.json`), whereas the test assertions index the returned dictionary using canonical forward-slash keys (`"state/audits.json"`, `"state/official_audit_reports.json"`, etc.).
- **Production-vs-Test Impact:** **Strictly test-only.** Searching `backend/ZU.IsoSystem.Api` confirmed zero occurrences of `Path.GetRelativePath` or `"state/"` literals; production storage uses `Path.Combine` throughout.
- **Historical Status:** Pre-existing Windows portability defect in `Stage5LegacyAuditChecklistBackfillTests` (`1c0b845`) and `Stage6V2CatalogueImportAndActivationTests` (`563055f`), exposed in `Scenarios_19_To_24` once Findings A and G4 were resolved.

---

## 2. Affected Helpers & Exact Implementation Changes

All three test file-capture helpers using `Path.GetRelativePath(root, file)` were updated to normalize directory separators platform-independently via `.Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/')`:

1. `backend/ZU.IsoSystem.Api.Tests/Stage5LegacyAuditChecklistBackfillTests.cs` (`CaptureStoreStateBytes`, `:241`)
2. `backend/ZU.IsoSystem.Api.Tests/Stage6V2CatalogueImportAndActivationTests.cs` (`CaptureStoreBytes`, `:66`)
3. `backend/ZU.IsoSystem.Api.Tests/JsonStorageEngineAndMigrationTests.cs` (`CaptureAllRootBytes`, `:515`, plus forward-slash key assertions at `:536-538`)

Byte-for-byte zero-write assertions and directory boundaries remain completely unchanged.

---

## 3. Changed-File Inventory

1. `backend/ZU.IsoSystem.Api.Tests/Stage5LegacyAuditChecklistBackfillTests.cs`
2. `backend/ZU.IsoSystem.Api.Tests/Stage6V2CatalogueImportAndActivationTests.cs`
3. `backend/ZU.IsoSystem.Api.Tests/JsonStorageEngineAndMigrationTests.cs`
4. `docs/v2/reviews/TASK_V2-02-IMP-06.7_G5_CROSS_PLATFORM_PATH_REMEDIATION_REPORT.md`

---

## 4. Test Results & Full Regression Comparison

### 4.1 Targeted Regression Run on Windows (`task-26789`)
```powershell
dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --filter "FullyQualifiedName~Stage5LegacyAuditChecklistBackfillTests|FullyQualifiedName~JsonStorageEngineAndMigrationTests|FullyQualifiedName~Scenarios_01_To_13_DryRunValidatesSourceInventoryDeterministically_WithZeroWrites|FullyQualifiedName~Stage6_1_CorrectionB_PinnedSourceJsonSha256_RejectsTamperedContentAndMetadataWithZeroWrites"
```
- **Result:** **24 total, 24 passed, 0 failed, 0 skipped** (`23 s`).
  - `Stage5LegacyAuditChecklistBackfillTests` (including `Scenarios_19_To_24` and `Scenario_26`): **PASSED**.
  - `JsonStorageEngineAndMigrationTests`: **14 / 14 PASSED** (including `CleanVerifiedReopen`, `StaleManifestOrMissingCollection`, `UnknownManifestInventoryKeys`, `WalCrashRecovery`, and `LatencyBenchmarks`).
  - `Stage6` `Scenarios_01_To_13` & `Stage6_1_CorrectionB`: **PASSED**.
- *Note:* No Unix runner was available in this environment; Unix behavior was not executed directly.

### 4.2 Full Backend Suite (`task-26797`, `imp-06-7-full.trx`)
```powershell
dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --blame-hang-timeout 60s --results-directory "...\scratch\trx" --logger "trx;LogFileName=imp-06-7-full.trx"
```
- **Result:** **747 total, 714 passed, 33 failed, 0 skipped** (`4 m 15 s`).

| Metric | IMP-06.6 | IMP-06.7 | Delta | Explanation |
|---|---:|---:|---:|---|
| Total | 747 | 747 | 0 | Same test count |
| Passed | 713 | 714 | +1 | +2 G5 tests (`Scenarios_19_To_24`, `Scenario_26`) passed; -1 transient latency threshold |
| Failed | 34 | 33 | -1 | G5 (2 failures) resolved; `LatencyBenchmarks` exceeded 3000ms under parallel suite load (`4083ms` vs `14/14` pass in isolated run `task-26789`) |
| Skipped | 0 | 0 | 0 | — |

### 4.3 Remaining Failure Groups
- **G1 (28):** `Stage2JsonIntegrityGuardTests` (24) + `Stage2ClosureRemediationTests` (4) — `INVALID_INITIAL_AUDIT_STATUS` in legacy fixtures.
- **G2 (1):** `HealthCenterRequirementsGuideTests` (`:81`) — protected V1 checklist domain insertion.
- **G3 (2):** `Dev06AiMasIntegrationTests` (`:668`, `:1735`) — missing `ai-service/.venv`.
- **G6 (1):** `Stage6` `Scenarios_14_To_17` (`:338`) — cross-checklist assessment fixture.
- **Transient Parallel Load Timing (1):** `LatencyBenchmarks_ReadQueryWriteAndConcurrency_MeetSubSecondTargets` (`4083ms > 3000ms` during full-suite run; passed in `task-26789`).
- **G5 (0):** Resolved.

---

## 5. V1 Protection & Git Verification

- **Branch:** `v2/planning`
- **Starting Commit:** `b52f732deeaab16e4224233a197db8652eeacda8`
- **Frozen `main` / `origin/main`:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)
- **Final Commit:** Created on `v2/planning` committing both the implementation and this report (see git log).
