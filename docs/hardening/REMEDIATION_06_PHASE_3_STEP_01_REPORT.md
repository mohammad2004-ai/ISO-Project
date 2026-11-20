# REMEDIATION 06 — PHASE 3 / STEP 01
## Request Governance Implementation Report

**Project:** ZU-ISO-System  
**Branch:** `remediation-06/phase-2-design`  
**Baseline:** `309f803cfaa5e21a7c726c66d84183a8ce039be5`  
**Scope:** R06-01 — Request Governance  
**Status:** Implemented in branch; runtime test execution pending

---

## 1. Implemented Changes

### Python service
- Added environment-configurable request governance settings:
  - `ZU_MAX_EVIDENCE_BYTES`: default 15 MiB per file.
  - `ZU_MAX_CUMULATIVE_EVIDENCE_BYTES`: default 30 MiB raw evidence per request.
  - `ZU_MAX_REQUEST_BODY_BYTES`: default 50 MiB aggregate HTTP body.
  - `ZU_MAX_ITEMS_PER_REQUEST`: default 200 checklist items.
  - `ZU_MAX_EVIDENCES_PER_REQUEST`: default 100 evidence entries.
- Added startup validation for supported ranges, per-file/cumulative consistency, and the minimum Base64-encoded body capacity.
- Added pure ASGI request-body middleware:
  - Rejects an oversized declared `Content-Length` before request parsing.
  - Counts actual streamed request chunks when the length is absent or understated.
  - Returns HTTP `413` without buffering the entire body in the middleware.
- Reduced the Python per-file decoded evidence ceiling from 25 MiB to the unified 15 MiB default.
- Added cumulative byte accounting for Base64 file payloads and UTF-8 text evidence.
- Added a Base64 decoded-size preflight before allocating decoded evidence buffers.
- Added explicit HTTP `422` collection-count enforcement for checklist items and evidence entries.

### .NET backend
- Added `AiServiceSettings.MaxCumulativeEvidenceBytes`, defaulting to 30 MiB.
- Replaced the implicit `max(2 × per-file, 30 MiB)` budget with the explicit configured cumulative budget.
- Ensured the effective per-file budget cannot exceed the cumulative request budget.
- Preserved the existing metadata-only behavior when a stored file cannot be transmitted within the configured budget.

## 2. Tests Added

Added `ai-service/tests/test_resource_governance.py` with eight focused tests covering:
- Declared content-length rejection.
- Streamed/chunked body rejection without content-length.
- Invalid resource configuration and inconsistent body/Base64 budgets.
- Per-file Base64 payload rejection before decoding.
- Cumulative UTF-8 text evidence rejection.
- Cumulative Base64 evidence rejection.
- Checklist item count rejection before orchestration.
- Evidence entry count rejection before orchestration.

## 3. Validation Status

**Tests have not been executed in this environment.** The repository could be inspected and updated through GitHub, but a local checkout attempt could not resolve `github.com`; no Python or .NET test result is claimed.

Run these checks in a repository-enabled development environment before proceeding to R06-02:

```bash
cd ai-service
pytest tests/test_resource_governance.py tests/test_packaging_and_config.py tests/test_fastapi_service.py
```

```bash
dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj
```

Also perform a serialized-payload boundary test using the largest supported valid Health Center request. The 50 MiB body ceiling is a hard aggregate cap; the remaining space after Base64 evidence is not a guarantee that every maximum metadata combination will fit.

## 4. Safety and Scope

- No production database was accessed or modified.
- No database migration or schema change was made.
- Remediation 04 persistence isolation and Remediation 05 service-token / loopback controls were not intentionally changed.
- V1 scope and the advisory-only AI decision boundary remain unchanged.
- `main` was not modified; this work remains isolated on the implementation branch.

## 5. Exit Gate

R06-01 is implemented in the branch, but it is **not accepted as runtime-verified** until the Python and .NET suites above pass and the serialized-payload boundary test is recorded. Do not begin R06-02 until that validation is complete or an explicit review accepts the outstanding test limitation.
