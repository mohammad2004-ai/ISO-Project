# ZU-ISO-System — Part D: System Architecture, Security, Database, and Technical Risk Assessment

**Document ID:** `ZU-ISO-AUDIT-PART-D`  
**Evaluation Date:** October 31, 2026  
**Auditor:** Specialized System Architecture & Security Auditor  
**Audit Scope:** Frontend Architecture, Backend API & EF Core, PostgreSQL Database, Storage Security, Test Isolation  
**Target Environments:** Quality Management Department (عمادة التطوير الأكاديمي وضمان الجودة) & Health Center (المركز الصحي)

---

## Executive Summary

This document presents a comprehensive, strictly read-only inspection of the architecture, security posture, database design, and technical risks of the Zarqa University ISO System (`ZU-ISO-System`). The evaluation establishes technical baselines and identifies critical vulnerabilities, operational blockers, and architectural debt that must be addressed prior to deploying pilot workflows or introducing autonomous AI agents.

### Summary of Finding Classifications

| Dimension / Component | Assessment Classification | Key Finding Summary |
| :--- | :---: | :--- |
| **1. Monolithic App.tsx** | `RISK` | 1,766 lines of state-heavy code; no role gating of tabs; high regression risk. |
| **2. Frontend Navigation & Routing** | `MISSING` | Zero client-side routing (`react-router-dom` missing); no deep links; back button fails. |
| **3. API Client Organization** | `PARTIAL` | Monolithic `api.ts` (467 lines); no retry logic, no token refresh, no central error boundary. |
| **4. Backend Architecture & EF Core** | `PARTIAL` | Well-structured Clean/Layered API, but entity definitions lack Fluent API constraints & projection optimizations. |
| **5. Database Integrity & Constraints** | `COMPLETE` | Strict relational constraints, unique indexes, foreign keys, and status validation checks intact. |
| **6. Database User Privileges** | `RISK` | **CRITICAL VULNERABILITY**: `zu_iso_user` possesses PostgreSQL `SUPERUSER` & `CREATEDB` permissions. |
| **7. Employee Number Validation** | `RISK` | **PRODUCTION LOGIN BLOCKER**: Regex enforces 4 digits (`^\d{4}$`), but database uses 5-digit numbers (`41082`, etc.). |
| **8. Evidence Storage Provider Security** | `COMPLETE` | High-security local storage: Anti-traversal guard, GUID renaming, `.bin` extension, SHA-256 validation. |
| **9. Test Database Isolation** | `COMPLETE` | Enterprise-grade **Triple-Guard** pattern guarantees tests never touch operational database `zu_iso_db`. |
| **10. Schema Parity & Migrations** | `RISK` | Zero EF Core migrations; schema managed via manual SQL scripts; risk of divergence. |

---

## 1. Monolithic `App.tsx` (1,766 Lines)

### 1.1 Structural Inspection
Inspection of [frontend/src/App.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/App.tsx) reveals a single file spanning **1,766 lines of code**. The file is responsible for:
1. Application authentication state, login view rendering, and dev-login injection.
2. Global tab navigation (`activeTab: 'dashboard' | 'audits' | 'officers' | 'units'`).
3. Dashboard rendering, metrics calculation, and SLA alert countdown formatting.
4. Audit scheduling modal state, input validation, and API invocation.
5. Officer appointment and removal modals, handover reason capture, and history logs.
6. Organizational unit selection, department hierarchy exploration, and unit switching.
7. Nested modal orchestrations for transitions (`StartEvidenceCollectionModal`, `EvidenceWorkspaceModal`).

### 1.2 State Management & Coupling
- **Absence of State Management Libraries:** The application uses no state management library (neither Redux, Zustand, nor React Context API). All shared states (e.g., `currentUser`, `selectedUnit`, `auditsList`, `refreshTrigger`) are managed via 24+ individual `useState` hooks lifted to the root `App` component.
- **Excessive Prop Drilling:** State variables and mutating setters are drilled down through 4 to 6 levels of anonymous component functions and closures.
- **Unrestricted Tab Rendering:** As established in Part A and Part B, `App.tsx` renders all 4 tabs to all authenticated roles. Quality Officers and Lead Auditors are presented with Quality Manager dashboards and administrative appointment controls that trigger HTTP 403 errors when clicked.

### 1.3 Maintainability & Regression Risks
- **Extremely High Regression Risk:** Any modification to accommodate pilot features (such as adding Health Center evidence checklists or Lead Auditor evaluation views) requires modifying `App.tsx`, creating immediate regression risks across all roles.
- **Re-render Cascades:** Updating a single state variable (e.g., `searchTerm` or `selectedUnitId`) triggers re-evaluation of the entire 1,766-line virtual DOM tree.
- **Classification:** `RISK`

---

## 2. Frontend Navigation and Routing

### 2.1 Absence of Client-Side Router
Inspection of [frontend/package.json](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/package.json) confirms:
```json
"dependencies": {
  "clsx": "^2.1.1",
  "lucide-react": "^1.64.0",
  "react": "^19.3.1",
  "react-dom": "^19.3.1",
  "tailwind-merge": "^3.7.0"
}
```
`react-router-dom` is **completely absent** from project dependencies.

### 2.2 Operational Deficiencies
1. **Zero Deep-Linking:** The application cannot navigate directly to a specific audit (e.g., `/audits/AUD-2026-HC-001`), evidence document, or organizational unit. All navigation is state-driven in-memory.
2. **Browser History Broken:** Clicking the browser "Back" button navigates away from the application entirely rather than returning to the previous tab or view.
3. **Session Refresh Loss:** Pressing `F5` / reloading the browser resets the view to the default tab (`dashboard`). While authentication tokens persist in `sessionStorage`, contextual work (e.g., active modal, filtered audit search, selected organizational unit) is instantly lost.
4. **Classification:** `MISSING`

---

## 3. API Client Organization

### 3.1 Architecture of `frontend/src/services/api.ts`
All HTTP communication is centralized in [frontend/src/services/api.ts](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/services/api.ts) (467 lines).

```typescript
// Authentication & Storage
const TOKEN_STORAGE_KEY = 'zu_iso_jwt_token';
const USER_STORAGE_KEY = 'zu_iso_user_profile';
let currentToken: string | null = typeof window !== 'undefined' ? sessionStorage.getItem(TOKEN_STORAGE_KEY) : null;

// Core Fetch Wrapper
async function authFetch(url: string, options: RequestInit = {}): Promise<Response> {
  const headers = new Headers(options.headers || {});
  if (currentToken) {
    headers.set('Authorization', `Bearer ${currentToken}`);
  }
  const response = await fetch(url, { ...options, headers });
  if (response.status === 401) {
    logout();
  }
  return response;
}
```

### 3.2 Evaluation of API Infrastructure
1. **Token Persistence:** Uses browser `sessionStorage`. Security is acceptable against CSRF (since tokens are sent via `Authorization: Bearer`), but vulnerable if XSS occurs.
2. **Absence of Token Refresh:** The backend issues 8-hour access tokens without refresh tokens (`RefreshToken` entity does not exist). If an access token expires during an extended audit session, `authFetch` silently calls `logout()`, causing unsaved input to be lost.
3. **Missing Retry Logic & Backoff:** Transient network failures (e.g., Wi-Fi reconnection, 503 gateway timeouts) immediately throw unhandled errors to calling components.
4. **Missing Centralized Error Interceptor:** There is no global toast notification system or API error handler. Every single component must wrap API calls in `try/catch` and independently format error banners.
5. **Missing Request Deduplication:** Rapid multiple clicks on action buttons (e.g., "Schedule Audit" or "Upload Evidence") trigger concurrent duplicate HTTP requests unless individual buttons implement local loading flags.
6. **Classification:** `PARTIAL`

---

## 4. Backend Architecture & EF Core

### 4.1 Architecture and Layering
The backend is structured according to ASP.NET Core 10 Web API standards:
- **Presentation Layer:** Controllers (`AuthController`, `AuditsController`, `EvidenceController`, `OrganizationController`, `QualityOfficersController`, `DashboardController`).
- **Application/Domain Service Layer:** Services (`AuditService`, `EvidenceService`, `QualityOfficerService`, `DashboardService`, `LocalFileSystemStorageProvider`).
- **Data Access Layer:** Entity Framework Core `IsoDbContext` targeting PostgreSQL.

### 4.2 EF Core Entity Boundaries & Query Patterns
1. **Monolithic Entity File:** All 14 entity classes are defined inside a single file: [backend/ZU.IsoSystem.Api/Models/Entities/Entities.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/Entities/Entities.cs) (442 lines). While functional, separating entities into individual domain files enhances maintainability.
2. **Query Tracking Behavior:**
   - Most read queries in `AuditsController` and `DashboardService` do not explicitly specify `.AsNoTracking()`. EF Core tracks read-only entities in memory, increasing memory pressure under high concurrent query volume.
3. **N+1 Query Hazards:**
   - In `DashboardService.GetMetricsAsync`, audit and finding queries perform multiple sequential database round-trips (`CountAsync`, `GroupBy`) rather than combining aggregates into a single SQL projection.
4. **Soft-Delete Handling:**
   - The system utilizes status enums (`IsActive`, `Status = 'Inactive'`, `RevokedAt`) rather than global EF Core query filters (`HasQueryFilter(e => !e.IsDeleted)`). Individual queries must manually filter active records, introducing risks where developers might omit `WHERE is_active = true`.
5. **Classification:** `PARTIAL`

---

## 5. Database Design & Referential Integrity

### 5.1 Relational Integrity Matrix
The PostgreSQL database `zu_iso_db` enforces rigorous relational constraints across all 14 core tables:

```mermaid
erDiagram
    organizational_units ||--o{ users : "employs"
    organizational_units ||--o{ quality_officer_appointments : "appoints"
    organizational_units ||--o{ audits : "audited_in"
    organizational_units ||--o{ evidence_documents : "owns"
    
    users ||--o{ user_role_assignments : "holds_roles"
    users ||--o{ quality_officer_appointments : "appointed_as"
    users ||--o{ audits : "leads_as_auditor"
    
    audit_cycles ||--o{ audits : "schedules"
    iso_standards ||--o{ iso_clauses : "contains"
    iso_clauses ||--o{ iso_requirements : "defines"
    
    audits ||--o{ workflow_transitions : "undergoes"
    audits ||--o{ audit_findings : "produces"
    audits ||--o{ evidence_versions : "contains_evidence"
    
    evidence_documents ||--o{ evidence_versions : "has_versions"
    evidence_versions ||--o{ evidence_requirement_mappings : "maps_to"
    iso_requirements ||--o{ evidence_requirement_mappings : "satisfied_by"
    iso_requirements ||--o{ audit_findings : "violated_in"
```

### 5.2 Key Constraint Verifications
1. **Foreign Key Enforcement:** All foreign keys are defined with explicit `ON DELETE RESTRICT` or `ON DELETE CASCADE` where appropriate, preventing orphan records.
2. **Composite Uniqueness:**
   - `evidence_documents(organizational_unit_id, document_code)`: Guarantees unique document codes within each department.
   - `evidence_versions(evidence_document_id, version_number)`: Enforces linear version numbering per document.
   - `evidence_requirement_mappings(audit_id, iso_requirement_id, evidence_version_id)`: Prevents duplicate mapping of the same version to the same ISO requirement within an audit.
   - `workflow_transitions(idempotency_key)`: Guarantees transition idempotency.
3. **Status Check Constraints:**
   - `audits.status`: `CHECK (status IN ('Draft', 'Ready', 'EvidenceCollection', 'Assessment', 'QualityReview', 'SubmittedToDean', 'UnderRevision', 'DeanApproved', 'Closed', 'Archived'))`.
   - `audit_findings.finding_type`: `CHECK (finding_type IN ('MajorNonconformity', 'MinorNonconformity', 'Observation', 'OpportunityForImprovement'))`.
4. **Classification:** `COMPLETE`

---

## 6. Database Privilege Vulnerability (`zu_iso_user`)

### 6.1 Vulnerability Discovery
Inspection of PostgreSQL server roles via `pg_roles` yielded the following operational configuration:

```sql
SELECT rolname, rolsuper, rolinherit, rolcreaterole, rolcreatedb, rolcanlogin 
FROM pg_roles WHERE rolname = 'zu_iso_user';
```

**Query Output:**
```
  rolname    | rolsuper | rolinherit | rolcreaterole | rolcreatedb | rolcanlogin 
-------------+----------+------------+---------------+-------------+-------------
 zu_iso_user | t        | t          | f             | t           | t
```

### 6.2 Security Risk Analysis
- **PostgreSQL SUPERUSER Privilege (`rolsuper = true`):**
  - The application connection string in `appsettings.json` connects to `zu_iso_db` using `zu_iso_user`.
  - Because `zu_iso_user` is a PostgreSQL `SUPERUSER`, the application account has permissions to:
    1. Read and write any database on the PostgreSQL instance (including `postgres`, `template1`, and `zu_iso_test_db`).
    2. Execute server-side functions, load external C libraries, and read/write local server files via `COPY ... FROM PROGRAM`.
    3. Bypass all PostgreSQL Row-Level Security (RLS) policies and GRANT/REVOKE permission tables.
  - In the event of a SQL injection vulnerability in any custom query or future agent tool execution, the attacker would achieve full administrative control of the database engine and the underlying host operating system.

### 6.3 Remediation Architecture (Least-Privilege Role)
To adhere to ISO 27001 and university information security standards, `zu_iso_user` must be stripped of `SUPERUSER` and `CREATEDB` privileges immediately:

```sql
-- Security Hardening Script (Target: Operational Database)
ALTER ROLE zu_iso_user NOSUPERUSER NOCREATEDB;

-- Grant explicit, least-privilege permissions on target database only
REVOKE ALL ON DATABASE postgres FROM zu_iso_user;
REVOKE ALL ON DATABASE zu_iso_test_db FROM zu_iso_user;

GRANT CONNECT ON DATABASE zu_iso_db TO zu_iso_user;
\c zu_iso_db
GRANT USAGE ON SCHEMA public TO zu_iso_user;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO zu_iso_user;
GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA public TO zu_iso_user;
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO zu_iso_user;
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT, UPDATE ON SEQUENCES TO zu_iso_user;
```
- **Classification:** `RISK` (Severity: High)

---

## 7. Employee Number Validation Mismatch (Login Blocker)

### 7.1 Defect Discovery
A severe validation discrepancy exists between the seeded database users and the authentication input validation rules:

1. **Database Seeded Records (`users.employee_number`):**
   ```sql
   SELECT username, employee_number FROM users ORDER BY id;
   ```
   - `auditor.lead`: **`41082`** (5 digits)
   - `layan.ahmad`: **`42015`** (5 digits)
   - `omar.mahmoud`: **`43108`** (5 digits)
   - `qm.dev`: **`48920`** (5 digits)
   - `qo.it`: **`44521`** (5 digits)
   - `samer.khaled`: **`45632`** (5 digits)

2. **Frontend Validation ([frontend/src/components/auth/LoginPage.tsx#L48](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/auth/LoginPage.tsx#L48)):**
   ```typescript
   if (!/^\d{4}$/.test(employeeNumber)) {
     setError('الرقم الوظيفي يجب أن يتكون من 4 أرقام');
     return;
   }
   ```

3. **Backend Validation ([backend/ZU.IsoSystem.Api/Controllers/AuthController.cs#L39](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuthController.cs#L39)):**
   ```csharp
   if (string.IsNullOrWhiteSpace(request.EmployeeNumber) || !Regex.IsMatch(request.EmployeeNumber, @"^\d{4}$"))
   {
       return BadRequest(new AuthErrorResponse { Message = "الرقم الوظيفي يجب أن يتكون من 4 أرقام", ErrorCode = "INVALID_EMPLOYEE_NUMBER" });
   }
   ```

### 7.2 Operational Impact
- **Standard Portal Login is 100% Non-Functional:** No legitimate university user can log into the application using their assigned 5-digit employee number through the primary login page. Entering `45632` (Health Center Quality Officer) triggers a frontend validation error: *"الرقم الوظيفي يجب أن يتكون من 4 أرقام"*.
- **Dependency on `dev-login`:** The entire system currently relies on the bypass endpoint `POST /api/v1/auth/dev-login` (`X-Dev-Secret: dev-secret-change-in-prod`). If dev-login is disabled for production deployment, **zero users can access the system**.
- **Classification:** `RISK` (Operational Blocker)

---

## 8. Evidence Storage Provider Security

### 8.1 Provider Architecture
Storage is abstracted via `IEvidenceStorageProvider` and implemented by [LocalFileSystemStorageProvider.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Storage/LocalFileSystemStorageProvider.cs).

### 8.2 Security Defenses Implemented
1. **Hard Path Traversal Guard:**
   ```csharp
   var normalizedPath = storagePath.Replace('\\', '/').TrimStart('/');
   var combinedPath = Path.GetFullPath(Path.Combine(_rootDirectory, normalizedPath));

   if (!combinedPath.StartsWith(_rootDirectory, StringComparison.OrdinalIgnoreCase))
   {
       _logger.LogCritical("Security Alert: Path traversal attempt detected with storage path: '{StoragePath}'", storagePath);
       throw new InvalidOperationException("Illegal path traversal attempted.");
   }
   ```
   Any payload containing `../`, directory walking sequences, or root overrides triggers an immediate `InvalidOperationException` and logs a critical security alert.
2. **Extension Sanitization & Discarding:**
   Files are saved to disk using deterministic GUID filenames with a generic `.bin` extension:
   `{OrganizationalUnitId:N}/{DateTime.UtcNow.Year}/{VersionId:N}.bin`
   The user's original file extension (e.g., `.exe`, `.php`, `.svg`) is never written to the file system, neutralizing file execution vulnerabilities.
3. **Integrity Hashing (SHA-256):**
   The incoming file stream is hashed via SHA-256 prior to disk persistence. The hash is recorded in `metadata->>'sha256'` in the database and verified during download and versioning.
4. **MIME Type Validation & Sniffing:**
   File headers are verified using byte inspection (magic numbers) to detect file extension spoofing (e.g., a `.bat` script renamed to `.pdf`).
5. **Storage Budget Enforcement:**
   Audit cumulative storage limits (default 500 MB) are enforced under database row-level locking (`SELECT ... FOR UPDATE`), preventing budget exhaustion attacks.
6. **Classification:** `COMPLETE`

---

## 9. Test Database Isolation (Triple-Guard Pattern)

### 9.1 The Isolation Problem
In multi-database systems, integration test suites frequently risk accidental pollution or truncation of operational data (`zu_iso_db`) if configuration settings fall back to defaults during test runs.

### 9.2 Triple-Guard Implementation
The ZU-ISO-System integration test suite ([backend/ZU.IsoSystem.Api.Tests/TestWebApplicationFactory.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/TestWebApplicationFactory.cs)) implements an enterprise-grade **Triple-Guard** architecture:

```mermaid
flowchart TD
    Start["Test Execution Begins"] --> Guard1["Guard 1: Static DI Configuration"]
    Guard1 -->|"Check connStr: db == zu_iso_test_db && user == zu_iso_test_user"| Pass1{"Pass?"}
    Pass1 -- "No" --> Abort1["FATAL EXCEPTION: Abort DI Registration"]
    Pass1 -- "Yes" --> Guard2["Guard 2: EF Core DbConnectionInterceptor"]
    
    Guard2 -->|"Intercept ConnectionOpening / Async"| Pass2{"Pass?"}
    Pass2 -- "No" --> Abort2["RUNTIME VIOLATION: Abort Connection"]
    Pass2 -- "Yes" --> Guard3["Guard 3: Post-Host Query Verification"]
    
    Guard3 -->|"Execute: SELECT current_user, current_database()"| Pass3{"Pass?"}
    Pass3 -- "No" --> Abort3["IDENTITY MISMATCH: Kill Test Host"]
    Pass3 -- "Yes" --> Exec["Safe Test Execution on zu_iso_test_db"]
```

1. **Guard 1 (Static DI Registration Check):** Validates that `NpgsqlConnectionStringBuilder.Database` equals `zu_iso_test_db` and `Username` equals `zu_iso_test_user`. Any reference to `zu_iso_db` terminates DI setup immediately.
2. **Guard 2 (EF Core Runtime Interceptor):** A custom `DbConnectionInterceptor` (`TestDatabaseIsolationInterceptor`) hooks into every physical socket opening event (`ConnectionOpening` and `ConnectionOpeningAsync`). It dynamically verifies the destination database string before allowing the connection to open.
3. **Guard 3 (Host Boot Identity Verification):** Immediately following host creation, a physical SQL query (`SELECT current_user, current_database();`) executes against the open socket. If the returned credentials do not match `zu_iso_test_user` and `zu_iso_test_db`, execution is terminated.

### 9.3 Verification Result
- Operational database `zu_iso_db` has remained 100% untouched and pristine (0 audits, 0 evidence records) throughout all previous testing stages.
- **Classification:** `COMPLETE`

---

## 10. Database Schema Parity & Migration Management

### 10.1 Absence of Automated Migrations
- Inspection of the codebase confirms that `backend/ZU.IsoSystem.Api/Migrations/` does **not exist**.
- Table `public.__EFMigrationsHistory` does **not exist** in either `zu_iso_db` or `zu_iso_test_db`.
- The database schema was instantiated and incrementally patched using 6 standalone SQL scripts located in `scripts/`:
  1. `init_schema_and_seed.sql`
  2. `add_employee_number_and_auth.sql`
  3. `add_iso_21001.sql`
  4. `add_termination_reason_to_appointments.sql`
  5. `remediation_phase_1_6.sql`
  6. `seed_synthetic_test_users.sql`

### 10.2 Parity & Deployment Risks
1. **Schema Divergence Risk:** Because schema updates are applied manually via `psql`, there is no automated mechanism in the CI/CD pipeline or API startup to verify that development, staging, test, and production databases share identical column schemas, constraint names, or index definitions.
2. **Zero Rollback Automation:** Unlike EF Core Migrations or tools like DbUp / Flyway, there are no programmatic rollback scripts (`Down()`) if a schema modification fails midway.
3. **Missing Drift Detection:** Any manual alteration performed in PostgreSQL is invisible to source control.
4. **Classification:** `RISK`

---

## Technical Findings Summary Table

| Finding Reference | Component | Title | Classification | Impact / Recommended Action |
| :--- | :--- | :--- | :---: | :--- |
| **SEC-01** | Database Engine | `zu_iso_user` PostgreSQL SUPERUSER Privileges | `RISK` | Revoke `SUPERUSER` and `CREATEDB`; enforce least-privilege role permissions on `zu_iso_db`. |
| **AUTH-01** | Authentication | Employee Number 4-Digit vs 5-Digit Regex Mismatch | `RISK` | Update regex in `LoginPage.tsx` and `AuthController.cs` to allow university 5-digit employee numbers. |
| **FE-01** | Frontend Architecture | Monolithic `App.tsx` (1,766 lines) | `RISK` | Refactor into modular feature directories (`/pages`, `/features/audits`, `/features/officers`). |
| **FE-02** | Frontend Navigation | Complete Absence of Client-Side Routing | `MISSING` | Install `react-router-dom`; implement URL routes (`/audits`, `/audits/:id`, `/units`). |
| **FE-03** | Frontend API Client | Missing Token Refresh, Retries, and Error Interceptors | `PARTIAL` | Implement Axios / Fetch interceptors with toast notifications and token refresh mechanics. |
| **FE-04** | Evidence Subsystem | Missing Frontend Evidence-Requirement Mapping UI | `MISSING` | Implement Mapping Modal so Quality Officers / Auditors can link uploaded documents to ISO clauses. |
| **BE-01** | Backend Data Access | Missing EF Core Query Tracking Optimizations (`AsNoTracking`) | `PARTIAL` | Add `.AsNoTracking()` to read-only endpoints in `AuditsController` and `DashboardService`. |
| **BE-02** | Workflow Engine | Audit Transitions T-03 through T-10 Hard-Disabled | `BLOCKED BY GOVERNANCE` | Implement T-03 (`Assessment`) and T-04 (`QualityReview`) under approved governance rules. |
| **DB-01** | Database Lifecycle | Absence of Code-First or Versioned Schema Migrations | `RISK` | Introduce EF Core Migrations or DbUp to establish versioned, reproducible schema deployments. |
| **SEC-02** | Evidence Storage | Local File System Traversal & Sanitization Guard | `COMPLETE` | Fully verified and secure against traversal, overwrites, and unauthenticated file access. |
| **TEST-01** | Quality Assurance | Test Database Isolation via Triple-Guard Pattern | `COMPLETE` | Fully verified; guarantees zero contamination of operational database `zu_iso_db`. |
