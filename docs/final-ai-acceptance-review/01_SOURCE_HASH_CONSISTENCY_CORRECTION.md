# Remediation 08 — Source Hash Consistency Correction

- **Baseline Commit:** `6920846c879af4e6947c920a9fe46a3387622348` (`main`)
- **Primary File Fixed:** [`EvidenceVersionMetadataResolver.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/EvidenceVersionMetadataResolver.cs)
- **Regression Test Suite:** [`PhysicalEvidenceAiIngestionTests.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/PhysicalEvidenceAiIngestionTests.cs)

---

## 1. Confirmed Finding & Root Cause

Previously, [`EvidenceVersionMetadataResolver.Resolve`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/EvidenceVersionMetadataResolver.cs#L42-L377) read optional `"sha256"` and `"sourceSha256"` properties via `TryReadStringProperty` and selected only a single digest for comparison against the authoritative `EvidenceVersion.Sha256Hash`:

```csharp
var notesSha = TryReadStringProperty(root, "sha256");
var sourceSha = TryReadStringProperty(root, "sourceSha256");
var metaShaToCheck = !string.IsNullOrWhiteSpace(notesSha) ? notesSha : sourceSha;
```

This created two provenance-validation gaps:

1. **Unchecked Second Digest:** When a promoted or uploaded `EvidenceVersion` carried both `"sha256"` and `"sourceSha256"` (for example, [`SubmissionService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/SubmissionService.cs#L1267-L1281)), only `"sha256"` was verified. A conflicting `"sourceSha256"` passed silently.
2. **Permissive Handling of Present Invalid Values:** Because `TryReadStringProperty` returned `null` for non-string JSON values (`null`, numbers, booleans, objects, arrays), and `!string.IsNullOrWhiteSpace(metaShaToCheck)` skipped empty/whitespace strings, an explicitly present invalid digest property was ignored instead of failing closed.

---

## 2. Implemented Correction

Centralized validation inside [`EvidenceVersionMetadataResolver.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/EvidenceVersionMetadataResolver.cs) without duplicating logic in `AiAnalysisService.cs`:

1. Replaced the single-digest `metaShaToCheck` branch with an independent check over `new[] { "sha256", "sourceSha256" }` calling [`TryValidateOptionalMetadataDigest`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/EvidenceVersionMetadataResolver.cs#L507-L541).
2. `TryValidateOptionalMetadataDigest` inspects `root.TryGetProperty(propertyName, out var prop)` directly:
   - **Absent property:** Returns `true` (preserves backward compatibility when optional digest keys are omitted or when only one key is present).
   - **Present non-string value (`null`, number, bool, object, array):** Fails closed (`false`).
   - **Present empty/whitespace string, malformed hex, or all-zero digest (`IsValidSha256Hex`):** Fails closed (`false`).
   - **Present valid SHA-256 hex:** Compares trimmed values case-insensitively (`StringComparison.OrdinalIgnoreCase`) against the normalized authoritative `EvidenceVersion.Sha256Hash` (`expectedSha`, requiring `hasValidExpectedSha == true`). Any conflict fails closed (`false`).
3. Any failure from either `"sha256"` or `"sourceSha256"` returns an `EvidenceVersionMetadataResolution` with:
   - `IsMetadataValid = false`
   - `IsSupportedForExtraction = false`
   - `RecommendedTransmissionMode = "Skipped"`
   - `FailureCode = "METADATA_SHA256_MISMATCH"`
   - Explicit Arabic `FailureReason` naming the conflicting/invalid metadata property (`sha256` or `sourceSha256`).
4. [`AiAdvisoryService.BuildEvidencePayloadsAsync`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AiAnalysisService.cs#L1996-L2064) consumes `resolution.IsSuitableForExtraction` and `resolution.RecommendedTransmissionMode` directly, so a rejection sets `TransmissionMode = "Skipped"`, keeps `content_base64` unset (`null`), persists `ExtractionNote` on `AiAnalysisRunEvidenceVersion`, and records `ExtractionWarnings` on `AiAnalysisRun`.

---

## 3. Regression Test Coverage Matrix (12/12 Scenarios + End-to-End Payload Refusal)

Implemented in [`MetadataResolver_ValidatesAllPopulatedProvenanceDigestsIndependently`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/PhysicalEvidenceAiIngestionTests.cs#L1150-L1354) and [`AiAdvisory_RefusesContentTransmission_WhenSecondMetadataDigestConflicts`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/PhysicalEvidenceAiIngestionTests.cs#L1356-L1439):

| # | Scenario | Expected & Verified Behavior |
|---|---|---|
| 1 | `sha256` matches, `sourceSha256` matches | Accepted (`Base64File`, `IsMetadataValid=true`) |
| 2 | `sha256` matches, `sourceSha256` mismatches | Rejected (`Skipped`, `METADATA_SHA256_MISMATCH`) |
| 3 | `sha256` mismatches, `sourceSha256` matches | Rejected (`Skipped`, `METADATA_SHA256_MISMATCH`) |
| 4 | Both `sha256` and `sourceSha256` mismatch | Rejected (`Skipped`, `METADATA_SHA256_MISMATCH`) |
| 5 | Only `sha256` exists and matches | Accepted (`Base64File`) |
| 6 | Only `sourceSha256` exists and matches | Accepted (`Base64File`) |
| 7 | Both optional metadata properties absent | Accepted (`Base64File`, backward compatible) |
| 8 | `sourceSha256` malformed while `sha256` matches | Rejected (`Skipped`, `METADATA_SHA256_MISMATCH`) |
| 9 | `sha256` malformed while `sourceSha256` matches | Rejected (`Skipped`, `METADATA_SHA256_MISMATCH`) |
| 10 | Empty `""`, whitespace `"   "`, `null`, or non-string (`123`, `true`, `{}`, `[]`) in either field | Rejected (`Skipped`, `METADATA_SHA256_MISMATCH`) |
| 11 | All-zero digest (`000...0`) in either field | Rejected (`Skipped`, `METADATA_SHA256_MISMATCH`) |
| 12 | Uppercase / mixed-case valid hex across stored and metadata digests | Accepted (`Base64File`, normalized lowercase `ExpectedSha256`) |
| 13 | End-to-end `AiAdvisoryService.RunAdvisoryAnalysisAsync` when `sha256` matches and `sourceSha256` conflicts | Outbound JSON contains no `content_base64`/`content_text` and sets `metadata.transmission_mode="Skipped"`; persisted `AiAnalysisRunEvidenceVersion` has `TransmissionMode="Skipped"` and `ExtractionNote` citing `sourceSha256`; zero fabricated locators |

**Verified Execution Result:** `PhysicalEvidenceAiIngestionTests` passed **`11/11`** in `9.66s` (`dotnet test --filter "FullyQualifiedName~PhysicalEvidenceAiIngestionTests"`). Full `.NET` test suite passed **`621/621`** (`0 failed, 0 skipped`) in `2m 34s`.
