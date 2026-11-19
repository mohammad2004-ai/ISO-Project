# Release Custody Gate — University Hosting Values Awaiting Approval

**Important:** None of the environment placeholders or example hostnames in `appsettings.Production.json` constitute formal University IT authorization. Specifically, **`iso.zu.edu.jo` is a tentative default placeholder and MUST NOT be assumed approved until Zarqa University IT confirms the production FQDN.**

---

## 1. Hosting & Infrastructure Values Requiring Explicit University IT Sign-Off

| Parameter / Env Override | Current Placeholder / Default in Code | Why University Confirmation Is Required | Production Risk If Unconfirmed |
|---|---|---|---|
| **Approved FQDN** (`AllowedHosts`) | `"iso.zu.edu.jo"` (`appsettings.Production.json`) | ASP.NET Core `HostFilteringMiddleware` rejects any `Host` header not listed in `AllowedHosts` with `400 Bad Request`. | All user & proxy requests fail with `HTTP 400` if deployed under a different subdomain (e.g., `quality.zu.edu.jo`). |
| **TLS Certificate & Chain** (Reverse Proxy / Ingress) | N/A — external to app binary | Production enforces HSTS (`365d; includeSubDomains`), `308` HTTPS redirection, and `JwtBearerOptions.RequireHttpsMetadata = true`. | Browser TLS warnings or failed HTTPS termination if university CA/public cert chain is not installed on reverse proxy. |
| **Reverse Proxy IP / CIDR** (`HostingSecurity:ForwardedHeaders:KnownProxies` / `KnownNetworks`) | `KnownProxies: ["127.0.0.1", "::1"]`, `KnownNetworks: []`, `ForwardLimit: 1` | `Program.cs` clears built-in proxy defaults and trusts `X-Forwarded-For` / `X-Forwarded-Proto` ONLY from explicitly configured IPs/CIDRs. | If University TLS terminator runs on a remote reverse proxy/load-balancer IP rather than loopback, Kestrel rejects `X-Forwarded-Proto: https`, causing `308` HTTPS redirect loops unless exact proxy IP/CIDR is configured. |
| **Cross-Origin Origins** (`CorsSettings:AllowedOrigins`) | `[]` (empty — same-origin only) | Same-origin SPA+API behind one reverse proxy needs `[]`; cross-origin split requires exact `https://<approved-origin>` entries (`"*"` throws fatal startup error outside `Development`). | Browser API calls blocked by CORS if SPA and API are served from separate origins without exact origin allowlist. |
| **Database & Scanner Credentials + JWT Secret** | `Password=YOUR_DATABASE_PASSWORD` placeholder; `JWT_SECRET_KEY` absent (fatal startup guard) | Operators must provision strong random secrets in host environment/secret vault: `ISO_DATABASE_CONNECTION_STRING` (`zu_iso_user`), `ISO_SCANNER_DATABASE_CONNECTION_STRING` (`zu_iso_scanner_worker`), and `JWT_SECRET_KEY` (`>= 32` UTF-8 bytes). | API fails to start (`JWT_SECRET_KEY`) or fails DB authentication (`zu_iso_user`). |
| **Persistent Storage Paths** (`EvidenceSettings:EvidenceRootPath`, `V1WorkspaceSettings:StorageRootPath`) | `"storage/evidence"`, `"App_Data/v1_workspace"` | Relative paths reside under the deploy binary folder unless pinned to dedicated persistent/backed-up OS volumes with restricted filesystem ACLs. | Re-deploying binaries could orphan uploaded evidence files if storage paths are not mapped outside the app install directory. |
| **Production Monitoring & Log Aggregation** | Console / standard ASP.NET Core `Logging` | Confirm University log sink retention, alerting on `503` `/api/v1/health/ready`, reverse-proxy access logs, and Postgres WAL/archive backups. | Delayed detection of DB outages or disk exhaustion on immutable evidence volumes. |

---

## 2. Reminder on Institutional Audit Prerequisites (Non-Hosting)

Even after University IT supplies all hosting values above, operational live use remains gated separately on:
1. Dedicated scanner integration contract (`PENDING_UNIVERSITY_INTEGRATION_CONTRACT` -> `403` fail-closed until University deploys `UniversityScannerAuth`).
2. Signed `2026/2027` Zarqa University Health Center audit authorization decree (`SourceDocumentId` + QM attestation).
3. Named institutional Quality Manager / Quality Officer user provisioning into clean `zu_iso_db` (`0` test accounts seeded).

