# Annotation Guidelines v0.1

**Status:** Draft specification; requires review before use on any source document.
**Scope:** Research evaluation cases for evidence-based quality assurance. These guidelines do not grant permission to access or use source data.

## 1. Annotation unit and prerequisites

One case is one adjudicable criterion (or clause) within a documented dossier and a bounded evidence set. Before annotating any material, the data owner and research lead must confirm access rights, permitted research use, privacy controls, and any required de-identification. Do not copy restricted content into the research workspace before that approval.

For every eventual case, preserve a stable `case_id`, `dossier_id`, `source_family_id`, criterion reference, source registry IDs, document IDs and SHA-256 hashes, source locators, and the dataset split. A `source_family_id` must group an original dossier and all copies, translations, OCR derivatives, extracts, and cases derived from it so they cannot cross splits.

Annotators must have the applicable criterion definition and the authorized evidence context. Do not infer facts that are absent from the record, and do not treat the filename, a prior system output, or an unverified summary as evidence.

## 2. Gold-label definitions

Use exactly one final `gold_label` for the evaluation target:

| Label | Apply when | Do not use it to mean |
|---|---|---|
| `CONFORMING` | Authorized, relevant, sufficiently current and attributable evidence supports that the criterion is met, and no unresolved material contradiction undermines that conclusion. | A plausible claim, a correct quotation by itself, or absence of a recorded failure. |
| `NON_CONFORMING` | Authorized and attributable evidence establishes a material failure to meet the criterion within the defined scope and time. Record the failure evidence and its locator. | A missing file or an unverified allegation by itself. |
| `INSUFFICIENT_EVIDENCE` | The available authorized record does not provide enough reliable evidence to decide whether the criterion is met. The gap is identifiable, but the criterion is not proven inapplicable. | Proof of failure, proof of conformity, or a criterion that does not apply. |
| `NOT_APPLICABLE` | The criterion does not apply to the audited unit, activity, time, or scope, and that exclusion is supported by an explicit scope fact or rule. Record why it is out of scope. | Missing evidence, inability to find a document, or low confidence. |
| `REQUIRES_HUMAN_REVIEW` | A material ambiguity, unresolved evidence conflict, questionable source authority, consequential OCR/layout uncertainty, scope interpretation, or specialist judgment prevents a reliable automatic disposition. State the exact trigger. | A general-purpose label for all difficult cases or a substitute for documenting a solvable evidence gap. |

The label describes the adjudicated research ground truth. Separately set `expected_abstention` and `expected_human_review` to express the expected system behavior. For `INSUFFICIENT_EVIDENCE`, abstention is expected. For `REQUIRES_HUMAN_REVIEW`, abstention and human review are both expected. A clear `NOT_APPLICABLE` case is a positive scope determination, not an abstention.

## 3. Distinguishing common evidence situations

### Missing or insufficient evidence

Record what evidence would be needed, what authorized evidence was actually available, and why it is inadequate. If no candidate document exists, an empty `documents` array is permitted only when the dossier/source provenance itself is documented. Do not turn absence of evidence into `NON_CONFORMING` unless a separate, explicit requirement makes the absence itself a demonstrated failure.

### Conflicting evidence

Record each material source separately with its own document ID, hash, locator, relevant date/version, and excerpt where authorized. Explain the specific contradiction (for example, incompatible status, dates, scope, or values). Do not silently select the favorable or newest-looking source. If a documented precedence rule resolves the conflict, cite that rule and apply it consistently; otherwise use `REQUIRES_HUMAN_REVIEW` when the contradiction could change the disposition. A mere evidence gap without opposing evidence is `INSUFFICIENT_EVIDENCE`, not a conflict.

### Not applicable

Identify the scope condition or authoritative applicability rule that excludes the criterion and retain its source locator. If applicability cannot be established from evidence, do not use `NOT_APPLICABLE`; use `INSUFFICIENT_EVIDENCE` or `REQUIRES_HUMAN_REVIEW` according to the unresolved issue.

### Human review

Use `REQUIRES_HUMAN_REVIEW` only when the unresolved issue is material and cannot be safely resolved under the written protocol. Record the reason and the expertise or source-owner decision needed. Potential triggers include contradictory authoritative sources, an ambiguous clause interpretation, unresolved document authenticity/version, OCR that may alter meaning, an unclear table or handwritten mark, or sensitive content requiring a data steward.

## 4. Quotation, source and locator rules

A quotation is correct only if it is verbatim, attributed to the right source/version, and traceable to a locator. Do not silently normalize, translate, repair OCR, or omit qualifiers inside a quote. If a transcription correction is necessary, preserve the source-faithful transcription and record the correction separately as a note under authorized handling.

**A correct quotation does not prove correct reasoning.** The annotator must independently establish that the quote is relevant to the criterion, applies to the same unit and time, is sufficiently complete, supports the chosen conclusion, and is not defeated by stronger or contradictory evidence. A quote that is accurate but irrelevant, stale, out of scope, or misinterpreted does not support `CONFORMING` or `NON_CONFORMING`.

Use stable locators: PDF page or page range; DOCX paragraph/table-row-cell index; XLSX sheet and cell/range; or a documented section locator. Mark locator precision as `exact`, `approximate`, or `unavailable`. Never invent a page number. If a locator cannot be established, set it to `unavailable` and explain the limitation; do not treat that record as precisely grounded.

## 5. Independent annotation and adjudication

1. Where capacity permits, two trained annotators independently label each case before seeing one another's labels or rationales. They should be blind to candidate-system outputs and optimizer feedback.
2. Each annotation is an immutable record with a pseudonymous annotator ID, label, rationale, timestamp, and annotation ID. Corrections create a new version/record; they do not overwrite or delete the original annotation.
3. Compare annotations only after independent work is recorded. Any label disagreement, materially different rationale, evidence-selection disagreement, or disagreement about applicability triggers adjudication.
4. A qualified adjudicator reviews the source evidence and both original annotations, records the final label, rationale, adjudicator ID (pseudonymous), reviewed annotation IDs, and the rule applied. The final `gold_label` must match the adjudication record.
5. Preserve all initial labels and disagreement details. Do not replace the individual labels with only the consensus label. If unresolved, keep the record out of evaluation-ready splits until resolved; record the blocker rather than guessing.
6. Report reviewer availability and agreement limitations. Do not claim inter-annotator reliability unless it is actually calculated from the retained independent annotations using a pre-specified method.

## 6. Evidence and provenance record

For each source document used, record a stable pseudonymous source ID, document ID/type, SHA-256 of the authorized source file, locator, and exact evidence excerpt only when its use is approved. Link every source ID to a source registry entry documenting title/reference, version, rights basis, authorization decision, privacy/de-identification review, and opaque references to protected owner and approval records. `authorization_ref` in a case must exactly match the registered `approval_ref` for every linked source. Because v0.1 provides one case-level reference, reject a multi-source case if its sources do not share the same approval reference; do not infer equivalence between separate approvals. Authorization and privacy review are independent gates, and each source must have `authorization_status=authorized`, `approved_for_research=true`, and `privacy_review_status=approved` before use. Keep any sensitive crosswalk separately under the data owner's controls; do not put names, contact details, or direct identifiers in case data, fixtures, or public metadata.

The validator is intended to reject undocumented or unapproved sources, malformed hashes/locators, unresolved annotation conflicts, duplicate case IDs, and source/document families split across partitions. Passing validation is a structural gate, not proof that the scientific label is correct.

## 7. Split and leakage safeguards

Assign splits by dossier/source-family before creating derivative cases. All versions, OCR outputs, translations, excerpts, corrected copies, related cases, and feedback derived from one source family stay in one split. Record the assignment in a versioned split manifest with stable IDs and hashes.

Candidate generation and tuning may use Development; Validation may be used only under the pre-specified selection protocol. Held-out Test is sealed until candidate and protocol are frozen; do not expose its items, labels, or item-level feedback to the optimizer. Regression/Safety is separately maintained for fixed regression and safety checks and is not tuning feedback unless the protocol explicitly permits aggregate use. Never move a case between splits to improve results after inspecting outcomes; record any approved change and create a new manifest/version.

## 8. Versioning and change control

This is v0.1 guidance, not an approved research decision. Changes to label definitions, inclusion rules, adjudication, or split policy require review and a dated, approved record in the authorized research decision process before implementation. Retain prior guideline versions and record which version governed each annotation batch.
