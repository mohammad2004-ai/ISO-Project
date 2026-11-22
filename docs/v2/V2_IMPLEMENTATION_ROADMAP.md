# ZU-ISO-System V2 — Implementation Roadmap

- **Release target:** V2 final university delivery
- **Status:** Planning baseline; phases are not permission to begin production or database changes.
- **Planning branch:** `v2/planning`
- **V1 baseline:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Prepared:** 2026-11-22

## Governing execution rule

A phase may begin only when its entry criteria are met. A phase is not complete because code has been written; it is complete only when its exit evidence is reviewed and recorded. No production database, configuration, or university data may be modified during development.

## Phase 0 — Baseline and forensic inventory

**Purpose:** Establish the actual V1 code/runtime state and distinguish completed V1 capability from deferred work.

Work:
- Freeze V1 baseline and record branch/commit.
- Inventory backend modules, APIs, entities, all JSON collections, domain constraints, frontend screens, AI agents, checklist sources, scripts, tests, migrations, deployment assets, and security controls.
- Reconcile contradictory or stale documents against current code.
- Classify every finding as working capability, known defect, V1 deferral, external university dependency, unverified claim, or obsolete proposal.
- Create a traceability matrix from requirement -> module/API/data -> tests -> evidence.

Exit evidence:
- Reviewed inventory with file/path references and current commit.
- Complete V1 deferred backlog with owner/dependency/status.
- No code or database changes made in this phase.

## Phase 1 — Requirements and university operating model

**Purpose:** Specify what the final university system must actually do and who is authorized to do it.

Work:
- Confirm all supported non-college entities and the rollout order.
- For every entity, identify accountable owner, purpose, users, forms, domains/questions, evidence catalogue, conditional rules, workflows, outputs, KPIs, and records.
- Confirm role catalogue, scope boundaries, assignment lifecycle, segregation of duties, conflict-of-interest controls, and governance authority.
- Confirm how the unit submits evidence, responds to findings, corrects nonconformities, and receives final reports.
- Capture requirements for the college/faculty experience only after the project owner returns with the university's decision.
- Confirm official standard edition, applicable clauses, licensed/approved source, and institutional checklist provenance.
- Define measurable non-functional requirements with university IT.

Exit evidence:
- Signed-off V2 product requirements and acceptance criteria.
- Entity-by-entity requirements catalogue and stakeholder/source traceability.
- Approved V2 role/permission matrix.
- Explicit list of university dependencies and owners.
- College UX decision remains clearly open until received.

## Phase 2 — Architecture and data strategy

**Purpose:** Resolve high-impact architecture decisions before feature development.

Work:
- Decide PostgreSQL 18+ vs alternative only after concurrency, integrity, availability, recovery, and hosting evaluation.
- If PostgreSQL is approved, define complete relational schema, integrity constraints, migrations, deterministic JSON-to-relational migration, reconciliation, rollback, and restore.
- Define evidence object storage and quarantine lifecycle.
- Design entity catalogue versioning and immutable audit snapshots.
- Define identity provider and security scanner adapters from real university contracts.
- Define modular boundaries, API contracts, transaction ownership, background jobs, observability, and failure/degraded behavior.
- Define backup/restore and RPO/RTO with university IT.

Exit evidence:
- Approved ADRs and architecture diagrams.
- Data dictionary, ERD, migration/rollback plan, and storage contract.
- Threat model and trust-boundary review.
- Architecture proof-of-concept and load/concurrency results for high-risk decisions.

## Phase 3 — Shared platform and governance foundations

**Purpose:** Build the common platform without flattening entity differences.

Work:
- Implement approved identity integration and secure session model.
- Implement role/scope authorization and audit logging.
- Implement organizational-unit registry and entity profile/capability registry.
- Implement versioned question/evidence catalogues and audit snapshots.
- Implement evidence ingest, quarantine, authoritative scan, versioning, hashes, retention and retrieval.
- Implement workflow primitives, notifications, reporting infrastructure and operational monitoring.

Exit evidence:
- Backend integration tests and authorization matrix tests.
- Migration and restore tests if relational DB adopted.
- Evidence/security lifecycle tests.
- No unapproved entity-specific catalogue or workflow in production.

## Phase 4 — Entity-specific experiences and workflows

**Purpose:** Deliver individual experiences for each approved non-college entity.

Work for each entity:
- Discovery and experience specification approved by its domain owner.
- Unique information architecture, navigation and dashboard.
- Own question/domain catalogue and evidence requirements.
- Own forms, applicability logic, status model and unit-side workflow.
- Own report layout, indicators, and guidance.
- Reuse design primitives only where semantics are genuinely shared.
- Complete bilingual, accessibility and responsive testing.

Exit evidence per entity:
- Domain-owner acceptance of questions/evidence/workflows.
- Full browser E2E for happy paths, invalid inputs, permissions, errors and recovery.
- No clone-and-rename UI.
- Immutable audit snapshot and data-isolation checks.

College/faculty work is gated by the separate university consultation decision; do not implement it prematurely.

## Phase 5 — AI, OCR and advanced capabilities

**Purpose:** Complete optional assistive capabilities only where the university need and operating environment justify them.

Work:
- Benchmark local inference on target university hardware.
- Align model, concurrency, queue, timeout and circuit-breaker policies.
- Keep AI optional and advisory-only.
- If OCR is approved, implement on-premise Arabic/English OCR with page provenance, confidence and human verification.
- Run evaluation on controlled development and held-out datasets.
- Do not introduce production self-modification or autonomous governance.

Exit evidence:
- Offline/degraded mode remains functional.
- Evidence grounding and citations pass adversarial tests.
- No AI operation can mutate official records or transitions without human action.
- OCR precision/recall and failure limitations documented if included.

## Phase 6 — Full system verification and hardening

**Purpose:** Demonstrate correctness and resilience across the complete final scope.

Work:
- Run all backend, frontend, Python, integration, browser and persistence tests.
- Run role, scope, cross-entity and cross-user adversarial authorization tests.
- Run data integrity, transaction, race/concurrency and migration tests.
- Run dependency, secret, static-analysis and penetration/security tests.
- Run load, soak, upload, report-generation and performance tests using university-agreed workloads.
- Test crash recovery, disk-full, scanner outage, AI outage, backup, restore and rollback.
- Fix and retest all Critical/High findings and all mandatory acceptance failures.

Exit evidence:
- Zero open Critical/High defects.
- Zero failed mandatory release tests.
- Complete test report with all skips explained and approved.
- Security and performance reports.
- Verified backup/restore and rollback evidence.

## Phase 7 — Production-equivalent rehearsal

**Purpose:** Prove the exact release artifact can be deployed and recovered before touching university production.

Work:
- Build from a clean release commit in CI.
- Deploy the exact immutable artifacts to production-equivalent staging.
- Exercise configuration/secrets injection, identity, scanner, database, file storage, proxy/TLS, monitoring and logging.
- Rehearse migrations, service restart, rollback and full restore.
- Run full operational E2E using designated synthetic staging users/data.

Exit evidence:
- Reproducible build and artifact hashes.
- Deployment, rollback and restore reports.
- All staging acceptance gates passed.
- Signed staging go/no-go review.

## Phase 8 — University production deployment and live verification

**Purpose:** Test real production operations only with university authorization and controlled scope.

Entry conditions:
- University infrastructure and support owner are ready.
- Approved data, identity, scanner, standard catalogues, roles and authorization documents are supplied.
- Exact release has passed all prior gates.
- A formal change window and rollback plan are approved.

Work:
- Deploy the exact signed artifacts.
- Execute safe non-destructive production smoke checks.
- Verify TLS/proxy, identity, authorization, database/storage readiness, scanner connectivity, monitoring, alerts, backup schedules and capacity.
- Conduct any production write checks only in a university-approved isolated production verification scope with explicit retention/cleanup policy; never add synthetic users or fake audit evidence to official data.
- Obtain unit and central Quality stakeholder acceptance.

Exit evidence:
- Actual production deployment report with commit/artifact identity.
- Live health/security/integration verification.
- Approved UAT and go-live authorization.
- Operational ownership, support and incident runbooks confirmed.

## Phase 9 — Final handover and release closure

**Purpose:** Deliver a maintainable university-operated system.

Required items:
- Source repository and protected release tag.
- Complete build/test/security/performance evidence bundle.
- Database and evidence-storage runbooks.
- Operator/admin/user guides in Arabic and English as agreed.
- Backup/restore, disaster recovery, monitoring, and incident procedures.
- Configuration inventory without secrets.
- Known limitations and risk register.
- Formal university acceptance and ownership handover.

## Current immediate blockers / inputs

1. University-approved inventory of supported non-college entities and unit owners.
2. University identity-provider integration contract.
3. University malware scanner/security service contract.
4. Official approved checklist/question/evidence sources per entity.
5. Confirmation of ISO standard editions and normative catalogue.
6. Hosting/database/storage topology and operational ownership.
7. University workload and recovery objectives.
8. College/faculty UI decision after project-owner consultation.

## What we do next

Continue forensic inventory and requirements traceability on `v2/planning`. Do not begin schema migrations, production changes, or broad implementation until the high-impact decisions are closed and the requirements baseline is approved.
