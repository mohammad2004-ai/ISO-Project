# TASK V2-02-IMP-05 — Legacy Audit Checklist Backfill Report

## 1. Design and Implementation Summary
Stage 5 implements a deterministic, auditable legacy audit checklist backfill capability via:
- `backend/ZU.IsoSystem.Api/Services/Compliance/LegacyAuditChecklistBackfillContracts.cs` (`ILegacyAuditChecklistBackfillService`, `AuditChecklistBackfillDryRunReport`, `AuditChecklistBackfillItem`, `AuditChecklistBackfillApprovalRequest`, `AuditChecklistBackfillExecutionResult`)
- `backend/ZU.IsoSystem.Api/Services/Compliance/LegacyAuditChecklistBackfillService.cs`
- DI registration in `backend/ZU.IsoSystem.Api/Program.cs` (with zero startup hooks and zero public HTTP endpoints).

No production, university, or persistent pilot backfill was executed.

---

## 2. Authoritative Recovery Sources Implemented
For every `Audit`, `LegacyAuditChecklistBackfillService` inspects:
1. `Audit.InstitutionalChecklistId` (verifies checklist exists and agrees with all artifacts).
2. `AuditChecklistAssessments`: `ChecklistId`, `ChecklistVersion`, `QuestionId`, `Question.Domain.ChecklistId` (verifies checklist, question, domain, ID agreement, and exact `Ordinal` version match).
3. `AuditChecklistEvidenceSlotObservations`: `RequiredEvidenceItemId`, `RequiredEvidenceItem.Domain.ChecklistId`.
4. `AuditChecklistEvidenceLinks` (both active and inactive historical links): `RequiredEvidenceItemId`, `RequiredEvidenceItem.Domain.ChecklistId`.
5. `AuditChecklistFindingLinks` (`QuestionId`, `Question.Domain.ChecklistId`) and `AuditFindings` (`ChecklistQuestionId`, `ChecklistQuestion.Domain.ChecklistId`).
6. `OfficialAuditReports` where `ReportStatus == "Finalized"`: `ChecklistId`, `ChecklistVersion`, `SnapshotPayloadJson`, `ChecklistAppendix.ChecklistId`, `ChecklistAppendix.ChecklistVersion` (missing/malformed snapshot fails closed as `MISSING_CHILD`; metadata vs appendix mismatch fails closed as `CONFLICTING_REFERENCES`).
7. **Non-authoritative boundary:** `OfficialAuditReportRecommendations` (`ChecklistQuestionId`) is **never** used to establish historical binding; it is checked only for missing children and auxiliary consistency against an independently established binding (preserving Stage 3.2 semantics).

Forbidden inference sources (`CreatedAtUtc`, `PublishedAtUtc`, `LoadActiveChecklistHeaderAsync()`, current active checklist selection, recommendation-only bindings, or unit/status/date guessing) are never used.

---

## 3. Deterministic Outcome Rules
Every inventoried audit receives exactly one `AuditChecklistResolutionOutcome`:
- `ALREADY_BOUND`: non-null `Audit.InstitutionalChecklistId` exists and all authoritative references/versions/recommendations agree.
- `RESOLVABLE_FROM_ARTIFACTS`: null `InstitutionalChecklistId`, one or more authoritative artifacts/finalized reports resolve to a single existing checklist with valid children/versions and no conflicts.
- `RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE`: null `InstitutionalChecklistId`, zero authoritative artifacts, zero finalized reports, and store contains exactly one `InstitutionalChecklist` with `ChecklistCode == "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK"` and `Version == "1.0"`.
- `CONFLICTING_REFERENCES`: multiple distinct checklist IDs, assessment/report version mismatches, metadata vs snapshot appendix mismatches, or recommendation conflicts against an independent binding.
- `MISSING_CHILD`: any referenced checklist, domain, question, required evidence item, or finalized report snapshot is missing, malformed, or corrupt.
- `MANUAL_REVIEW_REQUIRED`: unbound zero-artifact audit in a multi-catalogue store (including recommendation-only cases), or finalized report lacking reliable checklist binding.
- `NO_CATALOGUE_APPLICABLE`: `InstitutionalChecklists.Count == 0` and the audit has no invalid checklist/child references.

---

## 4. Dry-Run Report Structure & Fingerprint Design
- **Aggregate report:** `TotalAudits`, `AlreadyBound`, `ResolvableFromArtifacts`, `ResolvableBySoleV1Rule`, `ConflictingReferences`, `MissingChild`, `ManualReviewRequired`, `NoCatalogueApplicable`, `HasBlockingOutcomes`, `DryRunFingerprint`.
- **Per-audit record:** `AuditId`, `OrganizationalUnitCode`, `CurrentStatus`, `CurrentInstitutionalChecklistId`, `ArtifactDerivedChecklistIds`, `Outcome`, `ReasonCode`, `Reason`, `CandidateChecklistId`, `CandidateChecklistVersion`, `ReferenceSources`, `MissingChildIdentifiers`, `ConflictingChecklistIds`, `VersionMismatchDetails`.
- **Fingerprint (`ComputeDryRunFingerprint`):** Deterministic lowercase SHA-256 over sorted catalogue `(Id, ChecklistCode, Version)` and sorted per-audit resolution records (no timestamps or random values).
- **Zero-Write Proof:** `Scenarios_19_To_24` captures all file bytes across the disposable `FileSystemJsonStore` root before and after `RunDryRunAsync` and verifies byte-for-byte identity across every file.

---

## 5. Explicit Approval & Stale-Plan Protection
`ExecuteApprovedBackfillAsync` requires:
- `ExplicitlyApproved == true` (`BACKFILL_APPROVAL_REQUIRED`)
- Non-empty `ExpectedDryRunFingerprint` (`BACKFILL_FINGERPRINT_REQUIRED`)
- Non-empty `ApprovingUserId` (`BACKFILL_APPROVER_REQUIRED`)
- Active user with `ROLE_QUALITY_MANAGER` via `QualityManagerAuthorizationGuard.EnsureActiveQualityManagerAsync` (`UnauthorizedAccessException` otherwise)

Inside the `IJsonTransactionManager` transaction, the service recomputes the full inventory and fingerprint, aborts with `BACKFILL_FINGERPRINT_MISMATCH` if stale, and aborts with `BACKFILL_BLOCKING_OUTCOMES_EXIST` if any audit has `CONFLICTING_REFERENCES`, `MISSING_CHILD`, or `MANUAL_REVIEW_REQUIRED` (zero partial bindings).

---

## 6. Atomic Execution, WAL Rollback & Idempotency
- **Atomic Execution:** All eligible `RESOLVABLE_FROM_ARTIFACTS` and `RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE` audits have only `Audit.InstitutionalChecklistId` updated inside a single `JsonTransactionManager` transaction, followed by `ValidateCommit` and `InspectIntegrity`.
- **WAL Rollback:** `Scenario_25` simulates a crash (`SimulateCrashBeforeCommitCompletion = true`) after writing the `Prepared` WAL journal; startup recovery (`EnsureInitializedAsync`) cleanly rolls back the `Prepared` journal and leaves all audits unbound with `IntegrityVerificationStatus == "Verified"`.
- **Idempotency:** After successful execution, re-running `RunDryRunAsync` classifies all bound audits as `ALREADY_BOUND`, and a second `ExecuteApprovedBackfillAsync` performs zero writes (`Executed == false`, `BoundAuditIds` empty, `state/audits.json` bytes unchanged).

---

## 7. Verification Results
- **Build:**
  - `dotnet build backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-restore`
  - Result: **Succeeded** (`0 Error(s)`, `1 Warning(s)` — pre-existing `SqlPayloadLexicalScannerTests.cs(180,54): warning CS8625`; 0 new warnings).
- **Stage 5 Tests:** `Stage5LegacyAuditChecklistBackfillTests` — **7 passed, 0 failed, 0 skipped**.
- **Focused Stage 2.2–2.5, Stage 3, Stage 4, Stage 5 Suites:** **72 passed, 0 failed, 0 skipped**.
- **11-Class Backend Regression Suite (`Dev04`, `Dev07`, `Dev08`, `Dev09`, `Stage2_2`–`Stage2_5`, `Stage3`, `Stage4`, `Stage5`):** **104 passed, 0 failed, 0 skipped**.

---

## 8. Operational Safety, Limitations & Git Confirmation
- **No Production/Pilot Execution:** No backfill was executed against any production, university, or persistent pilot store.
- **Known Limitations:** Audits classified as `CONFLICTING_REFERENCES`, `MISSING_CHILD`, or `MANUAL_REVIEW_REQUIRED` (including unbound zero-artifact audits in multi-catalogue stores or finalized reports without checklist metadata) require operator/QM manual review before backfill can proceed.
- **Stages 6 & 7:** Not started.
- **Branch / Parent / Main:** `v2/planning`, parent `1b65d704f690c785ceb2bd2ee9127d5a48139376`, frozen `main` `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`.
