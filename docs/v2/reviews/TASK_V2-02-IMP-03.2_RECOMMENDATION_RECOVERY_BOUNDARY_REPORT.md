# TASK V2-02-IMP-03.2 — Align Recommendation Recovery With Approved Historical Binding Sources Report

**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `v2/planning`  
**Starting Baseline Commit:** `5184717f3bf113a81c53f43388e5480ef0ce1298` (`TASK V2-02-IMP-03.1`)  
**Frozen V1 Baseline (`main` / `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`  
**Scope:** Stage 3.2 Focused Remediation Only (Stages 4–7 NOT started)

---

## 1. Changed Files

1. `backend/ZU.IsoSystem.Api/Services/InstitutionalChecklistService.cs`
2. `backend/ZU.IsoSystem.Api.Tests/Stage3ServiceEnforcementAndControllerMappingTests.cs`
3. `docs/v2/reviews/TASK_V2-02-IMP-03.2_RECOMMENDATION_RECOVERY_BOUNDARY_REPORT.md`

*(Zero changes to `AuditService.CreateAuditAsync`, `AuditReportService.cs`, `JsonIntegrityValidator.cs`, database schemas, production configuration, or `main`.)*

---

## 2. Root Cause & Contract Reference

- **Contract Reference:** `docs/v2/reviews/TASK_V2-02B1_DESIGN_CORRECTIONS_AND_IMPLEMENTATION_CONTRACT.md` (Sections 6.1, 6.2, 8, and 9).
- **Authoritative Historical Recovery Sources (Section 6.1):** `Audit.InstitutionalChecklistId`, `AuditChecklistAssessment` (and question/domain), `AuditChecklistEvidenceSlotObservation`, `AuditChecklistEvidenceLink`, `AuditChecklistFindingLink` / `AuditFinding.ChecklistQuestionId`, and `Finalized` `OfficialAuditReport` metadata/snapshot appendix.
- **Root Cause:** In `EvaluateAuditChecklistResolutionAsync(Audit audit)`, `OfficialAuditReportRecommendation.ChecklistQuestionId` was previously added to `discoveredChecklistIds`, allowing a recommendation alone to resolve `RESOLVABLE_FROM_ARTIFACTS` for an unbound audit in a multi-catalogue store.

---

## 3. Before / After Resolver Behavior & Boundary Distinction

- **Before:** `recommendations` added `dom.ChecklistId` directly to `discoveredChecklistIds`.
- **After (`InstitutionalChecklistService.cs`):**
  - `recommendations` (active and inactive) are still loaded and validated for child integrity (`CHECKLIST_CHILD_MISSING` if a referenced question, domain, or checklist is missing) and their checklist IDs are collected into a separate `recommendationChecklistIds` set—**not** `discoveredChecklistIds`.
  - Authoritative historical binding is resolved strictly from `discoveredChecklistIds` (the approved Section 6.1 source set), the finalized-report-unbound guard (`FINALIZED_REPORT_CHECKLIST_UNBOUND`), or the sole-V1 fallback (`RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE`).
  - Once a checklist (`resolved` or `sole`) is resolved, `recommendationChecklistIds` is verified against `resolved.Id` (`CHECKLIST_BINDING_CONFLICT` if any linked recommendation references a different checklist).
  - An unbound audit in a multi-catalogue store with only a checklist-linked recommendation and no authoritative Section 6.1 recovery source returns `MANUAL_REVIEW_REQUIRED` (`LEGACY_AUDIT_UNBOUND_IN_MULTI_CATALOGUE_STORE`).
  - `GetReportRecommendationsAsync` continues checking whether **any** recommendation (active or inactive) has a non-null `ChecklistQuestionId`, triggering `ResolveRequiredAuditBoundChecklistAsync(audit)` while returning only active rows and leaving manual standalone recommendations (`ChecklistQuestionId == null`) unrestricted.
  - All read paths remain strictly read-only (`Audit.InstitutionalChecklistId` is never mutated).

---

## 4. Test Coverage (`Stage3ServiceEnforcementAndControllerMappingTests.cs`)

1. **Test 1 (`Stage3_2_RecommendationOnlyLegacyAudit_InMultiCatalogueStore_RequiresManualReview`):** Unbound audit in a 2-catalogue `JsonIsoDbContext` store with only a V1-linked recommendation -> returns `MANUAL_REVIEW_REQUIRED` / `LEGACY_AUDIT_UNBOUND_IN_MULTI_CATALOGUE_STORE`, `GetAuditChecklistWorkspaceAsync` fails closed with the same code, and `Audit.InstitutionalChecklistId` remains `null` across repeated reads.
2. **Test 2 (`Stage3_2_AuthoritativeAssessmentPlusMatchingRecommendation_ResolvesAndReadsCleanly`):** Unbound audit with an authoritative V1 assessment + V1-linked recommendation in a 2-catalogue store -> returns `RESOLVABLE_FROM_ARTIFACTS` (V1), `GetReportRecommendationsAsync` succeeds, and `Audit.InstitutionalChecklistId` remains `null`.
3. **Test 3 (`Stage3_2_AuthoritativeBindingPlusForeignRecommendation_FailsWithConflict`):** Audit with authoritative V1 assessment + V2-linked recommendation -> fails closed with `CHECKLIST_BINDING_CONFLICT` on resolution, workspace, and recommendation reads without mutating the recommendation.
4. **Test 4 (`Stage3_1_GetReportRecommendations_ValidatesInactiveLinkedRecommendations_AndExcludesInactiveFromDto`):** Preserved; proves inactive foreign recommendation fails closed with `CHECKLIST_BINDING_CONFLICT` and valid inactive recommendation remains excluded from active DTO output.
5. **Test 5 (Existing Recovery Regressions):** Preserved; sole-V1 recovery with no finalized report (`GroupA_SoleV1Rule_WorksForUnboundZeroArtifactAudit`), finalized unbound report rejection (`Stage3_1_FinalizedReportWithoutChecklistBinding_BlocksSoleV1Inference_InJsonStore`), and assessment/observation/evidence/finding-link recovery (`GroupA_BoundAndLegacyArtifactResolution_ReadOnlyAndRepeatable_InJsonStore`) all pass.

---

## 5. Verification Results

1. **Build:**
   - Command: `dotnet build backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-restore`
   - Result: **Succeeded** — `0 Error(s)`, `1 Warning(s)` (pre-existing `SqlPayloadLexicalScannerTests.cs(180,54): warning CS8625`; `0` new warnings; `17.87 s`).
2. **Stage 1 – Stage 3.2 Focused Suites:**
   - Command: `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Stage1AuditChecklistBindingTests|FullyQualifiedName~Stage2JsonIntegrityAndTransitionGuardsTests|FullyQualifiedName~Stage2_1RemediationTests|FullyQualifiedName~Stage2_2FinalizedSnapshotAndFreezeTests|FullyQualifiedName~Stage2_3RemainingReportFreezeAndSnapshotTests|FullyQualifiedName~Stage2_4SnapshotAndLifecycleHardeningTests|FullyQualifiedName~Stage2_5InitialLifecycleAndRecursiveSnapshotTests|FullyQualifiedName~Stage3ServiceEnforcementAndControllerMappingTests"`
   - Result: **Passed** — `64 / 64` passed, `0` failed, `0` skipped (`50 s`).
3. **10-Class Backend Regression Suite:**
   - Command: `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~JsonStorageEngineAndMigrationTests|FullyQualifiedName~JsonAiHistoryIntegrityTests|FullyQualifiedName~Dev04WorkflowPoliciesAndReportsTests|FullyQualifiedName~Dev07OfficialChecklistTests|FullyQualifiedName~Dev08OperationalReadinessGateTests|FullyQualifiedName~Dev09AuthorizationProvenanceTests|FullyQualifiedName~AuditSchedulingTests|FullyQualifiedName~AuditTransitionTests|FullyQualifiedName~P2AP0SecurityRemediationTests|FullyQualifiedName~QualityManagerUiCompletionTests"`
   - Result: **Passed** — `155 / 155` passed, `0` failed, `0` skipped (`30 s`).
4. **Scope Note:** Neither the full unfiltered backend test suite nor the frontend test suite was executed in this task.

---

## 6. Confirmation on Stages 4–7

- **Stages 4–7:** Not started.
