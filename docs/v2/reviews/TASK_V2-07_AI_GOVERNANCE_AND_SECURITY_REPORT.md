# TASK V2-07 — AI Governance and Security Report

---

## 1. Advisory-Only Governance & Human Oversight

- **Zero Autonomous Authority:** Confirmed via `09-ai-multi-agent-e2e.spec.ts` (`09-1`, `09-3`) and backend `Dev06AiMasIntegrationTests`:
  - AI runs set `advisoryOnly=true` and `reviewState=PROPOSED_BY_SYSTEM`.
  - AI never transitions audit states, promotes drafts to formal `AuditFindings`, approves evidence, modifies checklists/scope, or changes roles.
  - Closed audits remain strictly read-only in the AI review panel (`09-3`).
  - Quality Manager decisions (reject / edit-and-accept / accept with mandatory rationale) preserve original AI output, record actor & timestamp, and persist across browser reload (`09-1`).

---

## 2. Trust Boundaries, Loopback & Auth Enforcement

- **Startup & Loopback Validation (`task-28736`):**
  - `ZU_AI_SERVICE_TOKEN` missing -> `--check-config` exits `2` (fail-closed).
  - `ZU_ENABLE_CLOUD_API=true` -> `--check-config` exits `2` (rejected).
  - External `ZU_OLLAMA_HOST=http://8.8.8.8:11434` -> `--check-config` exits `2` (rejected).
- **Service-to-Service Token Enforcement:**
  - Unauthenticated `GET /health` -> `200` liveness only (`configured_model=null`, `ollama_host=null`, `available_models=[]`).
  - Unauthenticated `GET /ready` -> `401 Unauthorized`.
  - Invalid `X-ZU-AI-Service-Token` on `GET /ready` -> `401 Unauthorized`.
- **Production Default:** `backend/ZU.IsoSystem.Api/appsettings.Production.json` remains `"AiServiceSettings": { "Enabled": false, "BaseUrl": "" }`.

---

## 3. AI-Specific Adversarial & Resilience Coverage

- Covered across Python `pytest` (`test_trust_boundary_and_loopback.py` `16` tests, `test_extraction_governance.py` `10` tests, `test_cooperative_cancellation.py` `21` tests, `test_concurrency_and_admission.py` `13` tests, `test_resource_governance.py` `8` tests, `test_ledger_tampering.py` `1` test) and `.NET` `Dev06AiMasIntegrationTests`:
  - Prompt injection & untrusted evidence isolation (evidence treated strictly as data; Verification Critic rejects ungrounded claims).
  - Bounded PDF/DOCX extraction limits (ZIP entries, uncompressed bytes, pages, streams, locators).
  - Cooperative cancellation, admission control, SQLite checkpoint contention, and ledger tamper detection.
