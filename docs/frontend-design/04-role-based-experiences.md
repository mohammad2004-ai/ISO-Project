# ZU-ISO-System — Role-Based Experiences & Authorization UX

> **Document ID:** `FRONTEND-DOC-04`  
> **Status:** Refined Preliminary Design Baseline — Pending User Review & Confirmation  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)  
> **Skill Authorities:** `rbac-engineering`, `full-stack-security-engineer`, `react-development`

---

## 1. Security Invariant: UI Visibility vs. Server-Side Enforcement

In the **ZU-ISO-System**, user interface customization is governed by a strict architectural principle:

> [!CAUTION]
> **Client-Side Hiding is NOT Security:**  
> Hiding a button, disabling a menu item, or redirecting an unauthorized route in the React application is an **ergonomic convenience to reduce cognitive clutter**. It has **zero security weight**.  
> Every security boundary, role check, and organizational unit scope is **enforced independently and immutably in the C# ASP.NET Core backend**. If an unauthorized user inspects the DOM, unhides a button, or issues a direct HTTP `POST` request, the server immediately denies the request with `403 Forbidden` and logs a security audit event.

---

## 2. Role-by-Role Interface Matrix

```mermaid
flowchart TD
    subgraph Roles["Zarqa University Institutional Roles"]
        QM["1. Quality Manager (University-Wide)"]
        QO["2. Quality Officer (Unit-Scoped)"]
        IA["3. Internal / Lead Auditor (Audit-Scoped)"]
        DEAN["4. Faculty Dean / Unit Head (Unit-Scoped)"]
        EXEC["5. Presidency / Executive (University-Wide Read)"]
        ADMIN["6. Technical System Administrator (IT Platform)"]
    end

    QM -->|"Full Governance + Exclusive Appointments"| V_QM["Governance Console, Cycle Planner, Final Closure"]
    QO -->|"Evidence Preparation & Response"| V_QO["Unit Checklist, Upload Drawer, CAR Response Form"]
    IA -->|"Independent Review & Finding Entry"| V_IA["Split-Pane Viewer, AI Advisory, Finding Logger"]
    DEAN -->|"Departmental Oversight"| V_DEAN["Faculty Readiness Dashboard, Overdue CAR Alerts"]
    EXEC -->|"Strategic Oversight"| V_EXEC["University Compliance Scorecard, PDF Exports"]
    ADMIN -->|"Platform Maintenance"| V_ADMIN["Server Health, Backup Logs (No Quality Rules)"]
```

---

## 3. Detailed Role User Experiences

### 3.1. Quality Manager Experience (University-Wide Authority)
- **Primary Dashboard View:** University-wide audit timeline, campus-wide compliance gauges, pending appointments alert badge, high-level non-conformance heatmaps.
- **Exclusive Action Surfaces:**
  - **Quality Officer Appointment Hub (`/governance/officers`):** The Quality Manager is the **only user** who sees and can interact with the appointment/replacement console.
  - **Audit Cycle Scheduler:** Ability to create annual audit rounds, set calendar milestones, and assign Lead Auditors.
  - **Workflow Transition Gatekeeper:** Authorized to execute high-level governance transitions: `ReadyForClosure → Closed`, `Closed → Reopened`, and placing audits `OnHold`. *(Proposed authorization rule provisionally approved by user, pending confirmation against Zarqa University policy: Only the Quality Manager may close or reopen an audit).*
- **Navigation:** All 8 navigation sections are visible and active.

### 3.2. Quality Officer Experience (Unit-Scoped Contributor)
- **Primary Dashboard View:** Scoped strictly to their appointed college/center (e.g., "كلية تكنولوجيا المعلومات — خطة التدقيق الحالية").
- **Core Action Surfaces:**
  - **Evidence Submission Drawer:** Active upload buttons for clauses in `EvidenceCollection` state.
  - **Corrective Action Response Portal:** Form to submit root-cause explanations and revision documents for logged CARs.
  - **Read-Only Peer Units:** Quality Officers can view public university quality policies, but cannot see or interact with other colleges' internal evidence drafts.
- **Explicit UI Restrictions:**
  - "تعيين ضابط جودة" ("Appoint Officer") buttons and navigation items are **completely absent** from their interface.
  - Cannot change audit status from `EvidenceReview` to `Assessment` or close audits.
  - Cannot evaluate evidence sufficiency or resolve their own unit's non-conformances.

### 3.3. Internal Auditor & Lead Auditor Experience (Audit-Scoped Evaluator)
- **Primary Dashboard View:** "عمليات التدقيق المكلف بها" ("Assigned Audit Engagements") — displays only the specific units and cycles assigned by the Quality Manager.
- **Core Action Surfaces:**
  - **Audit Workspace Split-Pane:** High-density review environment showing clause criteria alongside the document viewer.
  - **AI Advisory Card:** Collapsible panel showing machine intelligence clause matching, page references, and limitation notices.
  - **Auditor Evaluation Widget:** Radio buttons for `Sufficient`, `Partially Sufficient`, `Insufficient`, with mandatory notes.
  - **Finding Logging Form:** Modal to create formal Non-Conformances (CARs) with severity categorization (`Major`, `Minor`, `Observation`).
  - **Lead Auditor Transition:** Lead Auditor sees the button to submit the synthesized report: `Assessment → QualityReview`. The Lead Auditor is **strictly barred from closing the audit** (`ReadyForClosure → Closed`); final closure is exclusive to the Quality Manager.
- **Conflict-of-Interest UI Enforcement:** If an auditor belongs to the IT Faculty, the system prevents assigning them to audit the IT Faculty; if navigated manually, the workspace presents an explicit conflict-of-interest lock banner.

### 3.4. Faculty Dean / Unit Head Experience (Institutional Oversight)
- **Primary Dashboard View:** College compliance scorecard, readiness meter for upcoming audits, list of open non-conformances requiring departmental action.
- **Action Surfaces:**
  - Read-only review of evidence submitted by their Quality Officer.
  - Tracking of departmental faculty members assigned as auditors to other colleges.
  - Executive review of final audit reports.
- **Explicit Denials:** Deans **cannot** upload evidence directly, cannot evaluate compliance, and **cannot appoint or replace their college's Quality Officer** (that authority belongs solely to the Quality Manager).

### 3.5. Executive Leadership / Presidency Experience (Strategic View)
- **Primary Dashboard View:** Executive Scorecard: University-wide ISO 9001 and ISO 21001 (edition flagged for institutional verification) conformity percentages, comparative college rankings, institutional risk indices.
- **Action Surfaces:**
  - High-level filter by college or administrative division.
  - One-click export of the "تقرير الامتثال السنوي المعتمد" ("Certified Annual Compliance Report - PDF").
  - Read-only inspection of closed audit packages.

### 3.6. Technical System Administrator Experience (Platform Only)
- **Primary Dashboard View:** Platform health, PostgreSQL database connection pool status, disk storage consumption, background AI worker queue latency, audit trail integrity verification.
- **Explicit Architectural Denials:**
  - **Zero Quality Authority:** The SysAdmin interface has **no buttons** to view confidential evidence contents, modify audit statuses, approve compliance, or appoint Quality Officers.
  - Attempting to call `/api/v1/organization/units/:id/officers` results in a server-side `403 Forbidden` response.

---

## 4. Mandatory Quality Officer Governance UX & Manual Task-by-Task Handover

In compliance with the user's latest design instructions, the system implements a **manual, task-by-task handover process administered directly by the Quality Manager**.

> [!IMPORTANT]
> **Provisional User-Approved Design Choice:**  
> The handover workflow rejects automatic bulk transfers and arbitrary grace periods. The Quality Manager personally inspects every in-flight task and assigns an individual disposition and recipient.  
> This specification is documented as a **provisional user-approved design choice**, pending final confirmation of university administrative bylaws.

```mermaid
sequenceDiagram
    autonumber
    actor QM as Quality Manager
    participant UI as Governance Web Console
    participant Wizard as Multi-Step Handover Modal
    participant API as C# Web API

    QM->>UI: Navigates to /governance/officers
    UI->>QM: Displays Unit Officers Directory
    QM->>Wizard: Clicks "استبدال ضابط الجودة" for Target Unit (e.g., Faculty of IT)
    Wizard->>QM: Step 1: Shows Outgoing Officer & Search for Replacement Candidate
    QM->>Wizard: Selects Candidate (Dr. Samer Haddad)
    Wizard->>QM: Step 2: Fetches & Displays Outgoing Officer's Open Tasks
    Note over Wizard,QM: QM inspects each draft and CAR response individually
    QM->>Wizard: Assigns disposition per item (Reassign, Archive, Escalate to Dean)
    QM->>Wizard: Step 3: Enters Mandatory Institutional Justification Text
    Wizard->>QM: Step 4: Displays Summary Confirmation Matrix
    QM->>Wizard: Checks Legal Confirmation & Clicks "اعتماد التعيين ونقل المهام"
    Wizard->>API: POST /api/v1/organization/units/{id}/officers<br>{newOfficerId, reason, taskDispositions[]}
    API-->>Wizard: 200 OK (Atomic Handover Committed)
    Wizard->>UI: Displays Success Banner & Updates Directory
```

### In-Flight Task Handover Disposition Rules

| Task Category | Example Item | Available Disposition Options | Post-Handover State |
| :--- | :--- | :--- | :--- |
| **Draft Evidence Submissions** | Incomplete curriculum meeting minutes upload | 1. **Reassign to Incoming Officer:** Incoming officer takes over the draft.<br>2. **Archive / Cancel Draft:** Discarded with audit log notation.<br>3. **Retain for Joint Review:** Held in pending state requiring joint sign-off. | Previous officer's author attribution on past submitted files remains permanently intact. |
| **Open Non-Conformance Responses (CARs)** | Departmental corrective action response due in 5 days | 1. **Reassign to Incoming Officer:** Incoming officer authors response.<br>2. **Escalate to Faculty Dean:** Handed to unit leadership for official reply. | Outgoing officer's write access is immediately revoked upon confirmation. |
| **Historical Completed Submissions** | Approved syllabus matrix from 3 months ago | **Immutable (No Disposition Allowed):** Historical evidence is read-only. | Retains outgoing officer's original `uploaded_by_id`. Never rewritten or deleted. |

---

## 5. Visual State Differentiation for Evidence and AI

The interface maintains distinct, unmistakable visual styling for each tier of the evidence lifecycle:

```
┌─────────────────────────────────────────────────────────────────────────────┐
│                       EVIDENCE VISUAL TIER INDICATORS                       │
├─────────────────────────────────────────────────────────────────────────────┤
│ 1. Technical File Status (Automated Machine Scan):                          │
│    [ ⏳ قيد الفحص الفني (Pending Scan) ]   -> Sky Blue Badge (#0369A1)     │
│    [ 🛡 سليم ومتحقق منه (Passed) ]         -> Emerald Green Badge (#15803D)│
│    [ 🛑 محجوز أمنياً (Quarantined) ]       -> Purple Badge (#6B21A8)       │
│                                                                             │
│ 2. Human Auditor Sufficiency Decision (Legal Institutional Evaluation):     │
│    [ ● مكتمل ومستوفٍ (Sufficient) ]        -> Solid Green (#16A34A)        │
│    [ ◐ استيفاء جزئي (Partial) ]            -> Solid Amber (#D97706)        │
│    [ ○ غير مستوفٍ - CAR (Insufficient) ]   -> Solid Red (#DC2626)          │
│                                                                             │
│ 3. AI Advisory Suggestion (STRICTLY ADVISORY — NOT A DECISION):             │
│    ┌──────────────────────────────────────────────────────────────────────┐ │
│    │ 🤖 توصية استشارية من الذكاء الاصطناعي — لا تمثل قرار امتثال نهائيًا. │ │
│    │ AI Advisory — Not a Final Compliance Decision.                       │ │
│    └──────────────────────────────────────────────────────────────────────┘ │
│    -> Amber/Indigo Dashed Advisory Card (Distinct from official decisions)  │
└─────────────────────────────────────────────────────────────────────────────┘
```
