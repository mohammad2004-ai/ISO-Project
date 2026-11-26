# TASK V2-02-IMP-06.5 — Newly Exposed Regression Forensic Investigation Report

**Final Forensic Verdict:** `FORENSICALLY RESOLVED — REMEDIATION REQUIRED`

---

## 1. Executive Summary

A strictly read-only forensic investigation was conducted on `v2/planning` (`62c4d937e75da45fe1854b7dafee4a3d2fa771ed`) covering the two test failures newly exposed after resolving G4 in `TASK V2-02-IMP-06.4`, plus the manifest unknown-inventory-entry edge case:

- **Finding A — Stage 5 Authorization Exception Contract (`Scenarios_19_To_24` at `Stage5LegacyAuditChecklistBackfillTests.cs:530`):**
  **Test assertion defect (Confirmed).** `QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync` intentionally throws `QualityManagerAuthorizationException : Exception` (not `UnauthorizedAccessException`), which every controller maps to HTTP `403` and every other service-layer authorization test asserts directly.
- **Finding B — Stage 6 Translation Count Discrepancy (`Scenarios_01_To_13` at `Stage6V2CatalogueImportAndActivationTests.cs:279`):**
  **Incorrect application metric, pre-existing from `563055f` and masked by G4 (Confirmed).** In `V2CatalogueImportService.cs:749-750`, `missingEnQ = localMissingEnQ;` and `missingEnEv = localMissingEnEv;` are assigned **before** the `source.Entities` loop (`:762-814`), so only the 24 common questions (and 28 common evidence items) are reported instead of all 72 questions (24 common + 48 entity-specific) and 83 evidence items (28 common + 55 entity-specific) that have `translation_en == null` in the approved source JSON.
- **Finding C — Manifest Unknown Inventory Entries (`FileSystemJsonStore.cs:122-123`):**
  **Confirmed repeated-publication defect.** `EnsureInitializedAsync()` flags `inventoryChanged = true` when `loadedManifest.CollectionInventory.Count != JsonCollectionNames.All.Count`, but never removes or rejects unknown keys during the `JsonCollectionNames.All` loop. As a result, `WriteManifestAndIndexesAsync()` writes the unknown key back into `manifest.json`, causing repeated manifest/index rewrites on every subsequent clean reopen.

---

## 2. Investigation Scope & Exact Baseline

- **Repository:** `mohammad2004-ai/ISO-Project`
- **Branch:** `v2/planning`
- **Current Commit:** `62c4d937e75da45fe1854b7dafee4a3d2fa771ed`
- **Frozen V1 Baseline (`main` / `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)
- **Baseline Test Counts from `TASK_V2-02-IMP-06.4_TARGETED_REMEDIATION_REPORT.md`:**
  - Targeted suite (`task-26666`): `16 total, 14 passed, 2 failed, 0 skipped`
  - Full backend suite (`task-26696`, `imp-06-4-full.trx`): `745 total, 710 passed, 35 failed, 0 skipped`
  - G4: resolved; G7: resolved; complete backend suite still has 35 failures (not claimed healthy).
- **Read-Only Constraint:** Zero source, test, fixture, seed, migration, or configuration files were modified.

---

## 3. Classification Summary Table

| Finding | Classification | Evidence Strength | Remediation Required |
|---|---|---|---|
| A — Authorization exception | Test assertion defect | Confirmed | Yes (test-only: update assertion to `QualityManagerAuthorizationException`) |
| B — Translation count | Incorrect application metric (pre-existing from `563055f`, exposed by G4 fix) | Confirmed | Yes (production fix: assign `missingEnQ`/`missingEnEv` after `source.Entities` loop) |
| C — Manifest inventory | Confirmed repeated-publication defect | Confirmed | Yes (production fix: reject or reconcile unknown `CollectionInventory` keys) |

---

## 4. Finding A — Stage 5 Authorization Exception Contract

### 4.1 Evidence & Exact Code Paths
- **Exception Definition (`backend/ZU.IsoSystem.Api/Services/Security/QualityManagerAuthorizationGuard.cs:9-16`):**
  ```csharp
  public sealed class QualityManagerAuthorizationException : Exception
  ```
  It inherits directly from `System.Exception`, **not** `System.UnauthorizedAccessException`.
- **Guard & Service Call Site:**
  `LegacyAuditChecklistBackfillService.ExecuteApprovedBackfillAsync` (`LegacyAuditChecklistBackfillService.cs:70`) invokes `QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync(_db, request.ApprovingUserId)` (`QualityManagerAuthorizationGuard.cs:27-59`), which throws `QualityManagerAuthorizationException("FORBIDDEN_ROLE", ...)` when the caller lacks an active `ROLE_QUALITY_MANAGER` assignment.
- **Controller / API Response Mapping:**
  Controllers across the API explicitly catch `QualityManagerAuthorizationException` and return HTTP `403` (`ErrorResponseDto { ErrorCode = e.ErrorCode, Message = e.Message }`), e.g. `AuditsController.cs:128,282,491`, `InstitutionalChecklistController.cs:272`, `AuditReportsController.cs:39,66,91,125`, `HealthCenterRepController.cs:38,57,76,99,121,143`, `AiAdvisoryController.cs:104,151`, `DashboardController.cs:36`, `QualityOfficersController.cs:169,217`, and `StandardsController.cs:114`.
- **Repository Test Precedent:**
  Equivalent service-layer authorization tests uniformly assert `QualityManagerAuthorizationException`:
  - `Dev04WorkflowPoliciesAndReportsTests.cs:765,767,769,973`
  - `Dev06AiMasIntegrationTests.cs:1283`
  - `P2AP0SecurityRemediationTests.cs:475`
  - `QualityManagerUiCompletionTests.cs:1250,1256`
- **Failing Test Assertion (`Stage5LegacyAuditChecklistBackfillTests.cs:530`):**
  ```csharp
  await Assert.ThrowsAsync<UnauthorizedAccessException>(() => svc.ExecuteApprovedBackfillAsync(...));
  ```

### 4.2 Historical Comparison & Root Cause
- Prior to IMP-06.4, `Scenarios_19_To_24` failed earlier at `Stage5LegacyAuditChecklistBackfillTests.cs:502` (G4 `manifest.json` timestamp rewrite), masking line 530.
- Once G4 was resolved in IMP-06.4, execution reached line 530 and exposed that the test asserted `UnauthorizedAccessException` instead of the established `QualityManagerAuthorizationException` contract.

### 4.3 Impact & Recommended Remediation Direction
- **Impact:** Test-only; production authorization enforcement and HTTP 403 mapping are intact.
- **Recommended Direction:** Update `Stage5LegacyAuditChecklistBackfillTests.cs:530` to `await Assert.ThrowsAsync<QualityManagerAuthorizationException>(...)` (optionally asserting `ex.ErrorCode == "FORBIDDEN_ROLE"`). Do not alter `QualityManagerAuthorizationException` inheritance.

---

## 5. Finding B — Stage 6 Translation Count Discrepancy

### 5.1 Evidence & Exact Code Paths
- **Source Catalogue Verification (`docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json`):**
  Direct inspection of the approved source JSON confirms:
  - Common questions: `24` total, `24` with `translation_en == null`.
  - Entity-specific questions (across all 8 entity profiles): `48` total, `48` with `translation_en == null`.
  - **Combined questions missing English translation: `24 + 48 = 72`.**
  - Common evidence items: `28` total, `28` with `translation_en == null`.
  - Entity-specific evidence items: `55` total, `55` with `translation_en == null`.
  - **Combined evidence items missing English translation: `28 + 55 = 83`.**
- **Metric Implementation (`backend/ZU.IsoSystem.Api/Services/Compliance/V2CatalogueImportService.cs:656-815`):**
  - `ProcessDomain(...)` increments `localMissingEnQ` (`:696`, `if (q.TranslationEn == null) localMissingEnQ++;`) and `localMissingEnEv` (`:726`, `if (e.TranslationEn == null) localMissingEnEv++;`).
  - Lines `744-750`:
    ```csharp
    foreach (var d in source.CommonDomains ?? new List<SourceDomain>())
    {
        ProcessDomain(d, "Shared", null, ref commonDom, ref commonQ, ref commonEv);
    }

    missingEnQ = localMissingEnQ;
    missingEnEv = localMissingEnEv;
    ```
  - Lines `762-814`: Iterates over `source.Entities` and calls `ProcessDomain(...)`, which continues incrementing `localMissingEnQ` (from `24` to `72`) and `localMissingEnEv` (from `28` to `83`), **but `missingEnQ` and `missingEnEv` are never assigned again after line `750`**.
- **Test Expectation (`Stage6V2CatalogueImportAndActivationTests.cs:279-280`):**
  Expects `72` for `QuestionsWithMissingEnTranslation` and `83` for `EvidenceItemsWithMissingEnTranslation`, matching the full catalogue (`24 + 48 = 72` and `28 + 55 = 83`).

### 5.2 Historical Comparison & Root Cause
- Present since commit `563055f` (`TASK V2-02-IMP-06`); previously masked in `Scenarios_01_To_13` by the earlier G4 failure at line `248`.
- **Root Cause:** Premature output-parameter assignment (`missingEnQ = localMissingEnQ; missingEnEv = localMissingEnEv;` at `V2CatalogueImportService.cs:749-750`) before processing `source.Entities`.

### 5.3 Impact & Recommended Remediation Direction
- **Impact:** Dry-run manifest/report underreports missing English translations (`24`/`28` common-only instead of `72`/`83` total). Materialized DB entities are unaffected (`QuestionTextEn` / `EvidenceNameEn` are already set to `string.Empty` for all 72/83 items).
- **Recommended Direction:** Move `missingEnQ = localMissingEnQ;` and `missingEnEv = localMissingEnEv;` to **after** the `source.Entities` loop in `V2CatalogueImportService.cs`. Add an assertion covering `EvidenceItemsWithMissingEnTranslation == 83` as well.

---

## 6. Finding C — Manifest Unknown Inventory Entries

### 6.1 Evidence & Exact Code Paths
- **Manifest Schema (`JsonStorageManifest.cs:17`):**
  `CollectionInventory` is `Dictionary<string, CollectionManifestEntry>` (`StringComparer.OrdinalIgnoreCase`).
- **Startup Recovery (`JsonRecoveryService.cs:118-165`):**
  Validates `FormatVersion` and `SchemaVersion` on `manifest.json` and parses all `state/*.json` files listed in `JsonCollectionNames.All`. It does **not** reject or prune unknown keys in `manifest.CollectionInventory`.
- **Initialization & Publication Gate (`FileSystemJsonStore.cs:122-185`, `292-316`):**
  1. Line `122-123`: Sets `inventoryChanged = !manifestExisted || loadedManifest.CollectionInventory.Count != JsonCollectionNames.All.Count;`.
  2. Lines `129-185`: Loops exclusively over `JsonCollectionNames.All` (`52` known collections), updating `loadedManifest.CollectionInventory[colName]`. Any extra/unknown key in `loadedManifest.CollectionInventory` (making `Count == 53 != 52`) is **neither removed nor rejected**.
  3. Lines `293-316`: `requiresPublication` evaluates to `true` because `inventoryChanged == true`, so `WriteManifestAndIndexesAsync()` writes `loadedManifest` **still containing the unknown key** back to `manifest.json`.
  4. On every subsequent reopen, `Count != 52` triggers `requiresPublication = true` again, producing **repeated manifest and index writes on every startup**.

### 6.2 Impact & Recommended Remediation Direction
- **Impact:** Any manifest containing an unknown or retired collection key survives initialization and defeats IMP-06.4's zero-write clean-reopen guarantee on every startup.
- **Recommended Direction:** Decide explicitly between strict rejection vs. controlled reconciliation:
  - **Strict option (recommended for V1/V2 integrity):** In `JsonRecoveryService.RecoverAndVerifyOnStartupAsync` (or `FileSystemJsonStore.EnsureInitializedAsync`), detect any key in `CollectionInventory` not present in `JsonCollectionNames.All` and fail closed (or require explicit migration) rather than silently carrying unknown inventory keys.
  - **Reconciliation option (if forward-compatibility pruning is desired):** Prune unknown keys only if schema/manifest reconciliation is explicitly permitted, so the persisted manifest converges to `JsonCollectionNames.All.Count` in one initialization rather than looping indefinitely.

---

## 7. Unresolved Questions

1. For Finding C, should an unknown key in `manifest.CollectionInventory` **fail closed** on startup (`JsonStartupIntegrityException` / `JsonSchemaVersionMismatchException`) or be **pruned and logged** during reconciliation? (Requires architectural confirmation before IMP-06.6 implementation.)

---

## 8. Final Forensic Verdict

**`FORENSICALLY RESOLVED — REMEDIATION REQUIRED`**

All three findings have confirmed root causes backed by direct code, source-data, and test evidence. No application or test code was modified in this task. Remediation should be authorized in a dedicated follow-up task (`IMP-06.6`).
