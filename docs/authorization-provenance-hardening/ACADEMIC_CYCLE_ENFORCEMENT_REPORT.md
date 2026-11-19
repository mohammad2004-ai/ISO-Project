# DEV-09 — Exact Academic Cycle Enforcement Report

**Authoritative Cycle Configured:** `2026/2027`  
**Config Key:** `ACTIVE_ACADEMIC_CYCLE`

---

## 1. Dual-Layer Configuration Architecture

DEV-09 separates **authoritative active cycle resolution** from legacy `audit_cycles` scheduling fixtures so operational authorization cannot drift or fall back to historical cycles:

1. **Application Configuration (`backend/ZU.IsoSystem.Api/appsettings.json` & `InstitutionalAuthorizationSettings.cs`):**
   - Binds section `InstitutionalAuthorization:ActiveAcademicCycle = "2026/2027"`.
   - Registered in `Program.cs` via `Configure<InstitutionalAuthorizationSettings>`.
2. **PostgreSQL Configuration Table (`public.institutional_cycle_config`):**
   - Primary key `config_key` (`'ACTIVE_ACADEMIC_CYCLE'`), `config_value` (`'2026/2027'`), `is_active = TRUE`.
   - Constrained by `chk_institutional_cycle_config_format` (`config_value ~ '^\d{4}/\d{4}$'`, explicitly rejecting `%2025/2026%` and `%2024/2025%`).
   - Read by `public.fn_dev09_get_active_academic_cycle()` inside triggers (`trg_dev09_enforce_auth_gate_invariants`, `trg_official_report_require_authorized_gate`, `trg_audit_closure_require_authorized_gate`).

## 2. Fail-Closed Resolution Rules

Implemented in `AuditAuthorizationGatePolicy.ResolveValidatedActiveAcademicCycleAsync` and `fn_dev09_get_active_academic_cycle()`:

- If `institutional_cycle_config` row `'ACTIVE_ACADEMIC_CYCLE'` is **missing** or `is_active = FALSE` -> fail closed (`TransitionValidationException` / `SQLSTATE 23514 DEV09_ACTIVE_CYCLE_UNCONFIGURED`).
- If `config_value` does **not** match `^\d{4}/\d{4}$` -> fail closed (`DEV09_ACTIVE_CYCLE_INVALID_FORMAT`).
- If `endYear != startYear + 1` or `startYear < 2026` (or `IsHistoricalCycleLabel` matches `2025/2026` / `2024/2025`) -> fail closed (`DEV09_ACTIVE_CYCLE_HISTORICAL_OR_INVALID`).
- If both `InstitutionalAuthorizationSettings` and `institutional_cycle_config` are present and **disagree** -> fail closed (`TransitionValidationException`).

## 3. Exact Format & Input Validation Matrix

`ValidateCycleFormat(rawCycleLabel, expectedActiveCycle)` rejects:

| Input | Outcome | Reason |
|---|---|---|
| `"2026/2027"` | **Accepted** | Exact match against configured `ACTIVE_ACADEMIC_CYCLE`. |
| `"2025/2026"`, `"2024/2025"` | **Rejected** | Historical archived cycle (`IsHistoricalCycleLabel`). |
| `"2027/2028"` | **Rejected** | Future/non-active cycle mismatch against `"2026/2027"`. |
| `"2026-2027"`, `"2026 / 2027"`, `"2026 2027"` | **Rejected** | Internal dashes/spaces forbidden before regex match. |
| `"2025-2026"`, `"TOP-0365"` | **Rejected** | Historical digits/reference blocked. |
| `""`, `null`, `"   "` | **Rejected** | Missing active academic cycle label. |

Verified by offline test `ExactAcademicCycleEnforcement_RejectsWrongCyclesAndFormattingVariants`, fail-closed config test `FailClosed_WhenActiveAcademicCycleConfigIsMissing_Inactive_Historical_OrMismatched`, and live PostgreSQL integration test `PostgreSql_EnforcesCycleConfig_Provenance_Immutability_Freeze_AndSnapshotBinding`.

