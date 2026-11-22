# V2 Entity-Specific Experience Architecture — ZU-ISO-System

- **Status:** User-approved product direction; implementation design draft.
- **Planning branch:** `v2/planning`
- **Prepared:** 2026-11-22

## 1. Required outcome

Every supported organizational entity must feel like a system designed around its actual work. An entity experience is not a renamed copy of the Health Center interface.

Examples of legitimate differences include:
- Different operational lifecycle and task priorities.
- Different question groups and assessment formats.
- Different evidence types, required fields, and validation rules.
- Different dashboards, KPIs, terminology, and reports.
- Different submission/review steps and responsible roles.
- Different conditional sections based on the entity's real activities.

These examples describe the design model. They are not authority to invent or approve actual university requirements.

## 2. What may be shared and what must be specific

### Shared foundations

The application may share:
- Global application shell elements, navigation primitives, design tokens, typography, spacing, and accessible controls.
- Authentication/session handling and permission evaluation.
- File upload, quarantine, scanning, versioning, integrity, and download services.
- Common audit lifecycle primitives and history timeline components when the semantics are identical.
- API client, validation utilities, notifications, error handling, telemetry, and localization infrastructure.
- Shared question/evidence building blocks where the official requirements are genuinely common.

### Entity-specific experience

Each supported entity must have separately designed and reviewed:
- Entry page/dashboard.
- Navigation hierarchy and workspaces.
- Domain/question presentation and grouping.
- Evidence workspace and expected-document descriptions.
- Input forms and validation.
- Conditional rules and applicability decisions.
- Unit-side submission experience.
- Reports and indicators.
- Arabic/English copy and help guidance.

Do not use an `if (unitCode === ...)` maze inside a single oversized component to simulate entity-specific design. Do not duplicate complete pages and then allow them to drift independently.

## 3. Proposed frontend structure

The following is a direction, not a final file naming contract:

```text
frontend/src/
  app/
    shell/
    routing/
    session/
  design-system/
    primitives/
    forms/
    tables/
    charts/
    feedback/
  shared/
    evidence/
    audit/
    documents/
    history/
    notifications/
  entities/
    health-center/
      experience/
      pages/
      components/
      navigation.ts
      dashboard.ts
      workflows.ts
    procurement/
      experience/
      pages/
      components/
      navigation.ts
      dashboard.ts
      workflows.ts
    administrative-entity/
      experience/
      pages/
      components/
      navigation.ts
      dashboard.ts
      workflows.ts
    colleges/
      PENDING_DESIGN_DECISION.md
```

The actual entities and their names must be confirmed from the university's authoritative organizational registry before implementation.

## 4. Entity experience contract

Each entity experience should expose an explicit, typed contract describing:
- Stable entity code and approved display names.
- Entity type and parent/organizational scope.
- Experience identifier and navigation route.
- Dashboard widgets and KPI definitions.
- Domain/question catalogue version.
- Evidence catalogue version and item validation.
- Applicability profile and conditional questions.
- Workflow stages and allowed transitions.
- Available actions and required roles/scopes.
- Entity-specific report templates.
- Localization/help content.
- Source references, approval status, and effective dates.

A backend response or catalogue reference must never cause the client to trust a permission decision. All actions remain server-authorized.

## 5. Question and evidence catalogue governance

Each entity catalogue must:
1. Have an identified authoritative source and source hash where available.
2. Be versioned, bilingual where required, and reviewed by the designated university owner.
3. Distinguish common university domains from unit-specific domains.
4. Mark conditional requirements and the official applicability rule.
5. Link each question to acceptable evidence items using stable identifiers.
6. Define evidence validity, allowed formats, expected metadata, and ownership.
7. Track approval, effective date, retirement, and superseding version.
8. Be snapshotted into each audit when the scope is ratified.

Changing an active catalogue must not silently change an existing audit's frozen questions or evidence obligations.

## 6. Current repository observations

- V1 runtime seed `InstitutionalChecklistCatalogSeed.cs` documents the Health Center official book as 13 domains, 31 questions, 36 evidence items, and 90 question/evidence links.
- That seed includes 9 shared domains and 4 Health Center-specific domains.
- The current frontend includes Health Center submission and requirements components; there is no approved complete set of entity-specific production experiences.
- AI YAML definitions contain example entity profiles for Health Center, Faculty of IT, and Procurement.
- The current AI YAML college and administration checklist definitions are explicitly marked `DOCUMENTED_IN_WORKING_DRAFT`; the Health Center profile's checklist assignment also says `APPROVED`, creating a status mismatch that must be reconciled.
- A YAML checklist being present in the repository does not prove that it is an approved institutional catalogue.

## 7. College/faculty boundary

College/faculty UX is intentionally not specified here. The project owner will consult the university and decide whether colleges require:
- One shared faculty experience with configurable faculties/departments; or
- A separately designed experience for each faculty.

Do not build either option before that decision. Preserve a flexible experience boundary so the decision can be implemented without rewriting the shared domain, authorization, catalogue, and evidence foundations.

## 8. Required entity-level test coverage

Every supported entity must have:
- UI rendering and navigation tests.
- Arabic RTL and English LTR layout tests.
- Question catalogue correctness and version tests.
- Evidence type/metadata/validation tests.
- Applicability/conditional-question tests.
- Full submission/review workflow tests.
- Authorization tests for own-unit and cross-unit access.
- Audit lifecycle, finding, corrective action, closure, and history tests.
- Data isolation and persistence tests across service restarts.
- Entity-specific report/export tests.
- Accessibility and responsive behavior checks.

No entity is complete based solely on a screenshot or a successful shared component test.
