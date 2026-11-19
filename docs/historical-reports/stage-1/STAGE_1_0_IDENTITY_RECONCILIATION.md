# Stage 1.0 — Employee Identity Reconciliation Report

**Evaluation Date:** October 31, 2026  
**Execution Mode:** Strictly Read-Only Inspection  
**Databases Inspected:** `zu_iso_db` (Operational) and `zu_iso_test_db` (Isolated Test)  
**Security Notice:** All password hashes, secrets, and auth tokens are strictly redacted and excluded.

---

## 1. Executive Summary

A comprehensive, strictly read-only audit of user records, role assignments, and appointments was conducted across both PostgreSQL databases (`zu_iso_db` and `zu_iso_test_db`).

### Key Findings
1. **Divergent Employee Numbers:** A critical divergence exists between the operational database (`zu_iso_db`) and the test database (`zu_iso_test_db`):
   - In `zu_iso_test_db`, all employee numbers are **4 digits** (`4108`, `4201`, `4310`, `4892`, `4452`, `4563`).
   - In `zu_iso_db`, all employee numbers are **5 digits** (`41082`, `42015`, `43108`, `48920`, `44521`, `45632`). Each operational number was created by appending a fifth digit to the base 4-digit test number via [scripts/add_employee_number_and_auth.sql](file:///c:/Users/moham/Desktop/ISO%20Frontend/scripts/add_employee_number_and_auth.sql).
2. **Phase 1 Document Inversion Resolved:** The Phase 1 summary text contained an inverted/jumbled mapping of employee numbers (e.g. attributing `48920` to `qm.dev` instead of `samer.khaled`). The actual database records have been verified via direct SQL query and are documented below.
3. **Role & Appointment Differences:**
   - In `zu_iso_test_db`, only `qm.dev` (Quality Manager) and `qo.it` (Quality Officer FAC_IT) have active operational appointments.
   - In `zu_iso_db`, `samer.khaled` holds an active appointment as Quality Officer for `HEALTH_CENTER`, and `auditor.lead` holds an active appointment as Quality Officer for `FAC_IT`.
4. **Authoritative Format Status:** **UNRESOLVED**. There is no authoritative Zarqa University HR specification or data dictionary in the repository defining employee number length.

---

## 2. Side-by-Side Identity Comparison Matrix

The table below contrasts the verified identity records in `zu_iso_db` versus `zu_iso_test_db`.

| User Attribute | User Record (`username`) | Operational Database (`zu_iso_db`) | Test Database (`zu_iso_test_db`) | Divergence / Discrepancy Status |
| :--- | :--- | :--- | :--- | :--- |
| **`qm.dev`** | ID | `aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa` | `aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa` | Identical GUID |
| | Full Name (Ar) | د. أحمد الزعبي [حساب تجريبي للتطوير] | د. أحمد الزعبي [حساب تجريبي للتطوير] | Identical |
| | Email | `qm.dev@zu.edu.jo` | `qm.dev@zu.edu.jo` | Identical |
| | **Employee Number** | **`41082` (5 digits)** | **`4108` (4 digits)** | **Length Divergence (5 vs 4)** |
| | `is_active` | `true` | `true` | Identical |
| | Assigned Roles | `ROLE_QUALITY_MANAGER (Global)` | `ROLE_QUALITY_MANAGER (Global)` | Identical |
| | Active Appointment | None | None | Identical |
| **`auditor.lead`** | ID | `bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb` | `bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb` | Identical GUID |
| | Full Name (Ar) | أ. سارة القضاة [المدقق الرئيس] | أ. سارة القضاة [المدقق الرئيس] | Identical |
| | Email | `lead.auditor@zu.edu.jo` | `lead.auditor@zu.edu.jo` | Identical |
| | **Employee Number** | **`42015` (5 digits)** | **`4201` (4 digits)** | **Length Divergence (5 vs 4)** |
| | `is_active` | `true` | `true` | Identical |
| | Assigned Roles | `ROLE_LEAD_AUDITOR (Global)`, `ROLE_QUALITY_OFFICER (FAC_IT)` | `ROLE_LEAD_AUDITOR (Global)` | `zu_iso_db` has dual roles |
| | Active Appointment | `FAC_IT` (Faculty of IT) | None | Appointment exists in `zu_iso_db` |
| **`qo.it`** | ID | `cccccccc-cccc-cccc-cccc-cccccccccccc` | `cccccccc-cccc-cccc-cccc-cccccccccccc` | Identical GUID |
| | Full Name (Ar) | م. عمر العبادي [مسؤول جودة IT] | م. عمر العبادي [مسؤول جودة IT] | Identical |
| | Email | `qo.it@zu.edu.jo` | `qo.it@zu.edu.jo` | Identical |
| | **Employee Number** | **`43108` (5 digits)** | **`4310` (4 digits)** | **Length Divergence (5 vs 4)** |
| | `is_active` | `true` | `true` | Identical |
| | Assigned Roles | `ROLE_QUALITY_OFFICER (FAC_IT)` | `ROLE_QUALITY_OFFICER (FAC_IT)` | Identical |
| | Active Appointment | None (Historical handover recorded) | `FAC_IT` | Active in test, handed over in prod |
| **`samer.khaled`** | ID | `d1111111-1111-1111-1111-111111111111` | `d1111111-1111-1111-1111-111111111111` | Identical GUID |
| | Full Name (Ar) | سامر خالد | سامر خالد | Identical |
| | Email | `samer.khaled@zu.edu.jo` | `samer.khaled@zu.edu.jo` | Identical |
| | **Employee Number** | **`48920` (5 digits)** | **`4892` (4 digits)** | **Length Divergence (5 vs 4)** |
| | `is_active` | `true` | `true` | Identical |
| | Assigned Roles | `ROLE_QUALITY_OFFICER (HEALTH_CENTER)` | None | Appointed in `zu_iso_db` |
| | Active Appointment | `HEALTH_CENTER` (Zarqa Health Center) | None | Active in `zu_iso_db` |
| **`layan.ahmad`** | ID | `d2222222-2222-2222-2222-222222222222` | `d2222222-2222-2222-2222-222222222222` | Identical GUID |
| | Full Name (Ar) | ليان أحمد | ليان أحمد | Identical |
| | Email | `layan.ahmad@zu.edu.jo` | `layan.ahmad@zu.edu.jo` | Identical |
| | **Employee Number** | **`44521` (5 digits)** | **`4452` (4 digits)** | **Length Divergence (5 vs 4)** |
| | `is_active` | `true` | `true` | Identical |
| | Assigned Roles | None (Candidate User) | None (Candidate User) | Identical |
| | Active Appointment | None | None | Identical |
| **`omar.mahmoud`** | ID | `d3333333-3333-3333-3333-333333333333` | `d3333333-3333-3333-3333-333333333333` | Identical GUID |
| | Full Name (Ar) | عمر محمود | عمر محمود | Identical |
| | Email | `omar.mahmoud@zu.edu.jo` | `omar.mahmoud@zu.edu.jo` | Identical |
| | **Employee Number** | **`45632` (5 digits)** | **`4563` (4 digits)** | **Length Divergence (5 vs 4)** |
| | `is_active` | `true` | `true` | Identical |
| | Assigned Roles | None (Candidate User) | None (Candidate User) | Identical |
| | Active Appointment | None | None | Identical |

---

## 3. Reconciliation of Phase 1 Conflicting Mappings

During the Phase 1 Readiness Audit summary synthesis, an inadvertent transposition of employee numbers occurred in conversational notes. The actual, verified ground truth is established below:

```
┌────────────────────────────────────────────────────────────────────────┐
│                   VERIFIED EMPLOYEE NUMBER MAPPING                     │
├─────────────────┬───────────────────┬───────────────────┬──────────────┤
│ Username        │ zu_iso_db (Prod)  │ zu_iso_test_db    │ Status       │
├─────────────────┼───────────────────┼───────────────────┼──────────────┤
│ qm.dev          │ 41082             │ 4108              │ Verified     │
│ auditor.lead    │ 42015             │ 4201              │ Verified     │
│ qo.it           │ 43108             │ 4310              │ Verified     │
│ layan.ahmad     │ 44521             │ 4452              │ Verified     │
│ omar.mahmoud    │ 45632             │ 4563              │ Verified     │
│ samer.khaled    │ 48920             │ 4892              │ Verified     │
└─────────────────┴───────────────────┴───────────────────┴──────────────┘
```

### Traceability Analysis
1. **Origin of 5-Digit Numbers:**
   - In [scripts/add_employee_number_and_auth.sql](file:///c:/Users/moham/Desktop/ISO%20Frontend/scripts/add_employee_number_and_auth.sql), lines 15-50 explicitly executed `UPDATE users SET employee_number = '41082' WHERE username = 'qm.dev'`, `42015` for `auditor.lead`, `43108` for `qo.it`, `48920` for `samer.khaled`, `44521` for `layan.ahmad`, and `45632` for `omar.mahmoud`.
   - This script was applied directly to `zu_iso_db`.
2. **Origin of 4-Digit Numbers:**
   - Integration tests in [backend/ZU.IsoSystem.Api.Tests/ApiIntegrationTests.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/ApiIntegrationTests.cs) (line 127) and [QualityOfficerTests.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/QualityOfficerTests.cs) (line 659) authenticate using 4-digit strings: `"4108"` and `"4201"`.
   - When `zu_iso_test_db` was initialized or restored, it was populated with 4-digit numbers, which satisfied the regex check `^\d{4}$`.

---

## 4. Determination of Authoritative Employee Number Format

### Investigation Results
- **Database Schema:** Column `users.employee_number` is defined as `character varying(50)` with a partial unique index (`WHERE employee_number IS NOT NULL`). It imposes no length restriction or regex check at the database level.
- **Backend API & Service:**
  - `AuthService.AuthenticateUserAsync` performs a plain database lookup:
    `u.EmployeeNumber == trimmedInput || u.Username == trimmedInput`
    The service layer imposes **no format restriction**.
  - `AuthController.Login` enforces: `Regex.IsMatch(request.EmployeeNumber.Trim(), @"^\d{4}$")`.
- **Frontend UI:**
  - `LoginPage.tsx` enforces: `/^\d{4}$/.test(cleanEmp)`.
- **Authoritative Institutional Source:**
  - No documentation, specification, seed migration comment, or university policy exists in the codebase stating that Zarqa University employee numbers must be 4 digits.
  - Real Jordanian university employee numbers typically range between 4 to 6 numeric digits depending on hiring year and administrative division.

### Conclusion & Classification
- **Status:** **`UNRESOLVED`**.
- An authoritative format cannot be determined without official Zarqa University IT/HR specification.
- Arbitrarily choosing a new pattern (such as `^\d{5}$` or `^\d{4,6}$`) without governance approval would violate project guidelines.
- **Recommended Remediation Protocol:** Maintain `^\d{4}$` in test environments while formally requesting university clarification, OR adopt a safe backward-compatible format `^\d{4,6}$` pending official confirmation.
