# ZU-ISO-System — Authorization Matrix & Governance Policy

> **Document ID:** `ARCH-DOC-03`  
> **Status:** Draft Proposal for Phase 1 Review  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)  
> **Skill Authorities:** `rbac-engineering`, `full-stack-security-engineer`, `dotnet-backend-patterns`

---

## 1. Authorization Architecture & Principles

The ZU-ISO-System implements a hybrid **Role-Based Access Control (RBAC) with Attribute-Based Access Control (ABAC)** model tailored to Zarqa University's institutional hierarchy.

### Core Security Invariants
1. **Server-Side Enforcement Exclusivity:** All permissions, scopes, and boundaries are enforced exclusively within the C# ASP.NET Core Web API through custom authorization policies and handlers. Frontend UI element visibility is purely for user experience and has zero security weight.
2. **Principle of Least Privilege:** Users are granted only the minimum permissions necessary to perform their institutional role within their assigned organizational scope.
3. **Immutable Identity Auditing:** System actions (uploads, status transitions, approvals, appointments) record the immutable identity of the physical user who executed the action. Reassigning or replacing a role never rewrites historical actor records.
4. **Separation of Quality Authority vs Technical Administration:** System Administrators manage technical infrastructure, server health, and basic account provisioning, but possess **zero authority** over quality governance decisions, audit findings, compliance statuses, or Quality Officer appointments.

---

## 2. Institutional Roles and Scopes

```mermaid
flowchart TD
    subgraph GlobalScope["University-Wide Scope"]
        QM["Quality Manager\n(Director of Quality Assurance)"]
        EXEC["Presidency / Executive\n(Rector, Vice Rectors)"]
        ADMIN["Technical System Administrator\n(IT Infrastructure Only)"]
    end

    subgraph UnitScope["Organizational Unit Scope (College / Directorate / Center)"]
        DEAN["Unit Head / Dean / Director"]
        QO["Quality Officer\n(Appointed Exclusively by QM)"]
        STAFF["Department Staff / Evidence Contributor"]
    end

    subgraph AuditEngagementScope["Audit Engagement Scope (Time-Bounded)"]
        LEAD_AUDITOR["Lead Internal Auditor"]
        AUDITOR["Internal Auditor"]
    end

    QM -->|"Appoints Exclusively"| QO
    QM -->|"Assigns Audit Scope"| LEAD_AUDITOR
    LEAD_AUDITOR --> AUDITOR
    DEAN --> STAFF
```

### Role Definitions

| Role Identifier | Role Title | Institutional Scope | Description & Primary Function |
| :--- | :--- | :--- | :--- |
| `ROLE_QUALITY_MANAGER` | **Quality Manager** | University-Wide | Director of the Deanship of Quality Assurance and Accreditation. Exercises sole authority over quality policies, audit schedules, auditor assignments, compliance closure, and Quality Officer appointments. |
| `ROLE_QUALITY_OFFICER` | **Quality Officer** | Organizational Unit (College/Directorate/Center) | Appointed by the Quality Manager to coordinate quality compliance, gather and submit evidence, and respond to audit findings for their designated unit. |
| `ROLE_LEAD_AUDITOR` | **Lead Auditor** | Assigned Audit Engagement | Senior auditor leading an audit team for a specific unit and audit cycle. Synthesizes findings, drafts audit reports, and recommends closure. |
| `ROLE_INTERNAL_AUDITOR` | **Internal Auditor** | Assigned Audit Engagement | Qualified university staff member assigned to conduct independent assessments, review evidence sufficiency, and log findings for assigned units. |
| `ROLE_UNIT_HEAD` | **Unit Head / Dean / Director** | Organizational Unit | Executive head of the college or administrative directorate. Reviews department readiness, receives official audit reports, and tracks corrective actions. |
| `ROLE_SYS_ADMIN` | **Technical System Administrator** | Technical Platform Only | IT Center administrator responsible for system provisioning, uptime, and database backups. **Explicitly barred from quality decisions.** |
| `ROLE_EXECUTIVE_VIEWER` | **Executive Viewer** | University-Wide (Read-Only) | University President, Vice Presidents, and Deans' Council. High-level compliance scorecards, institutional gap summaries, and readiness metrics. |

---

## 3. Mandatory Authorization Rule: Quality Officer Appointment & Replacement

> [!IMPORTANT]
> **Mandatory Institutional Policy (Non-Bypassable Rule):**  
> The **Quality Manager** is the **sole role authorized to appoint or replace Quality Officers** for any college, faculty, directorate, center, facility, or other organizational unit within Zarqa University.

### Explicit Prohibitions (Hard Deny Rules)
1. **Organizational Units Cannot Appoint Their Own Officers:** Deans, College Councils, Directorate Directors, and Department Chairs are **strictly prohibited** from appointing, changing, or terminating Quality Officers. Any API request originating from a Unit Head attempting officer appointment will be rejected with `403 Forbidden`.
2. **Technical Administrators Cannot Bypass:** Technical System Administrators possess no quality authority and are **strictly prohibited** from appointing or modifying Quality Officers.
3. **No Self-Appointment or Peer Promotion:** Quality Officers cannot transfer their appointment, delegate write-authority to colleagues, or appoint successors.

### Server-Side Enforcement Architecture
Enforced in C# via a dedicated ASP.NET Core Authorization Requirement:
```csharp
// C# Authorization Policy Registration
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("ExclusiveQualityManagerPolicy", policy =>
        policy.RequireRole("ROLE_QUALITY_MANAGER")
              .RequireClaim("Scope", "UniversityWide")
              .AddRequirements(new QualityManagerRequirement()));
});
```

### Complete Appointment & Replacement Lifecycle Rules

When the Quality Manager appoints or replaces a Quality Officer, the C# domain handler executes an atomic database transaction enforcing the following invariants:

```mermaid
sequenceDiagram
    autonumber
    actor QM as Quality Manager (Authorized)
    participant API as ASP.NET Core Web API
    participant AuthZ as ExclusiveQualityManagerHandler
    participant DB as PostgreSQL Database
    participant AuditLog as QualityOfficerAppointments Table

    QM->>API: POST /api/v1/quality-officers/appoint<br>{unitId, newOfficerUserId, reason}
    API->>AuthZ: Evaluate Caller Claims & Role
    alt Caller is NOT Quality Manager (e.g. SysAdmin or Dean)
        AuthZ-->>API: Deny Authorization
        API-->>QM: 403 Forbidden (AUTHZ_ERR_EXCLUSIVE_QM_ONLY)
    else Caller IS Quality Manager
        AuthZ-->>API: Allow
        API->>DB: Begin Atomic Transaction
        API->>DB: Retrieve Active Officer for Unit (if any)
        Note over API,DB: Check active audits, pending uploads, and locks
        API->>DB: Terminate previous appointment (Set ValidTo = UtcNow)
        API->>DB: Insert new appointment record
        API->>AuditLog: Write immutable Appointment Audit Record:<br>(UnitId, PreviousOfficerId, NewOfficerId,<br>AppointedBy=QM_Id, Timestamp=UtcNow, Reason)
        API->>DB: Commit Transaction
        API-->>QM: 201 Created {appointmentId, status: "Active"}
    end
```

#### Documented Replacement Handover Invariants:
1. **Audit Record Immutability:** All historical evidence submissions, comments, and change requests authored by the replaced officer retain their original `UploadedBy` and `ActorId` metadata. The replaced user's historical identity is never overwritten.
2. **Immediate Revocation of Active Write Access:** Upon replacement timestamp $T_{\text{replace}}$, the previous officer's active write privileges (uploading evidence, replying to findings) for the unit are immediately revoked.
3. **In-Flight Task Reassignment & Handover:** Open in-flight tasks (drafts undergoing upload, open CAR replies) are handled through a manual, task-by-task disposition process administered directly by the Quality Manager during the appointment flow (reassign to incoming officer, archive draft, or escalate to Faculty Dean), ensuring transparent accountability while preserving historical author identity on all past submissions.
4. **Transparent Audit Trail:** The `QualityOfficerAppointments` audit table records:
   - `id`: Unique UUID
   - `organizational_unit_id`: Targeted unit
   - `previous_officer_id`: Nullable UUID (null if first appointment)
   - `new_officer_id`: Non-null UUID
   - `appointed_by_user_id`: UUID of the Quality Manager
   - `timestamp`: UTC timestamp with millisecond precision
   - `reason`: Mandatory non-empty institutional justification text
   - `task_handover_summary`: Detailed JSONB disposition map for open in-flight items

---

## 3.2. Proposed Authorization Rule: Exclusive Audit Closure & Reopening Authority

> [!IMPORTANT]
> **Proposed Institutional Governance Rule (Pending Confirmation Against Zarqa University Policy):**  
> The **Quality Manager** is the **sole role authorized to execute official audit closure (`ReadyForClosure → Closed`) and controlled reopening (`Closed → Reopened`)** for any audit engagement across the university.

### Explicit Authorization Rules:
1. **Lead Auditor Authority Boundary:** The Lead Auditor synthesizes findings, evaluates team sufficiency inputs, and submits the synthesized report from `Assessment → QualityReview`. The Lead Auditor is **strictly barred** from transitioning an audit to `Closed`.
2. **Auditee Exclusion:** Deans, Quality Officers, and auditee personnel have zero authority to approve or close their own unit's audits.
3. **Controlled Reopening:** An audit in the terminal `Closed` state is immutable. Reopening (`Closed → Reopened`) may only be triggered by the Quality Manager with a mandatory institutional justification reason, generating an explicit revision lineage without deleting past records.
4. **Server-Side Enforcement:** Enforced in C# via `AuditClosureRequirement` and `AuditReopenRequirement` evaluated in `POST /api/v1/audits/{id}/transitions`. Any unauthorized attempt yields `403 Forbidden` (`AUTHZ_ERR_EXCLUSIVE_QM_ONLY`).

---

## 4. Comprehensive Role vs. Permission Matrix

| Functional Capability | Quality Manager | Quality Officer | Lead Auditor | Internal Auditor | Unit Head / Dean | System Admin | Executive Viewer |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| **Appoint / Replace Quality Officer** | <span style="color:green;font-weight:bold;">ALLOW (Sole)</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> |
| **Create Audit Cycle / Schedule** | <span style="color:green;font-weight:bold;">ALLOW</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> |
| **Assign Auditors to Units** | <span style="color:green;font-weight:bold;">ALLOW</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> |
| **Upload Evidence Documents** | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:green;font-weight:bold;">ALLOW (Own Unit)</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> |
| **Revise Evidence (New Version)** | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:green;font-weight:bold;">ALLOW (Own Unit)</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> |
| **Review Evidence Sufficiency** | <span style="color:green;font-weight:bold;">ALLOW</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:green;font-weight:bold;">ALLOW (Assigned)</span> | <span style="color:green;font-weight:bold;">ALLOW (Assigned)</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> |
| **Log Audit Findings / CARs** | <span style="color:green;font-weight:bold;">ALLOW</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:green;font-weight:bold;">ALLOW (Assigned)</span> | <span style="color:green;font-weight:bold;">ALLOW (Assigned)</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> |
| **Respond to Findings** | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:green;font-weight:bold;">ALLOW (Own Unit)</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:green;font-weight:bold;">ALLOW (Own Unit)</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> |
| **Trigger AI Advisory Analysis** | <span style="color:green;font-weight:bold;">ALLOW</span> | <span style="color:green;font-weight:bold;">ALLOW (Own Unit)</span> | <span style="color:green;font-weight:bold;">ALLOW (Assigned)</span> | <span style="color:green;font-weight:bold;">ALLOW (Assigned)</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> |
| **Transition: EvidenceCollection -> Review** | <span style="color:green;font-weight:bold;">ALLOW</span> | <span style="color:green;font-weight:bold;">ALLOW (Submit)</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> |
| **Transition: Assessment -> QualityReview** | <span style="color:green;font-weight:bold;">ALLOW</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:green;font-weight:bold;">ALLOW (Submit)</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> |
| **Final Compliance Approval & Closure** | <span style="color:green;font-weight:bold;">ALLOW (Sole)</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> |
| **Reopen Closed Audit** | <span style="color:green;font-weight:bold;">ALLOW (Sole)</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> |
| **Manage Users & Server Infrastructure** | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:red;font-weight:bold;">DENY</span> | <span style="color:green;font-weight:bold;">ALLOW</span> | <span style="color:red;font-weight:bold;">DENY</span> |
| **View Institutional Dashboards** | <span style="color:green;font-weight:bold;">ALLOW (All)</span> | <span style="color:green;font-weight:bold;">ALLOW (Own Unit)</span> | <span style="color:green;font-weight:bold;">ALLOW (Assigned)</span> | <span style="color:green;font-weight:bold;">ALLOW (Assigned)</span> | <span style="color:green;font-weight:bold;">ALLOW (Own Unit)</span> | <span style="color:red;font-weight:bold;">DENY (Metrics)</span> | <span style="color:green;font-weight:bold;">ALLOW (All)</span> |

---

## 5. Explicit Conflict of Interest Rules

To maintain the integrity of ISO 9001 and ISO 21001 audits:
1. **Auditor Independence:** An individual cannot serve as an Internal Auditor for an organizational unit where they are permanently employed or where they hold a Quality Officer role.
2. **Auditee Exclusion from Audit Scoring:** Quality Officers and Unit Heads cannot edit, override, or delete audit findings logged by auditors. They may only submit formal corrective action responses and supporting evidence revisions.
3. **No Self-Audit by Quality Deanship:** When the Deanship of Quality Assurance itself undergoes an audit, the audit must be assigned to an independent external auditor or a designated senior lead auditor outside the deanship reporting line, with audit closure ratified directly by the University President.

---

## 6. Authorization Test Specifications

To guarantee compliance with Section 4 of the project specifications, the backend test suite must implement the following test cases in `tests/Backend.IntegrationTests/Authorization/`:

```
tests/Backend.IntegrationTests/Authorization/
├── QualityOfficerAppointmentAuthorizationTests.cs
├── AuditWorkflowTransitionAuthorizationTests.cs
└── EvidenceScopingAuthorizationTests.cs
```

### Test Case Catalog:

| Test ID | Test Scenario Description | Caller Identity | Target API Endpoint | Expected HTTP Status | Expected Domain Result |
| :--- | :--- | :--- | :--- | :---: | :--- |
| `AUTHZ-TC-01` | **Valid appointment by Quality Manager** | Quality Manager (`ROLE_QUALITY_MANAGER`) | `POST /api/v1/quality-officers/appoint` | `201 Created` | New officer assigned; `QualityOfficerAppointments` audit row created. |
| `AUTHZ-TC-02` | **Valid replacement by Quality Manager** | Quality Manager (`ROLE_QUALITY_MANAGER`) | `POST /api/v1/quality-officers/appoint` | `200 OK` | Previous officer terminated; new officer activated; reason logged. |
| `AUTHZ-TC-03` | **Direct appointment attempt by Unit Dean** | Dean of Faculty (`ROLE_UNIT_HEAD`) | `POST /api/v1/quality-officers/appoint` | `403 Forbidden` | Denied by C# policy handler; audit log records security alert. |
| `AUTHZ-TC-04` | **Direct appointment attempt by SysAdmin** | Technical Admin (`ROLE_SYS_ADMIN`) | `POST /api/v1/quality-officers/appoint` | `403 Forbidden` | SysAdmin cannot bypass quality governance rules. |
| `AUTHZ-TC-05` | **Self-appointment attempt by Quality Officer** | Quality Officer (`ROLE_QUALITY_OFFICER`) | `POST /api/v1/quality-officers/appoint` | `403 Forbidden` | Officers cannot appoint peers or successors. |
| `AUTHZ-TC-06` | **Anonymous call to appointment API** | Unauthenticated (`null`) | `POST /api/v1/quality-officers/appoint` | `401 Unauthorized` | Rejected at authentication gateway. |
| `AUTHZ-TC-07` | **Historical record integrity post-replacement** | Replaced Officer | `GET /api/v1/evidence/{id}` | `200 OK` | Verifies evidence previously uploaded by replaced officer still shows their `uploaded_by_id`. |
| `AUTHZ-TC-08` | **Write revocation post-replacement** | Replaced Officer | `POST /api/v1/evidence/upload` | `403 Forbidden` | Replaced officer can no longer upload evidence for the unit. |
| `AUTHZ-TC-09` | **Missing reason rejection on replacement** | Quality Manager | `POST /api/v1/quality-officers/appoint` (empty reason) | `400 Bad Request` | Reason is mandatory for audit trail compliance. |
| `AUTHZ-TC-10` | **Valid audit closure by Quality Manager** | Quality Manager (`ROLE_QUALITY_MANAGER`) | `POST /api/v1/audits/{id}/transitions` (`toStatus: Closed`) | `200 OK` | State transitioned to `Closed`; immutable closure snapshot and hash recorded. |
| `AUTHZ-TC-11` | **Unauthorized closure attempt by Lead Auditor** | Lead Auditor (`ROLE_LEAD_AUDITOR`) | `POST /api/v1/audits/{id}/transitions` (`toStatus: Closed`) | `403 Forbidden` | Lead Auditor can only recommend/submit to `QualityReview`; closure is QM-exclusive. |
| `AUTHZ-TC-12` | **Unauthorized closure attempt by Unit Dean** | Faculty Dean (`ROLE_UNIT_HEAD`) | `POST /api/v1/audits/{id}/transitions` (`toStatus: Closed`) | `403 Forbidden` | Auditee cannot approve or close their own unit's audit. |
| `AUTHZ-TC-13` | **Valid audit reopening by Quality Manager** | Quality Manager (`ROLE_QUALITY_MANAGER`) | `POST /api/v1/audits/{id}/transitions` (`toStatus: Reopened`) | `200 OK` | Audit reopened with mandatory justification; prior closed record archived intact. |
| `AUTHZ-TC-14` | **Unauthorized reopening attempt by non-QM** | Lead Auditor / Dean / SysAdmin | `POST /api/v1/audits/{id}/transitions` (`toStatus: Reopened`) | `403 Forbidden` | Only Quality Manager may reopen closed audits. |

