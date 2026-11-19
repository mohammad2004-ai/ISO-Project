# Health Center Official University Checklist Integration Report (DEV-07)

**Target Pilot Unit:** `HEALTH_CENTER`  
**Operational Role:** `ROLE_QUALITY_MANAGER`  
**Seeded Catalog Source:** `ZU_OFFICIAL_INTERNAL_AUDIT_BOOK` v`1.0`

---

## 1. Domain & Question Coverage Verification (13 Domains / 31 Questions / 36 Required Evidence Items)

Verified live against PostgreSQL 18.6 (`zu_iso_test_db` on isolated port `55436`) via SQL count queries, .NET integration tests ([Dev07PostgreSqlChecklistIntegrationTests.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/Dev07PostgreSqlChecklistIntegrationTests.cs)), and Playwright E2E ([06-official-checklist-and-report-alignment.spec.ts](file:///C:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/06-official-checklist-and-report-alignment.spec.ts)):

| Scope | Domain Codes | Domains | Questions | Required Evidence Items |
|---|---|---:|---:|---:|
| **Shared Domains (All University Units)** | `A01`–`A09` | 9 | 24 | 28 |
| **Health Center Annex (`HEALTH_CENTER`)** | `H01`–`H04` | 4 | 7 | 8 |
| **Total Active `HEALTH_CENTER` Checklist** | `A01`–`H04` | **13** | **31** | **36** |

- **Question-to-Evidence Links (`institutional_question_required_evidence`):** **90** domain-scoped M:N links verified in PostgreSQL (`INSERT 0 90`).

### Domain List
- **Shared (`Shared`, `applicable_unit_code = NULL`):** `A01` الهيكل التنظيمي, `A02` الوصف الوظيفي, `A03` ضبط الوثائق والسجلات, `A04` الخطة الاستراتيجية, `A05` مؤشرات الأداء, `A06` تحليل SWOT, `A07` إدارة المخاطر, `A08` التدريب والكفاءة, `A09` الشكاوى ورضا المستفيدين.
- **Health Center (`UnitSpecific`, `applicable_unit_code = 'HEALTH_CENTER'`):** `H01` السلامة الصحية, `H02` مكافحة العدوى, `H03` الطوارئ, `H04` إدارة النفايات الطبية.

---

## 2. Strictly Binary Official Book Grading + Default `NotAssessed`

- Every question initializes to `assessmentStatus = 'NotAssessed'`, never pre-filled as `مطابق` and never auto-populated from `TOP-0563` / `TOP-0564`.
- Allowed statuses are strictly `'NotAssessed'`, `'مطابق'`, and `'غير مطابق'`.
- Submitting `'NotApplicable'` (or any non-catalog status) is rejected at both the service validation layer (`Dev07OfficialChecklistTests` & UI radio-style/button toggle `AuditChecklistModal`) and PostgreSQL `CHECK` constraint `chk_audit_checklist_assessment_status`.
- Workspace summary counters (`totalQuestions: 31`, `assessedCount`, `compliantCount`, `nonCompliantCount`, `notAssessedCount`, `compliancePercentOfAssessed`, `compliancePercentOfTotal`, `isComplete`) keep assessed progress distinct from unassessed questions (`NotAssessed`).

---

## 3. Evidence Linking, Slot Observations & Finding/CAP Traceability

1. **Evidence Slot Condition Tracking:** Each of the 36 required evidence slots maintains `slotCondition` (`NotSubmitted`, `Submitted`, `Missing`, `Outdated`, `DraftUnsigned`, `Verified`), `observationNote`, and active linked `evidence_versions`.
2. **Evidence Version Linking (`POST .../link-evidence`, `DELETE .../evidence-links/{linkId}`):** `ROLE_QUALITY_MANAGER` links existing uploaded evidence versions belonging to the same audit cleanly; unlinking deactivates `is_active = FALSE` without violating append-only `DELETE` triggers.
3. **Finding & CAP Creation from Questions (`POST .../questions/{questionId}/findings`):** Findings raised directly from checklist questions persist with `checklist_question_id` populated and `iso_requirement_id = NULL` (no fabricated ISO clauses), appear in both the Checklist Question Card and [AuditFindingsCapModal.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AuditFindingsCapModal.tsx), and support existing sequential CAP corrective-action workflows.
4. **Cross-Unit Governance Preservation:** All checklist mutations (`PUT`/`POST`/`DELETE`) require `ROLE_QUALITY_MANAGER` and reject non-`HEALTH_CENTER` units via `InstitutionalCompliancePolicy` V1 pilot-unit enforcement, returning `403` for non-QM users and non-pilot units.

