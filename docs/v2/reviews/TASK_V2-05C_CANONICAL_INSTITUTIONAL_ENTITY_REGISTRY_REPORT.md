# TASK V2-05-C — Canonical Institutional Entity Registry Report

**Authoritative Backend Sources:**
- `backend/ZU.IsoSystem.Api/Services/Compliance/EntityScopeResolver.cs`
- `backend/ZU.IsoSystem.Api/Services/Compliance/V2EntityExperienceRegistry.cs`
- `backend/ZU.IsoSystem.Api/Services/Security/SyntheticV2TestUsers.cs`
- `frontend/src/entities/collegeProfiles.ts` & `frontend/src/entities/entityExperiences.ts`

---

## 1. Authoritative Counts (Zero Ambiguity)

| Classification | Count | Definition |
| :--- | :---: | :--- |
| **Total `OrganizationalUnits` Records** | **25** | All active unit records in isolated DB (`IsActive = true`) |
| **Direct Children of `PRESIDENCY`** | **24** | Verified by `AuditCyclesAndHierarchyTests.cs:77` (`23` operational + `DEAN_QUALITY`) |
| **Structural / Governance Non-Operational Units** | **2** | `PRESIDENCY` (root parent) + `DEAN_QUALITY` (quality oversight deanship) |
| **Operational Auditable Entities** | **23** | `EntityScopeResolver.IsOperationalUnit(u) == true` (**16** Colleges + **7** Admin/Service Entities) |
| **Official Colleges (`COLLEGES` Profile)** | **16** | Independent college-level entities (`FAC_*`) |
| **Operational Admin & Service Entities** | **7** | `HEALTH_CENTER`, `LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN` |

---

## 2. Alias Resolution

- **`COMPUTER_CENTER` vs `IT_CENTER`:** Canonical code is `COMPUTER_CENTER` (`77777777-0002-4000-8000-000000000002`). `IT_CENTER` does not exist.
- **`ADMISSIONS_REGISTRATION` vs `ADMISSIONS_REG`:** Canonical code is `ADMISSIONS_REGISTRATION` (`77777777-0003-4000-8000-000000000003`). `ADMISSIONS_REG` does not exist.
- **`PROCUREMENT` vs `LABS`:** Canonical code is `PROCUREMENT` (`77777777-0004-4000-8000-000000000004`). `LABS` does not exist.
- **`SCIENTIFIC_RESEARCH` vs `FACILITIES`:** Canonical code is `SCIENTIFIC_RESEARCH` (`77777777-0005-4000-8000-000000000005`). `FACILITIES` does not exist.

---

## 3. Complete Canonical Registry (25 `OrganizationalUnits`)

### 3.1 Sixteen Official Colleges (Operational, `COLLEGES` Catalogue Profile `13/32/36`)

| # | Code | Arabic Name | English Name | Unit ID | Rep Eligible |
| :-: | :--- | :--- | :--- | :--- | :-: |
| 1 | `FAC_SHARIA` | كلية الشريعة | Faculty of Sharia | `88000001-0001-4000-8000-000000000001` | Yes (`9908`) |
| 2 | `FAC_ARTS` | كلية الآداب | Faculty of Arts | `88000001-0002-4000-8000-000000000002` | Yes (`9909`) |
| 3 | `FAC_ECON_ADMIN` | كلية الاقتصاد والعلوم الإدارية | Faculty of Economics and Administrative Sciences | `88000001-0003-4000-8000-000000000003` | Yes (`9910`) |
| 4 | `FAC_EDU` | كلية العلوم التربوية | Faculty of Educational Sciences | `88000001-0004-4000-8000-000000000004` | Yes (`9911`) |
| 5 | `FAC_LAW` | كلية الحقوق | Faculty of Law | `88000001-0005-4000-8000-000000000005` | Yes (`9912`) |
| 6 | `FAC_ARTS_DESIGN` | كلية الفنون والتصميم | Faculty of Arts and Design | `88000001-0006-4000-8000-000000000006` | Yes (`9913`) |
| 7 | `FAC_MEDIA` | كلية الإعلام | Faculty of Media | `88000001-0007-4000-8000-000000000007` | Yes (`9914`) |
| 8 | `FAC_DENTISTRY` | كلية طب الأسنان | Faculty of Dentistry | `88000001-0008-4000-8000-000000000008` | Yes (`9915`) |
| 9 | `FAC_PHARMACY` | كلية الصيدلة | Faculty of Pharmacy | `55555555-5555-5555-5555-555555555555` | Yes (`9916`) |
| 10 | `FAC_NURSING` | كلية التمريض | Faculty of Nursing | `44444444-4444-4444-4444-444444444444` | Yes (`9917`) |
| 11 | `FAC_ALLIED_MEDICAL` | كلية العلوم الطبية المساندة | Faculty of Allied Medical Sciences | `88000001-0009-4000-8000-000000000009` | Yes (`9918`) |
| 12 | `FAC_SCIENCE` | كلية العلوم | Faculty of Science | `88000001-0010-4000-8000-000000000010` | Yes (`9919`) |
| 13 | `FAC_IT` | كلية تكنولوجيا المعلومات | Faculty of Information Technology | `33333333-3333-3333-3333-333333333333` | Yes (`9920`) |
| 14 | `FAC_TECH_ENG` | كلية الهندسة التكنولوجية | Faculty of Technological Engineering | `88000001-0011-4000-8000-000000000011` | Yes (`9921`) |
| 15 | `FAC_GRADUATE_STUDIES` | كلية الدراسات العليا | Faculty of Graduate Studies | `88000001-0012-4000-8000-000000000012` | Yes (`9922`) |
| 16 | `FAC_TECHNICAL_COLLEGE` | الكلية التقنية | Zarqa Technical College | `88000001-0013-4000-8000-000000000013` | Yes (`9923`) |

### 3.2 Seven Administrative & Service Entities (Operational)

| # | Code | Arabic Name | English Name | Unit Type | Unit ID | Catalogue Profile | Rep Eligible |
| :-: | :--- | :--- | :--- | :--- | :--- | :--- | :-: |
| 17 | `HEALTH_CENTER` | المركز الصحي | Health Center | `Administrative` | `66666666-6666-6666-6666-666666666666` | `HEALTH_CENTER` (`13/31/36`) | Yes (`9907` — `syn.rep.hc.07`) |
| 18 | `LIBRARY` | المكتبة المركزية | Central Library | `SupportUnit` | `77777777-0001-4000-8000-000000000001` | `LIBRARY` (`13/31/35`) | Yes (`9924`) |
| 19 | `COMPUTER_CENTER` | مركز الحاسوب | Computer Center | `Center` | `77777777-0002-4000-8000-000000000002` | `COMPUTER_CENTER` (`12/30/34`) | Yes (`9925`) |
| 20 | `ADMISSIONS_REGISTRATION` | القبول والتسجيل | Admissions & Registration | `Administrative` | `77777777-0003-4000-8000-000000000003` | `ADMISSIONS_REGISTRATION` (`13/30/36`) | Yes (`9926`) |
| 21 | `PROCUREMENT` | المشتريات واللوازم | Procurement & Supplies | `Administrative` | `77777777-0004-4000-8000-000000000004` | `PROCUREMENT` (`13/30/36`) | Yes (`9927`) |
| 22 | `SCIENTIFIC_RESEARCH` | البحث العلمي | Scientific Research Deanship | `Deanship` | `77777777-0005-4000-8000-000000000005` | `SCIENTIFIC_RESEARCH` (`13/29/34`) | Yes (`9928`) |
| 23 | `PRESIDENCY_DIWAN` | ديوان الرئاسة | Presidency Diwan | `Administrative` | `77777777-0006-4000-8000-000000000006` | `PRESIDENCY_DIWAN` (`12/27/32`) | Yes (`9929`) |

> **Note (V2-05-D Identity Clarification):** Synthetic account `9907` (`syn.rep.hc.07`, `ROLE_UNIT_REPRESENTATIVE`) is assigned to `HEALTH_CENTER` as one of the 30 synthetic test accounts. Separate V1 baseline account `48920` (`samer.khaled`, `ROLE_HEALTH_CENTER_REP`) is a distinct V1 baseline identity and is not part of the 30-account synthetic manifest.

### 3.3 Two Structural / Governance Non-Operational Units

| # | Code | Arabic Name | English Name | Unit Type | Unit ID | Operational | Rep Eligible |
| :-: | :--- | :--- | :--- | :--- | :--- | :-: | :-: |
| 24 | `PRESIDENCY` | رئاسة الجامعة | University Presidency | `Presidency` | `11111111-1111-1111-1111-111111111111` | **No** | **No** |
| 25 | `DEAN_QUALITY` | عمادة التطوير الأكاديمي وضمان الجودة | Deanship of Academic Development & Quality Assurance | `Deanship` | `22222222-2222-2222-2222-222222222222` | **No** | **No** |
