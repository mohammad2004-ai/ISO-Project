# Production-Equivalent Deployment Verification Report (Stage 4)

**Verification Date:** 2026-11-21  
**Build Target:** `dotnet publish backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj -c Release` (`exit 0` in `2.41 s`) + `frontend` production bundle (`npm run build` -> `frontend/dist/`, `4` files: `index.html`, `favicon.svg`, `assets/index-B54FNlbo.css`, `assets/index-BxVoqxv9.js`)  
**Configuration Policy:** `backend/ZU.IsoSystem.Api/appsettings.Production.json` remained **unmodified** (`git diff` empty). All test runs used isolated disposable storage in `%TEMP%`.

---

## 1. Probe 1 — Default `appsettings.Production.json` Fail-Closed Verification

### 1.1 Probe 1A: Missing `JWT_SECRET_KEY`
Launching published `ZU.IsoSystem.Api.dll` with `ASPNETCORE_ENVIRONMENT=Production` and no `JWT_SECRET_KEY`:
- **Exit Code:** `3762504530` (non-zero crash exit as designed)
- **Observed Error (`Program.cs:120`):**
  > `System.InvalidOperationException: FATAL CONFIGURATION ERROR: JWT signing secret is missing or empty in environment 'Production'. Configure 'JwtSettings:SecretKey' in configuration/User Secrets or set the 'JWT_SECRET_KEY' environment variable. Hardcoded fallback secrets are strictly prohibited.`

### 1.2 Probe 1B: Default Production Settings + `JWT_SECRET_KEY` Only
Launching published `ZU.IsoSystem.Api.dll` under `ASPNETCORE_ENVIRONMENT=Production` with `JWT_SECRET_KEY` and isolated `ZU_JSON_STORAGE_ROOT` (keeping all `appsettings.Production.json` defaults: `AllowedHosts="iso.zu.edu.jo"`, `EnforceHttpsRedirection=true`, `KnownProxies=["127.0.0.1", "::1"]`, `AiServiceSettings.Enabled=false`, `AiServiceSettings.BaseUrl=""`):

| Security / Readiness Check | Request Headers | Observed Response |
|---|---|---|
| **Untrusted Host Header Rejection** (`GET /api/v1/health`) | `Host: evil.example.com`, `X-Forwarded-Proto: https` | **`HTTP 400 Bad Request`** (blocked by `AllowedHosts`) |
| **Plain HTTP Redirection** (`GET /api/v1/health`) | `Host: iso.zu.edu.jo` *(no `X-Forwarded-Proto`)* | **`HTTP 308 Permanent Redirect`** -> `Location: https://iso.zu.edu.jo/api/v1/health` |
| **Trusted HTTPS Reverse-Proxy Request** (`GET /api/v1/health`) | `Host: iso.zu.edu.jo`, `X-Forwarded-Proto: https` | **`HTTP 200 OK`**, `Strict-Transport-Security: max-age=31536000; includeSubDomains`, body: `{"status":"Healthy","check":"readiness","database":"Connected","system":"ZU-ISO-System Core Web API"}` |
| **AI Service Default Fail-Closed Status** (`GET /api/v1/audits/{id}/ai-status` as QM) | `Host: iso.zu.edu.jo`, `X-Forwarded-Proto: https`, Bearer JWT | **`HTTP 200 OK`**, `enabled=false`, `isOnline=false`, `operationalState="DISABLED"`, `airGapped=true`, manual workflow unaffected |

---

## 2. Probe 2 — Production-Equivalent Full 4-Tier Live Workflow & Storage Lock

Launching the published Release `ZU.IsoSystem.Api.dll` under `ASPNETCORE_ENVIRONMENT=Production` with explicit operator environment overrides (`AllowedHosts="iso.zu.edu.jo;localhost;127.0.0.1"`, `CorsSettings__AllowedOrigins__0="https://iso.zu.edu.jo"`, `AiServiceSettings__Enabled="true"`, `AiServiceSettings__BaseUrl="http://127.0.0.1:8099"`, `AiServiceSettings__ServiceToken`, `AiServiceSettings__TimeoutSeconds="240"`, `JsonStorage__BootstrapDumpPath`), backed by live FastAPI (`python -m src.api`) and Ollama (`qwen3:4b-instruct`), with all API requests routed under `Host: iso.zu.edu.jo` and `X-Forwarded-Proto: https`:

1. **QM Authentication & HSTS:** `POST /api/v1/auth/login` (`41082`) -> **`HTTP 200`**, response included `Strict-Transport-Security: max-age=31536000; includeSubDomains`.
2. **Audit Creation on Seeded Standard (`ISO_9001_2015`, `requirementsCount=5`):** Created `HEALTH_CENTER` audit `6b4f8fbc-ac5b-437c-9125-eb7b67b80a4b` (`HTTP 201`).
3. **AI Readiness Check (`GET /api/v1/audits/{id}/ai-status`):** **`HTTP 200`**, `enabled=true`, `isOnline=true`, `processHealthy=true`, `serviceReady=true`, `dbReady=true`, `inferenceReady=true`, `operationalState="READY"`, `configuredModel="qwen3:4b-instruct"`, `circuitBreakerState="Closed"`.
4. **Live Multi-Agent Analysis (`POST /api/v1/audits/{id}/ai-analyze`, 1 requirement + Arabic supplemental evidence):**
   - **`HTTP 200`** in **`38.24 s`**
   - `executionStatus="COMPLETED_WITH_LLM"`, `usedLlmInference=true`, `degradedMode=false`, `usedModelNames=["RULE_GUARD_NO_LLM", "qwen3:4b-instruct"]`, `tracesCount=5`
5. **QM Governance Decision (`POST .../decision` -> `EditAndAccept`):** **`HTTP 200`**, `qmDecisionStatus="EditedAndAccepted"`.
6. **Native JSON Storage Integrity Verification:**
   - `manifest.json` verified present (`schemaVersion="1.0.0"`).
   - `state/ai_finding_drafts.json` persisted cleanly (`recordCount=1`, `recordsSha256="9f66bc9f2c1a557c78e1127e0bf96a3a8af2e292148b9f74229673ff7ad83cd3"`).
7. **Competing-Process Writer Lock Verification (`storage.lock`):**
   - While instance 1 (`5302`) held active `storage.lock` in `p2_json`, launching a second competing `ZU.IsoSystem.Api.dll` process (`5303`) targeting the same `ZU_JSON_STORAGE_ROOT` exited fail-closed (`returncode=3762504530`) with:
     > `ZU.IsoSystem.Api.Infrastructure.JsonStorage.JsonConcurrencyException: Another process holds an active lock on JSON storage root '...'. Single-process exclusive writer lock could not be acquired.`

---

## 3. Conclusion

The published .NET Release build + Vite production bundle operate faithfully under `ASPNETCORE_ENVIRONMENT=Production` with strict fail-closed defaults, verified reverse-proxy TLS/HSTS/Host filtering, Native JSON single-writer `storage.lock` protection, and full live 4-tier `qwen3:4b-instruct` multi-agent execution when explicitly configured via operator environment variables.
