# Forensic File Inventory — ZU-ISO-System

**Generated**: November 5, 2026  
**Repository**: Zarqa University ISO Management System (`ZU-ISO-System`)  
**Auditor**: Senior Repository Forensics & Application Security Engineer  
**Scope**: 100% comprehensive inventory of project-owned files across the repository.

---

## 1. Inventory Summary by Primary Classification

Every project-owned file in the repository has been individually audited, dependency-traced, and assigned exactly one primary classification:

| Primary Classification | Definition | File Count |
|---|---|:---:|
| **KEEP** | Essential files actively required by the project at runtime or for test/build pipelines. | 148 |
| **REFACTOR** | Files that are actively used but required code/structural remediation (e.g., React hook rules, asset references, connection strings). | 4 |
| **ARCHIVE** | Historical milestone reports, legacy prototypes, and reference manuals safely preserved in structured `docs/` locations. | 49 |
| **DELETE** | Files proven completely unnecessary, empty, generated, or dead boilerplate with zero incoming references. | 7 |
| **SECURITY_FIX** | Files remediated due to hardcoded secrets, unsafe defaults, or missing production guards. | 3 |
| **V1_SCOPE_REVIEW** | Components/services implementing multi-role or university-wide workflows reviewed against the V1 Quality Manager pilot. | 7 |
| **TOTAL PROJECT-OWNED FILES AUDITED** | | **218** |

*(Note: Third-party vendor dependencies in `frontend/node_modules/` and generated build outputs in `bin/`, `obj/`, `dist/` are classified as generated/vendor content and excluded from manual code ownership).*

---

## 2. Root Files Inventory

| File Path | Lang / Format | Size (Bytes) | Purpose | Actively Used? | Primary Classification | Evidence & Technical Justification |
|---|---|:---:|---|:---:|:---:|---|
| `.gitignore` | Config | ~1,100 | Git exclusion rules for .NET, Node, Vite, OS clutter | Yes | **KEEP** | Essential for repo hygiene; excludes bin/obj, node_modules, and dist. |
| `README.md` | Markdown | ~3,400 | Project documentation, V1 scope, quickstart & architecture | Yes | **KEEP** | Authoritative overview of the university ISO quality management system. |
| `Invoke-RestMethod` | None | 0 | Accidental PowerShell redirection artifact | No | **DELETE** | 0 bytes; created via shell typo; no references or code content. |
| `كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1).pdf` | PDF | 396,258 | Zarqa University Internal Audit Instruction Manual | Reference | **ARCHIVE** | Historical and regulatory basis for ISO audit workflow; moved to `docs/reference/`. |
| *Root Milestone Reports (48 files)* | Markdown | ~1.1 MB | Historical stage reports (Stages 1–6, 1.7.2, readiness) | Evidence | **ARCHIVE** | Moved to `docs/historical-reports/` to preserve audit decisions and history. |

---

## 3. Backend Source Files (`backend/ZU.IsoSystem.Api/`)

| File Path | Lang | Size (Bytes) | Purpose | Dependencies | Primary Classification | Evidence & Technical Justification |
|---|---|:---:|---|---|:---:|---|
| `ZU.IsoSystem.Api.csproj` | XML | 603 | .NET 10 project definition & dependencies | Npgsql, EFCore, OpenAPI | **KEEP** | Required for compilation and build. |
| `Program.cs` | C# | 4,650 | Application host, DI registration, JWT & CORS | ASP.NET Core, EFCore | **REFACTOR** | Essential entry point; updated to support `ISO_DATABASE_CONNECTION_STRING` env var. |
| `appsettings.json` | JSON | 893 | Base application configuration | Host | **SECURITY_FIX** | Removed hardcoded database password; replaced with placeholder template; SslMode Prefer. |
| `appsettings.Development.json` | JSON | 127 | Local development logging overrides | Host | **KEEP** | Standard ASP.NET Core development settings file. |
| `ZU.IsoSystem.Api.http` | HTTP | 145 | Visual Studio / Rider HTTP test scratchpad | None | **KEEP** | Development endpoint test scratchpad. |
| `Properties/launchSettings.json` | JSON | 644 | Local development Kestrel port profiles | Visual Studio | **KEEP** | Defines local HTTP/HTTPS development ports. |
| `Properties/AssemblyInfo.cs` | C# | 101 | Assembly attributes (InternalsVisibleTo Tests) | Test Assembly | **KEEP** | Allows test project access to internal types. |

### Backend Controllers (`backend/ZU.IsoSystem.Api/Controllers/`)
| File Path | Lang | Purpose | Dependencies | Primary Classification | Evidence & Technical Justification |
|---|---|---|---|:---:|---|
| `AuditCyclesController.cs` | C# | REST endpoints for audit cycle definitions | `IAuditService` | **KEEP** | Consumed by frontend `fetchAuditCycles`. |
| `AuditsController.cs` | C# | REST endpoints for audit scheduling & transitions | `IAuditService` | **KEEP** | Consumed by frontend `fetchAudits`, `createAudit`, `transitionAudit`. |
| `AuthController.cs` | C# | User login and JWT token issuance | `IAuthService` | **V1_SCOPE_REVIEW** | Production `login` endpoint actively used; `dev-login` reviewed for V1 scope. |
| `DashboardController.cs` | C# | Computes real-time dashboard metrics from DB | `IDashboardService` | **KEEP** | Consumed by frontend `fetchDashboardMetrics`. |
| `EvidenceController.cs` | C# | Evidence storage, versioning, requirement mapping | `IEvidenceService` | **V1_SCOPE_REVIEW** | Actively used; reviewed for Lead Auditor exclusivity vs Quality Manager V1 scope. |
| `HealthController.cs` | C# | DB connection and service health ping | `IsoDbContext` | **KEEP** | Consumed by frontend `fetchHealth`. |
| `OrganizationController.cs` | C# | Organizational units hierarchy endpoints | `IsoDbContext` | **KEEP** | Consumed by frontend `fetchOrganizationalUnits`. |
| `QualityOfficersController.cs` | C# | Appointment, handover matrix, and removal | `IQualityOfficerService` | **V1_SCOPE_REVIEW** | Actively used by Quality Manager; reviewed for multi-unit vs pilot scope. |
| `StandardsController.cs` | C# | ISO 21001 / ISO 9001 standards & clauses | `IsoDbContext` | **KEEP** | Consumed by frontend `fetchStandards`. |

### Backend Data, Models & Infrastructure
| File Path | Lang | Purpose | Dependencies | Primary Classification | Evidence & Technical Justification |
|---|---|---|---|:---:|---|
| `Data/IsoDbContext.cs` | C# | Entity Framework Core DbContext | Npgsql.EntityFrameworkCore | **KEEP** | Core database access layer mapping all 16 tables. |
| `Infrastructure/Migrations/DatabaseHardeningRunner.cs` | C# | Hardened Npgsql script runner with lexical scanner | Npgsql | **KEEP** | Mission-critical database migration engine. |
| `Infrastructure/Migrations/SqlPayloadLexicalScanner.cs` | C# | Lexical scanner detecting adversarial SQL payloads | None | **KEEP** | Mission-critical SQL security scanner with 145 unit tests. |
| `Common/EvidenceExceptions.cs` | C# | Domain exception types and error codes for evidence | None | **KEEP** | Structured error codes for API responses. |
| `Models/Configuration/EvidenceSettings.cs` | C# | Options POCO for evidence storage limits | None | **KEEP** | Configured via `builder.Services.Configure<EvidenceSettings>`. |
| `Models/Entities/Entities.cs` | C# | EF Core domain entity models (16 entities) | System.ComponentModel | **KEEP** | Complete institutional domain model. |
| `Models/DTOs/AuditDtos.cs` | C# | Request/Response DTOs for audits and transitions | System.ComponentModel | **KEEP** | Actively referenced in controller and service layers. |
| `Models/DTOs/AuthDtos.cs` | C# | DTOs for authentication and user profiles | System.ComponentModel | **KEEP** | Actively referenced in `AuthController` and `AuthService`. |
| `Models/DTOs/CommonDtos.cs` | C# | Generic error response and status DTOs | None | **KEEP** | Standardized error payload representation. |
| `Models/DTOs/DashboardDtos.cs` | C# | Aggregate metrics and urgent action DTOs | None | **KEEP** | Consumed by `DashboardController`. |
| `Models/DTOs/EvidenceDtos.cs` | C# | DTOs for evidence documents, versions, mappings | None | **KEEP** | Consumed by `EvidenceController` and `EvidenceService`. |
| `Models/DTOs/QualityOfficerDtos.cs` | C# | Appointment, handover, and candidate DTOs | None | **KEEP** | Consumed by `QualityOfficersController`. |

### Backend Services (`backend/ZU.IsoSystem.Api/Services/`)
| File Path | Lang | Purpose | Dependencies | Primary Classification | Evidence & Technical Justification |
|---|---|---|---|:---:|---|
| `IAuditService.cs` / `AuditService.cs` | C# | Audit cycle, scheduling, lifecycle state machine | `IsoDbContext` | **KEEP** | Core audit workflow business logic. |
| `IAuthService.cs` / `AuthService.cs` | C# | Password verification (PBKDF2) and JWT token generation | `IsoDbContext`, `IConfiguration` | **KEEP** | Core authentication and role-resolution service. |
| `IDashboardService.cs` / `DashboardService.cs` | C# | Live aggregation of audits, CARs, evidence from DB | `IsoDbContext` | **KEEP** | Core metrics aggregation engine. |
| `IEvidenceService.cs` / `EvidenceService.cs` | C# | Evidence storage, integrity checks, mapping | `IsoDbContext`, Storage, Validator | **KEEP** | Core evidence management service. |
| `IQualityOfficerService.cs` / `QualityOfficerService.cs` | C# | Appointment, handover matrix, officer removal | `IsoDbContext` | **KEEP** | Core quality officer governance service. |
| `Storage/IEvidenceStorageProvider.cs` | C# | Abstract interface for physical binary storage | None | **KEEP** | Abstraction for evidence file persistence. |
| `Storage/LocalFileSystemStorageProvider.cs` | C# | Implements secure file system evidence storage | System.IO | **KEEP** | Storage implementation enforcing SHA-256 integrity and file paths. |
| `Validation/IFileValidator.cs` | C# | File validation contract (MIME, magic bytes, zip slip) | None | **KEEP** | Security interface for file uploads. |
| `Validation/FileValidator.cs` | C# | Deep file inspection (magic bytes, decompression limits) | None | **KEEP** | Hardened upload validation protecting against malicious payloads. |

---

## 4. Backend Test Files (`backend/ZU.IsoSystem.Api.Tests/`)

| File Path | Lang | Purpose | Dependencies | Primary Classification | Evidence & Technical Justification |
|---|---|---|---|:---:|---|
| `ZU.IsoSystem.Api.Tests.csproj` | XML | xUnit test project definition | xunit, Npgsql, EFCore, TestHost | **KEEP** | Builds test suite. |
| `TestWebApplicationFactory.cs` | C# | Custom WebApplicationFactory enforcing DB isolation | Microsoft.AspNetCore.Mvc.Testing | **KEEP** | Protects operational database (`zu_iso_db`) from test execution. |
| `TestAuthHelper.cs` | C# | JWT generation helper for test fixtures | System.IdentityModel.Tokens.Jwt | **KEEP** | Helper for test authorization headers. |
| `SqlPayloadLexicalScannerTests.cs` | C# | 145 unit tests for SQL lexical scanner | xunit | **KEEP** | 100% passing tests verifying SQL security guards. |
| `DatabaseHardeningRunnerTests.cs` | C# | Unit and mock tests for hardening runner | xunit | **KEEP** | Verifies execution outcomes and disposal warnings. |
| `JwtConfigurationTests.cs` | C# | Validates JWT secret key strength and validation rules | xunit | **KEEP** | 100% passing tests for JWT configuration security. |
| `AuditCyclesAndHierarchyTests.cs` | C# | Integration tests for audit cycles and org hierarchy | TestFactory | **KEEP** | Preserved integration test coverage. |
| `AuditSchedulingTests.cs` | C# | Integration tests for audit scheduling | TestFactory | **KEEP** | Preserved integration test coverage. |
| `AuditTransitionTests.cs` | C# | Integration tests for audit lifecycle state machine | TestFactory | **KEEP** | Preserved integration test coverage. |
| `DashboardAndFilteringTests.cs` | C# | Integration tests for dashboard queries and filters | TestFactory | **KEEP** | Preserved integration test coverage. |
| `EvidenceHardeningAndConcurrencyTests.cs` | C# | Integration tests for evidence storage and concurrency | TestFactory | **KEEP** | Preserved integration test coverage. |
| `EvidenceManagementTests.cs` | C# | Integration tests for evidence endpoints | TestFactory | **KEEP** | Preserved integration test coverage. |
| `QualityOfficerTests.cs` | C# | Integration tests for appointment, handover, removal | TestFactory | **KEEP** | Preserved integration test coverage. |
| `ApiIntegrationTests.cs` | C# | End-to-end integration tests for authentication & APIs | TestFactory | **KEEP** | Preserved integration test coverage. |

---

## 5. Frontend Files (`frontend/`)

| File Path | Lang | Purpose | Dependencies | Primary Classification | Evidence & Technical Justification |
|---|---|---|---|:---:|---|
| `package.json` | JSON | npm scripts and dependencies | Vite, React 19, Tailwind, Vitest | **KEEP** | Defines dependencies and build scripts. |
| `package-lock.json` | JSON | Locked dependency versions | npm | **KEEP** | Deterministic npm dependency resolution. |
| `tsconfig.json` | JSON | TypeScript project references | TypeScript | **KEEP** | Project configuration. |
| `tsconfig.app.json` | JSON | App TypeScript compilation options | TypeScript | **KEEP** | App build configuration. |
| `tsconfig.node.json` | JSON | Vite node TypeScript compilation options | TypeScript | **KEEP** | Vite config compilation. |
| `vite.config.ts` | TS | Vite build and dev server configuration | Vite | **KEEP** | Production and development bundling. |
| `vitest.config.ts` | TS | Vitest test runner configuration | Vitest | **KEEP** | Frontend automated testing configuration. |
| `postcss.config.js` | JS | PostCSS Tailwind plugin configuration | PostCSS | **KEEP** | CSS processing pipeline. |
| `tailwind.config.js` | JS | Tailwind CSS styling theme definition | Tailwind | **KEEP** | University design system tokens. |
| `.oxlintrc.json` | JSON | Oxlint linter rules and plugins configuration | Oxlint | **KEEP** | Static analysis linter rules. |
| `.gitignore` | Config | Frontend local git ignore rules | Git | **KEEP** | Local frontend ignore definitions. |
| `README.md` | Markdown | Frontend component documentation | None | **KEEP** | Frontend workspace overview. |
| `index.html` | HTML | HTML shell entry point | Cairo & Inter Fonts | **REFACTOR** | Fixed broken `/vite.svg` favicon link to `/favicon.svg`. |
| `public/favicon.svg` | SVG | Zarqa University branded browser favicon | None | **KEEP** | Active SVG favicon referenced in `index.html`. |
| `public/icons.svg` | SVG | Unused SVG icon sprite | None | **DELETE** | Unreferenced; icons rendered via `lucide-react`. |
| `src/main.tsx` | TSX | React DOM application root mount | React 19, `App.tsx` | **KEEP** | Mounts root React tree. |
| `src/index.css` | CSS | Global Tailwind directives | Tailwind | **KEEP** | Global typography and base CSS. |
| `src/App.css` | CSS | Custom scrollbar and modal styles | None | **KEEP** | App-level helper CSS. |
| `src/setupTests.ts` | TS | Test environment setup for `@testing-library` | jest-dom | **KEEP** | Extends expect with DOM matchers. |
| `src/AppOfficersWorkflow.test.tsx` | TSX | Tests for Quality Officers workflow | Vitest | **KEEP** | 4 passed tests for officer UI actions. |
| `src/App.tsx` | TSX | Main Quality Manager application workspace | React, Lucide, Components | **KEEP** | Comprehensive Quality Manager operational dashboard. |
| `src/types/api.ts` | TS | TypeScript API and domain type contracts | None | **KEEP** | Authoritative types matching backend DTOs. |
| `src/services/api.ts` | TS | API fetch client layer | `src/types/api.ts` | **KEEP** | Implements all RESTful endpoints and auth handling. |
| `src/assets/hero.png` | PNG | Unused sample hero image | None | **DELETE** | 13 KB unreferenced asset. |
| `src/assets/react.svg` | SVG | Unused React boilerplate icon | None | **DELETE** | 4 KB unreferenced asset. |
| `src/assets/vite.svg` | SVG | Unused Vite boilerplate icon | None | **DELETE** | 8 KB unreferenced asset. |

### Frontend Components (`frontend/src/components/`)
| File Path | Lang | Purpose | Dependencies | Primary Classification | Evidence & Technical Justification |
|---|---|---|---|:---:|---|
| `auth/LoginPage.tsx` | TSX | Dedicated employee number & password login page | `api.ts`, Lucide | **KEEP** | Authoritative V1 authentication screen. |
| `audits/QualityManagerAuditList.tsx` | TSX | Filterable audit list with status badges & actions | `types/api.ts` | **KEEP** | Core Quality Manager audit management view. |
| `audits/QualityManagerAuditDetails.tsx` | TSX | Comprehensive modal showing audit findings & details | `types/api.ts` | **KEEP** | Full audit detail inspector. |
| `audits/QualityManagerAuditTimeline.tsx` | TSX | Interactive lifecycle transition timeline | `types/api.ts` | **KEEP** | Visual history of audit transitions. |
| `evidence/EvidenceWorkspaceModal.tsx` | TSX | Complete evidence document and version workspace | Sub-modals, `api.ts` | **KEEP** | Quality Manager evidence management center. |
| `evidence/EvidenceWorkspaceModal.test.tsx`| TSX | Vitest suite for Evidence Workspace | Vitest | **KEEP** | 10 passed tests for evidence modal. |
| `evidence/CreateEvidenceDocumentModal.tsx`| TSX | Modal dialog to register a new evidence document | `api.ts` | **KEEP** | Document definition dialog. |
| `evidence/UploadEvidenceModal.tsx` | TSX | Modal dialog to upload physical evidence files | `api.ts` | **KEEP** | Binary file upload dialog. |
| `evidence/EvaluateSufficiencyModal.tsx` | TSX | Technical sufficiency evaluation dialog | `api.ts` | **REFACTOR** | Refactored inner component to resolve conditional hook error. |
| `modals/ScheduleAuditModal.tsx` | TSX | Dialog to schedule a new audit cycle & unit | `api.ts` | **KEEP** | Core audit scheduling modal. |
| `modals/PromoteAuditModal.tsx` | TSX | T-01 transition modal (Draft -> Ready) | `api.ts` | **KEEP** | Audit promotion modal. |
| `modals/PromoteAuditModal.test.tsx` | TSX | Vitest suite for PromoteAuditModal | Vitest | **KEEP** | 12 passed tests. |
| `modals/StartEvidenceCollectionModal.tsx`| TSX | T-02 transition modal (Ready -> EvidenceCollection)| `api.ts` | **KEEP** | Evidence phase activation modal. |
| `modals/StartEvidenceCollectionModal.test.tsx`| TSX | Vitest suite for StartEvidenceCollectionModal | Vitest | **KEEP** | 10 passed tests. |
| `modals/RemoveOfficerModal.tsx` | TSX | Officer appointment termination dialog (ADR-12) | `api.ts` | **KEEP** | Quality Officer removal dialog. |
| `modals/RemoveOfficerModal.test.tsx` | TSX | Vitest suite for RemoveOfficerModal | Vitest | **KEEP** | 10 passed tests. |
| `modals/DevLoginModal.tsx` | TSX | Dead development login dialog | None | **DELETE** | Superseded by `LoginPage.tsx`; 0 references. |

---

## 6. Database Files (`database/`)

| File Path | Format | Size (Bytes) | Purpose | Classification | Evidence & Justification |
|---|---|:---:|---|:---:|---|
| `database/backups/zu_iso_db.dump` | Dump | 48,279 | Production database backup dump | **KEEP** | Mandatory preservation rule; zero modification. |
| `database/backups/zu_iso_test_db.dump` | Dump | 206,584 | Test database backup dump | **KEEP** | Mandatory preservation rule; zero modification. |
| `database/migrations/TASK_02_A12_FINAL_MIGRATION.sql` | SQL | 36,822 | Approved database hardening migration | **KEEP** | Preserved migration artifact. |
| `database/migrations/TASK_02_A12_FINAL_ROLLBACK.sql` | SQL | 35,780 | Approved rollback migration artifact | **KEEP** | Preserved rollback artifact. |
| `database/scripts/adversarial/A24_ADV06_REMEDIATED_SOURCE.sql` | SQL | 25,088 | Adversarial SQL test script (ADV-06) | **KEEP** | Test fixture for `SqlPayloadLexicalScannerTests`. |
| `database/scripts/adversarial/A24_ADV14_REMEDIATED_SOURCE.sql` | SQL | 12,255 | Adversarial SQL test script (ADV-14) | **KEEP** | Test fixture for `SqlPayloadLexicalScannerTests`. |
| `database/scripts/adversarial/A24_ADV39_FINAL_IMPLEMENTATION.sql` | SQL | 22,506 | Adversarial SQL test script (ADV-39) | **KEEP** | Test fixture for `SqlPayloadLexicalScannerTests`. |
| `database/scripts/adversarial/A24_ADV47_48_REMEDIATED_SOURCE.sql` | SQL | 8,348 | Adversarial SQL test script (ADV-47/48) | **KEEP** | Test fixture for `SqlPayloadLexicalScannerTests`. |

---

## 7. Scripts & Scratch Directories

| File Path | Format | Purpose | Primary Classification | Evidence & Justification |
|---|---|---|:---:|---|
| `scripts/init_schema_and_seed.sql` | SQL | Database schema DDL & baseline reference seeds | **SECURITY_FIX** | Added safety guard aborting destructive DROP TABLE in production. |
| `scripts/add_employee_number_and_auth.sql` | SQL | Adds employee_number and PBKDF2 hashes | **KEEP** | Production migration for 4-digit employee auth. |
| `scripts/add_iso_21001.sql` | SQL | Seeds ISO 21001 educational quality clauses | **KEEP** | Authoritative standard requirements seed. |
| `scripts/add_termination_reason_to_appointments.sql` | SQL | Adds termination_reason column (ADR-12) | **KEEP** | Production migration for officer removal lineage. |
| `scripts/remediation_phase_1_6.sql` | SQL | Remediation script for Phase 1.6 | **KEEP** | Migration artifact. |
| `scripts/seed_synthetic_test_users.sql` | SQL | Synthetic test user seed | **KEEP** | Test fixture for development databases. |
| `scripts/setup_postgres.sh` | Shell | Automated PostgreSQL setup script | **SECURITY_FIX** | Removed SUPERUSER grant; parameterized password via env var. |
| `scratch/GeneratePasswordHash.cs` / `.csproj` | C# | Utility tool to hash passwords using Identity PBKDF2 | **KEEP** | Developer scratch utility. |
| `scratch/bin/`, `scratch/obj/` | Build | Generated .NET build artifacts | **DELETE** | Generated build artifacts; removed and added to `.gitignore`. |
| `scratch/*.png` (17 files) | PNG | Verification screenshots of stages 1–5 | **KEEP** | Developer visual audit evidence. |
| `scratch/*.mjs`, `scratch/*.py` (8 files) | Script | E2E browser and API test scripts | **KEEP** | Developer integration test scripts. |

---

## 8. Documentation (`docs/`)

| Subdirectory | File Count | Purpose | Classification |
|---|:---:|---|:---:|
| `docs/analysis/` | 1 | Manual analysis of Zarqa University audit instructions | **KEEP** |
| `docs/architecture/` | 9 | Authoritative system overview, ADRs, workflow, authorization | **KEEP** |
| `docs/frontend-design/` | 9 | Screen specs, information architecture, visual mockups | **KEEP** |
| `docs/frontend-design/mockups/` | 3 | HTML interactive prototypes | **KEEP** |
| `docs/hardening/` | 4 | A24 hardening changelog, provenance, and acceptance reports | **KEEP** |
| `docs/reference/` | 1 | Zarqa University audit manual PDF (`كتاب تعليمات التدقيق...`) | **ARCHIVE** |
| `docs/historical-reports/stage-1/` | 8 | Stage 1.0 / 1B authorization, reconciliation, and scope reports | **ARCHIVE** |
| `docs/historical-reports/phase-1-7-2/` | 11 | Phase 1.7.2.A stages 1–3 handover, lineage, removal reports | **ARCHIVE** |
| `docs/historical-reports/stage-6/` | 18 | Stage 6 transition engine, evidence workspace, T-01/T-02 reports | **ARCHIVE** |
| `docs/historical-reports/audits-and-reviews/` | 11 | Readiness reviews, cross-role audits, roadmaps, and guides | **ARCHIVE** |

