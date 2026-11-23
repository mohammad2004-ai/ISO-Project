# TASK V2-02-IMP-03 — Stage 3: Service Read/Write Enforcement & Controller Error Mapping Report

**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `v2/planning`  
**Starting Baseline Commit:** `bca05855500fbfb8f9eeff148ead35474cc0806d` (`TASK V2-02-IMP-02.5.1`)  
**Frozen V1 Baseline (`main` / `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`  
**Scope:** Stage 3 Only (`TASK V2-02B.1` Section 14)

---

## 1. Starting Preconditions & Working-Tree Evidence

Before edits began:
- Checked-out branch: `v2/planning...origin/v2/planning`
- Starting `HEAD`: `bca05855500fbfb8f9eeff148ead35474cc0806d`
- Working tree: clean (no uncommitted or untracked changes)
- `main` and `origin/main`: verified at `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`

---

## 2. Exact Changed File List

1. `backend/ZU.IsoSystem.Api/Services/InstitutionalChecklistService.cs`
2. `backend/ZU.IsoSystem.Api/Controllers/InstitutionalChecklistController.cs`
3. `backend/ZU.IsoSystem.Api.Tests/Dev09AuthorizationProvenanceTests.cs`
4. `backend/ZU.IsoSystem.Api.Tests/Stage3ServiceEnforcementAndControllerMappingTests.cs`
5. `docs/v2/reviews/TASK_V2-02-IMP-03_SERVICE_READ_WRITE_ENFORCEMENT_REPORT.md`

*(No changes to `AuditService.CreateAuditAsync`, `AuditReportService.cs`, `main`, database schemas, or production configs.)*

---

## 3. Before / After Behavior for Audit-Bound Resolution

- **Before (`GetAuditChecklistWorkspaceAsync` & `BuildReportAppendixAsync`):**
  - `GetAuditChecklistWorkspaceAsync` called `LoadActiveChecklistHeaderAsync()`, selecting the globally active catalogue regardless of `Audit.InstitutionalChecklistId` or existing checklist execution artifacts, causing historical bound audits to drift to a newly activated catalogue.
  - `BuildReportAppendixAsync` gated on `_db.InstitutionalChecklists.AnyAsync(c => c.IsActive)`, returning `null` if no catalogue was globally active even when an audit had a valid historical checklist reference.
- **After:**
  - `GetAuditChecklistWorkspaceAsync` calls `ResolveRequiredAuditBoundChecklistAsync(audit)` (backed by read-only `EvaluateAuditChecklistResolutionAsync`), resolving exclusively the historical/bound checklist for that `AuditId`.
  - `BuildReportAppendixAsync` inspects `EvaluateAuditChecklistResolutionAsync(audit)` and returns `null` only when the outcome is `NO_CATALOGUE_APPLICABLE`. Bound inactive catalogues (`IsActive == false`) build their historical appendix accurately.

---

## 4. Recovery-Source Inventory & Deterministic Outcomes

`InstitutionalChecklistService.EvaluateAuditChecklistResolutionAsync(Audit audit)` collects and validates all references `.AsNoTracking()` across:
1. `Audit.InstitutionalChecklistId`
2. `AuditChecklistAssessment.ChecklistId` & `ChecklistVersion` (checked against `InstitutionalChecklist.Version`)
3. `AuditChecklistAssessment.Question.Domain.ChecklistId`
4. `AuditChecklistEvidenceSlotObservation.RequiredEvidenceItem.Domain.ChecklistId`
5. `AuditChecklistEvidenceLink.RequiredEvidenceItem.Domain.ChecklistId`
6. `AuditChecklistFindingLink.Question.Domain.ChecklistId`
7. `AuditFinding.ChecklistQuestionId` -> `Question.Domain.ChecklistId`
8. `OfficialAuditReportRecommendation.ChecklistQuestionId` -> `Question.Domain.ChecklistId`
9. `OfficialAuditReport` (`ReportStatus == "Finalized"` ONLY; `DraftPreview` ignored): `ChecklistId`, `ChecklistVersion`, and `SnapshotPayloadJson.ChecklistAppendix.ChecklistId` / `ChecklistVersion`

**Deterministic Outcomes (`AuditChecklistResolutionOutcome`):**
- `ALREADY_BOUND`: `Audit.InstitutionalChecklistId` set, exists, all artifacts agree -> returns bound checklist.
- `RESOLVABLE_FROM_ARTIFACTS`: `Audit.InstitutionalChecklistId == null`, all existing artifacts/finalized reports agree on one existing checklist -> returns recovered checklist.
- `RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE`: Unbound, zero artifacts, sole catalogue in store is `ZU_OFFICIAL_INTERNAL_AUDIT_BOOK` (`1.0`) -> returns V1 checklist.
- `CONFLICTING_REFERENCES`: `>= 2` distinct `ChecklistId`s (`CHECKLIST_BINDING_CONFLICT`) or version mismatch (`CHECKLIST_VERSION_MISMATCH`).
- `MISSING_CHILD`: Missing referenced checklist, domain, question, or required evidence item (`CHECKLIST_CHILD_MISSING`).
- `MANUAL_REVIEW_REQUIRED`: Unbound zero-artifact audit in a multi-catalogue (or non-V1) store (`LEGACY_AUDIT_UNBOUND_IN_MULTI_CATALOGUE_STORE`).
- `NO_CATALOGUE_APPLICABLE`: `InstitutionalChecklists.Count == 0`.

---

## 5. Proof That Legacy Resolution Is Strictly Read-Only

- `EvaluateAuditChecklistResolutionAsync`, `ResolveRequiredAuditBoundChecklistAsync`, `GetAuditChecklistWorkspaceAsync`, `BuildReportAppendixAsync`, and `GetReportRecommendationsAsync` issue `.AsNoTracking()` queries exclusively and never modify `Audit.InstitutionalChecklistId` or invoke `SaveChangesAsync`.
- Verified in `GroupA_BoundAndLegacyArtifactResolution_ReadOnlyAndRepeatable_InJsonStore` and `GroupA_SoleV1Rule_WorksForUnboundZeroArtifactAudit`: repeated resolution calls and workspace reads leave `Audit.InstitutionalChecklistId == null` on disk (verified via fresh `ServiceProvider`).

---

## 6. Method-by-Method Matrix (`IInstitutionalChecklistService` — All 14 Public Methods)

| # | Method | Kind | Audit-Bound Checklist Enforcement | Cross-Version Write Guard | Finalized Freeze (`POST_FINALIZATION_CHECKLIST_IMMUTABLE`) | Closed Freeze (`AUDIT_CLOSED_CHECKLIST_IMMUTABLE`) |
|---|---|---|---|---|---|---|
| 1 | `GetActiveCatalogAsync` | Global Read | Global active catalogue lookup (`LoadActiveChecklistHeaderAsync`) | N/A | N/A | N/A |
| 2 | `GetAuditChecklistWorkspaceAsync` | Audit Read | Calls `ResolveRequiredAuditBoundChecklistAsync`; fails closed on conflict/missing/multi-cat unbound | N/A | Readable | Readable |
| 3 | `UpdateQuestionAssessmentAsync` | Audit Write | Resolves bound checklist before write; stores `boundChecklist.Id`/`Version` | `CHECKLIST_CROSS_VERSION_ARTIFACT` if `question.Domain.ChecklistId != boundChecklist.Id` | Enforced via `EnsureEditablePilotAuditAsync` | Enforced via `EnsureEditablePilotAuditAsync` |
| 4 | `UpdateEvidenceSlotObservationAsync` | Audit Write | Resolves bound checklist before write | `CHECKLIST_CROSS_VERSION_ARTIFACT` if `item.Domain.ChecklistId != boundChecklist.Id` | Enforced via `EnsureEditablePilotAuditAsync` | Enforced via `EnsureEditablePilotAuditAsync` |
| 5 | `LinkEvidenceToSlotAsync` | Audit Write | Resolves bound checklist before write | `CHECKLIST_CROSS_VERSION_ARTIFACT` if `item.Domain.ChecklistId != boundChecklist.Id` | Enforced via `EnsureEditablePilotAuditAsync` | Enforced via `EnsureEditablePilotAuditAsync` |
| 6 | `DeactivateEvidenceLinkAsync` | Audit Write | Verifies link's item & domain belong to bound checklist | `CHECKLIST_CROSS_VERSION_ARTIFACT` if `item.Domain.ChecklistId != boundChecklist.Id` | Enforced via `EnsureEditablePilotAuditAsync` | Enforced via `EnsureEditablePilotAuditAsync` |
| 7 | `CreateFindingForQuestionAsync` | Audit Write | Resolves bound checklist before write | `CHECKLIST_CROSS_VERSION_ARTIFACT` if `question.Domain.ChecklistId != boundChecklist.Id` | Enforced via `EnsureEditablePilotAuditAsync` | Enforced via `EnsureEditablePilotAuditAsync` |
| 8 | `LinkExistingFindingToQuestionAsync` | Audit Write | Resolves bound checklist before write | `CHECKLIST_CROSS_VERSION_ARTIFACT` if `question.Domain.ChecklistId != boundChecklist.Id` | Enforced via `EnsureEditablePilotAuditAsync` | Enforced via `EnsureEditablePilotAuditAsync` |
| 9 | `UpdateAuthorizationGateAsync` | Audit Write | Audit-scoped gate & provenance update | N/A (not question/item scoped) | Enforced via `EnsureEditablePilotAuditAsync` | Enforced via `EnsureEditablePilotAuditAsync` |
| 10 | `GetAuthorizationGateHistoryAsync` | Audit Read | Audit existence + historical event read | N/A | Readable | Readable |
| 11 | `GetReportRecommendationsAsync` | Audit Read | Verifies any `ChecklistQuestionId`-linked recommendations against resolved bound checklist | N/A | Readable | Readable |
| 12 | `AddReportRecommendationAsync` | Audit Write | Resolves bound checklist when `ChecklistQuestionId` is supplied | `CHECKLIST_CROSS_VERSION_ARTIFACT` if `linkedQ.Domain.ChecklistId != boundChecklist.Id` | Enforced via `EnsureEditablePilotAuditAsync` | Enforced via `EnsureEditablePilotAuditAsync` |
| 13 | `DeactivateReportRecommendationAsync` | Audit Write | Audit-scoped recommendation deactivation | N/A | Enforced via `EnsureEditablePilotAuditAsync` | Enforced via `EnsureEditablePilotAuditAsync` |
| 14 | `BuildReportAppendixAsync` | Audit Read | Calls `EvaluateAuditChecklistResolutionAsync`; returns `null` only on `NO_CATALOGUE_APPLICABLE`, else delegates to audit-bound workspace | N/A | Readable | Readable |

*(Note: `EvaluateAuditChecklistResolutionAsync(Guid auditId)` is also exposed on `InstitutionalChecklistService` for deterministic inspection without changing the 14-method `IInstitutionalChecklistService` interface contract.)*

---

## 7. Cross-Version Write Guard Verification

Verified in `Stage3ServiceEnforcementAndControllerMappingTests.GroupB_AllWritePaths_RejectForeignVersionArtifacts_WithZeroPartialMutations` across all 6 checklist mutation methods + `AddReportRecommendationAsync` (`ChecklistQuestionId`):
- Passing valid V2 IDs into a V1-bound audit consistently rejects with `TransitionValidationException` (`ErrorCode == "CHECKLIST_CROSS_VERSION_ARTIFACT"`).
- Fresh `ServiceProvider` disk inspection confirms zero partial assessments, observations, links, findings, or recommendations were persisted.

---

## 8. Finalized & Closed Lifecycle Freeze Results

Verified in `Stage3ServiceEnforcementAndControllerMappingTests.GroupC_FinalizedAndClosedFreeze_BlocksAll9WriteMethods_PreservesReadsAndClosure`:
- All 9 write methods reject after `OfficialAuditReport.ReportStatus == "Finalized"` with `POST_FINALIZATION_CHECKLIST_IMMUTABLE`.
- Legitimate `ReadyForClosure -> Closed` transition via `AuditService.TransitionAuditAsync` succeeds even after report finalization.
- All 9 write methods reject after `Audit.CurrentStatus == "Closed"` with `AUDIT_CLOSED_CHECKLIST_IMMUTABLE`.
- All read methods (`GetAuditChecklistWorkspaceAsync`, `GetAuthorizationGateHistoryAsync`, `GetReportRecommendationsAsync`, `BuildReportAppendixAsync`) remain operational in both finalized and closed states.

---

## 9. Controller Error-Code Mapping Matrix (`InstitutionalChecklistController`)

| Exception Type / Condition | HTTP Status | ErrorCode | Notes / Non-Leakage |
|---|---|---|---|
| `AuditNotFoundException` | `404 Not Found` | `AUDIT_NOT_FOUND` | Read and write endpoints |
| `KeyNotFoundException` | `404 Not Found` | `CHECKLIST_ITEM_NOT_FOUND` | Missing question/evidence/link/finding/recommendation |
| `QualityManagerAuthorizationException` / `AuditScopeException` | `403 Forbidden` | Exception `ErrorCode` | Role/unit enforcement preserved |
| `ArgumentException` | `400 Bad Request` | `CHECKLIST_VALIDATION_ERROR` | Invalid inputs |
| `TransitionValidationException` | `409 Conflict` | Exception `ErrorCode` | Preserves all stable Stage 3 failure codes |
| `JsonStorageConstraintException` (`SqlState` `23503`, `23505`, `23514`) | `409 Conflict` | Exception `ErrorCode` (or `STORAGE_INTEGRITY_CONFLICT`) | Generic safe message; strips paths/JSON |
| `JsonStorageConstraintException` (other `SqlState`) | `500 Internal Server Error` | `STORAGE_CONSTRAINT_ERROR` | Safe non-sensitive message; no path/JSON leak |
| Known checklist `InvalidOperationException` | `409 Conflict` | `NO_CATALOGUE_APPLICABLE` | Safe conflict message |
| Unrelated `InvalidOperationException` / unexpected bugs | Unhandled (rethrown) | — | Never disguised as client conflict |

Verified via both direct controller action tests (`GroupE_ControllerActions_MapAllIntegrityAndDomainExceptionsSafely`) and end-to-end HTTP client requests (`GroupE_HttpEndpoints_ReturnExpectedConflictAndSuccessResponsesEndToEnd`).

---

## 10. Test Commands & Exact Results

1. **Build:**
   - Command: `dotnet build backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-restore`
   - Result: **Succeeded** — `0 Error(s)`, `1 Warning(s)` (pre-existing `SqlPayloadLexicalScannerTests.cs(180,54): warning CS8625`; `0` new warnings; `9.73 s`).
2. **Stage 1 – Stage 3 Focused Integrity & Service Suites:**
   - Command: `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Stage1AuditChecklistBindingTests|FullyQualifiedName~Stage2JsonIntegrityAndTransitionGuardsTests|FullyQualifiedName~Stage2_1RemediationTests|FullyQualifiedName~Stage2_2FinalizedSnapshotAndFreezeTests|FullyQualifiedName~Stage2_3RemainingReportFreezeAndSnapshotTests|FullyQualifiedName~Stage2_4SnapshotAndLifecycleHardeningTests|FullyQualifiedName~Stage2_5InitialLifecycleAndRecursiveSnapshotTests|FullyQualifiedName~Stage3ServiceEnforcementAndControllerMappingTests"`
   - Result: **Passed** — `59 / 59` passed, `0` failed, `0` skipped (`48 s`).
3. **10-Class Backend Regression Suite:**
   - Command: `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~JsonStorageEngineAndMigrationTests|FullyQualifiedName~JsonAiHistoryIntegrityTests|FullyQualifiedName~Dev04WorkflowPoliciesAndReportsTests|FullyQualifiedName~Dev07OfficialChecklistTests|FullyQualifiedName~Dev08OperationalReadinessGateTests|FullyQualifiedName~Dev09AuthorizationProvenanceTests|FullyQualifiedName~AuditSchedulingTests|FullyQualifiedName~AuditTransitionTests|FullyQualifiedName~P2AP0SecurityRemediationTests|FullyQualifiedName~QualityManagerUiCompletionTests"`
   - Result: **Passed** — `155 / 155` passed, `0` failed, `0` skipped (`30 s`).
4. **Scope Clarification:** Neither the full unfiltered backend suite nor the frontend test suite was executed in this task.

---

## 11. Remaining Limitations & Explicitly Deferred Work

- Stage 4 (`AuditReportService` Stage 4 work if any), Stage 5 (one-time reviewed legacy backfill execution/dry-run utility), Stage 6 (V2 `39/72/83` importer & atomic activation gate), and Stage 7 (full compatibility/WAL crash-recovery acceptance suite) remain deferred per `TASK V2-02B.1` Section 14.

---

## 12. Confirmation on Later Stages & Repository Safety

- **Stages 4–7:** Not started.
- **Repository & Environment:** Zero changes to `main` (`61b0b1df647dea195ccdc3a51e3d673f5f39eedc`), zero production database changes, zero production configuration changes, and zero changes to `AuditService.CreateAuditAsync`.
