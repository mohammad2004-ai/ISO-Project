# ZU-ISO-System — Antigravity Skills Environment & Operational Guide

> **Document Status:** Verified Baseline  
> **Target System:** ZU-ISO-System (Intelligent University ISO Audit & Evidence Management System)  
> **Environment Scope:** Google Antigravity Global Customizations (`~/.gemini/config/skills`)  
> **Date:** October 28, 2026  
> **Auditor:** Senior AI Development-Environment Engineer  

---

## 1. Executive Summary & Environment Architecture

To ensure the upcoming enterprise development of the **ZU-ISO-System** adheres to rigorous architectural boundaries, security standards, bilingual RTL/LTR compliance, and resilient service isolation, the Google Antigravity Skills environment has been fully audited, reorganized, and equipped with a curated set of 26 specialized engineering skills.

### Global Customization Discovery
- **Antigravity Customization Root:** `C:\Users\moham\.gemini\config\skills`
- **Secondary Discovery / Sync Path:** `C:\Users\moham\.gemini\antigravity\skills`
- **Pre-Modification Backup Location:** `C:\Users\moham\Antigravity_Skills_Backup_20261028_2247` (Verified complete)
- **Active Project Root:** `C:\Users\moham\Desktop\ISO Frontend` (Clean-slate baseline: only `.git/`, `README.md`, and this documentation guide; zero application code)

---

## 2. Comprehensive Skills Inventory & Validation Status

| # | Skill Name | Installation Scope & Path | Source & Revision | Status | Validation Result |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **1** | `requirements-analysis` | `~/.gemini/config/skills/requirements-analysis` | Retained User Skill | Active | Valid YAML frontmatter, 0 broken refs |
| **2** | `software-architecture` | `~/.gemini/config/skills/software-architecture` | Retained User Skill | Active | Valid YAML frontmatter, 0 broken refs |
| **3** | `modular-monolith` | `~/.gemini/config/skills/modular-monolith` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |
| **4** | `dotnet-backend-patterns` | `~/.gemini/config/skills/dotnet-backend-patterns` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML, includes EF Core & Dapper playbooks |
| **5** | `database-schema-design` | `~/.gemini/config/skills/database-schema-design` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |
| **6** | `postgresql` | `~/.gemini/config/skills/postgresql` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |
| **7** | `database-transactions` | `~/.gemini/config/skills/database-transactions` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |
| **8** | `react-development` | `~/.gemini/config/skills/react-development` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |
| **9** | `typescript-pro` | `~/.gemini/config/skills/typescript-pro` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |
| **10** | `arabic-rtl-engineering` | `~/.gemini/config/skills/arabic-rtl-engineering` | Custom University Spec | Active | Valid YAML, logical CSS & bilingual rules |
| **11** | `fastapi-pro` | `~/.gemini/config/skills/fastapi-pro` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |
| **12** | `openapi-engineering` | `~/.gemini/config/skills/openapi-engineering` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |
| **13** | `rbac-engineering` | `~/.gemini/config/skills/rbac-engineering` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |
| **14** | `multi-tenant-auth` | `~/.gemini/config/skills/multi-tenant-auth` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |
| **15** | `files-and-media-engineering` | `~/.gemini/config/skills/files-and-media-engineering` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |
| **16** | `idempotency` | `~/.gemini/config/skills/idempotency` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |
| **17** | `unit-testing` | `~/.gemini/config/skills/unit-testing` | Retained User Skill | Active | Valid YAML frontmatter, 0 broken refs |
| **18** | `integration-testing` | `~/.gemini/config/skills/integration-testing` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |
| **19** | `playwright-engineering` | `~/.gemini/config/skills/playwright-engineering` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |
| **20** | `wcag-audit-patterns` | `~/.gemini/config/skills/wcag-audit-patterns` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML, includes accessibility playbook |
| **21** | `full-stack-security-engineer` | `~/.gemini/config/skills/full-stack-security-engineer` | Retained User Skill | Active | Valid YAML, includes OWASP & Auth references |
| **22** | `systematic-debugger` | `~/.gemini/config/skills/systematic-debugger` | Retained User Skill | Active | Valid YAML frontmatter, 0 broken refs |
| **23** | `senior-code-reviewer` | `~/.gemini/config/skills/senior-code-reviewer` | Retained User Skill | Active | Valid YAML frontmatter, 0 broken refs |
| **24** | `git-workflow` | `~/.gemini/config/skills/git-workflow` | Retained User Skill | Active | Valid YAML frontmatter, 0 broken refs |
| **25** | `git-history-analysis` | `~/.gemini/config/skills/git-history-analysis` | Retained User Skill | Active | Valid YAML frontmatter, 0 broken refs |
| **26** | `release-management` | `~/.gemini/config/skills/release-management` | `0xzahed/antigravity-skills@bc7ea82` | Active | Valid YAML frontmatter, 0 broken refs |

---

## 3. Capability Coverage Matrix

| Capability Requirement | Existing Coverage | Gap Identified | Actions Taken & Installed Skills |
| :--- | :--- | :--- | :--- |
| **Requirements Engineering** | `requirements-analysis` | None | Retained existing skill. |
| **System Architecture** | `software-architecture` | Missing Modular Monolith isolation | Installed `modular-monolith` to govern in-process module boundaries. |
| **C# & ASP.NET Core** | None | Critical backend gap | Installed `dotnet-backend-patterns` (APIs, DI, middleware, resilience). |
| **Entity Framework Core** | None | Critical data layer gap | Covered by `dotnet-backend-patterns` (includes `references/ef-core-best-practices.md`). |
| **React** | None | Frontend component architecture gap | Installed `react-development` (hooks, composition, performance). |
| **TypeScript** | None | Type-safety & contract typing gap | Installed `typescript-pro` (discriminated unions, generics, strict mode). |
| **Python Engineering** | None (only package manager) | Independent AI service API gap | Installed `fastapi-pro` (async Python, Pydantic V2, ASGI service patterns). |
| **REST API Contracts** | None | Missing OpenAPI & spec tooling | Installed `openapi-engineering` (OpenAPI 3.1, contract-first design). |
| **Database Design & Migrations** | None | Relational schema design gap | Installed `database-schema-design` and `postgresql` (PostgreSQL schemas & indexing). |
| **Authentication & Authorization**| Firebase/GCP only | Enterprise Web API auth gap | Installed `rbac-engineering` (role-based access control, claims-based authorization). |
| **Entity-Level Data Isolation** | None | University organizational unit scoping gap | Leverages `multi-tenant-auth` concepts adapted for Hierarchical Organizational Unit (OU) scoping and `rbac-engineering` for granular permission evaluation. |
| **File Upload & Versioning** | None (only GCS) | Evidence upload & checksum gap | Installed `files-and-media-engineering` (streaming, checksums, audit trails). |
| **Background Jobs & Idempotency**| None | Retry safety & mutation safety gap | Installed `idempotency` (critical POST mutation safety) and `database-transactions` (ACID isolation). |
| **AI Orchestration & Validation**| `gemini-api-dev` | Missing human-in-the-loop gates | Retained `gemini-api-dev`; established Quality Gate: AI output cannot auto-approve. |
| **Unit Testing** | `unit-testing` | None | Retained existing skill. |
| **Integration Testing** | None | Cross-module & DB integration gap | Installed `integration-testing` (testcontainers, WebApplicationFactory). |
| **End-to-End Testing** | None | Browser test automation gap | Installed `playwright-engineering` (E2E browser automation). |
| **Security Testing** | `full-stack-security-engineer` | None | Retained existing skill (OWASP Top 10, auth hardening). |
| **Accessibility & RTL/LTR** | `a11y-debugging` (Chrome) | Missing bidirectional & Arabic rules | Installed `wcag-audit-patterns` and created `arabic-rtl-engineering`. |
| **Git Workflows & Code Review** | `git-workflow`, `senior-code-reviewer` | None | Retained existing skills. |
| **Release Management** | None | Versioning & release gates gap | Installed `release-management` (semantic versioning, changelog curation). |

---

## 4. Lifecycle Phase Mapping: When to Use Each Skill

```
┌─────────────────────────────────────────────────────────────────────────────┐
│                       ZU-ISO-SYSTEM DEVELOPMENT LIFECYCLE                   │
└─────────────────────────────────────────────────────────────────────────────┘
                                       │
  PHASE 1: INCEPTION & SPECIFICATION   ▼
  ├── requirements-analysis             (Define functional/non-functional specs)
  └── openapi-engineering              (Draft contract-first API endpoints)
                                       │
  PHASE 2: ARCHITECTURE & DATA DESIGN  ▼
  ├── software-architecture            (Overarching system topology)
  ├── modular-monolith                 (Module boundaries: Quality, Faculty, etc.)
  ├── database-schema-design           (Entity relationship diagrams & foreign keys)
  ├── postgresql                       (Constraints, JSONB audit logs, indexing)
  └── multi-tenant-auth                (Hierarchical OU scoping & departmental boundary rules)
                                       │
  PHASE 3: BACKEND C# IMPLEMENTATION   ▼
  ├── dotnet-backend-patterns          (ASP.NET Core Web API, EF Core, DI, logging)
  ├── rbac-engineering                (Permission policies, roles, claims)
  ├── database-transactions            (Unit-of-Work, ACID multi-table audits)
  ├── idempotency                      (Mutation safety for evidence submissions)
  └── files-and-media-engineering      (Secure file streaming, SHA-256 signatures)
                                       │
  PHASE 4: PYTHON AI SERVICE           ▼
  ├── fastapi-pro                      (Async FastAPI service, Pydantic V2 schemas)
  └── gemini-api-dev                   (Evidence assessment, multimodal analysis)
                                       │
  PHASE 5: FRONTEND IMPLEMENTATION     ▼
  ├── react-development                (Modern React components, state, hooks)
  ├── typescript-pro                   (Strict type safety & API client models)
  └── arabic-rtl-engineering           (CSS logical properties, Cairo font, RTL flow)
                                       │
  PHASE 6: VERIFICATION & TESTING      ▼
  ├── unit-testing                     (Isolated domain unit tests: C# & Python)
  ├── integration-testing              (C# Web API + Postgres + Python AI integration)
  ├── playwright-engineering           (End-to-end browser user journey testing)
  ├── wcag-audit-patterns              (Accessibility auditing, ARIA labels)
  ├── full-stack-security-engineer     (OWASP Top 10, penetration tests, injection)
  └── systematic-debugger              (Root cause analysis on test failures)
                                       │
  PHASE 7: CODE REVIEW & RELEASE       ▼
  ├── senior-code-reviewer             (Peer review, design pattern validation)
  ├── git-workflow                     (Atomic commits, branch merging, rebasing)
  └── release-management               (Changelog derivation, semantic versioning)
```

---

## 5. Conflict Prevention & Rule Precedence

To eliminate conflicting instructions and avoid context dilution during agent invocations:

1. **Architecture vs Implementation:**
   - Use `software-architecture` and `modular-monolith` exclusively during structural planning.
   - Do not activate architecture skills during leaf-level component writing; switch to `dotnet-backend-patterns` or `react-development`.
2. **Testing Hierarchy:**
   - **Unit Tests:** Invoke `unit-testing` (xUnit for C#, Pytest for Python, Vitest for React).
   - **Component Integration:** Invoke `integration-testing` when validating HTTP routes, DbContext transactions, or service-to-service calls.
   - **Browser Journey:** Invoke `playwright-engineering` only when simulating real user interactions in a browser.
3. **Data Access Authority:**
   - When configuring Entity Framework Core in C#, `dotnet-backend-patterns` is the primary authority.
   - When tuning raw PostgreSQL tables, types, or indexes, refer to `postgresql`.
4. **Layout & Styling:**
   - When authoring CSS/JSX for frontend components, `arabic-rtl-engineering` governs all bidirectional layout containers, mandating modern CSS Logical Properties (`margin-inline-start`, `padding-inline-end`, `inset-inline-start`, `text-align: start`).
   - Physical directional properties (`left`, `right`, `margin-left`, `margin-right`) are explicitly permitted only in justified, isolated contexts:
     a) Explicitly forced LTR subtrees (e.g., syntax-highlighted code viewers, international telephone inputs with `+` country codes, credit card formatting, media scrubbers).
     b) Canvas, SVG, WebGL, or chart coordinate rendering engines (e.g., PDF evidence viewers, signature capture pads, bounding-box annotations).
     c) Third-party overlay/positioning libraries (Floating-UI, Popper) that calculate absolute viewport coordinate offsets.

---

## 6. How to Invoke and Leverage Skills

### Automatic Activation (Model Decision)
Antigravity automatically indexes the `name` and `description` of all 26 installed skills into its meta-prompt context. When a task prompt clearly matches a skill's description (e.g., *"Design the PostgreSQL schema for evidence versioning"*), the model will automatically load and apply `database-schema-design` and `postgresql`.

### Manual Invocation (Recommended for Complex Tasks)
To guarantee that the agent strictly applies a specific skill's runbook, reference the skill explicitly in your prompt:
- *"Using the `modular-monolith` skill, define the communication boundaries between the EvidenceModule and the QualityAuditModule."*
- *"Apply `arabic-rtl-engineering` to ensure all React form components utilize CSS Logical Properties and handle Arabic telephone input correctly."*
- *"Run a security review using `full-stack-security-engineer` focusing on evidence file upload validation."*

---

## 7. Mandatory Quality Gates for Future Development

No feature or code change in **ZU-ISO-System** may be committed or marked as complete without passing these explicit quality gates:

1. **Pre-Implementation Specifications:**
   - Requirements, domain invariants, and acceptance criteria must be documented before writing application code.
2. **Architectural Boundary Enforcement:**
   - In-process modules within the C# Modular Monolith must communicate via public interfaces or domain events. No direct database coupling across distinct module boundaries.
   - The Python AI service must remain completely decoupled from C# internal assemblies, communicating exclusively via documented REST/JSON contracts.
3. **Explicit API Versioning & Contracts:**
   - All REST API endpoints must adhere to OpenAPI specifications. Breaking changes require version increments.
4. **Backend-Enforced Authorization & Hierarchical OU Scoping:**
   - Authorization must be enforced exclusively in C# backend middleware, policies, and handlers; frontend UI hiding is never a security boundary.
   - Access control must combine Role-Based Access Control (`rbac-engineering`) with Attribute-Based Access Control (ABAC) to model Zarqa University's institutional hierarchy (Colleges, Departments, Quality Deanship, Presidency).
   - Rigid B2B SaaS tenant partitioning must not be used, as it blocks required institutional capabilities: cross-departmental auditing by designated internal auditors, university-wide rollup aggregation by Quality Deanship, and executive oversight by the Presidency.
5. **Database Migration Strategy & Reversibility:**
   - Schema evolution must follow the phased **Expand/Contract Pattern** (additive changes first, followed by application transition, contracting deprecated structures only after verification).
   - Migrations must be verified against actual relational constraints.
   - Irreversible or destructive schema changes (such as dropping deprecated columns or tables, or destructive data transformations) cannot rely on naive `Down()` methods; they must be explicitly flagged, preceded by verified point-in-time database snapshots, and documented with explicit disaster recovery runbooks.
6. **Immutable Evidence & Audit Trails:**
   - Once submitted, evidence documents must be immutable. Modifications create new versions with SHA-256 checksums and audit trail logs.
7. **AI Decision Guardrails (Human-in-the-Loop):**
   - AI outputs (evidence compliance ratings, missing-clause suggestions) are advisory only.
   - An official ISO compliance status can **NEVER** be updated automatically by an AI service; it requires explicit human auditor approval and signature.
8. **Targeted Idempotency on Critical Mutations:**
   - Standard `PUT` and `DELETE` endpoints must adhere to native HTTP/REST idempotency semantics without redundant key overhead.
   - Idempotency keys (`Idempotency-Key` header) are strictly required for non-idempotent mutating `POST` endpoints that trigger critical side-effects, state transitions, or audit events (e.g., initial evidence creation, final audit sign-offs, workflow state transitions).
9. **Automated Testing Suite:**
   - Unit tests must accompany every domain entity and calculation.
   - Integration tests must verify API endpoint status codes and transaction rollbacks.
10. **Bilingual & Accessibility Verification:**
    - UI components must be tested in both `dir="rtl"` (Arabic) and `dir="ltr"` (English).
    - CSS Logical Properties must be used across all bidirectional layout containers. Physical directional properties are forbidden except inside designated forced-LTR subtrees or coordinate-based canvas/overlay elements.
    - Form labels and controls must adhere to WCAG 2.2 accessibility standards.

---

## 8. Known Limitations & Recommendations

1. **PostgreSQL vs SQL Server Selection:**
   - The environment currently includes both general `database-schema-design` and specialized `postgresql`. If the project officially chooses Microsoft SQL Server at a later stage, SQL Server-specific indexing guidelines should be added to the database skill set.
2. **No Application Code Contamination:**
   - The project repository `C:\Users\moham\Desktop\ISO Frontend` remains completely clean (containing only `.git/`, `README.md`, and this guide). Application scaffolding will be initiated in an independent, planned milestone upon user instruction.
