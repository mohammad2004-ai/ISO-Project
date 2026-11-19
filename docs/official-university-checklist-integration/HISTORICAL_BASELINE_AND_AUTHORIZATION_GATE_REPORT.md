# Historical Health Center Baseline & Authorization Gate Report (DEV-07)

**Scope:** Non-authoritative historical intelligence preservation (`institutional_historical_records`) and Current-Cycle Audit Authorization Gate (`audit_authorization_gates`) enforced across PostgreSQL, .NET services ([InstitutionalChecklistService.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/InstitutionalChecklistService.cs)), and React UI ([AuditChecklistModal.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AuditChecklistModal.tsx)).

---

## 1. Seeded Historical Health Center Baseline Records (7 Records)

All 7 archive records are constrained at PostgreSQL level by `CONSTRAINT chk_inst_hist_weight CHECK (evidence_weight IN ('HistoricalBaselineOnly'))` and exposed strictly as read-only baseline context — never auto-filling current question assessments (`NotAssessed` remains default):

| Record Code | Classification | Form / Date | Key Governance & Sign-Off Gaps Documented |
|---|---|---|---|
| `TOP-0563` | `HistoricalPhysicalScan` | `ZU/QP02F004 + ZU/QP02F003 + Improvement Plan` / `2026-05-11` | Physical scan page 2 signed by Auditor & Entity Representative while Team Lead signature cell is BLANK; page 3 contains 5 handwritten gap notes across `A07,A08,A09,H01,H02,H03,H04` despite `NC=0` on page 1. |
| `TOP-0564` | `HistoricalReportDraft` | `ZU/QP02F004 Rev 01` / `2026-05-11` | Reports `NC=0` (Full Compliance) with 3 recommendations while omitting physical handwritten page-3 gaps. |
| `TOP-0585` | `HistoricalImprovementPlan` | `Improvement Plan Matrix` / `2026-05-11` | Tracks only recommendations #1 and #2 with zero closure verification artifacts; rows 3–6 blank. |
| `TOP-1556` | `UnsignedDraftSOP` | `ZU/QP 75 Rev 00` / `2026-03-15` | Clause 7 approval block is blank/unsigned; invalid as ratified normative evidence until signed. |
| `TOP-0365` | `HistoricalAnnualProgramme` | `ZU/QP02F002` / `2026-04-16` | Approved historical `2025/2026` annual programme (Presidency Diwan #5006, May 4–11, 2026) — historical reference only; cannot authorize `2026/2027`+ cycles. |
| `TOP-0367` | `UniversityHistoricalReport` | `Management Review Report` / `2026-05-17` | Signed university-wide `2025-2026` summary report across `A03,A04,A07,A08,A09` documenting institutional findings and CAPA follow-up cadence. |
| `TOP-0876` | `ObsoleteTemplate` | `ZU/QP02F003 Rev 00` / `Historical` | Obsolete Corona-era spreadsheet form requiring formal archival retirement under Document Control (`A03-Q02`). |

---

## 2. Current Audit Authorization Gate (`TOP-0365` & `2025-2026` Reuse Prevention)

1. **Default Safe State:** Every audit begins with `authorizationStatus = 'PendingCurrentAuthorization'` and links `historicalReferenceCode = 'TOP-0365'` purely for historical provenance.
2. **Authorized Gate States:** `PendingCurrentAuthorization`, `AuthorizedByReference`, `DiagnosticPreAuditOnly`.
3. **Database Forgery Guard (`chk_audit_auth_gate_no_top0365_forgery`):** PostgreSQL rejects any insert/update attempting to set `programme_reference_code` to `'TOP-0365'` or `'TOP0365'`.
4. **Application & UI Guards:**
   - [InstitutionalChecklistService.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/InstitutionalChecklistService.cs) (`UpdateAuthorizationGateAsync`) rejects `'TOP-0365'` / `'TOP0365'` and `'2025-2026'` / `'2025/2026'` in both `ProgrammeReferenceCode` and `CycleLabel` with HTTP `400 Bad Request`.
   - [AuditChecklistModal.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AuditChecklistModal.tsx) displays an inline bilingual warning as soon as `TOP-0365` is entered and blocks silent impersonation.
   - Verified in unit tests (`Dev07OfficialChecklistTests`), Vitest (`AuditChecklistModal.test.tsx`), PostgreSQL integration tests (`Dev07PostgreSqlChecklistIntegrationTests`), and Chromium E2E (`06-official-checklist-and-report-alignment.spec.ts`).

