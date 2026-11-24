# TASK V2-02-IMP-06.3 — Targeted Forensic Deep-Dive: Manifest Read-Only Integrity & Sole V1 Resolution

## 1. Executive Summary

This deep-dive resolves the exact root causes and architectural behavior for the two remaining forensic groups identified in `TASK V2-02-IMP-06.2`:

- **G4 — Manifest Timestamp Rewrite on Read-Only Store Initialization (3 failures):**
  `FileSystemJsonStore.EnsureInitializedAsync()` unconditionally updates `manifest.LastUpdatedAtUtc` and `manifest.LastIntegrityVerifiedAtUtc` to `DateTime.UtcNow` and calls `WriteManifestAndIndexesAsync()` on every fresh store initialization, even when `manifest.json` already exists, `IntegrityVerificationStatus == "Verified"`, zero WAL rollbacks occurred, zero missing collections were materialized, and all collection hashes/counts match. **This is an unnecessary write side-effect on read-only reopen** that violates the zero-write expectation on an unchanged verified store.
- **G7 — Stage 5 Sole V1 Dry-Run Resolution Mismatch (1 failure, plus latent Scenario 18 issue):**
  `LegacyAuditChecklistBackfillService` is **correct**. The failure in `Stage5LegacyAuditChecklistBackfillTests.Scenarios_15_To_18_SoleV1_MultiCatalogue_RecommendationBoundary_AndEmptyStore` (`Stage5LegacyAuditChecklistBackfillTests.cs:412`) is a **test-fixture defect**: `new InMemoryIsoDbContext()` instantiates `InMemoryIsoStore()`, whose constructor (`InMemoryIsoDbContext.cs:83-106`) automatically pre-seeds `InstitutionalChecklistCatalogSeed.CreateOfficialChecklist()`. Calling `SeedBaseCatalog(dbSole, ..., includeChecklist: true)` then adds a **second** `InstitutionalChecklist`, making `checklistsById.Count == 2`, so `EvaluateSingleAudit()` (`LegacyAuditChecklistBackfillService.cs:642`) legitimately refuses Sole V1 inference. Additionally, Scenario 18 (`dbEmpty` at `Stage5LegacyAuditChecklistBackfillTests.cs:435-448`) suffers from the same pre-seeded store assumption (`Count == 1` instead of `0`).

---

## 2. Git Baseline & Safety Verification

- **Repository:** `mohammad2004-ai/ISO-Project` (`https://github.com/mohammad2004-ai/ISO-Project.git`)
- **Working Branch:** `v2/planning`
- **Starting HEAD:** `dd4bbfb555ad703c76094d249fc78f77b7b665b2`
- **Protected `main` / `origin/main`:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)
- **Prior Report Verified:** `docs/v2/reviews/TASK_V2-02-IMP-06.2_FULL_BACKEND_REGRESSION_FORENSIC_REPORT.md` present
- **Code Modification Status:** Zero `.cs` source files, test files, config files, or production data files were modified.

---

## 3. G4 Complete Root-Cause Analysis — Manifest Read-Only Integrity

### 3.1 Exact Execution Trace (`FileSystemJsonStore.EnsureInitializedAsync`)

1. **Directory & Lock Setup (`FileSystemJsonStore.cs:90-100`):**
   Creates `state/`, `journal/`, `transactions/`, `indexes/`, `backups/`, `attachments/*` and acquires `_concurrency.EnsureProcessInstanceLock(StorageRootPath)`.
2. **Startup WAL Recovery & Verification (`FileSystemJsonStore.cs:103` -> `JsonRecoveryService.cs:44-180`):**
   - Cleans orphaned `.tmp` files (`outcome.CleanedTempFilesCount`).
   - Rolls back any interrupted WAL `tx-*` directories in `Prepared` or `Active` state (`outcome.RolledBackTransactionsCount`).
   - Validates `manifest.json` `FormatVersion` and `SchemaVersion` (`outcome.ManifestPresent`).
   - Parses and schema-validates all existing `state/*.json` collection files.
3. **Manifest Load & Collection Inventory Scan (`FileSystemJsonStore.cs:105-163`):**
   - Loads `manifest.json` if present, or constructs a new `JsonStorageManifest`.
   - For each collection in `JsonCollectionNames.All`:
     - If `state/<file>` exists: reads bytes, loads into `committed` and `working`, verifies `entry.SchemaVersion == _options.SchemaVersion`, and rebuilds `loadedManifest.CollectionInventory[colName]` with `RecordCount`, `Sha256`, `SchemaVersion`, and `LastUpdatedAtUtc = fi.LastWriteTimeUtc`.
     - If missing: adds `colName` to `missingCollections`.
4. **Conditional Auto-Seed Bootstrap (`FileSystemJsonStore.cs:166-230`):**
   - If `_options.AutoSeedInstitutionalCatalog` is true and catalog/cycle collections are empty, seeds them and adds them to `missingCollections`.
   - If `_options.AutoSeedTrustedScannerIdentities` is true and scanner identities are empty, seeds `zu-clamav-daemon` and adds to `missingCollections`.
5. **Authoritative Startup Integrity Inspection (`FileSystemJsonStore.cs:232-241`):**
   - Calls `committed.FixupNavigations()`, `working.FixupNavigations()`, and `_validator.InspectIntegrity(committed)`. Throws `JsonStartupIntegrityException` if invalid.
6. **Missing Collection Materialization (`FileSystemJsonStore.cs:244-266`):**
   - Writes any `missingCollections` atomically via `JsonEntitySerializer.WriteAtomicAsync` and updates `loadedManifest.CollectionInventory[colName]`.
7. **Unconditional Manifest & Index Publication (`FileSystemJsonStore.cs:268-276`, `601-654`):**
   ```csharp
   loadedManifest.LastUpdatedAtUtc = now;
   loadedManifest.IntegrityVerificationStatus = "Verified";
   loadedManifest.LastIntegrityVerifiedAtUtc = now;
   CommittedState = committed;
   WorkingState = working;
   Manifest = loadedManifest;
   await WriteManifestAndIndexesAsync(cancellationToken);
   ```
   `WriteManifestAndIndexesAsync()` unconditionally writes `manifest.json`, `indexes/users_by_identifier.json`, `indexes/active_hc_rep.json`, and `indexes/audits_by_unit_status.json` via `WriteAtomicAsync`.

### 3.2 Root Cause & Architectural Determination

- **Why the 3 Dry-Run tests fail:**
  `Stage5LegacyAuditChecklistBackfillTests.Scenarios_19_To_24` (`:502`), `Stage6V2CatalogueImportAndActivationTests.Scenarios_01_To_13` (`:248`), and `Stage6_1_CorrectionB` (`:738`) seed a store, capture `CaptureStoreBytes(root)` across every file under `root`, and then open a **new** `ServiceProvider` to call `RunDryRunAsync()`. Opening the new `ServiceProvider` triggers `EnsureInitializedAsync()`, which unconditionally overwrites `manifest.json` with a new `LastUpdatedAtUtc` / `LastIntegrityVerifiedAtUtc` (`DateTime.UtcNow`) at byte offset ~216–218 (and rewrites `indexes/*.json`), even though zero state collections changed.
- **Architectural Determination:**
  Unconditionally rewriting `manifest.json` and `indexes/*.json` on an unchanged, already-verified store reopen is an **unnecessary write side-effect (minor architectural defect)**.
  - **Read-only reopen** (existing `manifest.json`, `IntegrityVerificationStatus == "Verified"`, zero WAL rollbacks, zero orphaned temp cleanups, zero missing/auto-seeded collections, all `CollectionInventory` entries matching `FileName`/`SchemaVersion`/`RecordCount`/`Sha256`, and all index files present) **must perform zero persistent writes**.
  - **Does skipping the rewrite risk stale inventory or integrity status?** **No**, provided skipping is gated on strict equality checks proving that `loadedManifest` on disk already has `IntegrityVerificationStatus == "Verified"`, identical `FormatVersion`/`SchemaVersion`, and identical `CollectionInventory` (`RecordCount`, `Sha256`, `SchemaVersion`, `FileName`) for every collection, and all index files already exist.
  - **Concurrency & Crash Consistency:** Skipping unnecessary writes on read-only reopen *improves* crash safety and eliminates spurious disk I/O while preserving atomic `WriteAtomicAsync` publication whenever actual recovery, bootstrap, materialization, or inventory reconciliation occurs.

---

## 4. G7 Complete Root-Cause Analysis — Sole V1 Resolution

### 4.1 Exact Execution Trace (`Scenarios_15_To_18` at `Stage5LegacyAuditChecklistBackfillTests.cs:401-449`)

1. **Line 404:** `using (var dbSole = new InMemoryIsoDbContext())`
   - Calls `InMemoryIsoDbContext(InMemoryIsoStore? store = null)` (`InMemoryIsoDbContext.cs:488-491`), which creates `new InMemoryIsoStore()`.
   - `InMemoryIsoStore()` constructor (`InMemoryIsoDbContext.cs:83-106`) **automatically seeds** the official V1 checklist (`InstitutionalChecklistCatalogSeed.CreateOfficialChecklist()`, `Id = d7000001-0000-0000-0000-000000000001`, `ChecklistCode = "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK"`, `Version = "1.0"`, `Status = "Approved"`, `IsActive = true`) into `Store.InstitutionalChecklists`.
2. **Line 406:** `SeedBaseCatalog(dbSole, "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK", "1.0", includeChecklist: true)`
   - Inserts a **second** `InstitutionalChecklist` (`Id = chkId = Guid.NewGuid()`, `ChecklistCode = "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK"`, `Version = "1.0"`, `Status = "Approved"`, `IsActive = true`).
   - Resulting count: `dbSole.InstitutionalChecklists.Count == 2`.
3. **Lines 407–409:** Inserts `aSole` (`CurrentStatus = "Draft"`, `InstitutionalChecklistId = null`, zero artifacts) and calls `SaveChangesAsync()`.
4. **Line 411:** `BuildInMemoryBackfillService(dbSole).RunDryRunAsync()` -> `BuildDryRunReportInternalAsync()` (`LegacyAuditChecklistBackfillService.cs:216-217`) loads `checklistsById` with **2** entries.
5. **Line 411 -> `EvaluateSingleAudit()` (`LegacyAuditChecklistBackfillService.cs:642`):**
   - `authoritativeIds.Count == 0`, `finalizedReports.Count == 0`, `checklistsById.Count == 2` (`!= 1`).
   - The `if (checklistsById.Count == 1)` Sole V1 branch is **not** entered; the audit is classified as `MANUAL_REVIEW_REQUIRED`.
   - `report.ResolvableBySoleV1Rule` is **`0`**, failing `Assert.Equal(1, report.ResolvableBySoleV1Rule)` at `Stage5LegacyAuditChecklistBackfillTests.cs:412`.

### 4.2 Latent Secondary Finding in Scenario 18 (`Stage5LegacyAuditChecklistBackfillTests.cs:435-448`)

- Scenario 18 ("Empty catalogue store") also uses `using (var dbEmpty = new InMemoryIsoDbContext())` with `SeedBaseCatalog(dbEmpty, includeChecklist: false)`.
- Because `InMemoryIsoStore()` pre-seeds 1 V1 checklist, `dbEmpty.InstitutionalChecklists.Count` is **1** rather than **0**. Once line 412 is fixed, line 444 (`Assert.Equal(1, report.NoCatalogueApplicable)`) would fail unless `dbEmpty` clears the pre-seeded catalogue collections first.

### 4.3 Production vs. Test Classification

- **`LegacyAuditChecklistBackfillService` (Production):** **No defect.** It correctly refuses Sole V1 inference when `checklistsById.Count != 1`.
- **`Stage5LegacyAuditChecklistBackfillTests` (Test Fixture):** **Test-fixture defect.** Both `dbSole` (Scenario 15) and `dbEmpty` (Scenario 18) failed to account for `InMemoryIsoStore()` pre-seeding the official V1 checklist. Notice `FileSystemJsonStore` tests in the same file set `opts.AutoSeedInstitutionalCatalog = false`, whereas `InMemoryIsoDbContext` has no such option and always seeds in `InMemoryIsoStore()`.

---

## 5. Cross-Cutting Regression Analysis

- **JSON Storage Transaction Boundaries:** Skipping `WriteManifestAndIndexesAsync()` when `EnsureInitializedAsync()` performs zero state repairs/bootstraps does not affect `JsonTransactionManager` commits; every mutating transaction still updates `Manifest` and calls `WriteManifestAndIndexesAsync()` at `FileSystemJsonStore.cs:469` and `:557`.
- **Startup Integrity & WAL Recovery:** `_recovery.RecoverAndVerifyOnStartupAsync()` and `_validator.InspectIntegrity(committed)` still execute unconditionally on every `EnsureInitializedAsync()`. Only the redundant disk rewrite when everything is already `"Verified"` and unchanged is avoided.
- **Stage 5 & Stage 6 Dry-Run Zero-Write Guarantees:** Fixing G4 makes the strict full-directory `CaptureStoreBytes(root)` / `CaptureStoreStateBytes(root)` zero-write proof genuinely pass without weakening the test assertions or excluding `manifest.json`.
- **Idempotency & Sole V1 Safety:** Keeping `LegacyAuditChecklistBackfillService` untouched preserves strict Sole V1 gating (`checklistsById.Count == 1` AND exact `ZU_OFFICIAL_INTERNAL_AUDIT_BOOK` `1.0` match).

---

## 6. Proposed Architectural Corrections & Test Plan (For IMP-06.4)

### 6.1 G4 Architectural Correction (`FileSystemJsonStore.cs`)

In `EnsureInitializedAsync()`:
1. Before rebuilding `loadedManifest.CollectionInventory`, capture whether `manifest.json` existed (`recoveryOutcome.ManifestPresent`), whether its `IntegrityVerificationStatus == "Verified"`, and compare each existing collection's prior `CollectionManifestEntry` (`FileName`, `SchemaVersion`, `RecordCount`, `Sha256`) against the loaded collection's values.
2. Track `bool stateOrBootstrapModified = recoveryOutcome.RolledBackTransactionsCount > 0 || missingCollections.Count > 0 || !recoveryOutcome.ManifestPresent;`
3. Track `bool inventoryChanged` (true if any collection's `RecordCount`, `Sha256`, `SchemaVersion`, or `FileName` differs from the loaded manifest entry, or if `loadedManifest.CollectionInventory.Count != JsonCollectionNames.All.Count`).
4. Track `bool indexesMissing = !File.Exists(usersIdx) || !File.Exists(hcRepIdx) || !File.Exists(auditsIdx);`
5. Only update `LastUpdatedAtUtc` / `LastIntegrityVerifiedAtUtc` and call `WriteManifestAndIndexesAsync(cancellationToken)` when:
   `stateOrBootstrapModified || inventoryChanged || indexesMissing || !string.Equals(loadedManifest.IntegrityVerificationStatus, "Verified", StringComparison.Ordinal)`.
   Otherwise, keep `loadedManifest` timestamps untouched and skip `WriteManifestAndIndexesAsync()`, while still setting `CommittedState`, `WorkingState`, `Manifest`, and `_initialized = true`.

### 6.2 G7 Test Fixture Correction (`Stage5LegacyAuditChecklistBackfillTests.cs`)

1. Add a small local helper in `Stage5LegacyAuditChecklistBackfillTests.cs`, e.g. `CreateEmptyInMemoryDbContext()`, that constructs `new InMemoryIsoDbContext()` and clears the pre-seeded catalogue collections (`Store.InstitutionalChecklists.Clear()`, `InstitutionalAuditDomains.Clear()`, `InstitutionalChecklistQuestions.Clear()`, `InstitutionalRequiredEvidenceItems.Clear()`, `InstitutionalQuestionRequiredEvidences.Clear()`, `InstitutionalHistoricalRecords.Clear()`).
2. Use `CreateEmptyInMemoryDbContext()` in Scenario 15 (`dbSole`, then `SeedBaseCatalog(..., includeChecklist: true)` -> `Count == 1`) and Scenario 18 (`dbEmpty`, then `SeedBaseCatalog(..., includeChecklist: false)` -> `Count == 0`).

### 6.3 Proposed Acceptance Criteria & Regression Tests for IMP-06.4

1. **G4 Read-Only Reopen Test:** Verify that reopening an already-initialized, verified `FileSystemJsonStore` with a fresh `ServiceProvider` produces **zero byte changes** across all files under `StorageRootPath` (including `manifest.json` and `indexes/*.json`).
2. **G4 Repair/Bootstrap Write Test:** Verify that when a collection file is missing, WAL rollback occurs, `IntegrityVerificationStatus != "Verified"`, or a collection's `Sha256` differs from `manifest.json`, `EnsureInitializedAsync()` **does** rewrite `manifest.json` and `indexes/*.json` atomically with `IntegrityVerificationStatus = "Verified"`.
3. **G7 Sole V1 & Empty Store Tests:** Verify `Scenarios_15_To_18` passes with `ResolvableBySoleV1Rule == 1` (Scenario 15) and `NoCatalogueApplicable == 1` (Scenario 18), while multi-catalogue (Scenarios 16–17) still yields `MANUAL_REVIEW_REQUIRED`.

---

## 7. Prioritized Implementation Plan for IMP-06.4

1. **Step 1 (P1):** Apply the conditional manifest/index write guard in `FileSystemJsonStore.EnsureInitializedAsync()` (`FileSystemJsonStore.cs`) and verify `Stage5` (`Scenarios_19_To_24`) and `Stage6` (`Scenarios_01_To_13`, `Stage6_1_CorrectionB`) pass with zero changes to their byte-equality assertions.
2. **Step 2 (P1):** Update `Stage5LegacyAuditChecklistBackfillTests.Scenarios_15_To_18` (`dbSole` and `dbEmpty`) to use `CreateEmptyInMemoryDbContext()` so `InstitutionalChecklists` starts empty before test seeding.
3. **Step 3 (P2):** Add dedicated unit tests for read-only reopen vs. repair/reconciliation manifest publication in `JsonStorageEngineAndMigrationTests` (or Stage 6 tests).
4. **Step 4 (Verification):** Run `Stage5`, `Stage6`, `JsonStorageEngineAndMigrationTests`, and the full backend suite to confirm G4 and G7 are 100% resolved with zero regressions.
