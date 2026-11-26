# TASK V2-02-IMP-06 — V2 Catalogue Import & Full Activation Gate Report

## 1. Executive Summary
Stage 6 implements the deterministic, idempotent Zarqa University Internal Audit Catalogue V2 (`Version = "2.0"`) importer, full pre-activation audit inventory gate, and atomic V1-to-V2 supersession transition on branch `v2/planning` (starting from `f15c3c8fe2b54081be5e2d14d39b42d10e3e8ab8`).

**Important Provenance & Operational Boundary:**
- A successful isolated test-store activation is evidence of implementation capability only. It is **not** evidence that the University catalogue was formally ratified (`institutional_ratification_reference = null`, `source_selection_status = PROJECT_OWNER_SELECTED`, `cover_status_ar = "نسخة رسمية للاعتماد"`), and **no** real university, production, or persistent pilot data was imported or modified.
- The original PDF file (`"كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1)(5).pdf"`) was not present in the implementation workspace; only its verified JSON transcription (`docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json`) was present and validated, so no PDF asset was fabricated or committed.

---

## 2. Source Validation & Inventory Counts
`V2CatalogueImportService` validates `docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json` against:
- `catalogue_id == "ZU_INTERNAL_AUDIT_CATALOGUE_ISO21001_2025"`
- `source.file_name == "كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1)(5).pdf"`
- `source.sha256 == "b73978afe0f628514d2b316042f621103305422bf61b36775b83c636433294a3"`
- `source.pdf_page_count == 10`, `source.file_size_bytes == 396258`

Verified inventory counts:
- **Common layer:** `9` domains (`DomainScope = "Shared"`, `ApplicableUnitCode = null`), `24` questions, `28` evidence items.
- **Entity-specific layer:** `30` domains (`DomainScope = "UnitSpecific"`), `48` questions, `55` evidence items across 8 profiles in exact source order:
  - `COLLEGES`: `4` / `8` / `8` (historical source `ui_status = DEFERRED_PENDING_PROJECT_OWNER_COLLEGE_UX_DECISION`; current supervisor direction `CollegeUxDecisionStatus = REQUIRED_PER_SUPERVISOR_DIRECTION` — shared React app with distinct per-college workspace using the shared `13/32/36` `COLLEGES` projection; UX not yet implemented in Stage 6)
  - `LIBRARY`: `4` / `7` / `7` (duplicate labels `"اشتراكات"` and `"تقارير التحديث"` preserved separately under `LIB-03` and `LIB-04`)
  - `COMPUTER_CENTER`: `3` / `6` / `6`
  - `HEALTH_CENTER`: `4` / `7` / `8` (Common + Health Center projection = `13` / `31` / `36`)
  - `ADMISSIONS_REGISTRATION`: `4` / `6` / `8`
  - `PROCUREMENT`: `4` / `6` / `8`
  - `SCIENTIFIC_RESEARCH`: `4` / `5` / `6`
  - `PRESIDENCY_DIWAN`: `3` / `3` / `4`
- **Unique totals:** `39` domains, `72` questions (`SequenceGlobal` `1..72`), `83` evidence items.
- **Source fidelity:** All Arabic text preserved verbatim; `OfficialSourceSection` carries `"PDF p.<page> | <code>"`; missing English translations (`72` questions, `83` evidence items) stored as `string.Empty` (never invented or copied from V1); all `IsoClauseHint` values `null`; `0` inferred `InstitutionalQuestionRequiredEvidence` rows generated; `0` new `OrganizationalUnit` rows created.

---

## 3. Deterministic ID Derivation, Dry-Run & Activation Gate
- **ID Derivation (`DeriveDeterministicGuid`):** RFC 9562 UUIDv8 (explicit big-endian `.NET Guid(bytes, bigEndian: true)`) over SHA-256(`"ZU_ISO_V2_CATALOGUE|ZU_OFFICIAL_INTERNAL_AUDIT_BOOK|2.0|<EntityType>|<SourceCode>"`) first 16 bytes. Zero `Guid.NewGuid()` calls; stable across repeated imports and process restarts with uniqueness guaranteed by the deterministic naming scheme over the catalogue inventory.
- **Dry-Run (`RunDryRunAsync`):** Read-only; produces complete inventory counts, per-profile validation, translation/ISO/Library/Health-Center checks, `ILegacyAuditChecklistBackfillService` audit inventory, activation gate result, `V2CatalogueImportManifest`, and deterministic `DryRunFingerprint`. Verified byte-for-byte zero writes on a disposable `FileSystemJsonStore`.
- **Full Activation Gate:** Reuses `ILegacyAuditChecklistBackfillService.RunDryRunAsync` across **all** audits (bound and unbound) and requires:
  - `ConflictingReferences == 0`, `MissingChild == 0`, `ManualReviewRequired == 0`
  - Every existing audit has `Outcome == ALREADY_BOUND` when `InstitutionalChecklists` is non-empty
  - Single active V1 `1.0` (`Approved`) baseline intact (`MULTIPLE_ACTIVE_CHECKLISTS` impossible)
  - Valid V2 source and no partial/conflicting/inactive V2 record

---

## 4. Transaction Ownership, Rollback & V1 Preservation
- `ExecuteApprovedImportAndActivationAsync` acquires the context-owned transaction via `_db.BeginStorageTransactionAsync(cancellationToken)`, verifies `IJsonTransactionSession` and `_db.HasActiveStorageTransaction`, revalidates `EnsureActiveQualityManagerAsync` and the full Dry-Run + fingerprint inside the transaction (`WorkingState`), captures a detached pre-commit `JsonIsoStateSnapshot` (`CloneDetachedSnapshot`), atomically sets `V1.IsActive = false` and inserts V2 (`IsActive = true, Status = "Approved"`) with all 39/72/83 children, commits once, and runs `ValidateCommit` + `InspectIntegrity`.
- Simulated WAL crash (`SimulateCrashBeforeCommitCompletion = true`) rolls back cleanly and restores V1-only state (`IntegrityVerificationStatus == "Verified"`).
- Pre-existing V1 records, V1 audits, V1 `InstitutionalQuestionRequiredEvidence` links, and finalized report snapshots remain completely unchanged; idempotent re-execution performs zero writes.

---

## 5. Files Changed
1. `backend/ZU.IsoSystem.Api/Services/Compliance/V2CatalogueImportContracts.cs`
2. `backend/ZU.IsoSystem.Api/Services/Compliance/V2CatalogueImportService.cs`
3. `backend/ZU.IsoSystem.Api/Program.cs`
4. `backend/ZU.IsoSystem.Api.Tests/Stage6V2CatalogueImportAndActivationTests.cs`
5. `docs/v2/reviews/TASK_V2-02-IMP-06_V2_CATALOGUE_IMPORT_AND_ACTIVATION_GATE_REPORT.md`

---

## 6. Verification Results
- **Build:** `dotnet build backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-restore` — **Succeeded** (`0 Error(s)`, `1 Warning(s)` — pre-existing `SqlPayloadLexicalScannerTests.cs(180,54): warning CS8625`; 0 new warnings).
- **Stage 6 Focused Tests** (`Stage6V2CatalogueImportAndActivationTests`): **7 passed, 0 failed, 0 skipped**.
- **12-Class Backend Regression Suite** (`Dev04`, `Dev07`, `Dev08`, `Dev09`, `Stage2_2`–`Stage2_5`, `Stage3`, `Stage4`, `Stage5`, `Stage6`): **112 passed, 0 failed, 0 skipped**.

---

## 7. Git & Scope Confirmation
- **Branch / Parent / Main:** `v2/planning`, parent `f15c3c8fe2b54081be5e2d14d39b42d10e3e8ab8`, frozen `main` `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`.
- **Stage 7:** Not started.
- **Open Source Limitations:** Missing English translations (72 questions, 83 evidence items), question-level evidence matrix (`InstitutionalQuestionRequiredEvidence` omitted pending owner decision), Library `LIB-03`/`LIB-04` duplicate labels, and deferred `COLLEGES` UX remain preserved as documented.
