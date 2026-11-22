# V2 Production Acceptance Gates — ZU-ISO-System

- **Status:** Mandatory release policy draft.
- **Planning branch:** `v2/planning`
- **Prepared:** 2026-11-22

## 1. Release rule

V2 is not ready for university handover until every mandatory gate is passed with retained evidence. A local build, unit-test result, screenshot, or production-equivalent run alone is insufficient.

The project owner must not represent the live university environment as tested until the university's actual authorized production host has been deployed and verified.

No known Critical or High defects may remain open at release. All mandatory tests must pass; skipped tests must be either made runnable or explicitly classified as non-mandatory with approval and risk acceptance. No failure may be hidden by disabling a test, weakening an assertion, or changing the test environment to avoid the defect.

## 2. Gate 0 — External prerequisites and authority

Before live deployment testing:
- University-approved production/staging host and access path are available.
- DNS/FQDN, TLS, proxy, firewall, allowed hosts, and network routing are documented.
- Secrets are injected through an approved secret-management mechanism, never committed to Git.
- Database/storage, evidence volume, ownership, permissions, capacity, and backup targets are provisioned.
- University identity integration contract and authorized test identities are available.
- Security-scanner integration contract and service trust material are available.
- Approved organizational-unit registry and entity checklist/evidence sources are available.
- Formal audit authorization documentation is available for every real audit that is to be initiated or closed.
- Recovery objectives and operational support ownership are agreed with university IT.

A missing external prerequisite is a documented blocker, not a reason to fake a successful integration.

## 3. Gate 1 — Source and build integrity

Required evidence:
- Release commit and tag are traceable to a reviewed pull request.
- Protected release process and required status checks are enabled.
- Clean checkout builds reproducibly.
- Backend, frontend, AI service, and deployment artifacts are versioned and checksummed.
- Dependency and software-composition/security checks complete.
- No secrets, private backups, scratch files, or local environment artefacts are packaged.
- Configuration is validated under production settings; fail-closed defaults remain intact.
- Startup and readiness checks correctly fail when mandatory dependencies are missing.

## 4. Gate 2 — Automated functional and integration tests

Required suites:
- Backend unit and integration tests.
- Frontend unit/component tests.
- AI service tests, including offline/degraded mode and advisory-only contract.
- API-to-database and API-to-file-storage integration tests.
- Security-scanner contract tests (mocked only for isolated automation; live contract is tested later).
- Browser end-to-end flows for every supported entity and user role.
- Arabic RTL, English LTR, responsive layout, and accessibility tests.
- Report generation and export validation.
- Persistence across process restart.
- Migration, rollback, idempotency, data reconciliation, and recovery tests.

Acceptance:
- Zero failed mandatory tests.
- No test is deleted or weakened only to make the release green.
- Every intentionally skipped test has a written reason, owner, impact, and approval.
- Python/AI tests must be rerun for the V2 release candidate; V1's previously recorded results cannot substitute.

## 5. Gate 3 — Security and governance verification

Verify at minimum:
- Every route and API endpoint has server-side authorization.
- Every role is tested for allowed and denied actions.
- Cross-unit reads and writes are denied unless explicitly authorized.
- Revoked/disabled identities lose access immediately according to the approved policy.
- Separation of duties and auditor independence rules are enforced.
- No technical administrator can make quality-governance decisions unless a separately approved policy says otherwise.
- Upload validation checks extension, MIME, magic bytes, size, integrity, quarantine, and authoritative scan state.
- Untrusted or failed scan results cannot promote evidence.
- Evidence history and formal records cannot be silently edited or physically removed.
- Audit transitions, approval decisions, and catalogue versions have complete actor/time/reason traceability.
- Secret handling, TLS/proxy trust, CORS, security headers, and logging are reviewed.
- Security assessment and penetration testing complete in an authorized non-production environment.

## 6. Gate 4 — Database, concurrency, performance, and resilience

Required evidence:
- The approved V2 database strategy is implemented and its data constraints match domain invariants.
- Migration and rollback rehearsals pass on disposable environments.
- Representative concurrent writes produce no duplicate active assignment, lost update, invalid audit transition, or corrupted evidence history.
- Load and performance tests use a workload agreed with the university.
- P95/P99 latency, concurrent sessions, upload throughput, storage growth, and report generation are measured and accepted.
- Backup integrity is verified and full restoration is demonstrated.
- Process restart, abrupt termination, dependency outage, disk-full, and failed transaction recovery are tested.
- RPO/RTO targets are measured during restore exercises and signed off by the university.

Do not invent performance thresholds. Record the approved workload and thresholds before running the final benchmark.

## 7. Gate 5 — Production-equivalent deployment rehearsal

Deploy the exact release artifacts to a staging environment matching production in:
- OS/runtime versions.
- Reverse proxy and TLS termination.
- Identity integration.
- Database/storage provider and version.
- File-scanning service.
- Filesystem/object-storage permissions.
- Secrets and network restrictions.
- Monitoring, logging, and backup agents.

Run the documented installation, migration, rollback, restore, service-restart, and smoke-test runbooks. The package used for rehearsal must be byte-for-byte the package proposed for production.

## 8. Gate 6 — Actual university production verification

This gate occurs only after the university authorizes deployment and provides the actual environment.

### Non-destructive live checks

- Resolve the production hostname and verify the certificate chain and TLS policy.
- Verify reverse-proxy forwarding and trusted-proxy configuration.
- Confirm application readiness, database/storage connectivity, and dependency health.
- Confirm logs and monitoring report expected service state without exposing sensitive information.
- Verify login through the approved university identity provider.
- Verify account, role, unit, and scope restrictions with authorized test identities.
- Verify dashboards and critical read paths return correct data.
- Verify scanner service health and trust, without bypassing the quarantine gate.
- Confirm backup schedule, storage capacity, alerts, and operational owner.

### Controlled write checks

No synthetic names, fake audit evidence, or invented institutional records may be written into live university business data.

If end-to-end production write verification is required, the university must explicitly provide an isolated production verification scope, authorized test identities, and a documented cleanup/retention policy compatible with append-only audit history. Otherwise, all write, upload, scan, and full audit workflow testing remains in production-equivalent staging, and production receives only safe non-destructive smoke checks.

Do not run destructive load tests or penetration tests against production.

## 9. Gate 7 — User acceptance and handover

Required evidence:
- University representatives verify each supported entity's own interface, questions, evidence catalogue, and workflows.
- Role-based UAT covers normal, denied, failure, recovery, and cross-unit cases.
- No unresolved Critical/High defects or mandatory acceptance failures.
- Known low-severity issues are documented with impact, workaround, owner, and approval.
- Administrator, operator, user, backup/restore, and troubleshooting guides are complete.
- Source release, build artifacts, configuration catalogue, migration package, backup policy, monitoring, and support contacts are handed over.
- Formal acceptance and production go-live approval are recorded by authorized university stakeholders.

## 10. Required release evidence bundle

The final handover must contain:
1. Release manifest: commit SHA, tag, artifact hashes, dependency versions.
2. Build and automated test reports with counts, failures, skips, and durations.
3. Security assessment and remediation evidence.
4. Performance/concurrency benchmark report.
5. Migration, rollback, backup, and restore reports.
6. Production deployment and smoke-test report.
7. Entity-by-entity UAT reports.
8. External integration verification (identity, scanner, storage, monitoring).
9. Known issue and risk register.
10. Final university acceptance record.

## 11. Final decision states

- **BLOCKED:** any mandatory prerequisite or gate is missing, failed, or unverified.
- **CONDITIONALLY APPROVED:** only when the remaining conditions are explicitly listed, owned, and prohibited from affecting go-live.
- **APPROVED FOR HANDOVER:** all mandatory gates passed and university acceptance is recorded.

A production-equivalent pass must never be labelled as an actual production pass.
