# V1 Deferred Work Inventory — ZU-ISO-System V2

- **Status:** Initial repository-backed inventory; requires V2 requirements ratification.
- **Baseline:** `main@61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Planning branch:** `v2/planning`
- **Prepared:** 2026-11-22

## 1. Purpose and classification

This register separates work intentionally outside V1 from defects in the completed V1 baseline. It does not imply that every item is a coding task: some require a university source document, an integration contract, production infrastructure, or a formal design decision.

No V1 implementation is to be changed simply to make this list appear complete. Every item must be accepted into V2 scope, resolved as an institutional dependency, or explicitly excluded with a recorded reason.

## 2. Deferred work register

| ID | Work item | Evidence in current repository | Current status | V2 disposition / exit criteria |
|---|---|---|---|---|
| D-01 | Actual university production deployment and verification | `docs/production-verification/02_ACTUAL_PRODUCTION_READINESS_AND_SMOKE_AUDIT.md` states the live host was not accessible; only production-equivalent local verification passed. | **Blocked on university infrastructure/access** | Obtain an authorized staging/production environment, hosting details, secrets delivery, network routes, and approved test accounts. Deploy and run the production gates in `V2_PRODUCTION_ACCEPTANCE_GATES.md`. |
| D-02 | Operational rollout beyond `HEALTH_CENTER` | V1 UAT and governance documents explicitly restrict operational writes to the Health Center. Other units are read-only. | **V2 scope expansion required** | Approve the list of supported non-college entities, their owners, audit authority, and go-live sequence. Prove unit-level data isolation and authorization. |
| D-03 | Purpose-built interface for each supported entity | Current React application is a Quality Manager workspace with Health Center-oriented flows; no separately approved production experience exists for every organizational unit. | **V2 product/design work** | Deliver an independently reviewed experience, navigation, dashboard, questions, evidence catalogue, and workflow per entity. No clone-and-rename implementation. |
| D-04 | College/faculty interface model | User explicitly deferred the choice between a shared college interface and separately designed faculty interfaces pending university consultation. | **Decision intentionally pending** | Do not implement or freeze the college UI. Record the stakeholder decision and then create a distinct college experience specification. |
| D-05 | Approved ISO 21001:2025 normative catalogue | V1 UAT records `ISO_21001_2025` with zero requirements pending approved clause import. | **Blocked on approved source and scope** | Import only the licensed/authorized and university-ratified edition, clauses, requirements, translations, applicability rules, and approval metadata. Keep the catalogue empty rather than fabricate content. |
| D-06 | Entity-specific official checklist and evidence catalogues | Runtime seed `InstitutionalChecklistCatalogSeed.cs` describes the Health Center official book (13 domains, 31 questions, 36 evidence items, 90 links, 7 historical records). Other entity YAML templates are marked working drafts. | **Partially available; other entity content unapproved** | Obtain the official source for each entity; verify provenance, item wording, owner, bilingual text, evidence mapping, version, and approval. Preserve the Health Center source lineage. |
| D-07 | Resolve checklist YAML status inconsistency | `entities/center_health.yaml` assigns the admin checklist with status `APPROVED`, while `checklists/checklist_admin_2026.yaml` identifies its governance status as `DOCUMENTED_IN_WORKING_DRAFT`. | **Data-governance discrepancy** | Reconcile the conflicting status before the YAML definitions are used operationally. Do not infer approval from the entity assignment alone. |
| D-08 | Live university security-scanner integration | `docs/production-verification/02_ACTUAL_PRODUCTION_READINESS_AND_SMOKE_AUDIT.md` and the scanner integration settings describe missing live scanner integration. The external dependency report says the callback remains fail-closed until the university authentication contract is registered. | **Blocked on university scanner contract** | Obtain the scanner endpoint, supported protocol, service identity/authentication, certificate/trust requirements, response semantics, timeouts, retry policy, and operating owner. Pass live integration tests; never bypass quarantine or the authoritative scan gate. |
| D-09 | University identity-provider integration | Current V1 includes application authentication; the final institutional identity integration is not evidenced as completed. | **Blocked on university IAM contract** | Confirm the supported institutional identity provider/protocol and claims/employee identifiers. Use a pluggable integration; do not create production synthetic identities or store university credentials in the application. Local test identity may be used only in isolated test environments. |
| D-10 | Scanned-PDF OCR capability | Production readiness audit records scanned PDFs being classified as `OCR_REQUIRED`; no built-in OCR engine is integrated. | **Known capability gap** | Decide whether V2 needs an on-premise/air-gapped OCR pipeline. If approved, test Arabic/English extraction, page provenance, confidence thresholds, corruption cases, and mandatory human verification. OCR output must not become authoritative evidence automatically. |
| D-11 | AI model and timeout alignment for target hardware | Production readiness audit records a default model mismatch and request/LLM timeouts on CPU/hybrid hardware. | **Needs target-host benchmarking** | Select a locally hosted model only after hardware inventory and benchmark. Align connection, inference, and whole-analysis timeouts; enforce bounded concurrency. AI remains optional and advisory-only. |
| D-12 | External reference-corpus regression tests | V1 report records opt-in external-corpus tests as skipped unless the authorized reference directory is mounted. | **Environment-dependent** | Obtain approved test corpus and licensing/handling rules, or define an explicit non-sensitive substitute fixture. Record skipped external tests transparently; do not claim full corpus coverage when absent. |
| D-13 | Native JSON single-process limitation and V2 database strategy | `Program.cs` registers `JsonIsoDbContext`, says zero PostgreSQL runtime dependency, and fails startup if `AllowMultiInstance=true`. JSON architecture docs specify a single-process exclusive writer lock. | **High-impact architecture decision** | Evaluate PostgreSQL 18+ as the preferred transactional system of record for university-wide V2. Compare capacity, concurrency, availability, migration complexity, recovery, and operations before choosing. |
| D-14 | Data migration and rollback path if V2 changes storage | Current code has PostgreSQL-to-JSON migration support; a verified JSON-to-PostgreSQL migration path is not established by the reviewed documents. | **Requires engineering design if relational DB is selected** | Build deterministic export/import, record counts, FK and unique checks, hashes, reconciliation reports, rehearsal, rollback, and cutover plan. Never migrate production without approval and a tested restore point. |
| D-15 | 15 synthetic test users | Legacy `scripts/seed_synthetic_test_users.sql` currently inserts three synthetic accounts. The current API runtime uses Native JSON, so this SQL script is not the runtime's active seed mechanism. | **V2 test-fixture work** | Provide exactly 15 clearly synthetic identities in isolated development/test data using the selected runtime's test fixture. Include unique employee references and suitable role/scope coverage after the V2 authorization matrix is approved. Make the fixture impossible to run in Production. |
| D-16 | Generalize unit submission/representative workflow | Current portal and service are named for Health Center Representative; V1 UAT verifies this bounded Health Center workflow. | **V2 domain generalization** | Design unit-scoped evidence submission for each approved entity, using each entity's own questions and evidence items, without granting operational audit authority implicitly. |
| D-17 | Final V2 role and scope model | V1 intentionally keeps Quality Manager as sole operational role; Quality Officer appointments are governance records only. The older authorization matrix is an October draft, not current approval. | **Requires new V2 governance approval** | Define role catalogue, permissions, organizational scopes, audit-engagement scopes, separation of duties, conflict-of-interest rules, and server-side tests. Do not reactivate old roles just because they exist in a historical proposal. |
| D-18 | Backup, restore, disaster recovery, and multi-instance operations | Native JSON provides local backups/recovery but the runtime has a single-process lock; university recovery objectives and target infrastructure are not established. | **Needs architecture and university operations agreement** | Define RPO/RTO with IT, test backup integrity and full restoration, test storage/database recovery, and validate service restart/cutover. |
| D-19 | Documentation and architecture-source reconciliation | README and October architecture proposals describe PostgreSQL/runtime assumptions that conflict with the November V1 runtime implementation and JSON architecture report. | **Documentation debt** | Establish a single current V2 architecture authority, mark historical proposals as superseded, remove stale run commands/counts, and publish accurate deployment and operations documentation. |
| D-20 | CI quality gates and repository governance | GitHub reports `main` is not protected and the baseline commit has no reported status checks; no GitHub workflow files were present in the inspected repository tree. | **V2 engineering-process gap** | Add reproducible CI workflows, required build/test/security checks, pull-request review policy, protected release branch/tag process, and artifact provenance. Verify the policies are actually active in repository settings. |
| D-21 | Real audit authorization and source-document provenance | V1 contains an authorization gate and requires current institutional authorization metadata; historical reports identify a genuine university audit authorization document as an external dependency. | **Blocked on official university records** | Before any formal audit is started or closed, verify the real authorization reference, issuer, applicable unit and cycle, source document, and required attestation. Do not fabricate decree data or substitute an old cycle. |
| D-22 | Production smoke tests after cutover | Local Release/proxy tests are documented, but the actual university host has not been accessed. | **Blocked on D-01** | Run approved live health/TLS, identity, role, read-path, scanner, evidence-storage, audit-trail, monitoring, backup, and recovery checks. Use a university-authorized canary scope; never write synthetic test records into real audit data. |

## 3. Important V1 verification baseline

Task 11 records the following local results at the V1 baseline:
- .NET: 623 passed, 0 failed, 0 skipped.
- Frontend Vitest: 81 passed across 13 files.
- Frontend build: exit 0.
- Frontend lint: 0 errors, 45 warnings.
- Playwright four-tier E2E: 19 passed, 0 failed.
- Python results were not rerun in Task 11; the report refers to prior Task 10 results.

These are recorded historical observations, not fresh V2 test results and not proof of live university production readiness.

## 4. Rules for closing backlog items

Each item may be closed only with one of these dispositions:

- **Implemented and verified:** source change, tests, review, and evidence link are recorded.
- **University dependency received and integrated:** the authoritative input and integration test evidence are recorded.
- **Explicitly excluded:** owner, reason, scope impact, and user approval are recorded.
- **Superseded:** replacement decision and traceability to the new decision are recorded.

No item may be marked complete merely because documentation was written or a local mock passed.
