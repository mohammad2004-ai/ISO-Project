# ZU-ISO-System V2 — Master Specification

- **Document status:** Draft for V2 planning; not an implementation authorization.
- **Release intent:** Final university-wide release after all approved scope is implemented and independently verified.
- **Repository:** `mohammad2004-ai/ISO-Project`
- **Planning branch:** `v2/planning`
- **Frozen V1 baseline:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Baseline parent:** `da8f586d28210993dbc981ef6694651989d6d92b`
- **Prepared:** 2026-11-22

## 1. Executive direction

V2 is intended to be the final complete university delivery, not a feature-only patch. It must complete the approved institutional scope, implement the deferred items that are within the university's authority to decide, and pass a documented release and production-acceptance process before handover.

The final release must be maintainable by the university, preserve institutional records, support multiple organizational units, and have a genuinely verified deployment path. A successful local build or production-equivalent run is necessary but is not proof that the university's live production host is ready.

## 2. Confirmed product decisions

The following are user-approved V2 directions:

1. **Final-release intent:** V2 is the final planned project release. Essential functions must not be left for a presumed V2.1.
2. **University-wide completion:** Complete the agreed system for the approved non-college units. College/faculty interface design remains an explicit decision gate until the user consults the relevant university stakeholders.
3. **Entity-specific experiences:** Each organizational entity must have its own purpose-built user experience, appropriate navigation, dashboards, questions, evidence requirements, and workflows. Do not clone the Health Center screen and merely rename it.
4. **Shared engineering foundations:** Reusable UI primitives, accessibility rules, API clients, authorization services, evidence components, and design tokens may be shared. Reuse must not erase the genuine differences between entities.
5. **Production verification:** Do not hand over the system until deployment and operation have been tested in the university's actual production environment, subject to safe test data and authorized access.
6. **Synthetic test people:** Prepare 15 clearly synthetic user records for isolated development/test environments only. They must never be seeded into production.
7. **No fabricated institutional content:** Do not invent official ISO clauses, approved audit questions, evidence requirements, staff identities, university decisions, scanner results, or production credentials.

## 3. V1 baseline and preserved history

V1 remains the historical baseline and must not be rewritten as part of planning. Its frozen operational rules are documented in `docs/v1-local-baseline/00_V1_BASELINE_SCOPE_AND_INVARIANTS.md`:

- `ROLE_QUALITY_MANAGER` was the sole operational V1 role.
- `HEALTH_CENTER` was the sole operational V1 pilot unit.
- The Health Center representative submission workflow remained bounded and separate from Quality Manager authority.
- AI remained optional, local/air-gapped, advisory-only, and unable to make official decisions.
- Evidence binaries were stored opaquely with integrity/provenance controls.
- Native JSON storage and its append-only history protections were the V1 runtime baseline.

Task 11 restored the Quality Officer appointment/replacement/revocation administration UI while preserving the V1 operational-role boundary. It did not activate Quality Officers as independent operational users.

Any V2 expansion of roles, units, workflows, or authority is a new, explicitly versioned V2 decision. It must not be retroactively described as a V1 behavior.

## 4. V2 scope

### 4.1 In scope, subject to approved institutional requirements

- University-wide organizational-unit support for the non-college entities selected for V2.
- A dedicated experience for each supported entity, including relevant dashboards, question sets, evidence catalogs, forms, and workflow differences.
- A governed catalogue of entity profiles, audit domains, questions, required evidence, applicability rules, and catalogue versions.
- Complete audit lifecycle, assignments, evidence collection/review, findings, corrective actions, verification, reporting, closure, and historical traceability.
- A role/scope authorization model appropriate to the final approved university operating model.
- Secure identity-provider integration based on the University's actual approved identity contract.
- Real, fail-closed security-scanning integration for uploaded evidence.
- University-approved standards and checklist catalogues only.
- Operational reporting, backup/restore, monitoring, deployment, maintenance, and handover materials.
- A separate isolated test dataset containing 15 synthetic test users.
- Comprehensive automated, security, performance, accessibility, recovery, staging, and live production verification.

### 4.2 Explicitly pending

- **Colleges/faculties:** Their interface model is not approved yet. Do not implement college-specific production UX or lock the college navigation model until the user returns with the university's decision. Keep the underlying architecture capable of supporting a separately designed college experience.
- **Official catalog content:** Populate only from approved source documents and a traceable approval process.
- **University infrastructure:** Host topology, domain, proxy, certificates, identity provider, scanner, storage, backup targets, and recovery objectives must come from the university.
- **Production account data:** Must be provisioned through approved university identity/data sources, not synthetic seeds.

### 4.3 Out of scope unless explicitly approved

- Autonomous AI approval, audit closure, evidence promotion, policy changes, or permission changes.
- AI self-modification or production harness evolution.
- Use of public cloud LLM endpoints for confidential university evidence.
- Destructive migrations or unreviewed changes to existing records.
- Any production test that writes synthetic or unauthorised data into official audit records.

## 5. Entity-specific UX requirements

Every supported entity must have an independently reviewed experience specification. At minimum, each specification must define:

- Intended users and their responsibilities.
- Entity-specific navigation and page hierarchy.
- Dashboard indicators that match the entity's work.
- Audit domains, questions, and response types.
- Evidence items, formats, ownership, metadata, and expected proof.
- Applicability rules and conditional sections.
- Submission/review and corrective-action workflows.
- Entity-specific reports and terminology.
- Arabic RTL and English LTR behavior, keyboard accessibility, and responsive layouts.

The Health Center is a V1 reference for its own requirements only. It is not the universal template for every entity. Shared components are allowed; copy-pasted entity pages or a generic page with only the entity name changed are not acceptable.

Every catalogue must have a source, owner, version, status (draft/reviewed/approved/retired), effective dates, and approval evidence. Audit engagements must retain a frozen snapshot of the exact catalogue version used when the audit scope is ratified.

## 6. Data, identity, and governance rules

- Preserve actor identity and historical attribution even after an employee's role or appointment changes.
- Use least privilege and server-side authorization; frontend visibility is never a security boundary.
- Enforce both role and organizational/audit scope on every protected API operation.
- Keep administrative platform operations separate from quality-governance decisions.
- Use append-only or explicitly versioned records for evidence, approvals, decisions, transitions, findings, and formal reports.
- Retain immutable versions of audit questions and evidence catalogues used by open/closed audits.
- Store no fabricated real-world employee data in production.
- The 15 synthetic users must be loaded only by an explicit test/development fixture that refuses to run in Production.

## 7. Architecture direction requiring a formal decision

The current V1 runtime uses the custom Native JSON storage engine. The repository documents a single-process exclusive writer lock and rejects multi-instance mode. Older architecture proposals and SQL migration artefacts describe PostgreSQL, but `Program.cs` registers `JsonIsoDbContext` and explicitly states zero PostgreSQL runtime dependency.

For a final university-wide, multi-user system, the V2 architecture review must decide whether to:
- adopt PostgreSQL 18+ as the authoritative transactional database, with a separately abstracted evidence/object-storage layer; or
- retain Native JSON only if a documented capacity, single-process, recovery, concurrency, and availability assessment proves it acceptable for the university's actual load and hosting model.

**Initial recommendation:** evaluate PostgreSQL 18+ as the preferred production system of record. Do not migrate or change the runtime until a complete data-model, compatibility, migration, rollback, performance, and integrity plan has been reviewed and approved. No production database is to be modified during development.

## 8. Release and quality principles

V2 cannot be marked complete merely because a feature works on a developer workstation.

The release candidate must demonstrate:
- Clean reproducible build and dependency installation.
- All required backend, frontend, AI, integration, and browser tests passing.
- No open Critical or High severity defects.
- No failing mandatory acceptance tests.
- No unexplained security/lint/build warnings that affect correctness or security.
- Real authorization tests for every role and organizational boundary.
- Concurrency and data-integrity tests under representative load.
- Backup and full restore rehearsals.
- Deployment and rollback rehearsals on a production-equivalent environment.
- Actual university-host smoke and operational checks after authorized deployment.
- Signed evidence for each gate and final university acceptance.

The aim is zero known release-blocking defects and strong evidence of operational readiness. No engineering process can honestly guarantee that no defect will ever emerge after release.

## 9. Planning and delivery sequence

1. Finish repository and V1 deferred-work inventory.
2. Approve the complete V2 requirements and entity catalogue inventory.
3. Close architecture decisions (database, identity, roles, scanner, file storage, hosting, recovery, observability).
4. Approve the data/domain model and catalogue governance.
5. Design each non-college entity experience independently.
6. Implement in bounded work packages with tests and review.
7. Execute full regression, security, performance, accessibility, and resilience verification.
8. Rehearse deployment, migration, rollback, backup, and restore in isolated environments.
9. Deploy to the university's authorized production environment and execute safe live verification.
10. Complete university UAT and formal handover.

## 10. Authoritative planning inputs reviewed

- `docs/v1-local-baseline/00_V1_BASELINE_SCOPE_AND_INVARIANTS.md`
- `docs/v1-user-acceptance/05_UAT_EXECUTION_MATRIX.md`
- `docs/v1-user-acceptance/06_DELIVERY_READINESS_AND_REMAINING_GAPS.md`
- `docs/v1-user-acceptance/07_QUALITY_OFFICER_GOVERNANCE_CORRECTION.md`
- `docs/production-verification/01_PRODUCTION_EQUIVALENT_DEPLOYMENT_VERIFICATION.md`
- `docs/production-verification/02_ACTUAL_PRODUCTION_READINESS_AND_SMOKE_AUDIT.md`
- `docs/JSON_STORAGE_ARCHITECTURE.md`
- `backend/ZU.IsoSystem.Api/Program.cs`
- `ai-service/data_definitions/entities/*.yaml`
- `ai-service/data_definitions/checklists/*.yaml`

Historical architecture proposals dated October 2026 are treated as historical proposals, not current approved runtime facts.
