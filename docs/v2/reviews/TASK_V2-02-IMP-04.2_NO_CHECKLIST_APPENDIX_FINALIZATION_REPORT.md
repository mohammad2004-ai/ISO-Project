# TASK V2-02-IMP-04.2 — No-Checklist-Appendix Finalization Consistency Report

## 1. Executive Summary
This remediation fixes and verifies the report-finalization integration path when `InstitutionalChecklistService.BuildReportAppendixAsync` legitimately returns `null` (`NO_CATALOGUE_APPLICABLE`, i.e., zero `InstitutionalChecklist` records), while keeping the accepted Stage 4 canonical SHA-256 algorithm (`ComputeCanonicalContentSha256`) and Stage 4.1 metadata validator (`DeserializeAndValidateFinalizedSnapshot` / `ValidateAuthorizationAndRepresentativeMetadata`) completely unchanged.

---

## 2. Root Cause & Fix
- **Root Cause:** When `BuildReportAppendixAsync` returns `null`, `AssembleReportAsync` fell back to `persistedReport?.Authorization*Snapshot ?? "PendingCurrentAuthorization"` for Section 1 authorization fields, whereas `FinalizeOfficialReportAsync` persisted the freshly verified `verifiedGate` values onto `OfficialAuditReport`. On the next read, Stage 4.1 correctly rejected the resulting mismatch between `Section1GeneralInfo` and `OfficialAuditReport`.
- **Fix in `backend/ZU.IsoSystem.Api/Services/AuditReportService.cs` (`FinalizeOfficialReportAsync`):**
  - Before calling `ComputeCanonicalContentSha256(reportDto, callerUserId)`:
    - When `reportDto.ChecklistAppendix == null`, populated all 7 `reportDto.Section1GeneralInfo` authorization fields (`AuthorizationGateStatus`, `AuthorizationProgrammeRef`, `AuthorizationCycleLabel`, `AuthorizationProvenanceStatus`, `AuthorizationIssuingAuthority`, `AuthorizationDocumentTitle`, `AuthorizationSourceDocumentId`) directly from `verifiedGate`, preserving null semantics.
    - When `reportDto.ChecklistAppendix != null`, verified that `Section1GeneralInfo`, `ChecklistAppendix`, and `verifiedGate` agree across all shared authorization fields (failing closed with `FINALIZED_REPORT_METADATA_MISMATCH` on any real conflict, without overwriting a conflicting appendix).
  - Kept `ComputeCanonicalContentSha256`, `DeserializeAndValidateFinalizedSnapshot`, and `ValidateAuthorizationAndRepresentativeMetadata` unchanged.

---

## 3. Files Changed
- `backend/ZU.IsoSystem.Api/Services/AuditReportService.cs`: Synchronized `Section1GeneralInfo` authorization fields from `verifiedGate` when `ChecklistAppendix == null`, and verified `Section1GeneralInfo == ChecklistAppendix == verifiedGate` when `ChecklistAppendix != null`, prior to canonical SHA-256 computation.
- `backend/ZU.IsoSystem.Api.Tests/Stage4FinalizedReportIntegrityTests.cs`: Added `TestJ_NoChecklistAppendixFinalization_PopulatesSection1FromVerifiedGateAndReadsAcrossProviders`.
- `docs/v2/reviews/TASK_V2-02-IMP-04.2_NO_CHECKLIST_APPENDIX_FINALIZATION_REPORT.md`: This report.

---

## 4. Verification Results
- **Build:**
  - `dotnet build backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-restore`
  - Result: **Succeeded** (`0 Error(s)`, `1 Warning(s)` — pre-existing `SqlPayloadLexicalScannerTests.cs(180,54): warning CS8625`).
- **Focused Suite:**
  - `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Stage4FinalizedReportIntegrityTests|FullyQualifiedName~Stage2_2FinalizedSnapshotAndFreezeTests|FullyQualifiedName~Stage2_3RemainingReportFreezeAndSnapshotTests|FullyQualifiedName~Stage2_4SnapshotAndLifecycleHardeningTests|FullyQualifiedName~Stage2_5InitialLifecycleAndRecursiveSnapshotTests"`
  - Result: **Passed! — Failed: 0, Passed: 54, Skipped: 0, Total: 54**.
- **10-Class Backend Regression Suite:**
  - `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Dev04|FullyQualifiedName~Dev07|FullyQualifiedName~Dev08|FullyQualifiedName~Dev09|FullyQualifiedName~Stage2_2|FullyQualifiedName~Stage2_3|FullyQualifiedName~Stage2_4|FullyQualifiedName~Stage2_5|FullyQualifiedName~Stage3|FullyQualifiedName~Stage4"`
  - Result: **Passed! — Failed: 0, Passed: 96, Skipped: 0, Total: 96**.

---

## 5. Git & Scope Confirmation
- **Target Branch:** `v2/planning`
- **Parent Commit SHA:** `89f4e341c4a76f746bfccb7b6b1dc38547af8450`
- **Frozen `main` / `origin/main` SHA:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Scope:** Stages 5–7 were **not** started; no schema, migration, production data, configuration, frontend, AI-service, catalogue importer, or backfill changes were made.
