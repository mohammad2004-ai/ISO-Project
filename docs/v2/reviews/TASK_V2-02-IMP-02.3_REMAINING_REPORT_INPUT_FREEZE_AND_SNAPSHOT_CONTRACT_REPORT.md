# TASK V2-02-IMP-02.3 — Remaining Report Input Freeze & Snapshot Contract Completion Report

**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `v2/planning`  
**Baseline Commit:** `f1085ca2d27860f7b8683d33009f872f228e6ddf` (`TASK V2-02-IMP-02.2`)  
**Scope:** Stage 2.3 Remediation Only (No Stage 3 implementation)

---

## 1. Executive Summary

Stage 2.3 closes the remaining four Stage 2 integrity gaps identified after `TASK V2-02-IMP-02.2`:

1. **Strict Raw-JSON Finalized Snapshot Contract (`AuditReportService.DeserializeAndValidateFinalizedSnapshot`):** Validates actual JSON property presence and `JsonValueKind` across all top-level and nested report sections (`audit`, `section1GeneralInfo`, `section2AuditScope`, `section3Methodology`, `section4Strengths`–`section7Recommendations`, `section8OverallAssessment`, `section9Conclusion`, `section10Approvals`, `checklistAppendix`) as well as cross-field identity consistency (`OfficialAuditReport.ReportNumber == root.reportNumber == section1GeneralInfo.reportNumber`, `audit.id == auditId == persistedReport.AuditId`, and `section10Approvals.contentSha256 == persistedReport.ContentSha256`), with case-insensitive DTO deserialization and fail-closed `TransitionValidationException` errors.
2. **`WorkflowTransitions` Lifecycle Freeze (`JsonIntegrityValidator.ValidateFinalizedAndClosedAuditFreeze`):** Freezes all scalar fields (`Id`, `AuditId`, `FromStatus`, `ToStatus`, `TriggeredByUserId`, `TransitionedAtUtc`, `Reason`, `IdempotencyKey`, `Metadata`) of existing transitions belonging to finalized or closed audits, and rejects any new or reassigned transitions into finalized/closed audits except at most one legitimate `ReadyForClosure -> Closed` transition when `Audit.CurrentStatus` transitions `ReadyForClosure -> Closed`.
3. **`EvidenceDocuments` Protected-Reference Freeze (`JsonIntegrityValidator.ValidateFinalizedAndClosedAuditFreeze`):** Collects all `EvidenceDocument` IDs referenced by finalized or closed audits across `prev` and `next` (`EvidenceVersions` where `AuditId != null`, `AuditChecklistEvidenceLinks`, and `EvidenceRequirementMappings` resolved via `EvidenceVersionId`) and freezes all 7 scalar fields (`Id`, `OrganizationalUnitId`, `DocumentCode`, `Title`, `Category`, `IsActive`, `CreatedAtUtc`) and prevents deletion, while keeping unreferenced and open-audit-only `EvidenceDocument`s mutable.
4. **`AiDraftReviewDecisions` Post-Finalization/Closure Append Guard (`JsonIntegrityValidator.ValidateFinalizedAndClosedAuditFreeze`):** Rejects inserting or reassigning `AiDraftReviewDecision` records into finalized or closed audits while preserving existing `AssertAppendOnly` immutability and open-audit AI review workflows.

---

## 2. Repository & Baseline Verification

- **Checked-out branch:** `v2/planning`
- **Starting HEAD:** `f1085ca2d27860f7b8683d33009f872f228e6ddf`
- **`main` and `origin/main`:** Unchanged at `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Historical report preservation:** `docs/v2/reviews/TASK_V2-02-IMP-02.2_FINALIZED_SNAPSHOT_FAIL_CLOSED_AND_INPUT_FREEZE_REPORT.md` left untouched.

---

## 3. Remediation A — Raw-JSON Snapshot Contract & Identity Validation

**File:** `backend/ZU.IsoSystem.Api/Services/AuditReportService.cs` (`DeserializeAndValidateFinalizedSnapshot`, lines 1033–1246)

Implemented raw `JsonDocument` structural and identity validation before DTO deserialization:
- **Top-level keys:** Verifies `root.ValueKind == JsonValueKind.Object`, non-empty `reportNumber` and `reportStatus == "Finalized"` (`FINALIZED_REPORT_METADATA_MISMATCH` if not `Finalized`), non-empty `sectionsCatalog` array, and `JsonValueKind.Array` for `section4Strengths`, `section5NonConformities`, `section6OpportunitiesForImprovement`, `section7Recommendations`, `applicablePolicies`, `officialFindings`, and `reviewedAiDrafts`.
- **Nested `audit` object:** Validates `audit.id` is a non-empty `Guid` matching `auditId` and `persistedReport.AuditId` (`FINALIZED_REPORT_SNAPSHOT_CORRUPT`), plus non-empty `organizationalUnitCode` and `currentStatus`.
- **Nested `section1GeneralInfo` & cross-field `reportNumber`:** Validates `auditedEntityCode`, `reportNumber`, `referenceStandardAr`, `currentAuditStatus`, `authorizationGateStatus`, and enforces `persistedReport.ReportNumber == root.reportNumber == section1GeneralInfo.reportNumber` (`FINALIZED_REPORT_METADATA_MISMATCH`).
- **Nested `section2AuditScope`, `section3Methodology`, `section8OverallAssessment`, `section9Conclusion`:** Validates required object kinds, string/array/number fields (`scopeNarrativeAr`, `requirements`, `linkedPolicies`, `standardMethodologyAr`, `workflowHistory`, `evidenceDocumentsCount`, `complianceLevelAr`, `institutionalRatingAr`, `riskLevelAr`, `conclusionAr`).
- **Nested `section10Approvals`:** Validates `signatures` is a non-empty array (`signatures.GetArrayLength() >= 1`) and, when `contentSha256` is present and non-null, verifies it matches `persistedReport.ContentSha256` (`FINALIZED_REPORT_METADATA_MISMATCH`).
- **Nested `checklistAppendix`:** Validates non-null `checklistAppendix` is an object with valid `Guid` `checklistId` and non-empty `checklistVersion`, plus consistency with `persistedReport.ChecklistId` and `persistedReport.ChecklistVersion`.
- **Deserialization:** Uses `PropertyNameCaseInsensitive = true` so both camelCase (`JsonEntitySerializer.SerializerOptions`) and PascalCase snapshots deserialize reliably without falling back to live data.

---

## 4. Remediation B — `WorkflowTransitions` Lifecycle Freeze

**File:** `backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonIntegrityValidator.cs` (`ValidateFinalizedAndClosedAuditFreeze`, lines 2563–2624)

- Existing `WorkflowTransition` records belonging to `finalizedAuditIds` or `closedAuditIds` cannot be deleted or modified on any of their 9 scalar fields (`Id`, `AuditId`, `FromStatus`, `ToStatus`, `TriggeredByUserId`, `TransitionedAtUtc`, `Reason`, `IdempotencyKey`, `Metadata`).
- Inserting or reassigning a `WorkflowTransition` into a finalized or closed audit is rejected with `JsonStorageConstraintException` (SQLSTATE `23514`, error code `POST_FINALIZATION_CHECKLIST_IMMUTABLE` or `AUDIT_CLOSED_CHECKLIST_IMMUTABLE`), **except** for at most one brand-new transition (`!prevTransitionById.ContainsKey(curTransition.Id)`) where:
  - `prevAudit.CurrentStatus == "ReadyForClosure"`
  - `nextAudit.CurrentStatus == "Closed"`
  - `curTransition.FromStatus == "ReadyForClosure"`
  - `curTransition.ToStatus == "Closed"`
- Multiple transitions in the closing transaction, reassigned transitions, and any post-`Closed` appends are rejected. Open-audit transitions remain unrestricted.

---

## 5. Remediation C — `EvidenceDocuments` Protected-Reference Freeze

**File:** `backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonIntegrityValidator.cs` (`ValidateFinalizedAndClosedAuditFreeze`, lines 2626–2745)

- Collects `protectedDocIds` (and `closedDocIds`) across both `prev` and `next` snapshots from:
  1. `EvidenceVersions` where `AuditId.HasValue` and `AuditId.Value` is finalized or closed.
  2. `AuditChecklistEvidenceLinks` where `AuditId` is finalized or closed.
  3. `EvidenceRequirementMappings` where `AuditId` is finalized or closed (resolved to `EvidenceDocumentId` via `EvidenceVersionId`).
- Any `EvidenceDocument` in `protectedDocIds` cannot be deleted or modified on any of its 7 scalar fields (`Id`, `OrganizationalUnitId`, `DocumentCode`, `Title`, `Category`, `IsActive`, `CreatedAtUtc`) (SQLSTATE `23514`, `POST_FINALIZATION_CHECKLIST_IMMUTABLE` / `AUDIT_CLOSED_CHECKLIST_IMMUTABLE`).
- Shared documents referenced by both an open audit and a finalized/closed audit remain protected. Unreferenced and open-audit-only documents remain mutable.

---

## 6. Remediation D — `AiDraftReviewDecisions` Post-Finalization/Closure Append Guard

**File:** `backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonIntegrityValidator.cs` (`ValidateFinalizedAndClosedAuditFreeze`, lines 2747–2758)

- Preserves existing `AssertAppendOnly` protection on `AiDraftReviewDecisions`.
- Rejects any new or reassigned `AiDraftReviewDecision` in `next` whose `AuditId` belongs to `finalizedAuditIds` or `closedAuditIds` and was not already present in `prev` with the same `AuditId` (SQLSTATE `23514`).
- Open-audit AI draft review decisions remain appendable.

---

## 7. Remediation E — Final Source-to-Report Dependency Audit

Audited all remaining report inputs in `AuditReportService.cs` and `PolicyService.cs`:
- **`QualityPolicies` / `QualityPolicyVersions` / `QualityPolicyAuditLinks`:**
  - `AuditReportService.cs` (line 391) queries `_policyService.GetPoliciesAsync(unitCode: audit.OrganizationalUnitCode)` (`PolicyService.cs` lines 80–125), which reads `QualityPolicies` with `Versions`, `RequirementLinks`, and `AuditLinks`.
  - `QualityPolicyAuditLinks` is already frozen for finalized/closed audits in `JsonIntegrityValidator`.
  - `QualityPolicies` and `QualityPolicyVersions` are shared institutional/unit-level master catalog entities (not audit-scoped); finalized official reports are insulated from subsequent policy catalog edits because `BuildOfficialReportAsync` serves the persisted `SnapshotPayloadJson` fail-closed without rebuilding from live `PolicyService` state.
- **`CatalogRatifications` (`Entities.cs` lines 754–787):** Shared ISO standard ratification metadata; finalized reports do not rebuild from live `CatalogRatification` rows.
- **`IsoStandards` / `IsoRequirements` / `Users`:** Shared reference/identity tables; finalized reports serve their frozen `SnapshotPayloadJson` fail-closed.

No unguarded audit-scoped mutable report contributors remain.

---

## 8. Regression & Fixture Alignment

- `backend/ZU.IsoSystem.Api.Tests/Stage2_2FinalizedSnapshotAndFreezeTests.cs`: Updated `BuildCompleteReportSnapshotJson` (line 91) to include `ReportNumber = "ZU-HC-2026-001"` on `Section1GeneralInfo` so the valid Stage 2.2 snapshot fixture satisfies the strict cross-field `ReportNumber` contract.
- `backend/ZU.IsoSystem.Api.Tests/Stage2_3RemainingReportFreezeAndSnapshotTests.cs`: Added 8 focused tests covering Remediations A, B, C, and D, including fresh `ServiceProvider` disk-reload verification.

---

## 9. Verification Results

1. **Build:**
   - Command: `dotnet build backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-restore`
   - Result: **Succeeded** — `0 Error(s)`, `0 Warning(s)` on incremental rebuild after final edit (full build warning count: `1` pre-existing `CS8625` in `SqlPayloadLexicalScannerTests.cs(180,54)`, `0` new warnings).
2. **Stage 1 – Stage 2.3 Focused Suites:**
   - Command: `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Stage1AuditChecklistBindingTests|FullyQualifiedName~Stage2JsonIntegrityAndTransitionGuardsTests|FullyQualifiedName~Stage2_1RemediationTests|FullyQualifiedName~Stage2_2FinalizedSnapshotAndFreezeTests|FullyQualifiedName~Stage2_3RemainingReportFreezeAndSnapshotTests"`
   - Result: **Passed** — `40 / 40` passed, `0` failed, `0` skipped (`27 s`).
3. **10-Class Backend Regression Suite:**
   - Command: `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~JsonStorageEngineAndMigrationTests|FullyQualifiedName~JsonAiHistoryIntegrityTests|FullyQualifiedName~Dev04WorkflowPoliciesAndReportsTests|FullyQualifiedName~Dev07OfficialChecklistTests|FullyQualifiedName~Dev08OperationalReadinessGateTests|FullyQualifiedName~Dev09AuthorizationProvenanceTests|FullyQualifiedName~AuditSchedulingTests|FullyQualifiedName~AuditTransitionTests|FullyQualifiedName~P2AP0SecurityRemediationTests|QualityManagerUiCompletionTests"`
   - Result: **Passed** — `155 / 155` passed, `0` failed, `0` skipped (`40 s`).
