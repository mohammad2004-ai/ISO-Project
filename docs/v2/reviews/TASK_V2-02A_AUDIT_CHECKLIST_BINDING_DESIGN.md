# TASK V2-02A — Audit-Bound Institutional Checklist Binding: Read-Only Design Report

- **Task ID:** `TASK V2-02A`
- **Repository:** `mohammad2004-ai/ISO-Project`
- **Branch:** `v2/planning`
- **Task Type:** Read-Only Architecture & Persistence Design (Zero code, schema, JSON, seed, test, or config modifications; zero database operations; zero tests executed)
- **Date:** 2026-11-22

---

## 1. Current-State Findings (Observed Facts & Line References)

All findings below were directly observed in the repository source files on branch `v2/planning` (`HEAD` `02e2571408dd88b1bf38a77b226797f2c140a8a9`).

### 1.1 `Audit` & `AuditScopeSnapshot` (`Entities.cs`, `AuditService.cs`)
- **`Audit` has no institutional checklist binding:** `Audit` (`backend/ZU.IsoSystem.Api/Models/Entities/Entities.cs:305–377`) defines `Id`, `AuditCycleId`, `OrganizationalUnitId`, `IsoStandardId` (`L324–325`), `CurrentStatus` (`"Draft"` through `"Closed"`, `L330–332`, `Services/AuditService.cs:502–506`), `ScopeSnapshot` (`L373`), and `OfficialReport` (`L374`). It has **no** `InstitutionalChecklistId`, `ChecklistVersion`, or checklist navigation property.
- **`AuditScopeSnapshot` freezes normative ISO scope only:** `AuditScopeSnapshot` (`Entities.cs:862–912`) stores `AuditId`, `IsoStandardId`, `CatalogSha256Fingerprint`, `ScopeSnapshotSha256`, and `SnapshotPayloadJson`. `AuditService.EnsureFrozenScopeSnapshotAsync` (`Services/AuditService.cs:2055–2204`, called on `QualityReview` transition at `L602–605` and on `POST api/v1/audits/{id}/scope/ratify` via `RatifyAuditScopeAsync` at `L2006–2053` / `Controllers/AuditsController.cs:394–411`) serializes **only** `IsoStandard`, `IsoRequirements`, `CatalogRatifications`, `AuditScopeClassifications`, and optional `AuditScopeExemption` (`L2063–2182`). It contains **no** institutional checklist data.

### 1.2 Institutional Checklist & Assessment Entities (`InstitutionalChecklistEntities.cs`)
- `InstitutionalChecklist` (`backend/ZU.IsoSystem.Api/Models/Entities/InstitutionalChecklistEntities.cs:13–62`) stores `Id`, `ChecklistCode`, `Version`, `Status` (default `"Approved"`), `IsActive` (default `true`), `PublishedAtUtc`, and `Domains`.
- `AuditChecklistAssessment` (`L220–274`) stores `AuditId` (`L228`), `ChecklistId` (`L234`), `ChecklistVersion` (`L239–241`), and `QuestionId` (`L244`).
- `AuditChecklistEvidenceSlotObservation` (`L276–313`) stores `AuditId` (`L284`) and `RequiredEvidenceItemId` (`L290`) — **no** `ChecklistId` or `ChecklistVersion`.
- `AuditChecklistEvidenceLink` (`L315–360`) stores `AuditId` (`L323`), `RequiredEvidenceItemId` (`L329`), `EvidenceDocumentId`, `EvidenceVersionId`, and `IsActive` (`L350`) — **no** `ChecklistId`.
- `AuditChecklistFindingLink` (`L362–398`) stores `AuditId` (`L370`), `QuestionId` (`L376`), and `AuditFindingId` (`L382`) — **no** `ChecklistId`.

### 1.3 Checklist Resolution & Mutation (`InstitutionalChecklistService.cs`)
- **Global active checklist lookup:** `LoadActiveChecklistHeaderAsync()` (`Services/InstitutionalChecklistService.cs:1097–1111`) queries `_db.InstitutionalChecklists.Where(c => c.IsActive).OrderByDescending(c => c.PublishedAtUtc).FirstOrDefaultAsync()`.
- **Workspace & report appendix both use global lookup:**
  - `GetAuditChecklistWorkspaceAsync(Guid auditId)` (`L154–340`) calls `LoadActiveChecklistHeaderAsync()` (`L158`), then `LoadApplicableDomainsAsync(checklist.Id, unitCode)` (`L159`, `L1113–1124`), and filters `AuditChecklistAssessments` by `a.AuditId == auditId && a.ChecklistId == checklist.Id` (`L176–180`).
  - `BuildReportAppendixAsync(Guid auditId)` (`L996–1091`) calls `GetAuditChecklistWorkspaceAsync(auditId)` (`L1001`).
- **Assessment creation writes `ChecklistId` / `ChecklistVersion`:** `UpdateQuestionAssessmentAsync` (`L342–408`) sets `ChecklistId = question.Domain.ChecklistId` and `ChecklistVersion = question.Domain.Checklist.Version` (`L382–383`).

### 1.4 Report Preview, Finalization & Historical Retrieval (`OfficialAuditReport`, `AuditReportService.cs`)
- `OfficialAuditReport` (`Entities.cs:1165–1308`) stores `AuditId`, `ReportStatus` (default `"DraftPreview"`, `L1188`), `ChecklistId` (`Guid?`, `L1206–1210`), `ChecklistVersion` (`string?`, `L1212–1214`), `ContentSha256` (`L1254–1256`), and `SnapshotPayloadJson` (`L1258–1259`).
- `BuildOfficialReportAsync` (`Services/AuditReportService.cs:71–72`) and `PreviewOfficialReportAsync` (`L74–75`) call `AssembleReportAsync(..., isFinalizing: false)`.
- `AssembleReportAsync` (`L235–273`):
  - For `Finalized` reports with non-empty `SnapshotPayloadJson`, deserializes and returns the frozen `OfficialAuditReportDto` (`L254–267`).
  - **Silent fallback risk:** `catch (JsonException)` (`L269–272`) swallows deserialization failure and falls through to live re-assembly (`L275–936`), which calls `_checklistService.BuildReportAppendixAsync(auditId)` (`L691–693`).
  - For `DraftPreview` (non-finalized audits), `BuildReportAppendixAsync` always runs live against `LoadActiveChecklistHeaderAsync()`.
- `FinalizeOfficialReportAsync` (`L77–198`) calls `AssembleReportAsync(..., isFinalizing: true)` (`L102`), computes `ContentSha256` (`L114–134`), serializes `SnapshotPayloadJson` (`L136`), blocks double-finalization (`L138–144`), and persists `ChecklistId` / `ChecklistVersion` (`L169–170`).

### 1.5 Native JSON Persistence & Validation (`Infrastructure/JsonStorage/`)
- `JsonIsoDbContext` (`JsonIsoDbContext.cs:33, 53–83, 219, 280–331`) backs `IsoDbContext` with `JsonDbSet<T>` over `JsonIsoStateSnapshot` (`52` typed `List<T>` collections, `JsonIsoStateSnapshot.cs:14–65`).
- `JsonEntitySerializer` (`JsonEntitySerializer.cs:63–88, 139–193`) strips navigation properties on write (`StripEntityNavigationsModifier`) and enforces exact `SchemaVersion` equality (`JsonSchemaVersionMismatchException` at `L170–176`, `FileSystemJsonStore.cs:127–139`), while `System.Text.Json` tolerates missing nullable properties on older JSON records when `SchemaVersion` remains `"1.0.0"`.
- `JsonIsoStateSnapshot.FixupNavigations()` (`L275–669`) rebuilds object references from FKs on load/commit (`Audits` L339–356, `OfficialAuditReports` L474–479, `AuditChecklistAssessments` L553–559).
- `JsonIntegrityValidator` (`JsonIntegrityValidator.cs:116–969, 1303–1388`) enforces PK uniqueness, FK checks for `AuditChecklist*` (`L932–952`), and `Finalized` `OfficialAuditReport` immutability (`L1308–1340`), **but** has no immutability/delete-protection rules for `InstitutionalChecklist` / domains / questions / evidence items, nor composite uniqueness on `(AuditId, QuestionId)` or `(AuditId, RequiredEvidenceItemId)`.

### 1.6 Frontend Flows & Existing Tests
- **Frontend:** `QualityManagerAuditList.tsx:394–437` opens `AuditScopeModal` (`fetchAuditScope`, `ratifyAuditScope`), `AuditChecklistModal` (`fetchAuditChecklistWorkspace`, `updateChecklistQuestionAssessment`, `linkChecklistEvidenceVersion`), and `AuditReportModal` (`fetchOfficialAuditReport`, `previewOfficialAuditReportWithOverrides`, `finalizeOfficialAuditReport`). `AuditReportModal.tsx` also calls `fetchAuditChecklistWorkspace` (`L85–112`) alongside `fetchOfficialAuditReport`.
- **Existing Tests:** `Dev07OfficialChecklistTests.cs` (`L108–486`), `Dev04WorkflowPoliciesAndReportsTests.cs` (`L169–847`), `Dev09AuthorizationProvenanceTests.cs` (`L226`), `P2AP0SecurityRemediationTests.cs` (`L606`), `QualityManagerUiCompletionTests.cs` (`L455, 1504`), and `JsonStorageEngineAndMigrationTests.cs` (`L103–379`) cover single-version `v1.0` checklist behavior, `Finalized` report snapshot immutability, and Native JSON crash/integrity recovery. **None** test multi-version catalogue coexistence or in-flight audit non-drift when a `v2.0` checklist is activated.

---

## 2. Lifecycle & Data-Flow Diagram

```mermaid
flowchart TD
    A["1. Audit Creation (CreateAuditAsync)<br/>Status: Draft / Ready"] -->|"PROPOSED: Bind Audit.InstitutionalChecklistId<br/>to active checklist (immutable once bound)"| B["2. Scope & Evidence Collection<br/>AuditScopeSnapshot freezes ISO scope ONLY"]
    B --> C["3. Checklist Workspace & Assessment<br/>(GetAuditChecklistWorkspaceAsync)"]
    C -->|"CURRENT V1 BUG: Calls LoadActiveChecklistHeaderAsync()<br/>(global active checklist -> DRIFTS if v2.0 activates!)"| D["AuditChecklistAssessment (stores ChecklistId, Version)<br/>+ SlotObservation + EvidenceLink + FindingLink"]
    C -.->|"PROPOSED FIX: Resolve via Audit.InstitutionalChecklistId<br/>(or V1 legacy recovery chain)"| D
    D --> E["4. Report DraftPreview<br/>(BuildOfficialReportAsync / PreviewOfficialReportAsync)"]
    E -->|"Calls BuildReportAppendixAsync(auditId)"| C
    E --> F["5. Report Finalization (FinalizeOfficialReportAsync)<br/>Freezes ChecklistId, ChecklistVersion, SnapshotPayloadJson, SHA256"]
    F --> G["6. Audit Closure (TransitionAuditAsync -> Closed)<br/>& Historical Retrieval (AssembleReportAsync)"]
    G -->|"Finalized: Returns SnapshotPayloadJson<br/>(PROPOSED: Fail closed on JsonException, no live fallback)"| H["Immutable Historical Record"]
```

---

## 3. Design Comparison Matrix (Option A vs. Option B)

| Comparison Dimension | Option A: Audit-Bound Checklist Reference/Version | Option B: Audit-Bound Immutable JSON Snapshot |
|---|---|---|
| **1. Historical correctness** | **Complete**, provided `Audit.InstitutionalChecklistId` is immutable once bound AND `JsonIntegrityValidator` enforces strict immutability + delete-protection on any `Approved` or referenced `InstitutionalChecklist` and its child domains/questions/evidence/links. | **Complete**, even if catalog rows were later mutated or deleted in place. |
| **2. V1 backward compatibility** | **Seamless:** Additive nullable `Guid? InstitutionalChecklistId` on `Audit` deserializes cleanly from existing V1 `audits.json` under `SchemaVersion = "1.0.0"`. Legacy V1 audits with `null` resolve deterministically via Section 5. | Requires backfilling full JSON snapshot payloads for all existing in-flight V1 audits or maintaining a dual resolution path anyway. |
| **3. Native JSON persistence** | **Minimal impact:** Reuses existing `audits.json` and `institutional_*.json` collections; `FixupNavigations()` adds one FK lookup (`Audit.InstitutionalChecklist`). | Requires either a large `ChecklistSnapshotPayloadJson` string on every `Audit` in `audits.json` or a 53rd JSON collection (`audit_checklist_snapshots.json`) + manifest/validator/migration updates. |
| **4. Storage size & duplication** | **Zero catalog duplication:** `39` domains / `72` questions / `83` evidence items are stored once per catalogue version, not repeated per audit. | **High duplication:** Repeats ~13–39 domains, 31–72 questions, and 36–83 evidence items inside every single audit's JSON record. |
| **5. Complexity & maintenance** | **Low:** One nullable FK on `Audit`, one resolver helper in `InstitutionalChecklistService`, and immutability guards in `JsonIntegrityValidator` (already required by V2-02). | **Higher:** Snapshot serialization/deserialization, canonical hash verification, schema-sync between `AuditChecklistWorkspaceDto` and snapshot schema, and dual read paths for live vs. snapshot items. |
| **6. Report reproducibility** | `DraftPreview` reproduces deterministically from the bound immutable checklist version; `Finalized` reports remain frozen in `OfficialAuditReport.SnapshotPayloadJson` (fail-closed). | Same reproducibility, but redundant with `OfficialAuditReport.SnapshotPayloadJson` once finalized. |
| **7. Behaviour when a new catalogue version is published** | New audits bind to `v2.0`; open `v1.0` audits remain bound to `v1.0` with **zero drift** because `v1.0` stays stored and immutable even when `v1.0.IsActive` becomes `false`. | Same non-drift behaviour, at the cost of per-audit snapshot duplication. |
| **8. Behaviour when a checklist is revised after an audit starts** | Revisions **must** be published as a new `Version` (e.g., `v2.1`) rather than mutating an `Approved` checklist in place; in-flight audits stay on their bound version (`v2.0`). | Supports hypothetical in-place mutation of an active checklist, which is undesirable governance practice anyway. |
| **9. Migration of existing V1 records** | **Zero destructive migration:** Existing V1 `audits.json` records remain valid as-is (`InstitutionalChecklistId = null` resolved deterministically to `v1.0`, with optional non-breaking backfill). | Requires an explicit data-migration pass to synthesize snapshots for every existing V1 audit. |

---

## 4. Answers to Mandatory Design Questions

1. **At exactly which workflow event should checklist binding occur?**
   - **At `Audit` creation (`AuditService.CreateAuditAsync`)**, recording the active `InstitutionalChecklist.Id` at that moment on `Audit.InstitutionalChecklistId` (keeping `null` only if no institutional checklist exists in the store, e.g., bare unit-test fixtures).
   - *Fallback bind-once guard:* If an audit has `InstitutionalChecklistId == null` when `GetAuditChecklistWorkspaceAsync` or a checklist mutation is first invoked, bind it once (using the Section 5 recovery rule for legacy V1 audits, or the active checklist for new audits without assessments) and persist it.
2. **Can an audit change its checklist after binding?**
   - **No.** Once `Audit.InstitutionalChecklistId` is non-null, it **must be immutable** (enforced in both `AuditService`/`InstitutionalChecklistService` and `JsonIntegrityValidator`). Changing checklist version mid-audit would orphan `AuditChecklistAssessment.QuestionId` and `AuditChecklistEvidenceSlotObservation.RequiredEvidenceItemId` references.
3. **How should V1 audits with no direct checklist reference resolve their historic version?**
   - Using the deterministic 4-step resolution chain defined in Section 5 (`Audit.InstitutionalChecklistId` -> distinct `AuditChecklistAssessment.ChecklistId` -> `OfficialAuditReport.ChecklistId` -> preserved `v1.0` `ZU_OFFICIAL_INTERNAL_AUDIT_BOOK`). Never fall back to `LoadActiveChecklistHeaderAsync()` for an existing audit that lacks a binding.
4. **What happens if a checklist or one of its children is missing or inconsistent?**
   - **Fail closed.** Return an explicit integrity error (`InvalidOperationException` / `409 Conflict` or `500` storage integrity failure) rather than silently substituting the currently active checklist or returning an empty domain list.
5. **How should report preview and finalized report generation use the bound version?**
   - `BuildOfficialReportAsync` and `PreviewOfficialReportAsync` (`DraftPreview`) call `BuildReportAppendixAsync(auditId)`, which must resolve the audit's bound checklist.
   - `FinalizeOfficialReportAsync` records `ChecklistId` and `ChecklistVersion` from that bound appendix and freezes `SnapshotPayloadJson`.
   - Historical retrieval of a `Finalized` report returns `SnapshotPayloadJson` and **must fail closed** on `JsonException` (removing the silent fallback at `AuditReportService.cs:269–272`).
6. **Can existing `AuditChecklistAssessment.ChecklistId` provide a reliable legacy recovery source?**
   - **Yes, for assessed audits, with a documented boundary:** `UpdateQuestionAssessmentAsync` (`L382–383`) always writes `ChecklistId` and `ChecklistVersion`. For any V1 audit with `>= 1` assessment row, all rows should share one distinct `ChecklistId` (`v1.0`). However, unassessed V1 audits (zero rows in `AuditChecklistAssessments`, e.g., `Draft` or observation-only audits) have no assessment rows—hence the need for the `OfficialAuditReport.ChecklistId` and `v1.0` fallback steps in Section 5.
7. **What is the minimum change that prevents historical drift without duplicating unnecessary data?**
   - **Option A:** Add nullable `Guid? InstitutionalChecklistId` to `Audit` (`SchemaVersion = "1.0.0"`), replace `LoadActiveChecklistHeaderAsync()` in `GetAuditChecklistWorkspaceAsync` with audit-bound resolution, enforce `Approved`/referenced checklist immutability and delete-protection in `JsonIntegrityValidator`, and fail closed on corrupt `Finalized` report snapshots.
8. **What happens when a new checklist version is activated while older audits remain open?**
   - Activating `v2.0` sets `v2.0.IsActive = true` and `v1.0.IsActive = false`, **without** deleting or mutating `v1.0` rows. New audits created after activation bind to `v2.0`; all open `v1.0` audits continue reading, assessing, previewing, finalizing, and closing against `v1.0` with zero drift.

---

## 5. Recommended Minimum Architecture & Legacy V1 Compatibility Strategy

### 5.1 Minimal Model & Service Changes (Proposed Design)
1. **On `Audit` (`Entities.cs`):** Add `public Guid? InstitutionalChecklistId { get; set; }` (`[Column("institutional_checklist_id")]`) and navigation `InstitutionalChecklist? InstitutionalChecklist { get; set; }` (wired in `JsonIsoStateSnapshot.FixupNavigations()`). Keep `SchemaVersion = "1.0.0"` so existing `audits.json` files deserialize without migration errors.
2. **On `AuditService.CreateAuditAsync`:** When creating an audit, if an active `InstitutionalChecklist` exists, set `audit.InstitutionalChecklistId = activeChecklist.Id`.
3. **On `InstitutionalChecklistService`:** Replace `LoadActiveChecklistHeaderAsync()` inside `GetAuditChecklistWorkspaceAsync(Guid auditId)` with `ResolveChecklistForAuditAsync(Audit audit)`:
   - **Step 1:** If `audit.InstitutionalChecklistId.HasValue`, load that exact `InstitutionalChecklist` by `Id` (fail closed if missing).
   - **Step 2 (Legacy V1 Recovery):** Query distinct `ChecklistId` values in `AuditChecklistAssessments` for `audit.Id`:
     - If `> 1` distinct `ChecklistId`, fail closed (`HISTORICAL_CHECKLIST_CONFLICT`).
     - If `== 1`, load that `InstitutionalChecklist` (fail closed if missing).
   - **Step 3 (Legacy Report Recovery):** If `OfficialAuditReport` for `audit.Id` has `ChecklistId.HasValue`, load that `InstitutionalChecklist`.
   - **Step 4 (Legacy Unassessed V1 Audit):** Load the preserved `v1.0` checklist (`ChecklistCode == "ZU_OFFICIAL_INTERNAL_AUDIT_BOOK" && Version == "1.0"`). Only if the store has zero institutional checklists at all (e.g., isolated non-checklist test fixture), return `null` / `NotFound` as existing `L158` behaviour does.
   - Note: `GetActiveCatalogAsync(unitCode)` (`GET /api/v1/checklist/catalog`) and `GetHealthCenterRequirementsGuide` continue using `LoadActiveChecklistHeaderAsync()` because they display the *current* active catalogue, not a historical audit workspace.
4. **On `AuditReportService.AssembleReportAsync` (`L269–272`):** When `persistedReport.ReportStatus == "Finalized"`, throw an explicit storage/integrity exception if `SnapshotPayloadJson` is missing or throws `JsonException`—never fall through to live assembly.
5. **Preserving V1 Health Center Workflow:** V1 `HEALTH_CENTER` audits, `ROLE_HEALTH_CENTER_REP` guide, and Quality Officer governance remain 100% untouched.

---

## 6. Failure and Corruption Scenarios

| Scenario | Current Behaviour | Required Fail-Closed Behaviour |
|---|---|---|
| **Bound `Audit.InstitutionalChecklistId` points to missing checklist** | N/A (not bound yet) | Throw explicit integrity exception (`500`/`409`), never fall back to active checklist. |
| **Attempt to mutate/delete `Approved` or referenced `InstitutionalChecklist` (or its domains/questions/evidence)** | Allowed by `JsonIntegrityValidator` | Rejected at commit time by `JsonIntegrityValidator` (`JsonStorageConstraintException`). |
| **Attempt to change `Audit.InstitutionalChecklistId` after it is set** | N/A | Rejected at commit time by `JsonIntegrityValidator`. |
| **`AuditChecklistAssessment.ChecklistId` disagrees with `Audit.InstitutionalChecklistId` (or multiple `ChecklistId`s on one audit)** | Silently ignored by `L176–180` filter | Rejected by `JsonIntegrityValidator` at commit time and by `ResolveChecklistForAuditAsync` on read. |
| **Multiple `InstitutionalChecklists` have `IsActive == true` simultaneously** | `OrderByDescending(PublishedAtUtc).FirstOrDefaultAsync()` picks one non-deterministically if timestamps tie | Enforce at most one `IsActive == true` checklist in `JsonIntegrityValidator` (or per-scope active invariant). |
| **Corrupt `OfficialAuditReport.SnapshotPayloadJson` on a `Finalized` report** | Silently falls back to live assembly (`L269–272`) | Fail closed with explicit corruption exception. |

---

## 7. Required Invariants & Acceptance Criteria

1. **Single-Binding Immutability:** `Audit.InstitutionalChecklistId`, once non-null, cannot be changed or cleared.
2. **Assessment Consistency:** Every `AuditChecklistAssessment` for `AuditId` must have `ChecklistId == Audit.InstitutionalChecklistId` (when bound), and the `QuestionId` must belong to a domain whose `ChecklistId` matches.
3. **Catalogue Immutability & Delete Protection:** Any `InstitutionalChecklist` with `Status == "Approved"` or referenced by any `Audit`, `AuditChecklistAssessment`, or `OfficialAuditReport` is immutable (except controlled `IsActive` deactivation when superseding, if permitted by policy) and non-deletable along with all its domains, questions, required evidence items, and question-evidence links.
4. **Single Active Catalogue Guard:** At most one `InstitutionalChecklist` may have `IsActive == true` at any commit.
5. **Schema Backward Compatibility:** Existing V1 `audits.json` records lacking `InstitutionalChecklistId` load cleanly under `SchemaVersion = "1.0.0"` and resolve deterministically to `v1.0`.

---

## 8. Proposed Tests (Not Executed)

*Note: Zero tests were modified or executed in this read-only design task. The following tests are proposed for implementation in `V2-02`:*

1. **`AuditBinding_InFlightV1Audit_DoesNotDrift_WhenV2ChecklistActivated`:** Create/assess a `v1.0` audit, activate `v2.0` (`v1.0.IsActive = false`, `v2.0.IsActive = true`), verify `GetAuditChecklistWorkspaceAsync` and `BuildOfficialReportAsync` (`DraftPreview`) for the `v1.0` audit still return `v1.0` (`13/31/36`), while a new audit binds to `v2.0` (`39/72/83`).
2. **`LegacyV1Recovery_AuditWithoutDirectChecklistId_ResolvesViaAssessmentOrV1Fallback`:** Load a V1 `audits.json` fixture omitting `InstitutionalChecklistId` (both with and without `AuditChecklistAssessment` rows) under `SchemaVersion = "1.0.0"`, and verify deterministic `v1.0` resolution.
3. **`JsonIntegrityValidator_BlocksRebinding_CrossChecklistAssessment_AndApprovedCatalogMutation`:** Verify `JsonIntegrityValidator` rejects changing `Audit.InstitutionalChecklistId`, inserting an assessment with a mismatched `ChecklistId`, deleting a referenced `v1.0` checklist/question/evidence item, or having two `IsActive == true` checklists.
4. **`FinalizedReport_CorruptSnapshotPayload_FailsClosed`:** Corrupt `SnapshotPayloadJson` on a `Finalized` `OfficialAuditReport` and verify `AssembleReportAsync` throws rather than silently re-assembling.

---

## 9. Risks & Open Decisions

1. **Draft Audit Pre-Execution Re-Binding (Open Decision):** If an audit is created in `"Draft"` under `v1.0` and `v2.0` is published before any assessments/observations/links exist, should the Quality Manager be allowed to explicitly re-bind a `"Draft"` audit before work starts, or should binding remain strictly immutable from creation? *(Default recommendation: immutable from creation for simplicity and auditability.)*
2. **Multiple `IsActive` Checklists Policy:** Confirm whether V2 ever needs more than one `IsActive` checklist concurrently (e.g., per entity) or strictly one active institutional catalogue version globally. *(Current `InstitutionalChecklist` model supports one global active book containing `Shared` + `UnitSpecific` domains.)*
3. **Frontend `AuditReportModal.tsx` Dual Fetch (`L85–112`):** `AuditReportModal` currently fetches both `fetchOfficialAuditReport` and `fetchAuditChecklistWorkspace`. Once `GetAuditChecklistWorkspaceAsync` resolves the audit-bound checklist, both calls will agree on the same `ChecklistId` for `DraftPreview` audits.

---

## 10. Final Recommendation

Adopt **Option A (Audit-Bound Checklist Reference/Version)** as the minimum safe design:

1. Add nullable `InstitutionalChecklistId` (`Guid?`) to `Audit` (`SchemaVersion = "1.0.0"`).
2. Bind at `Audit` creation (`CreateAuditAsync`) with deterministic legacy V1 recovery (`AuditChecklistAssessment.ChecklistId` -> `OfficialAuditReport.ChecklistId` -> preserved `v1.0`).
3. Replace global `LoadActiveChecklistHeaderAsync()` in `GetAuditChecklistWorkspaceAsync` with audit-bound resolution.
4. Enforce checklist immutability, delete protection, and single-binding invariants in `JsonIntegrityValidator`.
5. Remove the silent `JsonException` fallback for `Finalized` `OfficialAuditReport` snapshots.

This prevents historical drift across catalogue versions, preserves 100% of V1 audit history and `HEALTH_CENTER` workflows, introduces zero data duplication, and avoids unnecessary schema or snapshot-table expansion.
