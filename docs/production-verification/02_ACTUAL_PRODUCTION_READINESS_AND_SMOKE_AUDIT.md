# Actual Production Readiness & Smoke Audit

**Verification Date:** 2026-11-21  
**Actual Live Production Server Status:** **`BLOCKED`** *(not accessible from this local development workspace; no production host SSH/RDP/cluster access or production secrets exist in the workspace).*  
**Production-Equivalent Verification Status:** **`PASS`** (verified locally on published Release binary in `01_PRODUCTION_EQUIVALENT_DEPLOYMENT_VERIFICATION.md`).

---

## 1. Honest Boundary Declaration

- **Live University Production Host (`https://iso.zu.edu.jo`):** **BLOCKED — NOT VERIFIED DIRECTLY.** No production VM/container host, reverse proxy (Nginx/IIS/Apache), TLS certificate store, or university ClamAV daemon endpoint was accessed or tested from this workspace.
- **No Config Mutation:** `backend/ZU.IsoSystem.Api/appsettings.Production.json` retains strict fail-closed shipping defaults (`Enabled: false`, `BaseUrl: ""`, `CorsSettings.AllowedOrigins: []`, `EnforceHttpsRedirection: true`, `AllowedHosts: "iso.zu.edu.jo"`, `KnownProxies: ["127.0.0.1", "::1"]`).

---

## 2. Concrete Operational & Deployment Gaps Observed During Verification

Operators MUST address the following verified configuration items before enabling live AI in production:

| # | Area | Observed Gap / Behavior | Required Production Action |
|---|---|---|---|
| 1 | **Default Ollama Model Mismatch** | Python `settings.py:226` defaults `ZU_LOCAL_MODEL` to `qwen2.5:3b`, which is **not** pulled in the tested local Ollama store (`GET /ready?require_inference=true` returns `HTTP 503`). Meanwhile `FALLBACK_MODEL_NAME` (`qwen2.5:1.5b`) has no runtime implementation in `ai-service/src/`. | Either `ollama pull qwen2.5:3b` on the target host OR explicitly configure `ZU_LOCAL_MODEL=qwen3:4b-instruct` in the AI service unit environment. |
| 2 | **LLM & Request Timeouts on CPU** | On CPU/hybrid hardware, `qwen3:4b-instruct` takes ~38–51s per LLM-evaluated item; 2+ concurrent/batched items exceed Python's default `90s` request budget (`ANALYSIS_REQUEST_TIMEOUT_SECONDS=90.0`) and `45s` LLM budget (`LOCAL_LLM_TIMEOUT=45`) -> observed `HTTP 504`. | Set `ZU_LLM_TIMEOUT=120`, `ZU_ANALYSIS_TIMEOUT_SECONDS=240`, and `.NET` `AiServiceSettings__TimeoutSeconds=240` (or provision GPU acceleration for Ollama and measure latency first). |
| 3 | **Fail-Closed `appsettings.Production.json` Env Requirements** | Without external secrets/env vars: (a) missing `JWT_SECRET_KEY` causes immediate startup crash (`FATAL CONFIGURATION ERROR`); (b) `CorsSettings:AllowedOrigins=[]` blocks browser CORS origins; (c) `AiServiceSettings:Enabled=false` disables AI (`operationalState="DISABLED"`). | Inject via process manager / secrets vault: `JWT_SECRET_KEY` (`>= 32` bytes), `CorsSettings__AllowedOrigins__0="https://iso.zu.edu.jo"`, `ZU_AI_SERVICE_TOKEN` shared identically between `.NET` `AiServiceSettings__ServiceToken` and Python `ZU_AI_SERVICE_TOKEN`, `AiServiceSettings__Enabled="true"`, `AiServiceSettings__BaseUrl="http://127.0.0.1:8001"`. |
| 4 | **Published Working-Directory `BootstrapDumpPath` Fallback** | `Program.cs:414` falls back to relative `..\..\database\backups\zu_iso_db.dump` only from repo source layout. Running published `ZU.IsoSystem.Api.dll` against an empty `ZU_JSON_STORAGE_ROOT` leaves `Users.Count == 0` unless seeded or explicitly pointed. | Pre-populate `ZU_JSON_STORAGE_ROOT` from verified JSON storage/backup OR set `JsonStorage__BootstrapDumpPath` explicitly on first initialization. |
| 5 | **Empty Official `ISO_21001_2025` Catalog** | Seeded `ISO_21001_2025` legitimately has `0` requirements until ratified university clauses are imported. `AiAnalysisService.cs:1276-1279` rejects AI runs on empty standards with `HTTP 503`/`500` ("لا توجد متطلبات منطبقة"). | Keep `ISO_21001_2025` honestly empty until university-approved clause import, or use populated `ISO_9001_2015` / imported standards. |
| 6 | **Scanned PDF OCR Gap** | Real scanned PDFs such as `المركز الصحي.pdf` (`TOP-0563`) have `0` text streams and classify safely as `OCR_REQUIRED` (`EVIDENCE_NOT_PROVIDED` + warning). No built-in OCR engine is integrated. | Expect human Quality Manager review for scanned PDF attachments unless an air-gapped OCR pre-processing pipeline is added later. |
| 7 | **Single-Process JSON Writer Constraint** | `JsonConcurrencyManager` holds an exclusive `storage.lock` (`AllowMultiInstance=false`). Running Kestrel behind IIS/Systemd scale-out (`> 1` worker process against the same folder) fails closed with `JsonConcurrencyException`. | Deploy strictly **1** API worker process per `ZU_JSON_STORAGE_ROOT` volume and configure scheduled atomic JSON backups (`IJsonBackupService`). |
| 8 | **External Reference Directory Absence** | `ai-service/LAST DRAFTقوائم الفحص` is external to the repo; FastAPI logs a non-fatal startup warning in `configuration_warnings` and 9 reference-file tests fail if invoked offline without `ZU_REFERENCE_DIR`. | Normal/expected in runtime deployments; does not affect `/ready` or `/api/v1/analyze-audit`. |

---

## 3. Production Go-Live Pre-Flight Smoke Checklist

1. Verify `ollama serve` is bound strictly to `127.0.0.1:11434` and configured `ZU_LOCAL_MODEL` appears in `ollama list`.
2. Start `ai-service` via `python -m src.api` (loopback only, `ZU_ENABLE_CLOUD_API=false`, strong `ZU_AI_SERVICE_TOKEN`), verify `GET http://127.0.0.1:<port>/ready?require_inference=true` returns `HTTP 200`.
3. Configure reverse proxy (`127.0.0.1` / trusted internal IP in `HostingSecurity:ForwardedHeaders:KnownProxies`) sending `Host: iso.zu.edu.jo`, `X-Forwarded-Proto: https`, and `X-Forwarded-For`.
4. Confirm `.NET` `GET https://iso.zu.edu.jo/api/v1/health` returns `200`, `Strict-Transport-Security` header is present, and plain HTTP returns `308`.
5. Confirm Quality Manager (`ROLE_QUALITY_MANAGER`) `GET /api/v1/audits/{id}/ai-status` reports `operationalState: "READY"`.
6. Verify ClamAV / external authoritative security scanner pipeline marks test upload `Passed` (never bypass scanner governance).
7. Verify single-process `storage.lock` ownership and backup schedule on the persistent `ZU_JSON_STORAGE_ROOT` disk.
