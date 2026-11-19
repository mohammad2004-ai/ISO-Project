# Release Custody Gate — Production Runtime Deployment Bundle Contents

**Principle:** The production server receives ONLY compiled application runtime binaries, static SPA assets, production configuration templates, and the seed-free DBA migration package. **Development seed scripts (`scripts/`), unit/integration test projects (`backend/ZU.IsoSystem.Api.Tests/`), Playwright (`e2e/`), adversarial test SQL (`database/scripts/`), and `secrete/` are strictly omitted.**

---

## 1. Backend API Application Artifact (`api/` — `26` files)

From `dotnet publish backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj -c Release`:
- Compiled host & dependencies: `ZU.IsoSystem.Api.dll`, `ZU.IsoSystem.Api.exe`, `ZU.IsoSystem.Api.pdb`, `ZU.IsoSystem.Api.deps.json`, `ZU.IsoSystem.Api.runtimeconfig.json`, `ZU.IsoSystem.Api.staticwebassets.endpoints.json`, `web.config`, and `16` runtime `.dll` dependencies (`Microsoft.EntityFrameworkCore.*`, `Npgsql.*`, `Microsoft.AspNetCore.*`, `Microsoft.IdentityModel.*`, `Microsoft.Bcl.Cryptography.dll`, `System.IdentityModel.Tokens.Jwt.dll`, `Microsoft.OpenApi.dll`).
- Base/Production config templates (`appsettings.json`, `appsettings.Production.json`).  
  *(Remove or ignore `appsettings.Development.json` outside dev/staging; ASP.NET Core ignores it when `ASPNETCORE_ENVIRONMENT=Production`, and operators should still delete `appsettings.Development.json` from production deploy directories if organization policy requires zero dev artifacts on prod hosts).*
- Required runtime writable directories (provisioned externally outside install binaries):
  - `EvidenceSettings:EvidenceRootPath` (default `storage/evidence`)
  - `V1WorkspaceSettings:StorageRootPath` (default `App_Data/v1_workspace`)

---

## 2. Frontend Static Web Bundle (`web/` — `4` files)

From `frontend/dist/`:
- `index.html` (`981` bytes)
- `assets/index-C9EBPxUK.js` (`655,266` bytes)
- `assets/index-DUOf0c4F.css` (`64,778` bytes)
- `favicon.svg` (`9,522` bytes)

Served via University reverse proxy / web server (`Nginx` / `IIS` / `Apache`) with SPA fallback to `index.html` and `/api/` reverse-proxied over loopback/private link to the Kestrel API host.

---

## 3. Production Database Execution Package (`dba-package/` — `22` SQL files)

Executed strictly on PostgreSQL `18.x` by DBA against `zu_iso_db` in exact sequence:
- **Seed-free Production DDL & Guards (`database/production/`, `7` files):**
  `01_PRODUCTION_BASE_SCHEMA_DDL.sql`, `02_PRODUCTION_BASELINE_GRANTS.sql`, `V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS_PRODUCTION.sql`, `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION_PRODUCTION.sql`, `V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS_PRODUCTION.sql`, `V14_1_NON_CAP_EVIDENCE_AND_HISTORY_ROLLBACK_PRODUCTION.sql` *(emergency pre-cutover rollback)*, `03_PRODUCTION_POST_MIGRATION_GRANTS_AND_VERIFY.sql`.
- **Canonical Migration Chain Executed Around `V14.1` (`database/migrations/`, `15` files needed if carrying upgrade/rollback pairs):**
  `V14_1_DBA_CLUSTER_ROLE_PROVISIONING.sql`, `PRE_A12_*` (up+rollback), `TASK_02_A12_*` (up+rollback), `V14_CAP_STAGE_AB_*` (up+rollback), `DEV04_*` (up+rollback), `DEV06_*` (up+rollback), `DEV07_*` (up+rollback), `DEV08_*` (up+rollback), `DEV09_*` (up+rollback), `DEV09_1_*` (up+rollback).

---

## 4. Explicitly Excluded From Production Runtime Bundle

- `scripts/*.sql`, `scripts/*.sh` (contains synthetic `ZuIso@2026!` test accounts and `DROP TABLE` dev resets — NEVER ship to prod servers)
- `backend/ZU.IsoSystem.Api.Tests/` (`29` test files)
- `e2e/` (`12` Playwright test files)
- `database/scripts/adversarial/` (`4` lexical-scanner regression fixtures)
- `secrete/`, `scratch/`, `database/backups/`, `/diag*.txt`, root task reports & PDF

