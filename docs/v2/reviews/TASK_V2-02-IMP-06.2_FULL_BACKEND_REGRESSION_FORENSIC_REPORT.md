# TASK V2-02-IMP-06.2 — Full Backend Regression Failure Forensics Report

## 1. Executive Summary & Git State

- **Repository:** `mohammad2004-ai/ISO-Project`
- **Branch:** `v2/planning`
- **Current HEAD:** `1897a25f8085bfeb263f6d920fe046c8bfe3081a` (`TASK V2-02-IMP-06.1`)
- **Baseline Parent Compared:** `563055ffd9e491f76f66ee59297a36ff470796bf` (`TASK V2-02-IMP-06`)
- **Frozen V1 `main` / `origin/main`:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)
- **Full Suite Run (`current-head-final.trx`):** **743 total, 706 passed, 37 failed, 0 skipped** (Duration: `3 m 4 s`)
- **Code Modification Confirmation:** **Zero application source code, test code, or production data files were modified** during this investigation.

### High-Level Verdict

- **Zero security, authorization, or integrity regressions** were introduced by `TASK V2-02-IMP-06.1`.
- **31 of 37 failures** (`Stage2JsonIntegrityGuardTests` [24], `Stage2ClosureRemediationTests` [4], `Dev06AiMasIntegrationTests` [2], `HealthCenterRequirementsGuideTests` [1]) are **pre-existing** on `563055ffd9e491f76f66ee59297a36ff470796bf` and caused by either outdated test fixtures violating stricter Stage 2.5+ integrity rules or a missing Python `.venv` for `ai-service`.
- **3 failures** (`Stage5` `Scenarios_19_To_24`, `Stage6` `Scenarios_01_To_13`, `Stage6` `Stage6_1_CorrectionB`) stem from `FileSystemJsonStore.EnsureInitializedAsync()` unconditionally rewriting `manifest.json` timestamps (`LastUpdatedAtUtc`, `LastIntegrityVerifiedAtUtc`) on read-only store initialization, failing strict byte-for-byte `CaptureStoreBytes(root)` dry-run assertions.
- **3 remaining failures** are isolated test-fixture/portability issues: Windows backslash vs. forward-slash key lookup in `Stage5` `Scenario_26`, an intentionally invalid cross-checklist fixture in `Stage6` `Scenarios_14_To_17`, and `Stage5` `Scenarios_15_To_18` (`Expected: 1, Actual: 0` for `ResolvableBySoleV1Rule`).

---

## 2. Failure Classification Summary

| Group | Root-Cause Category | Count | Severity | Affected File(s) & Line(s) |
|---|---|---:|---|---|
| **G1** | Outdated test fixtures: inserting new `Audit` in `'Assessment'` or `'ReadyForClosure'` instead of `'Draft'`/`'Ready'` (`INVALID_INITIAL_AUDIT_STATUS`) | 28 | **P1** | `Stage2JsonIntegrityGuardTests.cs:162` (24), `Stage2ClosureRemediationTests.cs:163,279,356,440` (4); enforced at `JsonIntegrityValidator.cs:1333-1338` |
| **G2** | Outdated test fixture: adding a new `InstitutionalAuditDomain` under protected V1 checklist (`CATALOGUE_IMMUTABLE_OR_REFERENCED`) | 1 | **P1** | `HealthCenterRequirementsGuideTests.cs:81`; enforced at `JsonIntegrityValidator.cs:2145-2152` |
| **G3** | Environment/dependency missing: `ai-service/.venv` absent and system Python lacks `fastapi`, `langgraph`, `pymupdf`, `docx` | 2 | **P2** | `Dev06AiMasIntegrationTests.cs:597` (called at `:668`, `:1735`) |
| **G4** | `FileSystemJsonStore.EnsureInitializedAsync()` rewrites `manifest.json` timestamps on read-only open, breaking full-directory byte-equality dry-run checks | 3 | **P2** | `FileSystemJsonStore.cs:268-276`; asserted at `Stage5LegacyAuditChecklistBackfillTests.cs:502`, `Stage6V2CatalogueImportAndActivationTests.cs:248,738` |
| **G5** | Windows path-separator mismatch (`state\audits.json` vs `state/audits.json`) in `CaptureStoreStateBytes` lookup | 1 | **P2** | `Stage5LegacyAuditChecklistBackfillTests.cs:228,796` |
| **G6** | Test fixture violates cross-checklist FK invariant (`AuditChecklistAssessment.ChecklistId` disagrees with `Question.Domain.ChecklistId`) | 1 | **P1** | `Stage6V2CatalogueImportAndActivationTests.cs:336-338`; enforced at `JsonIntegrityValidator.cs:1929` |
| **G7** | `Stage5` Sole V1 rule dry-run count mismatch (`Expected: 1, Actual: 0`) | 1 | **P1** | `Stage5LegacyAuditChecklistBackfillTests.cs:412` |
| **Total** | | **37** | | |

---

## 3. Complete Inventory of All 37 Failures (`current-head-final.trx`)

### Group G1 — `INVALID_INITIAL_AUDIT_STATUS` (28 failures, P1, Pre-Existing)

Enforced by `JsonIntegrityValidator.ValidateStateTransitionsAndImmutability` (`backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonIntegrityValidator.cs:1333-1338`):
> `Cannot insert new Audit '<id>' with initial CurrentStatus '<status>'; new audits must start in 'Draft' or 'Ready'.`

1. `Stage2ClosureRemediationTests.RemediationA_PostFinalizationFreezesAllReportContributors_AndAllowsSubsequentClosure` (`Stage2ClosureRemediationTests.cs:163`, initial status `'ReadyForClosure'`)
2. `Stage2ClosureRemediationTests.RemediationB_ReassigningRecordsIntoOrOutOfProtectedAudits_IsRejectedAndPersistedStateUnchanged` (`Stage2ClosureRemediationTests.cs:279`, `'Assessment'`)
3. `Stage2ClosureRemediationTests.RemediationC_GenuinePreparedWalCrash_RestoresPreTransactionState_AndIsIdempotent` (`Stage2ClosureRemediationTests.cs:356`, `'Assessment'`)
4. `Stage2ClosureRemediationTests.RemediationD_FinalizedSnapshot_ValidNoChecklistSucceeds_AndMissingChecklistIdOnBoundAuditFailsClosed` (`Stage2ClosureRemediationTests.cs:440`, `'ReadyForClosure'`)
5. `Stage2JsonIntegrityGuardTests.A01_AuditBindingPointsToNonexistentChecklist_Rejected` (`Stage2JsonIntegrityGuardTests.cs:162` via `:262`, `'Assessment'`)
6. `Stage2JsonIntegrityGuardTests.A02_FinalizedReportChecklistPointsToNonexistentChecklist_Rejected` (`:162` via `:282`)
7. `Stage2JsonIntegrityGuardTests.A03_AssessmentChecklistDiffersFromQuestionDomainChecklist_Rejected` (`:162` via `:304`)
8. `Stage2JsonIntegrityGuardTests.A04_AssessmentChecklistVersionDiffersFromChecklistVersion_Rejected` (`:162` via `:323`)
9. `Stage2JsonIntegrityGuardTests.A05_EvidenceObservationCrossesChecklistOwnership_Rejected` (`:162` via `:342`)
10. `Stage2JsonIntegrityGuardTests.A06_EvidenceLinkCrossesChecklistOwnership_Rejected` (`:162` via `:360`)
11. `Stage2JsonIntegrityGuardTests.A07_FindingLinkCrossesChecklistOwnership_Rejected` (`:162` via `:379`)
12. `Stage2JsonIntegrityGuardTests.A08_FindingLinkAuditIdDiffersFromAuditFindingAuditId_Rejected` (`:162` via `:402`)
13. `Stage2JsonIntegrityGuardTests.A09_AuditFindingChecklistQuestionIdCrossesAuditBinding_Rejected` (`:162` via `:431`)
14. `Stage2JsonIntegrityGuardTests.A10_QuestionRequiredEvidenceMappingCrossesChecklistOwnership_Rejected` (`:162` via `:450`)
15. `Stage2JsonIntegrityGuardTests.A11_ValidUnboundV1AuditWithZeroChecklistArtifacts_RemainsValid` (`:162` via `:471`)
16. `Stage2JsonIntegrityGuardTests.B16_21_ExecutionAndLinkCompositeDuplicatesRejected_AndInactiveLinksPermitted` (`:162` via `:538`)
17. `Stage2JsonIntegrityGuardTests.C23_29_ApprovedAndReferencedCatalogueAndChildrenAreImmutable` (`:162` via `:593`)
18. `Stage2JsonIntegrityGuardTests.C28_DraftChecklistReferencedByAudit_BecomesProtected` (`:162` via `:643`)
19. `Stage2JsonIntegrityGuardTests.C30_32_InitialApprovedImport_AtomicSupersession_AndInvalidDeactivation` (`:162` via `:666`)
20. `Stage2JsonIntegrityGuardTests.D33_36_AuditBindingWriteOnceRules` (`:162` via `:705`)
21. `Stage2JsonIntegrityGuardTests.E37_40_FinalizedSnapshotMissingMalformedAndMetadataMismatchFailClosed` (`:162` via `:742`)
22. `Stage2JsonIntegrityGuardTests.E41_48_FinalizedReportAndInputsFrozen_WhileSameTransactionFinalizationSucceeds` (`:162` via `:778`)
23. `Stage2JsonIntegrityGuardTests.E49_50_ClosedAuditFreezesExecutionRecords_AndBlocksSimultaneousMutationOnClose` (`:162` via `:861`)
24. `Stage2JsonIntegrityGuardTests.F51_55_59_60_StartupCorruptionAbortsInitializationAndPreservesUnverifiedState(mode: "CorruptFK")` (`:162` via `:905`)
25. `Stage2JsonIntegrityGuardTests.F51_55_59_60_StartupCorruptionAbortsInitializationAndPreservesUnverifiedState(mode: "DuplicateComposite")` (`:162` via `:905`)
26. `Stage2JsonIntegrityGuardTests.F51_55_59_60_StartupCorruptionAbortsInitializationAndPreservesUnverifiedState(mode: "CrossChecklist")` (`:162` via `:905`)
27. `Stage2JsonIntegrityGuardTests.F51_55_59_60_StartupCorruptionAbortsInitializationAndPreservesUnverifiedState(mode: "MultipleActive")` (`:162` via `:905`)
28. `Stage2JsonIntegrityGuardTests.F51_55_59_60_StartupCorruptionAbortsInitializationAndPreservesUnverifiedState(mode: "CorruptFinalizedSnapshot")` (`:162` via `:905`)

### Group G2 — Protected V1 Catalogue Mutation in Test Setup (1 failure, P1, Pre-Existing)

29. `HealthCenterRequirementsGuideTests.HealthCenterGuide_EnforcesAuthorization_UnitApplicability_AndPreservesV1RoleBoundaries` (`HealthCenterRequirementsGuideTests.cs:81`)
    - **Rule:** `JsonIntegrityValidator.ValidateCatalogueImmutability` (`JsonIntegrityValidator.cs:2149`) throws `CATALOGUE_IMMUTABLE_OR_REFERENCED` because the test inserts a new `InstitutionalAuditDomain` (`IT99`) under the already-protected V1 checklist (`d7000001-0000-0000-0000-000000000001`).

### Group G3 — Missing Python `ai-service` Environment (2 failures, P2, Pre-Existing)

30. `Dev06AiMasIntegrationTests.LivePythonSubprocess_HealthReadiness_And_AnalyzeAudit_DegradedNoInference_PersistsStructuredHistory` (`Dev06AiMasIntegrationTests.cs:668` -> `:597`)
31. `Dev06AiMasIntegrationTests.NetToPythonAiService_EndToEnd_ScannedPdfAndMetadataOnlyNeverBecomeVerifiedCitations` (`Dev06AiMasIntegrationTests.cs:1735` -> `:597`)
    - **Cause:** `ResolvePythonInterpreter` finds no `ai-service/.venv` and no `ZU_AI_PYTHON_EXE`, and system Python 3.11.9 lacks `fastapi`, `langgraph`, `pymupdf`, `docx`.

### Group G4 — `manifest.json` Timestamp Rewrite on Store Initialization (3 failures, P2)

32. `Stage5LegacyAuditChecklistBackfillTests.Scenarios_19_To_24_DryRunZeroWrites_ApprovalGuards_AtomicExecution_AndIdempotency` (`Stage5LegacyAuditChecklistBackfillTests.cs:502`, pre-existing on `563055f`)
33. `Stage6V2CatalogueImportAndActivationTests.Scenarios_01_To_13_DryRunValidatesSourceInventoryDeterministically_WithZeroWrites` (`Stage6V2CatalogueImportAndActivationTests.cs:248`, pre-existing on `563055f`)
34. `Stage6V2CatalogueImportAndActivationTests.Stage6_1_CorrectionB_PinnedSourceJsonSha256_RejectsTamperedContentAndMetadataWithZeroWrites` (`Stage6V2CatalogueImportAndActivationTests.cs:738`, new test in `06.1` hitting the same behavior)
    - **Cause:** `FileSystemJsonStore.EnsureInitializedAsync()` (`FileSystemJsonStore.cs:268-276`) unconditionally updates `LastUpdatedAtUtc` and `LastIntegrityVerifiedAtUtc` and calls `WriteManifestAndIndexesAsync()` even when no collection data changed.

### Group G5 — Windows Path Separator Key Lookup (1 failure, P2, Pre-Existing)

35. `Stage5LegacyAuditChecklistBackfillTests.Scenario_26_DurablePersistenceAcrossReopenedStore_PreservesUnrelatedCollectionsAndSnapshots` (`Stage5LegacyAuditChecklistBackfillTests.cs:796`)
    - **Cause:** `CaptureStoreStateBytes` (`:228`) keys by `Path.GetRelativePath(root, file)` (`state\audits.json` on Windows), while `:796-799` looks up `"state/audits.json"`.

### Group G6 — Cross-Checklist Fixture Violation (1 failure, P1, Pre-Existing)

36. `Stage6V2CatalogueImportAndActivationTests.Scenarios_14_To_17_ActivationGateBlocksExceptionalOrUnboundAudits_AndStaleFingerprint` (`Stage6V2CatalogueImportAndActivationTests.cs:338`)
    - **Cause:** Test inserts an `AuditChecklistAssessment` referencing `otherChkId` paired with `seeded.v1QId` (which belongs to `v1ChkId`), violating `JsonIntegrityValidator.ValidateInstitutionalChecklistStructure` (`JsonIntegrityValidator.cs:1929`).

### Group G7 — `Stage5` Sole V1 Dry-Run Count (1 failure, P1, Pre-Existing)

37. `Stage5LegacyAuditChecklistBackfillTests.Scenarios_15_To_18_SoleV1_MultiCatalogue_RecommendationBoundary_AndEmptyStore` (`Stage5LegacyAuditChecklistBackfillTests.cs:412`)
    - **Cause:** `Assert.Equal(1, report.ResolvableBySoleV1Rule)` fails with `Actual: 0` on `InMemoryIsoDbContext`.

---

## 4. Prioritized Remediation Plan (No Integrity Rules Weakened)

1. **P1 — Update Stage 2 Test Fixtures (28 tests):**
   - Update `Stage2JsonIntegrityGuardTests.SeedTwoVersionGraphAsync` (`:140-162`) and `Stage2ClosureRemediationTests` (`:134, 279, 356, 440`) to insert new `Audit` records with `CurrentStatus = "Draft"` or `"Ready"`, then transition/update via valid workflow steps (or seed pre-existing store snapshots directly when testing historical/corrupt states) without altering `JsonIntegrityValidator.cs:1333-1338`.
2. **P1 — Fix `HealthCenterRequirementsGuideTests` Fixture (1 test):**
   - Seed the synthetic `FAC_IT` `UnitSpecific` domain into a separate/draft test checklist or before the V1 checklist becomes protected, rather than mutating protected `d7000001-0000-0000-0000-000000000001` after initialization.
3. **P1 — Fix `Stage6` `Scenarios_14_To_17` Conflict Fixture (1 test):**
   - Create a domain and question under `otherChkId` for the conflicting `AuditChecklistAssessment` so the record is structurally valid under `otherChkId` while still conflicting with the audit's `v1ChkId` binding.
4. **P1 — Investigate `Stage5` `Scenarios_15_To_18` (`InMemoryIsoDbContext`) (1 test):**
   - Trace why `BuildInMemoryBackfillService(dbSole).RunDryRunAsync()` returned `ResolvableBySoleV1Rule == 0` at `Stage5LegacyAuditChecklistBackfillTests.cs:412`.
5. **P2 — Normalize Paths & Exclude/Stabilize `manifest.json` Timestamps (4 tests):**
   - Normalize `Path.GetRelativePath(root, file).Replace('\\', '/')` in `Stage5LegacyAuditChecklistBackfillTests.CaptureStoreStateBytes` (`:228`).
   - Either make `FileSystemJsonStore.EnsureInitializedAsync()` skip rewriting `manifest.json` when no collections were repaired/seeded and `IntegrityVerificationStatus` is already `"Verified"`, or compare `state/*` and `wal/*` bytes directly in Dry-Run zero-write tests.
6. **P2 — Provision `ai-service/.venv` in Test Environment (2 tests):**
   - Create `ai-service/.venv` and install `ai-service/requirements.txt` (or set `ZU_AI_PYTHON_EXE`) before running `Dev06AiMasIntegrationTests`.
