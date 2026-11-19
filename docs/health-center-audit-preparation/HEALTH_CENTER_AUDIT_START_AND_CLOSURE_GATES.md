# Health Center Audit Start and Closure Gates (Gate A vs. Gate B)

**Target Unit:** `HEALTH_CENTER` (`المركز الصحي`)  
**V1 Operational Role:** `ROLE_QUALITY_MANAGER`  
**Verified Transition Engine:** [AuditService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L780-L1330) (`T-01` through `T-10`)

---

## 1. Why Gate A and Gate B Must Be Strictly Separated

For `HEALTH_CENTER`, the ability to **initiate an internal audit** (**Gate A**) is fundamentally distinct from the ability to **verify full compliance and close an audit** (**Gate B**):

- **Gate A (`Ready to Begin Audit`)** asks: *Do we have the official scope, authorized audit schedule/program, complete authoritative `31`-question / `36`-evidence checklist, Quality Manager authority, and working system transitions (`T-01 -> T-02`) to conduct an honest assessment of the Health Center — including recording non-conformances where evidence is missing?*
- **Gate B (`Ready to Close Audit`)** asks: *Can `HEALTH_CENTER` demonstrate actual institutional compliance across all `31` checklist questions and `36` evidence items with approved policies/SOPs, executed clinical/safety/waste/sterilization/satisfaction records, zero unaddressed gaps, and full backend gate validation (`T-04`, `T-07`, `T-10`)?*

Conflating these two gates would either prevent starting a legitimate gap-finding audit or falsely imply that `HEALTH_CENTER` is ready to pass and close a real audit today.

---

## 2. Gate A — Ready to Begin Audit Analysis

### Checklist of Gate A Criteria

| Gate A Criterion | Current Status | Verification Basis |
| --- | :---: | --- |
| **1. Official Institutional Checklist Finalized (`13` Domains, `31` Qs, `36` Evs)** | **MET** | Extracted verbatim from official book (`كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1).pdf` pp. 2–5) into `OFFICIAL_UNIVERSITY_CHECKLIST_MASTER_AR.csv`. |
| **2. Target Unit (`HEALTH_CENTER`) Scoped & Authorized in Audit Schedule** | **MET** | V1 Binding Decision scopes `HEALTH_CENTER`; university audit program `TOP-0365` (`ZU/QP02F002`, p. 4 Row 9) explicitly covers `مركز صحي`. |
| **3. Sole Operational Governance User (`ROLE_QUALITY_MANAGER`) Verified** | **MET** | V1 workflow verified; Quality Manager owns creation, scoping, evidence review, findings, CAPA, reporting, and closure. |
| **4. System Start Transitions (`T-01` Draft -> `Ready`, `T-02` `Ready -> EvidenceCollection`)** | **MET (With Standard Selection Caveat)** | [AuditService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L810-L882) enforces `HEALTH_CENTER`, active `leadAuditorUserId`, and `endDate >= startDate`. Start transitions do NOT block on empty `ISO_21001_2025` requirements (`T-04` does!). |
| **5. Authoritative Standard Selection in Application (`ISO_9001_2015` vs `ISO_21001_2025`)** | **CONDITIONALLY MET (`ISO_9001_2015`) / BLOCKED (`ISO_21001_2025` at `T-04`)** | [init_schema_and_seed.sql](file:///c:/Users/moham/Desktop/ISO%20Frontend/scripts/init_schema_and_seed.sql#L260-L275) seeds `5` requirements for `ISO_9001_2015`; [add_iso_21001.sql](file:///c:/Users/moham/Desktop/ISO%20Frontend/scripts/add_iso_21001.sql) leaves `ISO_21001_2025` with **`0` requirements**, causing [AuditService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L1121-L1126) to fail later at `T-04` (`CatalogEmptyOrMissing`). |
| **6. Baseline Historical Gap Register Available for Audit Verification** | **MET** | `HEALTH_CENTER_QUESTION_TO_EVIDENCE_MATRIX.csv` + `TOP-0563` (`p. 3` handwritten notes) identify exact pre-audit baseline gaps to inspect on-site. |

### **Gate A Verdict:** **`READY TO BEGIN DIAGNOSTIC / GAP-DISCOVERY AUDIT — CONDITIONAL ON STANDARD CHOICE`**
- The Quality Manager **CAN** immediately initiate a **diagnostic / evidence-collection audit** of `HEALTH_CENTER` using the authoritative `31`-question Arabic checklist prepared in this phase, **provided**:
  - In the **current V1 application without schema/seed changes**, any live system audit intended to progress past `T-04` uses the ratified **`ISO_9001_2015`** catalog (`5` seeded requirements) while mapping findings against the `31`-question book externally/in attachments; OR
  - For an **`ISO_21001_2025`** native system audit, `ISO_21001_2025` clauses and requirements are first seeded and ratified in a controlled catalog update (outside this read-only preparation phase).
- Expect the audit outcome at this stage to document **formal Non-Conformances (`NCs`) / CAPAs** across missing items rather than false `"Full Compliance"` (`التزام تام`).

---

## 3. Gate B — Ready to Close Audit Analysis

### A. Institutional Evidence Prerequisites (`31` Checklist Questions / `36` Evidence Items)

| Prerequisite Category | Current Status | Quantified Finding |
| --- | :---: | --- |
| **Shared Domains (`A01`–`A09`, `24` Qs / `28` Evs)** | **NOT MET (`0 / 24 Ready`)** | `6` Draft/Partial policy only; `4` Blank template only; `2` Intended plan only; `2` Historical/outdated only (`2022` risk plan, missing medical staff training); `4` Wrong unit; `6` Missing completely. |
| **Health Center-Specific (`H01`–`H04`, `7` Qs / `8` Evs)** | **NOT MET (`0 / 7 Ready`)** | `2` Draft/unapproved SOPs (`ZU/QP 75`, `ZU/QP40-43/19` stamped `قيد الاعتماد`); `2` Historical audit gap notes (`Emergency book approval`, `Medical waste stamp + recent manifests`); `3` Missing completely (`H01-Q02` safety inspections, `H02-Q02` infection-control staff training, `H03-Q02` emergency drills). |
| **Total Checklist Compliance Coverage (`31` Questions)** | **NOT MET (`0 / 31 Ready`, `0.0%`)** | **Zero questions** currently possess valid, signed, unit-specific execution evidence in `secrete/`. |

### B. Enforced Application Lifecycle Gates ([AuditService.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L885-L1328))

Every V1 audit closure passes sequentially through strict backend guards:

1. **`T-03` (`EvidenceCollection -> Assessment`, L885–933):**
   - Blocks if any active evidence mapping has `Failed` or `Quarantined` security scan.
   - Requires `>= 1` active `Passed` mapping OR `>= 1` classified scope requirement.
2. **`T-04` (`Assessment -> QualityReview`, L935–952 & `ValidateScopeCoverageCoreAsync` L1072–1328):**
   - **Hard-blocks if `CatalogRatifications` missing/unratified** (L1099–1112).
   - **Hard-blocks if `IsoRequirements.Count == 0` (`CatalogEmptyOrMissing`, L1121–1126)** — **blocks `ISO_21001_2025` completely today**.
   - **Hard-blocks on catalog SHA-256 fingerprint mismatch** (L1150–1156).
   - **Hard-blocks on incomplete 1:1 scope classification** (`MissingRequirementClassification`, L1231–1242) or `NotApplicable` justification `< 5` characters (L1221–1227).
   - **Hard-blocks if ANY `Applicable` requirement lacks BOTH:**
     - Valid active sufficient evidence (`Sufficient` + `Active` + `FileSecurityScanStatus == "Passed"` + `TechnicalValidationStatus` in `{"Passed", "Validated"}`), **AND**
     - At least one formal `NonConformance` finding (`ApplicableRequirementUncovered`, L1294–1327).
   - *Note:* Creating formal `NonConformance` findings allows the audit workflow itself to advance through `T-04 -> T-07 -> T-10` as a **non-compliant / partially-compliant audit** with open CAPAs, **or** after remediation, as a clean compliant closure!
3. **Disabled Multi-Role Transitions (`T-05, T-06, T-08, T-09`, L954–1033):**
   - Disabled in V1 (`TransitionDisabledSemanticAmbiguity` / `TransitionBlockedPendingModule`) under the binding single-operator Quality Manager design.
4. **`T-07` (`QualityReview -> ReadyForClosure`, L972–1015):**
   - Enforces zero `NotEvaluated` / `PendingScan` / `Failed` active evidence mappings + passes `ValidateScopeCoverageCoreAsync`.
5. **`T-10` (`ReadyForClosure -> Closed`, L1035–1049 & [InstitutionalCompliancePolicy.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Compliance/InstitutionalCompliancePolicy.cs#L62-L81)):**
   - Requires non-empty closure summary/reason and strictly one valid compliance rating (`Compliant`, `PartiallyCompliant`, or `NonCompliant`; `"VeryGood"` is rejected).

### **Gate B Verdict:** **`BLOCKED — NOT READY FOR CLEAN COMPLIANCE CLOSURE`**
- `HEALTH_CENTER` **cannot legitimately close an audit as `Compliant` (`التزام تام`) today**: `0 / 31` official questions are backed by valid unit execution evidence, and key Health/Safety/Waste/Infection/Emergency SOPs remain unsigned drafts (`قيد الاعتماد`).
- **Two Legitimate Pathways Forward:**
  1. **Clean Compliance Closure (After Remediation):** Execute the top-priority unit remediation actions (`approved policies/SOPs + org chart/JDs + 2026 risk register + sterilization logs + waste manifests + emergency approval/drill + survey execution/analysis`), ingest valid artifacts, verify every `Applicable` requirement passes `T-04` and `T-07`, and close as `Compliant` or `PartiallyCompliant`.
  2. **Honest Non-Compliant / CAPA Audit Closure:** Conduct the audit truthfully, record formal `NonConformance` findings (`ZU/QP05F001`) for missing items so `T-04` permits transition without falsifying evidence, generate CAPAs with owners & deadlines, and close (`T-10`) honestly as `NonCompliant` or `PartiallyCompliant` pending follow-up cycle verification.

