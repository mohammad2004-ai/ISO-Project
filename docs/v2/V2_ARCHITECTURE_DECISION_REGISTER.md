# V2 Architecture Decision Register — ZU-ISO-System

- **Status:** Updated decision register. Only user-confirmed entries are final project directions; recommendations remain pending.
- **Baseline:** `main@61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Planning branch:** `v2/planning`
- **Prepared:** 2026-11-22

## Status vocabulary

- **USER-CONFIRMED:** Explicit direction supplied by the project owner.
- **RECOMMENDED / PENDING APPROVAL:** Engineering recommendation requiring approval.
- **UNIVERSITY-OWNED:** Outside project implementation; the university supplies and operates it.
- **DEFERRED:** Deliberately not decided yet.

## V2-ADR-001 — Production database platform and PostgreSQL 18 conversion

**Status:** UNIVERSITY-OWNED — REMOVED FROM PROJECT IMPLEMENTATION  
**Decision owner:** University IT / database administrators

The project team will not migrate the application to PostgreSQL 18 or implement the university's production database-platform conversion. The university owns its production database platform, platform-level adaptation, production schema migration, backup/DR, and database operations.

Project scope continues to include application-domain behavior and isolated tests for the storage implementation included in the delivered release. Do not create V2 tasks or migrations for PostgreSQL 18 unless the project owner explicitly reopens the decision.

Current V1 implementation fact: `Program.cs` registers `JsonIsoDbContext`; the runtime uses the Native JSON storage engine and a single-process exclusive writer lock. This is a fact about the current code, not a recommendation that the university must use this engine for its production platform. The university is responsible for its chosen production database arrangement.

## V2-ADR-002 — Entity-specific user experiences

**Status:** USER-CONFIRMED

Each supported entity must have a purpose-built UX: information architecture, navigation, dashboards, questions, evidence, forms, workflow, reports, and terminology. The Health Center is not a universal template.

Shared primitives and design-system components may be reused where semantics are truly shared. A generic page with changed labels or cloned pages that drift independently does not satisfy the decision.

College/faculty UX is activated per supervisor direction (`REQUIRED_PER_SUPERVISOR_DIRECTION`) as a distinct per-college workspace inside the shared React application (`COLLEGES` `13/32/36` profile).

## V2-ADR-003 — University internal-audit catalogue aligned to ISO 21001:2025

**Status:** USER-CONFIRMED SOURCE SELECTION; IMPLEMENTED AND VERIFIED (`Stage6` 7/7 + TASK V2-10 PDF-to-JSON Traceability)

The project owner selected:
`docs/reference/كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1).pdf` (historically referenced as `كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1)(5).pdf`).

Verified source properties:
- 10-page PDF.
- Cover title: `كتاب تعليمات التدقيق الداخلي وفق ISO 21001:2025`.
- Cover status wording: `نسخة رسمية للاعتماد` (cover text only; `institutional_ratification_reference` remains `null` pending formal university ratification).
- PDF SHA-256: `b73978afe0f628514d2b316042f621103305422bf61b36775b83c636433294a3`.
- Structured JSON SHA-256 (TASK V2-10 bilingual `PROJECT_PRODUCED_UNRATIFIED`): `c36746f99ef8174d24873c1eb408a8a0a81a27a500b7bf9fff222ba5b775c23c` (superseding the pre-translation Arabic-only JSON hash `92afdfe7546a1429f4fcffe06b2894cf6e25f5e77980d2c5bf09f85fe480b30a`).

The document is the university's institutional audit catalogue: common domains, entity-specific questions and required evidence, audit methodology, report contents, and a blank report form.

The source inventory derives 9 common domains / 24 questions / 28 evidence items and 8 entity-specific profiles / 30 domains / 48 questions / 55 evidence items. The unique combined catalogue is 39 domains, 72 questions, and 83 evidence items when common content is stored once. The exact page-by-page inventory is in `V2_CATALOGUE_SOURCE_REGISTER.md`.

Implementation rules:
1. Use the institutional checklist entities, not the normative ISO clause/requirement tables, for these questions and evidence.
2. Preserve Arabic source wording and page locators.
3. Keep common domains distinct from each entity's specific domains.
4. Activate the `COLLEGES` catalogue data (`13/32/36`) and its distinct per-college workspace (`REQUIRED_PER_SUPERVISOR_DIRECTION`) in the shared React application while keeping it isolated from non-college units.
5. Investigate the repeated Library satisfaction evidence labels rather than silently altering them.
6. Record source selection and cover status separately; do not claim a separate university ratification decree that is not visible in the reviewed PDF.
7. The guide does not provide the full normative ISO clause/requirement hierarchy or explicit clause crosswalk. No ISO clause IDs or normative requirement descriptions may be fabricated from it.
8. Existing legacy YAML and any inferred clause hints remain non-authoritative unless independently verified.

## V2-ADR-003A — Normative ISO clause/requirement mapping

**Status:** NOT PART OF THE SELECTED CHECKLIST IMPORT; SOURCE REQUIRED ONLY IF CLAUSE-LEVEL MAPPING IS APPROVED

If V2 requires exact clause numbers and normative requirement descriptions, they must be sourced separately and reviewed. The selected 10-page university guide is sufficient as the institutional question/evidence catalogue but is not the normative ISO text.

## V2-ADR-004 — External identity IAM/SSO

**Status:** UNIVERSITY-OWNED — OUTSIDE PROJECT IMPLEMENTATION

The university owns its institutional identity service, its IAM/SSO configuration, and the integration within its environment. The project does not build or operate the university identity service. The application must retain clean authorization boundaries and document the required identity contract at handover if needed.

## V2-ADR-005 — University security-scanning service

**Status:** UNIVERSITY-OWNED — OUTSIDE PROJECT IMPLEMENTATION

The university owns its scanning service and its university-side integration/configuration. The project does not build or operate the university scanner. Application-side security semantics remain fail-closed: untrusted, missing, malformed, or failed scan status must not be treated as a pass. Do not create fake passing scan results to make tests green.

## V2-ADR-006 — Production hosting and deployment

**Status:** UNIVERSITY-OWNED — OUTSIDE PROJECT IMPLEMENTATION

The university owns production server provisioning, deployment, domain/DNS, TLS, reverse proxy, firewall, secrets, monitoring, backup/DR operations, and live production verification.

The project team owns application/release-package testing in controlled development/test and production-equivalent environments before handover. It must not claim that the actual university server was tested by the project team.

## V2-ADR-007 — Application data/catalogue model and audit snapshots

**Status:** IMPLEMENTED AND TESTED (PENDING FORMAL INSTITUTIONAL CATALOGUE RATIFICATION REFERENCE)

Maintain versioned entity profiles, questions, evidence items, applicability rules, and catalogue approval metadata. Each audit freezes the exact applicable catalogue version at scope ratification (`Stage2`–`Stage6`). Catalogue changes do not silently mutate existing audit obligations.

## V2-ADR-008 — Roles, organizational scopes, and separation of duties

**Status:** IMPLEMENTED AND SERVER-SIDE TESTED (AWAITING FORMAL UNIVERSITY GOVERNANCE SIGN-OFF)

V1's single operational Quality Manager rule is frozen for V1. V2 role expansion is implemented and enforced server-side (`QualityManagerAuthorizationGuard`, `ResourceAuthorizationService`, `SubmissionService`, `V2InstitutionalAuthorizationMatrixTests` Scenarios P–Y) across all 5 operational roles (`ROLE_QUALITY_MANAGER`, `ROLE_LEAD_AUDITOR`, `ROLE_QUALITY_OFFICER`, `ROLE_HEALTH_CENTER_REP`, `ROLE_UNIT_REPRESENTATIVE`) and all 23 operational entities (`18-*` Playwright browser verification). Formal institutional governance sign-off remains university-owned.

## V2-ADR-009 — AI boundary

**Status:** USER-CONFIRMED V1 PRINCIPLE; RETAIN IN V2

AI remains optional, isolated, and advisory-only. It must not autonomously approve findings, promote evidence, alter official policy, change user permissions, or transition/close audits. Manual workflows must continue when AI is offline. Adaptive-agent research remains separate from the production operational system.

## V2-ADR-010 — Scanned-document OCR

**Status:** RECOMMENDED / PENDING APPROVAL

The current system identifies scanned PDFs as requiring OCR, but no built-in OCR engine is documented. Decide whether OCR is a required application capability. If approved, test Arabic/English extraction, page provenance, confidence, corruption cases, and human verification. OCR output must not become an authoritative compliance decision.

## V2-ADR-011 — College/faculty experience

**Status:** REQUIRED_PER_SUPERVISOR_DIRECTION

Per supervisor direction, colleges/faculties use a distinct per-college workspace inside the shared React application (`V2EntityWorkspace` / `COLLEGES` `13/32/36` profile) while preserving clean entity boundaries across catalogue, authorization, and evidence foundations.

## V2-ADR-012 — Application-level evidence storage behavior

**Status:** RECOMMENDED / PENDING APPROVAL

The project team must test evidence ingest, versioning, hashes, quarantine, access control, retrieval, persistence, and restore behavior in its isolated test environment. The university owns the production storage platform, hosting permissions, capacity, backups, and production operations.

## V2-ADR-013 — Repository governance and CI

**Status:** RECOMMENDED / PENDING APPROVAL

Protect release refs, require reviewed pull requests, and require passing CI checks for backend, frontend, AI tests, security/dependency checks, catalogue validation, and release artifact creation. Repository branch protection is a GitHub setting and must be verified separately from source changes.

## Decision closure rule

A recommendation is not approved merely because it appears in this document. Approval must record owner, date, options, rationale, consequences, and the evidence required. University-owned responsibilities are handed over; they are not counted as project implementation defects.
