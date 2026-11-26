# TASK V2-02B — Native JSON Integrity & Backward Compatibility Design

- **Task ID:** `TASK V2-02B`
- **Repository:** `mohammad2004-ai/ISO-Project`
- **Branch:** `v2/planning`
- **Mode:** Strict Read-Only Design (Zero code, tests, schemas, migrations, seeds, JSON, or config modified; zero database operations; zero tests executed)
- **Prerequisite Designs:** [`TASK V2-01`](file:///c:/Users/moham/Desktop/ISO%20Frontend/docs/v2/reviews/TASK_V2-01_INSTITUTIONAL_CATALOGUE_FORENSIC_REVIEW.md), [`TASK V2-02A`](file:///c:/Users/moham/Desktop/ISO%20Frontend/docs/v2/reviews/TASK_V2-02A_AUDIT_CHECKLIST_BINDING_DESIGN.md), [`TASK V2-02A.1`](file:///c:/Users/moham/Desktop/ISO%20Frontend/docs/v2/reviews/TASK_V2-02A1_LEGACY_AUDIT_BINDING_RECOVERY_REVIEW.md)
- **Date:** 2026-11-22

---

## 1. Executive Summary

The Native JSON storage engine (`FileSystemJsonStore`, `JsonTransactionManager`, `JsonRecoveryService`, `JsonEntitySerializer`, `JsonIntegrityValidator`) already provides atomic writes, WAL journal rollback, and strong immutability/append-only enforcement for `EvidenceVersion`, `EvidenceSecurityScanEvent`, `OfficialAuditReport` (`Finalized`), `AuditAuthorizationGateEvent`, and `AiAnalysisRun`/`AiAgentTrace`. However, **checklist and audit-binding invariants are currently incomplete**: `JsonIntegrityValidator.cs` validates primary keys and single-parent FKs (`L911–952`), but omits business-key composite uniqueness, cross-checklist closure checks, catalogue immutability/delete-protection, `OfficialAuditReport.ChecklistId` FK validation, and `Closed`-audit checklist freeze.

This design defines the **minimal, testable Native JSON integrity and backward-compatibility strategy** required before implementing V2 audit-checklist binding (`Audit.InstitutionalChecklistId`) and multi-version catalogue import (`39/72/83`), preserving `SchemaVersion = "1.0.0"`, existing V1 JSON records, and existing WAL crash-recovery guarantees.

---

## 2. Verified Native JSON Lifecycle

```mermaid
flowchart LR
    S1["1. Startup & Recovery<br/>JsonRecoveryService.RecoverAndVerifyOnStartupAsync<br/>(Clean *.tmp, rollback Prepared WAL,<br/>check manifest SchemaVersion, InspectIntegrity)"] --> S2["2. Load & Deserialize<br/>FileSystemJsonStore.EnsureInitializedAsync<br/>(JsonEntitySerializer.ParseAndValidateEnvelope:<br/>SchemaVersion, CollectionName, RecordCount)"]
    S2 --> S3["3. Navigation Fixup<br/>JsonIsoStateSnapshot.FixupNavigations()<br/>(Reconstructs in-memory refs from FKs)"]
    S3 --> S4["4. Tracked / Pending Mutations<br/>JsonIsoDbContext / JsonDbSet<br/>(StageOrApplyMutation on WorkingState)"]
    S4 --> S5["5. Pre-Commit Validation<br/>JsonIntegrityValidator.ValidateCommit<br/>(ValidateStateTransitionsAndImmutability<br/>+ ValidateStructuralAndReferential)"]
    S5 --> S6["6. WAL Journal & Atomic Persist<br/>JsonTransactionManager.CommitAsync<br/>(Write pre/post/meta Prepared -> CommitPreparedChangesAsync<br/>atomic .tmp + File.Move -> archive Committed)"]
    S6 -->|"Failure / Crash"| S7["Rollback / Startup Recovery<br/>SafeRollbackInternalAsync or<br/>RecoverAndVerifyOnStartupAsync"]
```

**When each validation runs (Confirmed Facts):**
- **Load / Startup (`JsonRecoveryService.cs:44–166`, `FileSystemJsonStore.cs:72–272`):** Cleans `*.tmp`, rolls back `Prepared`/`Active` WAL journals from `journal/tx-*`, checks `manifest.json` `FormatVersion`/`SchemaVersion` (`L118–140`), parses each collection envelope (`JsonEntitySerializer.cs:139–193`, checking `SchemaVersion`, `CollectionName`, `RecordCount`), and runs `_validator.InspectIntegrity(snapshot)` (non-throwing `ValidateStructuralAndReferential`, `L162`).
- **Mutation (`JsonIsoDbContext.cs:190–206, 495–646`):** Applies or queues mutations in `WorkingState`; **no** `JsonIntegrityValidator` check occurs at individual `Add`/`Update`/`Remove` calls.
- **Commit (`JsonTransactionManager.cs:99, 185`):** Calls `_validator.ValidateCommit(_store.CommittedState, _store.WorkingState)` **only** at commit/pending-change persistence, executing both `ValidateStateTransitionsAndImmutability` and `ValidateStructuralAndReferential` before writing WAL `post/` images.
- **Restart:** Re-runs step 1 (`RecoverAndVerifyOnStartupAsync`) and rebuilds navigations (`FixupNavigations`, `FileSystemJsonStore.cs:246–247`).

---

## 3. Existing Validation Coverage Matrix

| Area | Existing Coverage (Observed File & Lines) | Current Gap for V2 Catalogue & Binding |
|---|---|---|
| **Envelope & Schema** | `JsonEntitySerializer.cs:170–190` (`SchemaVersion`, `CollectionName`, `RecordCount`); `FileSystemJsonStore.cs:131–139` (manifest check) | `RecordsSha256` is written (`L128`) but **not** verified on read (`L185–192`). |
| **PK & FK Checks** | `JsonIntegrityValidator.cs:207–215` (PKs), `L911–952` (parent FKs for checklist entities) | Missing FKs on `Audit.InstitutionalChecklistId` (proposed) and `OfficialAuditReport.ChecklistId` (`L769–790`). |
| **Cross-Entity Closure** | None for checklist entities | Missing checks for `Question.Domain.ChecklistId == Assessment.ChecklistId`, `ChecklistVersion == Checklist.Version`, and unified `ChecklistId` across `Audit`, `Assessment`, `SlotObservation`, `EvidenceLink`, `FindingLink`, `AuditFinding.ChecklistQuestionId`, and `OfficialAuditReport`. |
| **Composite Uniqueness** | Defined in `IsoDbContext.cs:445–582` (12 EF indexes); **0** enforced in `JsonIntegrityValidator.cs` | Missing runtime business-key uniqueness (`(ChecklistCode, Version)`, `(AuditId, QuestionId)`, active `EvidenceLink`, etc.). |
| **Immutability & Append-Only** | `AssertAppendOnly` (`L1552–1575`) on gate events, scan events, AI traces/decisions; `OfficialAuditReport` `Finalized` freeze (`L1304–1341`); `EvidenceVersion` immutability (`L1249–1301`) | Zero immutability or delete-protection on `InstitutionalChecklist` (`Approved`/referenced) and its children; zero freeze on checklist execution rows after `Audit.CurrentStatus == "Closed"`. |
| **Closed Audit Guards** | `L793–806, 1343–1356` (closure gate), `L1408–1413` (blocks new `UnitSubmissionRequest` when `Closed`) | Does not block mutating/deleting `AuditChecklistAssessments`, `SlotObservations`, `EvidenceLinks`, or `FindingLinks` on a `Closed` audit. |

---

## 4. Required Native JSON Invariants & Justification

### 4.1 Structural Integrity (`ValidateStructuralAndReferential`)
1. **Primary-Key Uniqueness:** Retain `IndexById` (`L143–218`) for all 52 collections.
2. **Foreign-Key Integrity:** Retain `L911–952` and add:
   - `Audit.InstitutionalChecklistId` (nullable FK -> `InstitutionalChecklists`).
   - `OfficialAuditReport.ChecklistId` (nullable FK -> `InstitutionalChecklists`).
3. **Cross-Checklist Ownership & Version Closure:**
   - `AuditChecklistAssessment`: `Assessment.ChecklistVersion == Checklist.Version` and `Question.Domain.ChecklistId == Assessment.ChecklistId`.
   - For every `AuditId`, all non-null `ChecklistId`s across `Audit.InstitutionalChecklistId`, `AuditChecklistAssessments`, `AuditChecklistEvidenceSlotObservations` (via `RequiredEvidenceItem.Domain.ChecklistId`), `AuditChecklistEvidenceLinks` (via `RequiredEvidenceItem.Domain.ChecklistId`), `AuditChecklistFindingLinks` (via `Question.Domain.ChecklistId`), `AuditFindings.ChecklistQuestionId` (via `Question.Domain.ChecklistId`), and `Finalized` `OfficialAuditReport.ChecklistId` must resolve to **one single `ChecklistId`**.
   - When `OfficialAuditReport.ReportStatus == "Finalized"` and `ChecklistId.HasValue`, it must match `SnapshotPayloadJson.ChecklistAppendix.ChecklistId` (and `ChecklistVersion`).

### 4.2 Composite Uniqueness Evaluation (Selective Semantic Adoption)
Rather than mechanically copying all 12 EF Core indexes from `IsoDbContext.cs:445–582`, each is evaluated by the application-level corruption it prevents:

| EF Index (`IsoDbContext.cs`) | Adopt in `JsonIntegrityValidator`? | Justification / Corruption Prevented |
|---|---|---|
| `(ChecklistCode, Version)` (L445) | **ADOPT (`23505`)** | Prevents duplicate catalogue versions causing ambiguous resolution. |
| `(ChecklistId, DomainCode)` (L449) | **ADOPT (`23505`)** | Prevents duplicate domain codes (`A01`, `LIB-04`) within one checklist version. |
| `(ChecklistId, SequenceOrder)` (L453) | **IMPORTER-ONLY** *(Do not block runtime)* | Display ordering invariant enforced by deterministic importer; duplicate sequence numbers do not corrupt identity or FKs. |
| `(DomainId, QuestionCode)` (L463) | **ADOPT (`23505`)** | Prevents duplicate question codes within a domain. |
| `(DomainId, SequenceInDomain)` Q (L467) | **IMPORTER-ONLY** | Display ordering invariant enforced by importer. |
| `(DomainId, EvidenceCode)` (L477) | **ADOPT (`23505`)** | Prevents duplicate evidence codes within a domain (while allowing identical `EvidenceNameAr` in `LIB-03` & `LIB-04`). |
| `(DomainId, SequenceInDomain)` E (L481) | **IMPORTER-ONLY** | Display ordering invariant enforced by importer. |
| `(QuestionId, RequiredEvidenceItemId)` (L491) | **ADOPT (`23505`)** | Prevents duplicate M:N mapping rows inflating evidence-slot link counts. |
| `(AuditId, QuestionId)` (L507) | **ADOPT (`23505`)** | **Critical:** Prevents duplicate assessment rows for one question in an audit, which would corrupt `AssessedCount` and compliance percentages. |
| `(AuditId, RequiredEvidenceItemId)` (L535) | **ADOPT (`23505`)** | **Critical:** Prevents duplicate slot observation rows for one evidence slot in an audit. |
| Active `(AuditId, RequiredEvidenceItemId, EvidenceVersionId)` `IsActive == true` (L551) | **ADOPT (`23505`)** | Prevents attaching the same evidence version twice as active on one slot, while allowing historical `IsActive == false` unlinked rows. |
| `(AuditId, QuestionId, AuditFindingId)` (L580) | **ADOPT (`23505`)** | Prevents duplicate finding-to-question links in checklist & report appendices. |
| *Additional:* At most one `InstitutionalChecklist` with `IsActive == true` | **ADOPT (`23514`)** | Prevents non-deterministic active catalogue selection for new audits. |

### 4.3 State Transition & Immutability Patterns (`ValidateStateTransitionsAndImmutability`)
Follow the existing `JsonStorageConstraintException` (`SqlState` `"23503"`, `"23505"`, `"23514"`) and `AssertAppendOnly` (`L1552–1575`) conventions:
- **Approved / Referenced Catalogue Freeze:** Any `InstitutionalChecklist` where `old.Status == "Approved"` or referenced by any `Audit`, `AuditChecklistAssessment`, or `OfficialAuditReport` (and all its domains, questions, evidence items, and links) **forbids deletion and content mutation** (`CATALOGUE_IMMUTABLE_OR_REFERENCED`), allowing *only* `IsActive` transition (`true -> false`) when superseded by a newer approved version.
- **Audit Binding Immutability:** `Audit.InstitutionalChecklistId`, once non-null, forbids modification or clearing (`AUDIT_CHECKLIST_BINDING_IMMUTABLE`).
- **Closed Audit Freeze:** Once `oldAudit.CurrentStatus == "Closed"`, any add/update/delete on that audit's `AuditChecklistAssessments`, `AuditChecklistEvidenceSlotObservations`, `AuditChecklistEvidenceLinks`, `AuditChecklistFindingLinks`, or `AuditFindings` is rejected (`AUDIT_CLOSED_CHECKLIST_IMMUTABLE`). Before closure, legitimate assessment/observation/link/finding mutations remain fully permitted.
- **Finalized Report Freeze:** Retain `P2A_FINALIZED_REPORT_IMMUTABLE` (`L1308–1340`) and extend it to protect `OfficialAuditReport.ChecklistId` and `ChecklistVersion`.

---

## 5. Immutable vs. Mutable Entity Policy

| Entity / Collection | Mutability Policy |
|---|---|
| `InstitutionalChecklist` (`Approved` or referenced), `Domain`, `Question`, `RequiredEvidenceItem`, `QuestionRequiredEvidence` | **Immutable & non-deletable** (except `IsActive: true -> false` on supersession). |
| `Audit.InstitutionalChecklistId` | **Write-once / immutable** once non-null. |
| `AuditChecklistAssessment`, `SlotObservation`, `EvidenceLink`, `FindingLink` | **Mutable** while `Audit.CurrentStatus != "Closed"`; **Immutable & non-deletable** once `Audit` is `"Closed"`. |
| `OfficialAuditReport` (`Finalized`) | **Strictly immutable & non-deletable** (`P2A_FINALIZED_REPORT_IMMUTABLE`). |

---

## 6. Backward-Compatibility Assessment (`SchemaVersion = "1.0.0"`)

1. **V1 JSON records without `Audit.InstitutionalChecklistId`:** `JsonEntitySerializer` (`System.Text.Json`) deserializes missing properties as `null` when `SchemaVersion` stays `"1.0.0"`. `FixupNavigations()` (`JsonIsoStateSnapshot.cs:339–356`) must use `if (a.InstitutionalChecklistId.HasValue)` before linking `a.InstitutionalChecklist`, safely leaving it `null` for unbackfilled V1 audits.
2. **Retaining `SchemaVersion = "1.0.0"`:** Required because `JsonEntitySerializer.ParseAndValidateEnvelope` (`L170–176`), `FileSystemJsonStore` (`L131–139`), and `JsonRecoveryService` (`L118–140`) throw `JsonSchemaVersionMismatchException` on any version mismatch. Additive nullable fields **do not** bump `SchemaVersion`.
3. **Missing collection files:** `FileSystemJsonStore.EnsureInitializedAsync` (`L156–159, 222–244`) materializes missing collection files as empty envelopes automatically.
4. **Existing V1 checklist records (`13/31/36`):** Preserved intact; `AutoSeedInstitutionalCatalog` (`L163–175`) skips seeding when `InstitutionalChecklists` is non-empty.
5. **Historical audits with no assessment/report:** Readable via `TASK V2-02A.1` rule (sole `v1.0` store -> `v1.0`; multi-catalogue store -> backfill required or fail closed).
6. **Reviewed backfill:** Covered in Section 7.
7. **Recovery after interrupted persistence/restart:** Preserved unchanged via `JsonTransactionManager` WAL (`journal/tx-*`) and `JsonRecoveryService.RecoverAndVerifyOnStartupAsync`.
8. **Inconsistent manifest or collection `SchemaVersion`:** Fails closed at startup with `JsonSchemaVersionMismatchException` (`FileSystemJsonStore.cs:131–139`, `JsonRecoveryService.cs:118–140`).

---

## 7. Legacy Backfill Dry-Run and Approval Design

Before `v2.0` is imported/activated on any retained V1 state:
1. **Dry-Run Inventory (Read-Only):** Scan all `Audit` records using the `TASK V2-02A.1` full-artifact recovery chain (without modifying any file) and report exact counts by outcome: `AlreadyBound`, `ResolvableByArtifacts`, `ResolvableBySoleV1Rule`, `Conflicting`, `MissingChild`, and `ManualReviewRequired`.
2. **Separate Approved Execution:** Require explicit operator approval to execute the backfill commit inside a single `JsonTransactionManager` transaction, setting `Audit.InstitutionalChecklistId = v1.0.Id` for resolvable V1 audits and **aborting** if any `Conflicting` or `MissingChild` audit exists.
3. **Post-Backfill Verification & Audit Summary:** Run `JsonIntegrityValidator.ValidateCommit` + `InspectIntegrity`, and emit an auditable summary (total audits, bound count, skipped/flagged count, timestamp, `v1.0` ID).
4. **V2 Importer Precondition Gate:** The V2 catalogue importer **must refuse** to activate `v2.0` (`IsActive = true`) if any existing `Audit` in the store still has `InstitutionalChecklistId == null`—preventing a second active/stored catalogue from creating unresolvable zero-artifact audits.

---

## 8. Failure and Recovery Matrix

| Scenario | Detection Point | Stable Error Code | Fails At | Recoverable? | Operator Action |
|---|---|---|---|---|---|
| **1. Duplicate IDs** | `ValidateStructuralAndReferential` | `DUPLICATE_PRIMARY_KEY` (`23505`) | Commit / Startup inspect | Yes (rollback) | Reject commit; if on disk, restore backup / fix duplicate record. |
| **2. Duplicate business keys** | `ValidateStructuralAndReferential` | `DUPLICATE_COMPOSITE_KEY` (`23505`) | Commit | Yes (WAL rollback) | Fix caller/importer duplicate key and retry. |
| **3. Missing FK children** | `ValidateStructuralAndReferential` | `FK_VIOLATION` (`23503`) | Commit / Startup inspect | Yes (rollback) | Restore missing parent or remove orphan reference. |
| **4. Cross-checklist references** | `ValidateStructuralAndReferential` + Service | `CHECKLIST_CROSS_VERSION_ARTIFACT` (`23514`) | Commit / Read | Manual review | Investigate mixed-version artifact; never auto-merge. |
| **5. Multiple active catalogues** | `ValidateStructuralAndReferential` | `MULTIPLE_ACTIVE_CHECKLISTS` (`23514`) | Commit | Yes (rollback) | Deactivate superseded checklist in same commit as activating new one. |
| **6. Corrupt finalized report snapshot** | `AuditReportService.AssembleReportAsync` | `FINALIZED_REPORT_SNAPSHOT_CORRUPT` | Read | From backup only | Restore valid backup; never rebuild from live data. |
| **7. Mutated approved checklist** | `ValidateStateTransitionsAndImmutability` | `CATALOGUE_IMMUTABLE_OR_REFERENCED` (`23514`) | Commit | Yes (rollback) | Publish a new `Version` instead of editing `Approved` rows. |
| **8. Deleted referenced catalogue entity** | `ValidateStateTransitionsAndImmutability` | `CATALOGUE_IMMUTABLE_OR_REFERENCED` (`23514`) | Commit | Yes (rollback) | Abort deletion; historical records depend on it. |
| **9. Disk-write failure during commit** | `JsonTransactionManager.CommitAsync` | `IOException` / `SafeRollbackInternalAsync` | Commit | Automatic | WAL restores `_committedBytes` to `state/*.json`. |
| **10. Crash after journal preparation** | `JsonRecoveryService.RecoverAndVerifyOnStartupAsync` | WAL `Prepared` detected | Startup | Automatic | Startup replays `pre/*.json` back to `state/*.json` and archives `RolledBackOnRecovery`. |
| **11. Crash during recovery** | `JsonRecoveryService.RecoverAndVerifyOnStartupAsync` | WAL `Prepared` still present | Next startup | Automatic (idempotent) | Re-running startup recovery cleans `*.tmp` and finishes restoring `pre/*.json`. |
| **12. Old JSON missing additive properties** | `JsonEntitySerializer` + `FixupNavigations` | None (compatible) | Load | N/A (succeeds) | Run reviewed backfill before `v2.0` activation. |
| **13. Invalid `SchemaVersion`** | `JsonEntitySerializer.L170` / `FileSystemJsonStore.L131` | `JsonSchemaVersionMismatchException` | Startup / Load | Manual | Align `JsonStorageOptions.SchemaVersion` or run explicit schema migration. |

---

## 9. Proposed Test Matrix (NOT EXECUTED)

*Zero tests were modified or executed in this read-only design task.*

1. `JsonIntegrityValidator_EnforcesChecklistCompositeUniqueKeys_AndSingleActiveChecklist`
2. `JsonIntegrityValidator_BlocksMutationOrDeletion_OfApprovedOrReferencedCatalogue`
3. `JsonIntegrityValidator_AllowsChecklistMutationsBeforeClosure_BlocksAfterClosed`
4. `JsonIntegrityValidator_RejectsCrossChecklistArtifacts_AndMismatchedReportChecklistId`
5. `BackwardCompatibility_LegacyV1AuditsJsonWithoutInstitutionalChecklistId_LoadsUnderSchema1_0_0`
6. `LegacyBackfill_DryRunReportsAccurateOutcomes_AndV2ImporterBlocksIfUnboundAuditsRemain`
7. `CrashRecovery_WalRollbackPreservesPreBackfillAndPreV2ImportState`

---

## 10. Implementation Sequence

1. Add `Audit.InstitutionalChecklistId` (`Guid?`) + `FixupNavigations` wiring (`SchemaVersion = "1.0.0"`).
2. Implement `JsonIntegrityValidator` structural, composite-unique, cross-checklist, catalogue-immutability, and `Closed`-audit freeze checks.
3. Implement `AuditService.CreateAuditAsync` binding, `InstitutionalChecklistService` audit-bound resolution + write guards, and fail-closed `Finalized` snapshot deserialization in `AuditReportService`.
4. Implement dry-run + approved legacy backfill command and V2 importer pre-check gate.
5. Execute full `.NET` Native JSON & crash-recovery test suite.

---

## 11. Open Decisions

1. **Draft Audit Re-Binding:** Confirm whether `"Draft"` audits remain bound from creation (recommended) or allow explicit re-binding before any checklist artifact exists.
2. **Post-Finalization Pre-Closure Checklist Edits:** Confirm whether checklist assessments/links are frozen at `OfficialAuditReport` `Finalized` or at `Audit.CurrentStatus == "Closed"` (recommended: freeze at `"Closed"`, while `OfficialAuditReport.SnapshotPayloadJson` remains immutable at `"Finalized"`).

---

## 12. Final Verdict

**Verdict: `READY FOR V2-02 IMPLEMENTATION`**

The Native JSON engine can safely support audit-bound checklist references (`Option A`) and multi-version catalogues under `SchemaVersion = "1.0.0"` by adding the targeted structural, composite-uniqueness, and immutability invariants defined in Section 4, enforcing the pre-`v2.0` backfill gate in Section 7, and preserving the existing WAL crash-recovery pipeline.
