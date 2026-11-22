# TASK V2-01 — Institutional Catalogue Integration: Forensic Architecture Review & Implementation Plan

- **Task ID:** `TASK V2-01`
- **Repository:** `mohammad2004-ai/ISO-Project`
- **Branch:** `v2/planning`
- **Task Type:** Read-Only Forensic Architecture Review & Implementation Plan (Zero application/schema modifications performed)
- **Authoritative Source Inspected:** [`docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json`](file:///c:/Users/moham/Desktop/ISO%20Frontend/docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json)
- **Review Date:** 2026-11-22
- **Final Verdict:** **`READY WITH CONDITIONS`** *(see Section 15)*

---

## 1. Executive Summary

The ZU-ISO-System V1 codebase already possesses a well-structured relational/JSON institutional checklist domain model (`InstitutionalChecklist`, `InstitutionalAuditDomain`, `InstitutionalChecklistQuestion`, `InstitutionalRequiredEvidenceItem`, `InstitutionalQuestionRequiredEvidence`) that is **explicitly separated** from normative ISO tables (`IsoStandard`, `IsoClause`, `IsoRequirement`). The existing V1 seed (`13` domains, `31` questions, `36` evidence items) matches the `Common + HEALTH_CENTER` subset of the selected 10-page university catalogue (`كتاب تعليمات التدقيق الداخلي وفق ISO 21001:2025`, SHA-256 `b73978afe0f628514d2b316042f621103305422bf61b36775b83c636433294a3`).

However, forensic inspection reveals **critical architectural and data-integrity blockers** that must be resolved before importing the full 39-domain / 72-question / 83-evidence V2 catalogue or enabling non-college V2 entities:

1. **Pervasive `HEALTH_CENTER` Hardcoding (`P0`):** Backend checklist mutations (`InstitutionalChecklistService.EnsureEditablePilotAuditAsync`, `LinkEvidenceToSlotAsync`), submission workflows (`SubmissionService`), unit-rep governance (`HealthCenterRepSection`, `/api/v1/health-center-rep*`), and frontend audit/report/standards UI gates (`App.tsx`, `QualityManagerAuditList.tsx`, `AuditChecklistModal.tsx`, `AuditScopeModal.tsx`, `AuditReportModal.tsx`, `StandardsCatalogView.tsx`) are hardcoded to `"HEALTH_CENTER"`.
2. **All-to-All Question/Evidence Seeding & Missing Multi-Entity Seed (`P0`):** `InstitutionalChecklistCatalogSeed` only seeds `A01`–`A09` + `H01`–`H04`, uses a Cartesian domain join in `CreateQuestionRequiredEvidenceLinks` (`Guid.NewGuid()` non-deterministic link IDs), hardcodes `(13 / 31 / 36)` in checklist titles, and is only invoked by `FileSystemJsonStore` when both `InstitutionalChecklists` and `InstitutionalAuditDomains` are completely empty.
3. **Missing Catalogue Snapshot & Composite Uniqueness Enforcement in Native JSON (`P0`/`P1`):** Unlike `OfficialAuditReport` (which freezes `SnapshotPayloadJson` on `Finalized`) and `AuditScopeSnapshot` (for normative `IsoStandard`), `AuditChecklistAssessment` and `AuditChecklistEvidenceSlotObservation` reference live catalog entities by ID without freezing question/evidence text, and `JsonIntegrityValidator.cs` enforces **none** of the 12 composite unique constraints or immutability guards defined in `IsoDbContext.OnModelCreating`.
4. **Missing Organizational Registry Entries (`P1`):** `scripts/init_schema_and_seed.sql` only seeds `6` starter units (`PRESIDENCY`, `DEAN_QUALITY`, `FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`, `HEALTH_CENTER`); `6` of the `8` catalogue entities (`LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN`) do not yet exist in `OrganizationalUnits`.
5. **ISO Boundary & Source Anomalies (`P1`):** `InstitutionalChecklistCatalogSeed` currently populates guessed `IsoClauseHint` strings (`"Advisory hint: ISO 21001 Cl. ..."`), whereas the V2 source JSON intentionally omits `IsoClauseHint` and preserves duplicated Library evidence labels (`اشتراكات`, `تقارير التحديث` in `LIB-03` and `LIB-04`) plus missing English translations (`NOT_PROVIDED_BY_SOURCE`).

Overall, the existing domain schema **does not require destructive redesign**—it can support all `39` domains, `72` questions, and `83` evidence items cleanly once extended with catalogue versioning/snapshotting, Native JSON constraint parity, entity-capability routing, and purpose-built frontend entity modules.

---

## 2. Repository Baseline

Verified via direct Git inspection prior to forensic analysis:

- **Active Branch:** `v2/planning` tracking `origin/v2/planning`
- **Starting `HEAD` Commit:** `8817e5c525a2663e9abcbd4d8dfe151541f0d5ab` (`docs(v2): index structured institutional catalogue data`)
- **Working Tree Status:** Clean prior to creating this report
- **`main` & `origin/main`:** Untouched at `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Database / Code / Config Changes Performed:** None (`0` code, schema, migration, seed, config, or source-JSON edits; `0` database connections/writes)

---

## 3. Current Architecture

The live runtime architecture observed in source code (distinct from historical PostgreSQL documentation) is:

- **Backend Runtime (`backend/ZU.IsoSystem.Api/Program.cs:43`):** Registers `AddScoped<IsoDbContext, JsonIsoDbContext>()` backed by `FileSystemJsonStore` (`Infrastructure/JsonStorage/FileSystemJsonStore.cs`). All runtime state resides in `52` enveloped JSON files under `state/` plus opaque `.bin` evidence attachments under `attachments/`, coordinated by a single-process exclusive writer lock (`JsonConcurrencyManager`) and validated pre-commit by `JsonIntegrityValidator`.
- **Relational DbContext (`Data/IsoDbContext.cs`):** Defines EF Core `DbSet<T>` properties (L66–79 for DEV-07 checklist entities, L82–86 for submissions, L89 for `HealthCenterRepAssignments`) and composite unique indexes / `DeleteBehavior.Restrict` FKs (`OnModelCreating` L445–680). However, **no EF Core `Migrations/` directory or `.sql` migration chain exists in `backend/`** (`Infrastructure/Migrations/` contains only `DatabaseHardeningRunner.cs` and `SqlPayloadLexicalScanner.cs`).
- **Dual Catalogue Separation:** Normative ISO standards (`IsoStandard` / `IsoClause` / `IsoRequirement`) are completely separate from institutional checklists (`InstitutionalChecklist` / `InstitutionalAuditDomain` / `InstitutionalChecklistQuestion` / `InstitutionalRequiredEvidenceItem`). `ISO_21001_2025` is currently seeded with `0` clauses (`StandardsCatalogView.tsx:354–369`).
- **Frontend (`frontend/src/`):** React 19 + TypeScript + Vite SPA communicating with `.NET` via `services/api.ts`. V1 operational UX is gated on `ROLE_QUALITY_MANAGER` (`41082`) and `ROLE_HEALTH_CENTER_REP` (`App.tsx:414–417`), with all non-`HEALTH_CENTER` units rendered read-only in QM views and non-operational roles routed to `non-operational-landing` (`App.tsx:809–825`).

---

## 4. Current Catalogue Data Flow

Tracing the Health Center checklist from seed to reporting:

1. **Seed (`Data/InstitutionalChecklistCatalogSeed.cs`):**
   - `FileSystemJsonStore.EnsureInitializedAsync` (`FileSystemJsonStore.cs:163–175`) invokes `SeedInstitutionalCatalogInto` (`L274–289`) **only when** `InstitutionalChecklists.Count == 0 && InstitutionalAuditDomains.Count == 0`.
   - `PostgreSqlToJsonMigrationService.FinalizeAndPersistMigrationAsync` (`L296–306`) follows the same empty-table guard.
   - Seeds `1` `InstitutionalChecklist` (`ZU_OFFICIAL_INTERNAL_AUDIT_BOOK`, `Version = "1.0"`, `Status = "Approved"`, `IsActive = true`), `13` domains (`A01`–`A09` `Shared`, `H01`–`H04` `UnitSpecific` for `"HEALTH_CENTER"`), `31` questions, `36` evidence items, `InstitutionalQuestionRequiredEvidence` domain-wide Cartesian links, and `InstitutionalHistoricalRecord` rows (`TOP-0365`, `TOP-0563`).
2. **Persistence (`JsonIsoStateSnapshot.cs` & `JsonIsoDbContext.cs`):**
   - Stored across `institutional_checklists.json`, `institutional_audit_domains.json`, `institutional_checklist_questions.json`, `institutional_required_evidence_items.json`, `institutional_question_required_evidence.json`, `audit_checklist_assessments.json`, `audit_checklist_evidence_slot_observations.json`, `audit_checklist_evidence_links.json`, `audit_checklist_finding_links.json`, and `institutional_historical_records.json`.
   - `JsonIsoStateSnapshot.FixupNavigations()` (`L523–583`) reconstructs all parent/child collections in memory on startup and external file reload.
3. **Backend API (`Controllers/InstitutionalChecklistController.cs` & `Services/InstitutionalChecklistService.cs`):**
   - `GET /api/v1/checklist/catalog?unitCode=...` (`GetCatalog`, QM-only) -> `GetActiveCatalogAsync(unitCode)` (`L67–152`, defaults `null` to `"HEALTH_CENTER"`).
   - `GET /api/v1/checklist/health-center-guide` (`GetHealthCenterRequirementsGuide`, L66–85) -> authorizes QM or `ROLE_HEALTH_CENTER_REP` via `AuthorizeHealthCenterSubmissionAsync` and calls `GetActiveCatalogAsync("HEALTH_CENTER")`.
   - `GET /api/v1/audits/{auditId}/checklist` (`GetAuditChecklistWorkspaceAsync`, L154–340) -> loads active checklist + `LoadApplicableDomainsAsync(checklistId, unitCode)` (`L1113–1124`) + live audit assessments, slot observations, evidence links, finding links, authorization gate, and historical records.
   - Checklist mutations (`AssessQuestion`, `UpdateEvidenceSlot`, `LinkEvidenceToSlot`, `LinkFindingToQuestion`, `UpdateAuthorizationGate`) all call `EnsureEditablePilotAuditAsync` (`L1168–1192`), which rejects any audit whose unit code != `"HEALTH_CENTER"`.
4. **Frontend Rendering & Workflows (`frontend/src/`):**
   - `StandardsCatalogView.tsx:45–49, 468–514` fetches `fetchOfficialChecklistCatalog('HEALTH_CENTER')` into a read-only panel separate from ISO standards.
   - `HealthCenterRequirementsGuide.tsx:60` fetches `fetchHealthCenterRequirementsGuide()` for the HC Representative portal (`/health-center/requirements-guide` or `hcActiveTab === 'guide'`).
   - `QualityManagerAuditList.tsx:406–414` enables the Checklist action button exclusively when `a.organizationalUnitCode === 'HEALTH_CENTER'`.
   - `AuditChecklistModal.tsx` renders `AuditChecklistWorkspaceDto` using `<ChecklistQuestionCard />` and `<ChecklistEvidenceSlotCard />`, gating mutations on `isHealthCenter` (`L176–177`).
5. **Audit, Evidence & Submissions Integration:**
   - Evidence uploaded via `EvidenceWorkspaceModal` (stored as `.bin` with `PendingScan` -> `Passed` scanner gate) or promoted from `HealthCenterSubmissionsWorkspace` (`SubmissionService` -> `HealthCenterSubmission`) becomes selectable in `<ChecklistEvidenceSlotCard />` (`LinkEvidenceToSlotAsync`, L496–499).
   - Question findings link via `AuditFinding.ChecklistQuestionId` (`Entities.cs:630–634`) and `AuditChecklistFindingLink` (`InstitutionalChecklistEntities.cs:363–398`).
6. **Reporting (`Services/AuditReportService.cs` & `AuditReportModal.tsx`):**
   - `AuditReportService.AssembleReportAsync` (`L691–693`) calls `_checklistService.BuildReportAppendixAsync(auditId)` (`InstitutionalChecklistService.cs:996–1091`), assembling domain/question/evidence-slot summaries and `AuditAuthorizationGate` provenance into `OfficialAuditReportDto.ChecklistAppendix`.
   - `FinalizeOfficialReportAsync` (`AuditReportService.cs:77–198`) writes `ChecklistId`, `ChecklistVersion`, `ContentSha256`, and serialized `SnapshotPayloadJson` to `OfficialAuditReport`.

---

## 5. Entity and Relationship Analysis

| Entity (`InstitutionalChecklistEntities.cs`) | Key Fields Observed | EF `OnModelCreating` Constraints (`IsoDbContext.cs`) | Native JSON Validation (`JsonIntegrityValidator.cs`) |
|---|---|---|---|
| `InstitutionalChecklist` (L14–62) | `ChecklistCode`, `Version`, `SourceDocumentName`, `SourceFormCode`, `SourceSha256`, `Status`, `IsActive`, `PublishedAtUtc` | Unique `(ChecklistCode, Version)` (L445–447) | PK uniqueness only; **no** `(ChecklistCode, Version)` check |
| `InstitutionalAuditDomain` (L65–109) | `ChecklistId`, `DomainCode`, `DomainScope` (`Shared`/`UnitSpecific`), `ApplicableUnitCode` (max 50), `SequenceOrder`, `OfficialSourceSection` | Unique `(ChecklistId, DomainCode)` (L449–451), `(ChecklistId, SequenceOrder)` (L453–455); FK `Restrict` | PK + `ChecklistId` FK (`L912–916`); **no** composite unique checks |
| `InstitutionalChecklistQuestion` (L112–154) | `DomainId`, `QuestionCode`, `SequenceInDomain`, `SequenceGlobal`, `QuestionTextAr`, `QuestionTextEn`, `IsoClauseHint` (max 150), `IsMandatory` | Unique `(DomainId, QuestionCode)` (L463–465), `(DomainId, SequenceInDomain)` (L467–469); FK `Restrict` | PK + `DomainId` FK (`L917–921`); **no** composite unique checks |
| `InstitutionalRequiredEvidenceItem` (L157–195) | `DomainId`, `EvidenceCode`, `SequenceInDomain`, `EvidenceNameAr`, `EvidenceNameEn`, `IsoClauseHint` (max 150) | Unique `(DomainId, EvidenceCode)` (L477–479), `(DomainId, SequenceInDomain)` (L481–483); FK `Restrict` | PK + `DomainId` FK (`L922–926`); **no** composite unique checks |
| `InstitutionalQuestionRequiredEvidence` (L198–218) | `QuestionId`, `RequiredEvidenceItemId`, `DisplayOrder` | Unique `(QuestionId, RequiredEvidenceItemId)` (L491–493); FKs `Restrict` | PK + FKs (`L927–931`); **no** pair uniqueness check |
| `AuditChecklistAssessment` (L221–274) | `AuditId`, `ChecklistId`, `ChecklistVersion`, `QuestionId`, `AssessmentStatus`, `AuditorObservation` | Unique `(AuditId, QuestionId)` (L507–509); FKs `Restrict` | PK + FKs (`L932–936`); **no** `(AuditId, QuestionId)` check |
| `AuditChecklistEvidenceSlotObservation` (L277–313) | `AuditId`, `RequiredEvidenceItemId`, `SlotCondition`, `ObservationNote` | Unique `(AuditId, RequiredEvidenceItemId)` (L535–537); FKs `Restrict` | PK + FKs (`L937–941`); **no** pair uniqueness check |
| `AuditChecklistEvidenceLink` (L316–360) | `AuditId`, `RequiredEvidenceItemId`, `EvidenceDocumentId`, `EvidenceVersionId`, `IsActive` | Filtered unique `(AuditId, RequiredEvidenceItemId, EvidenceVersionId) WHERE is_active = TRUE` (L551–554) | PK + FKs (`L942–947`); **no** active-link uniqueness check |
| `AuditChecklistFindingLink` (L363–398) | `AuditId`, `QuestionId`, `AuditFindingId`, `Notes` | Unique `(AuditId, QuestionId, AuditFindingId)` (L580–582) | PK + FKs (`L948–952`); **no** triple uniqueness check |

**Key Structural Observations:**
1. Common domains (`DomainScope == "Shared"`, `ApplicableUnitCode == null`) are stored once per `InstitutionalChecklist` and dynamically projected to every unit in `LoadApplicableDomainsAsync` (`InstitutionalChecklistService.cs:1120–1121`).
2. Entity-specific domains (`DomainScope == "UnitSpecific"`) use `ApplicableUnitCode` (`string?`, max 50).
3. `InstitutionalQuestionRequiredEvidence` supports explicit M:N question-to-evidence links, even though the V1 seed populated it via a Cartesian domain product.

---

## 6. Catalogue Compatibility Assessment

Testing the existing model against `docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json`:

| V2 Catalogue Dimension | Source Requirement | Existing Model Support | Compatibility Verdict |
|---|---|---|---|
| **39 Unique Domains** (`9` Common + `30` Entity-Specific) | `Shared` stored once; `UnitSpecific` scoped to 8 entity codes | `InstitutionalAuditDomain` supports `DomainScope` (`Shared`/`UnitSpecific`), `ApplicableUnitCode` (`<= 50` chars; longest code `ADMISSIONS_REGISTRATION` is `23` chars), and `SequenceOrder` (`1..39` unique per `ChecklistId`) | **Compatible** |
| **72 Unique Questions** (`24` Common + `48` Entity-Specific) | Preserve exact Arabic text, codes (`A01-Q01`, `LIB-01-Q01`, etc.), domain & global sequence | `InstitutionalChecklistQuestion` supports `QuestionCode`, `SequenceInDomain`, `SequenceGlobal`, `QuestionTextAr` (`[MaxLength(1000)]`), optional `QuestionTextEn` | **Compatible** *(minor gap: add optional `SourcePagePdf` / `TranslationStatus` provenance fields and `QuestionCode` uniqueness within checklist)* |
| **83 Unique Evidence Items** (`28` Common + `55` Entity-Specific) | Preserve exact Arabic labels (`اشتراكات`, `تقارير التحديث`, etc.) without deduplicating across domains | `InstitutionalRequiredEvidenceItem` enforces uniqueness on `(DomainId, EvidenceCode)` and `(DomainId, SequenceInDomain)`, NOT on `EvidenceNameAr`; identical labels in `LIB-03` and `LIB-04` store cleanly under distinct `EvidenceCode`s (`LIB-03-E01/E02`, `LIB-04-E01/E02`) | **Compatible** |
| **8 Entity Sections -> `OrganizationalUnits`** | `COLLEGES`, `LIBRARY`, `COMPUTER_CENTER`, `HEALTH_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN` | `scripts/init_schema_and_seed.sql:235–241` only seeds `6` units (`PRESIDENCY`, `DEAN_QUALITY`, `FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`, `HEALTH_CENTER`); `6` of the `8` V2 entity codes are **missing** from `OrganizationalUnits` | **Gap — Registry Alignment Required** *(plus `COLLEGES` maps to a unit-type/group rather than a single `FAC_*` unit)* |
| **ISO Boundary (`No IsoClauseHint` Guess)** | `IsoClauseHint` must be `null` / empty unless authoritatively mapped | `IsoClauseHint` is nullable `string?` (`InstitutionalChecklistEntities.cs:143, 187`); V2 JSON leaves it omitted/null | **Compatible** *(provided V1 seed hints are not carried over into V2)* |
| **Catalogue Provenance & Cover Status** | Distinguish `PROJECT_OWNER_SELECTED` vs `OFFICIAL_VERSION_FOR_APPROVAL` vs separate ratification decree | `InstitutionalChecklist` has `SourceDocumentName`, `SourceSha256`, `Status`, `PublishedAtUtc`, `TitleAr/En`, but lacks explicit `SourceSelectionStatus`, `DocumentCoverStatus`, and `RatificationReference` fields | **Partial — Additive Metadata Needed** |

---

## 7. Source Integrity Findings

Direct verification of [`docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json`](file:///c:/Users/moham/Desktop/ISO%20Frontend/docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json):

1. **Verified Counts:**
   - Common layer (`p. 3`): `9` domains, `24` questions, `28` evidence items.
   - Entity-specific layer (`pp. 4–6`): `8` profiles (`COLLEGES` 4/8/8, `LIBRARY` 4/7/7, `COMPUTER_CENTER` 3/6/6, `HEALTH_CENTER` 4/7/8, `ADMISSIONS_REGISTRATION` 4/6/8, `PROCUREMENT` 4/6/8, `SCIENTIFIC_RESEARCH` 4/5/6, `PRESIDENCY_DIWAN` 3/3/4) totaling `30` domains, `48` questions, `55` evidence items.
   - Combined unique inventory: `39` domains, `72` questions, `83` evidence items.
2. **Library `LIB-04` Duplicate Evidence Anomaly:** Under `LIBRARY` (`p. 4`), `LIB-03` (*المصادر الإلكترونية*) lists `LIB-03-E01` (`اشتراكات`) and `LIB-03-E02` (`تقارير التحديث`), and `LIB-04` (*رضا المستفيدين*) repeats identical labels (`LIB-04-E01` `اشتراكات` and `LIB-04-E02` `تقارير التحديث`). Both are preserved verbatim with `source_note` and logged in `reported_anomalies` (`PRESERVE_AND_REQUEST_CATALOGUE_OWNER_REVIEW`). They must **not** be silently renamed.
3. **Missing English Translations:** All `72` questions and `83` evidence items carry `translation_en: null` and `translation_status: "NOT_PROVIDED_BY_SOURCE"`. Any V2 English UI labels generated prior to an official bilingual university text must be marked as non-authoritative engineering translations.
4. **Approval / Ratification Boundary:** `source.cover_status_ar` is `"نسخة رسمية للاعتماد"`, `source_selection_status` is `"PROJECT_OWNER_SELECTED"`, and `institutional_ratification_reference` is `null`. No separate ratification decree, approval signature, or effective date is evidenced in the PDF.
5. **ISO Normative Boundary:** `import_rules.normative_iso_clause_mapping` is `"NOT_INCLUDED"` and `do_not_infer_clause_numbers` is `true`. Future clause-level mapping requires an authoritative ISO 21001:2025 clause text and a separately reviewed crosswalk table.
6. **Domain-Level Evidence Grouping:** The PDF groups required evidence per domain table rather than per individual question (`EVIDENCE_BUNDLE_AT_DOMAIN_LEVEL`). Any per-question subsetting requires catalogue-owner sign-off.

---

## 8. Historical Integrity Assessment

Inspecting `InstitutionalChecklistService.cs`, `AuditReportService.cs`, `AuditScopeSnapshots`, and `JsonIntegrityValidator.cs` reveals **significant historical integrity risks** if V2 catalogue data mutates or replaces V1 records in place:

1. **Active Catalog Singleton Assumption (`InstitutionalChecklistService.cs:1100–1111`):** `LoadActiveChecklistAsync` selects the first `IsActive` checklist (`OrderByDescending(c => c.PublishedAtUtc ?? c.CreatedAtUtc)`). `GetAuditChecklistWorkspaceAsync(auditId)` (`L154–340`) loads `LoadActiveChecklistAsync()` rather than looking up the `ChecklistId` originally bound to that audit! Thus, activating a new V2 `InstitutionalChecklist` (`Version = "2.0"`) would immediately switch **all existing non-finalized V1 audits** to V2 domains/questions/evidence, orphaning prior `AuditChecklistAssessment` rows whose `QuestionId`s belong to `v1.0`.
2. **Unfrozen Question & Evidence Text on Live Audits (`AuditChecklistAssessment`, `AuditChecklistEvidenceSlotObservation`, `AuditFinding`):**
   - `AuditChecklistAssessment` stores `ChecklistId` and `ChecklistVersion` (`L228–235`) and `QuestionId`, while `AuditChecklistEvidenceSlotObservation` and `AuditChecklistEvidenceLink` store `RequiredEvidenceItemId`, and `AuditFinding` stores `ChecklistQuestionId` (`Entities.cs:631`)—**none** snapshot the question wording or evidence item name.
   - Non-finalized (`DraftPreview`) reports and checklist workspaces join against live catalog collections; mutating a catalog row in place silently alters historical audit meaning.
3. **Finalized Reports (`OfficialAuditReport.SnapshotPayloadJson`):** When `ReportStatus == "Finalized"`, `JsonIntegrityValidator` (`L1308–1341`) protects `SnapshotPayloadJson` as immutable, and `AuditReportService.AssembleReportAsync` (`L254–273`) returns the frozen snapshot. However, its `catch (JsonException)` fallback (`L269–272`) silently falls back to live assembly if deserialization fails.
4. **Native JSON Deletion/Mutation Gap (`JsonIntegrityValidator.cs:1212–1550`):** `JsonIntegrityValidator` has **zero immutability or delete-prevention guards** for `InstitutionalChecklists`, `InstitutionalAuditDomains`, `InstitutionalChecklistQuestions`, `InstitutionalRequiredEvidenceItems`, `InstitutionalQuestionRequiredEvidences`, `AuditChecklistAssessments`, or `AuditChecklistEvidenceSlotObservations`.
5. **Additive Schema Backward Compatibility (`JsonEntitySerializer.cs:43–61, 170–176`):** `System.Text.Json` ignores missing properties on older JSON files as long as `SchemaVersion` remains `"1.0.0"`. Bumping `SchemaVersion` without a migration step throws `JsonSchemaVersionMismatchException` at startup (`FileSystemJsonStore.cs:131–139`).

---

## 9. Entity-Specific UX Assessment

In accordance with `V2-ADR-002` and `V2_ENTITY_SPECIFIC_EXPERIENCE_ARCHITECTURE.md`, each supported entity requires a purpose-built experience (distinct navigation, dashboard KPIs, checklist grouping, evidence expectations, submission fields, and reports), rather than cloning `HealthCenterSubmissionsWorkspace` or using an `if (unitCode === ...)` monolith.

| Entity (`unit_code`) | V2 Catalogue Profile (`pp. 4–6`) | UX Activation Status | Distinct Domain & Workflow Requirements | Required Frontend/Backend Gaps |
|---|---|---|---|---|
| **1. `HEALTH_CENTER`** (المركز الصحي) | `4` specific domains (`H01`–`H04`: Health Safety, Infection Control, Emergencies, Medical Waste), `7` questions, `8` evidence + `9` common = `13/31/36` | **Active V1 Pilot (Retain & Isolate)** | Retain its dedicated clinical safety/infection/waste experience, existing `HEALTH_CENTER` history, and `ROLE_HEALTH_CENTER_REP` submission workflow without regression. | Decouple shared components from hardcoded `'HEALTH_CENTER'` defaults so `HEALTH_CENTER` becomes one clean module under `entities/health-center/`. |
| **2. `COLLEGES`** (الكليات) | `4` specific domains (`COL-01`–`COL-04`), `8` questions, `8` evidence + `9` common = `13/32/36` | **DEFERRED (`DEFERRED_PENDING_PROJECT_OWNER_COLLEGE_UX_DECISION`)** | Catalogue data preserved in V2 storage (`IsOperationalUiEnabled = false` / `Deferred`). **Do not design or activate College operational UI** until project owner completes university consultation (shared vs per-college UX, `V2-ADR-011`). | Persist College catalogue records cleanly while keeping UI blocked/read-only behind server-enforced deferral flag. |
| **3. `LIBRARY`** (المكتبة) | `4` specific domains (`LIB-01`–`LIB-04`: Library System, Lending, Electronic Resources, Beneficiary Satisfaction), `7` questions, `7` evidence + `9` common = `13/31/35` | **Planned V2 Entity** | Needs library-specific KPIs (system uptime, lending logs, e-resource renewals, satisfaction metrics), submission fields, and explicit handling/badge for `LIB-04` duplicate evidence review. | Missing `LIBRARY` row in `OrganizationalUnits`; missing entity UX module, dedicated submission workspace/guide, and report terminology. |
| **4. `COMPUTER_CENTER`** (مركز الحاسوب) | `3` specific domains, `6` questions, `6` evidence + `9` common = `12/30/34` | **Planned V2 Entity** | Technical/IT operations focus (infrastructure, backups/DR, cybersecurity/ticketing evidence); distinct evidence metadata and technical review indicators. | Missing `COMPUTER_CENTER` row in `OrganizationalUnits`; missing entity UX module and submission/report schema. |
| **5. `ADMISSIONS_REGISTRATION`** (القبول والتسجيل) | `4` specific domains, `6` questions, `8` evidence + `9` common = `13/30/36` | **Planned V2 Entity** | Student-lifecycle & registrar focus (admission policies, transcript/record integrity, academic calendar compliance, student grievance tracking). | Missing `ADMISSIONS_REGISTRATION` row in `OrganizationalUnits`; missing entity UX module and registrar submission template. |
| **6. `PROCUREMENT`** (المشتريات) | `4` specific domains, `6` questions, `8` evidence + `9` common = `13/30/36` | **Planned V2 Entity** | Tender, vendor evaluation, purchase-order audit trail, and receiving/inspection compliance; requires procurement-specific structured fields and dossier validation. | Missing `PROCUREMENT` row in `OrganizationalUnits`; missing entity UX module and procurement submission/report templates. |
| **7. `SCIENTIFIC_RESEARCH`** (البحث العلمي) | `4` specific domains, `5` questions, `6` evidence + `9` common = `13/29/34` | **Planned V2 Entity** | Research governance, funded-project tracking, ethics/publication compliance, and research-output metrics. | Missing `SCIENTIFIC_RESEARCH` row in `OrganizationalUnits`; missing entity UX module and research dossier schema. |
| **8. `PRESIDENCY_DIWAN`** (ديوان الرئاسة) | `3` specific domains, `3` questions, `4` evidence + `9` common = `12/27/32` | **Planned V2 Entity** | Executive correspondence, decree archival, official committee follow-up, and administrative routing indicators. | Clarify relationship between existing `PRESIDENCY` unit (`11111111-...`) and `PRESIDENCY_DIWAN`; missing entity UX module. |

---

## 10. Identified Defects and Risks

All findings below were directly observed in source code and validated against the V2 source JSON.

### P0 — Critical (Confirmed Blockers)

1. **Confirmed Defect — Checklist & Submission Mutations Hardcoded to `HEALTH_CENTER`:**
   - `InstitutionalChecklistService.EnsureEditablePilotAuditAsync` (`backend/ZU.IsoSystem.Api/Services/InstitutionalChecklistService.cs:1179–1182`) and `LinkEvidenceToSlotAsync` (`L496–499`) throw/forbid any audit or evidence document whose unit code is not `"HEALTH_CENTER"`.
   - `SubmissionService` (`backend/ZU.IsoSystem.Api/Services/SubmissionService.cs:59, 109, 157, 219, 243, 1475`) hardcodes `V1PilotUnitCode` (`"HEALTH_CENTER"`).
   - Frontend mirrors this lock in `QualityManagerAuditList.tsx:274–279, 366–425`, `AuditChecklistModal.tsx:176–177`, `AuditScopeModal.tsx:56–65`, `AuditReportModal.tsx:117`, and `App.tsx:983, 1319–1404`.
2. **Confirmed Defect — Seed Only Covers `13/31/36` & Uses Non-Deterministic Domain-Wide Cartesian Evidence Links:**
   - `InstitutionalChecklistCatalogSeed.cs:15–150` only seeds `A01`–`A09` and `H01`–`H04`.
   - `CreateQuestionRequiredEvidenceLinks` (`L153–174`) executes an all-to-all Cartesian product per `DomainId` and generates non-deterministic IDs via `Guid.NewGuid()` (`L166`).
   - `FileSystemJsonStore.EnsureInitializedAsync` (`L163–175`) skips seeding if `InstitutionalChecklists` or `InstitutionalAuditDomains` is non-empty, preventing versioned V2 import into pre-existing stores.
3. **Confirmed Defect — Audit Checklist Workspace Uses Current Active Checklist Instead of Audit-Bound Snapshot (`Historical Drift`):**
   - `InstitutionalChecklistService.GetAuditChecklistWorkspaceAsync` (`L154–340`) loads `LoadActiveChecklistAsync()` (`L1100–1111`) instead of an audit-bound `ChecklistId` / frozen checklist snapshot. Activating a V2 checklist will break or mutate in-flight V1 audits.

### P1 — High (Confirmed Defects & Integrity Risks)

4. **Confirmed Defect — Native JSON Validator Omits All Checklist Composite Uniqueness & Immutability Guards:**
   - `IsoDbContext.OnModelCreating` (`L445–600`) defines 12 unique constraints across checklist & assessment collections, but `JsonIntegrityValidator.cs` (`L911–952, L1212–1550`) enforces **zero** composite unique checks and **zero** immutability/delete-prevention rules for published checklists or assessments.
5. **Confirmed Defect — Six of Eight V2 Catalogue Entities Absent From Seeded `OrganizationalUnits`:**
   - `scripts/init_schema_and_seed.sql:235–241` seeds only `6` units; `LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, and `PRESIDENCY_DIWAN` do not exist.
6. **Confirmed Defect — Guessed `IsoClauseHint` Strings in V1 Seed & Hardcoded `2026/2027` / `TOP-0365` / `(13/31/36)` UI Literals:**
   - `InstitutionalChecklistCatalogSeed.cs:56–150` embeds guessed `"Advisory hint: ISO 21001 Cl. ..."` strings violating V2 rule `do_not_infer_clause_numbers`.
   - `AuditChecklistModal.tsx:78, 111, 178–183, 437, 515–516`, `AuditReportModal.tsx:838, 851–852, 875–879`, `App.tsx:1616`, `QualityManagerAuditList.tsx:410`, and `StandardsCatalogView.tsx:46, 492` hardcode `"HEALTH_CENTER"`, `"2026/2027"`, or `(13/31/36)`.
7. **Confirmed Defect — Zero EF Core / SQL Migration Files in `backend/`:**
   - `Program.cs` uses `JsonIsoDbContext`, and `backend/` has no EF `Migrations/` folder. Any new entity properties must preserve `JsonStorageOptions.DefaultSchemaVersion = "1.0.0"` compatibility (`JsonEntitySerializer.cs:170–176`).

### P2 — Medium

8. **Confirmed Defect — Health Center-Hardcoded Recommendation Ownership & Submission Category:**
   - `OfficialAuditReportRecommendation` (`InstitutionalChecklistEntities.cs:695, 699`) and `InstitutionalChecklistService.AddReportRecommendationAsync` (`L963–964`) default `ResponsibleAr`/`ResponsibleEn` to `"الجهة المعنية / المركز الصحي"` / `"Health Center / Audited Unit"`.
   - `SubmissionReviewModal.tsx:186` hardcodes `category: 'HealthCenterSubmission'`.
9. **Confirmed Risk — Case-Sensitive `ApplicableUnitCode` Comparison & Missing `QuestionCode` Checklist-Wide Index:**
   - `LoadApplicableDomainsAsync` (`InstitutionalChecklistService.cs:1121`) uses `d.ApplicableUnitCode == unitCode` (case-sensitive in LINQ-to-Objects); `IsoDbContext` lacks a unique constraint on `SequenceGlobal` / checklist-wide `QuestionCode`.
10. **Potential Risk — Finalized Report Fallback on Corrupt JSON:**
    - `AuditReportService.AssembleReportAsync` (`L269–272`) catches `JsonException` on `SnapshotPayloadJson` and falls back to live re-assembly, which could silently recompute a finalized report if `SnapshotPayloadJson` were corrupted.

### P3 — Low

11. **Confirmed Defect — `IsoClauseHint` `[MaxLength(150)]` (`InstitutionalChecklistEntities.cs:144, 188`)** could truncate future multi-clause authoritative mappings.
12. **Confirmed Risk — Unhashed `RecordsSha256` on Envelope Load (`JsonEntitySerializer.cs:185–192`)** verifies `RecordCount` but does not recompute `RecordsSha256` on read.

---

## 11. Proposed Target Architecture

1. **Catalogue Versioning, Provenance & Audit Snapshot Isolation (Backend + Native JSON):**
   - Preserve `V1` (`ZU_OFFICIAL_INTERNAL_AUDIT_BOOK`, `Version = "1.0"`) untouched for historical V1 audits.
   - Add additive, backward-compatible metadata fields (`SchemaVersion` remains `"1.0.0"`) to `InstitutionalChecklist` (`SourceSelectionStatus`, `DocumentCoverStatus`, `InstitutionalRatificationReference`, `SupersededByChecklistId`) and `InstitutionalAuditDomain` / `Question` / `RequiredEvidenceItem` (`SourcePagePdf`, `TranslationStatus`).
   - Introduce an **audit-scoped checklist snapshot** (`AuditChecklistSnapshot` or immutable `ChecklistId` + `ChecklistSnapshotPayloadJson` bound to `Audit` at scope ratification / checklist initialization) so `GetAuditChecklistWorkspaceAsync` and `DraftPreview` reports always read the exact frozen version bound to that audit, never drifting when V2.1+ catalogues are published.
   - Add explicit `ChecklistQuestion` -> `RequiredEvidenceItem` links from reviewed V2 mappings using **deterministic GUIDs** (e.g., UUIDv5 / namespace hash of `(ChecklistCode, Version, QuestionCode, EvidenceCode)`).
   - Implement Native JSON parity in `JsonIntegrityValidator.cs` for all 12 composite unique constraints plus immutability guards on published `Approved` checklists and finalized assessments.
2. **Entity Profile & Capability Registry (`EntityExperienceProfile`):**
   - Define a server-driven entity capability registry linking `OrganizationalUnit.Code` to: `IsOperationalInV2`, `UxModuleKey`, `ChecklistUnitCode`, `SupportsSubmissions`, `IsDeferredUi` (`true` for `COLLEGES`), and entity-specific report/KPI metadata.
   - Authorize checklist, submission, and unit-representative endpoints via capability + unit-scope authorization (`ResourceAuthorizationService`) rather than `"HEALTH_CENTER"` string checks.
   - Align `OrganizationalUnits` seed/fixture setup with the `7` active V2 entities + `COLLEGES` (catalogue data active, operational UI deferred per `V2-ADR-011`).
3. **Entity-Specific Frontend Architecture (`frontend/src/entities/`):**
   - Factor shared primitives (`EvidenceWorkspaceModal`, file upload/scan-state badges, `ChecklistQuestionCard`, `ChecklistEvidenceSlotCard`, `AuditReportModal` shell) into `shared/`.
   - Build independent, purpose-built entity workspaces under `entities/{health-center, library, computer-center, admissions-registration, procurement, scientific-research, presidency-diwan}/`, each defining its own navigation, dashboard KPIs, terminology, submission fields, and domain/report adapters via a typed `EntityExperienceContract`.
   - Maintain `entities/colleges/PENDING_DESIGN_DECISION.md` (deferred UI guard).
4. **Strict ISO & AI Boundaries:**
   - Keep `IsoClause` / `IsoRequirement` strictly isolated from institutional checklists (`IsoClauseHint = null` in V2 import).
   - Keep AI strictly optional, local, and advisory-only (`V2-ADR-009`), feeding entity-specific checklist items to `ai-service/` via explicit `ChecklistId` + versioned metadata.

---

## 12. Implementation Sequence

| Task ID | Scope | Dependencies | Key Acceptance Criteria |
|---|---|---|---|
| **V2-02** | **Catalogue Versioning, Audit Checklist Snapshot & Native JSON Integrity Hardening** | `TASK V2-01` | Additive provenance/translation fields deserialize cleanly with `SchemaVersion = "1.0.0"`; `Audit` binds immutably to `ChecklistId` + snapshot at ratification; `JsonIntegrityValidator` enforces all 12 composite unique keys + published-catalogue immutability; `AuditReportService` fails closed rather than silently falling back on finalized snapshot errors. |
| **V2-03** | **Organizational Registry Alignment & V2 Catalogue Importer (`39/72/83`)** | `V2-02`, owner review of `LIB-04` duplicate & question-evidence link policy | Deterministic importer loads `ZU_INTERNAL_AUDIT_CATALOGUE_ISO21001_2025` (`39` domains, `72` questions, `83` evidence items) as `v2.0` alongside preserved `v1.0` (`13/31/36`); `IsoClauseHint` remains `null`; `LIB-04` anomaly flagged/preserved; `COLLEGES` stored with `IsDeferredUi = true`; `15` synthetic test identities provisioned in isolated non-production fixtures only. |
| **V2-04** | **Backend Entity-Capability Policy & Multi-Entity API Generalization** | `V2-02`, `V2-03`, `V2-ADR-008` role approval | Remove hardcoded `"HEALTH_CENTER"` gates in `InstitutionalChecklistService`, `SubmissionService`, and unit-rep governance; generalize `/api/v1/submissions`, `/api/v1/checklist/catalog?unitCode=...`, and recommendation defaults; enforce cross-unit isolation (`403`) across all 7 active entities + block `COLLEGES` mutations (`403`/`409`). |
| **V2-05** | **Frontend Shared Shell Refactor & `HEALTH_CENTER` Isolation** | `V2-04` | Extract `shared/` primitives and `EntityExperienceContract` registry; eliminate hardcoded `"HEALTH_CENTER"`, `"2026/2027"`, and `(13/31/36)` literals; preserve 100% of V1 `HEALTH_CENTER` UX & Quality Officer lifecycle without regression. |
| **V2-06** | **Entity-Specific Experiences (`LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN`)** | `V2-05` + approved UX specs per entity | Purpose-built navigation, dashboards/KPIs, checklist workspaces, unit submission portals, and reports implemented per entity (no cloned HC pages); `COLLEGES` UI remains unactivated. |
| **V2-07** | **Full V2 Verification, RTL/LTR Visual, Persistence & Release Packaging** | `V2-06` | Full `.NET`, Python, Vitest, Playwright multi-entity E2E, cross-restart Native JSON recovery, security, accessibility, and local Release verification pass with zero Critical/High defects. |

---

## 13. Test Strategy

Before V2 handover, all verification must execute in isolated local environments (never against production hosts or databases):

1. **Catalogue & Migration-Design Tests (`.NET` & Python):**
   - Validate imported `v2.0` totals (`39` domains, `72` questions, `83` evidence items), deterministic GUIDs across repeated imports, `Common` (`9/24/28`) + per-entity counts for all `8` profiles, `IsoClauseHint == null`, `LIB-04` anomaly preservation, and coexistence with preserved `v1.0` (`13/31/36`).
2. **Data Integrity & Snapshot Tests (`.NET` / Native JSON):**
   - Test all 12 composite unique constraints in `JsonIntegrityValidator`, immutability rejection when mutating/deleting `Approved` checklists or `Finalized` reports, and non-drift of an in-flight `v1.0` audit after `v2.0` is activated.
3. **API & Cross-Entity Security Tests (`.NET`):**
   - Test `ROLE_QUALITY_MANAGER`, unit-scoped entity representatives, and non-operational roles across all `7` active entities plus blocked `COLLEGES` mutations (`403`/`409`), ensuring zero cross-unit leakage and fail-closed scanner status enforcement.
4. **Frontend Unit & Component Tests (`Vitest`):**
   - Test `EntityExperienceContract` resolution, each entity-specific dashboard/form/guide/report component, `LIB-04` anomaly review indicator, deferred `COLLEGES` guard, and zero duplicate-validation drift against backend DTO errors.
5. **End-to-End Browser, RTL/LTR & Persistence Tests (`Playwright`):**
   - Exercise full lifecycle (`Schedule -> Scope Freeze -> Submissions -> Evidence Upload/Scan -> Checklist Assessment -> CAP -> Report Finalize/Export -> Close`) across distinct entities in Arabic RTL and English LTR at `1440x900` and `1024x768`, plus genuine `.NET` process restarts verifying Native JSON and `.bin` persistence.
6. **Release & AI Regression:**
   - Verify `dotnet publish` fail-closed production defaults (`AiServiceSettings.Enabled=false`), live advisory AI grounding when enabled, and full Python/Vitest/`.NET`/Playwright regression passes.

---

## 14. Open Decisions

Only the following decisions genuinely require project-owner or university input prior to or during V2 implementation:

1. **College / Faculty UX Model (`V2-ADR-011`, Deferred):** Whether academic colleges (`COLLEGES` + `FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`) share one configurable faculty experience or require separate per-faculty UX. *(Do not design or activate until resolved.)*
2. **Library `LIB-04` Repeated Evidence Labels (`اشتراكات`, `تقارير التحديث`):** Catalogue-owner decision confirming whether `LIB-04` retains those labels as printed or receives revised labels in an approved erratum.
3. **Per-Question Evidence Link Mapping Policy:** Confirm whether V2 retains domain-bundle linking (every evidence item in a domain linked to all questions in that domain) or adopts an owner-reviewed 1:1 / subset question-to-evidence matrix.
4. **`PRESIDENCY` vs `PRESIDENCY_DIWAN` Registry Mapping:** Confirm whether `PRESIDENCY_DIWAN` maps to the existing `PRESIDENCY` unit (`11111111-...`) or a separate child unit under `PRESIDENCY`.
5. **Official Bilingual English Catalogue Text & Formal Ratification Decree:** Whether the university will supply reviewed English translations and a formal ratification decree reference/effective date for `ZU_INTERNAL_AUDIT_CATALOGUE_ISO21001_2025`.
6. **V2 Role Expansion Matrix (`V2-ADR-008`):** Confirm unit-level submission/review roles across the `7` active non-college entities.
7. **OCR Capability Decision (`V2-ADR-010`):** Confirm whether scanned-PDF OCR is required in V2 or remains deferred.

---

## 15. Final Verdict

**Verdict: `READY WITH CONDITIONS`**

**Reasoning:**
The existing domain schema (`InstitutionalChecklist` through `InstitutionalQuestionRequiredEvidence`) and Native JSON engine already separate institutional checklists from normative ISO standards and structurally accommodate all `39` domains, `72` questions, and `83` evidence items without data loss. However, implementation **cannot safely proceed directly to `V2` import or multi-entity UI** until the `P0`/`P1` conditions identified in this forensic review are addressed in sequence:

1. Bind audits immutably to a specific `ChecklistId` and frozen checklist snapshot (`V2-02`) before activating a V2 catalogue.
2. Add Native JSON uniqueness and immutability parity in `JsonIntegrityValidator.cs` (`V2-02`).
3. Resolve the `LIB-04` anomaly policy, question-evidence link policy, and `PRESIDENCY_DIWAN` registry mapping with the catalogue owner (`V2-03`).
4. Replace hardcoded `"HEALTH_CENTER"` backend/frontend gates with an entity-capability architecture (`V2-04`, `V2-05`) while keeping `COLLEGES` UI strictly deferred.
