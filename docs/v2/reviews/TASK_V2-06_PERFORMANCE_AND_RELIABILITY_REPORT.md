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

## 2. Controlled Concurrency & Per-Request Latency (`V2_06_AdversarialSecurityAndConcurrencyTests`)

- **Concurrency & Strict Isolation (`ConcurrentMultiEntityReads_And_QmOverviewQueries_MaintainStrictIsolation_WithinBoundedTime`):** `5` concurrent bursts of simultaneous QM `v2/overview` reads + `FAC_ARTS`, `FAC_IT`, and `LIBRARY` representative own-guide (`200 OK`) and cross-entity (`403 Forbidden`) requests completed with **0** errors, **0** cross-entity leaks, and bounded burst completion (`< 10000ms`).
- **Individual Endpoint Sub-Second Latency (`IndividualEndpointLatency_OverviewAndSearch_MeetSubSecondTarget_Across10MeasuredSamples`):** After warm-up, `10` sequential measured samples of `v2/overview` and `v2/search?q=FAC_IT` each completed in `< 1000ms` with `0` errors.
- **Release Rehearsal Spot Check (`cc50486160d714ab0548f5a3352d7ad5371fc517`):** `GET /api/v1/dashboard/v2/overview` (`189ms`), `GET /api/v1/dashboard/v2/search?q=FAC_ARTS` (`103ms`), backup & restore (`117ms`).
- Backend `LatencyBenchmarks_ReadQueryWriteAndConcurrency_MeetSubSecondTargets` passed inside the `761/761` backend test suite.
