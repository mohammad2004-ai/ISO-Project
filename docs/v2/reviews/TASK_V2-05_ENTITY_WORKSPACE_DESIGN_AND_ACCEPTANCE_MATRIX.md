# TASK V2-05 — Entity Workspace Design & Acceptance Matrix

**Branch:** `v2/planning`  
**Frozen V1 Baseline (`main`):** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`  

---

## 1. Information Architecture & Cluster Design

Rather than cloning 16 identical dashboards or collapsing colleges into one generic `COLLEGES` view, `V2EntityWorkspace.tsx` + `collegeProfiles.ts` + `entityExperiences.ts` organize the 23 operational entities into:
- **16 Independent Zarqa University Colleges** grouped across 6 academic clusters (`humanities_sharia`, `economics_law_media_arts`, `medical_health`, `science_it_engineering`, `graduate_studies`, `technical_college`), each operating against its own `OrganizationalUnit.Id` and sharing the approved `COLLEGES` (`13/32/36`) institutional catalogue without inventing departments or ISO clauses.
- **7 Service & Administrative Entities** (`HEALTH_CENTER`, `LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN`), each bound to its own source-backed PDF catalogue (`13/31/36`, `13/31/35`, `12/30/34`, `13/30/36`, `13/30/36`, `13/29/34`, `12/27/32`).
- **4 Operational Sub-Tabs per Entity/College:**
  1. `v2-subtab-overview`: Entity identity, cluster focus, governance owner, evidence focus, report emphasis, live KPIs, and `+ Schedule Audit`.
  2. `v2-subtab-audits`: Unit-isolated audits with `Promote`, `Collect`, `Transition`, `Scope`, `Checklist`, `Evidence`, `Findings/CAP`, `AI Review`, and `Report` actions.
  3. `v2-subtab-checklist`: Server-loaded applicable domains, questions, and required evidence (`fetchEntityRequirementsGuide`).
  4. `v2-subtab-policies`: Live entity-scoped policies (`fetchPolicies`) and representative submissions (`listSubmissions`).

---

## 2. 16-College Workspace Acceptance Matrix

| # | Official Arabic Name | Official English Name | Code | Cluster | Catalogue | Workspace & Sub-Tabs | Backend Isolation |
|---:|---|---|---|---|---|---|---|
| 1 | كلية الشريعة | Faculty of Sharia | `FAC_SHARIA` | Sharia & Humanities | `13/32/36` | Implemented | Enforced by `UnitId` |
| 2 | كلية الآداب | Faculty of Arts | `FAC_ARTS` | Sharia & Humanities | `13/32/36` | Implemented | Enforced by `UnitId` |
| 3 | كلية الاقتصاد والعلوم الإدارية | Faculty of Economics and Administrative Sciences | `FAC_ECON_ADMIN` | Business, Law, Media & Arts | `13/32/36` | Implemented | Enforced by `UnitId` |
| 4 | كلية العلوم التربوية | Faculty of Educational Sciences | `FAC_EDU` | Sharia & Humanities | `13/32/36` | Implemented | Enforced by `UnitId` |
| 5 | كلية الحقوق | Faculty of Law | `FAC_LAW` | Business, Law, Media & Arts | `13/32/36` | Implemented | Enforced by `UnitId` |
| 6 | كلية الفنون والتصميم | Faculty of Arts and Design | `FAC_ARTS_DESIGN` | Business, Law, Media & Arts | `13/32/36` | Implemented | Enforced by `UnitId` |
| 7 | كلية الإعلام | Faculty of Media | `FAC_MEDIA` | Business, Law, Media & Arts | `13/32/36` | Implemented | Enforced by `UnitId` |
| 8 | كلية طب الأسنان | Faculty of Dentistry | `FAC_DENTISTRY` | Medical & Health | `13/32/36` | Implemented | Enforced by `UnitId` |
| 9 | كلية الصيدلة | Faculty of Pharmacy | `FAC_PHARMACY` | Medical & Health | `13/32/36` | Implemented | Enforced by `UnitId` |
| 10 | كلية التمريض | Faculty of Nursing | `FAC_NURSING` | Medical & Health | `13/32/36` | Implemented | Enforced by `UnitId` |
| 11 | كلية العلوم الطبية المساندة | Faculty of Allied Medical Sciences | `FAC_ALLIED_MEDICAL` | Medical & Health | `13/32/36` | Implemented | Enforced by `UnitId` |
| 12 | كلية العلوم | Faculty of Science | `FAC_SCIENCE` | Science, IT & Eng | `13/32/36` | Implemented | Enforced by `UnitId` |
| 13 | كلية تكنولوجيا المعلومات | Faculty of Information Technology | `FAC_IT` | Science, IT & Eng | `13/32/36` | Implemented | Enforced by `UnitId` |
| 14 | كلية الهندسة التكنولوجية | Faculty of Technological Engineering | `FAC_TECH_ENG` | Science, IT & Eng | `13/32/36` | Implemented | Enforced by `UnitId` |
| 15 | كلية الدراسات العليا | Faculty of Graduate Studies | `FAC_GRADUATE_STUDIES` | Graduate Studies | `13/32/36` | Implemented | Enforced by `UnitId` |
| 16 | الكلية التقنية | Zarqa Technical College | `FAC_TECHNICAL_COLLEGE` | Technical & Applied | `13/32/36` | Implemented | Enforced by `UnitId` |

---

## 3. Non-College Operational Entities Matrix

| Code | Arabic Name | English Name | Catalogue | Workspace & Sub-Tabs | Notes |
|---|---|---|---|---|---|
| `HEALTH_CENTER` | المركز الصحي | Health Center | `13/31/36` | Implemented | V1 Pilot + V2 preserved |
| `LIBRARY` | المكتبة المركزية | Central Library | `13/31/35` | Implemented | `LIB-03`/`LIB-04` labels preserved verbatim |
| `COMPUTER_CENTER` | مركز الحاسوب | Computer Center | `12/30/34` | Implemented | Live backend & E2E |
| `ADMISSIONS_REGISTRATION` | القبول والتسجيل | Admissions & Registration | `13/30/36` | Implemented | Live backend & E2E |
| `PROCUREMENT` | المشتريات واللوازم | Procurement & Supplies | `13/30/36` | Implemented | Live backend & E2E |
| `SCIENTIFIC_RESEARCH` | البحث العلمي | Scientific Research Deanship | `13/29/34` | Implemented | Live backend & E2E |
| `PRESIDENCY_DIWAN` | ديوان الرئاسة | Presidency Diwan | `12/27/32` | Implemented | Live backend & E2E |
