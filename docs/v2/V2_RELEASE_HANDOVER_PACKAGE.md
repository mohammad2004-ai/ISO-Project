# ZU-ISO-System V2 — Release, Operations & University Handover Package

- **Version:** `2.0.0-rc2`
- **Branch:** `v2/planning`
- **Frozen V1 Baseline (`main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Target Standard:** Zarqa University Internal Audit Catalogue aligned to ISO 21001:2025 (PDF `SHA-256: b73978afe0f628514d2b316042f621103305422bf61b36775b83c636433294a3`; Structured Bilingual JSON `SHA-256: c36746f99ef8174d24873c1eb408a8a0a81a27a500b7bf9fff222ba5b775c23c`, superseding historical Arabic-only JSON `92afdfe7546a1429f4fcffe06b2894cf6e25f5e77980d2c5bf09f85fe480b30a`)

---

## 1. System Architecture Overview

1. **Backend (`backend/ZU.IsoSystem.Api`, .NET 10.0):**
   - Native JSON Storage Engine (`FileSystemJsonStore`, `JsonTransactionManager`, `JsonRecoveryService`, `JsonIntegrityValidator`) with WAL crash recovery, SHA-256 manifest inventory verification, read-only reopen zero-write guarantee, and strict fail-closed validation of unknown `CollectionInventory` keys.
   - Multi-entity V2 services (`V2EntityExperienceRegistry`, `V2CatalogueImportService`, `LegacyAuditChecklistBackfillService`, `InstitutionalChecklistService`, `SyntheticV2TestUsers`).
   - Role & resource authorization (`QualityManagerAuthorizationGuard`, `ResourceAuthorizationService`), PDF/DOCX official report exporters, fail-closed file security scan gate, and isolated `AiAdvisoryService` HTTP client with circuit breaker.
2. **Frontend (`frontend/`, React 19 + TypeScript + Vite 8 + Tailwind CSS 4):**
   - Complete bilingual Arabic (RTL) and English (LTR) interface.
   - Dedicated V2 multi-entity portal (`V2EntityWorkspace`, `entityExperiences.ts`) covering all 8 approved university entities (`HEALTH_CENTER`, `COLLEGES`, `LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN`), plus Quality Manager V2 Catalogue Import & Legacy Backfill Dry-Run governance panel.
3. **AI Service (`ai-service/`, Python 3.11 + FastAPI + LangGraph):**
   - Optional, decoupled, advisory-only microservice (`advisory_only=True`, `PROPOSED_BY_SYSTEM`).
   - Degrades safely when Ollama/LLM is offline without altering official audit state.

---

## 2. V2 API Endpoints Added

- `GET /api/v1/checklist/entity-profiles` — Returns all 8 approved `V2EntityProfileDescriptor` profiles.
- `GET /api/v1/checklist/entities/{unitCode}/guide` — Returns entity-specific checklist domains, questions, and required evidence (`ROLE_QUALITY_MANAGER` or unit-authorized rep).
- `POST /api/v1/checklist/v2-import/dry-run` — Quality Manager read-only dry-run of the V2 catalogue importer.
- `POST /api/v1/checklist/v2-import/execute` — Quality Manager explicitly approved atomic V2 catalogue activation.
- `POST /api/v1/checklist/backfill/dry-run` — Quality Manager read-only dry-run of legacy audit-checklist backfill.
- `POST /api/v1/checklist/backfill/execute` — Quality Manager explicitly approved atomic backfill execution.

---

## 3. Configuration & Environment Variables

### Backend (`ZU.IsoSystem.Api`)
- `ASPNETCORE_ENVIRONMENT`: `Production` in live deployment (enforces fail-closed checks).
- `JWT_SECRET_KEY` (or `JwtSettings:SecretKey`): **Mandatory** in Production; startup aborts with `FATAL CONFIGURATION ERROR` if missing.
- `JsonStorage:StorageRootPath`: Persistent root directory for `state/`, `journal/`, `transactions/`, `indexes/`, `backups/`, `attachments/`, and `manifest.json`.
- `JsonStorage:AllowMultiInstance`: Must remain `false` for single-writer local JSON storage.
- `AiServiceSettings:Enabled`: `false` by default; set `true` + loopback `BaseUrl` when enabling optional AI.

### AI Service (`ai-service`)
- **Authoritative Local Quickstart:** See [`ai-service/README.md`](../../ai-service/README.md) for the complete Windows PowerShell setup, startup validation (`--check-config`), and readiness verification workflow.
- **Optional & Disabled by Default in Production:** The AI service is strictly optional and advisory-only. `appsettings.Production.json` disables AI by default (`AiServiceSettings.Enabled = false`). The V2-07/V2-07.1 local acceptance profile (`qwen3:4b-instruct`) is a developer verification profile, not production approval or a university-wide performance commitment; enabling AI in production requires university-owned security, hosting, IAM, networking, secret-management, and operational approvals.
- `ZU_AI_SERVICE_TOKEN`: **Mandatory** shared service-to-service header token (`X-ZU-AI-Service-Token`).
- `ZU_DB_PATH`: SQLite checkpoint/advisory store path.
- `ZU_OLLAMA_HOST`: Local loopback Ollama endpoint (defaults to degraded mode if unreachable).
- `ZU_LOCAL_MODEL`: Single explicitly configured primary Ollama model tag (no automatic fallback switching; verified in `V2-07`/`V2-07.1` with `qwen3:4b-instruct`, `Q4_K_M`, digest `0edcdef34593eac1aa2be9c7d06c432dcf81945adca5eca2f27662c18f168ba0`).
- `ZU_ENABLE_CLOUD_API`: Must remain `false`.

---

## 4. Synthetic Test Identities (Development/Test Only)

`SyntheticV2TestUsers.Definitions` defines **30 synthetic identities** (`9901`–`9930`, `@synthetic.test.zu.edu.jo`) covering `16` colleges and `7` administrative/service entities (`23` operational entities). `SeedIntoIsolatedEnvironmentAsync` enforces a hard guard (`SYNTHETIC_USERS_FORBIDDEN_IN_PRODUCTION`) that throws `InvalidOperationException` when `IHostEnvironment.IsProduction()` is true.

---

## 5. Build, Backup & Recovery Operations

- **Backend Release Publish:** `dotnet publish backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj -c Release -o <output>`
- **Frontend Production Build:** `cd frontend && npm ci && npm run build` (outputs to `frontend/dist/`)
- **Backup & Recovery:** `IJsonBackupService` creates consistent snapshots; `JsonRecoveryService.RecoverAndVerifyOnStartupAsync` automatically rolls back incomplete `Prepared`/`Active` WAL journals and verifies all 52 collections + `manifest.json` on startup.

---

## 6. University-Owned Pre-Go-Live Responsibilities

The following remain **university-owned** and are explicitly outside project implementation:
1. Live university IAM/SSO federation & production user directory provisioning.
2. Live external malware/security-scanning service deployment & credentials.
3. Production server provisioning, reverse proxy, TLS certificates, firewall, and secret management.
4. Production database platform selection/adaptation (e.g., PostgreSQL 18+ if adopted by university IT) and operational backup/DR scheduling.
5. Formal institutional ratification of the V2 catalogue (`institutional_ratification_reference`) and live go-live sign-off.
