# TASK V2-06 — Performance and Reliability Report

**Measurement Environment:** Local Release-published `ZU.IsoSystem.Api.dll` (`127.0.0.1:5399`) against isolated JSON storage (`task-28451`) + `V2_06_AdversarialSecurityAndConcurrencyTests` + `LatencyBenchmarks`. *(Local laptop benchmarks establish provisional engineering baselines, not university production capacity SLAs.)*

---

## 1. Release Binary Endpoint Latency (`n = 10` samples per endpoint)

| Operation | Median (ms) | p95 (ms) | Max (ms) | Error Rate |
| :--- | :---: | :---: | :---: | :---: |
| `POST /api/v1/auth/login` (`9901`) | `162` | `162` | `162` | `0%` |
| `GET /api/v1/dashboard/v2/overview` (`23` entities) | `158` | `242` | `242` | `0%` |
| `GET /api/v1/dashboard/v2/search?q=FAC` | `99` | `130` | `130` | `0%` |
| Backup & Restore (`Copy-Item` full JSON store) | `124` | `124` | `124` | `0%` |

## 2. Controlled Concurrency (`V2_06_AdversarialSecurityAndConcurrencyTests`)

- `5` concurrent bursts of simultaneous QM `v2/overview` reads + `FAC_ARTS`, `FAC_IT`, and `LIBRARY` representative own-guide (`200 OK`) and cross-entity (`403 Forbidden`) requests completed with **0** errors, **0** cross-entity leaks, and sub-second per-request latency.
- Backend `LatencyBenchmarks_ReadQueryWriteAndConcurrency_MeetSubSecondTargets` passed inside the `760/760` backend test suite.
