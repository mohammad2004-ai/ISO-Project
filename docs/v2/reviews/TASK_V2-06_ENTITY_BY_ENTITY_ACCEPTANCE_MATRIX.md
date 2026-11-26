# TASK V2-06 — Entity-by-Entity Acceptance Matrix (All 23 Operational Entities)

Every one of the **23** verified operational entities (`16` official colleges + `7` administrative/service entities) was tested across backend integration, frontend unit/component, and live Playwright E2E suites. Structural non-operational units (`PRESIDENCY`, `DEAN_QUALITY`) are excluded from operational workspaces and verified blocked (`400`/`403`) on operational mutations.

| # | Code | Arabic Name | English Name | Workspace & QM Nav | Rep Access & Isolation | Backend Data & Guide | Audit/Evidence/Submission/Report | Backend / FE / E2E Evidence | Status |
| :-: | :--- | :--- | :--- | :-: | :-: | :-: | :-: | :--- | :--- |
| 1 | `FAC_SHARIA` | كلية الشريعة | Faculty of Sharia | Yes | `9908` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2QualityManager*`, `V2EntityWorkspace.test`, E2E `11`,`13` | **Accepted** |
| 2 | `FAC_ARTS` | كلية الآداب | Faculty of Arts | Yes | `9909` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2InstitutionalAuth*`, Rehearsal, E2E `11`,`12`,`13`,`14` | **Accepted** |
| 3 | `FAC_ECON_ADMIN` | كلية الاقتصاد والعلوم الإدارية | Faculty of Economics and Administrative Sciences | Yes | `9910` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2MultiEntity*`, `V2EntityWorkspace.test`, E2E `11`,`13` | **Accepted** |
| 4 | `FAC_EDU` | كلية العلوم التربوية | Faculty of Educational Sciences | Yes | `9911` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2MultiEntity*`, `V2EntityWorkspace.test`, E2E `11`,`13` | **Accepted** |
| 5 | `FAC_LAW` | كلية الحقوق | Faculty of Law | Yes | `9912` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2MultiEntity*`, `V2EntityWorkspace.test`, E2E `11`,`13` | **Accepted** |
| 6 | `FAC_ARTS_DESIGN` | كلية الفنون والتصميم | Faculty of Arts and Design | Yes | `9913` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2MultiEntity*`, `V2EntityWorkspace.test`, E2E `11`,`13` | **Accepted** |
| 7 | `FAC_MEDIA` | كلية الإعلام | Faculty of Media | Yes | `9914` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2MultiEntity*`, `V2EntityWorkspace.test`, E2E `11`,`13` | **Accepted** |
| 8 | `FAC_DENTISTRY` | كلية طب الأسنان | Faculty of Dentistry | Yes | `9915` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2QualityManager*`, E2E `11`,`13` | **Accepted** |
| 9 | `FAC_PHARMACY` | كلية الصيدلة | Faculty of Pharmacy | Yes | `9916` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2InstitutionalAuth*`, E2E `11`,`13` | **Accepted** |
| 10 | `FAC_NURSING` | كلية التمريض | Faculty of Nursing | Yes | `9917` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2MultiEntityOperational*`, E2E `10`,`11`,`13` | **Accepted** |
| 11 | `FAC_ALLIED_MEDICAL` | كلية العلوم الطبية المساندة | Faculty of Allied Medical Sciences | Yes | `9918` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2MultiEntity*`, E2E `11`,`13` | **Accepted** |
| 12 | `FAC_SCIENCE` | كلية العلوم | Faculty of Science | Yes | `9919` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2InstitutionalAuth*`, E2E `11`,`13` | **Accepted** |
| 13 | `FAC_IT` | كلية تكنولوجيا المعلومات | Faculty of Information Technology | Yes | `9920` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2MultiEntityOperational*`, `ConcurrencyTests`, E2E `10`,`11`,`12`,`13` | **Accepted** |
| 14 | `FAC_TECH_ENG` | كلية الهندسة التكنولوجية | Faculty of Technological Engineering | Yes | `9921` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2MultiEntity*`, E2E `11`,`13` | **Accepted** |
| 15 | `FAC_GRADUATE_STUDIES` | كلية الدراسات العليا | Faculty of Graduate Studies | Yes | `9922` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2MultiEntity*`, E2E `11`,`12`,`13` | **Accepted** |
| 16 | `FAC_TECHNICAL_COLLEGE` | الكلية التقنية | Zarqa Technical College | Yes | `9923` (`200`/`403`) | `COLLEGES` (`13/32/36`) | Supported & Scoped | `V2MultiEntity*`, E2E `11`,`12`,`13` | **Accepted** |
| 17 | `HEALTH_CENTER` | المركز الصحي | Health Center | Yes | `9907` / V1 `48920` (`200`/`403`) | `HEALTH_CENTER` (`13/31/36`) | Full V1+V2 | `Dev07*`, `P2B*`, E2E `03`,`05`,`06`,`07`,`08`,`11`,`12`,`14` | **Accepted** |
| 18 | `LIBRARY` | المكتبة المركزية | Central Library | Yes | `9924` (`200`/`403`) | `LIBRARY` (`13/31/35`) | Full V2 | `V2MultiEntityOperational*`, `ConcurrencyTests`, E2E `10`,`11`,`14` | **Accepted** |
| 19 | `COMPUTER_CENTER` | مركز الحاسوب | Computer Center | Yes | `9925` (`200`/`403`) | `COMPUTER_CENTER` (`12/30/34`) | Full V2 | `V2MultiEntity*`, `V2EntityWorkspace.test`, E2E `10`,`11`,`14` | **Accepted** |
| 20 | `ADMISSIONS_REGISTRATION` | القبول والتسجيل | Admissions & Registration | Yes | `9926` (`200`/`403`) | `ADMISSIONS_REGISTRATION` (`13/30/36`) | Full V2 | `V2MultiEntity*`, `V2EntityWorkspace.test`, E2E `10`,`11`,`14` | **Accepted** |
| 21 | `PROCUREMENT` | المشتريات واللوازم | Procurement & Supplies | Yes | `9927` (`200`/`403`) | `PROCUREMENT` (`13/30/36`) | Full V2 | `V2MultiEntity*`, `V2EntityWorkspace.test`, E2E `10`,`11`,`14` | **Accepted** |
| 22 | `SCIENTIFIC_RESEARCH` | البحث العلمي | Scientific Research Deanship | Yes | `9928` (`200`/`403`) | `SCIENTIFIC_RESEARCH` (`13/29/34`) | Full V2 | `V2MultiEntity*`, `V2EntityWorkspace.test`, E2E `10`,`11`,`14` | **Accepted** |
| 23 | `PRESIDENCY_DIWAN` | ديوان الرئاسة | Presidency Diwan | Yes | `9929` (`200`/`403`) | `PRESIDENCY_DIWAN` (`12/27/32`) | Full V2 | `V2MultiEntity*`, `V2EntityWorkspace.test`, E2E `10`,`11`,`14` | **Accepted** |
