# TASK V2-02-IMP-06.1 — Catalogue Integrity & Deterministic UUID Hardening Report

## 1. Executive Summary
This corrective task hardens Stage 6 (`V2CatalogueImportService` and `V2CatalogueImportContracts`) on branch `v2/planning` (parent `563055ffd9e491f76f66ee59297a36ff470796bf`) across three specific issues:

1. **Correction A (RFC 9562 UUIDv8 & .NET Byte Ordering):** Replaced `0x50` / `new Guid(bytes)` with RFC 9562 UUIDv8 (`(bytes[6] & 0x0F) | 0x80`, `(bytes[8] & 0x3F) | 0x80`, `new Guid(bytes, bigEndian: true)`).
2. **Correction B (Pinned Source JSON SHA-256):** Pinned `ExpectedSourceJsonSha256 = "92afdfe7546a1429f4fcffe06b2894cf6e25f5e77980d2c5bf09f85fe480b30a"` computed from the raw bytes of `docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json` and enforced it during every Dry-Run and execution (including explicit `SourceJsonPath`).
3. **Correction C (College UX Decision Status):** Replaced the obsolete `DeferredCollegeUxStatus = "DEFERRED_PENDING_PROJECT_OWNER_COLLEGE_UX_DECISION"` representation with `CollegeUxDecisionStatus = "REQUIRED_PER_SUPERVISOR_DIRECTION"` (shared React application with distinct per-college workspace using the shared `13/32/36` `COLLEGES` catalogue profile), while preserving `SourceHistoricalCollegeUiStatus` separately.

**Implementation Completion vs. Production Readiness:** Passing isolated test-store validations establishes implementation correctness only; it is **not** evidence of formal University catalogue ratification (`institutional_ratification_reference = null`) or production activation.

---

## 2. Correction A — RFC 9562 UUIDv8 & Known-Answer Verification
- Canonical preimage preserved verbatim: `ZU_ISO_V2_CATALOGUE|ZU_OFFICIAL_INTERNAL_AUDIT_BOOK|2.0|<EntityType>|<SourceCode>`.
- Uniqueness is guaranteed by the application's deterministic naming scheme over the unique source codes and entity types, and verified across all `1 + 39 + 72 + 83 = 195` catalogue identifiers (`Stage6_1_CorrectionA_Rfc9562UuidV8KnownAnswerAndUniquenessTests`).
- Known-answer results (all passed with version nibble `8` and RFC variant `10xx`):
  - `CHECKLIST | ZU_OFFICIAL_INTERNAL_AUDIT_BOOK` -> `74d0daaf-1061-89ce-a660-4ae49e58e51e`
  - `DOMAIN | COM-01` -> `dccdb052-a395-80f9-9e36-bf6852e3fb9c`
  - `QUESTION | COM-01-Q01` -> `eeae6aba-33b0-8169-ab9d-c0b4ef6bf8b7`
  - `EVIDENCE | COM-01-E01` -> `066c59da-f4fb-841b-91b0-1774bab99efb`

---

## 3. Correction B — Pinned Source JSON SHA-256 & Adversarial Tampering
- Pinned constant: `V2CatalogueImportService.ExpectedSourceJsonSha256 = "92afdfe7546a1429f4fcffe06b2894cf6e25f5e77980d2c5bf09f85fe480b30a"`.
- Original PDF SHA-256 (`b73978afe0f628514d2b316042f621103305422bf61b36775b83c636433294a3`) validation remains independent.
- `Stage6_1_CorrectionB_PinnedSourceJsonSha256_RejectsTamperedContentAndMetadataWithZeroWrites` verified:
  - Approved JSON passes.
  - Arabic question tampering (valid JSON, identical counts) is rejected (`SourceValidationPassed == false`, `ActivationGatePassed == false`, `V2_ACTIVATION_GATE_BLOCKED` even with matching dry-run fingerprint).
  - Source metadata tampering (valid JSON, identical counts) is rejected.
  - Byte-for-byte zero-write guarantee across all isolated storage files after all rejected Dry-Runs and rejected executions.

---

## 4. Correction C — College UX Decision Status
- `V2CatalogueImportManifest.CollegeUxDecisionStatus` reports `"REQUIRED_PER_SUPERVISOR_DIRECTION"`.
- `V2CatalogueImportManifest.SourceHistoricalCollegeUiStatus` preserves `"DEFERRED_PENDING_PROJECT_OWNER_COLLEGE_UX_DECISION"` as historical source metadata.
- `CollegesV2Projection` verifies `13` domains (9 shared + 4 `COLLEGES`-specific), `32` questions, and `36` evidence items without inventing college-specific requirements or claiming College workspaces are already implemented.

---

## 5. Verification Results
- **Build:** `dotnet build backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-restore` — **Succeeded** (`0 Error(s)`, `1 Warning(s)` — pre-existing `SqlPayloadLexicalScannerTests.cs(180,54): warning CS8625`; 0 new warnings).
- **Focused Stage 6 Suite** (`dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Stage6V2CatalogueImportAndActivationTests"`): **7 passed, 0 failed, 0 skipped**.
- **12-Class Backend Regression Suite** (`Dev04`, `Dev07`, `Dev08`, `Dev09`, `Stage2_2`–`Stage2_5`, `Stage3`, `Stage4`, `Stage5`, `Stage6`): **112 passed, 0 failed, 0 skipped**.
- **Full Backend Regression Suite** (`dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build`): **712 passed, 32 failed, 0 skipped (744 total)** (the 32 failures are in `Stage2ClosureRemediationTests`, `Stage2JsonIntegrityGuardTests`, `Dev06AiMasIntegrationTests` Python env, and `HealthCenterRequirementsGuideTests`).

---

## 6. Files Changed & Git Confirmation
1. `backend/ZU.IsoSystem.Api/Services/Compliance/V2CatalogueImportContracts.cs`
2. `backend/ZU.IsoSystem.Api/Services/Compliance/V2CatalogueImportService.cs`
3. `backend/ZU.IsoSystem.Api.Tests/Stage6V2CatalogueImportAndActivationTests.cs`
4. `docs/v2/reviews/TASK_V2-02-IMP-06_V2_CATALOGUE_IMPORT_AND_ACTIVATION_GATE_REPORT.md`
5. `docs/v2/reviews/TASK_V2-02-IMP-06.1_CATALOGUE_INTEGRITY_AND_UUID_HARDENING_REPORT.md`

- **Branch / Parent / Main:** `v2/planning`, parent `563055ffd9e491f76f66ee59297a36ff470796bf`, frozen `main` `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`.
- **Operational Safety & Limitations:** No real university or persistent pilot data modified; original PDF remains unavailable in the workspace; Stage 7 not started.
