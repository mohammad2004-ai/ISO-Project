# Root Cause Analysis & Backend Fix — Remediation 07

- **Baseline Commit:** `9b75db5d5d8b28fa5a780c5825c2a92eaa753023` (`main`)
- **Verification Scope:** Local 4-Tier Stack (`React UI -> .NET 10 -> FastAPI -> LangGraph -> Ollama`)

---

## 1. Confirmed Root Cause

### Upload Side (Opaque Storage Naming by Design)
- `backend/ZU.IsoSystem.Api/Services/EvidenceService.cs` (`UploadVersionAsync`) intentionally stores uploaded physical bytes using an opaque storage key (`{unitId:N}/{year}/{versionId:N}.bin`) via `LocalFileSystemStorageProvider`.
- Security-validated original upload metadata is stored in the `EvidenceVersion` entity:
  - `EvidenceVersion.ValidationNotes` JSON: `{"originalFileName": "...", "detectedMime": "...", "sha256": "..."}`
  - `EvidenceVersion.MimeType`: server-detected MIME type from `FileValidator.ValidateFileAsync`
  - `EvidenceVersion.Sha256Hash`: cryptographic SHA-256 hex digest computed over the validated file buffer

### Previous Defect in AI Payload Construction
- Previously, `AiAdvisoryService.BuildEvidencePayloadsAsync()` in `backend/ZU.IsoSystem.Api/Services/AiAnalysisService.cs` resolved the filename directly from `ver.StoragePath`:
  - `originalFilename = Path.GetFileName(ver.StoragePath)` -> resolved to `<versionId>.bin`
  - `ext = Path.GetExtension(originalFilename)` -> resolved to `.bin`
  - Checked `ExtractableDocumentExtensions.Contains(".bin")` (`false`)
- Because all uploaded files stored through `EvidenceService.UploadVersionAsync` end in `.bin`, valid uploaded `.pdf` and `.docx` files were downgraded to `TransmissionMode = "MetadataOnly"`, never read as `Base64File`, and never sent to FastAPI parsers.
- Prior verification on commit `9b75db5d5d8b28fa5a780c5825c2a92eaa753023` proved live 4-tier LLM execution using `SupplementalEvidenceText`, whereas physical `.bin`-stored PDF/DOCX extraction through the UI had remained unexercised for uploaded evidence binaries.

---

## 2. Backend Architectural Fix

The opaque `.bin` physical storage design was preserved intact (no migration, no filename-on-disk exposure, no change to `LocalFileSystemStorageProvider`).

### A. Centralized `EvidenceVersionMetadataResolver`
- Added [`backend/ZU.IsoSystem.Api/Services/Validation/EvidenceVersionMetadataResolver.cs`](../../backend/ZU.IsoSystem.Api/Services/Validation/EvidenceVersionMetadataResolver.cs).
- Strongly typed output `EvidenceVersionMetadataResolution`:
  - `SanitizedOriginalFileName`
  - `OriginalExtension`
  - `DetectedMimeType`
  - `ExpectedSha256`
  - `HasValidSha256`
  - `IsMetadataValid`
  - `IsSupportedForExtraction`
  - `IsSuitableForExtraction` (`IsMetadataValid && HasValidSha256 && IsSupportedForExtraction`)
  - `RecommendedTransmissionMode` (`Base64File`, `Utf8Text`, `MetadataOnly`, `Skipped`)
  - `FailureCode` and `FailureReason`
- Provides shared helpers:
  - `Resolve(EvidenceVersion version, string? fallbackDocumentCode = null)`
  - `TryExtractOriginalFileName(string? validationNotes, out string sanitizedOriginalFileName)`
  - `ResolveDisplayOriginalFileName(string? validationNotes, string fallbackTitle)`
  - `IsValidSha256Hex(string? sha)`
  - `HasValidFileSignature(byte[] rawBytes, string extension, string fileName, out string? failureReason)`

### B. `AiAdvisoryService.BuildEvidencePayloadsAsync` & Cancellation Handling
- Updated [`backend/ZU.IsoSystem.Api/Services/AiAnalysisService.cs`](../../backend/ZU.IsoSystem.Api/Services/AiAnalysisService.cs):
  - Calls `EvidenceVersionMetadataResolver.Resolve(ver, doc.DocumentCode)` instead of reading the extension from `.bin` storage paths.
  - Verifies stored SHA-256 format, metadata validity, and parser allowlist before opening any storage stream.
  - Streams physical bytes from `ver.StoragePath` within per-file (`MaxEvidencePayloadBytes`) and cumulative (`MaxCumulativeEvidenceBytes`) byte budgets while propagating `CancellationToken` on every read chunk (`catch (OperationCanceledException)` rethrows cleanly; `RunAdvisoryAnalysisAsync` persists `CANCELLED` run telemetry without making outbound HTTP calls).
  - Recomputes SHA-256 over the exact read bytes (`SHA256.HashData`) and verifies magic-byte signature (`HasValidFileSignature`) before Base64 encoding.
  - Transmits validated `OriginalFilename`, server-validated `MimeType`, `Sha256Hash`, and `ContentBase64` with `TransmissionMode = "Base64File"` for PDF/DOCX (`Utf8Text` only for programmatic/legacy text payloads).
  - Emits structured `[AI Payload]` stage timings (`MetaMs`, `ReadMs`, `HashMs`, `Base64Ms`, `TotalMs`) without mutating behavior or buffering unbounded streams.

### C. Shared Helper Reuse Across Evidence & Submission Services
- Updated [`backend/ZU.IsoSystem.Api/Services/EvidenceService.cs`](../../backend/ZU.IsoSystem.Api/Services/EvidenceService.cs) (`ExtractOriginalFileName`) to delegate to `EvidenceVersionMetadataResolver.ResolveDisplayOriginalFileName`.
- Updated [`backend/ZU.IsoSystem.Api/Services/SubmissionService.cs`](../../backend/ZU.IsoSystem.Api/Services/SubmissionService.cs) (`PromoteAttachmentToEvidenceAsync`) to include `originalFileName`, `detectedMime`, and `sha256` in `ValidationNotes` alongside existing submission provenance fields so promoted `.bin` files also resolve cleanly for AI extraction.
