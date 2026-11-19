# DEV-10.1 — Final Release Candidate Verdict

**System:** ZU-ISO-System (`V1` — Health Center Internal Audit Pilot, Zarqa University)  
**Phase Completed:** `DEV-10.1 — Release Blocking Defect Remediation & Production Hardening`  
**Date:** `2026-11-14`  
**Base Git Reference Inspected:** Branch `main`, commit `ab426c2cd1a368417f5838d8e9f8b994dea39b83` (working tree uncommitted; curated archive tree SHA verified at `aa30d556aae68154ec4e87bd70f32b5df5e7e8de` across `382` files)

---

## 1. Multi-Dimensional Readiness Assessment

In strict compliance with release-engineering separation between software quality and institutional prerequisites:

| Dimension | Status | Concise Evidence Summary |
|---|---|---|
| **1. Software Engineering Readiness** | **READY** | **`.NET`:** `495 / 495` unique tests passed (`337` offline + `155` PG main + `3` V14.1 scanner PG, `0` failed, `0` skipped, `0` TRX overlap, matching `--list-tests = 495`). **Frontend:** `oxlint` `0` errors (`30` pre-existing warnings), Vitest `63 / 63` passed, `tsc -b && vite build` clean. **Browser E2E:** `13 / 13` Playwright tests passed against live `.NET` API (`127.0.0.1:5299`), Vite (`127.0.0.1:5174`), and PG `18.6` (`127.0.0.1:55442`), including fresh API restart persistence (`tests/05-restart-persistence.spec.ts`). **Build:** Clean isolated archive `dotnet build -c Release` (`0` warnings, `0` errors) and `dotnet publish -c Release` (`26` files). |
| **2. Production Configuration Readiness** | **HARDENED & VERIFIED** | `appsettings.Production.json` and `HostingSecuritySettings.cs` enforce strict `AllowedHosts` (`iso.zu.edu.jo`), fail-closed `CorsSettings` (rejecting `"*"` outside Dev), strict `KnownProxies`/`KnownNetworks` `UseForwardedHeaders()` (`XForwardedFor \| XForwardedProto` only), HSTS (`365d; includeSubDomains`), explicit `308` HTTPS redirection (`HttpsPort = 443`), `RequireHttpsMetadata = !IsDevelopment()`, public sanitized `/api/v1/health/live` & `/api/v1/health/ready` (`200`/`503`), QM-only `/api/v1/health/details`, and `AiServiceSettings.Enabled = false` / `BaseUrl = ""` by default. |
| **3. Database Migration Readiness** | **VERIFIED ON ISOLATED PG 18.6** | Clean seed-free `database/production/` package (`01`..`03` + `V14_1_*_PRODUCTION.sql`) verified end-to-end on isolated PG `18.6` (`55442`) yielding `46` base tables, `0` seeded users, `13/31/36` official checklist, and active `'2026/2027'` cycle, with negative fail-closed checks passing and `DEV-09.1` rollback + idempotent re-application proven live. |
| **4. Git Packaging & Institutional Cutover Readiness** | **PREREQUISITES REMAIN** | Although `.gitignore` is hardened and curated source archives build cleanly with zero runtime secrets, an authorized university Git commit/immutable tag has not yet been finalized, and university-owned operational prerequisites remain external to software delivery. |

---

## 2. Documented Release Prerequisites Before Production Cutover

Software hardening and reproducible packaging from **DEV-10.1** are complete. Controlled university production cutover remains gated on these documented institutional and release-custody actions:

1. **Authorized Git Commit & Immutable Release Tag:** Release custodian must commit the curated source/DDL/doc working tree (keeping `secrete/`, `scratch/`, `database/backups/`, and local diagnostics excluded via `.gitignore`), tag the exact release commit, and exclude dev-only `scripts/` and test projects from production deployment bundles.
2. **Institutional Database Initialization (`zu_iso_db`):** University DBA must provision `zu_iso_db`, `zu_iso_user`, and `zu_iso_scanner_worker` with institutional secrets on PG `18.x`, execute the `15`-step `database/production/` + `database/migrations/` chain + `03_PRODUCTION_POST_MIGRATION_GRANTS_AND_VERIFY.sql`, and inject real organizational units/named Quality Manager & Quality Officer accounts (no test accounts).
3. **External Host Secrets & Reverse Proxy Alignment:** Inject production `JWT_SECRET_KEY` (>= 32 chars), `ISO_DATABASE_CONNECTION_STRING`, `ISO_SCANNER_DATABASE_CONNECTION_STRING`, exact `CorsSettings:AllowedOrigins`, `AllowedHosts`, and reverse proxy `KnownProxies`/`KnownNetworks` in environment/secret store.
4. **External University Security Scanner Contract (`PENDING_UNIVERSITY_INTEGRATION_CONTRACT`):** Production evidence scan uploads remain fail-closed (`403 EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED`) until the university deploys its authoritative scanning service + dedicated `UniversityScannerAuth` authentication contract.
5. **Signed `2026/2027` Health Center Audit Authorization Decree:** Formal audit closure (`AuthorizedByReference` via `QmAttestedWithSupportingDocument`) requires issuance and external archival of an authentic `2026/2027` Zarqa University authorization decree (`SourceDocumentId`), optional SHA-256 checksum metadata, and Quality Manager attestation.

---

## 3. Final DEV-10.1 Release Candidate Verdict

**`CONDITIONALLY APPROVED — DOCUMENTED RELEASE PREREQUISITES REMAIN`**

All engineering, security-configuration, database-packaging, documentation-reconciliation, and regression-testing release blockers identified during **DEV-10** are closed and verified on isolated infrastructure (`495/495` .NET, `63/63` Vitest, `13/13` Playwright E2E, `15`-step clean PG `18.6` production DDL verification, clean isolated build/publish). Production cutover is authorized solely once the five documented institutional & Git release-custody prerequisites in Section 2 are completed by Zarqa University / release custodians.

