# TASK V2-07 — AI Degraded Mode and Recovery Report

Verified live across `.NET` `ZU.IsoSystem.Api`, `ai-service` (`src.api`), and `Ollama` (`task-28736` & `task-28742`):

| Case | Condition | Observed AI Status / Readiness | Core Application Behavior |
| :--- | :--- | :--- | :--- |
| **Case 1** | `AiServiceSettings.Enabled=false` | `GET /api/v1/audits/{id}/ai-status` -> `200 OK`: `enabled: false`, `operationalState: "DISABLED"`, `airGapped: true`, `circuitBreakerState: "Closed"` | `POST /api/v1/auth/login` & `GET /api/v1/dashboard/v2/overview` (`23` entities) -> `200 OK` |
| **Case 2** | Python AI service stopped (`Enabled=true`, `127.0.0.1:8001` down) | `GET /api/v1/audits/{id}/ai-status` -> `200 OK`: `enabled: true`, `isOnline: false`, `operationalState: "SERVICE_UNAVAILABLE"`, `circuitBreakerState: "Closed"` | `v2/overview` (`23` entities) -> `200 OK`; core audit workflows unaffected |
| **Case 3** | Ollama unreachable while Python alive (`ZU_OLLAMA_HOST=http://127.0.0.1:19999`) | `GET /health` -> `200 OK`; `GET /ready` -> `200 OK` (`degraded_no_inference`); `GET /ready?require_inference=true` -> `503 Service Unavailable` | Honest non-LLM degradation; zero fake `COMPLETED_WITH_LLM` |
| **Case 4** | Configured model absent (`ZU_LOCAL_MODEL=nonexistent-model:99b`) | `GET /ready?require_inference=true` -> `503 Service Unavailable` | Fails closed on strict readiness; zero fake inference |
| **Case 5** | Python + Ollama (`qwen3:4b-instruct`) restored | `GET /ready?require_inference=true` -> `200 OK`; `.NET` `/ai-status` -> `enabled: true`, `isOnline: true`, `inferenceReady: true`, `operationalState: "READY"`, `configuredModel: "qwen3:4b-instruct"`, `circuitBreakerState: "Closed"` | Full live inference recovered (`09-ai-multi-agent-e2e.spec.ts` `3/3` pass) |
