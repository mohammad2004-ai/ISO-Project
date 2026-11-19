# Application Checklist Traceability Report

**Repository:** `C:\Users\moham\Desktop\ISO Frontend`  
**Target Unit:** `HEALTH_CENTER` (`المركز الصحي`)  
**V1 Operational Role:** `ROLE_QUALITY_MANAGER`  
**Audit Reference:** Official University Instruction Book (`كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1).pdf` — `13` Domains / `31` Questions / `36` Required Evidence Items) vs. System Database Seed, Backend API/Services, and React UI.

---

## 1. Executive Traceability Finding

Currently, **the application does NOT represent Zarqa University's 13-domain / 31-question / 36-evidence official institutional checklist as first-class domain entities or seeded requirements**. Instead, the platform implements a **clause-centric ISO requirements engine** (`IsoStandard` -> `IsoClause` -> `IsoRequirement`) in which:

1. Only **`ISO_9001_2015`** has seeded clauses (`5` clauses: `4.1, 5.2, 7.5, 8.5, 9.2`) and seeded requirements (`5` requirements) in [init_schema_and_seed.sql](file:///c:/Users/moham/Desktop/ISO%20Frontend/scripts/init_schema_and_seed.sql#L260-L275).
2. **`ISO_21001_2025`** is seeded solely as an empty standard header (`0` clauses, `0` requirements) in [add_iso_21001.sql](file:///c:/Users/moham/Desktop/ISO%20Frontend/scripts/add_iso_21001.sql).
3. Selecting `ISO_21001_2025` for a `HEALTH_CENTER` audit therefore results in **hard failure at Transition `T-04` (`Assessment -> QualityReview`)** inside [AuditService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L1121-L1126) with `CatalogEmptyOrMissing` (`IsoRequirements.Count == 0`) unless clauses/requirements exist and the catalog is ratified.

---

## 2. End-to-End Traceability Comparison Across System Layers

| Capability / Official Concept | Official Instruction Book Requirement | Observed System Implementation | Traceability Gap / Classification |
| --- | --- | --- | --- |
| **1. Checklist Taxonomy (`A01–A09` & `H01–H04`)** | Two-tier university model: `9` Shared domains (`24` Qs / `28` Evs) + `4` Health Center domains (`7` Qs / `8` Evs) = `31` Qs / `36` Evs. | Only `IsoClause` and `IsoRequirement` tables exist ([Entities.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/Entities/Entities.cs#L1-L150)). No entity models `Domain` (`Shared` vs `UnitSpecific`), `ChecklistQuestion`, or `RequiredEvidenceItem`. | **Structural Gap — Abstracted Under ISO Clauses Only** |
| **2. Seeded Standard Content (`ISO 9001` vs `ISO 21001`)** | Audits in 2026 checklists (`ZU/QP02F003`, `TOP-0367`, `TOP-0376`) run against **`ISO 21001:2025`** plus the university domains. | [init_schema_and_seed.sql](file:///c:/Users/moham/Desktop/ISO%20Frontend/scripts/init_schema_and_seed.sql#L260-L275) seeds `ISO_9001_2015` (`5` clauses, `5` reqs); [add_iso_21001.sql](file:///c:/Users/moham/Desktop/ISO%20Frontend/scripts/add_iso_21001.sql) seeds `ISO_21001_2025` with **`0` clauses and `0` requirements**. | **Critical Seed Gap — `ISO_21001_2025` Empty (`0` Reqs)** |
| **3. Standards Catalog Administration (`POST`/Seeding)** | Needs authoritative import/ratification of the 31 university questions and ISO 21001 requirements. | [StandardsController.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/StandardsController.cs#L1-L136) exposes catalog read + ratification workflows; it has **no HTTP `POST` endpoint** to create `IsoClause` or `IsoRequirement` rows from the UI ([StandardsCatalogView.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/standards/StandardsCatalogView.tsx#L1-L150)). | **Workflow Gap — Read/Ratify Only in UI/API** |
| **4. Audit Scoping Screen** | Quality Manager selects unit (`HEALTH_CENTER`) and checks applicability across Shared (`A01–A09`) + HC-Specific (`H01–H04`) items. | [AuditScopeModal.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AuditScopeModal.tsx#L1-L320) classifies `IsoRequirement` rows `1:1` as `Applicable` or `NotApplicable` (with justification `>= 5` chars enforced in [AuditService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L1221-L1242)). | **Partial Behavioral Match — Works on Seeded ISO Requirements, Not 31 Qs** |
| **5. Compliance Rating (`مطابق` / `غير مطابق`) per Question** | Official checklist & `ZU/QP02F003` evaluate each question (`مطابق` / `غير مطابق` + notes + evidence). | No per-question compliance state (`مطابق`/`غير مطابق`/`ناقص`) exists in UI or DB. Compliance is tracked indirectly via Requirement Scope (`Applicable`/`NotApplicable`) + Evidence Mapping sufficiency (`Sufficient` / `Insufficient`) + Formal Findings (`NonConformance`). | **Behavioral Mapping Difference — Indirect Via Evidence & Findings** |
| **6. Required Evidence Artifacts (`36` Types)** | Exact named evidence items (`نسخة الهيكل المعتمد`, `بطاقات الوصف الوظيفي`, `تقارير KPI`, `تقرير SWOT`, `سجلات التعقيم`, `سجلات التخلص`, `تقارير التفتيش`, etc.). | [EvidenceService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L1-L120) supports document upload, SHA-256 integrity, security scanning (`Passed`/`Failed`/`Quarantined`), and mapping evidence files to `IsoRequirement` IDs (NOT typed 36-item slots). | **Partial Match — Generic File Upload/Mapping Supported; No Typed Required-Evidence Slots** |
| **7. Policies & Governance Docs** | Policies (`ZU/POL/QA001/V1`, `ZU/QP 75`, `ZU/QP40–44`, etc.) must be controlled, reviewed, signed, and versioned. | [PolicyService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/PolicyService.cs#L1-L150) & [PolicyManagerView.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/policies/PolicyManagerView.tsx#L1-L150) provide policy drafting, submission, Quality Manager approval (`Active`), archival, and audit linkage. | **Strong Governance Foundation (Policies Managed, Pending Content Ingestion)** |
| **8. Findings & Corrective Actions (`CAPA`)** | Formal NCs (`ZU/QP05F001`), Observations/OFIs, Recommendations, and Improvement Plan (`TOP-0585`). | [AuditFindingsCapModal.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AuditFindingsCapModal.tsx#L1-L250) & [QualityManagerAuditList.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/QualityManagerAuditList.tsx#L1-L150) manage `NonConformance`, `Observation`/`OFI` findings, root cause, corrective actions, verification, and closure. | **Strong Workflow Match (Minor UI Bug in Report Sec. 5 — See Report 7)** |
| **9. 10-Section Audit Report Generation** | `10`-section institutional report template (PDF pp. 6–8). | Implemented across [AuditReportDtos.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/AuditReportDtos.cs#L1-L272), [AuditReportService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditReportService.cs#L1-L914), and [AuditReportModal.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/audits/AuditReportModal.tsx#L1-L563). | **Implemented with Specific Section Mismatches (Detailed in Report 7)** |

---

## 3. Domain-Level Mapping: 13 Official Domains vs. System Coverage

| Domain ID | Domain (`AR`) | Questions / Evidence | Current System Representation under `ISO_9001_2015` (5 Seeded Reqs) | Gap Under `ISO_21001_2025` (`add_iso_21001.sql`) |
| :--- | --- | :---: | --- | --- |
| **`A01`** | الهيكل التنظيمي | `3` Q / `4` Ev | Not explicitly modeled (partially adjacent to `4.1` context) | `0` clauses seeded |
| **`A02`** | الوصف الوظيفي | `3` Q / `3` Ev | Not seeded (`7.1.2`/`7.2` Competence absent from 5 seed rows) | `0` clauses seeded |
| **`A03`** | ضبط الوثائق والسجلات | `3` Q / `4` Ev | Partially mapped via `ISO_9001_2015` Clause `7.5` (`Documented Information`) | `0` clauses seeded |
| **`A04`** | الخطة الاستراتيجية | `3` Q / `3` Ev | Partially adjacent to `4.1` (`Organizational Context`) & `5.2` (`Policy`) | `0` clauses seeded |
| **`A05`** | مؤشرات الأداء | `3` Q / `3` Ev | Not seeded (`9.1` Monitoring & KPI evaluation missing) | `0` clauses seeded |
| **`A06`** | تحليل SWOT | `2` Q / `2` Ev | Partially adjacent to `4.1` (`Context of Organization`) | `0` clauses seeded |
| **`A07`** | إدارة المخاطر | `2` Q / `3` Ev | Not seeded (`6.1` Risk/Opportunities missing) | `0` clauses seeded |
| **`A08`** | التدريب والكفاءة | `2` Q / `3` Ev | Not seeded (`7.2` Competence/Training missing) | `0` clauses seeded |
| **`A09`** | الشكاوى ورضا المستفيدين | `3` Q / `3` Ev | Not seeded (`9.1.2` Beneficiary Satisfaction missing; `8.5` is generic production/service) | `0` clauses seeded |
| **`H01`** | السلامة الصحية | `2` Q / `2` Ev | Partially adjacent to `8.5` (`Service Provision`); no health-safety checklist questions | `0` clauses seeded |
| **`H02`** | مكافحة العدوى | `2` Q / `2` Ev | **No representation** (no sterilization / infection control items) | `0` clauses seeded |
| **`H03`** | الطوارئ | `2` Q / `2` Ev | **No representation** (no emergency plan / drill items) | `0` clauses seeded |
| **`H04`** | إدارة النفايات الطبية | `1` Q / `2` Ev | **No representation** (no medical waste disposal / inspection items) | `0` clauses seeded |

---

## 4. Technical Impact & Separation of V1 vs. Post-V1 Architecture

1. **Why V1 Pilot Operation Currently Depends on Controlled `ISO_9001_2015` vs. Checklist Authoring:**
   - Because `ISO_21001_2025` has `0` seeded requirements ([add_iso_21001.sql](file:///c:/Users/moham/Desktop/ISO%20Frontend/scripts/add_iso_21001.sql)), `ValidateScopeCoverageCoreAsync` in [AuditService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L1121-L1126) rejects `T-04` (`Assessment -> QualityReview`) whenever an audit targets `ISO_21001_2025`.
   - Even if all `31` official questions were imported as `IsoRequirement` rows under `ISO_21001_2025` (or an institutional profile), `ValidateScopeCoverageCoreAsync` checks `CatalogRatifications` + SHA-256 catalog fingerprint ([AuditService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L1099-L1156)). Uncontrolled post-seed SQL edits would invalidate the ratification hash unless ratified afterward.
2. **Design Path Without Modifying V1 Scope Today (Future Controlled Enhancement vs. Immediate Audit Prep):**
   - **Immediate Audit Preparation (`HEALTH_CENTER` Operational Readiness):** Use `OFFICIAL_UNIVERSITY_CHECKLIST_MASTER_AR.csv` (`31` Qs / `36` Evs) as the authoritative institutional audit checklist and remediate the missing Health Center physical evidence artifacts first.
   - **Application Alignment Enhancement (Separate Development Phase):** Seed `ISO_21001_2025` clauses and all `31` domain-tagged checklist items cleanly via an idempotent migration + ratification, add per-question evaluation state (`مطابق` / `غير مطابق` / `ملاحظات`), and expose typed evidence expectations (`36` items) in the Quality Manager audit workspace.

