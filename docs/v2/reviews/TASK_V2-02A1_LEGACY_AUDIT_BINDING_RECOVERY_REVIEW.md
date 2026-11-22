# TASK V2-02A.1 — Legacy Audit Binding Recovery & Edge-Case Review

- **Task ID:** `TASK V2-02A.1`
- **Repository:** `mohammad2004-ai/ISO-Project`
- **Branch:** `v2/planning`
- **Previous Design Reviewed:** [`TASK V2-02A`](file:///c:/Users/moham/Desktop/ISO%20Frontend/docs/v2/reviews/TASK_V2-02A_AUDIT_CHECKLIST_BINDING_DESIGN.md)
- **Mode:** Strict Read-Only Forensic Review (Zero code, tests, schemas, migrations, seeds, JSON, or config modified; zero database operations; zero tests executed)
- **Date:** 2026-11-22

---

## 1. Executive Summary

Independent forensic testing of the `TASK V2-02A` Option A design (`Audit.InstitutionalChecklistId` plus its 4-step legacy recovery chain) against repository source code, fixtures, and tests confirms that **Option A remains viable without per-audit JSON snapshots, ONLY IF three critical gaps in the initial `TASK V2-02A` recovery chain are corrected**:

1. **Gap 1 — Unchecked Non-Assessment Checklist Artifacts:** `TASK V2-02A`'s 4-step recovery chain inspects `AuditChecklistAssessment.ChecklistId` and `OfficialAuditReport.ChecklistId`, but **ignores** `AuditChecklistEvidenceSlotObservation`, `AuditChecklistEvidenceLink`, `AuditChecklistFindingLink`, and `AuditFinding.ChecklistQuestionId`. Repository tests prove an audit can hold `AuditChecklistFindingLink` with zero assessments (`Dev08OperationalReadinessGateTests.cs:86–138`), and write paths allow observations/links/findings without assessments. Every artifact's item/question traces through `Domain.ChecklistId` and **must** participate in recovery and conflict detection.
2. **Gap 2 — Unassessed V1 Fallback Breaks Once `v2.0` Exists:** `InstitutionalChecklistCatalogSeed` does not set a historical `PublishedAtUtc` (it defaults to `DateTime.UtcNow` on seed initialization, `InstitutionalChecklistEntities.cs:56, 59`). Consequently, `Audit.CreatedAtUtc` vs. `PublishedAtUtc` **cannot** prove which catalogue an unassessed audit used once `>= 2` checklists exist. An unconditional fallback to `v1.0` is only provably safe **when `v1.0` is the sole checklist in the store** (or via a **one-time reviewed backfill executed before/atomically with `v2.0` import**). In a multi-catalogue store, an unbound audit with zero checklist artifacts must **fail closed / require manual review**, never guess.
3. **Gap 3 — Cross-Version Write & Validator Holes:** Four write methods in `InstitutionalChecklistService.cs` (`UpdateEvidenceSlotObservationAsync`, `LinkEvidenceToSlotAsync`, `CreateFindingForQuestionAsync`, `LinkExistingFindingToQuestionAsync`) do **not** verify `domain.ChecklistId == boundChecklist.Id` before mutating, and `JsonIntegrityValidator.cs` lacks cross-entity `ChecklistId` consistency checks (`Assessment.Question.Domain.ChecklistId == Assessment.ChecklistId`, `OfficialAuditReport.ChecklistId` FK/immutability).

---

## 2. Repository Baseline and Safety Verification

Verified prior to analysis:
- **Branch:** `v2/planning` tracking `origin/v2/planning`
- **Starting `HEAD`:** `07b6db53076120152593d9cd2f01827615624971`
- **Working Tree:** Clean
- **`main` & `origin/main`:** Untouched at `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Operations Performed:** Strictly read-only inspection; zero code/test/schema/JSON/DB changes; zero tests executed.

---

## 3. Verified Audit Lifecycle and Checklist Data-Flow

### 3.1 Audit Creation, Idempotency & Update/Delete (`AuditService.cs`, `AuditsController.cs`)
- **Creation (`AuditService.CreateAuditAsync`, `Services/AuditService.cs:139–333`):**
  - Enforces `ROLE_QUALITY_MANAGER` and `HEALTH_CENTER` pilot unit (`L150–154`).
  - Sets `CurrentStatus = request.LeadAuditorUserId.HasValue ? "Ready" : "Draft"` (`L236, L245`) and logs `WorkflowTransition` (`FromStatus = "None"`, `ToStatus = initialStatus`, `L277–278`).
  - **Idempotency (`L189–212, L292–325`; `Controllers/AuditsController.cs:93–96`):** Derives `idempotencyKey` from `request.IdempotencyKey` / `Idempotency-Key` header or deterministic fallback `CREATE_AUDIT_{UnitId}_{StandardId}_{Start:yyyyMMdd}_{End:yyyyMMdd}`. Replays query `WorkflowTransitions` (`L194–203`), validate payload match (`ValidatePayloadMatch`, `L363–420`), and return the existing `Audit` (`isReplay: true`, `L211, L324`). Concurrent `23505` (`uq_transition_idempotency`) is caught and re-queried (`L292–325`).
- **Update / Delete Paths:** No `UpdateAudit` or `DeleteAudit` endpoint or service method exists in `AuditsController.cs` or `AuditService.cs`. `PATCH /api/v1/audits/{id}/lead-auditor` (`AuditsController.cs:285`) throws `LEAD_AUDITOR_ASSIGNMENT_RETIRED` (`AuditService.cs:341–343`). `JsonIntegrityValidator` has no explicit `Audit` delete guard, relying on FK checks if child rows remain.
- **Scope Ratification (`AuditService.RatifyAuditScopeAsync`, `L2006–2053`; `EnsureFrozenScopeSnapshotAsync`, `L2055–2204`):** Freezes **only** normative ISO scope (`IsoStandard`, `IsoRequirements`, `CatalogRatifications`, `AuditScopeClassifications`, `AuditScopeExemption`). Contains zero institutional checklist data.

### 3.2 Evaluation of Binding at Creation (`CreateAuditAsync`)
- **Earliest reliable binding event:** `AuditService.CreateAuditAsync` is the earliest deterministic event. Because idempotent replays return the already-persisted `Audit` (`L211, L324`), binding at creation is naturally idempotent.
- **Edge-case evaluation:**
  - *No institutional checklist exists* (e.g., bare unit-test fixture): `Audit.InstitutionalChecklistId` remains `null` at creation; `GetAuditChecklistWorkspaceAsync` fails closed if checklist work is attempted without any checklist.
  - *Selected unit has no unit-specific domains:* `InstitutionalChecklist` represents the entire book (`Shared` + `UnitSpecific` domains); binding at creation still binds the book version, while `LoadApplicableDomainsAsync` (`L1113–1124`) projects `Shared` domains.
  - *Created as `Draft` and remains `Draft` while `v2.0` is activated:* Binding at `CreateAuditAsync` keeps the `Draft` audit on the catalogue active when it was created (`v1.0`), preventing silent drift if evidence/findings are attached before assessment. (If a user wants `v2.0` for an unstarted `Draft`, creating a new audit is safer than mutating `InstitutionalChecklistId`.)

### 3.3 Checklist Workspace & Write Paths (`InstitutionalChecklistService.cs`)
- **Read path (`GetAuditChecklistWorkspaceAsync`, `L154–340`):** Calls global `LoadActiveChecklistHeaderAsync()` (`L158, L1097–1111`), loads domains for `checklist.Id` (`L159`), and filters `AuditChecklistAssessments` (`a.ChecklistId == checklist.Id`, `L176–180`), `AuditChecklistEvidenceSlotObservations` (`evItemIds.Contains`, `L183–187`), `AuditChecklistEvidenceLinks` (`evItemIds.Contains`, `L189–197`), and `AuditChecklistFindingLinks` (`questionIds.Contains`, `L207–210`), plus `AuditFindings` by `f.AuditId == auditId` (`L199–205`, matched via `f.ChecklistQuestionId` in `BuildFindingsByQuestionLookup`, `L1315–1321`).
  - **Confirmed Risk:** If an audit has `v1.0` observations/links/findings and `v2.0` becomes active, `GetAuditChecklistWorkspaceAsync` **silently hides** all `v1.0` items because their IDs are absent from `v2.0`'s `questionIds`/`evItemIds`.
- **Write paths:**
  - `UpdateQuestionAssessmentAsync` (`L342–408`) writes `ChecklistId = question.Domain.ChecklistId` and `ChecklistVersion = question.Domain.Checklist.Version` (`L382–383`), but does not check against an audit-bound `ChecklistId`.
  - `UpdateEvidenceSlotObservationAsync` (`L410–466`), `LinkEvidenceToSlotAsync` (`L468–569`), `CreateFindingForQuestionAsync` (`L588–665`), and `LinkExistingFindingToQuestionAsync` (`L667–726`) **do not check `domain.ChecklistId` at all** before writing. Specifically, `CreateFindingForQuestionAsync` and `LinkExistingFindingToQuestionAsync` do not call `GetAuditChecklistWorkspaceAsync` afterward, allowing cross-version `AuditChecklistFindingLink` and `AuditFinding.ChecklistQuestionId` writes if invoked with a foreign `QuestionId`.

---

## 4. Historical V1 Audit Inventory & Recovery Source Analysis

### 4.1 Repository Evidence Inventory (Distinguishing Fixtures, Code Paths & Hypotheticals)
Inspection of `scripts/init_schema_and_seed.sql` (L235–279, zero audits seeded), `InMemoryIsoDbContext.cs` (L83–106, seeds 1 checklist, zero audits), and `backend/ZU.IsoSystem.Api.Tests/` confirms:

| # | Historical Audit State | Evidence Classification | Repository Source Citation |
|---|---|---|---|
| 1 | Audit with `>= 1` assessments | **Confirmed fixture/test** | `Dev07OfficialChecklistTests.cs:175–187, 563–564`; `Dev07PostgreSqlChecklistIntegrationTests.cs:151–158` |
| 2 | Audit with no assessments | **Confirmed fixture/test** | `TestWebApplicationFactory.cs:231–255`; `Dev07OfficialChecklistTests.cs:152–162` (`AssessedCount == 0`) |
| 3 | Audit with evidence observations only | **Implied by code paths** | `UpdateEvidenceSlotObservationAsync` (`L410–466`) is independent, though tests combine it with links/findings (`Dev07OfficialChecklistTests.cs:244–269`) |
| 4 | Audit with evidence links only | **Implied by code paths** | `LinkEvidenceToSlotAsync` (`L468–569`) is independent, though tests call it after observation (`Dev07OfficialChecklistTests.cs:244–252`) |
| 5 | Audit with finding links only | **Confirmed fixture/test** | `Dev08OperationalReadinessGateTests.cs:86–138` (`LinkExistingFindingToQuestionAsync` at L128, 1 `AuditChecklistFindingLink`, 0 assessments/observations/links) |
| 6 | Audit with a draft report | **Confirmed fixture/test** | Ephemeral: `Dev04WorkflowPoliciesAndReportsTests.cs:577–578`; Persisted `DraftPreview` row in tests: `P2AP0PostgreSqlSecurityTests.cs:280–301`, `P2BSubmissionWorkflowTests.cs:217–223` |
| 7 | Audit with a finalized report | **Confirmed (with snapshot+ChecklistId) / Implied (without)** | With `SnapshotPayloadJson` & `ChecklistId`: `Dev07OfficialChecklistTests.cs:430, 458`, `AuditReportService.cs:169, 182`. Without snapshot/`ChecklistId`: **Implied by code paths only** (`AuditReportService.cs:256–272`, nullable `ChecklistId`) |
| 8 | Audit with conflicting checklist references | **Hypothetical edge case** | No fixture/test creates conflicting `ChecklistId`s (only 1 checklist seeded in `InMemoryIsoStore`) |
| 9 | Audit with incomplete/missing catalogue records | **Partially confirmed (scoping) / Hypothetical (missing FKs)** | Scoping: `HealthCenterRequirementsGuideTests.cs:67–80`; Missing FKs rejected by `JsonIntegrityValidator.cs:912–952` (`23503`) |

### 4.2 Recovery Source Consistency Findings
1. **Assessments:** `AuditChecklistAssessment` rows for one audit **must** share a single `ChecklistId`, match `Checklist.Version`, and reference `QuestionId` whose `Question.Domain.ChecklistId == Assessment.ChecklistId`. (`JsonIntegrityValidator` currently checks `ChecklistId` and `QuestionId` existence at `L932–936`, not cross-consistency.)
2. **Observations, Evidence Links & Finding Links:** None store `ChecklistId`, yet every `RequiredEvidenceItemId` resolves deterministically via `InstitutionalRequiredEvidenceItem.DomainId -> InstitutionalAuditDomain.ChecklistId`, and every `QuestionId` / `AuditFinding.ChecklistQuestionId` resolves via `InstitutionalChecklistQuestion.DomainId -> InstitutionalAuditDomain.ChecklistId`. All derived `ChecklistId`s **must** agree with each other and with assessments/audit binding.
3. **Draft vs. Finalized Reports:** In live runtime (`AuditReportService.cs:153, 248–251, 819`), `DraftPreview` is never persisted to `OfficialAuditReports`. Even if a `DraftPreview` row exists in a test/seeded store (`P2AP0PostgreSqlSecurityTests.cs:280`), it is **not** an authoritative historical binding and must not override `Audit.InstitutionalChecklistId` or checklist artifacts. For `Finalized` reports, `SnapshotPayloadJson` is authoritative, and `OfficialAuditReport.ChecklistId` / `ChecklistVersion` must match `SnapshotPayloadJson.ChecklistAppendix` (currently unchecked by `JsonIntegrityValidator.cs:769–790, 1308–1324`).
4. **Disagreements:** Conflicting `ChecklistId`s across any source must **never** be silently resolved; they must `FAIL_CLOSED` / `MANUAL_REVIEW_REQUIRED`.

---

## 5. Unassessed and Incomplete Audit Analysis

**Can `Audit.CreatedAtUtc` + `PublishedAtUtc` prove which catalogue an unassessed, unreported audit used?**
- **No (Confirmed Fact):** `InstitutionalChecklistCatalogSeed.CreateOfficialChecklist()` (`Data/InstitutionalChecklistCatalogSeed.cs:18–30`) does not assign a historical `PublishedAtUtc`; it uses the property initializer `DateTime.UtcNow` (`InstitutionalChecklistEntities.cs:56, 59`). If a store is initialized or migrated after an audit was created, `v1.0.PublishedAtUtc` can be *later* than `Audit.CreatedAtUtc`. Timestamp comparison is therefore **non-authoritative**.

**Safe Recovery Rule vs. One-Time Backfill:**
- **Case 1 (Single-Catalogue V1 Store — `InstitutionalChecklists.Count == 1` and only `ZU_OFFICIAL_INTERNAL_AUDIT_BOOK` `v1.0` exists):** Because V1 only ever supported one institutional book (`v1.0`, `HEALTH_CENTER`), an unassessed audit with `InstitutionalChecklistId == null` can be safely resolved via **`RESOLVE_WITH_VERIFIED_LEGACY_RULE`** to `v1.0`.
- **Case 2 (Multi-Catalogue Store — `>= 2` checklists exist, e.g., after `v2.0` import):** An audit with `InstitutionalChecklistId == null` and zero checklist artifacts/finalized report **cannot** be proved from `CreatedAtUtc` alone. Therefore:
  1. A **one-time reviewed backfill** must run *before* (or atomically with) `v2.0` activation to persist `Audit.InstitutionalChecklistId = v1.0.Id` on all existing V1 audits while only `v1.0` exists.
  2. Any unbackfilled, unbound audit with zero artifacts encountered in a multi-catalogue store must **`FAIL_CLOSED` / `MANUAL_REVIEW_REQUIRED`** rather than guessing `v1.0` or `LoadActiveChecklistHeaderAsync()`.

---

## 6. Recovery Decision Matrix

| Audit Condition | Available References | Safe Recovery Outcome | Required Action |
|---|---|---|---|
| **1. Direct audit binding exists** | `Audit.InstitutionalChecklistId` (non-null) | `RESOLVE` | Verify checklist exists & all present artifacts/finalized report agree; otherwise `FAIL_CLOSED`. |
| **2. Assessments agree** | `Audit.InstitutionalChecklistId == null`; all `AuditChecklistAssessments` share 1 `ChecklistId` | `RESOLVE` | Verify all `QuestionId`s, observations, links, findings, and finalized report (if any) trace to that same `ChecklistId`; otherwise `FAIL_CLOSED`. |
| **3. Assessments disagree** | Multiple distinct `ChecklistId`s in `AuditChecklistAssessments` (or `Question.Domain.ChecklistId != Assessment.ChecklistId`) | `FAIL_CLOSED` (`MANUAL_REVIEW_REQUIRED`) | Reject workspace/report generation; surface `CHECKLIST_BINDING_CONFLICT` with conflicting IDs. |
| **4. No assessments; draft report reference exists** | Ephemeral `DraftPreview` or persisted `DraftPreview` row with `ChecklistId` | `RESOLVE_WITH_VERIFIED_LEGACY_RULE` *(if single-checklist store)* / `MANUAL_REVIEW_REQUIRED` *(if multi-checklist store & no other artifacts)* | Do **not** treat `DraftPreview.ChecklistId` as authoritative binding; trace observations/links/findings first, else apply unassessed rule (Section 5). |
| **5. No assessments; finalized report exists** | `OfficialAuditReport` (`Finalized`) with `SnapshotPayloadJson` and/or `ChecklistId` | `RESOLVE` *(if valid snapshot)* / `FAIL_CLOSED` *(if snapshot missing/corrupt)* | Historical read returns `SnapshotPayloadJson` directly; verify `Report.ChecklistId` matches `SnapshotPayloadJson.ChecklistAppendix.ChecklistId`. Never rebuild corrupt/missing finalized snapshot from live data. |
| **6. No assessments, no artifacts, no report** | Only `Audit` + `InstitutionalChecklists` timestamps | `RESOLVE_WITH_VERIFIED_LEGACY_RULE` *(sole `v1.0` store)* / `FAIL_CLOSED` (`MANUAL_REVIEW_REQUIRED`) *(multi-checklist store)* | Apply `v1.0` only when `v1.0` is the sole checklist (or via pre-`v2.0` backfill). In multi-checklist store, fail closed. |
| **7. Evidence observations only** | `AuditChecklistEvidenceSlotObservation.RequiredEvidenceItemId` | `RESOLVE` | Trace `RequiredEvidenceItem -> Domain.ChecklistId`; if single distinct ID & no conflict, resolve to it; if multiple/missing, `FAIL_CLOSED`. |
| **8. Evidence links only** | `AuditChecklistEvidenceLink.RequiredEvidenceItemId` | `RESOLVE` | Trace `RequiredEvidenceItem -> Domain.ChecklistId`; if single distinct ID & no conflict, resolve to it; if multiple/missing, `FAIL_CLOSED`. |
| **9. Finding links only** | `AuditChecklistFindingLink.QuestionId` / `AuditFinding.ChecklistQuestionId` | `RESOLVE` | Trace `Question -> Domain.ChecklistId`; if single distinct ID & no conflict, resolve to it; if multiple/missing, `FAIL_CLOSED`. |
| **10. Missing or inconsistent catalogue child** | Referenced `ChecklistId`, `Domain`, `Question`, or `RequiredEvidenceItem` missing or cross-checklist | `FAIL_CLOSED` | Never substitute `LoadActiveChecklistHeaderAsync()` or return partial domains; throw explicit integrity error. |

---

## 7. Cross-Entity Consistency Invariants

1. **Single-Binding Immutability:** `Audit.InstitutionalChecklistId`, once non-null, cannot be modified or cleared.
2. **Unified Audit-Checklist Closure:** For any `AuditId`, the set of `ChecklistId`s derived from:
   - `Audit.InstitutionalChecklistId` (if set),
   - `AuditChecklistAssessment.ChecklistId` and `Assessment.Question.Domain.ChecklistId`,
   - `AuditChecklistEvidenceSlotObservation.RequiredEvidenceItem.Domain.ChecklistId`,
   - `AuditChecklistEvidenceLink.RequiredEvidenceItem.Domain.ChecklistId`,
   - `AuditChecklistFindingLink.Question.Domain.ChecklistId` and `AuditFinding.ChecklistQuestion.Domain.ChecklistId`, and
   - `OfficialAuditReport.ChecklistId` (when `Finalized`)
   must have cardinality `<= 1` (all non-null sources must agree on the **exact same** `ChecklistId`).
3. **Write-Time Boundary Enforcement:** Every checklist mutation (`UpdateQuestionAssessmentAsync`, `UpdateEvidenceSlotObservationAsync`, `LinkEvidenceToSlotAsync`, `CreateFindingForQuestionAsync`, `LinkExistingFindingToQuestionAsync`) must resolve the audit's bound checklist and reject any item/question whose `Domain.ChecklistId != boundChecklist.Id`.
4. **Catalogue Immutability & Delete Protection:** Any `InstitutionalChecklist` that is `Approved` or referenced by any `Audit`, `AuditChecklistAssessment`, or `OfficialAuditReport` (plus its domains, questions, evidence items, and links) cannot be mutated or deleted.

---

## 8. Draft and Finalized Report Recovery Behavior

1. **When persisted:** `OfficialAuditReport` is only persisted inside `FinalizeOfficialReportAsync` (`AuditReportService.cs:153`). `BuildOfficialReportAsync` / `PreviewOfficialReportAsync` (`L71–75`) generate ephemeral `"DraftPreview"` DTOs without writing rows.
2. **Draft regeneration & staleness:** A `DraftPreview` report is regenerated on demand via `AssembleReportAsync`. Currently, it calls `BuildReportAppendixAsync(auditId)` -> `GetAuditChecklistWorkspaceAsync(auditId)` -> `LoadActiveChecklistHeaderAsync()`, which **would** become stale/drifted if `v2.0` activates while an audit is open. Under Option A, `BuildReportAppendixAsync` resolves the audit's bound checklist, eliminating draft drift.
3. **Finalized metadata vs. frozen payload:** `FinalizeOfficialReportAsync` (`L169–182`) persists `ChecklistId`, `ChecklistVersion`, `ContentSha256`, and `SnapshotPayloadJson` from the same `OfficialAuditReportDto`.
4. **Corrupt vs. missing finalized snapshot:**
   - *Corrupt `SnapshotPayloadJson` (`JsonException` at `L269–272`):* **Must `FAIL_CLOSED`** with an explicit corruption error—never fall through to live assembly.
   - *Legacy finalized report without usable `SnapshotPayloadJson` (`IsNullOrWhiteSpace`):* **Must `FAIL_CLOSED` / `MANUAL_REVIEW_REQUIRED`**; never silently rebuild a finalized report from live mutable data without explicit historical authority.

---

## 9. Recommended Minimum Legacy Recovery Algorithm

Given `Audit audit`:
1. Collect all referenced `ChecklistId`s from:
   - `audit.InstitutionalChecklistId` (if non-null)
   - `AuditChecklistAssessments` (`ChecklistId`, plus `Question.Domain.ChecklistId`, verifying `Assessment.ChecklistVersion == Checklist.Version`)
   - `AuditChecklistEvidenceSlotObservations` (`RequiredEvidenceItem.Domain.ChecklistId`)
   - `AuditChecklistEvidenceLinks` (`RequiredEvidenceItem.Domain.ChecklistId`)
   - `AuditChecklistFindingLinks` & `AuditFindings` with `ChecklistQuestionId != null` (`Question.Domain.ChecklistId`)
   - `OfficialAuditReports` where `ReportStatus == "Finalized"` (`ChecklistId`)
2. If any referenced `Checklist`, `Domain`, `Question`, or `RequiredEvidenceItem` is missing -> **`FAIL_CLOSED`** (`CHECKLIST_CHILD_MISSING`).
3. If the distinct non-null `ChecklistId` set has size `> 1` -> **`FAIL_CLOSED`** (`CHECKLIST_BINDING_CONFLICT`).
4. If size `== 1` -> **`RESOLVE`** to that single `InstitutionalChecklist`.
5. If size `== 0` (unbound, unassessed, no observations/links/findings, no finalized report):
   - If `InstitutionalChecklists` contains **only** the preserved `v1.0` checklist (`ZU_OFFICIAL_INTERNAL_AUDIT_BOOK`, `1.0`) -> **`RESOLVE_WITH_VERIFIED_LEGACY_RULE`** to `v1.0`.
   - If `InstitutionalChecklists.Count == 0` -> return `null` (no institutional catalogue exists in fixture).
   - If `InstitutionalChecklists.Count >= 2` -> **`FAIL_CLOSED`** (`LEGACY_AUDIT_UNBOUND_IN_MULTI_CATALOGUE_STORE` / `MANUAL_REVIEW_REQUIRED`).
6. Execute a **one-time reviewed backfill** setting `Audit.InstitutionalChecklistId = v1.0.Id` on all pre-existing V1 audits **before** importing `v2.0`.

---

## 10. Required Data Validation and Failure Codes

Recommended validation rules in `JsonIntegrityValidator.cs` and service guards:
- `AUDIT_CHECKLIST_BINDING_IMMUTABLE`: Reject changing/clearing non-null `Audit.InstitutionalChecklistId`.
- `AUDIT_CHECKLIST_FK_MISSING`: Validate `Audit.InstitutionalChecklistId` and `OfficialAuditReport.ChecklistId` against `InstitutionalChecklists`.
- `CHECKLIST_CROSS_VERSION_ARTIFACT`: Reject any `AuditChecklistAssessment`, `SlotObservation`, `EvidenceLink`, or `FindingLink` whose item/question `Domain.ChecklistId` disagrees with `Audit.InstitutionalChecklistId` (or `Assessment.ChecklistId`).
- `CHECKLIST_VERSION_MISMATCH`: Reject `AuditChecklistAssessment.ChecklistVersion != Checklist.Version`.
- `CATALOGUE_IMMUTABLE_OR_REFERENCED`: Reject update/delete on `Approved` or audit-referenced `InstitutionalChecklist` and its children.
- `FINALIZED_REPORT_SNAPSHOT_CORRUPT` / `FINALIZED_REPORT_SNAPSHOT_MISSING`: Fail closed in `AuditReportService.AssembleReportAsync` instead of falling back to live assembly.
- `LEGACY_AUDIT_UNBOUND_IN_MULTI_CATALOGUE_STORE`: Fail closed when an unbound zero-artifact audit is read in a `>= 2`-catalogue store.

---

## 11. Proposed Tests (NOT EXECUTED)

*Zero tests were modified or executed in this read-only review. Proposed test matrix for `V2-02`:*

1. `CreateAudit_IdempotentReplay_PreservesInitialChecklistBinding_EvenAfterV2Activation`
2. `LegacyRecovery_FindingLinksOnlyAudit_ResolvesChecklistViaQuestionDomain` *(covers `Dev08` finding-link-only pattern)*
3. `LegacyRecovery_EvidenceObservationsOnly_AndLinksOnly_ResolveViaItemDomain`
4. `LegacyRecovery_ConflictingAssessmentAndObservationChecklists_FailsClosed`
5. `LegacyRecovery_UnboundZeroArtifactAudit_ResolvesInSingleV1Store_FailsClosedInMultiCatalogueStore`
6. `WriteGuards_RejectCrossVersionObservation_EvidenceLink_AndFindingLink`
7. `FinalizedReport_MissingOrCorruptSnapshotPayload_FailsClosed_NeverRebuildsLive`
8. `JsonIntegrityValidator_EnforcesChecklistBindingImmutability_AndCrossEntityClosure`

---

## 12. Open Decisions and Unresolved Evidence Gaps

1. **Draft Audit Re-Binding Policy:** Confirm whether an unassessed `"Draft"` audit created just before a new catalogue activation should stay bound to its creation-time catalogue (recommended) or support an explicit pre-work re-bind action.
2. **Pre-`v2.0` Backfill Gate:** Confirm that any existing production/pilot V1 `audits.json` state will undergo the one-time `v1.0` backfill step prior to `v2.0` activation.
3. **Multiple `IsActive` Checklists:** Confirm that `InstitutionalChecklists` will maintain at most one `IsActive == true` catalogue globally (current assumption).

---

## 13. Final Verdict

**Verdict: `OPTION A CONDITIONALLY SAFE — REQUIRES REVISED RECOVERY CHAIN, PRE-V2 BACKFILL & CROSS-ENTITY WRITE/VALIDATOR GUARDS`**

Option A (`Audit.InstitutionalChecklistId`) remains the minimum safe design without per-audit JSON snapshots, **provided** implementation incorporates:
1. Binding at `AuditService.CreateAuditAsync` (idempotent, immutable once bound),
2. Full-artifact recovery (assessments + observations + evidence links + finding links + finalized reports) with strict fail-closed conflict detection,
3. One-time pre-`v2.0` backfill for zero-artifact V1 audits (failing closed if unbound in a multi-catalogue store),
4. Cross-version write guards in `InstitutionalChecklistService` and `JsonIntegrityValidator`, and
5. Fail-closed `Finalized` report snapshot deserialization.
