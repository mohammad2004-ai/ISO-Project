# V1 Local Baseline — Scope, Identity & Frozen Invariants

- **Freeze Date:** 2026-11-21
- **Repository:** `mohammad2004-ai/ISO-Project`
- **Branch:** `main`
- **Remediation 09 Starting Commit:** `68ab87780f5cd1ab9cd28c2a9ad779f080524cc1`
- **Environment Scope:** **LOCAL ONLY** (isolated `%TEMP%` Native JSON stores, evidence directories, SQLite test DBs, and loopback Ollama `qwen3:4b-instruct`; zero remote university infrastructure accessed)

---

## 1. Established V1 Architectural & Governance Invariants (Frozen)

All prior V1 design and governance decisions remain unchanged and frozen:

1. **Single Operational User Role (`ROLE_QUALITY_MANAGER`):** Full V1 operational workflow authority, scope ratification, evidence upload/evaluation, AI advisory execution, and formal audit transitions (`Draft` -> `Closed`) belong exclusively to the Quality Manager (`41082`).
2. **Single Operational V1 Pilot Unit (`HEALTH_CENTER`):** Operational execution in V1 is restricted to the Health Center pilot unit (`HEALTH_CENTER`), with non-pilot units enforced read-only.
3. **Health Center Representative & Submissions:** `HEALTH_CENTER` representative submission workflows remain bounded to package submission and response without Quality Manager operational permissions.
4. **AI Strictly Optional, Advisory-Only & Air-Gapped:**
   - Local multi-agent service (`ai-service/`) binds strictly to loopback (`127.0.0.1` / `localhost` / `::1`) with cloud APIs forbidden (`ENABLE_CLOUD_API=false`).
   - All AI findings are `advisory_only=true` / `ProposedByAi` and never automatically approve findings, alter formal audit state, or close an audit.
   - Core Quality Manager audit workflows remain operational even when the AI service or Ollama daemon is offline (`AiServiceSettings.Enabled=false` by default in `appsettings.Production.json`).
5. **Physical Evidence Storage & Provenance:**
   - Physical uploads remain stored opaquely as `.bin` under `StoragePath` (`{unitId}/{year}/{versionId}.bin`).
   - [`EvidenceVersionMetadataResolver`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/EvidenceVersionMetadataResolver.cs) enforces fail-closed original filename, extension-to-MIME consistency, magic-byte signature validation, and independent SHA-256 verification across stored version hash and every populated `ValidationNotes` digest (`sha256` and `sourceSha256`).
6. **Native JSON Storage & History Preservation:**
   - Native JSON remains the runtime storage engine with atomic file writes and `JsonIntegrityValidator` immutability / append-only enforcement on `ai_analysis_runs`, `ai_analysis_run_evidence_versions`, `ai_finding_drafts`, `ai_agent_traces`, and `ai_draft_review_decisions`.
   - Zero production data modifications, zero schema migrations, and zero exposure of `secrete/`.

---

## 2. Reproducible Python Environment Baseline Recorded During Remediation 09

- **Python Version:** `Python 3.11.9` (`C:\Users\moham\Desktop\رر\.venv\Scripts\python.exe`)
- **Pytest Version:** `pytest 9.2.0`
- **Configuration File:** [`ai-service/pyproject.toml`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/pyproject.toml) (`testpaths = ["tests"]`, `python_files = ["test_*.py"]`, `addopts = ["-v", "-m", "not external_fixtures"]`)
- **Application Runtime Diff:** Zero production runtime files modified in Remediation 09 (`test`-only and documentation changes).
