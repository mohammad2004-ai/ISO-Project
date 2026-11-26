# TASK V2-01 — Institutional Catalogue Integration: Forensic Architecture Review & Implementation Plan

- **Task ID:** `TASK V2-01` *(Revised per `TASK V2-01A` Independent Review Corrections)*
- **Repository:** `mohammad2004-ai/ISO-Project`
- **Branch:** `v2/planning`
- **Task Type:** Read-Only Forensic Architecture Review & Implementation Plan (Zero application/schema modifications performed; zero tests executed)
- **Authoritative Source Inspected:** [`docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json`](file:///c:/Users/moham/Desktop/ISO%20Frontend/docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json)
- **Review Date:** 2026-11-22
- **Final Verdict:** **`READY WITH CONDITIONS`** *(see Section 15)*

> **Evidence Classification Convention:** Throughout this report, **Confirmed Facts** are directly observed in repository files or source JSON; **Risks** are architectural or data-integrity exposures inferred from those facts; **Engineering Hypotheses** are unapproved design options/assumptions requiring validation; and **Open Decisions** require project-owner or university input.

---

## 1. Executive Summary

The ZU-ISO-System V1 codebase already possesses a relational/JSON institutional checklist domain model (`InstitutionalChecklist`, `InstitutionalAuditDomain`, `InstitutionalChecklistQuestion`, `InstitutionalRequiredEvidenceItem`, `InstitutionalQuestionRequiredEvidence`) that is **explicitly separated** from normative ISO tables (`IsoStandard`, `IsoClause`, `IsoRequirement`). The existing V1 seed (`13` domains, `31` questions, `36` evidence items) corresponds to the `Common + HEALTH_CENTER` subset of the selected 10-page university catalogue (`كتاب تعليمات التدقيق الداخلي وفق ISO 21001:2025`, SHA-256 `b73978afe0f628514d2b316042f621103305422bf61b36775b83c636433294a3`).

Forensic inspection distinguishes three distinct categories of findings:

1. **Intentional V1 Pilot Constraints (Valid in V1, V2 Blockers):**
   - Backend checklist mutations (`InstitutionalChecklistService.EnsureEditablePilotAuditAsync`, `LinkEvidenceToSlotAsync`), submission workflows (`SubmissionService`), unit-rep governance (`HealthCenterRepSection`, `/api/v1/health-center-rep*`), and frontend UI gates (`App.tsx`, `QualityManagerAuditList.tsx`, `AuditChecklistModal.tsx`, `AuditScopeModal.tsx`, `AuditReportModal.tsx`, `StandardsCatalogView.tsx`) are intentionally constrained to `"HEALTH_CENTER"` as the sole operational V1 pilot unit.
   - `InstitutionalChecklistCatalogSeed` seeds only the V1 pilot subset (`A01`–`A09` + `H01`–`H04`, `13/31/36`) and is only invoked by `FileSystemJsonStore` when both `InstitutionalChecklists` and `InstitutionalAuditDomains` are empty.
2. **Actual V1 Integrity Risks & Technical Limitations:**
   - **Global Active Checklist Resolution:** `Audit` has no direct institutional `ChecklistId` binding, `AuditScopeSnapshot` freezes normative ISO scope rather than the institutional checklist, and `GetAuditChecklistWorkspaceAsync` resolves the active checklist globally via `LoadActiveChecklistAsync()`. Activating a V2 checklist would alter in-flight V1 audits.
   - **Native JSON Invariant Gaps:** `JsonIntegrityValidator.cs` validates primary keys and single-parent foreign keys for checklist entities, but does not enforce key business uniqueness invariants (e.g., `(ChecklistCode, Version)`, `(AuditId, QuestionId)`) or immutability/delete protection for published checklists and assessments.
   - **Silent Fallback on Finalized Report Deserialization:** `AuditReportService.AssembleReportAsync` (`L269–272`) catches `JsonException` on `SnapshotPayloadJson` and falls back to live re-assembly.
   - **V1 Seed Clause Hints:** `InstitutionalChecklistCatalogSeed` embeds `"Advisory hint: ISO 21001 Cl. ..."` strings in `IsoClauseHint`, which must not be carried into V2 (`do_not_infer_clause_numbers: true`).
3. **V2 Readiness & Registry-Alignment Gaps:**
   - **Organizational Registry Alignment:** `scripts/init_schema_and_seed.sql` seeds `6` starter units (`PRESIDENCY`, `DEAN_QUALITY`, `FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`, `HEALTH_CENTER`). This starter SQL seed is not sufficient evidence of the complete authoritative university registry; the absence of `6` of the `8` V2 entity codes is a **registry-alignment gap** requiring an approved university unit list, not proof that those units do not exist.
   - **Open Catalogue Questions:** The PDF groups evidence at the domain level (`EVIDENCE_BUNDLE_AT_DOMAIN_LEVEL`), and `LIB-03`/`LIB-04` repeat two Arabic evidence labels (`اشتراكات`, `تقارير التحديث`). Both remain open for catalogue-owner confirmation and must be preserved verbatim until decided.

Overall, the existing domain schema **does not require destructive redesign**—it can support all `39` domains, `72` questions, and `83` evidence items cleanly once extended with minimal audit-checklist binding, Native JSON invariants, a deterministic importer, and entity-capability generalization aligned with approved V2 decisions.

---

## 2. Repository Baseline

Verified via direct Git inspection prior to forensic analysis:

- **Active Branch:** `v2/planning` tracking `origin/v2/planning`
- **Starting `HEAD` Commit:** `8817e5c525a2663e9abcbd4d8dfe151541f0d5ab` (`docs(v2): index structured institutional catalogue data`)
- **Working Tree Status:** Clean prior to creating this report
- **`main` & `origin/main`:** Untouched at `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Database / Code / Config Changes Performed:** None (`0` code, schema, migration, seed, config, or source-JSON edits; `0` database connections/writes; `0` tests executed)

---

## 3. Current Architecture

Confirmed facts observed in source code:

- **Backend Runtime (`backend/ZU.IsoSystem.Api/Program.cs:43`):** Registers `AddScoped<IsoDbContext, JsonIsoDbContext>()` backed by `FileSystemJsonStore` (`Infrastructure/JsonStorage/FileSystemJsonStore.cs`). Runtime state resides in `52` enveloped JSON files under `state/` plus opaque `.bin` evidence attachments under `attachments/`, coordinated by a single-process exclusive writer lock (`JsonConcurrencyManager`) and validated pre-commit by `JsonIntegrityValidator`.
- **Relational DbContext (`Data/IsoDbContext.cs`):** Defines EF Core `DbSet<T>` properties (L66–79 for DEV-07 checklist entities, L82–86 for submissions, L89 for `HealthCenterRepAssignments`) and relational indexes / `DeleteBehavior.Restrict` FKs (`OnModelCreating` L445–680). However, **no EF Core `Migrations/` directory or `.sql` migration chain exists in `backend/`** (`Infrastructure/Migrations/` contains only `DatabaseHardeningRunner.cs` and `SqlPayloadLexicalScanner.cs`).
- **Dual Catalogue Separation:** Normative ISO standards (`IsoStandard` / `IsoClause` / `IsoRequirement`) are completely separate from institutional checklists (`InstitutionalChecklist` / `InstitutionalAuditDomain` / `InstitutionalChecklistQuestion` / `InstitutionalRequiredEvidenceItem`). `ISO_21001_2025` is currently seeded with `0` clauses (`StandardsCatalogView.tsx:354–369`).
- **Frontend (`frontend/src/`):** React 19 + TypeScript + Vite SPA communicating with `.NET` via `services/api.ts`. V1 operational UX is intentionally gated on `ROLE_QUALITY_MANAGER` (`41082`) and `ROLE_HEALTH_CENTER_REP` (`App.tsx:414–417`), with non-`HEALTH_CENTER` units rendered read-only in QM views and non-operational roles routed to `non-operational-landing` (`App.tsx:809–825`).

---

## 4. Current Catalogue Data Flow

Confirmed V1 data flow from seed to reporting:

1. **Seed (`Data/InstitutionalChecklistCatalogSeed.cs`):**
   - `FileSystemJsonStore.EnsureInitializedAsync` (`FileSystemJsonStore.cs:163–175`) invokes `SeedInstitutionalCatalogInto` (`L274–289`) **only when** `InstitutionalChecklists.Count == 0 && InstitutionalAuditDomains.Count == 0`.
   - `PostgreSqlToJsonMigrationService.FinalizeAndPersistMigrationAsync` (`L296–306`) follows the same empty-table guard.
   - Seeds `1` `InstitutionalChecklist` (`ZU_OFFICIAL_INTERNAL_AUDIT_BOOK`, `Version = "1.0"`, `Status = "Approved"`, `IsActive = true`), `13` domains (`A01`–`A09` `Shared`, `H01`–`H04` `UnitSpecific` for `"HEALTH_CENTER"`), `31` questions, `36` evidence items, `InstitutionalQuestionRequiredEvidence` domain-wide links (`Guid.NewGuid()` IDs), and `InstitutionalHistoricalRecord` rows (`TOP-0365`, `TOP-0563`).
2. **Persistence (`JsonIsoStateSnapshot.cs` & `JsonIsoDbContext.cs`):**
   - Stored across `institutional_checklists.json`, `institutional_audit_domains.json`, `institutional_checklist_questions.json`, `institutional_required_evidence_items.json`, `institutional_question_required_evidence.json`, `audit_checklist_assessments.json`, `audit_checklist_evidence_slot_observations.json`, `audit_checklist_evidence_links.json`, `audit_checklist_finding_links.json`, and `institutional_historical_records.json`.
   - `JsonIsoStateSnapshot.FixupNavigations()` (`L523–583`) reconstructs parent/child collections in memory on startup and external file reload.
3. **Backend API (`Controllers/InstitutionalChecklistController.cs` & `Services/InstitutionalChecklistService.cs`):**
   - `GET /api/v1/checklist/catalog?unitCode=...` (`GetCatalog`, QM-only) -> `GetActiveCatalogAsync(unitCode)` (`L67–152`, defaults `null` to `"HEALTH_CENTER"`).
   - `GET /api/v1/checklist/health-center-guide` (`GetHealthCenterRequirementsGuide`, L66–85) -> authorizes QM or `ROLE_HEALTH_CENTER_REP` via `AuthorizeHealthCenterSubmissionAsync` and calls `GetActiveCatalogAsync("HEALTH_CENTER")`.
   - `GET /api/v1/audits/{auditId}/checklist` (`GetAuditChecklistWorkspaceAsync`, L154–340) -> resolves the active checklist globally via `LoadActiveChecklistAsync()` (`L1100–1111`), then calls `LoadApplicableDomainsAsync(checklistId, unitCode)` (`L1113–1124`) and joins audit assessments, slot observations, evidence links, finding links, authorization gate, and historical records.
   - Checklist mutations (`AssessQuestion`, `UpdateEvidenceSlot`, `LinkEvidenceToSlot`, `LinkFindingToQuestion`, `UpdateAuthorizationGate`) call `EnsureEditablePilotAuditAsync` (`L1168–1192`), which intentionally restricts V1 mutations to `"HEALTH_CENTER"`.
4. **Frontend Rendering & Workflows (`frontend/src/`):**
   - `StandardsCatalogView.tsx:45–49, 468–514` fetches `fetchOfficialChecklistCatalog('HEALTH_CENTER')` into a read-only panel separate from ISO standards.
   - `HealthCenterRequirementsGuide.tsx:60` fetches `fetchHealthCenterRequirementsGuide()` for the HC Representative portal.
   - `QualityManagerAuditList.tsx:406–414` enables the Checklist action button exclusively when `a.organizationalUnitCode === 'HEALTH_CENTER'`.
   - `AuditChecklistModal.tsx` renders `AuditChecklistWorkspaceDto` using `<ChecklistQuestionCard />` and `<ChecklistEvidenceSlotCard />`, gating mutations on `isHealthCenter` (`L176–177`).
5. **Audit, Evidence & Submissions Integration:**
   - Evidence uploaded via `EvidenceWorkspaceModal` (`.bin` with `PendingScan` -> `Passed` gate) or promoted from `HealthCenterSubmissionsWorkspace` (`SubmissionService` -> `HealthCenterSubmission`) becomes selectable in `<ChecklistEvidenceSlotCard />` (`LinkEvidenceToSlotAsync`, L496–499).
   - Question findings link via `AuditFinding.ChecklistQuestionId` (`Entities.cs:630–634`) and `AuditChecklistFindingLink` (`InstitutionalChecklistEntities.cs:363–398`).
6. **Reporting (`Services/AuditReportService.cs` & `AuditReportModal.tsx`):**
   - `AuditReportService.AssembleReportAsync` (`L691–693`) calls `_checklistService.BuildReportAppendixAsync(auditId)` (`InstitutionalChecklistService.cs:996–1091`), assembling domain/question/evidence-slot summaries and `AuditAuthorizationGate` provenance into `OfficialAuditReportDto.ChecklistAppendix`.
   - `FinalizeOfficialReportAsync` (`AuditReportService.cs:77–198`) writes `ChecklistId`, `ChecklistVersion`, `ContentSha256`, and serialized `SnapshotPayloadJson` to `OfficialAuditReport`.

---

## 5. Entity, Relationship, and Native JSON Invariant Analysis

### 5.1 Observed Entities vs. Validator Coverage

| Entity (`InstitutionalChecklistEntities.cs`) | Key Fields Observed | EF `OnModelCreating` Constraints (`IsoDbContext.cs`) | Native JSON Validation Observed (`JsonIntegrityValidator.cs`) |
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

### 5.2 Native JSON Integrity Categories & Required Application Invariants

Confirmed finding: `JsonIntegrityValidator.cs` (`L911–952, L1212–1550`) currently omits composite unique checks and immutability/delete-prevention guards for checklist and assessment entities. However, EF Core relational indexes should **not** be copied mechanically without evaluating Native JSON semantics. Four distinct integrity categories apply:

1. **Structural Foreign-Key Validation (Already Partially Present):**
   - Parent references (`ChecklistId`, `DomainId`, `QuestionId`, `RequiredEvidenceItemId`, `AuditId`, `EvidenceDocumentId`, `EvidenceVersionId`, `AuditFindingId`) must resolve to existing records.
   - *Gap:* Cross-consistency between `AuditChecklistAssessment.ChecklistId` and `Question.Domain.ChecklistId` (ensuring an assessment does not mix questions from a different checklist version) is not currently validated.
2. **Composite Uniqueness (Essential Business-Key Invariants):**
   - The Native JSON validator **must** enforce business-key uniqueness where duplicates would corrupt domain lookup, assessment aggregation, or active evidence links:
     - `InstitutionalChecklist`: `(ChecklistCode, Version)`
     - `InstitutionalAuditDomain`: `(ChecklistId, DomainCode)`
     - `InstitutionalChecklistQuestion`: `(DomainId, QuestionCode)` (and checklist-wide `QuestionCode` uniqueness across a single `ChecklistId` if used as a stable code)
     - `InstitutionalRequiredEvidenceItem`: `(DomainId, EvidenceCode)`
     - `InstitutionalQuestionRequiredEvidence`: `(QuestionId, RequiredEvidenceItemId)`
     - `AuditChecklistAssessment`: `(AuditId, QuestionId)`
     - `AuditChecklistEvidenceSlotObservation`: `(AuditId, RequiredEvidenceItemId)`
     - `AuditChecklistEvidenceLink`: active-only `(AuditId, RequiredEvidenceItemId, EvidenceVersionId)` where `IsActive == true`
     - `AuditChecklistFindingLink`: `(AuditId, QuestionId, AuditFindingId)`
3. **Immutability and Delete Protection (Critical for Historical Integrity):**
   - Once an `InstitutionalChecklist` has `Status == "Approved"` (or is referenced by any `Audit`, `AuditChecklistAssessment`, or `OfficialAuditReport`), its metadata, domains, questions, required evidence items, and question-evidence links **must be immutable and non-deletable** (new catalogue revisions create a new `Version`, never mutating published rows in place).
   - Delete protection (`Restrict` semantics) must prevent deleting any `InstitutionalChecklist`, `Domain`, `Question`, or `RequiredEvidenceItem` referenced by assessments, observations, links, or reports, and prevent deleting `AuditChecklistAssessment` or `AuditChecklistEvidenceSlotObservation` rows belonging to closed/finalized audits.
4. **EF Relational Constraints Not Directly Needed as Runtime JSON Validators:**
   - Purely positional/display indexes such as `(ChecklistId, SequenceOrder)` on domains and `(DomainId, SequenceInDomain)` on questions/evidence are **deterministic importer/display invariants** rather than concurrency-sensitive business keys. Enforcing them in the catalogue importer (plus optional validation) is sufficient; they do not represent equivalent runtime corruption hazards to `(AuditId, QuestionId)` or published-catalogue immutability.

---

## 6. Catalogue Compatibility Assessment

Testing the existing model against `docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json`:

| V2 Catalogue Dimension | Source Requirement | Existing Model Support | Compatibility Verdict |
|---|---|---|---|
| **39 Unique Domains** (`9` Common + `30` Entity-Specific) | `Shared` stored once; `UnitSpecific` scoped to 8 entity codes | `InstitutionalAuditDomain` supports `DomainScope` (`Shared`/`UnitSpecific`), `ApplicableUnitCode` (`<= 50` chars; longest code `ADMISSIONS_REGISTRATION` is `23` chars), and `SequenceOrder` (`1..39` per `ChecklistId`) | **Compatible** |
| **72 Unique Questions** (`24` Common + `48` Entity-Specific) | Preserve exact Arabic text, codes (`A01-Q01`, `LIB-01-Q01`, etc.), domain & global sequence | `InstitutionalChecklistQuestion` supports `QuestionCode`, `SequenceInDomain`, `SequenceGlobal`, `QuestionTextAr` (`[MaxLength(1000)]`), optional `QuestionTextEn` | **Compatible** *(optional provenance/translation metadata fields are design options, not hard schema prerequisites)* |
| **83 Unique Evidence Items** (`28` Common + `55` Entity-Specific) | Preserve exact Arabic labels (`اشتراكات`, `تقارير التحديث`, etc.) without deduplicating across domains | `InstitutionalRequiredEvidenceItem` keys on `(DomainId, EvidenceCode)` and does not enforce uniqueness on `EvidenceNameAr`; identical labels in `LIB-03` and `LIB-04` store cleanly under distinct `EvidenceCode`s (`LIB-03-E01/E02`, `LIB-04-E01/E02`) | **Compatible** |
| **8 Entity Sections -> `OrganizationalUnits`** | `COLLEGES`, `LIBRARY`, `COMPUTER_CENTER`, `HEALTH_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN` | `scripts/init_schema_and_seed.sql:235–241` seeds `6` starter units (`PRESIDENCY`, `DEAN_QUALITY`, `FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`, `HEALTH_CENTER`); `6` of the `8` V2 entity codes are absent from this starter seed | **Registry-Alignment Gap** *(starter SQL seed is not the authoritative university registry; requires approved unit list)* |
| **ISO Boundary (`No IsoClauseHint` Guess)** | `IsoClauseHint` must be `null` / empty unless authoritatively mapped | `IsoClauseHint` is nullable `string?` (`InstitutionalChecklistEntities.cs:143, 187`); V2 JSON omits it | **Compatible** *(V1 seed hints must not be copied into V2)* |
| **Catalogue Provenance & Cover Status** | Distinguish `PROJECT_OWNER_SELECTED` vs `OFFICIAL_VERSION_FOR_APPROVAL` vs separate ratification decree | `InstitutionalChecklist` already has `SourceDocumentName`, `SourceFormCode`, `SourceSha256`, `Status`, `PublishedAtUtc`, `TitleAr/En`, `DescriptionAr/En` | **Compatible / Minimal Metadata** *(see Section 11.4 on avoiding unnecessary schema expansion)* |

---

## 7. Source Integrity Findings

Direct verification of [`docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json`](file:///c:/Users/moham/Desktop/ISO%20Frontend/docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json):

1. **Verified Counts:**
   - Common layer (`p. 3`): `9` domains, `24` questions, `28` evidence items.
   - Entity-specific layer (`pp. 4–6`): `8` profiles (`COLLEGES` 4/8/8, `LIBRARY` 4/7/7, `COMPUTER_CENTER` 3/6/6, `HEALTH_CENTER` 4/7/8, `ADMISSIONS_REGISTRATION` 4/6/8, `PROCUREMENT` 4/6/8, `SCIENTIFIC_RESEARCH` 4/5/6, `PRESIDENCY_DIWAN` 3/3/4) totaling `30` domains, `48` questions, `55` evidence items.
   - Combined unique inventory: `39` domains, `72` questions, `83` evidence items.
2. **Library `LIB-04` Duplicate Evidence Anomaly (Open Decision):** Under `LIBRARY` (`p. 4`), `LIB-03` (*المصادر الإلكترونية*) lists `LIB-03-E01` (`اشتراكات`) and `LIB-03-E02` (`تقارير التحديث`), and `LIB-04` (*رضا المستفيدين*) repeats identical labels (`LIB-04-E01` `اشتراكات` and `LIB-04-E02` `تقارير التحديث`). Both are preserved verbatim with `source_note` and logged in `reported_anomalies` (`PRESERVE_AND_REQUEST_CATALOGUE_OWNER_REVIEW`). They must **not** be silently renamed.
3. **Missing English Translations:** All `72` questions and `83` evidence items carry `translation_en: null` and `translation_status: "NOT_PROVIDED_BY_SOURCE"`. English UI labels should not be fabricated as authoritative catalogue text.
4. **Approval / Ratification Boundary:** `source.cover_status_ar` is `"نسخة رسمية للاعتماد"`, `source_selection_status` is `"PROJECT_OWNER_SELECTED"`, and `institutional_ratification_reference` is `null`. No separate ratification decree, approval signature, or effective date is evidenced in the PDF.
5. **ISO Normative Boundary:** `import_rules.normative_iso_clause_mapping` is `"NOT_INCLUDED"` and `do_not_infer_clause_numbers` is `true`. Future clause-level mapping requires an authoritative ISO 21001:2025 clause text and a separately reviewed crosswalk.
6. **Domain-Level Evidence Grouping (Open Decision, Not a Defect):** The PDF groups required evidence per domain table rather than per individual question (`EVIDENCE_BUNDLE_AT_DOMAIN_LEVEL`). The V1 seed's domain-wide all-to-all links in `CreateQuestionRequiredEvidenceLinks` reflect an **implementation interpretation** of this domain-level grouping rather than an explicit university question-to-evidence matrix. Until the catalogue owner confirms otherwise, domain-level evidence grouping must be preserved without inventing 1:1 mappings.

---

## 8. Historical Integrity & Catalogue Snapshot Design

### 8.1 Confirmed Current State

Direct inspection of `Entities.cs`, `InstitutionalChecklistEntities.cs`, `InstitutionalChecklistService.cs`, `AuditReportService.cs`, and `JsonIntegrityValidator.cs` confirms:

1. **`Audit` has no direct institutional `ChecklistId` binding:** `Audit` (`Entities.cs`) stores `OrganizationalUnitId`, `StandardId`, status, and schedule fields, but no `InstitutionalChecklistId`.
2. **`AuditScopeSnapshot` freezes normative ISO scope only:** `AuditScopeSnapshot` (`Entities.cs`) freezes `IsoStandard` / `IsoClause` / `IsoRequirement` scope; it does **not** establish an institutional checklist snapshot.
3. **`AuditChecklistAssessment` stores checklist ID/version and question ID:** `AuditChecklistAssessment` (`InstitutionalChecklistEntities.cs:228–235`) records `ChecklistId`, `ChecklistVersion`, and `QuestionId`, while `AuditChecklistEvidenceSlotObservation` and `AuditChecklistEvidenceLink` record `RequiredEvidenceItemId`, and `AuditFinding` records `ChecklistQuestionId`.
4. **`GetAuditChecklistWorkspaceAsync` resolves the active checklist globally:** `InstitutionalChecklistService.GetAuditChecklistWorkspaceAsync` (`L154–340`) calls `LoadActiveChecklistAsync()` (`L1100–1111`), which selects the first `IsActive` checklist ordered by `PublishedAtUtc ?? CreatedAtUtc`. Activating a V2 `InstitutionalChecklist` would immediately switch **all non-finalized V1 audits** to V2 domains/questions/evidence, orphaning V1 `AuditChecklistAssessment` rows.
5. **Finalized Reports:** When `OfficialAuditReport.ReportStatus == "Finalized"`, `JsonIntegrityValidator` (`L1308–1341`) protects `SnapshotPayloadJson` as immutable, and `AuditReportService.AssembleReportAsync` (`L254–273`) returns the frozen snapshot—except `catch (JsonException)` (`L269–272`) silently falls back to live assembly if deserialization fails.
6. **Additive Schema Compatibility (`JsonEntitySerializer.cs:43–61, 170–176`):** `System.Text.Json` tolerates missing properties on older JSON files when `SchemaVersion` remains `"1.0.0"`. Bumping `SchemaVersion` without migration throws `JsonSchemaVersionMismatchException` at startup (`FileSystemJsonStore.cs:131–139`).

### 8.2 Snapshot Design Comparison (Option A vs. Option B)

| Criterion | Option A: Audit-Bound Immutable Checklist Reference/Version | Option B: Audit-Bound Immutable JSON Snapshot |
|---|---|---|
| **Mechanism** | Bind `Audit` (or first checklist initialization, falling back for legacy V1 audits) to a specific `InstitutionalChecklistId` + `Version`, and enforce **strict immutability & delete-protection** on any published/referenced `InstitutionalChecklist` and its child domains/questions/evidence/links. | Serialize a full copy of the applicable domains, questions, evidence items, and links into a new `SnapshotPayloadJson` field or `AuditChecklistSnapshot` table per audit. |
| **Schema & Storage Overhead** | **Minimal:** One additive nullable `InstitutionalChecklistId` on `Audit` (plus `SchemaVersion = "1.0.0"` compatibility); zero duplicated catalog payloads across audits. | **Higher:** Duplicates 30–39 domains, ~30–72 questions, and ~35–83 evidence items per audit, or requires a new entity/JSON file. |
| **Protection Against V2 Activation Drift** | **Complete**, provided `GetAuditChecklistWorkspaceAsync` and `BuildReportAppendixAsync` resolve `audit.InstitutionalChecklistId` (never global `LoadActiveChecklistAsync()`) and published checklists cannot be edited in place. | **Complete**, even if catalog rows were later mutated. |
| **V1 Record Compatibility** | **Seamless:** Existing V1 audits with `InstitutionalChecklistId == null` resolve deterministically from their existing `AuditChecklistAssessment.ChecklistId` or the preserved `v1.0` `ZU_OFFICIAL_INTERNAL_AUDIT_BOOK` record. | Requires backfilling snapshot payloads for existing in-flight V1 audits or maintaining a dual-path fallback anyway. |
| **Finalized Report Preservation** | `OfficialAuditReport.SnapshotPayloadJson` already freezes the finalized report independently at finalization time. | Redundant with `OfficialAuditReport.SnapshotPayloadJson` once finalized. |

### 8.3 Minimum Safe Recommendation

**Recommend Option A (Audit-Bound Immutable Checklist Reference/Version)** as the minimum safe design:

1. Preserve `V1` (`ZU_OFFICIAL_INTERNAL_AUDIT_BOOK`, `Version = "1.0"`) untouched and non-deletable in storage.
2. Add an optional `InstitutionalChecklistId` (`Guid?`, additive under `SchemaVersion = "1.0.0"`) to `Audit`, populated when checklist work begins (or audit scope is ratified) from the active checklist at that moment.
3. Update `GetAuditChecklistWorkspaceAsync` and `BuildReportAppendixAsync` to load `audit.InstitutionalChecklistId`—never the global `LoadActiveChecklistAsync()`—with deterministic fallback for legacy V1 audits (`existing AuditChecklistAssessment.ChecklistId` -> preserved `v1.0` checklist).
4. Enforce **strict immutability and delete protection** in `JsonIntegrityValidator` for any `Approved` or audit-referenced `InstitutionalChecklist` and its child entities.
5. Remove the silent `catch (JsonException)` fallback in `AuditReportService.AssembleReportAsync` (`L269–272`) for `Finalized` reports so finalized snapshots fail closed rather than silently recomputing.

Option B (a new snapshot table or duplicate JSON payload on `Audit`) is **not** justified unless a future requirement demands mutable in-place editing of already-published checklists.

---

## 9. Entity-Specific UX & Source Coverage Assessment

In accordance with `V2-ADR-002` and `V2_ENTITY_SPECIFIC_EXPERIENCE_ARCHITECTURE.md`, V2 targets purpose-built experiences for supported entities rather than cloning `HealthCenterSubmissionsWorkspace`. However, **specific KPIs, submission fields, and entity workflow rules are not yet approved by the university/project owner** and are therefore marked below as **Engineering Hypotheses / Pending Approved Requirements** rather than committed specifications.

| Entity (`unit_code`) | Confirmed V2 Source Profile (`pp. 4–6`) | UX Activation Status | Confirmed Domain Scope / Registry Status | Pending UX & Workflow Decisions (Not Yet Approved) |
|---|---|---|---|---|
| **1. `HEALTH_CENTER`** (المركز الصحي) | `4` specific domains (`H01`–`H04`), `7` questions, `8` evidence + `9` common = `13/31/36` | **Active V1 Pilot (Retain & Isolate)** | Present in `scripts/init_schema_and_seed.sql`; V1 pilot UX & `ROLE_HEALTH_CENTER_REP` active. | Decouple shared components from hardcoded `'HEALTH_CENTER'` defaults into an isolated `entities/health-center/` module without V1 regression. |
| **2. `COLLEGES`** (الكليات) | `4` specific domains (`COL-01`–`COL-04`), `8` questions, `8` evidence + `9` common = `13/32/36` | **DEFERRED (`DEFERRED_PENDING_PROJECT_OWNER_COLLEGE_UX_DECISION`)** | Catalogue data preserved in V2 storage (`UiDeferred = true`). | **Do not design or activate College operational UI** until project owner resolves shared vs. per-college UX (`V2-ADR-011`). |
| **3. `LIBRARY`** (المكتبة) | `4` specific domains (`LIB-01`–`LIB-04`), `7` questions, `7` evidence + `9` common = `13/31/35` | **Planned V2 Entity** | Missing from starter SQL seed (**registry-alignment gap**); contains open `LIB-04` duplicate-label anomaly. | Entity-specific KPIs, submission fields, and `LIB-04` review indicator are **pending approved entity-owner requirements**. |
| **4. `COMPUTER_CENTER`** (مركز الحاسوب) | `3` specific domains, `6` questions, `6` evidence + `9` common = `12/30/34` | **Planned V2 Entity** | Missing from starter SQL seed (**registry-alignment gap**). | Entity-specific KPIs, technical evidence metadata, and submission workflow are **pending approved entity-owner requirements**. |
| **5. `ADMISSIONS_REGISTRATION`** (القبول والتسجيل) | `4` specific domains, `6` questions, `8` evidence + `9` common = `13/30/36` | **Planned V2 Entity** | Missing from starter SQL seed (**registry-alignment gap**). | Entity-specific KPIs, registrar submission fields, and workflow are **pending approved entity-owner requirements**. |
| **6. `PROCUREMENT`** (المشتريات) | `4` specific domains, `6` questions, `8` evidence + `9` common = `13/30/36` | **Planned V2 Entity** | Missing from starter SQL seed (**registry-alignment gap**). | Entity-specific KPIs, procurement submission fields, and workflow are **pending approved entity-owner requirements**. |
| **7. `SCIENTIFIC_RESEARCH`** (البحث العلمي) | `4` specific domains, `5` questions, `6` evidence + `9` common = `13/29/34` | **Planned V2 Entity** | Missing from starter SQL seed (**registry-alignment gap**). | Entity-specific KPIs, research dossier fields, and workflow are **pending approved entity-owner requirements**. |
| **8. `PRESIDENCY_DIWAN`** (ديوان الرئاسة) | `3` specific domains, `3` questions, `4` evidence + `9` common = `12/27/32` | **Planned V2 Entity** | Missing from starter SQL seed (**registry-alignment gap**); relationship to seeded `PRESIDENCY` (`11111111-...`) requires owner confirmation. | Entity-specific KPIs, submission fields, and `PRESIDENCY` vs. `PRESIDENCY_DIWAN` mapping are **pending approved university decisions**. |

---

## 10. Classified Findings: V1 Defects vs. Intentional V1 Constraints vs. V2 Gaps

### Category A — Actual V1 Integrity Risks & Technical Defects

1. **`P0` Risk — Global Active Checklist Lookup Instead of Audit-Bound Reference (`InstitutionalChecklistService.cs:154–340, 1100–1111`):**
   - `Audit` has no `InstitutionalChecklistId`, `AuditScopeSnapshot` freezes normative ISO scope only, and `GetAuditChecklistWorkspaceAsync` calls `LoadActiveChecklistAsync()`. While harmless when only one `v1.0` checklist exists, it is a latent historical-integrity defect as soon as a `v2.0` checklist is activated.
2. **`P1` Gap — Native JSON Validator Omits Checklist Uniqueness & Immutability Guards (`JsonIntegrityValidator.cs:911–952, 1212–1550`):**
   - Enforces PK and single-parent FK checks, but lacks composite uniqueness checks (`(ChecklistCode, Version)`, `(AuditId, QuestionId)`, `(AuditId, RequiredEvidenceItemId)`, active `AuditChecklistEvidenceLink` uniqueness) and immutability/delete-protection rules for published checklists and assessments.
3. **`P2` Risk — Silent Fallback on Finalized Report Deserialization (`AuditReportService.cs:269–272`):**
   - `catch (JsonException)` on `OfficialAuditReport.SnapshotPayloadJson` falls back to live re-assembly instead of failing closed.
4. **`P2` Risk — Case-Sensitive `ApplicableUnitCode` Comparison (`InstitutionalChecklistService.cs:1121`) & Unchecked `RecordsSha256` on Envelope Load (`JsonEntitySerializer.cs:185–192`):**
   - `d.ApplicableUnitCode == unitCode` uses ordinal case-sensitive equality in LINQ-to-Objects; `JsonEntitySerializer` verifies `RecordCount` on load but does not recompute `RecordsSha256`.
5. **`P3` Limitation — `IsoClauseHint` `[MaxLength(150)]` (`InstitutionalChecklistEntities.cs:144, 188`):**
   - Would truncate if future authoritative multi-clause crosswalk strings exceed 150 characters (not needed for V2 where `IsoClauseHint` is `null`).

### Category B — Intentional V1 Pilot Constraints (Valid in V1, V2 Blockers)

6. **`V2-Blocker` — Intentional `HEALTH_CENTER` Pilot Enforcement:**
   - `InstitutionalChecklistService.EnsureEditablePilotAuditAsync` (`L1179–1182`), `LinkEvidenceToSlotAsync` (`L496–499`), `SubmissionService` (`L59, 109, 157, 219, 243, 1475`), `OfficialAuditReportRecommendation` defaults (`InstitutionalChecklistEntities.cs:695, 699`, `InstitutionalChecklistService.cs:963–964`), and frontend gates (`QualityManagerAuditList.tsx:274–279, 366–425`, `AuditChecklistModal.tsx:176–177`, `AuditScopeModal.tsx:56–65`, `AuditReportModal.tsx:117`, `App.tsx:983, 1319–1404`, `SubmissionReviewModal.tsx:186`) intentionally enforce the approved V1 single-unit pilot boundary. They are **not** V1 production defects, but they **must** be generalized before V2 multi-entity activation.
7. **`V2-Blocker` — Intentional V1 `13/31/36` Seed & Empty-Store Guard (`InstitutionalChecklistCatalogSeed.cs:15–150`, `FileSystemJsonStore.cs:163–175`):**
   - Seeding only `A01`–`A09` + `H01`–`H04` when `InstitutionalChecklists` and `InstitutionalAuditDomains` are empty matches V1 pilot requirements, but blocks loading V2 (`39/72/83`) into an existing V1 store and uses `Guid.NewGuid()` (`L166`) for question-evidence links instead of deterministic IDs.
   - `InstitutionalChecklistCatalogSeed.cs:56–150` also includes advisory `IsoClauseHint` strings and `AuditChecklistModal.tsx` / `AuditReportModal.tsx` / `StandardsCatalogView.tsx` include V1 literals (`"2026/2027"`, `(13/31/36)`) that must not be carried into V2.

### Category C — V2 Readiness Gaps & Open Source Questions

8. **Registry-Alignment Gap (`scripts/init_schema_and_seed.sql:235–241`):**
   - The starter SQL seed defines `6` units (`PRESIDENCY`, `DEAN_QUALITY`, `FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY`, `HEALTH_CENTER`). This is **not** proof that `LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, or `PRESIDENCY_DIWAN` do not exist in ZU; it is a starter-seed alignment gap requiring an approved university organizational unit list.
9. **Open Catalogue Questions (Not Defects):**
   - Domain-level evidence grouping (`CreateQuestionRequiredEvidenceLinks` interpretation vs. explicit question-evidence matrix) and `LIB-04` repeated evidence labels (`اشتراكات`, `تقارير التحديث`) remain **open** for catalogue-owner confirmation.

---

## 11. Proposed Target Architecture (Minimal Maintainable Design)

1. **Catalogue Versioning & Audit Binding (Option A — Minimum Safe Design):**
   - Preserve `V1` (`ZU_OFFICIAL_INTERNAL_AUDIT_BOOK`, `Version = "1.0"`) untouched.
   - Add nullable `InstitutionalChecklistId` (`Guid?`) to `Audit` (`SchemaVersion` remains `"1.0.0"`), binding each V2 audit to its checklist version at creation/checklist start while preserving full backward compatibility for existing V1 audits.
   - Enforce `GetAuditChecklistWorkspaceAsync` and `BuildReportAppendixAsync` to resolve the audit's bound checklist rather than `LoadActiveChecklistAsync()`.
2. **Native JSON Invariants & Fail-Closed Reporting:**
   - Implement business-key composite uniqueness, published-checklist immutability, and delete-protection guards in `JsonIntegrityValidator.cs` (Section 5.2).
   - Remove the silent `JsonException` fallback for `Finalized` `OfficialAuditReport.SnapshotPayloadJson`.
3. **Deterministic V2 Catalogue Importer & Preserved Source Fidelity:**
   - Build an idempotent importer for `docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json` (`39/72/83`) using deterministic GUIDs (e.g., UUIDv5 / namespace hash of `(ChecklistCode, Version, Code)`), keeping `IsoClauseHint = null`, preserving `LIB-04` verbatim, and retaining domain-level evidence grouping until an owner-approved matrix states otherwise.
4. **Minimal Provenance & Avoid Unnecessary Schema Expansion:**
   - Existing `InstitutionalChecklist` fields (`ChecklistCode`, `Version`, `TitleAr`, `TitleEn`, `SourceDocumentName`, `SourceFormCode`, `SourceSha256`, `Status`, `IsActive`, `PublishedAtUtc`, `DescriptionAr/En`) already cover core provenance.
   - Fields such as `SourcePagePdf`, `TranslationStatus`, `SourceSelectionStatus`, `DocumentCoverStatus`, and `EntityExperienceProfile` are **design options, not approved requirements**. Avoid adding speculative columns/tables unless a concrete runtime workflow demonstrates the need; prefer minimal additive metadata or configuration mappings where justified.
5. **Entity Capability Generalization & Deferred `COLLEGES` Boundary:**
   - Replace hardcoded `"HEALTH_CENTER"` checks with server-enforced unit capability and role checks aligned with approved `V2-ADR-008` decisions, keeping `COLLEGES` operational UI strictly blocked/deferred (`V2-ADR-011`).
   - Refactor shared frontend primitives into `shared/` and build entity-specific workspaces under `entities/` strictly from approved entity requirements.
6. **Strict ISO & AI Boundaries:**
   - Keep `IsoClause` / `IsoRequirement` isolated from institutional checklists (`IsoClauseHint = null`) and keep AI strictly optional, local, and advisory (`V2-ADR-009`).

---

## 12. Implementation Sequence (De-Risked & Unblocked)

Foundational work (steps 1–3) is ordered so that unrelated safe foundations are **not** blocked by pending entity-specific UX or `COLLEGES` decisions:

| Phase | Scope | Prerequisites / Unblocking Rule | Key Acceptance Criteria |
|---|---|---|---|
| **1. Checklist Binding & Snapshot Design (`V2-02a`)** | Resolve historical checklist binding (`Audit.InstitutionalChecklistId`, Option A) and fail-closed `OfficialAuditReport` finalization. | None (safe foundation; no pending university decisions required). | `GetAuditChecklistWorkspaceAsync` and `BuildReportAppendixAsync` resolve the audit-bound checklist; existing V1 audits resolve cleanly to `v1.0` without drift when `v2.0` is added; finalized reports fail closed on corrupt snapshot JSON. |
| **2. Native JSON Invariants & Compatibility (`V2-02b`)** | Specify and enforce Native JSON business-key uniqueness, published-catalogue immutability, delete protection, and `SchemaVersion = "1.0.0"` backward compatibility. | Phase 1. | `JsonIntegrityValidator` enforces the invariants in Section 5.2; `Approved`/referenced checklists cannot be mutated or deleted; existing V1 JSON state files load cleanly. |
| **3. V2 Catalogue Importer & Source Validation (`V2-03`)** | Implement deterministic importer for `zu_university_internal_audit_catalogue_iso21001_2025.json` (`39/72/83`) alongside preserved `v1.0` (`13/31/36`), plus approved organizational unit alignment. | Phases 1–2. *(Does **not** block on `COLLEGES` UX or entity KPIs; preserves domain-level evidence grouping & `LIB-04` verbatim unless owner supplies erratum/matrix prior to import.)* | Imported `v2.0` matches exact `39/72/83` counts with deterministic GUIDs, `IsoClauseHint == null`, `v1.0` untouched, `COLLEGES` marked UI-deferred, and unit registry aligned with approved university list. |
| **4. Entity Capability & Authorization Generalization (`V2-04`)** | Replace hardcoded `"HEALTH_CENTER"` backend/frontend gates with generalized unit-capability & authorization policies. | Phase 3 + approved `V2-ADR-008` role decisions + approved unit list. | Multi-entity authorization enforces strict cross-unit isolation (`403`), blocks `COLLEGES` operational mutations (`403`/`409`), and preserves V1 `HEALTH_CENTER` & Quality Officer lifecycle. |
| **5. Unique Entity-Specific UX (`V2-05` / `V2-06`)** | Extract shared UI shell (`HEALTH_CENTER` isolated) and implement unique entity-specific workspaces from approved requirements. | Phase 4 + approved per-entity UX/KPI/submission specs. *(`COLLEGES` UX remains deferred.)* | Each active non-college entity has its approved navigation, dashboard, checklist workspace, submission flow, and report terminology without cloning HC pages. |
| **6. Full Verification & Release (`V2-07`)** | End-to-end backend, frontend, Native JSON restart persistence, RTL/LTR visual, security, accessibility, and local Release verification. | Phase 5. | All `.NET`, Python, Vitest, and multi-entity Playwright suites pass in isolated local environments with zero Critical/High defects. |

---

## 13. Test Strategy

All future verification must execute in isolated local environments (never against production hosts or databases):

1. **Catalogue & Importer Tests (`.NET` & Python):** Verify `v2.0` totals (`39` domains, `72` questions, `83` evidence items), deterministic GUIDs across repeated runs, `Common` (`9/24/28`) + per-entity counts for all `8` profiles, `IsoClauseHint == null`, verbatim `LIB-04` preservation, and coexistence with `v1.0` (`13/31/36`).
2. **Data Integrity & Snapshot Tests (`.NET` / Native JSON):** Verify Section 5.2 composite uniqueness invariants, rejection of mutations/deletions on `Approved` checklists and `Finalized` reports, fail-closed finalized report loading, and non-drift of in-flight `v1.0` audits after `v2.0` activation.
3. **API & Cross-Entity Security Tests (`.NET`):** Verify `ROLE_QUALITY_MANAGER`, approved entity roles, and non-operational roles across active entities plus blocked `COLLEGES` mutations (`403`/`409`), ensuring zero cross-unit leakage.
4. **Frontend Unit & Component Tests (`Vitest`):** Verify shared shell extraction, `HEALTH_CENTER` isolation, entity-specific components built from approved specs, and deferred `COLLEGES` guard.
5. **End-to-End Browser, RTL/LTR & Persistence Tests (`Playwright`):** Verify full lifecycle across active entities in Arabic RTL and English LTR at `1440x900` and `1024x768`, plus `.NET` process restarts confirming Native JSON and `.bin` persistence.
6. **Release & AI Regression:** Verify `dotnet publish` fail-closed production defaults (`AiServiceSettings.Enabled=false`) and full regression passes.

---

## 14. Open Decisions

The following decisions require project-owner or university confirmation:

1. **College / Faculty UX Model (`V2-ADR-011`, Deferred):** Whether academic colleges share one configurable faculty experience or require separate per-faculty UX. *(Remains deferred; do not design or activate.)*
2. **Authoritative Organizational Unit Registry & `PRESIDENCY` vs. `PRESIDENCY_DIWAN` Mapping:** Supply the approved university unit list to reconcile the `6` starter SQL units with the `8` V2 catalogue entity codes, including whether `PRESIDENCY_DIWAN` maps to `PRESIDENCY` (`11111111-...`) or a distinct child unit.
3. **Question-to-Evidence Mapping Policy:** Confirm whether V2 preserves domain-level evidence grouping (`EVIDENCE_BUNDLE_AT_DOMAIN_LEVEL`) or adopts an owner-reviewed question-to-evidence subset matrix. *(Preserve domain-level grouping until confirmed.)*
4. **Library `LIB-04` Repeated Evidence Labels (`اشتراكات`, `تقارير التحديث`):** Confirm whether `LIB-04` retains those labels verbatim as printed or receives an approved erratum.
5. **V2 Role Expansion Matrix (`V2-ADR-008`) & Entity-Specific UX/KPI Requirements:** Approve unit-level operational roles, KPIs, submission fields, and workflow specifics for the `6` new active non-college entities.
6. **Official Bilingual English Catalogue Text & Formal Ratification Decree:** Confirm whether the university will supply reviewed English translations and a formal ratification reference/effective date.
7. **OCR Capability Decision (`V2-ADR-010`):** Confirm whether scanned-PDF OCR is required in V2 or remains deferred.

---

## 15. Final Verdict

**Verdict: `READY WITH CONDITIONS`**

**Reasoning:**
The existing domain schema (`InstitutionalChecklist` through `InstitutionalQuestionRequiredEvidence`) and Native JSON engine structurally accommodate the `39` domains, `72` questions, and `83` evidence items of the selected V2 catalogue without destructive redesign. Safe V2 progression requires addressing the foundational conditions in sequence—without letting unrelated pending university decisions block safe groundwork:

1. Bind audits immutably to a specific `InstitutionalChecklistId` (Option A) and fail closed on finalized report snapshot errors (`Phase 1`).
2. Enforce essential Native JSON uniqueness, published-catalogue immutability, and delete-protection invariants (`Phase 2`).
3. Implement the deterministic `39/72/83` catalogue importer preserving `IsoClauseHint = null`, `LIB-04`, and domain-level evidence grouping while keeping `v1.0` intact (`Phase 3`).
4. Generalize backend authorization and build unique entity-specific UX only after the university/project owner confirms the authoritative unit registry, `V2-ADR-008` roles, and approved entity requirements, while keeping `COLLEGES` UX strictly deferred (`Phases 4–5`).
