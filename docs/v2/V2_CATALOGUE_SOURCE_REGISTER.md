# V2 University Internal Audit Catalogue — Source Register

- **Status:** Selected by the project owner as the V2 institutional audit-catalogue source on 2026-11-22; bilingual English translations (`PROJECT_PRODUCED_UNRATIFIED`) completed and verified in TASK V2-10.
- **Source title (cover):** كتاب تعليمات التدقيق الداخلي وفق ISO 21001:2025
- **Source file on disk:** `docs/reference/كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1).pdf` (identical copy at repo root; historically referenced in earlier notes as `كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1)(5).pdf`)
- **Format / size:** PDF, 10 pages, 396,258 bytes
- **PDF SHA-256:** `b73978afe0f628514d2b316042f621103305422bf61b36775b83c636433294a3`
- **Structured JSON (`docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json`):**
  - Historical Arabic-only JSON SHA-256: `92afdfe7546a1429f4fcffe06b2894cf6e25f5e77980d2c5bf09f85fe480b30a`
  - Current bilingual JSON SHA-256 (TASK V2-10): `c36746f99ef8174d24873c1eb408a8a0a81a27a500b7bf9fff222ba5b775c23c` (`72/72` questions and `83/83` evidence items translated with `translation_status: "PROJECT_PRODUCED_UNRATIFIED"`)
- **Cover status wording:** `نسخة رسمية للاعتماد` (official version for approval — cover wording only; `institutional_ratification_reference` remains `null`)
- **Project status:** Adopted as the selected source for the university's institutional checklist questions and required-evidence catalogue, by explicit project-owner direction.
- **Superseding Clarification (2026-11-25, TASK V2-08):** This source was selected by the project owner as the V2 institutional checklist catalogue source (`نسخة رسمية للاعتماد` on cover); formal university-wide ratification and any future English translation/ISO normative clause crosswalk remain subject to formal institutional governance approval. In the runtime UI (`SystemConfigurationView`), structural/source dry-run validation (`uniqueDomainsCount`, `uniqueQuestionsCount`, `uniqueEvidenceItemsCount`) is explicitly separated from bilingual English translation readiness (`questionsWithMissingEnTranslation`, `evidenceItemsWithMissingEnTranslation`).

## 1. Important classification

This document is the **University's institutional internal-audit checklist catalogue aligned to ISO 21001:2025**. It contains:
- Common university audit domains, questions, and evidence.
- Entity-specific audit domains, questions, and evidence.
- Internal audit methodology and report contents.
- A blank internal audit report template.

It is **not** the full normative text of ISO 21001:2025 and does not provide a complete clause/requirement hierarchy or ISO clause-number crosswalk. Therefore:
- Import its questions and evidence into the institutional checklist/catalogue model (`InstitutionalChecklist`, `InstitutionalAuditDomain`, `InstitutionalChecklistQuestion`, `InstitutionalRequiredEvidenceItem`, and the approved question/evidence relationships).
- Do not treat an institutional question as an ISO normative requirement.
- Do not fill `IsoClauseHint` or create `IsoClause`/`IsoRequirement` rows from guesses.
- Any future normative clause mapping must come from a separate authorized source or formally reviewed mapping.

## 2. Page map verified

| PDF page | Content |
|---:|---|
| 1 | University title page; internal audit instructions; reference to ISO 21001:2025; "نسخة رسمية للاعتماد" |
| 2 | Purpose, reference sources, and six-stage audit methodology |
| 3 | Common/general audit checklist |
| 4 | Entity-specific checklists: Colleges, Library, Computer Center |
| 5 | Entity-specific checklists: Health Center, Admissions & Registration, Procurement |
| 6 | Entity-specific checklists: Scientific Research, Presidency Diwan; required audit-report sections |
| 7–10 | Blank internal audit report form |

## 3. Catalogue inventory extracted from pages 3–6

Counts below are manually derived from the visible table groups. They must be verified again by deterministic import validation.

### 3.1 Common domains (apply across the supported units)

| Common domain | Questions | Required evidence items |
|---|---:|---:|
| Organizational Structure | 3 | 4 |
| Job Descriptions | 3 | 3 |
| Document and Record Control | 3 | 4 |
| Strategic Plan | 3 | 3 |
| Performance Indicators | 3 | 3 |
| SWOT Analysis | 2 | 2 |
| Risk Management | 2 | 3 |
| Training and Competence | 2 | 3 |
| Complaints and Beneficiary Satisfaction | 3 | 3 |
| **Common subtotal** | **24** | **28** |

### 3.2 Entity-specific additions

| Entity as named in the guide | Domains | Questions | Evidence items |
|---|---:|---:|---:|
| Colleges | 4 | 8 | 8 |
| Library | 4 | 7 | 7 |
| Computer Center | 3 | 6 | 6 |
| Health Center | 4 | 7 | 8 |
| Admissions and Registration | 4 | 6 | 8 |
| Procurement | 4 | 6 | 8 |
| Scientific Research | 4 | 5 | 6 |
| Presidency Diwan | 3 | 3 | 4 |
| **Entity-specific subtotal** | **30** | **48** | **55** |

### 3.3 Unique catalogue totals

When common domains are stored once and entity-specific additions are stored separately:
- **39 unique domains** (9 common + 30 entity-specific).
- **72 unique questions** (24 common + 48 entity-specific).
- **83 unique evidence items** (28 common + 55 entity-specific).
- The eight entity profiles use the common catalogue plus their own specific additions.

The College section (`COLLEGES`: `13` domains / `32` questions / `36` evidence items) is retained in the source register and activated per supervisor direction (`REQUIRED_PER_SUPERVISOR_DIRECTION`) as a distinct per-college workspace inside the shared React application.

## 4. Cross-check against the current V1 Health Center seed

The existing V1 `InstitutionalChecklistCatalogSeed.cs` describes:
- 13 domains = 9 shared + 4 Health Center-specific.
- 31 questions = 24 shared + 7 Health Center-specific.
- 36 evidence items = 28 shared + 8 Health Center-specific.
- 90 question-to-evidence links.

The page 3 and Health Center sections of the selected PDF have the same group structure and counts. This is a strong structural cross-check for the existing V1 Health Center subset. During V2 ingestion, exact Arabic wording and evidence labels still need a source-to-seed comparison; do not blindly preserve old English translations or advisory ISO hints without review.

## 5. Question-to-evidence relationship rule

The PDF groups evidence items under a domain containing one or more questions; it does not explicitly print a separate per-question mapping matrix.

Current V1 code links every evidence item in a domain to every question in that domain. Extending this existing rule across the full catalogue would produce a derived estimate of **165 question/evidence links**. This number is a design-derived result, not a count printed in the PDF. The import implementation must document and test the chosen mapping rule and avoid silently presenting the derived link count as source data.

## 6. Source anomalies and approval/provenance caveat

The project owner has selected this PDF as the catalogue source for V2. The cover wording says `نسخة رسمية للاعتماد`; the reviewed pages do not visibly show a separate approval decree/reference, approving authority signature, or effective date for the catalogue itself.

The Library satisfaction row appears to repeat the evidence labels shown under Electronic Resources (`اشتراكات` and `تقارير التحديث`). Preserve this source wording and flag the repeated grouping for catalogue-owner review; do not silently replace or deduplicate it.

Therefore the application/source registry should record:
- `source_selection_status = PROJECT_OWNER_SELECTED`
- `document_cover_status = OFFICIAL_VERSION_FOR_APPROVAL`
- Institutional approval reference/effective date as pending unless a separate ratification record is supplied.

Do not misrepresent the cover wording as proof of a completed university ratification.

## 7. Structured transcription

A machine-readable source transcription has been added at:

`docs/v2/source-data/zu_university_internal_audit_catalogue_iso21001_2025.json`

The JSON was parsed and validated in the planning workspace:
- 9 common domains.
- 8 entity profiles.
- 39 unique domains.
- 72 questions.
- 83 evidence items.
- Source pages are recorded as PDF pages 3–6.
- No ISO clause hints or normative clause rows were inferred.
- College UI remains explicitly deferred.
- The Library evidence-label anomaly remains flagged.

This is a structured transcription draft for review, not yet a runtime database seed. It must pass source-to-JSON wording review and a reviewed import implementation before it is activated.

## 8. Import requirements

1. Preserve this exact PDF and its SHA-256 as the source asset in the controlled project reference directory.
2. Assign stable, deterministic codes to common domains, entity-specific domains, questions, and evidence items. Codes must not be mistaken for ISO clause numbers.
3. Preserve the exact Arabic wording from the PDF. English translations must be reviewed and marked as project translations unless a university-approved English version exists.
4. Use a separate common-domain scope and unit-specific applicability for each entity.
5. Retain the College catalogue data without activating the College UI before the owner's decision.
6. Keep report-template fields separate from checklist questions/evidence.
7. Do not seed made-up ISO clause numbers or normative requirements from this guide.
8. Validate expected counts (39 domains, 72 questions, 83 evidence items), uniqueness, ordering, references, and source provenance in isolated V2 tests.
9. Compare the Health Center V2 projection against the V1 13/31/36 subset to prevent regression.
10. Preserve a versioned catalogue snapshot in each audit so future edits never rewrite historical audit requirements.
