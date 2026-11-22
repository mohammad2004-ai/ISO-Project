# TASK V2-02B.1 — Design Corrections & Consolidated Implementation Contract

- **Task ID:** `TASK V2-02B.1`
- **Repository:** `mohammad2004-ai/ISO-Project`
- **Branch:** `v2/planning`
- **Mode:** Strict Read-Only Forensic Design Review (Zero code, tests, schemas, migrations, seeds, JSON, or config modified; zero database operations; zero tests executed)
- **Date:** 2026-11-22
- **Consolidated Preceding Reports:**
  - [`TASK_V2-01_INSTITUTIONAL_CATALOGUE_FORENSIC_REVIEW.md`](file:///c:/Users/moham/Desktop/ISO%20Frontend/docs/v2/reviews/TASK_V2-01_INSTITUTIONAL_CATALOGUE_FORENSIC_REVIEW.md)
  - [`TASK_V2-02A_AUDIT_CHECKLIST_BINDING_DESIGN.md`](file:///c:/Users/moham/Desktop/ISO%20Frontend/docs/v2/reviews/TASK_V2-02A_AUDIT_CHECKLIST_BINDING_DESIGN.md)
  - [`TASK_V2-02A1_LEGACY_AUDIT_BINDING_RECOVERY_REVIEW.md`](file:///c:/Users/moham/Desktop/ISO%20Frontend/docs/v2/reviews/TASK_V2-02A1_LEGACY_AUDIT_BINDING_RECOVERY_REVIEW.md)
  - [`TASK_V2-02B_NATIVE_JSON_INTEGRITY_COMPATIBILITY_DESIGN.md`](file:///c:/Users/moham/Desktop/ISO%20Frontend/docs/v2/reviews/TASK_V2-02B_NATIVE_JSON_INTEGRITY_COMPATIBILITY_DESIGN.md)

---

## 1. Executive Summary

This document establishes the **authoritative, consolidated implementation contract** for V2 audit-bound institutional checklist persistence (`Audit.InstitutionalChecklistId`) and Native JSON integrity, reconciling `TASK V2-01`, `V2-02A`, `V2-02A.1`, and `V2-02B` against direct source inspection on `v2/planning`.

Key corrections and binding decisions established by this contract:
1. **Schema Compatibility (`SchemaVersion = "1.0.0"`):** Retaining `"1.0.0"` is an **`ACCEPTED DESIGN DECISION`** for **backward read/write compatibility** (upgraded V2 loading/writing V1 JSON), **not** bidirectional rollback compatibility—re-running a V1 binary against upgraded `audits.json` would silently drop `institutionalChecklistId` on write (`JsonEntitySerializer.cs:43–61`).
2. **Post-Finalization & Closure Freeze:** Direct inspection proves `InstitutionalChecklistService` currently freezes only `UpdateAuthorizationGateAsync` after `OfficialAuditReport.ReportStatus == "Finalized"` (`L742–751`), leaving all 8 other checklist/recommendation write methods mutable until `Audit.CurrentStatus == "Closed"`. This contract mandates freezing **all** checklist and report-appendix inputs at `Finalized` **and** independently at `Closed`.
3. **Startup Integrity:** Currently `FileSystemJsonStore.EnsureInitializedAsync` (`L250`) only writes `"Warning"` to `manifest.json` when `InspectIntegrity` finds structural errors, and `Program.cs:407` / `CheckReadinessAsync` (`L553–580`) still serve requests. Critical structural/cross-checklist corruption must abort startup.
4. **`RecordsSha256` Disposition:** Confirmed unverified on load/recovery (`JsonEntitySerializer.cs:139–193`); classified as a **`DEFERRED SEPARATE TASK`** outside `V2-02` checklist binding.
5. **Exception & Error-Code Surface:** `Program.cs:370–392` has no global exception middleware and `InstitutionalChecklistController.HandleMutationException` (`L266–278`) rethrows `JsonStorageConstraintException` as HTTP 500. Service guards must throw `TransitionValidationException` (`409`) or `KeyNotFoundException`/`AuditNotFoundException` (`404`), and `HandleMutationException` must map `JsonStorageConstraintException`.

This contract does **not** authorize implementation; implementation requires separate explicit authorization.

---

## 2. Repository and Branch Verification

Verified prior to inspection:
- **Active Branch:** `v2/planning` tracking `origin/v2/planning`
- **Starting `HEAD`:** `06b76dcd0c1b3893b15dd203ead408c31c430abc` (`docs(v2): add task v2-02b native json integrity and compatibility design`)
- **Working Tree:** Clean prior to creating this report
- **V1 Baseline (`main` & `origin/main`):** Untouched at `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Previous `V2-02B` Report:** Present at `docs/v2/reviews/TASK_V2-02B_NATIVE_JSON_INTEGRITY_COMPATIBILITY_DESIGN.md`

---

## 3. Source Inspection Inventory

| Component | Inspected Files & Exact Line References |
|---|---|
| **Native JSON Storage** | `JsonIntegrityValidator.cs` (`L92–141, 143–218, 420–443, 600–607, 769–806, 911–957, 1212–1388, 1408–1413, 1552–1680`), `JsonIsoStateSnapshot.cs` (`L12–65, 133–255, 275–669`), `JsonIsoDbContext.cs` (`L33, 53–83, 180–278, 280–331, 495–646`), `FileSystemJsonStore.cs` (`L72–272, 376–456, 553–645`), `JsonTransactionManager.cs` (`L99, 172–345`), `JsonRecoveryService.cs` (`L27–166`), `JsonEntitySerializer.cs` (`L17–25, 43–88, 114–259`), `JsonCollectionNames.cs` (`L10–143`), `JsonStorageOptions.cs` (`L6–120`), `JsonStorageExceptions.cs` (`L54–72`) |
| **Domain & Context** | `Entities.cs` (`Audit` L305–377, `AuditScopeSnapshot` L862–912, `OfficialAuditReport` L1165–1308), `InstitutionalChecklistEntities.cs` (`L13–398`), `IsoDbContext.cs` (`L66–89, 445–582`) |
| **Services & Controllers** | `AuditService.cs` (`L139–420, 485–1035, 2006–2215`), `InstitutionalChecklistService.cs` (`L21–1325`), `IInstitutionalChecklistService.cs` (`L8–60`), `AuditReportService.cs` (`L71–275, 691–693, 819`), `AuditsController.cs` (`L15–411`), `InstitutionalChecklistController.cs` (`L15–278`), `AuditReportsController.cs` (`L32–109`), `HealthController.cs` (`L125`), `Program.cs` (`L43, 370–407`) |
| **Tests & V2 Docs** | `Dev07OfficialChecklistTests.cs`, `Dev08OperationalReadinessGateTests.cs`, `Dev04WorkflowPoliciesAndReportsTests.cs`, `Dev09AuthorizationProvenanceTests.cs`, `P2AP0PostgreSqlSecurityTests.cs`, `JsonStorageEngineAndMigrationTests.cs`, `JsonAiHistoryIntegrityTests.cs`; `docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json`, `V2_ISO21001_CATALOGUE_IMPORT_PLAN.md` |

---

## 4. Corrections to `TASK V2-02B`

1. **Overstated Bidirectional Compatibility (`V2-02B` Section 6):** `V2-02B` implied retaining `SchemaVersion = "1.0.0"` was seamlessly compatible without addressing **V1 rollback write loss**. Corrected in Section 5 below: V1 binaries drop `institutionalChecklistId` if they rewrite `audits.json`.
2. **Incomplete Freeze Boundary (`V2-02B` Section 5 & 11):** `V2-02B` left post-finalization pre-closure checklist edits as an open decision recommending freeze only at `"Closed"`. Direct inspection of `AuditReportService.FinalizeOfficialReportAsync` (`L77–198`) proves no report supersession lifecycle exists (`"REPORT_ALREADY_FINALIZED"` at `L138–144`). Corrected in Section 8: checklist data feeding a `Finalized` report **must** freeze at `Finalized`, not wait for `Closed`.
3. **Startup `InspectIntegrity` Silence (`V2-02B` Section 2 & 8):** `V2-02B` did not flag that `FileSystemJsonStore.EnsureInitializedAsync` (`L250`) only sets `IntegrityVerificationStatus = "Warning"` and continues serving traffic even on FK/PK errors. Corrected in Section 10.7.
4. **Backfill Gate Oversimplification:** `V2-02B` Section 7 framed the V2 importer gate primarily around `InstitutionalChecklistId == null`. Corrected in Section 6.4 to require full-inventory validation and explicit disposition of every exceptional case.
5. **Exact Entity Naming (`V2-02B` Section 3 & 4):** Corrected informal aliases (`EvidenceScanEvent` -> `EvidenceSecurityScanEvent`; `SlotObservation` -> `AuditChecklistEvidenceSlotObservation`; `EvidenceLink` -> `AuditChecklistEvidenceLink`; `FindingLink` -> `AuditChecklistFindingLink`).

---

## 5. Schema Compatibility Decision (`SchemaVersion = "1.0.0"`)

**Confirmed Source Behavior (`JsonEntitySerializer.cs:43–88, 139–193`, `FileSystemJsonStore.cs:127–139`, `JsonRecoveryService.cs:118–140`):**
- `JsonEntitySerializer` enforces exact `SchemaVersion == "1.0.0"` on both collection envelopes (`L170–176`) and `manifest.json` (`FileSystemJsonStore.cs:131–139`, `JsonRecoveryService.cs:118–140`).
- `SerializerOptions` (`L43–61`) uses `PropertyNameCaseInsensitive = true`, `JsonUnmappedMemberHandling.Skip` (default), and `StripEntityNavigationsModifier` (no `[JsonExtensionData]`).

**Compatibility Matrix:**

| Scenario | Behavior | Status |
|---|---|---|
| 1. Upgraded app loading V1 JSON without `Audit.InstitutionalChecklistId` | `System.Text.Json` sets `InstitutionalChecklistId = null`; `FixupNavigations()` checks `.HasValue`. | **Backward Read: SUPPORTED** (`ACCEPTED DESIGN DECISION`) |
| 2. Upgraded app loading JSON with `InstitutionalChecklistId` | Deserializes `Guid?`; `FixupNavigations()` links `Audit.InstitutionalChecklist`. | **SUPPORTED** |
| 3. Upgraded app restarting / WAL-recovering / rewriting old V1 records | Writes `"institutionalChecklistId": null` (or backfilled `Guid`); `SchemaVersion` stays `"1.0.0"`. | **Backward Write & WAL: SUPPORTED** |
| 4. Previous V1 app reading upgraded JSON | `UnmappedMemberHandling.Skip` ignores `"institutionalChecklistId"` without throwing. | **Rollback Read: SUPPORTED** |
| 5. Previous V1 app **rewriting** upgraded `audits.json` (Rollback Write) | V1 CLR `Audit` lacks `InstitutionalChecklistId` and `[JsonExtensionData]`; any save to `audits.json` **permanently erases `institutionalChecklistId`** from all rows. | **Rollback Write: UNSUPPORTED (DATA LOSS)** |
| 6. Missing collection files on load | `FileSystemJsonStore.EnsureInitializedAsync` (`L156–159, 222–244`) creates empty envelopes (`"1.0.0"`). | **SUPPORTED** (`CONFIRMED EXISTING BEHAVIOR`) |
| 7. Manifest / envelope `SchemaVersion` mismatch | Throws `JsonSchemaVersionMismatchException` at startup (`FileSystemJsonStore.cs:131–139`). | **Fail-Closed** (`CONFIRMED EXISTING BEHAVIOR`) |

**Decision (`ACCEPTED DESIGN DECISION`):** Retain `SchemaVersion = "1.0.0"` for `Audit.InstitutionalChecklistId` (`Guid?`) without a schema-version migration, subject to: (a) explicit operational rule that rolling back to a V1 binary after V2 writes bindings requires restoring a pre-V2 backup, and (b) execution of the compatibility test contract in Section 13.

---

## 6. Legacy Audit Recovery and Backfill Contract

### 6.1 Complete Authoritative Recovery Sources (`REQUIRED CHANGE`)
For each `Audit`, inspect all applicable references using exact C# properties:
1. `Audit.InstitutionalChecklistId`
2. `AuditChecklistAssessment.ChecklistId`, `AuditChecklistAssessment.ChecklistVersion`, and `Assessment.Question.Domain.ChecklistId`
3. `AuditChecklistEvidenceSlotObservation.RequiredEvidenceItem.Domain.ChecklistId`
4. `AuditChecklistEvidenceLink.RequiredEvidenceItem.Domain.ChecklistId`
5. `AuditChecklistFindingLink.Question.Domain.ChecklistId` and `AuditFinding.ChecklistQuestionId` (`Question.Domain.ChecklistId`)
6. `OfficialAuditReport` (`ReportStatus == "Finalized"`): `ChecklistId`, `ChecklistVersion`, and `SnapshotPayloadJson` (`ChecklistAppendix.ChecklistId` / `ChecklistVersion`)

*(Note: `DraftPreview` rows in `OfficialAuditReports`, if present in test/seeded stores, must **not** override `Audit.InstitutionalChecklistId` or checklist artifacts. `Audit.CreatedAtUtc` and `InstitutionalChecklist.PublishedAtUtc` must **not** be used as historical proof because `InstitutionalChecklistCatalogSeed` defaults `PublishedAtUtc` to `DateTime.UtcNow`, `InstitutionalChecklistEntities.cs:56, 59`.)*

### 6.2 Deterministic Outcomes
Every `Audit` in inventory/recovery resolves to exactly one outcome:
- `ALREADY_BOUND`: `Audit.InstitutionalChecklistId` is set, exists, and all artifacts/finalized report agree.
- `RESOLVABLE_FROM_ARTIFACTS`: `Audit.InstitutionalChecklistId == null`, all non-null artifact/finalized-report references trace to **one** existing `InstitutionalChecklist`.
- `RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE`: `Audit.InstitutionalChecklistId == null`, zero checklist artifacts/finalized report exist, and `ZU_OFFICIAL_INTERNAL_AUDIT_BOOK` (`1.0`) is the **sole** `InstitutionalChecklist` in the store.
- `CONFLICTING_REFERENCES`: `>= 2` distinct `ChecklistId`s discovered across `Audit`, assessments, observations, evidence links, finding links, or finalized report (or `ChecklistVersion` mismatch).
- `MISSING_CHILD`: Any referenced `ChecklistId`, `Domain`, `Question`, or `RequiredEvidenceItem` is missing, or `Finalized` report snapshot is missing/corrupt.
- `MANUAL_REVIEW_REQUIRED`: Unbound zero-artifact audit in a multi-catalogue store (`>= 2` checklists).
- `NO_CATALOGUE_APPLICABLE`: Only when `InstitutionalChecklists.Count == 0` (e.g., bare non-checklist unit-test store).

### 6.3 Dry-Run Inventory Report & Reviewed Backfill Contract (`REQUIRED CHANGE`)
- **Dry-Run Format:** Read-only command/service producing: (a) aggregate counts per outcome (`AlreadyBound`, `ResolvableFromArtifacts`, `ResolvableBySoleV1Rule`, `ConflictingReferences`, `MissingChild`, `ManualReviewRequired`, `NoCatalogueApplicable`), and (b) per-audit records (`AuditId`, `OrganizationalUnitCode`, `CurrentStatus`, `CurrentInstitutionalChecklistId`, `ArtifactDerivedChecklistIds`, `Outcome`, `Reason`). Zero mutations in dry-run.
- **Reviewed Backfill Execution:**
  1. Require explicit operator approval after dry-run review.
  2. **Abort immediately** if any audit is `CONFLICTING_REFERENCES`, `MISSING_CHILD`, or `MANUAL_REVIEW_REQUIRED` (no automatic conflict resolution or silent child handling).
  3. Execute inside a single `JsonTransactionManager` atomic transaction, setting `Audit.InstitutionalChecklistId` for `RESOLVABLE_FROM_ARTIFACTS` and `RESOLVABLE_BY_VERIFIED_SOLE_V1_RULE` audits.
  4. **Idempotency:** Re-running on an already-backfilled store yields `ALREADY_BOUND` for all audits and performs zero writes.
  5. Run `JsonIntegrityValidator.ValidateCommit` + `InspectIntegrity` post-commit and emit an auditable summary.

### 6.4 V2 Catalogue Activation Gate (`REQUIRED CHANGE`)
The V2 catalogue importer must **not** merely check `Audits.Any(a => a.InstitutionalChecklistId == null)`. Activation of `v2.0` (`IsActive = true`) must pass a full gate:
1. Run the complete audit inventory across **all** `Audits`.
2. Verify `ConflictingReferences == 0`, `MissingChild == 0`, and `ManualReviewRequired == 0`.
3. Verify every existing audit (if `InstitutionalChecklists` is non-empty) has outcome `ALREADY_BOUND` (meaning pre-`v2.0` backfill has completed and persisted `InstitutionalChecklistId` on every V1 audit).

---

## 7. Active Catalogue Policy (`ACCEPTED DESIGN DECISION`)

- **Scope:** In the current `InstitutionalChecklist` model (`InstitutionalChecklistEntities.cs:13–62`), one master institutional book (`ZU_OFFICIAL_INTERNAL_AUDIT_BOOK`) holds both `Shared` (`A01`–`A09`) and `UnitSpecific` domains, and `LoadActiveChecklistHeaderAsync()` (`L1097–1111`) selects the single active book globally.
- **Current Invariant:** Enforcing **at most one `InstitutionalChecklist` with `IsActive == true`** (`MULTIPLE_ACTIVE_CHECKLISTS`) is a **`REQUIRED CHANGE`** for the current single-book V2 import and audit-creation binding flow—**not** a permanent architectural ban on future multi-book designs if V3 introduces approved per-unit books.
- **Atomic Activation Transition:** Deactivating `v1.0` (`IsActive = false`) and inserting/activating `v2.0` (`IsActive = true`) must occur inside **one single `JsonTransactionManager` transaction**, with `JsonIntegrityValidator` permitting `IsActive: true -> false` on `v1.0` while keeping all other `v1.0` fields and children immutable.

---

## 8. Finalization and Closure Freeze Policy (`REQUIRED CHANGE`)

**Confirmed Gap:** `FinalizeOfficialReportAsync` (`AuditReportService.cs:138–144`) blocks re-finalization (`"REPORT_ALREADY_FINALIZED"`), and no report supersession/versioning lifecycle exists in the codebase. Yet `InstitutionalChecklistService` currently freezes only `UpdateAuthorizationGateAsync` after `OfficialAuditReport.ReportStatus == "Finalized"` (`L742–751`), leaving all 8 other write methods mutable until `Audit.CurrentStatus == "Closed"` (`EnsureEditablePilotAuditAsync`, `L1184–1189`).

**Binding Freeze Contract:**

| Lifecycle Phase | Immutable Entities | Mutable Entities |
|---|---|---|
| **Before `Finalized` & Before `Closed`** | `Audit.InstitutionalChecklistId` (once set); `Approved`/referenced `InstitutionalChecklist` definitions | `AuditChecklistAssessment`, `AuditChecklistEvidenceSlotObservation`, `AuditChecklistEvidenceLink`, `AuditChecklistFindingLink`, `AuditFinding`, `OfficialAuditReportRecommendation`, `AuditAuthorizationGate` |
| **After `OfficialAuditReport` is `Finalized` (even if `Audit.CurrentStatus != "Closed"`)** | **All** above **plus**: `OfficialAuditReport` (`SnapshotPayloadJson`, `ChecklistId`, `ChecklistVersion`, `ContentSha256`, conclusions), `AuditAuthorizationGate`, `Audit.OrganizationalUnitId`, **and all report-appendix inputs** (`AuditChecklistAssessment`, `AuditChecklistEvidenceSlotObservation`, `AuditChecklistEvidenceLink`, `AuditChecklistFindingLink`, checklist-linked `AuditFinding`, `OfficialAuditReportRecommendation`) | Non-checklist closure transition metadata only (`AuditService.TransitionAuditAsync` `ReadyForClosure -> Closed`) |
| **After `Audit.CurrentStatus == "Closed"`** | **All** audit, scope, report, and checklist execution records | **None** (strictly read-only) |

Because no report supersession lifecycle exists, any attempt to mutate checklist or recommendation records after `OfficialAuditReport` finalization **must fail closed** (`TransitionValidationException` / `JsonStorageConstraintException`).

---

## 9. `RecordsSha256` Finding and Disposition (`DEFERRED SEPARATE TASK`)

**Confirmed Implementation (`JsonEntitySerializer.cs:114–131, 139–193`, `FileSystemJsonStore.cs:127, 376–390`, `JsonRecoveryService.cs:154`):**
- **What is hashed:** `JsonSerializer.SerializeToUtf8Bytes(recordsList, SerializerOptions)` (`L117–118`), stored in `JsonCollectionEnvelope<T>.RecordsSha256` (`L126`).
- **When generated:** Every `SerializeEnvelopeBytes<T>` write.
- **Verified on load or recovery?** **No.** `ParseAndValidateEnvelope<T>` (`L139–193`) checks `SchemaVersion`, `CollectionName`, and `RecordCount`, never `RecordsSha256`.
- **Disposition:** **`DEFERRED SEPARATE TASK`** (confirmed integrity gap, **not** part of `V2-02` checklist binding). A dedicated storage-hardening task must later evaluate whitespace/formatting sensitivity of re-serializing `recordsList` vs. hashing raw UTF-8 array tokens across existing V1 envelopes before enforcing load-time rejection.

---

## 10. Native JSON Integrity Contract

### 10.1 Structural & Cross-Entity Rules (`REQUIRED CHANGE`)
1. **PK Uniqueness:** Retain `IndexById` (`JsonIntegrityValidator.cs:143–218`).
2. **FK Integrity:** Retain `L911–957` and add `Audit.InstitutionalChecklistId` (`Audits`) and `OfficialAuditReport.ChecklistId` (`OfficialAuditReports`).
3. **Cross-Checklist Closure & Version Consistency:**
   - `AuditChecklistAssessment.ChecklistVersion == Checklist.Version` and `Question.Domain.ChecklistId == Assessment.ChecklistId`.
   - All non-null `ChecklistId`s for an `AuditId` (across `Audit.InstitutionalChecklistId`, `AuditChecklistAssessments`, `AuditChecklistEvidenceSlotObservations`, `AuditChecklistEvidenceLinks`, `AuditChecklistFindingLinks`, `AuditFinding.ChecklistQuestionId`, and `Finalized` `OfficialAuditReport.ChecklistId`) must agree on **one** `ChecklistId`.
   - `Finalized` `OfficialAuditReport.ChecklistId` / `ChecklistVersion` must match `SnapshotPayloadJson.ChecklistAppendix`.

### 10.2 Composite Uniqueness Evaluation (`IsoDbContext.cs:445–582`)

| Exact Entity & Properties | Scope | Semantic Justification | Adopt in Native JSON? | Error Code |
|---|---|---|---|---|
| `InstitutionalChecklist` (`ChecklistCode`, `Version`) | All rows | Prevents duplicate catalogue versions | **Yes** (`REQUIRED CHANGE`) | `DUPLICATE_COMPOSITE_KEY` (`23505`) |
| `InstitutionalAuditDomain` (`ChecklistId`, `DomainCode`) | All rows | Prevents ambiguous domain code lookup | **Yes** (`REQUIRED CHANGE`) | `DUPLICATE_COMPOSITE_KEY` (`23505`) |
| `InstitutionalAuditDomain` (`ChecklistId`, `SequenceOrder`) | All rows | Display ordering only | **No** (Importer-only) | — |
| `InstitutionalChecklistQuestion` (`DomainId`, `QuestionCode`) | All rows | Prevents duplicate question codes | **Yes** (`REQUIRED CHANGE`) | `DUPLICATE_COMPOSITE_KEY` (`23505`) |
| `InstitutionalChecklistQuestion` (`DomainId`, `SequenceInDomain`) | All rows | Display ordering only | **No** (Importer-only) | — |
| `InstitutionalRequiredEvidenceItem` (`DomainId`, `EvidenceCode`) | All rows | Unique slot identity; preserves repeated Arabic `EvidenceNameAr` (`LIB-03`/`LIB-04`) | **Yes** (`REQUIRED CHANGE`) | `DUPLICATE_COMPOSITE_KEY` (`23505`) |
| `InstitutionalRequiredEvidenceItem` (`DomainId`, `SequenceInDomain`) | All rows | Display ordering only | **No** (Importer-only) | — |
| `InstitutionalQuestionRequiredEvidence` (`QuestionId`, `RequiredEvidenceItemId`) | All rows | Prevents duplicate M:N link rows | **Yes** (`REQUIRED CHANGE`) | `DUPLICATE_COMPOSITE_KEY` (`23505`) |
| `AuditChecklistAssessment` (`AuditId`, `QuestionId`) | All rows | Prevents duplicate assessments corrupting compliance % | **Yes** (`REQUIRED CHANGE`) | `DUPLICATE_COMPOSITE_KEY` (`23505`) |
| `AuditChecklistEvidenceSlotObservation` (`AuditId`, `RequiredEvidenceItemId`) | All rows | Prevents duplicate slot observations | **Yes** (`REQUIRED CHANGE`) | `DUPLICATE_COMPOSITE_KEY` (`23505`) |
| `AuditChecklistEvidenceLink` (`AuditId`, `RequiredEvidenceItemId`, `EvidenceVersionId`) | **Filtered (`IsActive == true`)** | Prevents duplicate active links while preserving deactivated history | **Yes** (`REQUIRED CHANGE`) | `DUPLICATE_COMPOSITE_KEY` (`23505`) |
| `AuditChecklistFindingLink` (`AuditId`, `QuestionId`, `AuditFindingId`) | All rows | Prevents duplicate finding-to-question links | **Yes** (`REQUIRED CHANGE`) | `DUPLICATE_COMPOSITE_KEY` (`23505`) |

### 10.3 Immutability, Delete Protection & Startup Integrity (`REQUIRED CHANGE`)
- **Catalogue Immutability & Child Protection:** `Approved` or audit-referenced `InstitutionalChecklist` (and its `InstitutionalAuditDomain`, `InstitutionalChecklistQuestion`, `InstitutionalRequiredEvidenceItem`, `InstitutionalQuestionRequiredEvidence` rows) cannot be modified or deleted, except `IsActive: true -> false` during atomic catalogue supersession.
- **Audit Binding Immutability:** Non-null `Audit.InstitutionalChecklistId` cannot be changed or cleared.
- **Finalized & Closed Freeze:** Per Section 8.
- **Startup Integrity (`JsonRecoveryService.cs:159–163`, `FileSystemJsonStore.cs:250`, `Program.cs:407`):**
  - *Abort Startup:* Malformed JSON, `SchemaVersion`/`FormatVersion` mismatch, unrecoverable WAL `Prepared` journal, or critical `InspectIntegrity` errors (duplicate PKs, missing FKs, cross-checklist corruption, multiple active catalogues, finalized report metadata/snapshot mismatch).
  - *Block Affected Operation:* Unbound zero-artifact audit in multi-catalogue store; post-finalization/closure mutations; cross-version writes.
  - *Non-Blocking Diagnostic:* Informational manifest timestamps (`LastIntegrityVerifiedAtUtc`).

---

## 11. Service-Level Enforcement Contract (`REQUIRED CHANGE`)

Inspection of `IInstitutionalChecklistService.cs` (`L8–60`) and `InstitutionalChecklistService.cs` (`L21–1325`) confirms **all 14 public methods** (5 read, 9 write) plus `AuditService.CreateAuditAsync` and `AuditReportService`:

| Path | Required Audit-Bound / Freeze Enforcement |
|---|---|
| `AuditService.CreateAuditAsync` (`L139–333`) | Bind `Audit.InstitutionalChecklistId` to active checklist at creation (null only if zero checklists exist); idempotent replay returns existing bound `Audit` unchanged; `Draft` audits stay bound from creation (no silent re-binding). |
| `InstitutionalChecklistService.GetAuditChecklistWorkspaceAsync` (`L154–340`) | Resolve checklist via Section 6 recovery chain (never `LoadActiveChecklistHeaderAsync()`); fail closed on conflicts/missing children/multi-catalogue unbound audit. |
| `InstitutionalChecklistService.BuildReportAppendixAsync` (`L996–1091`) | Inherits audit-bound resolution via `GetAuditChecklistWorkspaceAsync`. |
| `UpdateQuestionAssessmentAsync` (`L342–408`) | Enforce bound checklist match (`domain.ChecklistId == boundChecklist.Id`), not `Finalized`, and not `Closed`. |
| `UpdateEvidenceSlotObservationAsync` (`L410–466`) | Enforce `domain.ChecklistId == boundChecklist.Id`, not `Finalized`, and not `Closed`. |
| `LinkEvidenceToSlotAsync` (`L468–569`) | Enforce `domain.ChecklistId == boundChecklist.Id`, not `Finalized`, and not `Closed`. |
| `DeactivateEvidenceLinkAsync` (`L571–586`) | Enforce link's item belongs to `boundChecklist.Id`, not `Finalized`, and not `Closed`. |
| `CreateFindingForQuestionAsync` (`L588–665`) | Enforce `domain.ChecklistId == boundChecklist.Id`, not `Finalized`, and not `Closed`. |
| `LinkExistingFindingToQuestionAsync` (`L667–726`) | Enforce `domain.ChecklistId == boundChecklist.Id`, not `Finalized`, and not `Closed`. |
| `UpdateAuthorizationGateAsync` (`L728–855`) | Retain `Finalized` freeze (`L742–751`) + `Closed` guard. |
| `AddReportRecommendationAsync` (`L928–977`) & `DeactivateReportRecommendationAsync` (`L979–994`) | Enforce not `Finalized` and not `Closed`. |
| `GetActiveCatalogAsync` (`L67–152`) | Remains global active catalogue lookup (`LoadActiveChecklistHeaderAsync()`). |
| `AuditReportService.AssembleReportAsync` (`L235–273`) & `FinalizeOfficialReportAsync` (`L77–198`) | `Finalized` reports fail closed on missing/corrupt `SnapshotPayloadJson` (remove `L269–272` silent fallback) or metadata mismatch; `DraftPreview` uses audit-bound `BuildReportAppendixAsync`. |
| `InstitutionalChecklistController` (`L87–101, 266–278`) | Map `TransitionValidationException` (`409`), `JsonStorageConstraintException` (`409`/`500`), and `InvalidOperationException` integrity failures cleanly instead of unhandled HTTP 500s. |

---

## 12. Stable Failure Codes

Because `InstitutionalChecklistController.HandleMutationException` (`L266–278`) maps `TransitionValidationException` -> `409 Conflict` (`ErrorCode`) and `JsonIntegrityValidator` throws `JsonStorageConstraintException(sqlState, errorCode, message)`, every failure code below uses `TransitionValidationException` at the service layer and `JsonStorageConstraintException` at the validator layer:

| Failure Code | Layer | `SqlState` / HTTP | Trigger |
|---|---|---|---|
| `AUDIT_CHECKLIST_BINDING_IMMUTABLE` | Validator | `23514` / `409` | Attempt to change/clear non-null `Audit.InstitutionalChecklistId` |
| `AUDIT_CHECKLIST_FK_MISSING` | Validator | `23503` / `409` | `Audit.InstitutionalChecklistId` or `OfficialAuditReport.ChecklistId` missing |
| `CHECKLIST_BINDING_CONFLICT` | Service / Backfill | `409` | `>= 2` distinct `ChecklistId`s across audit/artifacts/report |
| `CHECKLIST_CHILD_MISSING` | Service / Backfill | `409` | Referenced checklist/domain/question/evidence item missing |
| `CHECKLIST_CROSS_VERSION_ARTIFACT` | Service + Validator | `23514` / `409` | Write or commit of item/question from non-bound `ChecklistId` |
| `CHECKLIST_VERSION_MISMATCH` | Validator | `23514` / `409` | `AuditChecklistAssessment.ChecklistVersion != Checklist.Version` |
| `CATALOGUE_IMMUTABLE_OR_REFERENCED` | Validator | `23514` / `409` | Mutation/delete of `Approved` or referenced catalogue entities |
| `MULTIPLE_ACTIVE_CHECKLISTS` | Validator | `23514` / `409` | `> 1` `InstitutionalChecklist` with `IsActive == true` |
| `FINALIZED_REPORT_SNAPSHOT_MISSING` | Service | `409`/`500` | `Finalized` `OfficialAuditReport` has empty `SnapshotPayloadJson` |
| `FINALIZED_REPORT_SNAPSHOT_CORRUPT` | Service | `500` | `Finalized` `OfficialAuditReport.SnapshotPayloadJson` fails JSON parse |
| `FINALIZED_REPORT_METADATA_MISMATCH` | Service + Validator | `23514` / `500` | `OfficialAuditReport.ChecklistId`/`Version` != snapshot appendix |
| `LEGACY_AUDIT_UNBOUND_IN_MULTI_CATALOGUE_STORE` | Service / Gate | `409` | Unbound zero-artifact audit read when `>= 2` checklists exist |
| `POST_FINALIZATION_CHECKLIST_IMMUTABLE` | Service + Validator | `23514` / `409` | Checklist/recommendation write after `OfficialAuditReport` is `Finalized` |
| `AUDIT_CLOSED_CHECKLIST_IMMUTABLE` | Service + Validator | `23514` / `409` | Checklist/finding/recommendation write after `Audit` is `Closed` |

---

## 13. Detailed Test and Acceptance Matrix (`NOT EXECUTED`)

*Zero tests were modified or executed in this read-only review.*

| # | Test Case | Setup | Action | Expected Result & Code | Data Preservation |
|---|---|---|---|---|---|
| 1 | V1 JSON & Nullable Binding Load | V1 `audits.json` lacking `institutionalChecklistId` (`1.0.0`) | `EnsureInitializedAsync` + `FixupNavigations` | Loads cleanly; `InstitutionalChecklistId == null` | V1 records intact |
| 2 | Create Binding & Draft Non-Drift | `v1.0` active | Create `Draft` audit; replay idempotent create; activate `v2.0` | Audit stays bound to `v1.0` | `v1.0` binding preserved |
| 3 | Legacy Recovery: Assessments / Observations / Links / Findings | Unbound V1 audit with (a) assessments, (b) observations only, (c) links only, (d) finding links only (`Dev08`) | `GetAuditChecklistWorkspaceAsync` | Resolves `v1.0` via item/question `Domain.ChecklistId` | Zero mutations |
| 4 | Cross-Source Conflict & Missing Child | Audit with `v1.0` assessment + `v2.0` observation (or missing question) | `GetAuditChecklistWorkspaceAsync` / `ValidateCommit` | Fails closed (`CHECKLIST_BINDING_CONFLICT` / `CHECKLIST_CHILD_MISSING`) | No silent substitution |
| 5 | Sole-V1 vs. Multi-Catalogue Unbound | Unbound zero-artifact audit in (a) 1-checklist store, (b) 2-checklist store | `GetAuditChecklistWorkspaceAsync` | (a) Resolves `v1.0`; (b) Fails closed (`LEGACY_AUDIT_UNBOUND_IN_MULTI_CATALOGUE_STORE`) | No guessing |
| 6 | Backfill Dry-Run, Approval, Idempotency & Abort | Mixed V1 audits (valid + 1 conflict) | Run dry-run; abort on conflict; fix & approve; re-run | Dry-run writes 0; conflict aborts; approved binds atomically; replay is no-op | WAL atomic |
| 7 | Composite Uniqueness & Active Switch | `v1.0` active | Insert duplicate `(AuditId, QuestionId)` / active link / 2nd `IsActive` | Rejected (`23505` / `MULTIPLE_ACTIVE_CHECKLISTS`) | Committed state intact |
| 8 | Approved Catalogue & Child Protection | `Approved` `v1.0` referenced by audit | Mutate question text or delete domain | Rejected (`CATALOGUE_IMMUTABLE_OR_REFERENCED`) | `v1.0` intact |
| 9 | Cross-Version Write Rejection | `v1.0` bound audit | Call all 5 checklist write methods with `v2.0` IDs | Rejected (`CHECKLIST_CROSS_VERSION_ARTIFACT`) | No cross-version rows |
| 10 | Finalized Snapshot Missing / Corrupt / Mismatch | `Finalized` report with empty/invalid JSON or wrong `ChecklistId` | `AssembleReportAsync` / `ValidateCommit` | Fails closed (`FINALIZED_REPORT_SNAPSHOT_*` / `METADATA_MISMATCH`) | Never rebuilds live |
| 11 | Post-Finalization & Closed Freeze | `Finalized` (open) audit & `Closed` audit | Mutate assessment, observation, link, finding, recommendation | Rejected (`POST_FINALIZATION_CHECKLIST_IMMUTABLE` / `AUDIT_CLOSED_CHECKLIST_IMMUTABLE`) | Historical state frozen |
| 12 | Startup Integrity & WAL Crash | (a) Corrupt FK/cross-checklist JSON on disk; (b) `SimulateCrashBeforeCommitCompletion` during backfill/import | Startup `EnsureInitializedAsync` | (a) Aborts startup; (b) WAL rolls back `Prepared` journal cleanly | Zero partial writes |
| 13 | V1 Workflow Regression | `Dev07` / `Dev04` / `Dev08` / `Dev09` `HEALTH_CENTER` flows | Run full V1 checklist -> finalize -> close | All V1 behaviors preserved | Zero regression |

---

## 14. Staged Implementation Plan

| Stage | Scope | Prerequisites | Likely Files | Acceptance Gate | Rollback / Preservation |
|---|---|---|---|---|---|
| **Stage 1** | Domain binding (`Audit.InstitutionalChecklistId`) & `FixupNavigations` | Contract approval | `Entities.cs`, `JsonIsoStateSnapshot.cs`, `AuditService.cs` | V1 `audits.json` loads under `"1.0.0"`; new audits bind at creation | Additive nullable field; no V1 data loss |
| **Stage 2** | Native JSON structural, composite-unique, immutability, freeze & startup abort invariants | Stage 1 | `JsonIntegrityValidator.cs`, `FileSystemJsonStore.cs`, `Program.cs` | All Section 10 invariants enforced at commit & startup | Pre-Stage-2 backup if rolling back to V1 binary |
| **Stage 3** | Service read/write audit-bound enforcement & controller error mapping | Stages 1–2 | `InstitutionalChecklistService.cs`, `InstitutionalChecklistController.cs` | All 14 methods enforce bound checklist & freeze rules | Zero cross-version writes |
| **Stage 4** | Finalized report fail-closed integrity (`AssembleReportAsync` + metadata match) | Stages 2–3 | `AuditReportService.cs` | Missing/corrupt `Finalized` snapshots fail closed | Finalized reports immutable |
| **Stage 5** | Legacy backfill dry-run & approved atomic execution | Stages 1–4 | Backfill utility / service | Dry-run accurate; approved execution idempotent & verified | WAL rollback on error |
| **Stage 6** | V2 catalogue (`39/72/83`) importer & full activation gate | Stage 5 | V2 importer (`V2-03`) | Blocks if any audit unbound/conflicting; atomic `v1.0 -> v2.0` switch | `v1.0` preserved intact |
| **Stage 7** | Full compatibility, regression & WAL crash-recovery test suite | Stages 1–6 | `ZU.IsoSystem.Api.Tests/` | All 13 Section 13 test scenarios + V1 suite pass | Isolated test stores only |

*Dependency Note:* None of Stages 1–7 depend on `RecordsSha256` load verification or a `SchemaVersion` bump.

---

## 15. Deferred / Separate Tasks

1. **`RecordsSha256` Load-Time Verification (`DEFERRED SEPARATE TASK`):** Evaluate formatting/canonicalization compatibility across V1 envelopes before enforcing load-time hash checks.
2. **Organizational Registry Alignment & Role Matrix (`V2-ADR-008`):** Separate from `V2-02` persistence binding.
3. **`COLLEGES` Operational UX (`V2-ADR-011`):** Strictly deferred; does not block `V2-02`.
4. **PostgreSQL 18 / University Production Migration & SSO/Malware Scanner:** Out of scope.

---

## 16. Risks and Unresolved Decisions

1. **V1 Binary Rollback Risk:** Rolling back to a V1 binary after V2 writes `InstitutionalChecklistId` drops the field on `audits.json` rewrite (mitigated by pre-upgrade backup policy).
2. **Legacy Finalized Reports Without `SnapshotPayloadJson`:** If any legacy store contains a `Finalized` row lacking `SnapshotPayloadJson`, fail-closed recovery will block reading it until manually remediated (`UNRESOLVED BLOCKER` only if such a record exists in a retained store; no such record exists in repository fixtures).
3. **Open Catalogue Owner Decisions (`TASK V2-01`):** `LIB-04` duplicate labels and domain-level vs. 1:1 evidence mapping remain open for `V2-03` import, **not** blockers for `V2-02` Stages 1–5.

---

## 17. Final Verdict

**Verdict: `READY FOR V2-02 IMPLEMENTATION DESIGN APPROVAL`**

All ambiguities across `TASK V2-01`, `V2-02A`, `V2-02A.1`, and `V2-02B` are resolved against verified source code. Implementation may begin **only after explicit separate authorization**, following Stages 1–7 in Section 14.
