# TASK V2-02-IMP-04.3 — Final Authorization Snapshot Consistency Closure Report

## 1. Executive Summary
This remediation closes the two remaining verification gaps from Stage 4.2 on branch `v2/planning` (parent commit `7918c0d8f139c68ae4544677315b1518a0b71bb7`) without altering the canonical SHA-256 contract or weakening Stage 4.1 validation:

1. **Correction A (Complete Appendix-to-Gate Consistency):** In `AuditReportService.FinalizeOfficialReportAsync`, when `reportDto.ChecklistAppendix != null`, the finalization-time consistency guard against `verifiedGate` now also validates:
   - `ChecklistAppendix.HistoricalReferenceCode` ↔ `verifiedGate.HistoricalReferenceCode` (`Ordinal` equality)
   - `ChecklistAppendix.AuthorizationIssueDate` ↔ `verifiedGate.IssueDate` (`AreNullableUtcTimestampsEqual`, 1 µs / 10 ticks tolerance)
   Any mismatch fails closed with `FINALIZED_REPORT_METADATA_MISMATCH`. These two fields are not added to the persisted `OfficialAuditReport` comparison in Stage 4.1 because `OfficialAuditReport` has no corresponding persisted scalar columns for them.
2. **Correction B (Actual Live Authorization Gate Mutation Test):** Extended `Stage4FinalizedReportIntegrityTests.TestJ_NoChecklistAppendixFinalization_PopulatesSection1FromVerifiedGateAndReadsAcrossProviders` to deliberately mutate live `AuditAuthorizationGate` fields after finalization:
   - In the isolated `FileSystemJsonStore` provider, mutated `ProgrammeReferenceCode`, `IssuingAuthority`, `DocumentTitle`, and `SourceDocumentId` on disk, then verified via a fresh `ServiceProvider` that `BuildOfficialReportAsync`, `PreviewOfficialReportAsync(null)`, PDF export, and DOCX export all still return the original frozen Section 1 authorization values, preserve the original canonical SHA-256, and leave the mutated live gate, frozen report, and audit checklist binding untouched.
   - In an isolated `InMemoryIsoDbContext` loaded from the finalized state, mutated all 7 live `AuditAuthorizationGate` fields (`AuthorizationStatus`, `ProgrammeReferenceCode`, `CycleLabel`, `ProvenanceStatus`, `IssuingAuthority`, `DocumentTitle`, `SourceDocumentId`) and verified `BuildOfficialReportAsync`, `PreviewOfficialReportAsync(null)`, PDF export, and DOCX export all still return the original frozen Section 1 authorization values.

---

## 2. Files Changed
- `backend/ZU.IsoSystem.Api/Services/AuditReportService.cs`: Added `HistoricalReferenceCode` and `AuthorizationIssueDate` checks to the `ChecklistAppendix != null` finalization guard against `verifiedGate` in `FinalizeOfficialReportAsync`.
- `backend/ZU.IsoSystem.Api.Tests/Stage4FinalizedReportIntegrityTests.cs`: Added `MutateAuthorizationGateOnDiskAsync` helper and extended `TestJ_NoChecklistAppendixFinalization_PopulatesSection1FromVerifiedGateAndReadsAcrossProviders` with post-finalization live gate mutation and snapshot-only assertions across build, preview(null), PDF, and DOCX.
- `docs/v2/reviews/TASK_V2-02-IMP-04.3_FINAL_AUTHORIZATION_SNAPSHOT_CONSISTENCY_REPORT.md`: This report.

---

## 3. Verification Results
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

## 4. Git & Scope Confirmation
- **Target Branch:** `v2/planning`
- **Parent Commit SHA:** `7918c0d8f139c68ae4544677315b1518a0b71bb7`
- **Frozen `main` / `origin/main` SHA:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Scope:** Stages 5–7 were **not** started; no schema, migration, production data, configuration, frontend, AI-service, catalogue importer, or backfill changes were made.
