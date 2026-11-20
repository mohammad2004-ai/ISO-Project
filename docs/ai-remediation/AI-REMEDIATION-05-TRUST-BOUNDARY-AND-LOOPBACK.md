# ZU-ISO-System — Remediation 05: AI Service Trust Boundary & Loopback Enforcement

**Task ID:** 74033  
**Priority:** P1 — Internal Service Security  
**Baseline Commit:** `ce05f2890ba28a6be9d42b096d944b68edcabed8` (`main`)

---

## 1. Root-Cause Analysis

1. **Missing Python Service Authentication (Finding A):**  
   While the .NET `AiAdvisoryController` enforces `[Authorize(Roles = "ROLE_QUALITY_MANAGER")]`, the Python FastAPI service exposed `/api/v1/analyze-item`, `/api/v1/analyze-audit`, `/health`, and `/ready` without verifying an internal service-to-service credential. Direct loopback requests to Python could bypass the .NET authorization boundary, and `/health` / `/ready` exposed internal model and configuration details to unauthenticated callers.

2. **Loopback Enforcement Inconsistency (Finding B):**  
   `ai-service/config/settings.py::is_loopback_host()` rejected `0.0.0.0`, whereas `LocalInferenceEngine._enforce_airgap()` previously included `"0.0.0.0"` in `allowed_loopbacks`.

3. **Alternative ASGI Launch Path (Finding C):**  
   `ai-service/src/api/server.py` exported a module-level `app = create_app()` instance. An external ASGI invocation such as `uvicorn src.api.server:app --host 0.0.0.0` could bypass `main()`'s loopback host-binding and startup configuration validation.

---

## 2. Service-to-Service Authentication Contract

- **Header:** `X-ZU-AI-Service-Token`
- **Python Configuration:** `ZU_AI_SERVICE_TOKEN` environment variable -> `Settings.INTERNAL_SERVICE_TOKEN`.
- **.NET Configuration:** `AiServiceSettings:ServiceToken` (configured via environment variable `AiServiceSettings__ServiceToken` or OS secret store; never committed to source control).
- **Constant-Time Verification:** Python validates the incoming header against `INTERNAL_SERVICE_TOKEN` using `hmac.compare_digest` in `_require_internal_service_auth` (`Depends(...)`).
- **Fail-Closed Semantics:**
  - `POST /api/v1/analyze-item`, `POST /api/v1/analyze-audit`, and `GET /ready` return HTTP `401` on missing/invalid credentials (and HTTP `503` if `create_app` is constructed without a configured token), rejecting requests **before** orchestrator creation, evidence processing, checkpointing, or repository writes.
  - `GET /health` remains compatible with unauthenticated local liveness probes by returning minimal liveness (`status`, `process_healthy`, `service_ready`, `advisory_only`, `air_gapped`, `correlation_id`) while redacting `configured_model`, `ollama_host`, `available_models`, `configuration_warnings`, and `error_message` unless a valid `X-ZU-AI-Service-Token` is presented.
  - When `AiServiceSettings.Enabled` is `true` in `.NET`, a missing `ServiceToken` fails closed (`CONFIGURATION_ERROR` in `GetHealthAsync`, `AI_CONFIGURATION_INVALID` in `AnalyzeAuditAsync`). When `Enabled` is `false`, `.NET` operates normally without requiring `ServiceToken`.
  - CORS middleware does not bypass authentication.

---

## 3. Unified Loopback Validation Policy

Both Python (`config/settings.py::is_loopback_host` and `LocalInferenceEngine._enforce_airgap`) and `.NET` (`AiAnalysisClient.TryValidateLoopbackBaseUri`) enforce the same loopback policy:

- **Permitted:** `127.0.0.1` (and IPv4 loopback), `localhost`, `::1` (`[::1]`), over `http://` or `https://`.
- **Rejected:** `0.0.0.0`, private LAN IPs (`10.x.x.x`, `192.168.x.x`, etc.), public IPs, external hostnames, non-HTTP schemes, and malformed URLs.

---

## 4. Official Deployment & Startup Contract

- **Official Launch Path:** `python -m src.api` (or `zu-auditintel-api` on ASCII paths), which parses `--host` / `--port` / environment overrides and runs `validate_startup_configuration(..., require_service_token=True)` before invoking Uvicorn.
- **Module-Level ASGI Export Removed:** `server.py` no longer exports module-level `app = create_app()`, preventing accidental `uvicorn src.api.server:app --host 0.0.0.0` launches that bypass host-binding and token validation.

---

## 5. Modified Files

| File | Change |
| :--- | :--- |
| `ai-service/config/settings.py` | Added `INTERNAL_SERVICE_TOKEN` (`ZU_AI_SERVICE_TOKEN`) and `require_service_token` validation in `validate_startup_configuration`. |
| `ai-service/src/agents/inference/local_engine.py` | Unified `_enforce_airgap()` onto `is_loopback_host()` and removed `0.0.0.0`. |
| `ai-service/src/api/server.py` | Added constant-time `X-ZU-AI-Service-Token` authentication (`_require_internal_service_auth`), `/health` detail redaction for unauthenticated probes, `require_service_token=True` in `main()`, and removed module-level `app = create_app()`. |
| `ai-service/.env.example`, `ai-service/README.md` | Documented `ZU_AI_SERVICE_TOKEN` (placeholder only), `/health` vs `/ready` behavior, and official `python -m src.api` launch path. |
| `ai-service/tests/test_trust_boundary_and_loopback.py` | Added 16 tests covering authentication, `/health` redaction, CORS non-bypass, loopback enforcement (`0.0.0.0` rejected), and startup/deployment binding. |
| `ai-service/tests/test_fastapi_service.py`, `test_checkpoint_persistence_boundary.py`, `test_evidence_provenance_and_integrity.py`, `test_multi_agent_integration_matrix.py`, `test_packaging_and_config.py` | Supplied isolated test `service_token` to `create_app` / `TestClient`. |
| `backend/ZU.IsoSystem.Api/Common/AiServiceSettings.cs` | Added `ServiceToken` property. |
| `backend/ZU.IsoSystem.Api/Services/AiAnalysisService.cs` | Added `TryValidateServiceToken` and attached `X-ZU-AI-Service-Token` on `/health`, `/ready`, and `/api/v1/analyze-audit` when `Enabled = true`. |
| `backend/ZU.IsoSystem.Api.Tests/AiServiceTrustBoundaryTests.cs` | Added 13 tests (including `[Theory]` loopback cases) for `.NET` service-token transmission, fail-closed missing token, AI-disabled tolerance, `0.0.0.0` rejection, and `401` handling. |
| `backend/ZU.IsoSystem.Api.Tests/Dev06AiMasIntegrationTests.cs` | Supplied isolated test `ServiceToken` and `ZU_AI_SERVICE_TOKEN` in test fixtures. |
| `docs/ai-remediation/AI-REMEDIATION-05-TRUST-BOUNDARY-AND-LOOPBACK.md` | This remediation report. |

---

## 6. Verification & Test Results

- **Python trust-boundary, loopback, config, FastAPI, and checkpoint tests:**
  `45 passed, 0 failed, 0 skipped (30.98 s)`
- **Full AI-service pytest suite (`tests/`):**
  `120 passed, 3 skipped, 10 failed (120.14 s)` — all 10 failures are pre-existing environment-dependent tests requiring the excluded external `LAST DRAFTقوائم الفحص` directory; all 120 repository-contained tests passed.
- **.NET AI trust-boundary & integration tests (`AiServiceTrustBoundaryTests|Dev06AiMasIntegrationTests`):**
  `Passed: 22, Failed: 0, Skipped: 0, Total: 22, Duration: 21 s`
- **Full .NET backend suite (`ZU.IsoSystem.Api.Tests`):**
  `Passed: 609, Failed: 0, Skipped: 0, Total: 609, Duration: 4 m 7 s`

---

## 7. Remaining Risks & Future Work (Out of Scope)

- Production deployments must provision a strong random shared secret in `ZU_AI_SERVICE_TOKEN` and `AiServiceSettings__ServiceToken` via OS secret management.
- Checkpoint retention/TTL, request-body/cumulative evidence-size limits, concurrency/rate limiting, and branch protection remain outside Remediation 05 scope.
