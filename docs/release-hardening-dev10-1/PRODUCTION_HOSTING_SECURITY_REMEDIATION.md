# DEV-10.1 — Production HTTP Hosting Security Remediation & Health Endpoint Hardening

**Components Modified / Created:**
- `backend/ZU.IsoSystem.Api/Models/Configuration/HostingSecuritySettings.cs` (New)
- `backend/ZU.IsoSystem.Api/Program.cs` (Hardened)
- `backend/ZU.IsoSystem.Api/appsettings.json` (Hardened safe defaults)
- `backend/ZU.IsoSystem.Api/appsettings.Development.json` (Explicit development overrides)
- `backend/ZU.IsoSystem.Api/appsettings.Production.json` (New strict production baseline)
- `backend/ZU.IsoSystem.Api/Controllers/HealthController.cs` (Hardened liveness/readiness/details split)
- `backend/ZU.IsoSystem.Api.Tests/Dev101ProductionHardeningTests.cs` (`6` regression tests)

---

## 1. Environment-Driven HTTP Hosting Controls

### 1.1 `AllowedHosts` Enforcement
- `appsettings.json`: `"AllowedHosts": "localhost;127.0.0.1;[::1]"`
- `appsettings.Production.json`: `"AllowedHosts": "iso.zu.edu.jo"` (must match the approved university hostname or operator override).
- Unmatched `Host` headers are rejected by ASP.NET Core `HostFilteringMiddleware` with `400 Bad Request`.

### 1.2 Environment-Specific CORS (`CorsSettings`)
- Configured via strongly-typed `CorsSettings` (`AllowedOrigins: string[]`).
- `appsettings.json` and `appsettings.Production.json` default `CorsSettings:AllowedOrigins` to `[]` (no cross-origin browser access allowed unless explicitly configured for the university frontend origin).
- `appsettings.Development.json` explicitly lists local Vite/frontend origins: `http://localhost:5173`, `http://localhost:3000`, `http://127.0.0.1:5173`, `http://127.0.0.1:5174`.
- `Program.cs` (lines `154–159`) **fails closed at startup** outside `Development` if `"*"` wildcard origin is configured (`InvalidOperationException`).

### 1.3 Trusted Reverse-Proxy Forwarded Headers (`ForwardedHeadersSecuritySettings`)
- Configured via `HostingSecurity:ForwardedHeaders` (`KnownProxies`, `KnownNetworks`, `ForwardLimit = 1`).
- `Program.cs` (lines `178–209`):
  - Enables `ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto` ONLY (**intentionally omits `XForwardedHost`** to prevent host-header poisoning).
  - Clears default `options.KnownProxies.Clear()` and `options.KnownIPNetworks.Clear()` so untrusted upstream clients cannot spoof `X-Forwarded-Proto` or client IPs.
  - Parses only explicitly listed `KnownProxies` IPs (`IPAddress.TryParse`) and `KnownNetworks` CIDRs (`System.Net.IPNetwork.TryParse`), throwing `InvalidOperationException` on invalid entries.
  - `appsettings.Production.json` restricts `KnownProxies` to `["127.0.0.1", "::1"]` by default (assuming co-located Nginx/IIS/Apache TLS terminator unless university ops supplies an internal proxy IP/CIDR).

### 1.4 HSTS, HTTPS Redirection, and `JwtBearerOptions.RequireHttpsMetadata`
- **Middleware Order (`Program.cs` L244–265):** `UseForwardedHeaders()` -> (`MapOpenApi()` in Development only | `UseHsts()` outside Development) -> (`UseHttpsRedirection()` when `EnforceHttpsRedirection == true`) -> `UseCors("AllowFrontend")` -> `UseAuthentication()` -> `UseAuthorization()` -> `MapControllers()`.
- **HSTS (Non-Development):** `MaxAge = 365 days`, `IncludeSubDomains = true`, `Preload = false`.
- **HTTPS Redirection:** Explicit `AddHttpsRedirection` with `RedirectStatusCode = StatusCodes.Status308PermanentRedirect` and `HttpsPort = hostingSecurity.HttpsPort ?? 443`. (Explicit `HttpsPort` is required in ASP.NET Core when Kestrel terminates HTTP internally behind a TLS proxy so `UseHttpsRedirection()` emits `308` rather than silently skipping redirection.)
- **JWT Metadata (`Program.cs` L127):** `options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();` while symmetric HMAC-SHA256 signing key validation (`JwtSettings:SecretKey` >= 32 bytes) continues working without external OIDC discovery.

---

## 2. Hardened Public vs. Privileged Health Endpoints (`HealthController.cs`)

| Route | Authorization | Success Response (`200 OK`) | Degraded Response | Sensitive Info Exposure Check |
|---|---|---|---|---|
| `GET /api/v1/health/live` | `[AllowAnonymous]` | `{ status: "Healthy", check: "liveness", serverTimeUtc, system }` | N/A | No DB internals, no environment, no AI/config metadata. |
| `GET /api/v1/health` & `/api/v1/health/ready` | `[AllowAnonymous]` | `{ status: "Healthy", check: "readiness", database: "Connected", serverTimeUtc, system }` | **`503 ServiceUnavailable`** `{ status: "Degraded", check: "readiness", database: "Disconnected", serverTimeUtc, system }` | Raw exception text removed (`ex` logged server-side via `_logger.LogError`, never serialized). |
| `GET /api/v1/health/details` | `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]` | `{ status, check: "readiness-details", database, failureCategory: null, environment, aiEnabled, activeAcademicCycle, scannerContractStatus, serverTimeUtc, system }` | **`503 ServiceUnavailable`** with `failureCategory: ex.GetType().Name` (e.g., `NpgsqlException`), never stack trace or connection string. | Unauthenticated callers get `401`; non-QM roles get `403`. |

---

## 3. Verification Proof (`Dev101ProductionHardeningTests` — `6/6` Passed)

Verified in `backend/ZU.IsoSystem.Api.Tests/Dev101ProductionHardeningTests.cs`:
1. Production blocks Dev CORS origin (`http://localhost:5173`), fails closed on wildcard `"*"` CORS at startup, and rejects untrusted `Host` headers (`AllowedHosts`).
2. `UseForwardedHeaders()` ignores spoofed `X-Forwarded-Proto` / `X-Forwarded-Host` from untrusted remote IPs (`203.0.113.25`), honors `X-Forwarded-Proto=https` only from configured `KnownProxies` (`127.0.0.1`), emits HSTS header, and validates HMAC JWTs under `RequireHttpsMetadata = true`.
3. Production `EnforceHttpsRedirection = true` emits `308 PermanentRedirect` to `https://iso.zu.edu.jo:443/...` when HTTP arrives over a non-HTTPS request.
4. `HealthController` returns `200` on `/live`, `200` (`Connected`) / `503` (`Disconnected` with zero `error` field/exception leak) on `/ready`, and restricts `/details` strictly to `ROLE_QUALITY_MANAGER`.
5. `AiServiceSettings` defaults `Enabled = false` and `BaseUrl = ""` in both base class and Production config.
6. Live verification on `127.0.0.1:5299` confirmed `200 OK` on `/api/v1/health` & `/api/v1/health/live` and authenticated QM payload on `/api/v1/health/details`.

