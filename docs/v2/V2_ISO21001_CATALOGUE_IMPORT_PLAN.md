# University Internal Audit Catalogue Import Plan (ISO 21001:2025 Reference)

- **Status:** Project-owner-selected source found; import authorized; implementation not yet performed.
- **Target application model:** Institutional checklist, domain, question, required-evidence, and question/evidence-link entities.
- **Planning branch:** `v2/planning`
- **Prepared:** 2026-11-22

## 1. Selected source

- **File:** `كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1)(5).pdf`
- **Cover title:** `كتاب تعليمات التدقيق الداخلي وفق ISO 21001:2025`
- **Cover wording:** `نسخة رسمية للاعتماد`
- **Length:** 10 PDF pages
- **Size:** 396,258 bytes
- **SHA-256:** `b73978afe0f628514d2b316042f621103305422bf61b36775b83c636433294a3`
- **Selection:** The project owner explicitly selected this file as the catalogue to adopt for V2 on 2026-11-22.

The source and page-by-page inventory are documented in `V2_CATALOGUE_SOURCE_REGISTER.md`.

## 2. What this source is

This is the University's institutional internal-audit catalogue aligned to ISO 21001:2025. It contains common checklist domains, unit-specific checklist questions and required evidence, audit methodology, report requirements, and a report form.

It is not the full normative ISO 21001:2025 standard text and does not contain a complete clause/requirement hierarchy or an explicit ISO clause-number crosswalk.

**Implementation consequence:** Import its questions and evidence into the institutional checklist entities. Do not insert these questions as normative ISO requirements in `iso_requirements`.

## 3. Verified inventory

| Catalogue layer | Domains | Questions | Evidence items |
|---|---:|---:|---:|
| Common | 9 | 24 | 28 |
| Colleges | 4 | 8 | 8 |
| Library | 4 | 7 | 7 |
| Computer Center | 3 | 6 | 6 |
| Health Center | 4 | 7 | 8 |
| Admissions & Registration | 4 | 6 | 8 |
| Procurement | 4 | 6 | 8 |
| Scientific Research | 4 | 5 | 6 |
| Presidency Diwan | 3 | 3 | 4 |
| **Entity-specific subtotal** | **30** | **48** | **55** |
| **Unique catalogue total (common stored once)** | **39** | **72** | **83** |

The College catalogue is retained in the source inventory, but the College UX/operational rollout remains deferred pending the project owner's university consultation.

## 4. Existing V1 Health Center cross-check

The existing V1 seed has 13 domains, 31 questions, and 36 evidence items:
- 9 common domains + 4 Health Center-specific domains.
- 24 common questions + 7 Health Center-specific questions.
- 28 common evidence items + 8 Health Center-specific evidence items.

These counts and the visible Arabic content structure match the common-plus-Health-Center subset in the selected guide. Preserve the old seed as historical V1 baseline and create a separately reviewed V2 catalogue version; do not overwrite V1 records in place.

## 5. Import design

Target separation:
- `InstitutionalChecklist`: checklist version and source metadata.
- `InstitutionalAuditDomain`: 9 common domains plus 30 unit-specific domain records.
- `InstitutionalChecklistQuestion`: 24 common questions plus 48 unit-specific questions.
- `InstitutionalRequiredEvidenceItem`: 28 common evidence items plus 55 unit-specific evidence items.
- `InstitutionalQuestionRequiredEvidence`: explicit links according to a documented evidence-link policy.

Use stable deterministic identifiers/codes and ordering. Do not encode ISO clause numbers into locally assigned question/evidence codes.

### Evidence-link ambiguity

The PDF groups evidence at the domain/topic block level; it does not publish a distinct question-to-evidence matrix. The current V1 seed links every evidence item in a domain to every question in that domain. Extending that existing behavior to all V2 catalogue entries yields a derived estimate of 165 links, not a source-published count. The implementation must document this rule and verify it against the meaning of each group. Do not present 165 as a figure printed in the source.

### Source anomaly requiring review

In the Library section, the evidence labels shown under "Electronic Resources" and "Beneficiary Satisfaction" appear repeated ("اشتراكات" and "تقارير التحديث"). Preserve the source text and flag the duplicate for review by the catalogue owner. Do not silently replace it with guessed labels such as surveys or complaint reports.

## 6. Normative ISO clause/requirement mapping

The selected guide does not include complete ISO clause numbers or normative requirement wording. Therefore:
- Do not generate `IsoClause` or `IsoRequirement` rows from this document.
- Do not populate `IsoClauseHint` based on inference.
- Do not reuse ISO 21001:2018 content as if it were 2025.
- Any approved clause-level mapping must come from a distinct authoritative source or a separately reviewed mapping and must carry its own provenance.

This does not block importing the selected institutional checklist questions/evidence.

## 7. Approval/provenance status

Record separate fields/metadata for:
- `source_selection_status = PROJECT_OWNER_SELECTED`
- `document_cover_status = OFFICIAL_VERSION_FOR_APPROVAL`
- Source filename, SHA-256, page locator, import version, import timestamp, and reviewer.

The reviewed PDF pages do not visibly show a separate ratification reference, approval signature, or effective date. Do not claim these have been verified. If the university later provides a separate approval record, attach it to the catalogue version.

## 8. Structured transcription artifact

The initial machine-readable transcription is available at:

`docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json`

It parses successfully and its validated totals match the source inventory: 39 unique domains, 72 questions, and 83 evidence items. It records source page numbers 3–6, preserves the repeated Library labels as an anomaly, leaves English translations blank because they are not supplied by the source, and contains no inferred ISO clause hints.

The JSON remains a reviewable source transcription, not a production/runtime seed. Complete source-to-data review before loading it into the application.

## 9. Import procedure

1. Preserve the source PDF and verify its SHA-256 before every import.
2. Transcribe/parse page 3 common domains and pages 4–6 entity checklists.
3. Preserve the original Arabic content exactly.
4. Create reviewed English translations only where needed; identify them as translations unless an approved bilingual source is supplied.
5. Create stable domain/question/evidence codes and ordering.
6. Build shared-vs-entity-specific scope links.
7. Apply the reviewed evidence-link mapping rule.
8. Flag the Library duplicate evidence labels for decision rather than correcting them silently.
9. Keep College catalogue entries, but disable operational UX until the UI decision is made.
10. Validate 39 domains, 72 questions, 83 evidence items; uniqueness, ordering, and all foreign-key references.
11. Verify the Health Center V2 projection against the V1 13/31/36 baseline.
12. Run API, UI, audit-snapshot, and regression tests in an isolated V2 test environment.
13. Retain the source-to-record import manifest and validation report.

## 10. Acceptance criteria

The import is complete only when:
- Every record traces to a PDF page/table row.
- Arabic text matches the source.
- English translations are reviewed and labelled.
- Counts and relationships validate.
- Duplicate/anomalous source entries are explicitly resolved or retained with an approved note.
- Common and entity-specific scopes are correct.
- College records are preserved without prematurely enabling its UI.
- No normative ISO clause text or crosswalk is invented.
- The V1 Health Center regression baseline remains preserved.
- All catalogue and workflow tests pass.
