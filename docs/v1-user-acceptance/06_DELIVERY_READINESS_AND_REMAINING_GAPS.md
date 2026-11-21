# V1 Delivery Readiness & Remaining Gaps / Post-V1 Deferrals

**Acceptance Verdict:** **`READY FOR V1 LOCAL ACCEPTANCE`**
**Blocking Local Defects Found in UAT:** **`0`** (`0` FAIL, `0` BLOCKED across all UAT areas A–E)

---

## 1. Confirmed V1 Operational & Security Invariants

Every V1 governance, safety, and architectural constraint holds across UI, `.NET` API, Python multi-agent runtime, Native JSON storage, and Release packaging:

1. **Single Operational Role (`ROLE_QUALITY_MANAGER`):** All audit scheduling, scope ratification, evidence upload/sufficiency evaluation, AI trigger, QM draft decisions, CAP progression, official report finalization, and audit closure are enforced exclusively for `ROLE_QUALITY_MANAGER`. Non-QM roles (`42015`, `43108`) receive restricted non-operational landings and HTTP `403` on operational APIs.
2. **Single Operational V1 Pilot Unit (`HEALTH_CENTER`):** Operational write flows operate strictly within `HEALTH_CENTER`. Non-pilot units (`PRESIDENCY`, `FAC_IT`, etc.) are enforced read-only with UI governance notices and API `403`/`400`/`422` guards.
3. **Bounded Health Center Representative Portal (`ROLE_HEALTH_CENTER_REP`):** Isolated to `HealthCenterSubmissionsWorkspace`; cannot access QM audit workflows or rep administration; replacement/revocation immediately invalidates prior JWTs (`403`) and blocks relogin (`401`).
4. **AI Optional & Strictly Advisory-Only:**
   - Default production configuration (`appsettings.Production.json`) ships with `AiServiceSettings.Enabled=false` (`operationalState: "DISABLED"`), and UI handles offline/disabled states cleanly without blocking core manual workflows.
   - Live AI outputs (`advisoryOnly: true`) require explicit QM invocation, verify physical `.bin` PDF/DOCX SHA-256 digests and extractable text without fabricated citations on non-extractable formats (`.jpg`), require mandatory QM rationale for `Reject`/`Override`/`EditAndAccept`, preserve original `aiSummaryAr`, lock completely when an audit is `Closed`, and never alter formal audit state or autonomously close an audit.
   - Local FastAPI + Ollama `qwen3:4b-instruct` remains air-gapped on loopback (`ENABLE_CLOUD_API=false`).
5. **Physical Evidence & Native JSON Durability:**
   - Physical files persist opaquely as `.bin` with SHA-256 integrity and security scan gating (`PendingScan` -> `Passed`).
   - All `52` Native JSON collections survive full `.NET` backend process restarts cleanly (`05-restart-persistence.spec.ts` after `PID 6444 -> 41076` cold restart).
6. **Repository & Data Hygiene:**
   - Zero production database modifications, zero schema changes, zero confidential university files altered or exposed under `secrete/`, and [`appsettings.Production.json`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/appsettings.Production.json) unchanged.

---

## 2. Explicit Items Deferred Outside V1 Local Acceptance (`NOT IN V1 SCOPE`)

The following items are intentionally excluded from V1 local acceptance and remain governed for subsequent university deployment / Phase V2 rollout phases:

1. **Remote University Host Cutover & Production Environment Provisioning:** Provisioning on target university servers (TLS reverse proxy, firewall/loopback binding verification, university hostnames/CORS, secret vault injection for `JWT_SECRET_KEY` and `AiServiceSettings__ServiceToken`, and production filesystem ACLs for Native JSON + `.bin` storage) was intentionally NOT executed during this strictly local phase.
2. **Multi-Unit V1+ Rollout Beyond `HEALTH_CENTER`:** Enabling operational audit/policy mutations for academic colleges and administrative directories (`FAC_IT`, `PRESIDENCY`, etc.) requires formal governance authorization beyond the `HEALTH_CENTER` V1 pilot.
3. **Full `ISO_21001_2025` Clause Catalog Ingestion:** `ISO_21001_2025` currently carries `0` clauses intentionally rather than synthesized clauses; formal population awaits ratified institutional source clause approval.
4. **External Antivirus Daemon & University IAM / SSO Integration:** In local acceptance, authoritative malware scanning (`ClamAV`) is exercised through the fail-closed scan state machine and internal test fixtures rather than a live remote ClamAV socket or university LDAP/SSO identity provider.
5. **Optional External Corpus Regression Fixtures:** The two opt-in tests under `@pytest.mark.external_fixtures` remain cleanly skipped by default unless explicit external institutional reference directories are mounted via `ZU_EXTERNAL_FIXTURES_ENABLED=true`.

---

## 3. Pre-Cutover Checklist for Future Remote Deployment Phase (Informational)

When authorized to proceed beyond local UAT into the university staging/production cutover phase:

1. Provision `JWT_SECRET_KEY`, `AiServiceSettings__Enabled` (explicit opt-in if deploying local AI daemon alongside `.NET` host), and `AiServiceSettings__ServiceToken` outside version control.
2. Point `ZU_JSON_STORAGE_ROOT`, `EvidenceSettings__EvidenceRootPath`, and `V1WorkspaceSettings__StorageRootPath` to persistent host volumes backed up routinely.
3. Configure live malware scanner worker to submit authoritative scan verdicts to the scanner callback boundary using dedicated service credentials.
4. Run smoke login, `HEALTH_CENTER` read/health checks, and Release startup fail-closed checks on the target host before opening access to `ROLE_QUALITY_MANAGER` (`41082`).
