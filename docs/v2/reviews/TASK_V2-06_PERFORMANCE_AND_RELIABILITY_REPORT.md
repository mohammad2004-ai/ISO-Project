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

## 2. Test-Host Endpoint Latency & Concurrent Isolation (`V2_06_AdversarialSecurityAndConcurrencyTests`)

- **Test-Host Endpoint Latency (`IndividualEndpointLatency_OverviewAndSearch_MeetSubSecondTarget_Across10MeasuredSamples`):** Measured against the in-process `TestWebApplicationFactory` test host (not the Release-published binary). Executes `1` warm-up request for `/api/v1/dashboard/v2/overview` (`200 OK`) and `1` warm-up request for `/api/v1/dashboard/v2/search?q=FAC` (`200 OK`), followed by `10` measured sequential samples per endpoint via `Stopwatch`; all `20` measured samples returned `200 OK` in `< 1000ms`.
- **Concurrent Isolation Batch (`ConcurrentMultiEntityReads_And_QmOverviewQueries_MaintainStrictIsolation_WithinBoundedTime`):** Executes **one** concurrent batch of **20** asynchronous tasks totaling **35** HTTP request operations (`5` QM `/api/v1/dashboard/v2/overview` tasks returning `200 OK`, plus `15` representative tasks across `FAC_ARTS`, `FAC_IT`, and `LIBRARY` where each task executes its own-entity `/guide` `200 OK` request followed sequentially by a cross-entity `/guide` `403 Forbidden` request). Enforces a bounded `15`-second (`sw.ElapsedMilliseconds < 15000`) completion safeguard with **0** errors and **0** cross-entity leaks. *(This is one bounded batch of 20 tasks / 35 total HTTP operations, not 35 simultaneously in-flight requests and not 5 separate bursts.)*
- **Release-Published Binary Spot Checks (`cc50486160d714ab0548f5a3352d7ad5371fc517`, `task-28614`):** Separate from test-host measurements: `GET /api/v1/dashboard/v2/overview` (`189ms`), `GET /api/v1/dashboard/v2/search?q=FAC_ARTS` (`103ms`), backup & restore (`117ms`).
- **Backend Benchmark Suite:** `LatencyBenchmarks_ReadQueryWriteAndConcurrency_MeetSubSecondTargets` passed inside the `761/761` backend test suite (`4 m 8 s`).
- **Scope Limitation:** All timings above are local laptop/test-host engineering measurements; university production capacity and SLAs remain unmeasured until live deployment.
