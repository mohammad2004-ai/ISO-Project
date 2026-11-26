# ZU-ISO-System V2 — Master Specification

- **Document status:** Draft planning baseline; not an implementation authorization for database or production infrastructure changes.
- **Release intent:** Final application release for university handover after all agreed in-scope capabilities are implemented and tested.
- **Repository:** `mohammad2004-ai/ISO-Project`
- **Planning branch:** `v2/planning`
- **Frozen V1 baseline:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Prepared:** 2026-11-22; scope corrections recorded 2026-11-22.
- **Superseding Clarification (2026-11-25, TASK V2-08):**
  - **Synthetic Dev/Test Users:** Superseding the earlier 15-identity baseline in Section 2.9, isolated Development/Testing environments seed **30** clearly synthetic institutional accounts (`9901`..`9930`: `1` Quality Manager, `16` college representatives, `7` service/admin entity representatives, `6` quality officers/candidates). These remain strictly restricted to Development/Testing (`ZU_ALLOW_DEV_USER_SEED=true` + non-Production environment) and must never be seeded into Production.
  - **Operational Entity Scope:** Active operational workspaces cover **23** operational entities (**16** independent Zarqa University college workspaces + **7** administrative/service entities), within **25** total organizational hierarchy units (`ROOT` + `ACADEMIC_AFFAIRS` + `23` operational entities).
  - **Catalogue Provenance:** The `كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1)(5).pdf` catalogue (`SHA-256: b73978afe0f628514d2b316042f621103305422bf61b36775b83c636433294a3`) is selected by project-owner direction for V2 checklist ingestion; formal university-level ratification remains an institutional governance responsibility.

## 1. Executive direction

V2 is the final planned application release. It must complete the agreed product scope, implement supported organizational-unit experiences, integrate the authorized ISO 21001:2025 catalogue after its source data is available, and pass full application-level verification before handover.

The project team is responsible for the application, its behavior, entity-specific UX, supported code paths, automated tests, and release-package verification. University-owned identity services, external security-scanning services, production hosting/deployment, and production database-platform adaptation are explicitly outside the project's implementation responsibility.

## 2. Confirmed project-owner decisions

1. **Final-release intent:** V2 is the final planned project release; essential agreed application functions must not be deferred to a presumed V2.1.
2. **University-wide product scope:** Complete the agreed application for the selected non-college entities.
3. **Entity-specific experiences:** Each supported entity must have its own designed experience, dashboard, questions, evidence requirements, and workflows. Do not clone the Health Center screen and merely rename it.
4. **College/faculty UX:** **REQUIRED_PER_SUPERVISOR_DIRECTION** — active inside the shared React application as a distinct per-college workspace (`COLLEGES` `13/32/36` profile), isolated from Health Center and non-college units.
5. **ISO 21001:2025 catalogue:** The project owner authorizes importing the approved catalogue. Ingestion must use the actual approved source, preserve provenance, and distinguish normative requirements from university applicability mappings. Do not substitute ISO 21001:2018 or working drafts.
6. **External university integrations:** Direct integration with the university's identity provider (IAM/SSO) and university security-scanning service is not part of this project's implementation scope. The university owns those services and their integration/configuration.
7. **Production hosting:** Deploying to, configuring, operating, and verifying the university's live server are university responsibilities. The project team tests the application and release package in controlled development/test and production-equivalent environments before handover.
8. **Database platform:** The project team will not migrate the application to PostgreSQL 18 or implement a database-platform conversion. The university owns its production database platform and any required platform-level adaptation/migration. Do not start PostgreSQL 18 conversion work in this project.
9. **Synthetic test users:** Prepare exactly 15 clearly synthetic identities for isolated development/test environments only. They must never be seeded into production.
10. **No fabricated institutional content:** Do not invent official ISO clauses, approved audit questions, evidence requirements, staff identities, university decisions, scan verdicts, or production credentials.

## 3. Responsibility boundary

### Project-team scope

- Application functionality and business workflows.
- Entity-specific user experiences for approved non-college entities.
- The approved ISO 21001:2025 catalogue ingestion into the application's existing catalogue model, once the authoritative source is provided in usable form.
- Entity-specific question/evidence catalogues from approved university source documents.
- Application-level role/scope enforcement and audit-history integrity.
- Existing application storage behavior in isolated development/test environments, without a PostgreSQL 18 conversion.
- Automated functional, integration, security, performance, persistence, recovery, and UI tests against project-controlled environments.
- A verified release package and accurate handover notes describing application requirements and university-owned prerequisites.

### University responsibility — explicitly outside project implementation

- IAM/SSO service, configuration, credentials, and production identity federation.
- University security-scanning service, its infrastructure, credentials, trust configuration, and integration on the university side.
- Production host, domain, TLS certificates, reverse proxy, firewall, runtime installation, deployment, and server operation.
- Production database platform, database-engine selection, production migrations, platform-level adaptation, backups, disaster recovery, and database operations.
- Production user/staff provisioning and authoritative organizational registry.
- Formal institutional approvals and production go-live authorization.

The application must not weaken its security boundaries to compensate for an external integration that has not yet been configured. In particular, do not mark files as scan-passed by default or treat untrusted scan results as authoritative. The external integration remains university-managed.

## 4. V1 baseline and preserved history

V1 remains the historical baseline and must not be rewritten as part of planning. Its frozen operational rules are documented in `docs/v1-local-baseline/00_V1_BASELINE_SCOPE_AND_INVARIANTS.md`:

- `ROLE_QUALITY_MANAGER` was the sole operational V1 role.
- `HEALTH_CENTER` was the sole operational V1 pilot unit.
- The Health Center representative submission workflow remained bounded and separate from Quality Manager authority.
- AI remained optional, local/air-gapped, advisory-only, and unable to make official decisions.
- Evidence binaries were stored opaquely with integrity/provenance controls.
- Native JSON storage was the V1 runtime baseline.

Task 11 restored Quality Officer appointment/replacement/revocation administration while preserving the V1 operational-role boundary. It did not activate Quality Officers as independent operational users.

Any V2 expansion of roles, units, workflows, or authority is a new, explicitly versioned V2 decision. It must not be retroactively described as V1 behavior.

## 5. V2 application scope

### 5.1 In scope

- Approved non-college organizational units selected for V2.
- A distinct experience for each supported entity, including navigation, dashboards, questions, evidence catalogue, forms, workflow differences, and reports.
- Governed catalogue data for entity profiles, audit domains, questions, required evidence, applicability rules, versions, and approval provenance.
- Approved ISO 21001:2025 standard catalogue ingestion.
- Complete agreed audit lifecycle, evidence collection/review, findings, corrective actions, verification, reporting, closure, and history.
- Application-level authorization and scope enforcement for the approved V2 operating model.
- Optional, isolated, advisory-only AI capabilities within the existing governance boundary.
- Fifteen isolated synthetic test identities.
- Full application-level automated and manual verification before handover.

### 5.2 Explicitly deferred

- **Colleges/faculties:** **REQUIRED_PER_SUPERVISOR_DIRECTION** — activated via a distinct per-college workspace in the shared React application using the `COLLEGES` (`13` domains / `32` questions / `36` evidence items) profile (`4` college-specific domains, `8` questions, `8` evidence items plus the `9` common domains), without merging into the Health Center or non-college templates.
- Any entity for which no approved questions, evidence requirements, or workflow source has been provided.
- OCR, unless separately accepted as an in-scope application feature after a feasibility/evaluation plan.

### 5.3 Explicitly outside project implementation

- Building or configuring university IAM/SSO.
- Building or configuring the university security-scanning service.
- Deploying or operating the application on the university's actual production server.
- PostgreSQL 18 conversion or university production database-platform migration/adaptation.
- University production infrastructure operations, database backups/DR, and go-live authorization.

## 6. University internal-audit catalogue (ISO 21001:2025 reference)

The project owner selected the following source for V2 institutional checklist content:

- File: `كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1)(5).pdf`
- Cover title: `كتاب تعليمات التدقيق الداخلي وفق ISO 21001:2025`
- Cover wording: `نسخة رسمية للاعتماد`
- Length: 10 pages
- SHA-256: `b73978afe0f628514d2b316042f621103305422bf61b36775b83c636433294a3`

The source contains the university's common audit checklist, entity-specific questions and required evidence, audit methodology, report contents, and blank report form. It is the project's selected institutional audit catalogue, not the full normative text of ISO 21001:2025.

The source inventory derived from pages 3–6 is recorded in `docs/v2/V2_CATALOGUE_SOURCE_REGISTER.md`:
- 9 common domains, 24 common questions, 28 common evidence items.
- 8 entity-specific profiles covering 30 domains, 48 questions, and 55 evidence items.
- Unique combined inventory: 39 domains, 72 questions, and 83 evidence items, with common domains stored once.
- The existing V1 Health Center seed (13 domains, 31 questions, 36 evidence items) matches the common-plus-Health-Center subset.

Import rules:
1. Import this content into the institutional checklist/domain/question/evidence model.
2. Preserve exact Arabic wording and source page locators; English translations must be reviewed and identified as translations if not present in the source.
3. Store common domains once and apply them to the approved entity scope; store entity-specific domains under the matching entity profile.
4. Activate the `COLLEGES` catalogue profile (`13/32/36`) and its distinct per-college workspace (`REQUIRED_PER_SUPERVISOR_DIRECTION`) in the shared React application while keeping it isolated from non-college templates.
5. Review the repeated Library satisfaction evidence labels shown in the source before normalizing them; do not silently "correct" or deduplicate source wording.
6. Record the cover status as `OFFICIAL_VERSION_FOR_APPROVAL` and project selection as `PROJECT_OWNER_SELECTED`. The reviewed file does not visibly show a separate ratification reference/signature/effective date.
7. This guide does not contain a complete normative ISO clause/requirement hierarchy or explicit clause crosswalk. Do not invent `IsoClause`, `IsoRequirement`, or `IsoClauseHint` values from this guide.
8. If normative clause-level mapping is later required, it must use a separate authoritative source or a formally reviewed mapping. This is distinct from importing the university's checklist questions and evidence.

## 7. Entity-specific UX requirements

Every supported entity must have an independently reviewed experience specification. At minimum, each specification must define:

- Intended users and responsibilities.
- Entity-specific navigation and page hierarchy.
- Dashboard indicators that match the entity's work.
- Audit domains, questions, and response types.
- Evidence items, formats, ownership, metadata, and expected proof.
- Applicability rules and conditional sections.
- Submission/review and corrective-action workflows.
- Entity-specific reports and terminology.
- Arabic RTL and English LTR behavior, keyboard accessibility, and responsive layouts.

The Health Center is a reference for its own requirements only, not a universal template. Shared components are allowed; copy-pasted entity pages or generic pages with changed labels are not acceptable.

Every catalogue must have a source, owner, version, status, effective dates, and approval evidence. Audit engagements must retain a frozen snapshot of the exact catalogue version used when scope is ratified.

## 8. Application testing and release quality

Before handover, the project team must verify the application and release package in isolated development/test and production-equivalent environments. This includes:
- Reproducible clean build and dependency installation.
- Backend, frontend, AI, integration, and browser tests.
- Authorization and cross-entity isolation tests.
- Catalogue and audit-snapshot correctness tests.
- Evidence validation, versioning, provenance, and fail-closed scan-state tests.
- Concurrency and data-integrity tests for the storage implementation included in the release.
- Persistence/restart, backup/restore within the project-controlled test environment, and failure-recovery tests.
- Security/static analysis, performance, accessibility, RTL/LTR, and regression testing.
- All mandatory tests passing and no known Critical/High defects at handover.

The project team does **not** claim to have deployed or tested the university's live production host. The university performs the live deployment, external integration, and production operational verification after handover.

The engineering aim is zero known release-blocking defects and strong reproducible test evidence. No process can honestly guarantee that no defect will ever emerge after release.

## 9. Planning and delivery sequence

1. Complete the repository/V1 inventory and classify all remaining application work.
2. Obtain the approved ISO 21001:2025 source and execute a traceable catalogue import.
3. Approve requirements for each supported non-college entity.
4. Finalize the V2 application architecture without PostgreSQL 18 conversion or university-owned infrastructure implementation.
5. Build approved entity-specific experiences and workflows.
6. Complete regression, security, performance, accessibility, persistence, and recovery testing in project-controlled environments.
7. Produce the final verified application release package and handover documentation.
8. Hand over university-owned IAM/SSO, scanner, database-platform, hosting, and production-operational responsibilities to the university.

## 10. Authoritative planning inputs reviewed

- `docs/v1-local-baseline/00_V1_BASELINE_SCOPE_AND_INVARIANTS.md`
- `docs/v1-user-acceptance/05_UAT_EXECUTION_MATRIX.md`
- `docs/v1-user-acceptance/06_DELIVERY_READINESS_AND_REMAINING_GAPS.md`
- `docs/v1-user-acceptance/07_QUALITY_OFFICER_GOVERNANCE_CORRECTION.md`
- `docs/production-verification/01_PRODUCTION_EQUIVALENT_DEPLOYMENT_VERIFICATION.md`
- `docs/production-verification/02_ACTUAL_PRODUCTION_READINESS_AND_SMOKE_AUDIT.md`
- `docs/JSON_STORAGE_ARCHITECTURE.md`
- `backend/ZU.IsoSystem.Api/Program.cs`
- `scripts/add_iso_21001.sql`
- `ai-service/data_definitions/standards/iso_21001_reference.yaml`
