# TASK V2-02-IMP-06.6 — Forensic Findings Remediation Report

**Final Acceptance Verdict:** `RESOLVED — ALL THREE FINDINGS REMEDIATED AND VERIFIED`

---

## 1. Executive Summary

All three confirmed findings from `TASK V2-02-IMP-06.5` have been remediated with minimal, strictly scoped changes on `v2/planning`:

- **Finding A (Stage 5 Authorization Assertion):** Updated `Stage5LegacyAuditChecklistBackfillTests.Scenarios_19_To_24` (`:531-532`) to assert `QualityManagerAuthorizationException` and `ErrorCode == "FORBIDDEN_ROLE"`, preserving all production authorization guards and HTTP 403 mappings.
- **Finding B (Stage 6 Catalogue Translation Metrics):** Moved `missingEnQ = localMissingEnQ;` and `missingEnEv = localMissingEnEv;` in `V2CatalogueImportService.cs` to after the `source.Entities` loop (`:801-802`). `Scenarios_01_To_13` now passes with `QuestionsWithMissingEnTranslation == 72` and `EvidenceItemsWithMissingEnTranslation == 83`.
- **Finding C (Manifest Unknown Inventory Keys — Strict Fail-Closed Validation):** Added strict validation in `JsonRecoveryService.RecoverAndVerifyOnStartupAsync` (`:141-158`) rejecting any unknown `CollectionInventory` key via `JsonStartupIntegrityException` before any manifest or index write occurs. Two new `[Theory]` cases pass (`UnknownManifestInventoryKeys_FailClosed_AndPreserveManifestAndIndexBytes`).

---

## 2. Starting & Final Commits

- **Repository:** `mohammad2004-ai/ISO-Project`
- **Branch:** `v2/planning`
- **Starting Commit:** `8054419de5d246e2321be3a60703303c701391aa`
- **Frozen `main` / `origin/main`:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)
- **Final Commit:** Created on `v2/planning` after verification (see git log).

---

## 3. Changed-File Inventory

1. `backend/ZU.IsoSystem.Api.Tests/Stage5LegacyAuditChecklistBackfillTests.cs` (Finding A)
2. `backend/ZU.IsoSystem.Api/Services/Compliance/V2CatalogueImportService.cs` (Finding B)
3. `backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonRecoveryService.cs` (Finding C)
4. `backend/ZU.IsoSystem.Api.Tests/JsonStorageEngineAndMigrationTests.cs` (Finding C tests)
5. `docs/v2/reviews/TASK_V2-02-IMP-06.6_REMEDIATION_REPORT.md` (this report)

---

## 4. Finding-by-Finding Implementation & Verification

### 4.1 Finding A — Stage 5 Authorization Assertion
- Added `using ZU.IsoSystem.Api.Services.Security;` and updated `Stage5LegacyAuditChecklistBackfillTests.cs:531-532` from `Assert.ThrowsAsync<UnauthorizedAccessException>` to `Assert.ThrowsAsync<QualityManagerAuthorizationException>` + `Assert.Equal("FORBIDDEN_ROLE", exAuth.ErrorCode)`.
- **Verification:** `Scenarios_19_To_24` now passes the authorization assertion at `:531-532` and advances to `:534`, where it hits the pre-existing G5 Windows path-separator lookup (`KeyNotFoundException: 'state/audits.json'` — out of scope for IMP-06.6).

### 4.2 Finding B — Stage 6 Translation Metrics
- Removed the premature assignment at `V2CatalogueImportService.cs:749-750` and placed `missingEnQ = localMissingEnQ;` and `missingEnEv = localMissingEnEv;` after the `source.Entities` loop (`:801-802`).
- **Verification:** `Stage6V2CatalogueImportAndActivationTests.Scenarios_01_To_13_DryRunValidatesSourceInventoryDeterministically_WithZeroWrites` **PASSED**, confirming `QuestionsWithMissingEnTranslation == 72` (24 common + 48 entity-specific) and `EvidenceItemsWithMissingEnTranslation == 83` (28 common + 55 entity-specific).

### 4.3 Finding C — Fail-Closed Unknown Manifest Inventory Keys
- In `JsonRecoveryService.RecoverAndVerifyOnStartupAsync` (`JsonRecoveryService.cs:141-158`), after validating `FormatVersion` and `SchemaVersion` on `manifest.json`, any key in `manifest.CollectionInventory` not in `JsonCollectionNames.All` causes `JsonStartupIntegrityException` listing all unknown keys sorted deterministically.
- Because `RecoverAndVerifyOnStartupAsync` executes at the start of `FileSystemJsonStore.EnsureInitializedAsync()` (`:103`) before any state materialization or `WriteManifestAndIndexesAsync()`, **zero writes** occur to `manifest.json` or `indexes/*.json`.
- **Verification:** `JsonStorageEngineAndMigrationTests` **14 / 14 PASSED**, including:
  - `UnknownManifestInventoryKeys_FailClosed_AndPreserveManifestAndIndexBytes("unknown_collection_one")` — **PASSED** (verifies `JsonStartupIntegrityException`, diagnostic message, repeated reopen rejection, and exact byte-for-byte equality of `manifest.json` and all `indexes/*.json`).
  - `UnknownManifestInventoryKeys_FailClosed_AndPreserveManifestAndIndexBytes("unknown_alpha,unknown_beta")` — **PASSED**.
  - `CleanVerifiedReopen_PerformsZeroPersistentWrites_IncludingManifestAndIndexes` — **PASSED**.
  - `StaleManifestOrMissingCollection_TriggersRepairAndPublishesVerifiedManifestAndIndexes` — **PASSED**.
  - `WalCrashRecovery_SimulateCrashBeforeCommitCompletion_RollsBackPreparedJournalOnStartup` — **PASSED**.

---

## 5. Test Execution Summary & Comparison Against IMP-06.4

### 5.1 Targeted Run (`task-26760`)
```powershell
dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --filter "FullyQualifiedName~Scenarios_15_To_18_SoleV1|FullyQualifiedName~Scenarios_19_To_24_DryRunZeroWrites|FullyQualifiedName~Scenarios_01_To_13_DryRunValidatesSourceInventoryDeterministically_WithZeroWrites|FullyQualifiedName~Stage6_1_CorrectionB_PinnedSourceJsonSha256_RejectsTamperedContentAndMetadataWithZeroWrites|FullyQualifiedName~JsonStorageEngineAndMigrationTests"
```
- **Result:** `18 total, 17 passed, 1 failed, 0 skipped` (`19 s`) — sole failure is `Scenarios_19_To_24` advancing past `:531-532` (Finding A) and hitting `:534` (G5 Windows path separator).

### 5.2 Full Backend Suite (`task-26766`, `imp-06-6-full.trx`)
```powershell
dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --blame-hang-timeout 60s --results-directory "...\scratch\trx" --logger "trx;LogFileName=imp-06-6-full.trx"
```
- **Result:** **747 total, 713 passed, 34 failed, 0 skipped** (`3 m 30 s`).

| Metric | IMP-06.4 | IMP-06.6 | Delta | Explanation |
|---|---:|---:|---:|---|
| Total | 745 | 747 | +2 | +2 `[Theory]` cases for Finding C |
| Passed | 710 | 713 | +3 | +2 Finding C tests + 1 Finding B (`Scenarios_01_To_13`) |
| Failed | 35 | 34 | -1 | Finding B resolved; Finding A unmasked G5 at `:534` in `Scenarios_19_To_24` |
| Skipped | 0 | 0 | 0 | — |

### 5.3 Remaining 34 Full-Suite Failures (Unchanged Pre-Existing Scope)
- **G1 (28):** `Stage2JsonIntegrityGuardTests` (24) + `Stage2ClosureRemediationTests` (4) — `INVALID_INITIAL_AUDIT_STATUS` in legacy fixtures.
- **G2 (1):** `HealthCenterRequirementsGuideTests` (`:81`) — protected V1 checklist domain insertion.
- **G3 (2):** `Dev06AiMasIntegrationTests` (`:668`, `:1735`) — missing `ai-service/.venv`.
- **G5 (2):** `Stage5` `Scenario_26` (`:812`) and `Scenarios_19_To_24` (`:534`, newly unmasked by Finding A fix) — Windows path separator `state/audits.json` vs `state\audits.json`.
- **G6 (1):** `Stage6` `Scenarios_14_To_17` (`:338`) — cross-checklist assessment fixture.

---

## 6. V1 Branch Protection Confirmation

- `main` and `origin/main` remain at `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`.
- Production data, configuration, and deployment settings were not modified.
