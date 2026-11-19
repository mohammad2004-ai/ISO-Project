# ZU-ISO-System — Audit Workflow & State Machine Architecture

> **Document ID:** `ARCH-DOC-04`  
> **Status:** Draft Proposal for Phase 1 Review  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)  
> **Skill Authorities:** `software-architecture`, `idempotency`, `dotnet-backend-patterns`

---

## 1. Audit Lifecycle Overview

The audit lifecycle in the **ZU-ISO-System** models an official university quality assurance cycle. The state machine ensures that no step in the evaluation is skipped, that all evidence is technically validated before review, and that legal authority for audit closure resides solely with designated quality leaders.

### Distinct Audit Entities & Lineage
- Each audit is a **distinct record** tied to an `AuditCycleId`, an `OrganizationalUnitId`, and an `ISOStandardId`.
- **Traceable Audit Lineage:** An audit maintains explicit foreign keys to `previous_audit_id` and `next_audit_id` for the same organizational unit. This enables historical comparison of non-conformances, repeat findings, and continuous improvement metrics across multi-year cycles.

---

## 2. Comprehensive Workflow State Machine

```mermaid
stateDiagram-v2
    [*] --> Draft : Created by Quality Manager

    Draft --> Ready : Scope, Dates & Auditors Assigned\n[Role: Quality Manager]
    Draft --> Cancelled : Audit Cancelled\n[Role: Quality Manager]

    Ready --> EvidenceCollection : Audit Window Opens\n[Automated / Quality Manager]

    EvidenceCollection --> EvidenceReview : Unit Submits Evidence Package\n[Role: Quality Officer]
    EvidenceCollection --> OnHold : Formal Freeze / Extension\n[Role: Quality Manager]

    EvidenceReview --> Assessment : Evidence Pack Complete\n[Role: Lead Auditor]
    EvidenceReview --> Rework : Major Incomplete Evidence\n[Role: Internal / Lead Auditor]
    EvidenceReview --> OnHold : Administrative Freeze\n[Role: Quality Manager]

    Rework --> EvidenceCollection : Resumed for Additional Uploads\n[Role: Quality Officer]

    Assessment --> QualityReview : Findings Logged & Report Finalized\n[Role: Lead Auditor]
    Assessment --> OnHold : Administrative Freeze\n[Role: Quality Manager]

    QualityReview --> ReadyForClosure : Deanship Review Completed\n[Role: Quality Manager]
    QualityReview --> Assessment : Returned for Auditor Clarification\n[Role: Quality Manager]

    ReadyForClosure --> Closed : Official Sign-Off & Archive\n[Role: Quality Manager]

    Closed --> Reopened : Exceptional Institutional Review\n[Role: Quality Manager Only with Mandatory Reason]
    Reopened --> Assessment : Scope-Limited Re-evaluation\n[Role: Quality Manager]

    OnHold --> EvidenceCollection : Unfrozen to Collection\n[Role: Quality Manager]
    OnHold --> EvidenceReview : Unfrozen to Review\n[Role: Quality Manager]
    OnHold --> Assessment : Unfrozen to Assessment\n[Role: Quality Manager]

    Cancelled --> [*]
    Closed --> [*]
```

---

## 3. Workflow State Dictionary & Transition Rules

| State Name | State Classification | Purpose & Activity Permitted | Responsible Role | Preconditions & Entry Invariants |
| :--- | :--- | :--- | :--- | :--- |
| `Draft` | Initializing | Defining audit scope, target organizational unit, ISO clauses, and dates. | Quality Manager | Created with unique UUID, unit reference, and target ISO standard. |
| `Ready` | Scheduled | Lead and Internal Auditors assigned; checklist generated; awaiting start date. | Quality Manager | At least one Lead Auditor assigned; audit date window defined. |
| `EvidenceCollection` | Active (Auditee) | Quality Officer uploads evidence documents and maps them to clause requirements. | Quality Officer | Audit start date reached or triggered by Quality Manager. |
| `EvidenceReview` | Active (Auditor) | Assigned auditors inspect uploaded files, verify technical validity, and assess sufficiency. | Lead & Internal Auditors | All uploaded files have completed technical scanning; Quality Officer clicks "Submit Evidence". |
| `Assessment` | Active (Auditor) | Auditors conduct interviews, verify on-site practices, log non-conformance findings (CARs). | Lead & Internal Auditors | Evidence review marked satisfactory or partial; formal evaluation underway. |
| `QualityReview` | Quality Gate | Deanship of Quality Assurance reviews draft findings, corrective action plans, and consistency. | Quality Manager | Lead Auditor submits synthesized report; findings have severity ratings. |
| `ReadyForClosure` | Final Gate | All findings addressed or accepted; official audit report approved. | Quality Manager | Outstanding major non-conformances have approved action plans or are resolved. |
| `Closed` | Terminal / Archived | Final compliance rating issued; record becomes immutable read-only archive. | Quality Manager (Sole) | Official closing remarks entered; tamper-evident hash of audit pack recorded. |
| `OnHold` | Exceptional Pause | Temporarily frozen due to university break, restructuring, or emergency. | Quality Manager (Sole) | Mandatory pause justification recorded in transition log. |
| `Rework` | Exceptional Loop | Returned to auditee because mandatory evidence is missing or corrupt. | Lead Auditor / Quality Manager | Specific missing requirements flagged with explicit deficiency notes. |
| `Reopened` | Exceptional Re-evaluation | Exceptional reopening post-closure due to external audit finding or dispute. | Quality Manager (Sole) | Requires formal Institutional Justification and creates a dedicated revision lineage. |

---

## 4. Separation of Technical Validation, Sufficiency, and Compliance

To prevent conflation between file health, evidence merit, and legal accreditation, the system enforces **three distinct evaluation tiers**:

```mermaid
flowchart TD
    subgraph Tier1["Tier 1: Technical File Validation (Automated / System)"]
        F1["Uploaded Evidence File"] --> F2["Magic-Byte Sniffing & Virus Scan"]
        F2 --> F3{"Technical Status"}
        F3 -->|Clean & Valid| P1["Passed (Safe for User & AI Inspection)"]
        F3 -->|Malicious / Corrupted| P2["Quarantined / Failed (Blocked)"]
    end

    subgraph Tier2["Tier 2: Evidence Sufficiency Assessment (Human Auditor Assisted by AI)"]
        P1 --> E1["Auditor Reviews Content vs Clause Requirement"]
        AI_ADVISORY["Python AI Advisory Suggestion\n(Matches, Missing Elements, Confidence)"] -.->|Informs| E1
        E1 --> E2{"Auditor Sufficiency Determination"}
        E2 -->|Meets Standard| S1["Sufficient"]
        E2 -->|Gaps Identified| S2["Insufficient / Partial (CAR Logged)"]
    end

    subgraph Tier3["Tier 3: Institutional Compliance Decision & Closure (Quality Manager Solely; Proposed Rule)"]
        S1 --> C1["Rollup of All Requirements across Audit Scope"]
        S2 --> C1
        C1 --> C2{"Final Audit Evaluation"}
        C2 -->|Full Conformity| D1["Compliant (ISO Certification Recommended)"]
        C2 -->|Minor Deficiencies| D2["Conditional Conformity (Corrective Actions Required)"]
        C2 -->|Major Breakdown| D3["Non-Compliant (Audit Failure / Reschedule)"]
    end

    classDef t1 fill:#e3f2fd,stroke:#1565c0,stroke-width:2px;
    classDef t2 fill:#fff8e1,stroke:#f57f17,stroke-width:2px;
    classDef t3 fill:#e8f5e9,stroke:#2e7d32,stroke-width:2px;
    class Tier1 t1;
    class Tier2 t2;
    class Tier3 t3;
```

1. **Technical File Validation Status (File-Level):**
   - Purely technical: `PendingScan`, `Passed`, `FailedValidation`, `Quarantined`.
   - A file marked `Passed` is technically sound, but this implies **zero endorsement** of whether its contents satisfy the ISO requirement.

2. **Evidence Sufficiency (Requirement-Level):**
   - Evaluated by the **Human Auditor**: `NotEvaluated`, `Sufficient`, `PartiallySufficient`, `Insufficient`, `NotApplicable`.
   - The Python AI provides semantic matching scores and flags missing clauses, but **cannot set this status**. The human auditor must review the document and record their determination.

3. **Institutional Compliance Decision & Audit Closure (Audit-Level):**
   - **Proposed Authorization Rule (Pending Confirmation against Zarqa University Policy):** Only the **Quality Manager** is authorized to close an audit (`ReadyForClosure → Closed`) and execute controlled reopening (`Closed → Reopened`). The **Lead Auditor** synthesizes findings and recommends closure, but does not possess legal authority to close the audit. Final ratings: `Compliant`, `MinorNonConformities`, `MajorNonConformities`, `NonCompliant`.
   - Requires formal digital sign-off and records an immutable closure hash.

---

## 5. Audit Trail & State Transition Invariants

Every workflow state change triggers an atomic write to the immutable `WorkflowTransitions` table:

```csharp
public class WorkflowTransitionRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid AuditId { get; init; }
    public AuditStatus FromStatus { get; init; }
    public AuditStatus ToStatus { get; init; }
    public Guid TriggeredByUserId { get; init; }
    public DateTime TransitionedAtUtc { get; init; } = DateTime.UtcNow;
    public string Reason { get; init; } = string.Empty;
    public string? MetadataJson { get; init; }
    public string IdempotencyKey { get; init; } = string.Empty;
}
```

### Transition Guard Rules & Idempotency
- **Idempotency Enforcement:** State transition API calls require an `Idempotency-Key` header. Duplicate submissions with the same key replay the previous result without duplicate transition events.
- **Precondition Verification:** C# domain services check all required preconditions before modifying status (e.g., verifying that all required clauses have at least one valid evidence submission before allowing transition to `EvidenceReview`).
- **Terminal Immutability:** Once an audit is in the `Closed` state, all associated checklists, findings, and evidence links become strictly read-only.
- **Controlled Reopening:** An audit may only be transitioned from `Closed` to `Reopened` by the **Quality Manager** with a mandatory institutional explanation. The system creates a new revision cycle while preserving the closed audit snapshot intact.

