# Evidence Metadata, Format Policy & Security Validation

**Baseline Commit:** `9b75db5d5d8b28fa5a780c5825c2a92eaa753023` + Remediation 07

---

## 1. Format Policy Reconciliation

The upload security boundary (`FileValidator`) and AI content extraction pipeline maintain distinct, explicit allowlists:

| Format / Extension | Accepted on Upload (`FileValidator`) | AI Payload Mode (`BuildEvidencePayloadsAsync`) | Parser / Behavior |
|---|---|---|---|
| **`.pdf` (`application/pdf`)** | Yes (`%PDF` header + no `/Launch`) | `Base64File` (when scan `Passed`, `Active` lifecycle & mapping, valid metadata & SHA-256) | Extracted by `parse_pdf_file` (PyMuPDF native text blocks). Scanned/image-only PDFs return `OCR_REQUIRED` and 0 locators. |
| **`.docx` (`application/vnd.openxmlformats-officedocument.wordprocessingml.document`)** | Yes (ZIP magic + OOXML `[Content_Types].xml`, anti-macro, anti-zip-bomb) | `Base64File` (when scan `Passed`, `Active` lifecycle & mapping, valid metadata & SHA-256) | Extracted by `parse_docx_file` (ZIP preflight + paragraphs & depth-first table cells). |
| **`.xlsx` (`application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`)** | Yes | `MetadataOnly` with explicit non-extractable notice (`UNSUPPORTED_EXTRACTION_EXTENSION`) | No parser implemented; never fabricated or sent as binary extraction content. |
| **`.png`, `.jpg`, `.jpeg` (`image/png`, `image/jpeg`)** | Yes | `MetadataOnly` with explicit non-extractable notice (`UNSUPPORTED_EXTRACTION_EXTENSION`) | No OCR engine active; never claimed as extracted text. |
| **`.txt` (`text/plain`)** | **No** (rejected on physical upload by `FileValidator`) | `Utf8Text` only for programmatic/legacy `text/plain` records | Supported only for programmatic text/policy records and legacy `.txt` payloads; physical `.txt` upload allowlist remains intentionally closed. |
| **Unsupported extensions (e.g. `.csv`, `.md`)** | Rejected on physical upload | `MetadataOnly` with explicit notice (`UNSUPPORTED_EXTRACTION_EXTENSION`) | Content not transmitted. |

---

## 2. Fail-Closed Metadata & Integrity Controls

`EvidenceVersionMetadataResolver.Resolve` enforces strict fail-closed validation and refuses binary content transmission (`Base64File`) whenever any integrity check fails:

1. **Untrusted Client Header Immunity:** Browser multipart `Content-Type` (`IFormFile.ContentType`) is ignored; only server-validated `ValidationNotes.originalFileName`, `ValidationNotes.detectedMime`, and `EvidenceVersion.MimeType` are trusted.
2. **Missing Metadata (`MISSING_ORIGINAL_FILENAME_METADATA`):** Empty/null `ValidationNotes` on an opaque `.bin` storage path, or a JSON object lacking `originalFileName`, fails closed (`MetadataOnly` / `Skipped`). Never infers PDF/DOCX solely from `.bin`.
3. **Malformed Metadata JSON (`MALFORMED_VALIDATION_NOTES_JSON`):** Invalid JSON syntax on `.bin` records (or `{`/`[`-prefixed malformed strings) fails closed.
4. **Legacy Compatibility:** Explicit non-`.bin` legacy storage paths with plain-text notes resolve extension and MIME consistently while still requiring valid SHA-256 and matching extension-MIME pairs.
5. **Extension ↔ MIME Consistency (`EXTENSION_MIME_MISMATCH`):**
   - `.pdf` requires `application/pdf`
   - `.docx` requires `application/vnd.openxmlformats-officedocument.wordprocessingml.document`
   - Conflicting `ValidationNotes.detectedMime` vs `EvidenceVersion.MimeType` fails closed.
   - Mismatched upload formats (e.g. `.xlsx` or `.png` paired with `application/pdf`) also fail closed.
6. **Double SHA-256 Verification (`INVALID_STORED_SHA256`, `METADATA_SHA256_MISMATCH`, runtime mismatch):**
   - Rejects null, malformed, or all-zero SHA-256 hashes before opening streams.
   - Verifies optional `sha256` / `sourceSha256` inside `ValidationNotes` matches `EvidenceVersion.Sha256Hash`.
   - Recomputes `SHA256.HashData` over exact bytes read from disk and rejects with `TransmissionMode = "Skipped"` and explicit warning on tamper/mismatch.
7. **Magic-Byte Signature Re-Verification (`HasValidFileSignature`):** Verifies `%PDF` for `.pdf` and `PK\x03\x04` for `.docx` on actual read bytes prior to Base64 encoding.
8. **Governance & Security Gates Unchanged:**
   - Only `IsActive == true` and `MappingOperationalStatus == "Active"` mappings enter payload assembly.
   - Only `LifecycleStatus == "Active"` and `FileSecurityScanStatus == "Passed"` versions enter payload assembly.
   - `EvidenceVersion.StoragePath` (`{unitId}/{year}/{versionId}.bin`) and raw `.bin` bytes remain unchanged.
   - Per-file (`MaxEvidencePayloadBytes`) and cumulative (`MaxCumulativeEvidenceBytes`) byte budgets and chunked cancellation (`OperationCanceledException`) are enforced strictly.
