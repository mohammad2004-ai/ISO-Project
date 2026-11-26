# V1 Deferred Work Inventory — ZU-ISO-System V2

- **Status:** Updated, repository-backed inventory; all entries require scope traceability.
- **Baseline:** `main@61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Planning branch:** `v2/planning`
- **Prepared:** 2026-11-22

## 1. Scope and ownership

This register distinguishes application work owned by this project from decisions and integrations owned by Zarqa University. Items assigned to the university are not V2 implementation tasks. They remain handover dependencies only where the delivered application needs them to operate in the university environment.

The project team must not implement PostgreSQL 18 conversion, university IAM/SSO, university scanner integration, or deployment to the university's live production server.

## 2. Project-owned V2 work

| ID | Work item | Evidence / current state | V2 disposition and exit criteria |
|---|---|---|---|
| P-01 | University-wide operational scope beyond `HEALTH_CENTER` | V1 UAT restricts operational writes to the Health Center; other units remain read-only. | Approve and implement the selected non-college entities. Define unit owners, workflows, roles, catalogue, and data isolation. |
| P-02 | Purpose-built interface for each supported entity | Current UI includes Health Center-oriented flows; no separately approved production experience exists for every unit. | Design and implement a genuinely distinct UX per supported entity: navigation, dashboards, questions, evidence, forms, workflows, reports. No clone-and-rename. |
| P-03 | College/faculty UX decision | Project owner deferred the shared-vs-dedicated college UI choice pending university consultation. | Keep college UX unimplemented and uncommitted until the project owner supplies the decision. |
| P-04 | ISO 21001:2025 authoritative catalogue ingestion | `scripts/add_iso_21001.sql` inserts only the top-level standard; clauses and requirements remain empty. The 2025 YAML reference is marked `DOCUMENTED_IN_WORKING_DRAFT`. | **Authorized by project owner.** Import only from the actual approved 2025 source. Preserve provenance, SHA-256, edition, page/section locators, source language, hierarchy, and approval metadata. Validate and test catalogue completeness. |
| P-05 | Obtain usable source for the approved ISO 21001:2025 catalogue | Inventory records `TOP-0013` as a 73-page scanned PDF with zero extractable text; source bytes were not available in the reviewed repo/library results. The extractable Arabic edition `TOP-0012` is ISO 21001:2018, not 2025. | **Current blocker to P-04.** Obtain the actual approved PDF or an authorized official clause/requirement extract in a readable format. Do not substitute 2018 or working drafts. |
| P-06 | Separate normative standard text from institutional applicability | Prior project notes explicitly distinguish normative ISO requirements from unit-specific applicability decisions. | Implement separate data structures/metadata for standard clauses, standard requirements, institutional checklist items, and per-entity applicability mappings. Never infer mandatory applicability silently. |
| P-07 | Entity-specific official catalogues | The selected university guide contains specific lists for Colleges, Library, Computer Center, Health Center, Admissions & Registration, Procurement, Scientific Research, and Presidency Diwan, plus common domains. | **Source coverage available; import and validation remain open.** Build entity-specific question/evidence catalogues from the guide. Keep College UI/rollout deferred. Review source anomalies and catalogue status before activation. |
| P-08 | Reconcile legacy AI YAML checklist status mismatch | `entities/center_health.yaml` labels an admin checklist assignment `APPROVED`, but `checklist_admin_2026.yaml` says `DOCUMENTED_IN_WORKING_DRAFT`. | Do not use these legacy YAML status labels as the V2 source of truth. The selected PDF is the checklist content source; its cover status is recorded exactly as `OFFICIAL_VERSION_FOR_APPROVAL` until a separate ratification record is supplied. |
| P-09 | Generalize unit submission workflows | Current portal/service are Health Center Representative-specific. | Define and implement the approved submission/review experience for each supported entity, using its own question and evidence catalogue. Do not grant audit authority implicitly to submitters. |
| P-10 | Final V2 roles and scope model | V1 preserves the Quality Manager as sole operational role; historical role matrices are draft proposals, not V2 approval. | Create an approved V2 role/permission matrix, organizational scopes, audit scopes, revocation rules, separation-of-duties controls, and server-side deny tests. |
| P-11 | 15 synthetic test users | Legacy `scripts/seed_synthetic_test_users.sql` inserts three synthetic users; the current runtime is Native JSON, so that SQL seed is not the active runtime fixture. | Create exactly 15 synthetic test identities in isolated development/test fixtures, with unique employee references and role/scope coverage after the V2 role model is approved. Fixture must refuse to run in Production. |
| P-12 | Application-level persistence and integrity tests | V1 runtime is Native JSON with WAL/recovery and a single-process exclusive writer lock. | Retain the current runtime baseline for project-controlled tests unless explicitly re-scoped. Test all relevant constraints, append-only histories, process restart, concurrency behavior supported by the implementation, backups, restore, and crash recovery. No PostgreSQL 18 conversion. |
| P-13 | Scanned-evidence OCR decision | Current system safely identifies scanned PDFs as `OCR_REQUIRED`; no integrated OCR engine is documented. | Decide whether OCR is necessary for final application scope. If approved, use project-controlled/offline processing, preserve page provenance/confidence, and require human verification. Do not claim OCR is implemented until tested. |
| P-14 | AI model/runtime alignment | Prior readiness review records model mismatch and timeout behavior on limited CPU/hybrid hardware. | Benchmark only the project-controlled target used for the delivered AI component. Keep AI optional/advisory-only, with bounded concurrency, realistic timeouts, and tested degraded mode. |
| P-15 | External reference-corpus regression fixtures | Prior V1 notes record optional external corpus tests skipped when the approved corpus is unavailable. | Run when a lawful, approved corpus is supplied; otherwise document exact limitations and use non-sensitive synthetic fixtures. Do not claim coverage of a corpus that was not mounted. |
| P-16 | Documentation and architecture-source reconciliation | README and older architecture proposals describe PostgreSQL assumptions that conflict with the current Native JSON runtime. | Update project-owned docs to describe actual shipped runtime, test commands, limits, and handover boundaries. Mark old proposals as historical/superseded. |
| P-17 | CI quality gates and repository governance | Inspected V1 baseline branch was not protected and no `.github/workflows` files were present in the inspected tree. | Add reproducible CI for backend, frontend, AI tests, security/dependency checks, build, catalogue validation, and release artefact creation. Record repository protections separately where they require GitHub settings. |
| P-18 | ISO catalogue import validation and traceability | Current catalogue seed is incomplete; current draft YAML has no complete authoritative import manifest. | Add deterministic import manifest, source hash, duplicate detection, code/hierarchy checks, requirement counts, language checks, references validation, and tests that fail if the catalogue is incomplete or sourced from the wrong edition. |

## 3. University-owned responsibilities — not project implementation tasks

| ID | Responsibility | Current boundary |
|---|---|---|
| U-01 | University IAM/SSO service and production integration | University provides, operates, and configures the institutional identity service and its integration into the university environment. This project does not build or configure IAM/SSO. |
| U-02 | University security-scanning service and its integration | University provides and operates its scanning service and performs the university-side integration/configuration. The application must retain fail-closed scan-state semantics; the project must not fake a passing scan or disable a security gate. |
| U-03 | Live university server deployment and operation | University IT owns the production host, deployment, domain, TLS, proxy, firewall, secrets, monitoring, and ongoing operation. The project team tests its application/release package in controlled environments before handover. |
| U-04 | Production database platform and conversion | University owns production database-platform selection, PostgreSQL 18 decisions (if any), platform adaptation, production schema migration, backup/DR, and database operations. **PostgreSQL 18 conversion is removed from project scope and must not be added back as a V2 development task.** |
| U-05 | Production users and organizational records | University supplies authoritative staff identities, employee references, unit registry, and production data. The project supplies no fake staff records to production. |
| U-06 | Formal audit authorization and institutional decisions | University authorities provide genuine audit authorization, official policy decisions, and evidence of approval. Application gates must not be bypassed or populated with invented references. |

## 4. Release testing boundary

The project team owns full application testing before handover:
- Clean build, backend/frontend/AI suites, E2E, role/scope tests, catalogue tests, data-integrity/persistence, security, performance, accessibility, RTL/LTR, and recovery tests.
- Production-equivalent configuration checks in a controlled project environment.
- Verification that the application fails safely when university-managed IAM/scanner/database/hosting dependencies are unavailable.

The university owns live production deployment and operational verification. The project team must not claim that the university production server or external services were tested by the project when they were not.

## 5. V1 historical verification baseline

Task 11 records:
- .NET: 623 passed, 0 failed, 0 skipped.
- Frontend Vitest: 81 passed across 13 files.
- Frontend build: exit 0.
- Frontend lint: 0 errors, 45 warnings.
- Playwright four-tier E2E: 19 passed, 0 failed.
- Python results were not rerun in Task 11; its report refers to prior Task 10 results.

These are historical local V1 observations, not fresh V2 test results.

## 6. Closing rules

A project-owned item may be closed only with code/source references, tests, review, and retained evidence. A university-owned responsibility is not closed by project code; it is transferred as a handover requirement. A pending source document is not an approved catalogue, and a mocked external integration is not a live university integration.
