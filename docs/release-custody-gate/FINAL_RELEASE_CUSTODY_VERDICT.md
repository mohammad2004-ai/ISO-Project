# Release Custody Gate — Final Custody Verdict

**System:** `ZU-ISO-System V1.0.0-RC` (`HEALTH_CENTER` Pilot / Zarqa University)  
**Gate:** `RELEASE CUSTODY GATE (Post DEV-10.1)`  
**Date:** `2026-11-14`  
**Base Git Reference:** `main` @ `ab426c2cd1a368417f5838d8e9f8b994dea39b83` (`0` Git mutations executed during custody gate)

---

## 1. Custody Audit Verification Summary

| Control Area | Outcome | Evidence |
|---|---|---|
| **V1 Governance & Scope Preservation** | **PASS** | No edits to application behavior, workflows, DB migrations, `13/31/36` checklist, DEV-08/09/09.1/10.1 boundaries, `AiServiceSettings.Enabled=false` default, or `secrete/`. |
| **Git State & `.gitignore` Hygiene** | **PASS (with findings logged)** | Verified `HEAD`, empty staged index (`git diff --cached` empty vs `5` `git add -N` entries + `1` modified `README.md`), `git diff --check` (`2` trailing-whitespace notices logged at `README.md:3` & `SqlPayloadLexicalScanner.cs:217`), and scoped `.gitignore` Section 9 (removed blanket global `*.zip`/`*.tar` rules so legitimate project assets are not hidden while keeping `/secrete/`, `/scratch/`, `/database/backups/`, `/diag*.txt`, E2E artifacts, and `*.trx`/`*.pid` ignored). |
| **Source vs. Runtime Secret Separation** | **PASS** | Full scan across isolated curated archive (`391` pre-custody files) confirmed **zero live credentials, private keys, or API secrets** in runtime deployables (`2` benign hits: placeholder `YOUR_DATABASE_PASSWORD` in `appsettings.json` and comment text in `01_PRODUCTION_BASE_SCHEMA_DDL.sql`). `scripts/`, `*.Tests/`, `e2e/`, and `database/scripts/` are excluded from runtime bundles. `secrete/`, `scratch/`, `database/backups/`, and `/diag*.txt` are absent. |
| **Deterministic Build & Checksums** | **PASS** | Clean archive `.NET 10.0.402` build (`0` warnings/`0` errors) and publish (`26` runtime files), frontend `tsc -b && vite build` (`4` bundle files, `Node v24.19.0`), exact SHA-256 checksums and `CODE_CONFIG_DB_TEST_TREE_SHA=b7b68862553f5f4def2b670745effc7595f8d183` recorded. |
| **University Hosting & Operational Values** | **PENDING APPROVAL** | University IT must formally confirm approved FQDN (do **not** assume `iso.zu.edu.jo` is approved), TLS certificates/chain, reverse-proxy IP/CIDR (`KnownProxies`/`KnownNetworks`), CORS origins (if cross-origin), production DB/scanner/JWT secrets, persistent storage volume paths, and monitoring sinks — alongside external scanner integration and a signed `2026/2027` Health Center decree. |

---

## 2. Final Release Custody Gate Verdict

**`CONDITIONALLY APPROVED — RELEASE CONTENT OR HOSTING QUESTIONS REMAIN`**

### Rationale
1. **Release Source & Reproducibility Approved for Custody Staging:** The curated `398`-file release tree (`212` code/config/DB/test files + `186` docs files) contains zero runtime secrets, excludes all sensitive local directories, compiles and publishes cleanly with verified SHA-256 checksums, and awaits only explicit release-custodian confirmation on excluding root historical reports (`14` root `.md` cleanup/task files + PDF) and running the proposed `git add` / `git commit` / `git tag v1.0.0-rc2-dev10.1` commands.
2. **Production Deployment Remains Conditionally Gated:** University IT confirmation is still required for all Section 5 hosting parameters (especially approved FQDN rather than assuming `iso.zu.edu.jo`, TLS certs, proxy IP/CIDR, production secrets, persistent storage paths, and monitoring), and Zarqa University has not yet executed production cutover, provisioned institutional accounts, connected the external scanner auth contract, or issued a signed `2026/2027` Health Center audit authorization decree.

No production deployment or formal Zarqa University Health Center internal audit has occurred during this engineering and custody verification phase.
