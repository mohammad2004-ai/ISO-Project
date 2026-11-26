# TASK V2-10 — Release Candidate Acceptance Report (`2.0.0-rc2`)

**Date:** 2026-11-26  
**Release Version:** `2.0.0-rc2`  
**Source Branch:** `v2/planning`  
**Verified Source Code Commit SHA:** `19a3b38a6134db2721213c300955afa9e4c94180`  
**Frozen V1 Baseline (`main` / `origin/main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc` (untouched)  

---

## 1. Executive Verdict

**Final Verdict:** **`READY_WITH_DOCUMENTED_NON_BLOCKING_LIMITATIONS`**

All project-owned catalogue, governance, security, regression, reliability, backup/restore, and release-packaging gates passed on `v2/planning`. Remaining limitations are explicitly non-blocking and documented below. Nothing has been merged, tagged, or pushed to `main`.

---

## 2. Gate-by-Gate Summary

1. **Git Branch & Clean Working Tree:** Verified on `v2/planning` with `main` / `origin/main` frozen at `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`.
2. **Catalogue & Source Integrity:** Verified 10-page PDF (`b73978afe0f628514d2b316042f621103305422bf61b36775b83c636433294a3`) against structured bilingual JSON (`c36746f99ef8174d24873c1eb408a8a0a81a27a500b7bf9fff222ba5b775c23c`, superseding historical Arabic-only JSON `92afdfe7546a1429f4fcffe06b2894cf6e25f5e77980d2c5bf09f85fe480b30a`). See [TASK_V2-10_CATALOGUE_SOURCE_AND_TRACEABILITY_REPORT.md](./TASK_V2-10_CATALOGUE_SOURCE_AND_TRACEABILITY_REPORT.md).
3. **Translation & Evidence Mapping:** `72/72` questions and `83/83` evidence items translated (`PROJECT_PRODUCED_UNRATIFIED`); `InferredQuestionEvidenceLinksCount = 0`; `LIB-03`/`LIB-04` repetition confirmed in PDF page 4.
4. **Governance & Role Matrix:** Reconciled across all 5 actual roles (`ROLE_QUALITY_MANAGER`, `ROLE_LEAD_AUDITOR`, `ROLE_QUALITY_OFFICER`, `ROLE_HEALTH_CENTER_REP`, `ROLE_UNIT_REPRESENTATIVE`) and all 8 profiles / 23 entities. See [TASK_V2-10_GOVERNANCE_AND_REQUIREMENTS_CLOSURE.md](./TASK_V2-10_GOVERNANCE_AND_REQUIREMENTS_CLOSURE.md).
5. **23-Entity Verification:** `23/23` representative browser sessions passed (`18-*`) + `23/23` QM directory cards (`17-*`).
6. **Backend Tests:** `775/775` passed (`0` failed, `0` skipped, `6m 58s`).
7. **Frontend Tests:** `npm run build` (`0` errors), `npm run lint` (`0` errors), `npx vitest run` (`19/19` files, `106/106` tests).
8. **AI Tests:** `218` passed, `2` skipped, `2` deselected (`pytest`), plus `--check-config` passed (`Configuration OK`).
9. **Playwright E2E Tests:** `27/28` non-AI tests passed in sequential run (`01`–`06`, `08`, `10`–`18`) + `07` passed `1/1` (`51.7s`) on clean re-run; `09-ai-multi-agent-e2e.spec.ts` `NOT RUN` (Ollama offline).
10. **Security, Performance & Backup/Restore:** `0` npm/NuGet high+ vulnerabilities, `0` secret scan hits, sub-second API latencies & `20/20` concurrent reads, and clean JSON backup/restore (`RecoveryRollbacks=0`). See [TASK_V2-10_FINAL_REGRESSION_AND_SECURITY_GATE_REPORT.md](./TASK_V2-10_FINAL_REGRESSION_AND_SECURITY_GATE_REPORT.md).

---

## 3. Release Candidate Package Manifest & Key Checksums (`2.0.0-rc2`)

- **Package Location (local scratch staging):** `C:\Users\moham\.gemini\antigravity\brain\d54cf8a6-a3b8-442a-8a41-a8757a7c57e8\scratch\rc-2.0.0-rc2\` (`29` files, `CHECKSUMS.sha256`, `MANIFEST.json`)
- **Key Artifact Checksums:**
  - `backend/ZU.IsoSystem.Api.dll` (`2,471,936 bytes`): `7185ddc2491c21557fd3d67c5bbfe2f4dc06e55965146c1601bcc39fd95151c6`
  - `backend/ZU.IsoSystem.Api.exe` (`162,304 bytes`): `02e6f71951875d5230ce7f66061df2db9f36d53a8075c992d97a6f89ddfa6a4e`
  - `frontend/index.html` (`981 bytes`): `fe8ec029d477638838c9a93c2942fa8dd2b1b6c191b5f838f13403aef41775c9`

---

## 4. Documented Non-Blocking Limitations

1. **AI E2E Spec (`09-ai-multi-agent-e2e.spec.ts`) & 4 Live-Ollama Pytest Cases:** Not executed because the local Ollama server (`127.0.0.1:11434`) was not running. AI-disabled and degraded-mode paths are verified.
2. **Native JSON Single-Writer Lock:** `JsonStorage:AllowMultiInstance` must remain `false` for local JSON storage; external processes must not write directly to `state/*.json` while the API is running.
3. **Formal Institutional Approvals & University-Owned Infrastructure:** `institutional_ratification_reference` remains `null`, `english_translation_status` is `PROJECT_PRODUCED_UNRATIFIED`, and university IAM/SSO, external scanner, hosting/TLS, and production DB operations remain university-owned pre-go-live responsibilities.

---

## 5. Recommended Next Git Promotion Procedure (Do Not Execute Automatically)

When ready to promote the verified `v2/planning` Release Candidate to `main`:

```powershell
git checkout main
git pull origin main
git merge --no-ff v2/planning -m "release(v2.0.0-rc2): promote verified ZU-ISO-System V2 Release Candidate"
git tag -a v2.0.0-rc2 -m "ZU-ISO-System V2 Release Candidate 2.0.0-rc2"
git push origin main --follow-tags
```
