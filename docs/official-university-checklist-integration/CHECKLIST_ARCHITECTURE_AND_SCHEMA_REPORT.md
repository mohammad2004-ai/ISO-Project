# DEV-07 Official University Checklist Architecture & Schema Report

**Phase:** ZU-ISO-System — Official University Audit Checklist Integration & Reporting Alignment (DEV-07)  
**Target Standard / Book:** Zarqa University Approved Internal Audit Instruction Book (`كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1).pdf` / `OFFICIAL_UNIVERSITY_CHECKLIST_MASTER_AR.csv`)  
**Migration Script:** [DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_MIGRATION.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/database/migrations/DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_MIGRATION.sql)  
**Rollback Script:** [DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_ROLLBACK.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/database/migrations/DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_ROLLBACK.sql)

---

## 1. Architectural Separation Principle (Zero ISO Normative Fabrication)

A core governance requirement of DEV-07 is that Zarqa University's internal-audit book questions, domains, and required evidence items are **institutional audit criteria**, NOT normative clauses of ISO 21001:2025 or ISO 9001:2015:

1. `iso_standards`, `iso_clauses`, and `iso_requirements` remain untouched as official ISO normative catalogs (`ISO 21001:2025` stays at `0` requirements until formally imported/ratified).
2. DEV-07 introduces a dedicated, versioned institutional schema (`institutional_*` + `audit_checklist_*` + `audit_authorization_gates` + `official_audit_report_recommendations`).
3. Advisory ISO mappings on institutional questions and required evidence items are stored strictly as informative strings in `iso_clause_hint` (e.g., `'Advisory hint: ISO 21001 Cl. 5.3'`), never written into `iso_requirements`.
4. To support findings raised directly from an official book question without forcing fake ISO clause links, `public.audit_findings` was extended cleanly:
   - Added nullable column `checklist_question_id UUID NULL REFERENCES public.institutional_checklist_questions(id) ON DELETE RESTRICT`.
   - Altered `iso_requirement_id` to nullable (`DROP NOT NULL`).
   - Added constraint `chk_audit_findings_req_or_question CHECK (iso_requirement_id IS NOT NULL OR checklist_question_id IS NOT NULL)`.

---

## 2. Database Schema Summary (12 New Tables + 2 Altered Tables)

### 2.1 Versioned Catalog & Baseline Tables (Read-Only for Application Roles)

| Table | Seeded Rows | Purpose & Key Constraints |
|---|---:|---|
| `public.institutional_checklists` | 1 | Checklist header (`ZU_OFFICIAL_INTERNAL_AUDIT_BOOK`, v`1.0`, SHA-256 `4ce12c9bbb681225e9c49c75cc97d51c0ac9e29f4c7238327afe5ad8ecbe4734`, `chk_inst_checklist_status IN ('Draft','Approved','Superseded')`). |
| `public.institutional_audit_domains` | 13 | `9` Shared (`A01`–`A09`, `domain_scope='Shared'`, `applicable_unit_code IS NULL`) + `4` `HEALTH_CENTER` (`H01`–`H04`, `domain_scope='UnitSpecific'`, `applicable_unit_code='HEALTH_CENTER'`). Enforced by `chk_inst_domain_unit_consistency`. |
| `public.institutional_checklist_questions` | 31 | `24` Shared + `7` `HEALTH_CENTER` questions ordered by `sequence_in_domain` and `sequence_global` (`1..31`). |
| `public.institutional_required_evidence_items` | 36 | `28` Shared + `8` `HEALTH_CENTER` required evidence items (`A01-E01`..`H04-E02`). |
| `public.institutional_question_required_evidence` | 90 | Domain-scoped M:N bridge linking each question to all required evidence items in its own domain (`uq_inst_q_req_ev`). |
| `public.institutional_historical_records` | 7 | Verified `HEALTH_CENTER` historical baseline records (`TOP-0563`, `TOP-0564`, `TOP-0585`, `TOP-1556`, `TOP-0365`, `TOP-0367`, `TOP-0876`) constrained to `evidence_weight IN ('HistoricalBaselineOnly')`. |

### 2.2 Per-Audit Execution, Governance & Reporting Tables (`SELECT, INSERT, UPDATE`)

| Table | Purpose & Key Constraints |
|---|---|
| `public.audit_checklist_assessments` | Per-audit, per-question status & observation (`uq_audit_checklist_assessment UNIQUE (audit_id, question_id)`). Default status `'NotAssessed'`; constrained strictly to `CHECK (assessment_status IN ('NotAssessed', 'مطابق', 'غير مطابق'))` and `human_verification_status IN ('PendingHumanReview', 'HumanVerified')`. |
| `public.audit_checklist_evidence_slot_observations` | Per-audit status & auditor notes per required evidence item (`uq_audit_checklist_slot_obs`), with `slot_condition IN ('NotSubmitted', 'Submitted', 'Missing', 'Outdated', 'DraftUnsigned', 'Verified')`. |
| `public.audit_checklist_evidence_links` | Non-destructive mapping between required evidence slots and uploaded `evidence_versions`. Partial unique index `uq_audit_checklist_ev_link_active` enforces uniqueness on `(audit_id, required_evidence_item_id, evidence_version_id) WHERE is_active = TRUE`. |
| `public.audit_checklist_finding_links` | Explicit link table `(audit_id, question_id, audit_finding_id)` with `uq_audit_checklist_finding_link` connecting checklist questions to CAP findings. |
| `public.audit_authorization_gates` | Per-audit current-cycle authorization status (`PendingCurrentAuthorization | AuthorizedByReference | DiagnosticPreAuditOnly`), with DB constraint `chk_audit_auth_gate_no_top0365_forgery` blocking `'TOP-0365'` / `'TOP0365'` as a current programme reference. |
| `public.official_audit_report_recommendations` | Standalone or checklist-linked Section 7 recommendations (`provenance IN ('ManualStandalone', 'ChecklistLinked')`), decoupled from `audit_findings` so Section 7 populates even when NCs = 0. |

### 2.3 `official_audit_reports` Alterations

Added `institutional_rating_ar`, `institutional_rating_en`, `checklist_id`, and `checklist_version`, constrained by:
`chk_official_report_institutional_rating_ar CHECK (institutional_rating_ar IS NULL OR institutional_rating_ar IN ('ممتاز', 'جيد جداً', 'جيد', 'مقبول', 'ضعيف'))`.

---

## 3. Immutability & Least-Privilege PostgreSQL Controls

1. **Destructive Delete Prevention Trigger:** `public.fn_dev07_prevent_destructive_delete()` is attached as `BEFORE DELETE` on 7 governance tables (`institutional_checklists`, `institutional_historical_records`, `audit_checklist_assessments`, `audit_checklist_evidence_links`, `audit_checklist_finding_links`, `audit_authorization_gates`, `official_audit_report_recommendations`), raising `DEV07_DESTRUCTIVE_DELETE_FORBIDDEN`. Soft-deactivation (`is_active = FALSE`) is used where unlink/remove workflows are authorized for `ROLE_QUALITY_MANAGER`.
2. **Least-Privilege Grants:** `zu_iso_user` and `zu_iso_test_user` hold `SELECT`-only on the 6 catalog/historical tables and `SELECT, INSERT, UPDATE` (no `DELETE`, no `TRUNCATE`) on the 6 operational tables.

