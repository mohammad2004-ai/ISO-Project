# V2 Architecture Decision Register — ZU-ISO-System

- **Status:** Initial register; recommendations are not final architecture approvals unless marked user-confirmed.
- **Baseline:** `main@61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Planning branch:** `v2/planning`
- **Prepared:** 2026-11-22

## Decision status vocabulary

- **USER-CONFIRMED:** Explicit direction supplied by the project owner.
- **RECOMMENDED / PENDING APPROVAL:** Engineering recommendation requiring explicit approval.
- **UNRESOLVED / UNIVERSITY INPUT REQUIRED:** Cannot be responsibly closed without authoritative university information.
- **DEFERRED:** Deliberately not decided yet.

## V2-ADR-001 — Primary transactional database

**Status:** RECOMMENDED / PENDING APPROVAL  
**Decision owner:** Project owner, with database/security review

### Current verified state

The current V1 runtime is not PostgreSQL-backed:
- `Program.cs` registers `JsonIsoDbContext`.
- `Program.cs` labels the runtime as a native JSON store with zero PostgreSQL runtime dependency.
- `JsonStorageOptions.AllowMultiInstance=true` causes startup failure.
- `JsonStorage` uses a single-process exclusive writer lock.
- Older PostgreSQL ADRs, schema proposals, SQL scripts, and migration artefacts are historical design material unless revalidated against the current code.

### Recommendation

Evaluate **PostgreSQL 18+ as the authoritative V2 transactional database** for the university-wide deployment. Keep binary evidence behind a separate storage abstraction, with explicit object/filesystem durability and integrity metadata.

### Why this is the preferred direction

- Native relational constraints and transactions for concurrent audit, evidence, appointment, and corrective-action workflows.
- Safer scaling across multiple API workers/instances when combined with correct application and database concurrency controls.
- Mature indexing, backup, restore, monitoring, replication, and operational tooling.
- Aligns better with a university-operated multi-user system than a single-process file-backed writer.

### Required proof before approval

1. Inventory all 52 current JSON-backed entity sets and domain invariants.
2. Map every current JSON constraint, append-only rule, transaction boundary, and index to relational schema constraints/services.
3. Prove all business workflows under PostgreSQL integration tests.
4. Design deterministic JSON-to-PostgreSQL migration and reconciliation; test record counts, FK/unique constraints, hashes, and history.
5. Test migrations forward, rollback, and restore on disposable PostgreSQL 18+ instances.
6. Benchmark read/write concurrency and backup/restore against university-approved workload targets.
7. Review production roles, least-privilege grants, connection security, pooling, and monitoring.

**Hard rule:** Do not modify a production database during development or before a reviewed migration and explicit change authorization.

## V2-ADR-002 — Entity-specific user experiences

**Status:** USER-CONFIRMED  
**Decision owner:** Project owner

Each supported entity must have its own purpose-built experience, including appropriate information architecture, dashboards, questions, evidence, forms, and workflow. The Health Center is not a universal UI template.

Shared primitives and design-system components may be reused; entity-specific experiences must remain genuinely different where the entity's work differs. A generic page with changed labels or duplicated copy-paste pages does not satisfy the requirement.

College/faculty interface design remains deferred until the project owner completes university consultation.

## V2-ADR-003 — Entity catalogues and audit snapshots

**Status:** RECOMMENDED / PENDING APPROVAL  
**Decision owner:** Quality governance owner and project owner

Use governed, versioned catalogues for:
- Entity profiles and operational capabilities.
- Audit domains and questions.
- Required evidence and acceptable proof types.
- Applicability and conditional rules.
- Workflow-specific terms and response options.
- Report sections and entity KPIs.

Every item must trace to an authoritative source and owner. Catalogue lifecycle: Draft -> Reviewed -> Approved -> Effective -> Retired. Every audit must freeze the exact approved catalogue version and applicable rules at scope ratification.

The existing Health Center seed (13 domains, 31 questions, 36 evidence items, 90 links) must retain its source hash and provenance. Other AI YAML catalogues are working drafts and must not be promoted without reconciling source and approval status.

## V2-ADR-004 — Roles, organizational scopes, and separation of duties

**Status:** UNRESOLVED / REQUIRES V2 GOVERNANCE APPROVAL  
**Decision owner:** Project owner and university quality leadership

V1's sole operational Quality Manager role is a frozen V1 rule. V2 may introduce additional operational actors only after the target operating model is approved.

Before implementation, define:
- User role catalogue and role lifecycle.
- University-wide, unit-scoped, and audit-engagement-scoped access.
- Quality Manager governance authority.
- Unit-side evidence submission/responses.
- Auditor assignment, independence, review, and findings authority.
- Unit Head read/review/escalation authority if required.
- Technical administration separated from quality decisions.
- Conflict-of-interest and self-audit restrictions.
- Immediate revocation and historical attribution.
- API-level deny tests for every cross-role and cross-unit boundary.

Do not reactivate historical draft roles or the retired Lead Auditor endpoint without an approved V2 decision and a complete test plan.

## V2-ADR-005 — Institutional identity

**Status:** UNRESOLVED / UNIVERSITY INPUT REQUIRED  
**Decision owner:** University IT / Identity team

Use the university's approved identity provider through a pluggable integration. The application must not store university credentials. The local development/test identity provider must be isolated from production and must not be packaged as a production authentication fallback.

Required university inputs: supported protocol, issuer/authority, client registration, claims mapping, stable employee identifier, account disablement/revocation behavior, trusted signing keys, network requirements, and test environment.

## V2-ADR-006 — Evidence malware scanning

**Status:** UNRESOLVED / UNIVERSITY INPUT REQUIRED  
**Decision owner:** University IT / Security

Keep uploads quarantined and unavailable for trusted downstream processing until an authoritative scan result is received and verified. The university must provide the scanner product/service contract, authentication, trust material, response schema, failure semantics, retry policy, and operational owner.

A mocked scan result is valid for isolated automated tests only; it is not evidence of live integration. The application must fail closed on missing, untrusted, expired, or malformed scan results.

## V2-ADR-007 — AI boundary

**Status:** USER-CONFIRMED V1 PRINCIPLE; RETAIN IN V2  
**Decision owner:** Project owner

AI remains optional, decoupled, locally hosted, and advisory-only unless a separate explicit decision changes the policy. No public cloud AI transmission of confidential university evidence. No autonomous approval, evidence promotion, policy mutation, permission changes, or audit state transitions. Manual workflows must remain fully usable when AI/Ollama is unavailable.

Any future adaptive-agent research stays isolated from the production operational system and requires its own evaluation and human-approval process.

## V2-ADR-008 — OCR of scanned evidence

**Status:** RECOMMENDED / PENDING APPROVAL

The current system safely identifies scanned PDFs as requiring OCR, but no built-in OCR engine is documented. Decide whether OCR belongs in final V2. If selected, it must run on university-controlled infrastructure, preserve source/page provenance, expose extraction confidence and uncertainty, and require human verification. OCR output is not an independent compliance decision.

## V2-ADR-009 — Colleges/faculties

**Status:** DEFERRED BY USER

No college-specific UX model is approved. Do not choose between one shared faculty interface and independent faculty experiences yet. The underlying domain model should permit distinct college profiles, catalogs, and experiences without forcing a premature UI design.

## V2-ADR-010 — Evidence/blob storage

**Status:** RECOMMENDED / UNIVERSITY INPUT REQUIRED

Keep binary evidence outside the transactional record store behind a provider abstraction. Candidates include hardened institutional filesystem/NAS/SAN or an approved on-prem object-storage service. Require:
- Immutable/versioned object keys.
- SHA-256 verification on ingest and retrieval.
- Quarantine and scan state.
- Access-controlled streaming downloads.
- Backup/restore and retention rules.
- Atomic metadata-to-object lifecycle or recoverable orphan handling.
- Tested durability and permissions on the target host.

Do not assume a provider until university infrastructure and security requirements are known.

## V2-ADR-011 — Production topology and recovery

**Status:** UNIVERSITY INPUT REQUIRED

Obtain the target operating environment, supported OS/runtime, reverse proxy, DNS/FQDN, TLS policy, secret management, firewall, monitoring, storage, backup service, and operational support model. Define RPO/RTO with university IT and prove them through restoration drills. Kubernetes or multi-node deployment must not be selected without operational need and support capacity.

## V2-ADR-012 — Performance and service objectives

**Status:** UNIVERSITY INPUT REQUIRED

Measure and agree:
- Expected organizational units and annual audit counts.
- Peak concurrent users and upload throughput.
- P95/P99 read and mutation latency.
- Largest file and concurrent upload profile.
- Report-generation time.
- AI analysis time when AI is enabled.
- Backup window, RPO, RTO, and availability objectives.

Any initial performance thresholds are provisional until accepted by the university.

## V2-ADR-013 — Repository governance and CI

**Status:** RECOMMENDED / PENDING APPROVAL

Protect `main` and release refs, require pull requests and review, and require passing CI checks for backend tests, frontend tests/build/lint, Python tests, security/dependency checks, and migration validation. The inspected V1 baseline branch is not protected and had no reported commit status checks. No `.github/workflows` files were found in the inspected tree.

## Decision closure rule

An ADR is not approved just because this document contains a recommendation. Approval must record owner, date, options considered, rationale, consequences, migration/rollback impact, and the evidence needed to validate the decision.
