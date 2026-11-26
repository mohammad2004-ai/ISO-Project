# V2 Implementation Roadmap — ZU-ISO-System

- **Release target:** V2 final application handover
- **Status:** Planning baseline; no production/database changes authorized.
- **Planning branch:** `v2/planning`
- **V1 baseline:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`

## Governing execution rule

The project team builds and verifies the application and release package. The university owns IAM/SSO, the external security-scanning service, production hosting/deployment, and production database-platform adaptation. PostgreSQL 18 conversion is not a project task.

Each phase is complete only when its exit evidence is reviewed. No production database or configuration may be modified during project development.

## Phase 0 — Baseline and forensic inventory

Work:
- Freeze V1 baseline and record branch/commit.
- Inventory backend modules, APIs, entities, JSON collections, domain constraints, frontend screens, AI agents, checklist sources, tests, migrations, and release assets.
- Reconcile contradictory/stale documents against current code.
- Classify findings as existing capability, V1 deferral, V2 project work, university-owned responsibility, source blocker, or obsolete proposal.
- Create traceability from requirement -> module/API/data -> tests -> evidence.

Exit evidence:
- Reviewed inventory with file/path references.
- Approved V1 deferred backlog and responsibility split.
- No application/database production changes.

## Phase 1 — Approved standards and product requirements

Work:
- Import the project-owner-selected 10-page University Internal Audit Instructions guide as the authoritative institutional question/evidence catalogue.
- Preserve the catalogue PDF's SHA-256 and exact Arabic source wording.
- Separate institutional checklist items from any normative ISO clause/requirement hierarchy. The selected guide does not contain the full normative clause text or an explicit clause crosswalk.
- Do not block checklist import on normative ISO text unless the approved V2 requirements specifically require clause-level normative mapping.
- Confirm all in-scope entities (including `COLLEGES` per `REQUIRED_PER_SUPERVISOR_DIRECTION`) and their owners.
- For each entity, specify users, workflows, domains/questions, evidence, conditional rules, reports, and KPIs.
- Confirm the V2 application role/scope model.
- Implement college/faculty UX as a distinct per-college workspace inside the shared React application (`REQUIRED_PER_SUPERVISOR_DIRECTION`).
- Define measurable application non-functional requirements for the project-controlled test environment.

Exit evidence:
- Catalogue import manifest, source hash, review report, and validation tests.
- Entity-by-entity requirement catalogue with owner/source traceability.
- V2 acceptance criteria and approved application role matrix.
- College UI direction recorded (`REQUIRED_PER_SUPERVISOR_DIRECTION`: distinct per-college workspace in shared React app).

**Entry blocker:** The repository/library review found no accessible approved 2025 source bytes. The indexed 2025 PDF is described as a 73-page scan with zero extractable text; the accessible/extractable Arabic standard is 2018 and is not an acceptable substitute.

## Phase 2 — Application architecture and domain design

Work:
- Define application modules, contracts, workflow/state models, entity-specific catalogue model, audit snapshots, evidence lifecycle, and authorization model.
- Preserve the existing V1 storage implementation as the project-controlled baseline for now; test its documented semantics.
- Do not implement PostgreSQL 18 conversion, production database migration, or university database platform adaptation.
- Define explicit handover contracts for university-owned IAM/SSO, security scanning, database, and hosting.
- Resolve AI/OCR boundaries and failure behavior.

Exit evidence:
- Reviewed application architecture and data/domain model.
- Threat model and trust boundaries.
- Test plans covering all application workflows and entity differences.
- University-owned responsibilities clearly separated from project delivery.

## Phase 3 — Shared application foundations

Work:
- Build/review common UI design system, localization, RTL/LTR, notifications, error handling, and API client.
- Implement entity registry/profile contract and versioned question/evidence catalogues.
- Implement application authorization and audit traceability.
- Verify evidence validation/versioning/integrity/quarantine state behavior without pretending the university scanner is integrated.
- Add exactly 15 synthetic test users in isolated test fixtures only.

Exit evidence:
- Unit/integration/authorization tests.
- Catalogue version and snapshot tests.
- Evidence integrity, fail-closed, and history tests.
- Production fixture guard proving synthetic identities cannot be seeded into Production.

## Phase 4 — Entity-specific application experiences

For every supported non-college entity:
- Approve its experience specification.
- Design unique navigation and dashboard.
- Integrate its own approved questions, evidence requirements, and applicability rules.
- Implement its own forms, workflow, reports, and user guidance.
- Reuse shared components only where the business semantics are actually common.
- Do not implement a clone-and-rename page.

Exit evidence per entity:
- Domain-owner source/requirements review.
- UI, RTL/LTR, responsive, accessibility, and browser E2E tests.
- Question/evidence catalogue correctness and version tests.
- Full unit workflow and cross-unit authorization tests.
- Entity-specific report/export tests.

College/faculty experiences use the distinct per-college workspace (`V2EntityWorkspace` / `COLLEGES` `13/32/36` profile) in the shared React application per `REQUIRED_PER_SUPERVISOR_DIRECTION`.

## Phase 5 — AI/OCR and advanced application capabilities

Work:
- Keep AI optional, isolated, and advisory-only.
- Benchmark the model/runtime used by the project in its controlled environment.
- Align timeouts, bounded concurrency, circuit breaker, and degraded mode.
- Decide whether OCR is truly needed; if approved, implement and evaluate with human verification.
- Do not introduce production self-modifying agents or autonomous governance.

Exit evidence:
- Offline/degraded mode tests.
- Grounding/citation adversarial tests.
- No AI mutation of formal records or audit state.
- OCR evaluation report if OCR is included.

## Phase 6 — Full application verification and hardening

Work:
- Run all backend, frontend, AI, integration, browser, persistence, and catalogue tests.
- Run role/scope, cross-entity, and cross-user adversarial tests.
- Test transactions/concurrency supported by the current project storage implementation.
- Run security/static/dependency analysis.
- Run load, soak, upload, and report-generation tests against agreed project-controlled targets.
- Test crash recovery, disk-full, service restarts, AI outage, and storage backup/restore in isolated environments.
- Fix all known Critical/High defects and mandatory acceptance failures.

Exit evidence:
- Zero open Critical/High application defects.
- Zero failed mandatory release tests.
- All skips explained and approved.
- Security, performance, accessibility, catalogue, persistence, and recovery reports.

## Phase 7 — Production-equivalent release rehearsal

Work:
- Build from a clean reviewed release commit.
- Test the exact release artifacts with production-like configuration in a project-controlled environment.
- Verify required environment variables, startup/readiness fail-closed behavior, proxy/TLS behavior where locally reproducible, and service dependency handling.
- Test university-managed IAM/scanner/database dependencies only through clearly labelled contract stubs/mocks. Do not claim live integration.
- Rehearse application package upgrade/rollback against disposable project test stores, not university production.

Exit evidence:
- Reproducible artifact hashes.
- Full test and security reports.
- Release rehearsal and rollback report.
- Clear list of university-owned actions required after handover.

## Phase 8 — Final handover

Project-team deliverables:
- Reviewed source release and artifact manifest.
- Tested application package.
- Full functional/security/performance/accessibility/regression test evidence.
- ISO catalogue source/approval/import manifest and validation report.
- Entity-specific UX/catalogue/workflow documentation.
- Accurate configuration and integration-boundary documentation.
- Known limitations and university-owned responsibility register.

University-owned post-handover work:
- Configure IAM/SSO.
- Configure the university security-scanning service.
- Choose/adapt the production database platform and perform production data/schema work.
- Deploy and operate the application on its production host.
- Perform live production smoke/operational checks and approve go-live.

The project team must not claim to have performed these university-owned tasks.

## Current immediate inputs

1. Actual approved ISO 21001:2025 PDF or an authorized official text export.
2. Official questions/evidence sources for each supported non-college entity.
3. The approved list of non-college organizational units and their owners.
4. V2 role/permission decisions.
5. Project-owner decision on college UX after university consultation.
6. Confirmation whether scanned-document OCR is required in the application.
