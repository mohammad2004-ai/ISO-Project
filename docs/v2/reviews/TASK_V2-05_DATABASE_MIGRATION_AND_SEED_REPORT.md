# TASK V2-05 — Database Migration, Seed & 30 Synthetic Officials Report

**Branch:** `v2/planning`  
**Environment Scope:** Isolated Development & Test Storage ONLY (Production untouched; `Production` environment throws `SYNTHETIC_USERS_FORBIDDEN_IN_PRODUCTION`).

---

## 1. Organizational Units Seed & Integrity

- Preserved `PostgreSqlToJsonMigrationService` dump round-trip (`6` baseline units in `zu_iso_db.dump`).
- Extended `EntityScopeResolver.CreateAllMissingV2Units` (invoked idempotently in `Program.cs`, `FileSystemJsonStore.cs`, and `TestWebApplicationFactory.cs`) to seed:
  - **6 Administrative/Service Units:** `LIBRARY`, `COMPUTER_CENTER`, `ADMISSIONS_REGISTRATION`, `PROCUREMENT`, `SCIENTIFIC_RESEARCH`, `PRESIDENCY_DIWAN` (`77777777-0001-...`..`77777777-0006-...`).
  - **13 Missing Official Colleges:** `FAC_SHARIA`, `FAC_ARTS`, `FAC_ECON_ADMIN`, `FAC_EDU`, `FAC_LAW`, `FAC_ARTS_DESIGN`, `FAC_MEDIA`, `FAC_DENTISTRY`, `FAC_ALLIED_MEDICAL`, `FAC_SCIENCE`, `FAC_TECH_ENG`, `FAC_GRADUATE_STUDIES`, `FAC_TECHNICAL_COLLEGE` (`88000001-0001-...`..`88000001-0013-...`), alongside existing `FAC_IT`, `FAC_NURSING`, `FAC_PHARMACY` -> **all 16 official colleges active**.
  - Total active `OrganizationalUnits`: **25** (`16` colleges + `7` operational service/admin units + `PRESIDENCY` + `DEAN_QUALITY`).

---

## 2. Development-Only 30 Synthetic Official Accounts Manifest

Implemented in [SyntheticV2TestUsers.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Security/SyntheticV2TestUsers.cs) (`RequiredCount = 30`), idempotent on re-runs (`insertedFirst = 30`, `insertedSecond = 0`), blocked in `Production`:

| # | Username | Emp # | Role | Assigned Unit Code |
|---:|---|---|---|---|
| 1 | `syn.qm.01` | `9901` | `ROLE_QUALITY_MANAGER` | Global (`null`) |
| 2 | `syn.la.02` | `9902` | `ROLE_LEAD_AUDITOR` | Global (`null`) |
| 3 | `syn.la.03` | `9903` | `ROLE_LEAD_AUDITOR` | Global (`null`) |
| 4 | `syn.qo.04` | `9904` | `ROLE_QUALITY_OFFICER` | `HEALTH_CENTER` |
| 5 | `syn.qo.05` | `9905` | `ROLE_QUALITY_OFFICER` | `FAC_IT` |
| 6 | `syn.qo.06` | `9906` | `ROLE_QUALITY_OFFICER` | `LIBRARY` |
| 7 | `syn.rep.hc.07` | `9907` | `ROLE_UNIT_REPRESENTATIVE` | `HEALTH_CENTER` |
| 8 | `syn.rep.sharia.08` | `9908` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_SHARIA` |
| 9 | `syn.rep.arts.09` | `9909` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_ARTS` |
| 10 | `syn.rep.econ.10` | `9910` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_ECON_ADMIN` |
| 11 | `syn.rep.edu.11` | `9911` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_EDU` |
| 12 | `syn.rep.law.12` | `9912` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_LAW` |
| 13 | `syn.rep.design.13` | `9913` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_ARTS_DESIGN` |
| 14 | `syn.rep.media.14` | `9914` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_MEDIA` |
| 15 | `syn.rep.dent.15` | `9915` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_DENTISTRY` |
| 16 | `syn.rep.pharm.16` | `9916` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_PHARMACY` |
| 17 | `syn.rep.nurs.17` | `9917` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_NURSING` |
| 18 | `syn.rep.allied.18` | `9918` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_ALLIED_MEDICAL` |
| 19 | `syn.rep.sci.19` | `9919` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_SCIENCE` |
| 20 | `syn.rep.it.20` | `9920` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_IT` |
| 21 | `syn.rep.eng.21` | `9921` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_TECH_ENG` |
| 22 | `syn.rep.grad.22` | `9922` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_GRADUATE_STUDIES` |
| 23 | `syn.rep.tech.23` | `9923` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_TECHNICAL_COLLEGE` |
| 24 | `syn.rep.lib.24` | `9924` | `ROLE_UNIT_REPRESENTATIVE` | `LIBRARY` |
| 25 | `syn.rep.cc.25` | `9925` | `ROLE_UNIT_REPRESENTATIVE` | `COMPUTER_CENTER` |
| 26 | `syn.rep.adm.26` | `9926` | `ROLE_UNIT_REPRESENTATIVE` | `ADMISSIONS_REGISTRATION` |
| 27 | `syn.rep.prc.27` | `9927` | `ROLE_UNIT_REPRESENTATIVE` | `PROCUREMENT` |
| 28 | `syn.rep.res.28` | `9928` | `ROLE_UNIT_REPRESENTATIVE` | `SCIENTIFIC_RESEARCH` |
| 29 | `syn.rep.diw.29` | `9929` | `ROLE_UNIT_REPRESENTATIVE` | `PRESIDENCY_DIWAN` |
| 30 | `syn.qo.eng.30` | `9930` | `ROLE_QUALITY_OFFICER` | `FAC_TECH_ENG` |
