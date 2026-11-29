# Ingestion Pipeline Specification v0.1

**Status:** Proposed implementation specification; not an execution authorization.
**Purpose:** Define a traceable, privacy-gated path from authorized source files to evaluation-ready cases.
**Current state:** No institutional source contents have been extracted and no case dataset has been created.

## 1. Operating gates and data zones

The pipeline must fail closed until the data owner and research lead record (a) source ownership and rights basis, (b) permitted research use, (c) confidentiality classification, (d) approved access location, and (e) privacy/de-identification controls. A GitHub URL, public repository visibility, or successful file download is not evidence of research permission.

Maintain separate zones:

1. **Source inventory:** metadata-only file inventory and opaque source IDs; no extracted text.
2. **Restricted raw zone:** authorized originals, read-only to the pipeline; access controlled by the data owner. Never commit or copy these files into the public repository.
3. **Quarantine/processing zone:** isolated, non-networked or appropriately restricted processing copy created only after authorization; originals remain immutable.
4. **De-identified research zone:** approved excerpts/annotations with direct identifiers removed or tokenized and a separately controlled crosswalk, if one is required.
5. **Evaluation data:** adjudicated cases and split manifests without unauthorized source content.

Each transition requires an explicit recorded approval. If a source is unauthorized, restricted, or its privacy review is pending or rejected, stop before content extraction and record only a non-sensitive blocker ID.

## 2. Inventory and provenance

For each discovered file, record only necessary metadata first: opaque `source_id`, repository/system reference, relative path in the restricted inventory, filename only where policy permits, extension, byte size, discovery timestamp, source owner, version/date if known from metadata, and provisional class (operational record, draft, template, historical report, external audit, unknown). Do not infer approval or document status from the filename alone.

After authorization, compute SHA-256 over the exact original file bytes before any transformation. Record the lowercase 64-character digest, hash timestamp, tool/runtime version, and source version. Keep the digest bound to the original; OCR/transcoded/redacted derivatives receive their own hashes and a `derived_from` link. A hash establishes byte identity, not content correctness, authorship, permission, or equivalence across formats.

Use a restricted source registry contract v0.1. Every source record must contain: `source_id`, generic `source_title`, `source_version`, opaque `source_ref`, opaque `source_owner_ref`, `rights_basis_ref`, `authorization_status`, boolean `approved_for_research`, `privacy_review_status`, opaque `privacy_review_ref`, `deidentification_status`, `deidentification_rationale`, opaque `approval_ref`, and `reviewed_at`.

- `source_ref`, `source_owner_ref`, `rights_basis_ref`, `privacy_review_ref`, and `approval_ref` are opaque references to protected records. Do not put owners' names, email addresses, phone numbers, or other direct contact details in the research workspace or public fixtures. Keep the owner/contact crosswalk in the data owner's protected system.
- `authorization_status` is one of `pending`, `authorized`, `restricted`, or `denied`. A case may use a source only when this is `authorized` **and** `approved_for_research` is exactly `true`.
- `privacy_review_status` is one of `pending`, `approved`, or `rejected`. A case may use a source only when it is `approved`; authorization does not replace privacy approval. `privacy_review_ref` identifies the documented review decision.
- `deidentification_status` is one of `pending`, `completed`, `verified`, or `not_required`. Only `completed`, `verified`, or `not_required` pass the case gate. `not_required` needs a recorded rationale. This status is separate from the privacy-review decision.
- `reviewed_at` is the ISO-8601 calendar date (`YYYY-MM-DD`) of the latest review of the registry entry; update it when its rights, authorization, privacy, or de-identification decision changes.

The case schema v0.1 has one `provenance.authorization_ref`. Therefore, all sources referenced by one case must have the same registered `approval_ref`, and the case's `authorization_ref` must exactly equal that shared value. If approvals differ, reject the combined case; do not infer that distinct approvals are equivalent. This conservative restriction can be revised only through a consistent versioned schema/specification change. The public research workspace should contain only pseudonymous IDs and non-sensitive references.

## 3. File discovery and safe handling

1. Enumerate files recursively without opening content; capture relative path, extension, size, and filesystem/Git identity as permitted.
2. Treat archives as containers. Before extraction, obtain approval, list members safely, reject absolute paths/path traversal and suspicious members, and record archive/member relationships. The inventory count of archive files is not the count of their contents.
3. Preserve source files read-only. Never rename, move, delete, or normalize an original. Process a controlled copy only after the gate is approved.
4. Maintain an allowlist of document types. Unknown, encrypted, corrupted, macro-enabled, password-protected, or unsupported files go to a blocked/error queue, not a silent skip.

## 4. Extraction adapters and locator preservation

Extraction is not performed by this specification. Once authorized, select reviewed adapters based on available, approved tooling; pin and record versions. Do not install or invoke a parser on current restricted documents before the authorization gate.

| Format | Planned extraction | Locator to preserve |
|---|---|---|
| Text PDF | Extract per page while preserving page boundaries and character offsets where available. | PDF page number; page range only when an excerpt spans pages. |
| Scanned/image PDF | Detect as image-dominant; route to an approved OCR process, preserving both source page image reference and OCR derivative. | Original PDF page plus OCR engine/version, language configuration and confidence/uncertainty. |
| DOCX/DOC | Extract paragraphs and tables separately; retain stable paragraph index and table/row/cell coordinates. | `paragraph:N` or `table:N/row:N/cell:N`; distinguish rendered order from XML order if needed. |
| XLSX/XLS | Record workbook, sheet, cell/range; preserve formula and cached/display value separately when authorized. Identify hidden sheets and merged cells. | `Sheet!A1` or a cell range; record sheet visibility and extraction method. |
| Other/unsupported | Use an approved adapter with a defined locator mapping or mark unsupported. | Do not fabricate a locator; use `unavailable` with a reason and an error record. |

### PDF text/scanned classification

Classify each PDF per page where possible, not just per file. Use a documented heuristic based on extractable character count and image coverage, then label the result `text_layer`, `image_dominant`, or `mixed`. The threshold is an engineering heuristic, not a judgment that the text is accurate. Preserve ambiguous pages for manual/OCR review. Arabic RTL ordering, diacritics, tables, stamps, handwriting, and OCR substitutions must be flagged as uncertainty; never silently repair quoted evidence.

## 5. Duplicate and version management

- **Exact duplicates:** compare SHA-256 of original bytes. Same digest means byte-identical files only.
- **Name candidates:** compare normalized names as review candidates; names are not proof of equivalence.
- **Cross-format or rescanned candidates:** treat DOC/DOCX/PDF/XLS/XLSX and scanned copies as distinct artifacts until authorized content comparison establishes a relationship.
- **Version families:** record source owner/version/date/approval status and explicit `derived_from` links where known. Do not choose the latest-looking file automatically.
- Keep one document record per original version. Link duplicates/derivatives; never delete evidence of a failed, superseded, draft, or conflicting version.

## 6. Operational records, drafts, templates and history

Record a `document_status` classification with values such as `approved_operational`, `draft`, `template`, `historical_audit`, `external_audit`, `superseded`, `unknown`, together with the basis and reviewer. Do not use a draft/template as proof of operational performance. Historical reports can be candidate evidence for dated historical cases, but must not be presented as current status without explicit temporal context. Keep operational records, proposed forms, audit reports, and external reports distinguishable in both inventory and case records.

## 7. Case construction and audit trail

Only an authorized annotator may create a case. A case must link to the approved source registry, criterion, dossier/source family, each used document, original hash, stable source locator, exact excerpt where allowed, gold label, rationale, abstention/review expectation, original annotations, and adjudication. The case authorization reference must match the approval reference of every linked source, and every linked source must pass both authorization and privacy gates. Cases without documented source provenance or permission must fail validation and stay out of all evaluation splits.

Every transformation produces an append-only processing record with: run ID, source/document IDs and hashes, tool and version, configuration, start/end timestamp, output derivative ID/hash, locator mapping, status, warnings, and error codes. Logs must contain opaque IDs and diagnostics, not raw text, quotes, spreadsheet cells, personal details, or sensitive content. Preserve errors and partial outputs; never silently drop pages, tables, sheets, or cases.

## 8. Error handling and quality checks

Record per-file and per-page status: `pending_authorization`, `blocked`, `extracted`, `partial`, `ocr_required`, `unsupported`, `failed`, or `review_required`. Capture errors such as encrypted file, corrupt container, extraction exception, empty text layer, layout/order uncertainty, missing page/table, OCR low confidence, and locator mismatch. Include a retryable error code and restricted diagnostic reference, not document contents.

Before case annotation, reconcile input/output file counts, page/sheet/paragraph counts, hashes, locator coverage, and extraction warnings against a reviewed sample. A successful parser exit is not proof of complete or accurate extraction. Any loss of source linkage blocks downstream case creation.

## 9. Split manifests and leakage controls

No actual split assignment is authorized at this stage. When approved, assign at the source-family/dossier level before producing case derivatives. Version a split manifest containing opaque source-family and case IDs, split name, allocation method/seed if used, approval, and dataset version/hash. Keep all related document versions, rescans, OCR outputs, translations, excerpts, and derived cases in the same split.

Allowed values are `development`, `validation`, `held_out_test`, and `regression_safety`. Development supports candidate generation; Validation may support selection only under a pre-specified protocol; Held-out Test remains sealed until the harness and protocol are frozen; Regression/Safety is isolated for fixed regression/safety checks and is not optimizer feedback unless explicitly pre-registered. Validate no overlap by source registry ID, `source_family_id`, dossier ID, document ID, source hash, lineage ID, or derivation links across splits. Do not rebalance after inspecting results without an approved, versioned change and rationale.

### 9.1 Development

- **Purpose:** iterative case-format and harness development, including candidate-generation feedback allowed by the approved protocol.
- **Allowed access:** authorized cases, evidence, labels, and aggregate/item-level diagnostics only for the approved development workflow.
- **Boundary:** no document, derivative, excerpt, hash-linked version, or lineage member assigned to Development may appear in another split. Changes to cases remain versioned and auditable.

### 9.2 Validation

- **Purpose:** candidate or configuration selection under a pre-registered selection protocol; it is not an unrestricted second Development set.
- **Allowed access:** only the access and metrics specified in that protocol; record each selection use and freeze the selected candidate before Held-out Test access.
- **Boundary:** validation evidence and all derivatives stay in Validation. Do not expose item-level validation content or labels to an optimizer unless the approved protocol expressly allows that use.

### 9.3 Held-out Test

- **Purpose:** final evaluation after the candidate, evaluation protocol, and analysis plan are frozen.
- **Allowed access:** sealed storage before freeze; after freeze, controlled evaluation access by authorized evaluators. Do not return item-level cases, labels, or feedback to the optimizer.
- **Boundary:** any source family, dossier, document version, hash, OCR output, translation, excerpt, or derived case linked to a Held-out Test item stays sealed in this split. Any accidental exposure is a leakage incident requiring documentation and a decision on test validity.

### 9.4 Regression/Safety

- **Purpose:** fixed checks for known regressions, safety failures, abstention behavior, and other pre-specified guardrails.
- **Allowed access:** deterministic evaluation for the registered checks; aggregate results may be used only as permitted by the approved protocol.
- **Boundary:** keep this split isolated from Development, Validation, and Held-out Test by the same family/document/hash/lineage rules. Do not feed case-level examples to candidate generation unless that use is explicitly pre-registered and the split's role is revised in a versioned decision.

## 10. Acceptance criteria for a future implementation

A pipeline implementation is ready only when it demonstrates, on authorized non-sensitive fixtures or approved sources, that it:

- fails closed before authorization or approved privacy review and records the blocker without content;
- inventories files and computes reproducible hashes without modifying originals;
- maps every extracted span to a stable source locator and preserves derivatives/lineage;
- distinguishes text, scanned and mixed PDF pages and flags Arabic/OCR uncertainty;
- surfaces duplicates, version candidates, unsupported files and extraction failures;
- applies documented privacy controls before data enters research storage;
- records all errors without leaking source text in logs;
- enforces source authorization, case schema, immutable annotations and split leakage checks;
- produces a reproducible run manifest and an auditable rollback/reprocessing path.

This document specifies future work only. It does not authorize access to, extraction from, or use of the currently inventoried institutional documents.
