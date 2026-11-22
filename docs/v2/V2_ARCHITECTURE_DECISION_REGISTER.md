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

College/faculty UX remains deferred until the project owner receives the university's decision.

## V2-ADR-003 — ISO 21001:2025 catalogue ingestion

**Status:** USER-CONFIRMED AUTHORIZATION; SOURCE INGESTION BLOCKED PENDING SOURCE FILE

The project owner has authorized import of the approved ISO 21001:2025 catalogue.

Verified repository/library findings:
- `scripts/add_iso_21001.sql` currently inserts only the top-level `ISO_21001_2025` record.
- `ai-service/data_definitions/standards/iso_21001_reference.yaml` is marked `DOCUMENTED_IN_WORKING_DRAFT`, and cannot be promoted as normative content.
- The source inventory identifies the 2025 standard PDF (`TOP-0013`) as a 73-page scan with zero extractable-text pages. The actual PDF bytes were not available in the reviewed repository/library results.
- The extractable Arabic source (`TOP-0012`) is the 2018 edition and must not be substituted for 2025.
- The 208-row mapping review sheet is described as a working-draft crosswalk, not the normative standard.

Rules:
1. Import from the actual approved 2025 source only.
2. Separate normative ISO clause/requirement records from university checklist questions and entity-specific applicability mappings.
3. Preserve source identifiers, SHA-256, edition, page/section locators, language, approval metadata, and import manifest.
4. Mark uncertain/derived crosswalks separately from approved mappings.
5. Validate hierarchy, uniqueness, completeness, and references.
6. Do not fabricate, infer from memory, or borrow wording from the 2018 edition.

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

**Status:** RECOMMENDED / PENDING APPROVAL

Maintain versioned entity profiles, questions, evidence items, applicability rules, and catalogue approval metadata. Each audit must freeze the exact applicable catalogue version at scope ratification. Catalogue changes must not silently mutate an existing audit's obligations.

## V2-ADR-008 — Roles, organizational scopes, and separation of duties

**Status:** REQUIRES V2 GOVERNANCE APPROVAL

V1's single operational Quality Manager rule is frozen for V1. V2 role expansion requires an explicit role/permission matrix:
- Role catalogue and role lifecycle.
- University, entity, and audit scopes.
- Submission, audit, review, approval, and closure authority.
- Separation of duties and conflict-of-interest rules.
- Revocation and historical attribution.
- API-level allow/deny tests across all roles and entities.

Do not reactivate historical draft roles or retired endpoints simply because they exist in old documents.

## V2-ADR-009 — AI boundary

**Status:** USER-CONFIRMED V1 PRINCIPLE; RETAIN IN V2

AI remains optional, isolated, and advisory-only. It must not autonomously approve findings, promote evidence, alter official policy, change user permissions, or transition/close audits. Manual workflows must continue when AI is offline. Adaptive-agent research remains separate from the production operational system.

## V2-ADR-010 — Scanned-document OCR

**Status:** RECOMMENDED / PENDING APPROVAL

The current system identifies scanned PDFs as requiring OCR, but no built-in OCR engine is documented. Decide whether OCR is a required application capability. If approved, test Arabic/English extraction, page provenance, confidence, corruption cases, and human verification. OCR output must not become an authoritative compliance decision.

## V2-ADR-011 — College/faculty experience

**Status:** DEFERRED BY USER

Do not choose between a shared faculty interface and independently designed faculty experiences before the project owner completes university consultation. Preserve an extensible entity boundary so the decision does not require rewriting the shared catalogue, authorization, and evidence foundations.

## V2-ADR-012 — Application-level evidence storage behavior

**Status:** RECOMMENDED / PENDING APPROVAL

The project team must test evidence ingest, versioning, hashes, quarantine, access control, retrieval, persistence, and restore behavior in its isolated test environment. The university owns the production storage platform, hosting permissions, capacity, backups, and production operations.

## V2-ADR-013 — Repository governance and CI

**Status:** RECOMMENDED / PENDING APPROVAL

Protect release refs, require reviewed pull requests, and require passing CI checks for backend, frontend, AI tests, security/dependency checks, catalogue validation, and release artifact creation. Repository branch protection is a GitHub setting and must be verified separately from source changes.

## Decision closure rule

A recommendation is not approved merely because it appears in this document. Approval must record owner, date, options, rationale, consequences, and the evidence required. University-owned responsibilities are handed over; they are not counted as project implementation defects.
