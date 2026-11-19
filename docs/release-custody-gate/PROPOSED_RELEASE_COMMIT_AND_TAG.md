# Release Custody Gate — Proposed Release Commit & Tag Authorization Commands

> [!CAUTION]
> **NO GIT MUTATIONS EXECUTED.** Per Release Custody Gate Governance Section 6, `git add`, `git commit`, `git tag`, `git push`, and Git history rewrites were strictly NOT executed. Execute the commands below **only after explicit Release Custodian authorization** and resolution of root working-report disposition.

---

## 1. Exact Pre-Staging Safety Checks (Run Before Staging)

Confirm `secrete/`, `scratch/`, `database/backups/`, diagnostics, build artifacts, and `*.trx` remain ignored and un-staged:

```powershell
git status --short -uall
git check-ignore -v secrete/ scratch/ database/backups/ diag.txt
```

*(Note on root archival clutter: If the `14` root historical reports `CLEANUP_CHANGELOG.md`, `FINAL_CLEANUP_ACCEPTANCE_REPORT.md`, `FORENSIC_FILE_INVENTORY.md`, `SECURITY_CLEANUP_REPORT.md`, `TASK_03_*.md`, `UNUSED_FILES_AND_DEPENDENCY_REPORT.md`, `V1_SCOPE_ALIGNMENT_REPORT.md` and `كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1).pdf` are NOT intended for the clean code release commit, leave them out of `git add` as listed below—do not delete them from local disk).*

---

## 2. Proposed Curated Staging Commands (`398` Release Files)

First clear the existing `5` `git add -N` (`intent-to-add`) index placeholders if you want an explicit clean stage pass, or stage the curated release paths explicitly:

```powershell
# 1. Stage curated release configuration, source, DDL, migrations, tests, and documentation ONLY
git add .gitignore README.md `
  backend/ZU.IsoSystem.Api/ `
  backend/ZU.IsoSystem.Api.Tests/ `
  frontend/ `
  database/production/ `
  database/migrations/ `
  database/scripts/adversarial/ `
  e2e/ `
  scripts/ `
  docs/

# 2. Verify zero ignored/sensitive files entered the index
git diff --cached --name-only | Select-String -Pattern '^(secrete|scratch|database/backups)|diag.*\.txt|\.(trx|pid|log)$|/(bin|obj|node_modules|dist|playwright-report|test-results)/'
# Expected output: empty (0 matches)

# 3. Verify staged summary before committing
git status -sb
git diff --cached --stat
```

---

## 3. Proposed Release Commit Message

```text
release(v1.0.0-rc2-dev10.1): harden ZU-ISO-System V1 Health Center pilot RC

- Add environment-strict HTTP hosting controls (AllowedHosts, fail-closed CORS,
  KnownProxies/KnownNetworks ForwardedHeaders, HSTS, explicit 308 HTTPS redirect,
  and environment-aware JwtBearer RequireHttpsMetadata).
- Harden HealthController into anonymous /live & /ready (200/503 without raw
  exception leakage) and QM-only /details diagnostics.
- Set AiServiceSettings secure-by-default (Enabled=false, BaseUrl="").
- Add seed-free PostgreSQL 18 production DDL package (database/production/) and
  zu_iso_db-locked V14.1 migration variants without weakening test DB guards.
- Reconcile DEV-10 decree documentation with V1 QmAttestedWithSupportingDocument
  metadata workflow and add DEV-10.1 & Release Custody Gate verification records.
- Preserve V1 governance: ROLE_QUALITY_MANAGER sole V1 human role, HEALTH_CENTER
  pilot scope, 13/31/36 official checklist, DEV-07..09.1 security boundaries.

Verification (isolated PG 18.6 port 55442 + local dev stack):
- .NET: 495/495 unique tests passed (337 offline, 155 main PG, 3 V14.1 PG)
- Frontend: oxlint 0 errors, Vitest 63/63 passed, Vite production build clean
- E2E: Playwright 13/13 passed (including API restart persistence)
- Isolated production DDL 15-step chain & DEV-09.1 rollback verified
```

---

## 4. Proposed Annotated Tag Command (After Explicit Approval)

```powershell
git commit -F <path-to-commit-message-file>

git tag -a v1.0.0-rc2-dev10.1 -m "ZU-ISO-System V1.0.0 Release Candidate (Post DEV-10.1 Hardening & Custody Gate)"
```

*(Push to remote only upon explicit repository-owner instruction: `git push origin main --follow-tags`.)*

