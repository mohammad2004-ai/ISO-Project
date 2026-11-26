# TASK V2-05-C — Synthetic Account Integrity Report

**Source:** `backend/ZU.IsoSystem.Api/Services/Security/SyntheticV2TestUsers.cs` (`RequiredCount = 30`, blocked in `Production`).  
**Verification:** Verified by `V2MultiEntityAndSyntheticUsersTests`, `V2QualityManagerCommandCenterTests`, `V2InstitutionalAuthorizationMatrixTests`, and live Playwright E2E (`11`–`13`).  
*(Passwords, password hashes, and tokens are intentionally omitted.)*

---

## 1. Resolution of `9907` Health Center Representative Discrepancy

- **Verified Synthetic Identity `9907`:** `syn.rep.hc.07` (`Guid 99000001-0000-4000-8000-000000000007`, `ROLE_UNIT_REPRESENTATIVE`, assigned unit `HEALTH_CENTER`).
- **Separate V1 Baseline Identity:** `samer.khaled` (`48920`, `ROLE_HEALTH_CENTER_REP`, assigned unit `HEALTH_CENTER`).
- **Resolution:** `9907` is strictly `syn.rep.hc.07`; `samer.khaled` (`48920`) is a distinct V1 baseline account preserved to honor the V1 single-active `ROLE_HEALTH_CENTER_REP` constraint. The erroneous `9907 / samer.khaled` label in `TASK_V2-05B_..._REPORT.md` has been corrected.

---

## 2. Redacted 30-Account Synthetic Manifest

| # | Employee # | Username | Role | Assigned Entity | Active | Verified |
| :-: | :--- | :--- | :--- | :--- | :-: | :-: |
| 1 | `9901` | `syn.qm.01` | `ROLE_QUALITY_MANAGER` | `—` (University-wide) | Yes | E2E `12`, `13` |
| 2 | `9902` | `syn.la.02` | `ROLE_LEAD_AUDITOR` | `—` | Yes | Seed & Auth |
| 3 | `9903` | `syn.la.03` | `ROLE_LEAD_AUDITOR` | `—` | Yes | Seed & Auth |
| 4 | `9904` | `syn.qo.04` | `ROLE_QUALITY_OFFICER` | `HEALTH_CENTER` | Yes | E2E `13` |
| 5 | `9905` | `syn.qo.05` | `ROLE_QUALITY_OFFICER` | `FAC_IT` | Yes | Seed & Auth |
| 6 | `9906` | `syn.qo.06` | `ROLE_QUALITY_OFFICER` | `LIBRARY` | Yes | Seed & Auth |
| 7 | `9907` | `syn.rep.hc.07` | `ROLE_UNIT_REPRESENTATIVE` | `HEALTH_CENTER` | Yes | Seed & Auth |
| 8 | `9908` | `syn.rep.sharia.08` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_SHARIA` | Yes | E2E `13` |
| 9 | `9909` | `syn.rep.arts.09` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_ARTS` | Yes | E2E `13` |
| 10 | `9910` | `syn.rep.econ.10` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_ECON_ADMIN` | Yes | E2E `13` |
| 11 | `9911` | `syn.rep.edu.11` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_EDU` | Yes | E2E `13` |
| 12 | `9912` | `syn.rep.law.12` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_LAW` | Yes | E2E `13` |
| 13 | `9913` | `syn.rep.design.13` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_ARTS_DESIGN` | Yes | E2E `13` |
| 14 | `9914` | `syn.rep.media.14` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_MEDIA` | Yes | E2E `13` |
| 15 | `9915` | `syn.rep.dent.15` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_DENTISTRY` | Yes | E2E `11`, `13` |
| 16 | `9916` | `syn.rep.pharm.16` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_PHARMACY` | Yes | E2E `13` |
| 17 | `9917` | `syn.rep.nurs.17` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_NURSING` | Yes | E2E `13` |
| 18 | `9918` | `syn.rep.allied.18` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_ALLIED_MEDICAL` | Yes | E2E `13` |
| 19 | `9919` | `syn.rep.sci.19` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_SCIENCE` | Yes | E2E `13` |
| 20 | `9920` | `syn.rep.it.20` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_IT` | Yes | E2E `13` |
| 21 | `9921` | `syn.rep.eng.21` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_TECH_ENG` | Yes | E2E `13` |
| 22 | `9922` | `syn.rep.grad.22` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_GRADUATE_STUDIES` | Yes | E2E `11`, `13` |
| 23 | `9923` | `syn.rep.tech.23` | `ROLE_UNIT_REPRESENTATIVE` | `FAC_TECHNICAL_COLLEGE` | Yes | E2E `11`, `13` |
| 24 | `9924` | `syn.rep.lib.24` | `ROLE_UNIT_REPRESENTATIVE` | `LIBRARY` | Yes | Seed & Auth |
| 25 | `9925` | `syn.rep.cc.25` | `ROLE_UNIT_REPRESENTATIVE` | `COMPUTER_CENTER` | Yes | Seed & Auth |
| 26 | `9926` | `syn.rep.adm.26` | `ROLE_UNIT_REPRESENTATIVE` | `ADMISSIONS_REGISTRATION` | Yes | Seed & Auth |
| 27 | `9927` | `syn.rep.prc.27` | `ROLE_UNIT_REPRESENTATIVE` | `PROCUREMENT` | Yes | Seed & Auth |
| 28 | `9928` | `syn.rep.res.28` | `ROLE_UNIT_REPRESENTATIVE` | `SCIENTIFIC_RESEARCH` | Yes | Seed & Auth |
| 29 | `9929` | `syn.rep.diw.29` | `ROLE_UNIT_REPRESENTATIVE` | `PRESIDENCY_DIWAN` | Yes | Seed & Auth |
| 30 | `9930` | `syn.qo.eng.30` | `ROLE_QUALITY_OFFICER` | `FAC_TECH_ENG` | Yes | Seed & Auth |
