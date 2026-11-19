# Release Final Preflight — Final Release Custody Decision

**System:** `ZU-ISO-System V1.0.0-RC2` (`HEALTH_CENTER` Pilot / Zarqa University)  
**Phase:** `RELEASE FINAL PREFLIGHT (Post Release Custody Gate)`  
**Date:** `2026-11-14`  
**Current `HEAD`:** `ab426c2cd1a368417f5838d8e9f8b994dea39b83` (`0` Git mutations executed)

---

## 1. Preflight Closure Status

All local engineering, packaging, and fail-closed startup items targeted by **RELEASE FINAL PREFLIGHT** are resolved and verified:
1. **Development Config Excluded From Production Publish:** Updated `backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj` (`CopyToPublishDirectory="Never"` on `appsettings.Development.json`). Clean Release publish from isolated `git archive` emits `25` files containing `appsettings.json` and `appsettings.Production.json` with `appsettings.Development.json` excluded (`False`), while local/test `bin/` retains it (`True`).
2. **Production DB Connection Fail-Closed Enforced:** Updated `backend/ZU.IsoSystem.Api/Program.cs` so any non-`Development` startup rejects missing/empty credentials, rejects `YOUR_DATABASE_PASSWORD`, and rejects `SslMode.Disable` / `Allow` / `Prefer`, accepting strictly `SslMode.Require`, `VerifyCA`, or `VerifyFull` (`5/5` cases verified via `Dev101ProductionHardeningTests`, `338/338` offline `.NET` tests passed).
3. **Manifest & SHAs Recomputed:** Verified `212` code/config/DB/test files (`CODE_CONFIG_DB_TEST_TREE_SHA = 87493fba7712466e9dbf2dd3cc864de10ac0a896`), `186` pre-preflight docs (`398` = `3a3bb0775da11e02a1d9466ad3a60d914222b479`) expanding cleanly to `192` docs / `404` total files with this preflight folder, plus exact `14` root `.md` reports and `1` Arabic PDF excluded by default alongside `/secrete/`, `/scratch/`, `/database/backups/`, and `/diag*.txt`.
4. **Release Branch & Signed Tag Procedure Documented:** Dedicated branch `release/v1.0.0-rc2-dev10.1`, explicit curated `git add` (no `git add .`), signed tag `v1.0.0-rc2-dev10.1`, and pending GitHub Tag Ruleset (`v1.0.0-rc*`) & branch protection requirements recorded cleanly.

---

## 2. Specific Release Items Remaining Outside Local Code Scope

1. **Explicit Release Custodian Git Authorization:** Custodian approval required to create branch `release/v1.0.0-rc2-dev10.1`, confirm exclusion of the `14` root Markdown reports + university PDF, commit the curated `404`-file tree, and sign tag `v1.0.0-rc2-dev10.1` using a verified trusted signing key.
2. **GitHub Repository Protection Verification (Pending):** GitHub Tag Ruleset targeting `v1.0.0-rc*` (restricting creation, blocking updates/deletions) and protection on `release/v1.0.0-rc*` and `main` remain **pending until verified in the live GitHub repository settings**.
3. **University IT Production Hosting Values & Institutional Gates:** Approved FQDN (do not assume `iso.zu.edu.jo`), TLS cert/chain, reverse-proxy IP/CIDR, CORS allowlist (if cross-origin), production DB/scanner/JWT secrets, persistent storage paths, monitoring configuration, external scanner auth contract (`PENDING_UNIVERSITY_INTEGRATION_CONTRACT`), and signed `2026/2027` Health Center decree remain pending University IT / institutional delivery.

---

## 3. Final Release Custody Verdict

**`CONDITIONALLY APPROVED — SPECIFIC RELEASE ITEMS REMAIN`**

No production deployment, PostgreSQL production cutover, or formal Zarqa University Health Center internal audit has occurred.
