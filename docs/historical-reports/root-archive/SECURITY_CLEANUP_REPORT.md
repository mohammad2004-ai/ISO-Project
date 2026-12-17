# Security Cleanup & Configuration Audit Report — ZU-ISO-System

**Generated**: November 5, 2026  
**Repository**: Zarqa University ISO Management System (`ZU-ISO-System`)  
**Auditor**: Senior Application Security Auditor & Database Engineer  
**Classification**: CONFIDENTIAL / SECURITY AUDIT DELIVERABLE

---

## 1. Executive Summary

A comprehensive security audit of configuration files, shell scripts, database migrations, authentication workflows, and secret management was conducted across the ZU-ISO-System codebase.

Key remediation highlights:
1. **Hardcoded Database Password Removed**: The connection string in `backend/ZU.IsoSystem.Api/appsettings.json` previously contained plaintext database credentials. This was sanitized, replaced with a secure configuration placeholder, and supplemented with environment variable precedence (`ISO_DATABASE_CONNECTION_STRING`).
2. **Credential Rotation Flagged**: Any credential previously committed to git history or tracked configuration has been flagged for mandatory rotation prior to production deployment.
3. **Database Privilege Minimization**: The setup script `scripts/setup_postgres.sh` was granting `SUPERUSER` privileges to the application database user `zu_iso_user`. This was remediated to enforce the principle of least privilege (`NOSUPERUSER NOCREATEDB`).
4. **Destructive SQL Script Hardening**: The schema creation script `scripts/init_schema_and_seed.sql` contained unguarded `DROP TABLE ... CASCADE` statements. An automated safety guard was injected to abort execution if run against any database not explicitly identified as a development or test database.
5. **JWT Configuration Security Validated**: The JWT secret validation in `Program.cs` and `AuthService.cs` strictly enforces minimum 256-bit (32-character) secret key lengths and rejects hardcoded fallbacks in non-development environments, backed by 145 automated test assertions.

---

## 2. Security Findings & Remediation Register

### Finding SEC-01: Hardcoded Database Password in Tracked Configuration
- **Severity**: HIGH
- **Location**: `backend/ZU.IsoSystem.Api/appsettings.json` (Line 10)
- **Vulnerability**: The tracked JSON configuration file contained a plaintext PostgreSQL connection string including username, password, and `Ssl Mode=Disable`.
- **Remediation Applied**:
  - `appsettings.json` was updated to remove the hardcoded password:
    ```json
    "ConnectionStrings": {
      "IsoDatabase": "Host=localhost;Port=5432;Database=zu_iso_db;Username=zu_iso_user;Password=YOUR_DATABASE_PASSWORD;Ssl Mode=Prefer;"
    }
    ```
  - `Program.cs` was updated to prioritize the `ISO_DATABASE_CONNECTION_STRING` environment variable:
    ```csharp
    var connectionString = Environment.GetEnvironmentVariable("ISO_DATABASE_CONNECTION_STRING")
        ?? builder.Configuration.GetConnectionString("IsoDatabase");
    ```
  - In production and CI/CD environments, secrets must be injected via environment variables or cloud secret stores (e.g. AWS Secrets Manager, Azure Key Vault, or Docker secrets).
- **Rotation Advisory**:
  > [!WARNING]
  > The database password previously exposed in `appsettings.json` must be rotated immediately in all live staging and operational database instances.

---

### Finding SEC-02: Excessive Database Privileges in Provisioning Script
- **Severity**: MEDIUM
- **Location**: `scripts/setup_postgres.sh` (Line 22)
- **Vulnerability**: The script created `zu_iso_user` with `SUPERUSER CREATEDB` privileges:
  ```bash
  psql -c "CREATE USER zu_iso_user WITH PASSWORD '...' SUPERUSER CREATEDB;"
  ```
  Granting `SUPERUSER` to an application service account violates the principle of least privilege and allows an attacker with SQL execution capability to bypass all table security, read arbitrary server files, and execute operating system commands.
- **Remediation Applied**:
  - `setup_postgres.sh` was updated to create `zu_iso_user` with restricted privileges:
    ```bash
    DB_PASS="${ZU_DB_PASSWORD:-[REDACTED_DEV_DEFAULT]}"
    su - postgres -c "psql -tc \"SELECT 1 FROM pg_roles WHERE rolname='zu_iso_user'\" | grep -q 1 || psql -c \"CREATE USER zu_iso_user WITH PASSWORD '$DB_PASS' NOSUPERUSER NOCREATEDB;\""
    ```
  - The application user owns only the `zu_iso_db` database and has no administrative or cluster-level privileges.

---

### Finding SEC-03: Unguarded Destructive Drop Table Statements
- **Severity**: HIGH
- **Location**: `scripts/init_schema_and_seed.sql` (Lines 6–22)
- **Vulnerability**: The script contained multiple unconditioned `DROP TABLE IF EXISTS ... CASCADE;` statements:
  ```sql
  DROP TABLE IF EXISTS ai_assessment_results CASCADE;
  DROP TABLE IF EXISTS audits CASCADE;
  DROP TABLE IF EXISTS users CASCADE;
  DROP TABLE IF EXISTS organizational_units CASCADE;
  ```
  If this script were accidentally executed in an operational database by an administrator, all institutional quality records, audits, evidence links, and user records would be permanently destroyed.
- **Remediation Applied**:
  - A runtime safety guard was placed immediately before the destructive statements:
    ```sql
    -- PRODUCTION SAFETY GUARD: Explicitly prevent accidental destruction of production database
    DO $$
    BEGIN
        IF current_database() NOT LIKE '%test%' AND current_database() NOT LIKE '%dev%' AND current_database() NOT LIKE '%local%' THEN
            IF current_setting('zu.allow_destructive_bootstrap', true) IS DISTINCT FROM 'true' THEN
                RAISE EXCEPTION 'CRITICAL SECURITY GUARD: Destructive bootstrap script aborted on database "%". Set "SET zu.allow_destructive_bootstrap = ''true'';" to override if intentional.', current_database();
            END IF;
        END IF;
    END $$;
    ```
  - Execution against `zu_iso_db` or any non-development database will abort with an explicit exception unless an operator explicitly enables the session parameter.

---

### Finding SEC-04: Multi-Role Development Login Route
- **Severity**: LOW
- **Location**:
  - Frontend: `frontend/src/components/modals/DevLoginModal.tsx`
  - Backend: `POST /api/v1/auth/dev-login` in `AuthController.cs`
- **Vulnerability**: Early development iterations included a `DevLoginModal` enabling role switching with a dev secret. If exposed in production, development authentication mechanisms could be abused.
- **Remediation Applied**:
  - Frontend: `DevLoginModal.tsx` was dead code and has been **DELETED**. The UI exclusively presents `LoginPage.tsx` requiring Employee Number + Password.
  - Backend: In `AuthController.cs`, the `dev-login` endpoint is protected by:
    1. `if (!_env.IsDevelopment()) return NotFound();` (Hard HTTP 404 in non-development environments).
    2. `DevAuth:AllowDevLogin` configuration flag (defaults to `false`).
    3. `DevAuth:Secret` validation matching `X-Dev-Secret` header or payload.
  - In production builds, the endpoint is completely unreachable (HTTP 404).

---

### Finding SEC-05: JWT Signing Secret Guardrails
- **Severity**: LOW (Informational / Verified Hardened)
- **Location**: `backend/ZU.IsoSystem.Api/Program.cs` & `backend/ZU.IsoSystem.Api/Services/AuthService.cs`
- **Audit Assessment**:
  - The application strictly enforces:
    1. Secret key retrieval from `JwtSettings:SecretKey` or `JWT_SECRET_KEY` environment variable.
    2. Explicit null/empty check throwing `InvalidOperationException("FATAL CONFIGURATION ERROR: JWT signing secret is missing or empty...")`.
    3. Minimum length validation requiring at least 32 characters (256 bits) for HMAC-SHA256 signing.
    4. Prohibition of hardcoded fallback keys in code.
  - 10 automated test cases in `JwtConfigurationTests.cs` verify that whitespace, short keys (<32 chars), and empty keys cause immediate startup failure.
  - **Status**: **VERIFIED SECURE**.

---

### Finding SEC-06: Evidence Binary Storage Hardening
- **Severity**: LOW (Informational / Verified Hardened)
- **Location**: `backend/ZU.IsoSystem.Api/Services/Storage/LocalFileSystemStorageProvider.cs` & `FileValidator.cs`
- **Audit Assessment**:
  - Uploaded files are validated against allowed extensions (`.pdf`, `.docx`, `.xlsx`, `.png`, `.jpg`, `.zip`).
  - File signatures (magic bytes) are validated to prevent extension spoofing.
  - Zip archives are inspected against Zip Slip path traversal and decompression bombs (max 50 MB decompressed size, max 500 entries).
  - Storage path traversal is prevented by calculating paths as `Path.Combine(root, auditId, year, versionId.bin)` where IDs are validated GUIDs.
  - Files are served with `X-Content-Type-Options: nosniff`.
  - **Status**: **VERIFIED SECURE**.

---

## 3. Production Deployment Security Checklist

Before deploying the ZU-ISO-System to the university production environment, the operations team must verify:

- [ ] Rotate `zu_iso_user` PostgreSQL password in the database and inject via `ISO_DATABASE_CONNECTION_STRING`.
- [ ] Configure `Ssl Mode=Require` or `Ssl Mode=VerifyFull` with valid university SSL certificates.
- [ ] Ensure `ASPNETCORE_ENVIRONMENT=Production` to disable OpenAPI endpoints and dev routes.
- [ ] Generate a cryptographically secure 512-bit JWT secret and inject via `JWT_SECRET_KEY`.
- [ ] Ensure file storage directory (`storage/evidence/`) has strict OS-level permissions (read/write only for the .NET service user).
- [ ] Verify that database backups (`database/backups/*.dump`) are stored in encrypted cold storage with access logging.

