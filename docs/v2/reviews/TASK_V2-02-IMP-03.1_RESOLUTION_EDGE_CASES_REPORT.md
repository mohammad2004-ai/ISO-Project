# TASK V2-02-IMP-03.1 — Close Remaining Audit-Bound Resolution Edge Cases Report

**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `v2/planning`  
**Starting Baseline Commit:** `63ece1418f68a741fcd801f36f283ca16ab4d245` (`TASK V2-02-IMP-03`)  
**Frozen V1 Baseline (`main` / `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`  
**Scope:** Stage 3.1 Focused Remediation Only (Stages 4–7 NOT started)

---

## 1. Exact Changed File List

1. `backend/ZU.IsoSystem.Api/Services/InstitutionalChecklistService.cs`
2. `backend/ZU.IsoSystem.Api.Tests/Stage3ServiceEnforcementAndControllerMappingTests.cs`
3. `docs/v2/reviews/TASK_V2-02-IMP-03.1_RESOLUTION_EDGE_CASES_REPORT.md`

*(Zero modifications to `AuditService.CreateAuditAsync`, `AuditReportService.cs`, `JsonIntegrityValidator.cs`, database schemas, production configuration, or `main`.)*

---

## 2. Root Causes & Exact Fixes

### Correction A — Finalized Report Without Checklist Binding Blocks Sole-V1 Inference
- **Root Cause:** In `InstitutionalChecklistService.EvaluateAuditChecklistResolutionAsync(Audit audit)`, a `Finalized` `OfficialAuditReport` with `ChecklistId == null`, `ChecklistVersion == null`, and `ChecklistAppendix == null` added zero IDs to `discoveredChecklistIds`. When the audit also had `InstitutionalChecklistId == null` and zero checklist execution artifacts, execution fell through to `RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE` when `ZU_OFFICIAL_INTERNAL_AUDIT_BOOK` `1.0` was the sole catalogue.
- **Fix (`InstitutionalChecklistService.cs`):** Added an explicit check after `discoveredChecklistIds.Count == 1`: when `discoveredChecklistIds.Count == 0` and `finalizedReports.Count > 0`, the resolver returns `AuditChecklistResolutionOutcome.MANUAL_REVIEW_REQUIRED` with `ErrorCode = "FINALIZED_REPORT_CHECKLIST_UNBOUND"` and a safe explanatory reason prohibiting automatic historical inference.
- **Preserved Behavior:**
  - Unbound zero-artifact audits with **no** finalized report continue resolving via `RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE` (`GroupA_SoleV1Rule_WorksForUnboundZeroArtifactAudit`).
  - Unbound audits whose `Finalized` report carries an authoritative `ChecklistId` continue resolving via `RESOLVABLE_FROM_ARTIFACTS` (`GroupA_BoundAndLegacyArtifactResolution_ReadOnlyAndRepeatable_InJsonStore`).
- **Verification:** `Stage3_1_FinalizedReportWithoutChecklistBinding_BlocksSoleV1Inference_InJsonStore` (using `JsonIsoDbContext` + `FileSystemJsonStore` + `JsonIntegrityValidator`, plus fresh `ServiceProvider` disk verification confirming `Audit.InstitutionalChecklistId` remains `null`).

### Correction B — Validate Inactive Checklist-Linked Recommendations on Read
- **Root Cause:** `InstitutionalChecklistService.GetReportRecommendationsAsync(Guid auditId)` previously filtered `.Where(r => r.AuditId == auditId && r.IsActive)` first and only called `ResolveRequiredAuditBoundChecklistAsync` when an *active* row had `ChecklistQuestionId.HasValue`, allowing an *inactive* recommendation with a foreign-version `ChecklistQuestionId` to bypass integrity validation when no active linked recommendation existed.
- **Fix (`InstitutionalChecklistService.cs`):** Checks `await _db.OfficialAuditReportRecommendations.AsNoTracking().AnyAsync(r => r.AuditId == auditId && r.ChecklistQuestionId.HasValue)` across **all** recommendations (active or inactive) for `auditId`, invoking `ResolveRequiredAuditBoundChecklistAsync(audit)` whenever any linked recommendation exists, while keeping the returned DTO projection limited to `IsActive == true` rows and skipping checklist resolution when only manual standalone recommendations (`ChecklistQuestionId == null`) exist.
- **Verification:**
  - `Stage3_1_GetReportRecommendations_ValidatesInactiveLinkedRecommendations_AndExcludesInactiveFromDto`: proves an inactive recommendation pointing to a foreign V2 question on a V1-bound audit fails closed with `CHECKLIST_BINDING_CONFLICT` without mutating the record, while a valid inactive V1-linked recommendation passes and remains excluded from the active DTO list.
  - `Stage3_1_RecommendationOnlyLegacyUnboundAudit_ResolvesReadOnly_InMultiCatalogueStore`: proves an unbound legacy audit with only a valid checklist-linked recommendation resolves via `RESOLVABLE_FROM_ARTIFACTS` in a multi-catalogue `JsonIsoDbContext` store while keeping `Audit.InstitutionalChecklistId == null`.

---

## 3. Verification Results

1. **Build:**
   - Command: `dotnet build backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-restore`
   - Result: **Succeeded** — `0 Error(s)`, `1 Warning(s)` (pre-existing `SqlPayloadLexicalScannerTests.cs(180,54): warning CS8625`; `0` new warnings; `18.95 s`).
2. **Stage 1 – Stage 3.1 Focused Integrity & Service Suites:**
   - Command: `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Stage1AuditChecklistBindingTests|FullyQualifiedName~Stage2JsonIntegrityAndTransitionGuardsTests|FullyQualifiedName~Stage2_1RemediationTests|FullyQualifiedName~Stage2_2FinalizedSnapshotAndFreezeTests|FullyQualifiedName~Stage2_3RemainingReportFreezeAndSnapshotTests|FullyQualifiedName~Stage2_4SnapshotAndLifecycleHardeningTests|FullyQualifiedName~Stage2_5InitialLifecycleAndRecursiveSnapshotTests|FullyQualifiedName~Stage3ServiceEnforcementAndControllerMappingTests"`
   - Result: **Passed** — `62 / 62` passed, `0` failed, `0` skipped (`52 s`).
3. **10-Class Backend Regression Suite:**
   - Command: `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~JsonStorageEngineAndMigrationTests|FullyQualifiedName~JsonAiHistoryIntegrityTests|FullyQualifiedName~Dev04WorkflowPoliciesAndReportsTests|FullyQualifiedName~Dev07OfficialChecklistTests|FullyQualifiedName~Dev08OperationalReadinessGateTests|FullyQualifiedName~Dev09AuthorizationProvenanceTests|FullyQualifiedName~AuditSchedulingTests|FullyQualifiedName~AuditTransitionTests|FullyQualifiedName~P2AP0SecurityRemediationTests|FullyQualifiedName~QualityManagerUiCompletionTests"`
   - Result: **Passed** — `155 / 155` passed, `0` failed, `0` skipped (`31 s`).
4. **Scope Note:** Neither the full unfiltered backend test suite nor the frontend test suite was executed in this task.

---

## 4. Confirmation on Stages 4–7

- **Stages 4–7:** Not started.
