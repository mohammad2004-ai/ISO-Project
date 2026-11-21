# PDF & DOCX Extraction, Table Provenance & Anti-Hallucination Verification

**Scope:** Python FastAPI Ingestion (`ai-service/src/api/server.py`, `pdf_parser.py`, `docx_parser.py`, `ocr_classifier.py`) & Agent Pipeline (`candidate_retriever.py`, `evidence_agent.py`, `critic_agent.py`)

---

## 1. Parser Selection & Provenance Chain

1. **Format Selection by Validated `original_filename` + `mime_type`:**
   - Because .NET `AiAdvisoryService` now resolves `original_filename` from validated upload metadata rather than `<versionId>.bin`, FastAPI `_decode_and_extract_evidence_bytes` receives the true sanitized filename (e.g., `hc-ai-evidence-<id>.pdf`, `hc-table-evidence-<id>.docx`) and validated MIME type (`application/pdf` / `application/vnd.openxmlformats-officedocument.wordprocessingml.document`).
   - FastAPI verifies Base64 validity, decoded byte bounds, and SHA-256 match against `ev.sha256_hash`, writes to an ephemeral temporary file with the sanitized original extension, and invokes `parse_pdf_file` or `parse_docx_file`.

2. **PDF Extraction (`pdf_parser.py` & `ocr_classifier.py`):**
   - Searchable native PDFs yield `SourceLocator` records containing `document_id` (evidence version ID), `original_filename`, `file_hash_sha256`, 1-indexed `page_number`, `paragraph_index` (PyMuPDF block index), exact `verbatim_text`, and normalized Arabic/Latin text `normalized_text` (`normalize_arabic_for_search`).
   - Scanned / blank image-only PDFs continue to return `IntakeExtractionStatus.OCR_REQUIRED`, zero locators, and an explicit OCR warning. No fabricated text or metadata echo is ever promoted to a `SourceLocator`.

3. **DOCX Extraction & Table Cell Provenance (`docx_parser.py`, `candidate_retriever.py`, `evidence_agent.py`, `critic_agent.py`):**
   - `parse_docx_file` performs bounded ZIP/OOXML preflight and extracts paragraphs (`paragraph_index`) plus table cells with unique depth-first `table_index`, `row_index`, and `cell_index` (deduplicating merged `cell._tc` references).
   - **Remediation 07 Fix in `ai-service/src/agents/evidence_agent.py`:** Included `loc.row_index` and `getattr(loc, "cell_index", None)` inside `dedup_key` in `analyze_evidence()` so identical text in distinct table rows or columns preserves full coordinate fidelity alongside `candidate_retriever.py` and `critic_agent.py`.
   - Verified in Python (`test_build_manifest_preserves_pdf_and_docx_base64_provenance_and_coordinates`, `test_docx_table_cell_provenance_approves_critic_without_retry_loops`), .NET-to-Python integration (`UploadedPdfAndDocxTableStoredAsBin_ExtractVerbatimLocatorsThroughRealPythonFastApi`), Local Release profiling, and Playwright live 4-tier E2E (`09-ai-multi-agent-e2e.spec.ts`):
     - `matched_locators` preserve `tableIndex=0`, `rowIndex=1`, `cellIndex=1`, `originalFilename`, `fileHashSha256`, and `verbatimText`.
     - `VerificationCriticAgent` approves grounded table-cell citations (`CriticVerdict.APPROVED`) with zero false `REJECTED_UNGROUNDED_CITATION` retry loops.

4. **Anti-Hallucination & OCR Safety Unchanged:**
   - Exact substring containment (`cit.verbatim_quote in loc.verbatim_text`) and SHA-256 matching remain mandatory in `VerificationCriticAgent`.
   - `finalization_persistence_node` preserves `normalize_arabic_for_search(c.verbatim_quote)` on persisted citations.
