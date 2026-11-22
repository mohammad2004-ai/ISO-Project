# TASK V2-02-IMP-02.4 — Finalized Snapshot Integrity & Lifecycle Exception Hardening Report

**Repository:** `mohammad2004-ai/ISO-Project`  
**Branch:** `v2/planning`  
**Starting Baseline Commit:** `ac091e20f01fe8db5bfaa4d648b95abd17505630` (`TASK V2-02-IMP-02.3`)  
**Scope:** Stage 2.4 Remediation Only (Stage 3 NOT started)

---

## 1. Starting Baseline & Changed Files

- **Starting Baseline:** `ac091e20f01fe8db5bfaa4d648b95abd17505630` (`v2/planning`)
- **`main` / `origin/main`:** Unchanged at `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Changed Files:**
  1. `backend/ZU.IsoSystem.Api/Services/AuditReportService.cs`
  2. `backend/ZU.IsoSystem.Api/Infrastructure/JsonStorage/JsonIntegrityValidator.cs`
  3. `backend/ZU.IsoSystem.Api.Tests/AuditTransitionTests.cs`
  4. `backend/ZU.IsoSystem.Api.Tests/Stage2_4SnapshotAndLifecycleHardeningTests.cs`
  5. `docs/v2/reviews/TASK_V2-02-IMP-02.4_FINALIZED_SNAPSHOT_AND_LIFECYCLE_HARDENING_REPORT.md`

---

## 2. Remediation Details

### Remediation A — Mandatory `ContentSha256` Integrity
- Updated `AuditReportService.DeserializeAndValidateFinalizedSnapshot` to validate `persistedReport.ContentSha256` is non-empty and 64 hexadecimal characters (`FINALIZED_REPORT_METADATA_MISMATCH` if missing/invalid).
- Required `section10Approvals.contentSha256` in raw JSON to be present, `JsonValueKind.String`, non-empty, and 64 hexadecimal characters (`FINALIZED_REPORT_SNAPSHOT_CORRUPT` if missing, `null`, empty, wrong JSON type, or malformed).
- Enforced case-insensitive equality between `section10Approvals.contentSha256` and `persistedReport.ContentSha256` (`FINALIZED_REPORT_METADATA_MISMATCH` on mismatch).
- Removed the response-time assignment `frozen.Section10Approvals.ContentSha256 = persistedReport.ContentSha256`.

### Remediation B — Preserve Finalized `GeneratedAtUtc`
- Required `generatedAtUtc` in raw JSON to be present, `JsonValueKind.String`, parseable as a `DateTime`, and non-default (`dt != default`) (`FINALIZED_REPORT_SNAPSHOT_CORRUPT` otherwise).
- Removed response-time overrides `frozen.GeneratedAtUtc = DateTime.UtcNow` and `frozen.ReportStatus = "Finalized"`, preserving the persisted snapshot timestamp and status unchanged across repeated reads and separate `ServiceProvider` instances.

### Remediation C — Strict JSON Array-Element Validation
- Added `ValidateObjectArray` and typed property validators (`RequireString`, `RequireOptionalString`, `RequireGuid`, `RequireOptionalGuid`, `RequireDateTime`, `RequireOptionalDateTime`, `RequireBool`, `RequireKind`) in `DeserializeAndValidateFinalizedSnapshot`.
- Validated element objects and required/nullable member types according to `AuditReportDtos.cs`, `AuditDtos.cs`, `PolicyDtos.cs`, and `AiAdvisoryDtos.cs` across all 13 collections:
  - `sectionsCatalog`
  - `section2AuditScope.requirements`
  - `section2AuditScope.linkedPolicies`
  - `section3Methodology.workflowHistory`
  - `section4Strengths`
  - `section5NonConformities`
  - `section6OpportunitiesForImprovement`
  - `section7Recommendations`
  - `applicablePolicies`
  - `officialFindings`
  - `reviewedAiDrafts`
  - `section10Approvals.signatures`
  - `checklistAppendix.items` (when `checklistAppendix` is non-null)
- Valid empty arrays and valid nullable/optional properties remain accepted; `[null]`, primitive elements, `{}` missing required fields, and wrong property types fail closed with `FINALIZED_REPORT_SNAPSHOT_CORRUPT` before PDF/DOCX export.

### Remediation D — Narrow `WorkflowTransition` Initial-Record Exception
- Updated `JsonIntegrityValidator.ValidateStateTransitionsAndImmutability` to reject inserting a brand-new `Audit` directly with `CurrentStatus == "Closed"` (`DEV08_CLOSURE_REQUIRES_AUTHORIZED_GATE`, SQLSTATE `23514`).
- Updated `JsonIntegrityValidator.ValidateFinalizedAndClosedAuditFreeze` to:
  - Enforce for newly created audits (`!prevAuditMap.ContainsKey(curTransition.AuditId)`) with `FromStatus == "None"` that `ToStatus == newAudit.CurrentStatus` and at most one initial transition exists (`POST_FINALIZATION_CHECKLIST_IMMUTABLE`, SQLSTATE `23514`).
  - Narrow the freeze exception for newly created audits in `finalizedAuditIds`/`closedAuditIds` strictly to `Draft` or `Ready` initial status with `FromStatus == "None"` and `ToStatus == newAudit.CurrentStatus`.
  - Preserve the single legitimate `ReadyForClosure -> Closed` closure transition for existing authorized audits and reject multiple closure transitions or post-`Closed` appends (`AUDIT_CLOSED_CHECKLIST_IMMUTABLE`, SQLSTATE `23514`).
- Updated `AuditTransitionTests.CreateTestAuditAsync` when `status == "Closed"` to create the audit as `ReadyForClosure` with an `AuthorizedByReference` `AuditAuthorizationGate` and transition it to `Closed` via `ReadyForClosure -> Closed`.

### Remediation E — `EvidenceDocument` Reference-Path Coverage
- Added `RemediationE_EvidenceDocuments_ChecklistLinkAndRequirementMappingPaths_ProtectedOnDisk` in `Stage2_4SnapshotAndLifecycleHardeningTests.cs`, verifying with `AuditId = null` on `EvidenceVersion` (full scanner provenance) that:
  - `AuditChecklistEvidenceLinks`-only references protect `EvidenceDocument` metadata and prevent deletion (`POST_FINALIZATION_CHECKLIST_IMMUTABLE`, SQLSTATE `23514`).
  - `EvidenceRequirementMappings`-only references protect `EvidenceDocument` metadata and prevent deletion (`POST_FINALIZATION_CHECKLIST_IMMUTABLE`, SQLSTATE `23514`).
  - Shared documents (referenced by both open and finalized audits) remain protected.
  - Open-only and unreferenced documents remain mutable, with disk state verified via a fresh `ServiceProvider`.

---

## 3. Verification Results

1. **Build:**
   - Command: `dotnet build backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-restore`
   - Result: **Succeeded** — `0 Error(s)`, `1 Warning(s)` (pre-existing `SqlPayloadLexicalScannerTests.cs(180,54): warning CS8625`; `0` new warnings).
2. **Stage 1 – Stage 2.4 Focused Integrity Suites:**
   - Command: `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Stage1AuditChecklistBindingTests|FullyQualifiedName~Stage2JsonIntegrityAndTransitionGuardsTests|FullyQualifiedName~Stage2_1RemediationTests|FullyQualifiedName~Stage2_2FinalizedSnapshotAndFreezeTests|FullyQualifiedName~Stage2_3RemainingReportFreezeAndSnapshotTests|FullyQualifiedName~Stage2_4SnapshotAndLifecycleHardeningTests"`
   - Result: **Passed** — `46 / 46` passed, `0` failed, `0` skipped (`41 s`).
3. **10-Class Backend Regression Suite:**
   - Command: `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~JsonStorageEngineAndMigrationTests|FullyQualifiedName~JsonAiHistoryIntegrityTests|FullyQualifiedName~Dev04WorkflowPoliciesAndReportsTests|FullyQualifiedName~Dev07OfficialChecklistTests|FullyQualifiedName~Dev08OperationalReadinessGateTests|FullyQualifiedName~Dev09AuthorizationProvenanceTests|FullyQualifiedName~AuditSchedulingTests|FullyQualifiedName~AuditTransitionTests|FullyQualifiedName~P2AP0SecurityRemediationTests|FullyQualifiedName~QualityManagerUiCompletionTests"`
   - Result: **Passed** — `155 / 155` passed, `0` failed, `0` skipped (`34 s`).
4. **Scope Note:** Neither the full unfiltered backend test suite nor the frontend test suite was run in this task.

---

## 4. Unresolved Limitations & Stage 3 Confirmation

- No unresolved Stage 2 integrity limitations remain within the Stage 2.4 scope.
- **Confirmation:** Stage 3 was **not** started. No legacy backfill, V2 importer, or PostgreSQL/production database changes were performed.
