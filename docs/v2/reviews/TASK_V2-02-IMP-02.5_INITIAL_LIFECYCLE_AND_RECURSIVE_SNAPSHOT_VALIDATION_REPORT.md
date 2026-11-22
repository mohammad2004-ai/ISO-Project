# TASK V2-02-IMP-02.5 — Initial Audit Lifecycle Contract & Recursive Snapshot DTO Validation Report

**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `v2/planning`  
**Starting Baseline Commit:** `ea3f38f7276d90064b9baefe4c00cef564f3c1ea` (`TASK V2-02-IMP-02.4`)  
**Scope:** Stage 2.5 Remediation Only (Stage 3 NOT started)

---

## 1. Starting Baseline & Changed Files

- **Starting Baseline:** `ea3f38f7276d90064b9baefe4c00cef564f3c1ea` (`v2/planning`)
- **`main` / `origin/main`:** Unchanged at `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Changed Files:**
  1. `backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonIntegrityValidator.cs`
  2. `backend/ZU.IsoSystem.Api/Services/AuditReportService.cs`
  3. `backend/ZU.IsoSystem.Api.Tests/AuditTransitionTests.cs`
  4. `backend/ZU.IsoSystem.Api.Tests/TestWebApplicationFactory.cs`
  5. `backend/ZU.IsoSystem.Api.Tests/JsonAiHistoryIntegrityTests.cs`
  6. `backend/ZU.IsoSystem.Api.Tests/Stage2_2FinalizedSnapshotAndFreezeTests.cs`
  7. `backend/ZU.IsoSystem.Api.Tests/Stage2_3RemainingReportFreezeAndSnapshotTests.cs`
  8. `backend/ZU.IsoSystem.Api.Tests/Stage2_4SnapshotAndLifecycleHardeningTests.cs`
  9. `backend/ZU.IsoSystem.Api.Tests/Stage2_5InitialLifecycleAndRecursiveSnapshotTests.cs`
  10. `docs/v2/reviews/TASK_V2-02-IMP-02.5_INITIAL_LIFECYCLE_AND_RECURSIVE_SNAPSHOT_VALIDATION_REPORT.md`

---

## 2. Remediation A — Global Initial Audit Lifecycle Contract & Closure Compatibility

### Allowed Initial Audit States & Transition Invariants (`JsonIntegrityValidator.ValidateStateTransitionsAndImmutability`)
- Every newly inserted `Audit` (`!prevAuditMap.ContainsKey(curAudit.Id)`) is validated globally regardless of whether finalized or closed audits exist in the transaction:
  - Direct creation with `CurrentStatus == "Closed"` is rejected with `DEV08_CLOSURE_REQUIRES_AUTHORIZED_GATE` (SQLSTATE `23514`).
  - Any initial `CurrentStatus` other than `"Draft"` or `"Ready"` (e.g., `ReadyForClosure`, `Assessment`, `QualityReview`, `EvidenceCollection`) is rejected with `INVALID_INITIAL_AUDIT_STATUS` (SQLSTATE `23514`).
- For every newly inserted `Audit`, all `WorkflowTransition`s referencing that `AuditId` in the same transaction are inspected (regardless of `FromStatus`):
  - Reassigning an existing transition to a new audit is rejected (`INVALID_INITIAL_WORKFLOW_TRANSITION`, SQLSTATE `23514`).
  - More than one transition in the creation transaction is rejected (`INVALID_INITIAL_WORKFLOW_TRANSITION`, SQLSTATE `23514`).
  - Any transition with `FromStatus != "None"` or `ToStatus != newAudit.CurrentStatus` is rejected (`INVALID_INITIAL_WORKFLOW_TRANSITION`, SQLSTATE `23514`).
  - Audits inserted in unit/seed fixtures without any `WorkflowTransition` remain allowed when `CurrentStatus` is `Draft` or `Ready`.

### Closure Compatibility Proof
- Existing audits transitioning `ReadyForClosure -> Closed` with an `AuthorizedByReference` `AuditAuthorizationGate` and exactly one new `ReadyForClosure -> Closed` `WorkflowTransition` remain accepted.
- Unauthorized closures (`DEV08_CLOSURE_REQUIRES_AUTHORIZED_GATE`), multiple closure transitions, and post-`Closed` appends (`AUDIT_CLOSED_CHECKLIST_IMMUTABLE`) remain rejected.
- Updated `AuditTransitionTests.CreateTestAuditAsync`, `TestWebApplicationFactory.EnsureTestFixturesAndBaselineAudits`, `JsonAiHistoryIntegrityTests`, and `Stage2_2`/`Stage2_3`/`Stage2_4` seed helpers so every new test `Audit` starts in `Draft` or `Ready` before transitioning to target test states.

---

## 3. Remediation B — Complete Recursive Snapshot DTO Validation

Updated `AuditReportService.DeserializeAndValidateFinalizedSnapshot`:
- **`RequireGuid` & `RequireOptionalGuid`:** Reject `Guid.Empty` for all entity identifier fields (`id`, `findingId`, `runId`, `auditId`, `decisionId`, `decidedByUserId`, `checklistId`, and non-null `recommendationId`, `currentVersionId`, `isoRequirementId`, `qmReviewedByUserId`, `promotedFindingId`).
- **`reviewedAiDrafts` (`AiFindingDraftDto`):** Validates all 34 properties according to `AiAdvisoryDtos.cs` nullability and JSON types:
  - Required: `draftId`, `runId`, `auditId`, `sessionId`, `criterionId`, `itemCode`, `clauseReference`, `criteriaText`, `aiConclusionCategory`, `summaryAr`, `matchedLocators` (recursive `AiMatchedLocatorDto` element validation), `modelNames` (string-only array via `ValidateStringArray`), `degradedMode`, `advisoryOnly`, `generatedAtUtc` (non-default `DateTime`), `reviewState`, `qmDecisionStatus`, and `decisionHistory` (recursive `AiDraftReviewDecisionDto` element validation).
  - Optional nullable: `isoRequirementId`, `rationaleAr`, `candidateSimilarityScore`, `adequacyStatus`, `criticVerdict`, `criticNotes`, `absenceRationale`, `epistemicBreakdown` (when non-null, validates `verifiedFacts`, `unsupportedClaims`, `uncertainties`, `agentErrors` string arrays), `qmFinalCategory`, `qmEditedSummaryAr`, `qmOverrideReason`, `qmReviewedByUserId`, `qmReviewedByNameAr`, `qmReviewedAtUtc`, `promotedFindingId`, `promotedAtUtc`.
- **`applicablePolicies` (`PolicyDto`):** Validates all 29 properties according to `PolicyDtos.cs`, including `ownerNameAr`, `ownerNameEn`, `summaryAr`, `summaryEn`, `versionsCount`, `linkedRequirementsCount`, `linkedAuditsCount`, `createdAtUtc`, `updatedAtUtc`, and optional `isoClauseReference`, `currentVersionId`, `effectiveDate`, `reviewDueDate`, `documentReference`, `originalFileName`, `mimeType`, `fileSizeBytes`, `sha256Hash`, `archivedAtUtc`, `archiveReason`.
- **All 13 Collections Audited:** Verified against `AuditReportDtos.cs`, `AuditDtos.cs`, `PolicyDtos.cs`, and `AiAdvisoryDtos.cs` so no non-nullable DTO property relies on C# initializers to mask missing JSON data, and all malformed structures fail closed with `FINALIZED_REPORT_SNAPSHOT_CORRUPT`.

---

## 4. Test Matrix (`Stage2_5InitialLifecycleAndRecursiveSnapshotTests.cs`)

- **Remediation A (14 lifecycle cases):** Valid `Draft` (`None -> Draft`), valid `Ready` (`None -> Ready`), invalid initial statuses (`ReadyForClosure`, `Assessment`, `QualityReview`), mismatched `ToStatus`, `FromStatus != None`, valid initial + extra transition, duplicate initial transitions, direct `Closed` new audit, existing authorized `ReadyForClosure -> Closed`, unauthorized closure, multiple closure transitions, and post-closure append.
- **Remediation B & C (20 adversarial negative + positive cases):** Missing AI draft `criteriaText`, missing AI `generatedAtUtc`, missing/`null`/`[null]`/primitive `matchedLocators`, missing/non-string `modelNames`, missing/`null`/primitive/`{}` `decisionHistory`, invalid `epistemicBreakdown`, wrong bool type, `Guid.Empty` on `runId` and policy `id`, missing `PolicyDto` `ownerNameAr`/`versionsCount`/`createdAtUtc`, invalid optional `fileSizeBytes` type; plus valid complete and nullable-empty snapshots verified through both `BuildOfficialReportAsync` and `ExportOfficialReportAsync("pdf")`.

---

## 5. Verification Results

1. **Build:**
   - Command: `dotnet build backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-restore`
   - Result: **Succeeded** — `0 Error(s)`, `1 Warning(s)` (pre-existing `SqlPayloadLexicalScannerTests.cs(180,54): warning CS8625`; `0` new warnings).
2. **Stage 1 – Stage 2.5 Focused Integrity Suites:**
   - Command: `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Stage1AuditChecklistBindingTests|FullyQualifiedName~Stage2JsonIntegrityAndTransitionGuardsTests|FullyQualifiedName~Stage2_1RemediationTests|FullyQualifiedName~Stage2_2FinalizedSnapshotAndFreezeTests|FullyQualifiedName~Stage2_3RemainingReportFreezeAndSnapshotTests|FullyQualifiedName~Stage2_4SnapshotAndLifecycleHardeningTests|FullyQualifiedName~Stage2_5InitialLifecycleAndRecursiveSnapshotTests"`
   - Result: **Passed** — `49 / 49` passed, `0` failed, `0` skipped (`51 s`).
3. **10-Class Backend Regression Suite:**
   - Command: `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~JsonStorageEngineAndMigrationTests|FullyQualifiedName~JsonAiHistoryIntegrityTests|FullyQualifiedName~Dev04WorkflowPoliciesAndReportsTests|FullyQualifiedName~Dev07OfficialChecklistTests|FullyQualifiedName~Dev08OperationalReadinessGateTests|FullyQualifiedName~Dev09AuthorizationProvenanceTests|FullyQualifiedName~AuditSchedulingTests|FullyQualifiedName~AuditTransitionTests|FullyQualifiedName~P2AP0SecurityRemediationTests|FullyQualifiedName~QualityManagerUiCompletionTests"`
   - Result: **Passed** — `155 / 155` passed, `0` failed, `0` skipped (`41 s`).
4. **Scope Note:** Neither the full unfiltered backend test suite nor the frontend test suite was run in this task.

---

## 6. Unresolved Limitations & Stage 3 Confirmation

- No unresolved Stage 2 integrity limitations remain within the Stage 2.5 scope.
- **Confirmation:** Stage 3 was **not** started. No legacy backfill, V2 importer, or PostgreSQL/production database changes were performed.
