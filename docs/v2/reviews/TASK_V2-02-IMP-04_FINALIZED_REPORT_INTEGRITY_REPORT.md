# TASK V2-02-IMP-04 — Finalized Report Snapshot Integrity & Metadata Consistency Report

## 1. Executive Summary
Stage 4 of `TASK V2-02B.1` (`TASK V2-02-IMP-04`) is complete on branch `v2/planning` (parent commit `b1be1d2ac59cad8b58fc72281aec45167ba6c100`). Every persisted `OfficialAuditReport` with `ReportStatus == "Finalized"` is now served exclusively from its immutable `SnapshotPayloadJson`, and `AuditReportService.DeserializeAndValidateFinalizedSnapshot` verifies both:
1. Recomputed canonical SHA-256 content integrity against both `OfficialAuditReport.ContentSha256` and `Section10Approvals.ContentSha256` using the shared canonical projection (`ComputeCanonicalContentSha256`) and persisted `FinalizedByUserId`.
2. Direct, unambiguous persisted-to-DTO metadata consistency across all duplicated summary, status, checklist, timestamp, and sign-off fields on `OfficialAuditReport` vs `OfficialAuditReportDto`.

All failure modes fail closed (`FINALIZED_REPORT_SNAPSHOT_MISSING`, `FINALIZED_REPORT_SNAPSHOT_CORRUPT`, `FINALIZED_REPORT_METADATA_MISMATCH`, or `REPORT_ALREADY_FINALIZED`) with zero live-data fallback across `BuildOfficialReportAsync`, `PreviewOfficialReportAsync`, `ExportOfficialReportAsync("pdf")`, and `ExportOfficialReportAsync("docx")`.

---

## 2. Canonical SHA-256 Helper Extraction
In `backend/ZU.IsoSystem.Api/Services/AuditReportService.cs`:
- Extracted `internal static string ComputeCanonicalContentSha256(OfficialAuditReportDto reportDto, Guid finalizedByUserId)`.
- Preserved the exact anonymous object projection, property names, property order, `JsonSerializer.Serialize(...)` defaults, UTF-8 encoding, and lowercase hexadecimal SHA-256 output previously inline in `FinalizeOfficialReportAsync`:
  - `ReportNumber`
  - `Audit.Id`, `Audit.OrganizationalUnitCode`, `Audit.CurrentStatus`
  - `Section1GeneralInfo`, `Section2AuditScope`, `Section3Methodology`, `Section4Strengths`, `Section5NonConformities`, `Section6OpportunitiesForImprovement`, `Section7Recommendations`, `Section8OverallAssessment`, `Section9Conclusion`, `ChecklistAppendix`
  - `Signatures = reportDto.Section10Approvals.Signatures`
  - `FinalizedBy = finalizedByUserId`
- Updated `FinalizeOfficialReportAsync` to call `ComputeCanonicalContentSha256(reportDto, callerUserId)`.
- Updated `DeserializeAndValidateFinalizedSnapshot` to require non-null/non-empty `persistedReport.FinalizedByUserId`, recompute `ComputeCanonicalContentSha256(frozen, persistedReport.FinalizedByUserId.Value)`, and verify case-insensitive equality against both `persistedReport.ContentSha256` and `frozen.Section10Approvals.ContentSha256` (throwing `TransitionValidationException("FINALIZED_REPORT_METADATA_MISMATCH", ...)` on any mismatch or missing `FinalizedByUserId`).

---

## 3. Persisted `OfficialAuditReport` to `OfficialAuditReportDto` Metadata Mapping Table

| `OfficialAuditReport` Property | `OfficialAuditReportDto` Source / Mapping | Validation Rule in `DeserializeAndValidateFinalizedSnapshot` |
|---|---|---|
| `AuditId` | `frozen.Audit.Id` (and requested `auditId`) | Exact `Guid` equality; fails with `FINALIZED_REPORT_METADATA_MISMATCH` / `FINALIZED_REPORT_SNAPSHOT_CORRUPT`. |
| `ReportNumber` | `frozen.ReportNumber` (& `Section1GeneralInfo.ReportNumber`) | `Ordinal` equality; fails with `FINALIZED_REPORT_METADATA_MISMATCH`. |
| `AuditType` | `frozen.Section1GeneralInfo.AuditTypeCode` | `Ordinal` equality; fails with `FINALIZED_REPORT_METADATA_MISMATCH`. |
| `ReportStatus` | `frozen.ReportStatus` | Must equal `"Finalized"` and `persistedReport.ReportStatus` (`Ordinal`). |
| `ComplianceLevelAr` | `frozen.Section8OverallAssessment.ComplianceLevelAr` | `Ordinal` equality. |
| `ComplianceLevelEn` | `frozen.Section8OverallAssessment.ComplianceLevelEn` | `Ordinal` equality. |
| `InstitutionalRatingAr` | `frozen.Section8OverallAssessment.InstitutionalRatingAr` (nullable if outside `{ممتاز, جيد جداً, جيد, مقبول, ضعيف}`) | Recomputes expected DB rating using `ValidDbInstitutionalRatings`; compares `Ordinal` including `null` semantics. |
| `InstitutionalRatingEn` | `frozen.Section8OverallAssessment.InstitutionalRatingEn` (nullable when `expectedRatingAr == null`) | Compares against `expectedRatingAr != null ? frozen.Section8OverallAssessment.InstitutionalRatingEn : null`. |
| `ChecklistId` | `frozen.ChecklistAppendix?.ChecklistId` | When `HasValue`, requires non-null `ChecklistAppendix` + `Items` and exact `Guid` match; when `null`, requires `ChecklistAppendix == null`. |
| `ChecklistVersion` | `frozen.ChecklistAppendix?.ChecklistVersion` | Exact `Ordinal` match when `ChecklistId.HasValue`; requires `null`/empty when `ChecklistId == null`. |
| `CompliancePercentage` | `frozen.Section8OverallAssessment.CompliancePercentage` | `AreNullableDoublesEqual` (both `null` or `Math.Abs(a - b) <= 1e-6`). |
| `RiskLevelAr` | `frozen.Section8OverallAssessment.RiskLevelAr` | `Ordinal` equality. |
| `RiskLevelEn` | `frozen.Section8OverallAssessment.RiskLevelEn` | `Ordinal` equality. |
| `ConclusionSummaryAr` | `frozen.Section9Conclusion.ConclusionAr` | `Ordinal` equality. |
| `ConclusionSummaryEn` | `frozen.Section9Conclusion.ConclusionEn` | `Ordinal` equality. |
| `AuditorSignOffName` | `frozen.Section1GeneralInfo.AuditorNameAr` | `Ordinal` equality. |
| `TeamLeadSignOffName` | `frozen.Section10Approvals.FinalizedByNameAr` | `Ordinal` equality. |
| `EntityRepresentativeSignOffName` | `frozen.Section10Approvals.Signatures[2].NameAr` (when non-null) | Checked when `persistedReport.EntityRepresentativeSignOffName != null && Signatures.Count > 2`; `null` allowed when no representative name was supplied at finalization. |
| `FinalizedByUserId` | Canonical hash input (`FinalizedBy`) | Required non-null, non-empty `Guid`; used to recompute `ComputeCanonicalContentSha256`. |
| `FinalizedAtUtc` | `frozen.Section10Approvals.FinalizedAtUtc` | Required non-null on both; UTC ticks difference `<= 10` (1 microsecond tolerance for PostgreSQL `timestamptz` precision). |
| `ContentSha256` | `frozen.Section10Approvals.ContentSha256` & recomputed canonical SHA-256 | Required 64-char hex; must match recomputed canonical SHA-256 (`OrdinalIgnoreCase`) on both entity and DTO. |
| `AuthorizationStatusSnapshot` | `frozen.Section1GeneralInfo.AuthorizationGateStatus` | Checked (`Ordinal`) when `AuthorizationStatusSnapshot != null`. |
| `AuthorizationRefSnapshot` | `frozen.Section1GeneralInfo.AuthorizationProgrammeRef` | Checked (`Ordinal`) when `AuthorizationRefSnapshot != null`. |

### Intentionally Unmapped Persisted Fields
- `Id`, `SnapshotPayloadJson`, `CreatedAtUtc`, `UpdatedAtUtc`: Persistence/storage envelope fields not carried as report content in `OfficialAuditReportDto`.
- `AuthorizationGateId`, `AuthorizationCycleSnapshot`, `AuthorizationUnitSnapshot`, `AuthorizationProvenanceSnapshot`, `AuthorizationIssuingAuthoritySnapshot`, `AuthorizationDocTitleSnapshot`, `AuthorizationSourceDocIdSnapshot`, `AuthorizationSourceSha256Snapshot`, `AuthorizationAttestedAtSnapshot`: Persisted authorization gate provenance snapshots stored on `OfficialAuditReport` that are not projected onto `OfficialAuditReportDto`.

---

## 4. Files Modified / Added
- `backend/ZU.IsoSystem.Api/Services/AuditReportService.cs`: Extracted `ComputeCanonicalContentSha256`, `ValidDbInstitutionalRatings`, `AreNullableDoublesEqual`, and expanded `DeserializeAndValidateFinalizedSnapshot` with canonical digest recomputation and full duplicated-metadata verification.
- `backend/ZU.IsoSystem.Api.Tests/Stage2_2FinalizedSnapshotAndFreezeTests.cs`: Updated positive fixture to carry genuine canonical SHA-256, `FinalizedByUserId`, `FinalizedAtUtc`, and matching persisted metadata.
- `backend/ZU.IsoSystem.Api.Tests/Stage2_3RemainingReportFreezeAndSnapshotTests.cs`: Updated positive `SeedAuditAsync` helper to compute genuine canonical SHA-256 and matching metadata.
- `backend/ZU.IsoSystem.Api.Tests/Stage2_4SnapshotAndLifecycleHardeningTests.cs`: Updated positive `SeedAuditAsync`, `RemediationA` uppercase canonical hash case, and `RemediationC` valid-empty case.
- `backend/ZU.IsoSystem.Api.Tests/Stage2_5InitialLifecycleAndRecursiveSnapshotTests.cs`: Updated `SeedFinalizedAuditAsync` and `RemediationB_And_C` nullable case to carry genuine canonical SHA-256 and matching metadata.
- `backend/ZU.IsoSystem.Api.Tests/Stage4FinalizedReportIntegrityTests.cs`: Added Stage 4 Tests A–G covering real `FinalizeOfficialReportAsync` snapshot serving/export, canonical SHA-256 tamper detection, `FinalizedByUserId`/hex case validation, every duplicated metadata mismatch, nullable `InstitutionalRatingAr/En` semantics, missing/malformed snapshot fail-closed behavior, and `PreviewOfficialReportAsync` override rejection.

---

## 5. Verification Results
- `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --filter "FullyQualifiedName~Stage2_|FullyQualifiedName~Stage3|FullyQualifiedName~Stage4" --no-restore`: **64 passed, 0 failed, 0 skipped**.
- 10-class backend regression suite (`Dev04`, `Dev07`, `Dev08`, `Dev09`, `Stage2_2`, `Stage2_3`, `Stage2_4`, `Stage2_5`, `Stage3`, `Stage4`): **93 passed, 0 failed, 0 skipped**.
- Full backend test run (`dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build`): **692 passed, 32 failed** (all 32 failures are pre-existing unrelated fixtures in `Stage2JsonIntegrityGuardTests`, `Stage2ClosureRemediationTests`, `Dev06AiMasIntegrationTests` Python env, and `HealthCenterRequirementsGuideTests`).
- Build warnings: 0 new warnings; only pre-existing `SqlPayloadLexicalScannerTests.cs(180,54): warning CS8625`.
