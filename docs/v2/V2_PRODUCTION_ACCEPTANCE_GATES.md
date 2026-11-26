# V2 Application Acceptance & Handover Gates — ZU-ISO-System

- **Status:** Mandatory project release policy.
- **Planning branch:** `v2/planning`
- **Prepared:** 2026-11-22

## 1. Responsibility boundary

The project team is accountable for delivering a correctly functioning, tested application and release package. The university is accountable for configuring IAM/SSO, operating its external security scanner, selecting/adapting the production database platform, deploying the application to the actual university server, and conducting live production operations.

The project team must not claim to have deployed or tested the university's live production host or live university services when it has not.

PostgreSQL 18 conversion is outside project scope. No project release task may add this conversion without an explicit reopening by the project owner.

## 2. Release rule

V2 cannot be handed over until every mandatory application gate below is passed with retained evidence. A local build or a few happy-path screenshots alone are insufficient.

No known Critical or High application defects may remain open. All mandatory tests must pass. Skipped tests must be explained and explicitly accepted; a test must never be weakened or disabled just to obtain a green result.

## 3. Gate 0 — Approved requirements and source integrity

Verify:
- V2 scope and entity list are approved.
- Every entity's questions/evidence/workflow has an authoritative source and owner.
- ISO 21001:2025 catalogue is imported from the approved 2025 source, not the 2018 edition or a working draft.
- Catalogue source hash, edition, page/section locators, language, approval metadata, and import version are recorded.
- Normative standard clauses are separate from institutional question/evidence catalogues and applicability.
- No fabricated requirements, identities, official approvals, or evidence have been introduced.

## 4. Gate 1 — Source, build, and package integrity

Required evidence:
- Release commit is traceable to reviewed source changes.
- Clean checkout builds reproducibly.
- Backend, frontend, and AI artefacts are versioned and checksummed.
- Dependency/security checks complete.
- No secrets, private backups, scratch files, or local environment artefacts are packaged.
- Production-like configuration starts fail-closed when required configuration is absent.
- Release manifest lists commit SHA, artifact hashes, dependency versions, and configuration keys without secret values.

## 5. Gate 2 — Functional and integration tests

Required suites:
- Backend unit/integration tests.
- Frontend unit/component tests.
- AI service tests, including offline/degraded and advisory-only behavior.
- API-to-application-storage and file-storage integration tests for the project-supported runtime.
- Clearly labelled contract tests for university-managed IAM/scanner interfaces; mocks do not count as live integration.
- Browser E2E tests for every supported entity and approved role.
- Arabic RTL, English LTR, responsive, and accessibility tests.
- Report/export validation.
- Persistence across service restart.
- Application upgrade/rollback and isolated test-store restore rehearsal.

Acceptance:
- Zero failed mandatory tests.
- Python/AI suites are rerun for the V2 release candidate.
- Intentionally skipped tests have an owner, reason, impact, and approval.
- No test was deleted or weakened only to make the release green.

## 6. Gate 3 — Security and governance verification

Verify:
- Server-side authorization on every protected API.
- Allow/deny behavior for every role and organizational scope.
- Cross-entity access denied unless explicitly authorized.
- Separation of duties and conflict-of-interest rules.
- Evidence validation checks extension, MIME, magic bytes, size, hash, quarantine, and scan-state semantics.
- Missing/untrusted/failed scan states are never treated as passed.
- No fake scanner result is used outside isolated tests.
- Evidence versions, approvals, audit transitions, and formal reports preserve actor/time/reason traceability.
- Secret handling, secure configuration, logging, and error sanitization are reviewed.
- Security assessment is performed against project-controlled test environments.

The live university scanning service and IAM/SSO are university-owned and are not represented as integrated by this project.

## 7. Gate 4 — Application data integrity, concurrency, performance, and resilience

Required evidence:
- Application storage invariants and constraints match the approved domain model.
- Supported concurrent operations do not cause duplicate active appointments, lost updates, invalid audit transitions, or corrupted histories.
- Performance/load tests use documented project-controlled workload targets.
- File upload, retrieval, hashing, report generation, and storage growth are measured.
- Application persistence, restart, crash recovery, backup, and restore are rehearsed in isolated environments.
- Any limitation of the existing Native JSON single-process writer is documented accurately.

The university owns production database technology, production DB conversion/migration, database backup/DR, and production database operations. Project tests do not prove the university's database platform is configured correctly.

## 8. Gate 5 — Production-equivalent release rehearsal

Test the exact release artefacts in an isolated environment that approximates expected runtime configuration:
- Runtime versions and application configuration.
- Reverse-proxy/TLS behavior where reproducible in the project environment.
- File-system permissions and storage layout used by the application test runtime.
- Startup/readiness behavior when external services are disabled or unavailable.
- Contract stubs for university-managed IAM/scanner services, labelled as stubs.
- Upgrade/rollback of the application package using disposable test data.

The project must not use university production secrets or modify university production data.

## 9. Gate 6 — Handover readiness

Required evidence:
- All supported entity experiences pass their own end-to-end acceptance suites.
- No unresolved Critical/High application defects.
- No failed mandatory acceptance tests.
- Known low-severity issues have impact, workaround, owner, and approval.
- Application install/configuration notes distinguish project-owned settings from university-owned settings.
- IAM/SSO, security-scanner, production database, hosting/deployment, backup/DR, and live operations are explicitly transferred to university IT.
- The handover package contains a clear external-responsibility checklist.
- University stakeholders review and accept the delivered application package.

## 10. University-owned post-handover checks (not project completion gates)

The university performs these in its environment:
- Configure and verify its IAM/SSO integration.
- Configure and verify its security-scanning service.
- Choose and adapt the production database platform, perform production migrations, and validate database backup/restore.
- Deploy to the production host, configure DNS/TLS/proxy/firewall/secrets/monitoring.
- Run live production smoke tests and controlled operational checks.
- Approve production go-live.

The project may supply accurate technical documentation but does not own or claim completion of these activities.

## 11. Final decision states for project handover

- **BLOCKED:** Any mandatory application test, catalogue/source gate, or release-package requirement is missing or failed.
- **READY FOR HANDOVER:** All project-owned application gates pass and the university-owned responsibilities are accurately documented and transferred.
- **UNIVERSITY PRODUCTION GO-LIVE:** A separate university decision after its own deployment and environment checks. This is not a project-team claim.

Engineering target is zero known release-blocking defects and strong reproducible evidence; no process can guarantee that no defect will ever occur after handover.
