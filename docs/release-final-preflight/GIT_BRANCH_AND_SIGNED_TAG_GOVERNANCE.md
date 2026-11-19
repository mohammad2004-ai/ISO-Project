# Release Final Preflight — Git Release Branch & Signed Tag Governance Procedure

> [!CAUTION]
> **ZERO GIT MUTATIONS EXECUTED.** No branch creation, `git add`, commit, tag, push, or history rewrite has been run. Execute only after explicit Release Custodian authorization.

---

## 1. Pre-Custody Repository Baseline (`Read-Only Verified`)

- **Current `HEAD`:** `ab426c2cd1a368417f5838d8e9f8b994dea39b83` on branch `main` (`origin/main`)
- **Staged Index Bytes:** `0` (`git diff --cached --name-status` empty; `5` `intent-to-add` entries in index awaiting explicit staging)
- **Tracked vs. Working Tree:** Root historical reports (`14` `.md` files), reference book (`كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1).pdf`), `/secrete/`, `/scratch/`, `/database/backups/`, `/diag*.txt`, and local build caches remain outside the proposed source commit.

---

## 2. Authorized Step-by-Step Release Branch & Signed Tag Procedure

### Step 1: Create Dedicated Release Branch (Do Not Commit Directly on `main`)
```powershell
git checkout -b release/v1.0.0-rc2-dev10.1
```

### Step 2: Explicitly Stage ONLY Curated Release Files
Do NOT run `git add .` or `git add -A`. Stage strictly the reviewed manifests (keeping root `TASK_*.md`, cleanup reports, reference PDF, `/secrete/`, `/scratch/`, `/database/backups/`, and `/diag*.txt` out):

```powershell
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
```

Verify exact staged count (`404` total = `212` code/config/DB/test + `192` `docs/`, or `398` before adding `docs/release-final-preflight/`) and assert zero excluded/sensitive files matched:

```powershell
$staged = git diff --cached --name-only
$staged.Count
$staged | Select-String -Pattern '^(secrete|scratch|database/backups)|diag.*\.txt|\.(trx|pid|log)$|/(bin|obj|node_modules|dist|playwright-report|test-results)/'
# Expect exact curated count (404) and 0 pattern matches
```

### Step 3: Create Reviewed Release Commit
```powershell
git commit -m "release(v1.0.0-rc2-dev10.1): ZU-ISO-System V1 Health Center pilot RC2" `
  -m "- Exclude appsettings.Development.json from Release publish in ZU.IsoSystem.Api.csproj" `
  -m "- Enforce fail-closed non-Development DB connection and TLS (Require/VerifyCA/VerifyFull) in Program.cs" `
  -m "- Preserve V1 governance (ROLE_QUALITY_MANAGER, HEALTH_CENTER, 13/31/36 checklist, AI disabled by default)"
```

### Step 4: Create Signed Annotated Tag (Requires Trusted Custodian Key)
Check that a trusted GPG or SSH signing key is configured BEFORE creating a signed tag (`git config --get user.signingkey`):

```powershell
git tag -s v1.0.0-rc2-dev10.1 -m "ZU-ISO-System V1.0.0-RC2 (Post DEV-10.1 & Release Final Preflight)"
git tag -v v1.0.0-rc2-dev10.1
```

> [!IMPORTANT]
> **An annotated or signed Git tag alone is NOT immutable.** Without server-side GitHub enforcement, anyone with repository write permissions could delete, force-move, or re-push the tag name.

---

## 3. Recommended Remote GitHub Governance Controls (**PENDING — NOT YET VERIFIED ACTIVE**)

All controls below are **recommendations pending verification in the live GitHub repository settings** (do NOT assume they are currently active):

| Control Target | Recommended GitHub Setting | Status |
|---|---|---|
| **Tag Ruleset (`v1.0.0-rc*`)** | Enable Repository Ruleset targeting tag pattern `refs/tags/v1.0.0-rc*`: **(a)** Restrict tag **creation** strictly to designated Release Custodian role/team; **(b)** Block tag **updates (force-push)** (`Prevent updates`); **(c)** Block tag **deletions** (`Prevent deletions`). | **PENDING VERIFICATION IN GITHUB** |
| **Release Branch (`release/v1.0.0-rc*`)** | Require pull-request review before merge, block force-pushes, block branch deletion during pilot handover, require status checks (`dotnet test`, `vitest`, `vite build`). | **PENDING VERIFICATION IN GITHUB** |
| **Default Branch (`main`)** | Require PR + >= 1 reviewer approval + signed commits (if enabled) + linear/no-force-push history + passing CI status checks; merge `release/v1.0.0-rc2-dev10.1` via reviewed PR only after custody sign-off. | **PENDING VERIFICATION IN GITHUB** |
| **Signing Key Trust** | Confirm custodian's public GPG/SSH signing key is uploaded to their verified GitHub account (`Verified` badge on tag & commit). | **PENDING CUSTODIAN KEY CHECK** |

