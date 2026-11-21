# Physical Evidence Grounding Acceptance Review (Area B)

- **Reviewed Pipeline:** `.bin` Storage -> [`EvidenceVersionMetadataResolver`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/EvidenceVersionMetadataResolver.cs) -> [`AiAdvisoryService.BuildEvidencePayloadsAsync`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AiAnalysisService.cs#L1996-L2165) -> [`server.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/src/api/server.py#L495-L745) -> [`pdf_parser.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/src/ingestion/pdf_parser.py) / [`docx_parser.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/src/ingestion/docx_parser.py) -> `CandidateRetriever` / `VerificationCriticAgent`

---

## 1. End-to-End Physical Grounding Invariants Verified

1. **Opaque `.bin` Resolution Without Storage Migration:** Uploaded files continue to be stored under opaque `.bin` relative paths. `EvidenceVersionMetadataResolver.Resolve` reconstructs `SanitizedOriginalFileName`, `OriginalExtension`, and `DetectedMimeType` from persisted `ValidationNotes` JSON and `EvidenceVersion.MimeType`, refusing untrusted multipart `Content-Type` headers and refusing to infer binary extractability from `.bin` filenames alone.
2. **Independent Multi-Hash & Stored-Byte Integrity Verification:**
   - Both `"sha256"` and `"sourceSha256"` inside `ValidationNotes` are independently validated against the normalized `EvidenceVersion.Sha256Hash` before opening storage streams (`METADATA_SHA256_MISMATCH` -> `TransmissionMode = "Skipped"`).
   - When reading physical `.bin` bytes through fixed `81,920`-byte chunks (`MaxEvidencePayloadBytes`, `MaxCumulativeEvidenceBytes`, `CancellationToken` aware), `.NET` recomputes `SHA256.HashData(rawBytes)` and verifies file magic bytes via `HasValidFileSignature` (`%PDF` for PDF, `PK\x03\x04` for DOCX).
   - FastAPI decodes `content_base64` within payload ceilings and recomputes `hashlib.sha256(raw_bytes).hexdigest().lower()`, raising HTTP `422` on any digest mismatch.
3. **`Base64File` Persistence & Format Boundaries:**
   - Validated PDF (`application/pdf`) and DOCX (`application/vnd.openxmlformats-officedocument.wordprocessingml.document`) uploads transmit via `TransmissionMode = "Base64File"` and persist `TransmissionMode` cleanly into `ai_analysis_run_evidence_versions`.
   - Non-extractable upload formats (`.xlsx`, `.png`, `.jpg`, `.jpeg`) remain `MetadataOnly` with explicit Arabic extraction notices; scanned/image-only PDFs return `IntakeExtractionStatus.OCR_REQUIRED` with zero locators and zero hallucinated citations.
4. **PDF & DOCX Coordinate Provenance & Critic Approval:**
   - `parse_pdf_file` extracts native text blocks with 1-indexed `page_number`, `paragraph_index`, `original_filename`, and `file_hash_sha256`.
   - `parse_docx_file` preflights ZIP archives for nested depth/compression/size limits and extracts both paragraphs and table cells with unique depth-first `table_index`, `row_index`, and `cell_index` (deduplicating merged `cell._tc`).
   - `EvidenceAnalysisCitationAgent` preserves `(row_index, cell_index)` in citation deduplication so `VerificationCriticAgent` verifies table-cell quotes in a single pass (`CriticVerdict.APPROVED`) without `REJECTED_UNGROUNDED_CITATION` retry loops.
5. **Zero Supplemental Text Grounding:** Verified in `.NET`-to-FastAPI integration tests (`UploadedPdfAndDocxTableStoredAsBin_ExtractVerbatimLocatorsThroughRealPythonFastApi`) that uploaded `.bin` PDF and DOCX files alone produce `CriticVerdict = APPROVED` grounded locators with empty `SupplementalEvidenceText`.

---

## 2. Verified Integration Evidence (Area B)

- `PhysicalEvidenceAiIngestionTests`: **`11/11` passed** (`9.66s`), including physical `.bin` PDF/DOCX Base64 extraction through real Python FastAPI, per-file/cumulative byte budgets, governance exclusions (`PendingScan`, inactive mappings, non-active lifecycle), storage-read cancellation, corrupt `.bin` SHA mismatch refusal, all 12 dual metadata digest scenarios, and end-to-end `sourceSha256` conflict content refusal.
- `test_multi_agent_runtime_verification.py`: Verified `test_build_manifest_preserves_pdf_and_docx_base64_provenance_and_coordinates` and `test_docx_table_cell_provenance_approves_critic_without_retry_loops` (`11/11 passed`).
