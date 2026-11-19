# ZU-ISO-System — Production Deployment Runbook (DEV-10)

**Target Stack:** PostgreSQL 18+ | .NET 10 Kestrel behind TLS Reverse Proxy | Static React/Vite Bundle  
**Operating Rule:** Never deploy directly from an uncommitted developer workstation state or test-seeded database.

---

## 1. Pre-Cutover Checklist (Go / No-Go Gates)

- [ ] Release commit and immutable tag created per `RELEASE_CANDIDATE_SOURCE_MANIFEST.md` (excluding `secrete/`, `scratch/`, `database/backups/`, `diag*.txt`).
- [ ] Hosting prerequisites in `PRODUCTION_SECURITY_CONFIGURATION.md` satisfied (same-origin HTTPS reverse proxy or updated CORS policy, `AllowedHosts` set, high-entropy secrets provisioned).
- [ ] DBA review & authorized DB-name parameterization completed for V14.1 `zu_iso_test_db` guards if target DB is `zu_iso_db`.
- [ ] Pre-cutover PostgreSQL baseline backup taken (`pg_dump -Fc` + WAL/filesystem snapshot).
- [ ] Persistent storage directories provisioned outside app binary path with backup schedules (`EvidenceRootPath`, `V1WorkspaceSettings:StorageRootPath`).

---

## 2. Phase 1 — Database Provisioning & Schema Initialization

1. Provision PostgreSQL 18+ cluster with TLS enabled (`ssl = on`) and `scram-sha-256` authentication.
2. Create cluster roles (`postgres` superuser context):
   - Application role (`zu_iso_user`, least privilege, `NOINHERIT`).
   - Scanner login role (`<univ_scanner_login>`, separate password, `INHERIT`).
3. Execute `database/migrations/V14_1_DBA_CLUSTER_ROLE_PROVISIONING.sql` on `postgres`, then grant `zu_iso_scanner_service` to `<univ_scanner_login>`.
4. Create database `zu_iso_db` owned by DBA admin (or scoped owner) and execute base DDL + `scripts/remediation_phase_1_6.sql` + employee-number DDL + `add_termination_reason_to_appointments.sql` (without test seeds).
5. Execute all 12 sequential scripts in Step C of `CANONICAL_MIGRATION_CHAIN_AND_DATABASE_RUNBOOK.md` using `psql -v ON_ERROR_STOP=1`.
6. Apply runtime grants + `trusted_security_scanner_identities` entry + seed real university `organizational_units` (`HEALTH_CENTER`, etc.), real Quality Manager user, and approved institutional cycle record (`2026/2027`).

---

## 3. Phase 2 — Build Release Artifacts (Clean Checkout)

```powershell
# Backend (.NET 10 Release publish)
dotnet publish backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj -c Release -o /opt/zu-iso/api --nologo

# Frontend (Static SPA production bundle)
npm --prefix frontend ci
npm --prefix frontend run build
# Deploy frontend/dist/* to static root (e.g., /var/www/zu-iso/)
```

Verify zero development config overrides (`appsettings.Local.json`, `.env`) exist inside `/opt/zu-iso/api` or `/var/www/zu-iso/`.

---

## 4. Phase 3 — Configure Reverse Proxy & Backend Service

1. Configure ASP.NET Core environment variables on the Kestrel host:
   - `ASPNETCORE_ENVIRONMENT=Production`
   - `ASPNETCORE_URLS=http://127.0.0.1:5000`
   - `ISO_DATABASE_CONNECTION_STRING=...;Ssl Mode=Require`
   - `ISO_SCANNER_DATABASE_CONNECTION_STRING=...;Ssl Mode=Require`
   - `JwtSettings__SecretKey=<256-bit random secret>`
   - `AllowedHosts=<university-domain>`
   - `EvidenceSettings__EvidenceRootPath=/var/lib/zu-iso/evidence`
   - `V1WorkspaceSettings__StorageRootPath=/var/lib/zu-iso/v1_workspace`
   - `InstitutionalAuthorization__ActiveAcademicCycle=2026/2027`
   - `AiServiceSettings__Enabled=false` (unless approved AI sidecar is deployed)
2. Configure TLS Reverse Proxy (Nginx / IIS) serving static `/var/www/zu-iso/` on `/` and proxying `/api/` to `http://127.0.0.1:5000`:
   - Enforce HTTPS redirect + HSTS at proxy.
   - Set proxy body-size limit `>= 25M` (must accommodate `15 MB` `MaxFileSizeBytes` evidence uploads + multipart overhead).
   - Restrict `/api/v1/health` to internal monitoring IPs (prevents external error detail exposure if DB degrades).

---

## 5. Phase 4 — Post-Deploy Smoke Verification

1. **Health JSON Check (Internal):** Verify `GET /api/v1/health` returns `status == "Healthy"` and `database == "Connected"` (do **not** rely solely on HTTP `200`, because Degraded also returns `200`).
2. **Fail-Closed Scanner Endpoint:** Verify `POST /api/v1/evidence/versions/<random-guid>/security-scan` with valid JSON DTO returns HTTP `403` `EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED` / `PENDING_UNIVERSITY_INTEGRATION_CONTRACT`.
3. **Authentication & RBAC:** Sign in as Quality Manager -> verify persistent reload & logout; verify unauthorized login returns `401`.
4. **Governance & Pilot Scope:** Confirm `HEALTH_CENTER` operational workspace loads, non-pilot units remain read-only, and Standards Catalog shows `ISO 21001:2025` with `0` unratified fabricated clauses.
5. **Storage Persistence:** Restart Kestrel service and confirm database records and uploaded workspace files remain accessible.

