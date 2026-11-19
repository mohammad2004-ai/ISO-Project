# DEV-10.1 — AI Advisory Service Secure-by-Default Configuration

**Files Modified:**
- `backend/ZU.IsoSystem.Api/Common/AiServiceSettings.cs`
- `backend/ZU.IsoSystem.Api/appsettings.json`
- `backend/ZU.IsoSystem.Api/appsettings.Production.json`

**Test Coverage Added:**
- `backend/ZU.IsoSystem.Api.Tests/Dev101ProductionHardeningTests.cs` (`AiServiceSettings` default assertion test)
- Preserved full coverage in `Dev06AiMasIntegrationTests` (`7/7` passed) and `V1Priority5And6Tests` (`4/4` passed)

---

## 1. Change Summary (Secure-by-Default Posture)

| Setting | Prior Default | DEV-10.1 Hardened Default | Rationale |
|---|---|---|---|
| `AiServiceSettings.Enabled` (`AiServiceSettings.cs`) | `true` | **`false`** | AI advisory features must never actively attempt outbound calls or report enabled unless the university explicitly installs and approves the local sidecar service. |
| `AiServiceSettings.BaseUrl` (`AiServiceSettings.cs`) | `"http://127.0.0.1:8001"` | **`""` (empty string)** | Prevents implicit binding to loopback port `8001` in base/production config until operators intentionally supply `AiServiceSettings__BaseUrl`. |
| `appsettings.json` (`AiServiceSettings`) | `Enabled: true`, `BaseUrl: "http://127.0.0.1:8001"` | `Enabled: false`, `BaseUrl: ""` | Ensures clean defaults across all unconfigured environments. |
| `appsettings.Production.json` (`AiServiceSettings`) | *(file absent)* | `Enabled: false`, `BaseUrl: ""` | Explicit production opt-in guarantee. |

---

## 2. Live & Test Runtime Verification

1. **Application Startup (`Program.cs` L71–89):** When `BaseUrl` is empty, `AiAnalysisClient.TryValidateLoopbackBaseUri` cleanly skips setting `client.BaseAddress`; startup succeeds with zero warning or error.
2. **Audit Advisory Runtime (`AiAdvisoryService.cs` + Live Probe):** Querying `GET /api/v1/audits/{auditId}/ai-status` against the live E2E API daemon (`127.0.0.1:5299`) returned:
   - `"enabled": false`
   - `"isOnline": false`
   - `"operationalState": "DISABLED"`
   - `"airGapped": true`
   - `"serviceBaseUrl": ""`
   - `"circuitBreakerState": "Closed"`
3. **Privileged Health Probe (`GET /api/v1/health/details`):** Returned `"aiEnabled": false`.
4. **Core Workflow Independence:** All `.NET` offline (`337/337`), PostgreSQL (`158/158`), Frontend Vitest (`63/63`), and Playwright E2E (`13/13`) workflows execute cleanly from `Draft` -> `Closed` with official `13/31/36` checklist & report export while `AiServiceSettings.Enabled = false`.

---

## 3. Explicit Opt-In Procedure (When University Authorizes Local AI Sidecar)

If Zarqa University authorizes enabling the decoupled local Python MAS sidecar in a future deployment step:
1. Provision the sidecar strictly on loopback (`http://127.0.0.1:8001` — external non-loopback URIs remain rejected by `AiAnalysisClient.TryValidateLoopbackBaseUri`).
2. Set external environment overrides:
   - `AiServiceSettings__Enabled=true`
   - `AiServiceSettings__BaseUrl=http://127.0.0.1:8001`
3. Restart the API service and confirm `/api/v1/health/details` shows `"aiEnabled": true` and `/api/v1/audits/{auditId}/ai-status` transitions from `"DISABLED"` to `"READY"` (or advisory degraded state without blocking manual auditing).

