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
      REQUIRED_PER_SUPERVISOR_DIRECTION (distinct per-college workspace in shared React app via V2EntityWorkspace)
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

## 6. Selected university catalogue source and entity coverage

The project owner selected `كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1)(5).pdf` as the V2 institutional audit catalogue source. Its 10-page source hash and page-by-page inventory are in `V2_CATALOGUE_SOURCE_REGISTER.md`.

The guide contains:
- 9 common domains, 24 common questions, and 28 common evidence items.
- Unit-specific checklists for Colleges, Library, Computer Center, Health Center, Admissions & Registration, Procurement, Scientific Research, and Presidency Diwan.
- 30 entity-specific domains, 48 questions, and 55 evidence items.
- Unique combined catalogue totals of 39 domains, 72 questions, and 83 evidence items when common content is stored once.

The guide is the institutional checklist catalogue, not the normative ISO clause/requirement text. Do not treat question text as normative requirements or fill clause references from inference.

### Entity UX activation boundary

- Library, Computer Center, Health Center, Admissions & Registration, Procurement, Scientific Research, and Presidency Diwan are candidate non-college V2 experiences sourced by the guide; each still needs its own UX specification and acceptance.
- Colleges (`COLLEGES`) are active under supervisor direction (`REQUIRED_PER_SUPERVISOR_DIRECTION`) as a distinct per-college workspace inside the shared React application (`V2EntityWorkspace`), using the `13/32/36` catalogue profile.
- Shared domains must be reused as governed catalogue data, while each entity's specific domains/questions/evidence and actual user experience remain distinct.

### Source anomalies and historical baseline

- Existing V1 Health Center seed is 13 domains, 31 questions, 36 evidence items (9 shared + 4 Health Center-specific); it matches the Health Center subset in the selected guide.
- The Library's "Beneficiary Satisfaction" evidence labels appear duplicated from its "Electronic Resources" row. This must be reviewed, not silently corrected.
- The source cover says `نسخة رسمية للاعتماد`; a separate approval reference/effective date was not visible in the reviewed PDF. Record source selection and formal ratification evidence separately.

## 7. College/faculty boundary (`REQUIRED_PER_SUPERVISOR_DIRECTION`)

Per supervisor direction, colleges/faculties use a distinct per-college workspace inside the shared React application (`V2EntityWorkspace` / `COLLEGES` profile) with shared design-system primitives and isolated `COLLEGES` catalogue data (`13` domains / `32` questions / `36` evidence items), without cloning or leaking into the Health Center or non-college unit experiences.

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
