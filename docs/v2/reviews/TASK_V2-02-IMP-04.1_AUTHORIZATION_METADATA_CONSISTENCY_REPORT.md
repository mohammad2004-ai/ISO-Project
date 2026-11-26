# TASK V2-02-IMP-04.1 — Complete Finalized Authorization Metadata Consistency Report

## 1. Executive Summary
This remediation closes the two remaining Stage 4 metadata consistency gaps on branch `v2/planning` (parent commit `7b5e2386c630064a5ae6fb79053bc8fea07f62a6`) while keeping the Stage 4 canonical SHA-256 algorithm (`ComputeCanonicalContentSha256`), payload projection, serialization, `FinalizedByUserId` requirement, and error codes unchanged:

1. **Correction A (Authorization Metadata Mapping):** `ValidateAuthorizationAndRepresentativeMetadata` in `backend/ZU.IsoSystem.Api/Services/AuditReportService.cs` now validates all 10 persisted authorization metadata fields on `OfficialAuditReport` against `Section1GeneralInfo` and `ChecklistAppendix` (where present), including cross-DTO consistency between `Section1GeneralInfo` and `ChecklistAppendix`, explicit ordinal string equality, explicit nullable equality (no wildcard skipping on `null`), and 1-microsecond UTC timestamp tolerance (`AreNullableUtcTimestampsEqual`).
2. **Correction B (Entity Representative Signature):** When `OfficialAuditReport.EntityRepresentativeSignOffName` is non-null, `ValidateAuthorizationAndRepresentativeMetadata` now requires `Section10Approvals.Signatures.Count >= 3` and exact `Ordinal` equality with `Signatures[2].NameAr` (failing closed with `FINALIZED_REPORT_METADATA_MISMATCH`), instead of silently skipping when `Signatures.Count <= 2`. When `EntityRepresentativeSignOffName` is `null`, the legitimate fallback display name in the frozen snapshot is preserved.

---

## 2. Authorization Metadata Mapping & Null Semantics

| Persisted `OfficialAuditReport` Property | `Section1GeneralInfo` Counterpart | `ChecklistAppendix` Counterpart (when `ChecklistAppendix != null`) | Null & Fallback Semantics |
|---|---|---|---|
| `AuthorizationStatusSnapshot` | `AuthorizationGateStatus` | `AuthorizationGateStatus` | `Section1GeneralInfo.AuthorizationGateStatus` is non-nullable `string` (default `"PendingCurrentAuthorization"`). Explicit `Ordinal` equality (`null != "PendingCurrentAuthorization"`). When appendix exists, `Section1 == Appendix == Persisted`. |
| `AuthorizationRefSnapshot` | `AuthorizationProgrammeRef` | `AuthorizationProgrammeRef` | Explicit nullable `Ordinal` equality (`null == null` passes; `null != non-null` fails). When appendix exists, `Section1 == Appendix == Persisted`. |
| `AuthorizationCycleSnapshot` | `AuthorizationCycleLabel` | `AuthorizationCycleLabel` | Explicit nullable `Ordinal` equality. When appendix exists, `Section1 == Appendix == Persisted`. |
| `AuthorizationUnitSnapshot` | *(none)* | `AuthorizationUnitCode` | Explicit nullable `Ordinal` equality when `ChecklistAppendix != null`. When `ChecklistAppendix == null`, no `Section1GeneralInfo` counterpart exists. |
| `AuthorizationProvenanceSnapshot` | `AuthorizationProvenanceStatus` | `AuthorizationProvenanceStatus` | Explicit nullable `Ordinal` equality. When appendix exists, `Section1 == Appendix == Persisted`. |
| `AuthorizationIssuingAuthoritySnapshot` | `AuthorizationIssuingAuthority` | `AuthorizationIssuingAuthority` | Explicit nullable `Ordinal` equality. When appendix exists, `Section1 == Appendix == Persisted`. |
| `AuthorizationDocTitleSnapshot` | `AuthorizationDocumentTitle` | `AuthorizationDocumentTitle` | Explicit nullable `Ordinal` equality. When appendix exists, `Section1 == Appendix == Persisted`. |
| `AuthorizationSourceDocIdSnapshot` | `AuthorizationSourceDocumentId` | `AuthorizationSourceDocumentId` | Explicit nullable `Ordinal` equality. When appendix exists, `Section1 == Appendix == Persisted`. |
| `AuthorizationSourceSha256Snapshot` | *(none)* | `AuthorizationSourceDocumentSha256` | Explicit nullable `Ordinal` equality when `ChecklistAppendix != null`. When `ChecklistAppendix == null`, no `Section1GeneralInfo` counterpart exists. |
| `AuthorizationAttestedAtSnapshot` | *(none)* | `AuthorizationAttestedAtUtc` | Explicit nullable UTC timestamp equality (`<= 10` ticks / 1 µs via `AreNullableUtcTimestampsEqual`) when `ChecklistAppendix != null`. When `ChecklistAppendix == null`, no `Section1GeneralInfo` counterpart exists. |
| `AuthorizationGateId` | *(none)* | *(none)* | Intentionally unmapped: internal FK/gate ID with no direct counterpart on `OfficialAuditReportDto`. |

---

## 3. Entity Representative Signature Behavior
- **`EntityRepresentativeSignOffName != null`:**
  - Requires `frozen.Section10Approvals.Signatures.Count >= 3` and `string.Equals(frozen.Section10Approvals.Signatures[2].NameAr, persistedReport.EntityRepresentativeSignOffName, StringComparison.Ordinal)`.
  - Fails closed with `FINALIZED_REPORT_METADATA_MISMATCH` if `Signatures.Count < 3` or `Signatures[2].NameAr` does not match.
  - Fails closed with `FINALIZED_REPORT_SNAPSHOT_CORRUPT` during structural JSON validation if `Signatures[2]` is malformed/missing required `nameAr`.
- **`EntityRepresentativeSignOffName == null`:**
  - Preserves legitimate V1/V2 finalization behavior where `FinalizeOfficialReportAsync` records `EntityRepresentativeSignOffName = request.EntityRepresentativeName` (`null` when omitted) while `AssembleReportAsync` populates `Signatures[2].NameAr` with the assigned unit officer's name or `"غير محدد (الجهة الخاضعة للتدقيق)"`.

---

## 4. Files Changed
- `backend/ZU.IsoSystem.Api/Services/AuditReportService.cs`: Added `ValidateAuthorizationAndRepresentativeMetadata` and `AreNullableUtcTimestampsEqual`; enforced strict authorization metadata and entity representative signature validation in `DeserializeAndValidateFinalizedSnapshot`.
- `backend/ZU.IsoSystem.Api.Tests/Stage4FinalizedReportIntegrityTests.cs`: Added `TestH_AuthorizationMetadata_PersistedAndSnapshotAndCrossDtoTampers_FailClosed` and `TestI_EntityRepresentativeSignature_EnforcesThirdRowWhenNonNull_AndAllowsFallbackWhenNull`.
- `backend/ZU.IsoSystem.Api.Tests/Stage2_2FinalizedSnapshotAndFreezeTests.cs`: Added `AuthorizationStatusSnapshot = "PendingCurrentAuthorization"` to match `Section1GeneralInfo.AuthorizationGateStatus` in the synthetic positive fixture.
- `backend/ZU.IsoSystem.Api.Tests/Stage2_3RemainingReportFreezeAndSnapshotTests.cs`: Added `AuthorizationStatusSnapshot = "PendingCurrentAuthorization"` in synthetic `SeedAuditAsync`.
- `backend/ZU.IsoSystem.Api.Tests/Stage2_4SnapshotAndLifecycleHardeningTests.cs`: Added `AuthorizationStatusSnapshot = "PendingCurrentAuthorization"` in synthetic `SeedAuditAsync`.
- `backend/ZU.IsoSystem.Api.Tests/Stage2_5InitialLifecycleAndRecursiveSnapshotTests.cs`: Added `AuthorizationStatusSnapshot = "PendingCurrentAuthorization"` in synthetic `SeedFinalizedAuditAsync`.
- `docs/v2/reviews/TASK_V2-02-IMP-04.1_AUTHORIZATION_METADATA_CONSISTENCY_REPORT.md`: This report.

---

## 5. Verification Results
- **Build:**
  - `dotnet build backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-restore`
  - Result: **Succeeded** (`0 Error(s)`, `1 Warning(s)` — pre-existing `SqlPayloadLexicalScannerTests.cs(180,54): warning CS8625`).
- **Focused Suites:**
  - `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Stage2_2FinalizedSnapshotAndFreezeTests|FullyQualifiedName~Stage2_3RemainingReportFreezeAndSnapshotTests|FullyQualifiedName~Stage2_4SnapshotAndLifecycleHardeningTests|FullyQualifiedName~Stage2_5InitialLifecycleAndRecursiveSnapshotTests|FullyQualifiedName~Stage3ServiceEnforcementAndControllerMappingTests|FullyQualifiedName~Stage4FinalizedReportIntegrityTests"`
  - Result: **Passed! — Failed: 0, Passed: 66, Skipped: 0, Total: 66**.
- **10-Class Backend Regression Suite:**
  - `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Dev04|FullyQualifiedName~Dev07|FullyQualifiedName~Dev08|FullyQualifiedName~Dev09|FullyQualifiedName~Stage2_2|FullyQualifiedName~Stage2_3|FullyQualifiedName~Stage2_4|FullyQualifiedName~Stage2_5|FullyQualifiedName~Stage3|FullyQualifiedName~Stage4"`
  - Result: **Passed! — Failed: 0, Passed: 95, Skipped: 0, Total: 95**.

---

## 6. Git & Scope Confirmation
- **Target Branch:** `v2/planning`
- **Parent Commit SHA:** `7b5e2386c630064a5ae6fb79053bc8fea07f62a6`
- **Frozen `main` / `origin/main` SHA:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Remaining Limitations:** `AuthorizationGateId` has no DTO counterpart on `OfficialAuditReportDto`, and `AuthorizationUnitSnapshot`, `AuthorizationSourceSha256Snapshot`, and `AuthorizationAttestedAtSnapshot` only have DTO counterparts when `ChecklistAppendix != null`.
- **Stage Scope:** Stages 5–7 were **not** started; no schema changes, migrations, production data changes, configuration changes, frontend changes, AI-service changes, catalogue imports, or backfill work were performed.
