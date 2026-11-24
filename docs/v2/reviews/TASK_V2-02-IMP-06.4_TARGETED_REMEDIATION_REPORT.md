# TASK V2-02-IMP-06.4 — Targeted Remediation Report: JSON Manifest Read-Only Integrity & Stage 5 Sole V1 Fixture

**Verdict:** `RESOLVED`

---

## 1. Git Baseline & Final Commit

- **Repository:** `mohammad2004-ai/ISO-Project`
- **Branch:** `v2/planning`
- **Starting Commit:** `9652c6cf5281f03ca8243dc1b82f7a81da1d2b95`
- **Protected `main` / `origin/main`:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)
- **Final Commit:** Created on `v2/planning` with message `fix(v2): eliminate read-only manifest writes and correct Stage 5 fixtures` (see git log for final SHA).

---

## 2. Exact Changed Files

1. `backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/FileSystemJsonStore.cs`
2. `backend/ZU.IsoSystem.Api.Tests/JsonStorageEngineAndMigrationTests.cs`
3. `backend/ZU.IsoSystem.Api.Tests/Stage5LegacyAuditChecklistBackfillTests.cs`
4. `docs/v2/reviews/TASK_V2-02-IMP-06.4_TARGETED_REMEDIATION_REPORT.md`

No production data, configuration, deployment settings, or `LegacyAuditChecklistBackfillService` code were modified.

---

## 3. G4 Root Cause & Implementation Details

### Root Cause
`FileSystemJsonStore.EnsureInitializedAsync()` unconditionally set `loadedManifest.LastUpdatedAtUtc = now` and `loadedManifest.LastIntegrityVerifiedAtUtc = now` and invoked `WriteManifestAndIndexesAsync()` on every store initialization, rewriting `manifest.json` and the 3 `indexes/*.json` files even during a clean, read-only reopen of an already-verified store.

### Implementation (`FileSystemJsonStore.cs`)
- **Preserved Original Manifest State:** Before rebuilding `loadedManifest.CollectionInventory`, captured `manifestExisted`, `priorStatusVerified` (`IntegrityVerificationStatus == "Verified"`), `formatOrSchemaChanged`, and `inventoryChanged` (`CollectionInventory.Count != JsonCollectionNames.All.Count` or any collection differing in `FileName`, `SchemaVersion`, `RecordCount`, or `Sha256`).
- **Validated Index Content:** Extracted `BuildIndexPayloads(JsonIsoStateSnapshot)` and `IndexesRequireRebuildAsync(JsonIsoStateSnapshot, CancellationToken)` to verify both existence and exact byte equality of `indexes/users_by_identifier.json`, `indexes/active_hc_rep.json`, and `indexes/audits_by_unit_status.json` against the loaded committed state.
- **Conditional Publication Gate (`requiresPublication`):** `LastUpdatedAtUtc`, `LastIntegrityVerifiedAtUtc`, and `WriteManifestAndIndexesAsync()` now execute **only** when at least one of the following holds:
  - `!manifestExisted`
  - `recoveryOutcome.RolledBackTransactionsCount > 0`
  - `recoveryOutcome.CleanedTempFilesCount > 0`
  - `missingCollections.Count > 0` (covers missing collections and auto-seeding)
  - `formatOrSchemaChanged`
  - `!priorStatusVerified`
  - `inventoryChanged`
  - `indexesRequireRebuild`
- Startup WAL recovery (`_recovery.RecoverAndVerifyOnStartupAsync`) and authoritative integrity inspection (`_validator.InspectIntegrity`) continue to execute unconditionally on every initialization.

---

## 4. G7 Fixture Correction Details (`Stage5LegacyAuditChecklistBackfillTests.cs`)

- Added local helper `CreateEmptyInMemoryDbContext()` which constructs `new InMemoryIsoDbContext()` and clears the 6 catalogue collections automatically seeded by `InMemoryIsoStore()` (`InstitutionalChecklists`, `InstitutionalAuditDomains`, `InstitutionalChecklistQuestions`, `InstitutionalRequiredEvidenceItems`, `InstitutionalQuestionRequiredEvidences`, `InstitutionalHistoricalRecords`).
- Updated **Scenario 15** (`dbSole`) to use `CreateEmptyInMemoryDbContext()` + `SeedBaseCatalog(..., includeChecklist: true)` and assert `dbSole.InstitutionalChecklists.Count() == 1` and `ResolvableBySoleV1Rule == 1`.
- Updated **Scenario 18** (`dbEmpty`) to use `CreateEmptyInMemoryDbContext()` + `SeedBaseCatalog(..., includeChecklist: false)` and assert `dbEmpty.InstitutionalChecklists.Count() == 0`, `NoCatalogueApplicable == 1`, and `MissingChild == 1`.
- Preserved Scenarios 16 and 17 multi-catalogue safety (`MANUAL_REVIEW_REQUIRED`).

---

## 5. Tests Executed & Exact Results

### 5.1 Targeted G4/G7 & `JsonStorageEngineAndMigrationTests` Run (`task-26666`)
Command:
```powershell
dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --filter "FullyQualifiedName~Scenarios_15_To_18_SoleV1|FullyQualifiedName~Scenarios_19_To_24_DryRunZeroWrites|FullyQualifiedName~Scenarios_01_To_13_DryRunValidatesSourceInventoryDeterministically_WithZeroWrites|FullyQualifiedName~Stage6_1_CorrectionB_PinnedSourceJsonSha256_RejectsTamperedContentAndMetadataWithZeroWrites|FullyQualifiedName~JsonStorageEngineAndMigrationTests"
```
Result: **16 total, 14 passed, 2 failed, 0 skipped** (`15 s`):
- `Stage5LegacyAuditChecklistBackfillTests.Scenarios_15_To_18_SoleV1_MultiCatalogue_RecommendationBoundary_AndEmptyStore`: **PASSED** (G7 fixed)
- `Stage6V2CatalogueImportAndActivationTests.Stage6_1_CorrectionB_PinnedSourceJsonSha256_RejectsTamperedContentAndMetadataWithZeroWrites`: **PASSED** (G4 zero-write verified)
- `JsonStorageEngineAndMigrationTests` (**12 / 12 PASSED**), including:
  - `CleanVerifiedReopen_PerformsZeroPersistentWrites_IncludingManifestAndIndexes` — **PASSED** (exact byte-for-byte equality of `manifest.json`, `indexes/users_by_identifier.json`, `indexes/active_hc_rep.json`, `indexes/audits_by_unit_status.json`, and all `state/*.json` files across reopen)
  - `StaleManifestOrMissingCollection_TriggersRepairAndPublishesVerifiedManifestAndIndexes` — **PASSED** (stale SHA-256 + `Pending` status + deleted index triggers repair, sets `IntegrityVerificationStatus = "Verified"`, advances `LastIntegrityVerifiedAtUtc`, and restores missing index)
  - `WalCrashRecovery_SimulateCrashBeforeCommitCompletion_RollsBackPreparedJournalOnStartup` — **PASSED**
- `Stage5` `Scenarios_19_To_24` and `Stage6` `Scenarios_01_To_13` both **passed their G4 zero-write byte-equality checks** (`:502` and `:248`) and then hit separate pre-existing assertions further in each method (`:530` `QualityManagerAuthorizationException` vs `UnauthorizedAccessException`; `:279` `QuestionsWithMissingEnTranslation` expected `72`, actual `24`).

### 5.2 Full Backend Test Suite (`task-26696`, `imp-06-4-full.trx`)
Command:
```powershell
dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --blame-hang-timeout 60s --results-directory "...\scratch\trx" --logger "trx;LogFileName=imp-06-4-full.trx"
```
Result: **745 total, 710 passed, 35 failed, 0 skipped** (`3 m 10 s`).

---

## 6. Full Backend Regression Comparison

| Metric | IMP-06.2 Baseline | IMP-06.4 Post-Fix | Delta |
|---|---:|---:|---:|
| Total | 743 | 745 | +2 (new G4 tests) |
| Passed | 706 | 710 | +4 |
| Failed | 37 | 35 | -2 |
| Skipped | 0 | 0 | 0 |

### Classification of Remaining 35 Failures

- **G1 (28 failures, P1, Pre-Existing):** `Stage2JsonIntegrityGuardTests` (24) + `Stage2ClosureRemediationTests` (4) — `INVALID_INITIAL_AUDIT_STATUS` from inserting new audits in `'Assessment'`/`'ReadyForClosure'`.
- **G2 (1 failure, P1, Pre-Existing):** `HealthCenterRequirementsGuideTests` (`:81`) — adding domain under protected V1 checklist.
- **G3 (2 failures, P2, Pre-Existing):** `Dev06AiMasIntegrationTests` (`:668`, `:1735`) — missing `ai-service/.venv`.
- **G5 (1 failure, P2, Pre-Existing):** `Stage5` `Scenario_26` — Windows path separator `state/audits.json` vs `state\audits.json`.
- **G6 (1 failure, P1, Pre-Existing):** `Stage6` `Scenarios_14_To_17` (`:338`) — cross-checklist assessment fixture.
- **Uncovered after G4 passed (2 failures, P1, Pre-Existing):**
  - `Stage5` `Scenarios_19_To_24` (`:530`): `Assert.Throws<UnauthorizedAccessException>` received `QualityManagerAuthorizationException`.
  - `Stage6` `Scenarios_01_To_13` (`:279`): `Assert.Equal(72, dry1.QuestionsWithMissingEnTranslation)` received `24`.
- **G4 (0 remaining):** Resolved.
- **G7 (0 remaining):** Resolved.

---

## 7. Protected Branch & Production Data Confirmation

- `main` and `origin/main` remain untouched at `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`.
- Production data, configuration, and deployment settings were not modified.
