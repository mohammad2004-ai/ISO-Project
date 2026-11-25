# TASK V2-06 — External Dependency Integration Report

Referencing [V2_RESPONSIBILITY_BOUNDARIES.md](../V2_RESPONSIBILITY_BOUNDARIES.md):

| Dependency | Owner | Application-Side Verification | Remaining University-Owned Action |
| :--- | :--- | :--- | :--- |
| **University IAM / SSO** | University IT | Local JWT auth, `IsActive` DB validation, role & unit scoping verified (`760/760` backend, `E2E 01`, `13`, `14`) | Connect university IdP / SSO claims & production user directory |
| **External Malware Scanner** | University Security | Fail-closed scanner gate (`PendingScan` blocks evaluation/promotion until signed scanner pass) verified (`E2E 03`, `EvidenceWorkspaceModal.test`) | Provision & configure production `ROLE_SECURITY_SCANNER_SERVICE` webhook |
| **Production Hosting / TLS / Reverse Proxy** | University Infra | `appsettings.Production.json` (`EnforceHttpsRedirection: true`, `ForwardedHeaders`, `AllowedHosts: iso.zu.edu.jo`, `AiServiceSettings.Enabled: false`) verified | Provision TLS certs, reverse proxy, and `iso.zu.edu.jo` DNS |
| **Production DB & Backup Infra** | University Infra | Approved JSON store integrity, SHA-256 manifest, WAL recovery & local backup/restore rehearsal (`124ms`) verified | Provision production storage volume & scheduled enterprise backup |
| **Ollama / Python AI Multi-Agent Runtime** | Optional / AI Task (`V2-07`) | Non-AI workflows verified 100% functional with `AiServiceSettings.Enabled=false` (`22/22` non-AI Playwright pass); `09-ai-multi-agent-e2e.spec.ts` remains externally blocked (`0/3`) when Ollama is offline | Separate AI enhancement & runtime deployment (`TASK V2-07`) |
