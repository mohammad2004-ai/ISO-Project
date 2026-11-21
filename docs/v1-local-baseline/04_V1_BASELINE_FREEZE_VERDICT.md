# V1 Baseline Freeze Verdict — Remediation 09

- **Date:** 2026-11-21
- **Status Verdict:** **`ACCEPTED — LOCAL V1 BASELINE FROZEN`**
- **Scope:** Strictly local development and local production-equivalent baseline (remote university infrastructure untouched and unassessed in this phase).

---

## 1. Acceptance Criteria Assessment

| Acceptance Gate | Verification Evidence | Result |
|---|---|---|
| **Default Python offline suite reproducible without absent external folder** | `pytest -v` in `ai-service/`: **`217 passed, 0 failed, 2 skipped (offline Ollama), 2 deselected (external_fixtures)`** in `91.44s` | **PASS** |
| **No meaningful coverage removed or weakened** | All 9 previously failing tests plus `test_scanned_pdf_graceful_handling` and `test_ignore_office_lock_file` execute real parsing, OCR classification, multi-table DOCX extraction, scanner filtering, LangGraph orchestration, ledger hash verification, and Word/Excel export assertions against deterministic `tmp_path` synthetic fixtures | **PASS** |
| **External integration dependencies explicit rather than accidental** | `@pytest.mark.external_fixtures` + `ZU_EXTERNAL_FIXTURES_ENABLED=true` gating verified (`test_external_fixture_resolver_opt_in_and_structure_validation` + live skip runs) | **PASS** |
| **Physical evidence, source hash, and AI runtime regressions intact** | Python regression subset **`31/31` passed**; Live Ollama **`2/2` passed**; `.NET` full suite **`621/621` passed** | **PASS** |
| **Full V1 stack UI, E2E, and Local Release stability intact** | Vitest **`81/81` passed**, Vite build clean, `oxlint` **`0` errors**, Playwright 9-spec E2E **`18/18` passed (`5.8m`)**, Local Release **`COMPLETED_WITH_LLM` / Critic `APPROVED`** | **PASS** |
| **V1 architectural invariants & runtime stability preserved** | Zero application runtime code modified; `ROLE_QUALITY_MANAGER`, `HEALTH_CENTER`, advisory-only AI, `.bin` opaque storage, Native JSON storage, and `appsettings.Production.json` defaults unchanged | **PASS** |

---

## 2. Known Boundaries & Limitations Recorded on Freeze

1. **External Institutional Corpus Not Bundled:** Real institutional calibration documents (`ZU_REFERENCE_DIR` / `ZU_CALIBRATION_DIR`) remain external to Git for confidentiality (`secrete/` and gitignored institutional directories are excluded). External corpus probes require `ZU_EXTERNAL_FIXTURES_ENABLED=true` and a valid local mount path.
2. **Offline vs. Live Inference Separation:** Default `pytest -v` runs offline and skips the 2 live Ollama probes when `127.0.0.1:11434` is down; live LLM verification runs explicitly via `run_live_ollama_pytest.py` against `qwen3:4b-instruct`.
3. **Scanned/Image Formats Unchanged by Design:** Image-only raster PDFs continue reporting `IntakeExtractionStatus.OCR_REQUIRED` (zero fabricated citations); `.xlsx` and image uploads remain `MetadataOnly`.
4. **Remote Host Deployment Deferred:** University server provisioning and remote live host smoke testing belong to the subsequent deployment phase.
