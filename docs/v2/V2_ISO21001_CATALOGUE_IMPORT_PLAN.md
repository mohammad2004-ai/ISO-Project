# ISO 21001:2025 Authoritative Catalogue Import Plan

- **Status:** Import authorized by project owner; source data currently unavailable in an ingestible approved form.
- **Target application catalogue:** `ISO_21001_2025`
- **Target runtime models:** `IsoStandard`, `IsoClause`, `IsoRequirement`
- **Planning branch:** `v2/planning`
- **Prepared:** 2026-11-22

## 1. Authorization

The project owner has explicitly authorized the project to import the approved ISO 21001:2025 catalogue. This authorizes implementation and ingestion; it does not authorize the project to invent normative wording or to substitute a different edition.

## 2. Source findings

Verified in the current repository:
- `scripts/add_iso_21001.sql` inserts the standard header only; it creates no clauses or requirements.
- `ai-service/data_definitions/standards/iso_21001_reference.yaml` includes a limited clause list and is labelled `DOCUMENTED_IN_WORKING_DRAFT`.
- Existing checklist YAML files are unit-specific working documents, not the complete normative standard catalogue.

Verified in available library inventory/search results:
- `TOP-0013` — `ISO 21001 2025.pdf`: described as a 73-page scanned PDF with zero extractable-text pages. The PDF bytes themselves were not available in the repository/library results retrieved for this planning update.
- `TOP-0012` — `1- عربى ISO 21001 2018.pdf`: extractable Arabic text, but it is the 2018 edition and must not be used as the 2025 catalogue source.
- `TOP-0014` — a one-page training agenda, not the full standard.
- A 208-row `Q-Intel_iso_mapping_review_sheet.csv` is described as a working-draft crosswalk, not the normative standard itself.
- A 228-row `Q-Intel_checklist_item_inventory.csv` is a checklist inventory, not the complete normative standard.

**Conclusion:** The import is authorized, but its source prerequisite is not met in the current working context. Do not mark the catalogue complete and do not generate missing clauses from memory.

## 3. Required input

Provide the actual approved ISO 21001:2025 PDF or a university-authorized official text export containing the clause and requirement content. It should include:
- Edition and publication/approval details.
- Source filename or source ID.
- Approval record/authority for its use by the university.
- Readable clause hierarchy and requirement content.
- Arabic and English text where the official approved source supplies both.
- Any official errata or correction record relevant to the supplied edition.

The project team will retain the source hash and use page/section locators. If the only available 2025 PDF is scanned, controlled extraction/OCR will be required and every extracted row will be reviewed against the source before import.

## 4. Normative catalogue vs. institutional mapping

Import in clearly separated layers:

### Layer A — Normative ISO catalogue

Target entities:
- `iso_standards`
- `iso_clauses`
- `iso_requirements`

Only approved source content belongs here. Preserve parent-child clause relationships and exact identifiers. Requirement descriptions must be traceable to the original page/section.

### Layer B — University checklist and applicability

Keep separate:
- Institutional audit questions.
- Required-evidence items.
- Question-to-evidence links.
- Entity applicability decisions.
- Conditional rules.
- Approved and working-draft status.
- Effective dates and catalogue version.

Do not set `IsoRequirement.IsMandatory` merely because the clause appears in the normative standard. Unit-specific applicability is a separate governance mapping.

## 5. Import procedure

1. Receive and hash the approved 2025 source.
2. Confirm edition, language, approval reference, and source integrity.
3. Extract/parse clauses and requirements into a staging representation.
4. For scanned pages, extract in a controlled offline workflow; preserve page locators and extraction review status.
5. Perform a two-pass review: structural validation, then source-to-row content review.
6. Normalize identifiers and parent-child hierarchy without rewriting normative meaning.
7. Detect duplicate clause numbers, duplicate requirement codes, missing parents, orphan requirements, and incomplete translations.
8. Produce an import manifest with source hash, importer version, timestamp, row counts, reviewer, and approval provenance.
9. Load only into an isolated project test store/database fixture.
10. Verify exact row counts, hierarchy, references, hashes, and user-interface display.
11. Run API, UI, audit-snapshot, mapping, and regression tests.
12. Obtain review sign-off before considering the catalogue ready for use.

## 6. Acceptance criteria

The catalogue is complete only when:
- The source is confirmed as ISO 21001:2025, not 2018.
- Every imported clause and requirement is traceable to the source.
- All parent-child relationships and identifiers validate.
- Arabic/English values are verified against the approved source.
- There are no duplicate or orphaned rows.
- Normative requirements are separated from institutional checklist items.
- Entity applicability is separately versioned and approved.
- Import is reproducible and idempotent in the project-controlled test environment.
- All catalogue/API/UI/audit snapshot tests pass.
- The import manifest and review evidence are retained.

No count such as 20, 42, or any other expected number may be hardcoded as complete unless confirmed by the approved source and validated against the full edition.
