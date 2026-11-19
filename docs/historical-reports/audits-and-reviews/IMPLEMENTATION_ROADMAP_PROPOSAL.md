# ZU-ISO-System — Part E & F: Multi-Agent Integration Readiness & Prioritized Implementation Roadmap

**Document ID:** `ZU-ISO-AUDIT-PART-E-F`  
**Evaluation Date:** October 31, 2026  
**Auditor:** Specialized System Architecture & AI Integration Auditor  
**Audit Scope:** Future Multi-Agent Architecture, Backend Extension Points, Phased Implementation Roadmap  
**Target Environments:** Quality Management Department (عمادة التطوير الأكاديمي وضمان الجودة) & Health Center (المركز الصحي)

---

## Part E: Future Multi-Agent Integration Readiness

### 1. Vision & Planned Multi-Agent Roles
The long-term objective of the Zarqa University ISO System (`ZU-ISO-System`) is to augment human auditors and quality personnel with a specialized multi-agent AI system designed to analyze documentary evidence, verify ISO clause conformity, identify nonconformities, and draft comprehensive audit reports.

```mermaid
flowchart TD
    subgraph Human Oversight & Governance Gate
        LA["Lead Auditor (Human)"]
        QM["Quality Manager (Human)"]
        Dean["Dean of Quality (Human)"]
    end

    subgraph Autonomous Multi-Agent Core (Agent Service)
        LO["1. Lead Orchestrator Agent"]
        AA["2. Applicability Agent"]
        ECA["3. Evidence Analysis & Citation Agent"]
        GAA["4. Compliance Gap Analysis Agent"]
        VCA["5. Verification Critic Agent (Adversarial)"]
        RA["6. Reporting Agent"]
    end

    subgraph ZU-ISO System (Core Backend & DB)
        API["ASP.NET Core Web API"]
        DB[(PostgreSQL zu_iso_db)]
        Store["Local Evidence Storage (.bin)"]
    end

    LA -->|"Trigger Agent Evaluation"| API
    API -->|"Event / Job Dispatch"| LO
    LO --> AA
    LO --> ECA
    Store -->|"Raw Evidence (PDF/DOCX/Images)"| ECA
    AA --> GAA
    ECA -->|"Citations & Extracted Clauses"| GAA
    GAA -->|"Preliminary Findings & Scores"| VCA
    VCA -->|"Critique / Hallucination Check"| GAA
    GAA -->|"Verified Gap Analysis"| RA
    RA -->|"Draft Audit Report & Findings"| LO
    LO -->|"Propose Draft Findings & Report"| API
    API -->|"Persist as Unapproved Drafts"| DB
    API -->|"Present for Review"| LA
    LA -->|"Accept / Modify / Reject"| HumanGate{"Human Approval Gate"}
    HumanGate -->|"Approved"| DB
```

#### Detailed Agent Profiles
1. **Lead Orchestrator Agent:** Coordinates workflow tasks between specialized sub-agents, monitors job progress, handles retries, and enforces human-review gates before any agent output can be promoted to official audit state.
2. **Applicability Agent:** Analyzes the target organizational unit's mandate (e.g., primary healthcare, patient triage, cold-chain medication storage) and maps relevant ISO standards and clauses (e.g., ISO 9001:2015 Clause 7.1.5, ISO 7101:2023, ISO 15189).
3. **Evidence Analysis & Citation Agent:** Ingests uploaded evidence documents (PDFs, scans, spreadsheets, policies), extracts text/tables via OCR, cross-references internal document procedures against ISO requirements, and extracts precise verbatim citations (page, paragraph, date).
4. **Compliance Gap Analysis Agent:** Evaluates whether cited evidence meets the required ISO conformity criteria, determines compliance scores (0-100%), and formulates structured findings (Major Nonconformity, Minor Nonconformity, Observation, Opportunity for Improvement).
5. **Verification Critic Agent (Adversarial):** Acts as an independent hallucination guard and quality checker. Re-reads the source document citations and verifies that the Gap Analysis Agent did not fabricate evidence, hallucinate non-existent procedural failures, or misquote text.
6. **Reporting Agent:** Compiles verified findings into the institutional 10-section audit report format (Executive Summary, Scope, Methodology, Clause Compliance Matrix, Nonconformity Summaries, and Recommendations).

---

### 2. Existing System Foundation Supporting Agents

| Existing Architectural Component | Current Implementation Status | How it Supports Multi-Agent Integration |
| :--- | :---: | :--- |
| **Relational Database (`zu_iso_db`)** | `COMPLETE` | Strict relational schema links `audits`, `iso_requirements`, `evidence_documents`, `evidence_versions`, and `audit_findings`. |
| **Evidence Metadata & Hashing** | `COMPLETE` | `evidence_versions` records SHA-256 hash, sanitized original filename, MIME type, and version numbers. |
| **Partitioned Storage Provider** | `COMPLETE` | `LocalFileSystemStorageProvider` stores files deterministically by `{unit_id}/{year}/{version_id}.bin` with anti-traversal security. |
| **Audit Status Machine & Audit Trail** | `COMPLETE` | `workflow_transitions` captures actor identity, timestamps, from/to states, and SHA-256 idempotency keys. |
| **Requirement Mapping Schema** | `COMPLETE` | `evidence_requirement_mappings` links specific evidence versions to ISO requirements with evaluation notes. |
| **Audit Findings Table** | `PARTIAL` | `audit_findings` table already exists with finding types (`MajorNonconformity`, `MinorNonconformity`, `Observation`, `OFI`). |

---

### 3. Missing Infrastructure Required for Multi-Agent Integration

The current ZU-ISO-System lacks several critical infrastructural pillars necessary to host autonomous agents:

```
┌────────────────────────────────────────────────────────────────────────┐
│                   MISSING AGENT INFRASTRUCTURE                         │
├────────────────────────────────┬───────────────────────────────────────┤
│ 1. Evidence Extraction & OCR   │ No PDF parsing, Word/Excel extraction, │
│    Pipeline                    │ or Tesseract OCR for scanned records. │
├────────────────────────────────┼───────────────────────────────────────┤
│ 2. Vector Embedding & Semantic │ No pgvector extension, embedding      │
│    Search Engine               │ generation, or chunking database.     │
├────────────────────────────────┼───────────────────────────────────────┤
│ 3. Agent Execution Audit Trail │ No tables tracking agent token usage, │
│    & Reasoning Logs            │ execution traces, or sub-agent steps. │
├────────────────────────────────┼───────────────────────────────────────┤
│ 4. Asynchronous Job Processing │ No background worker (Hangfire/RabbitMQ│
│    Engine                      │ /Celery) for multi-minute LLM jobs.  │
├────────────────────────────────┼───────────────────────────────────────┤
│ 5. Real-Time Streaming & Push  │ No WebSockets / SignalR for streaming │
│    Notifications               │ agent thoughts or real-time progress. │
├────────────────────────────────┼───────────────────────────────────────┤
│ 6. Human Review & Staging Gate │ No schema separating "AI Proposed"     │
│    Mechanism                   │ findings from official auditor records│
└────────────────────────────────┴───────────────────────────────────────┘
```

1. **Evidence Text Extraction & OCR Pipeline:**
   - The backend stores files as raw binary `.bin` streams. It has no text extraction capability.
   - For scanned medical records, maintenance logs, or signed calibration certificates at the Health Center, an OCR engine (e.g., Tesseract OCR or cloud vision API) is mandatory.
2. **Vector Embedding Storage & Semantic Search:**
   - Agents cannot perform semantic retrieval across large procedural handbooks without vector embeddings.
   - PostgreSQL requires enabling the `pgvector` extension and adding `evidence_embeddings` and `iso_requirement_embeddings` tables with cosine similarity indexes (`HNSW` / `IVFFlat`).
3. **Agent Execution Audit Trail & Token Accounting:**
   - Every agent action must be accountable under ISO 27001 / ISO 42001 (AI Management Systems).
   - Missing tables: `agent_execution_sessions`, `agent_step_logs`, `agent_evaluations`, and `model_token_usage`.
4. **Asynchronous Background Processing:**
   - Multi-agent reasoning passes take 30 to 180 seconds per evidence document.
   - Standard HTTP synchronous request/response will time out. The backend requires an asynchronous job engine (e.g., Hangfire for .NET or Celery/Redis for Python).
5. **Real-Time Push Notifications (WebSockets/SignalR):**
   - The UI currently relies on manual page polling.
   - An agent execution pipeline requires SignalR hubs to stream agent status updates (e.g., *"Evidence Extracted"*, *"Verifying Clause 7.1.5"*, *"Drafting Finding #1"*) directly to the Lead Auditor's screen.
6. **Staging / Quarantine Tables for AI Outputs:**
   - Agent outputs must never write directly to `audit_findings` or mutate `audits.status`.
   - Staging tables (`agent_proposed_findings`, `agent_draft_reports`) are required to hold AI proposals until explicitly reviewed, edited, and approved by the human Lead Auditor.

---

### 4. Integration Boundary & Protocol Architecture

#### Boundary Recommendation: Separate Python Microservice
- **Architectural Boundary:** Standalone Python microservice (`zu-iso-agent-service`) utilizing **FastAPI**, **LangGraph**, and **Pydantic AI**.
- **Rationale:**
  1. The Python ecosystem provides superior libraries for multi-agent state machines (LangGraph, CrewAI), document extraction (Docling, PyPDF, Unstructured), and evaluation (Ragas, TruLens).
  2. Isolates heavy GPU/CPU and LLM network workloads from the core ASP.NET Core transactional Web API.
  3. Prevents Python library dependency conflicts from affecting university operational database connections.

```mermaid
sequenceDiagram
    autonumber
    actor LA as Lead Auditor (Human)
    participant UI as React Frontend
    participant API as ASP.NET Core Web API
    participant DB as PostgreSQL (zu_iso_db)
    participant Agent as Python Agent Service (FastAPI)
    participant LLM as Frontier LLM / Vision Model

    LA->>UI: Click "Run AI Compliance Analysis"
    UI->>API: POST /api/v1/audits/{id}/agent-evaluation
    API->>DB: Check Transition (Must be in Assessment)
    API->>DB: Create Agent Execution Job (Status: Queued)
    API->>Agent: POST /api/v1/jobs/evaluate (AuditId, EvidenceUrls, Requirements)
    API-->>UI: Return JobId (HTTP 202 Accepted)
    UI-->>LA: Show Progress Modal (Listening via SignalR)

    rect rgb(240, 248, 255)
        Note over Agent,LLM: Asynchronous Agent Pipeline
        Agent->>Agent: Extract Text & Run OCR on Evidence
        Agent->>LLM: Applicability & Citation Analysis
        LLM-->>Agent: Extracted Citations & Mappings
        Agent->>LLM: Compliance Gap Formulation
        LLM-->>Agent: Draft Findings & Scores
        Agent->>LLM: Verification Critic (Adversarial Check)
        LLM-->>Agent: Critique Verification Report
        Agent->>API: POST /api/v1/audits/{id}/agent-callbacks/complete (Proposed Findings & Report)
    end

    API->>DB: Save to agent_proposed_findings (Status: PendingReview)
    API->>UI: SignalR Broadcast: Evaluation Complete
    UI-->>LA: Display "AI Findings Review Workspace"
    LA->>UI: Accept Finding 1, Edit Finding 2, Reject Finding 3
    UI->>API: POST /api/v1/audits/{id}/findings/commit-ai-proposals
    API->>DB: Insert into official audit_findings table
    API-->>UI: Findings Published to Audit Report
```

#### Communication Protocol
- **Control Plane:** REST / JSON with mutual API key authentication (`X-Agent-Secret`) and JWT validation.
- **Data Transfer:** Signed URLs or secure internal file streaming for binary evidence retrieval.
- **Event Plane:** Server-Sent Events (SSE) or ASP.NET Core SignalR for real-time progress updates to the frontend.

---

### 5. Mandatory Human-in-the-Loop Governance Gates

To comply with ISO 19011 (Guidelines for Auditing Management Systems) and Zarqa University governance policies, the following **hard restrictions** must be enforced:

1. **Zero Direct State Mutation:** No agent may trigger or authorize workflow transitions (e.g., T-03, T-04, T-07). All transitions remain the exclusive authority of authenticated human actors.
2. **Mandatory Human Review of Findings:** All agent-generated nonconformities must land in a quarantine state (`PendingReview`). They do not become official findings until the Lead Auditor clicks "Accept" or "Modify".
3. **Mandatory Human Sign-Off on Reports:** The Reporting Agent may draft the 10-section report, but the Lead Auditor must electronically sign the report before submission to the Quality Manager (T-04).
4. **Adversarial Critique Transparency:** The Verification Critic Agent's confidence scores and hallucination checks must be displayed directly to the human auditor alongside the recommendation.

---

## Part F: Prioritized Implementation Roadmap Proposal

The following phased roadmap organizes the evolution of the ZU-ISO-System from its current baseline to full operational pilot deployment and subsequent multi-agent integration.

```mermaid
gantt
    title ZU-ISO-System Implementation & Pilot Roadmap
    dateFormat  YYYY-MM
    section Phase 1: Core Hardening
    Stage 1 - Core Foundation & Login Repair       :done,    des1, 2026-11, 2026-11
    Stage 2 - Quality Management Operational Polish:active,  des2, 2026-11, 2026-12
    section Phase 2: Pilot Enablement
    Stage 3 - Health Center Pilot Readiness        :         des3, 2026-12, 2027-01
    Stage 4 - Minimum Approved Audit Workflow      :         des4, 2027-01, 2027-02
    section Phase 3: AI & Full Lifecycle
    Stage 5 - Advanced Multi-Agent Integration     :         des5, 2027-02, 2027-04
    Stage 6 - Controlled Pilot Evaluation & Closure:         des6, 2027-04, 2027-05
```

---

### Stage 1: Core Foundation & Login Repair

#### 1.1 Objective & Prerequisites
- **Objective:** Eliminate critical authentication blockers, resolve interface privilege exposure, and provide the missing frontend evidence-requirement mapping interface.
- **Prerequisites:** Stage 6.3.2.1 completed (T-02 accepted).
- **Estimated Complexity:** `Low`
- **Governance Dependencies:** None. Technical defect repair and UI alignment with existing backend contracts.

#### 1.2 Scope of Work
- **Authentication Repair:**
  - Update regular expression in [frontend/src/components/auth/LoginPage.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/auth/LoginPage.tsx) from `^\d{4}$` to `^\d{4,6}$` (or university employee number pattern).
  - Update regular expression in [backend/ZU.IsoSystem.Api/Controllers/AuthController.cs](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/AuthController.cs) to match.
  - Verify that all 6 seeded users can authenticate through the standard login page.
- **Frontend Role Gating:**
  - Refactor [frontend/src/App.tsx](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/App.tsx) navigation tabs:
    - `ROLE_QUALITY_OFFICER`: Hide "Quality Manager Dashboard", "Quality Officers & Handover", and "Organizational Units". Render scoped "Unit Evidence Workspace" and "Unit Audits".
    - `ROLE_LEAD_AUDITOR`: Render "Assigned Audits" and "Audit Evaluation Workspace". Hide administrative management buttons.
- **Evidence Requirement Mapping UI:**
  - Build `EvidenceRequirementMappingModal.tsx`.
  - Wire to existing backend endpoint: `POST /api/v1/evidence/mappings` using `api.ts#mapEvidenceRequirement`.
  - Allow Quality Officers to associate uploaded documents with ISO clauses and provide descriptive coverage notes.

#### 1.3 Acceptance Criteria
- [ ] Users `45632` (Health Center QO) and `41082` (Lead Auditor) log in successfully via standard `POST /api/v1/auth/login`.
- [ ] Quality Officers do not see buttons for "Schedule Audit" or "Appoint Quality Officer".
- [ ] Uploaded evidence can be linked to ISO requirements directly from the UI.
- [ ] Automated integration test verifies login and requirement mapping workflow.

---

### Stage 2: Quality Management Operational Polish

#### 2.1 Objective & Prerequisites
- **Objective:** Complete core operational capabilities for the Quality Management Department, including audit lifecycle modifications and institutional oversight visualization.
- **Prerequisites:** Stage 1 completed.
- **Estimated Complexity:** `Medium`
- **Governance Dependencies:** Institutional policy on audit rescheduling grounds and cancellation audit logs.

#### 2.2 Scope of Work
- **Audit Lifecycle Management:**
  - Backend: Add endpoints `POST /api/v1/audits/{id}/reschedule` and `POST /api/v1/audits/{id}/cancel` in `AuditsController`.
  - Enforce permission: Strictly `ROLE_QUALITY_MANAGER` only. Allowed only in `Draft` and `Ready` states.
  - Require formal reason code and textual justification; record audit trail in `workflow_transitions`.
- **Department Hierarchy Visualization:**
  - Backend: Update `OrganizationController.GetUnits` to return recursive parent-child tree data.
  - Frontend: Replace flat table in `Organizational Units` tab with an expandable tree view showing faculties and subordinate departments.
- **Executive Metrics & Handover Tracking:**
  - Update `DashboardService.GetMetricsAsync` to distinguish active vs. revoked appointments.
  - Display SLA countdown indicators for audits with upcoming collection deadlines.

#### 2.3 Acceptance Criteria
- [ ] Quality Manager can reschedule an audit in `Draft` or `Ready` state with mandatory justification.
- [ ] Lead Auditor or Quality Officer attempting to reschedule receives HTTP 403 Forbidden.
- [ ] Organizational units display hierarchical parent-child relationships in the UI.

---

### Stage 3: Health Center Pilot Readiness

#### 3.1 Objective & Prerequisites
- **Objective:** Prepare the system for the specific operational, regulatory, and privacy requirements of the Zarqa University Health Center (المركز الصحي).
- **Prerequisites:** Stage 1 & Stage 2 completed.
- **Estimated Complexity:** `Medium`
- **Governance Dependencies:** Approval of healthcare standard checklist (ISO 7101 / HCAC) and institutional patient data privacy policy.

#### 3.2 Scope of Work
- **Healthcare Quality Standard Seed:**
  - Seed healthcare-specific quality standards in PostgreSQL:
    - Standard: `ISO_7101_2023` (Management systems for healthcare organizations).
    - Clauses: Clinical governance, patient safety, infection prevention, medication management, medical records.
- **Clinical Data Privacy Guardrails:**
  - Frontend: Add mandatory patient privacy disclaimer banner to `EvidenceWorkspaceModal` for Health Center audits:
    *"تنبيه أمني وصحي: يُمنع رفع أي سجلات طبية تحتوي على بيانات شخصية للمرضى دون طمس كامل للأسماء والأرقام الوطنية."*
  - Add explicit acknowledgment checkbox: *"أقر بأن الوثائق المرفوعة خالية تماماً من البيانات الطبية الشخصية المعرفة للمرضى."*
- **Health Center Procedural Checklist:**
  - Add pre-configured evidence requirements for the Health Center (e.g., Clinic Licensing, Autoclave Sterilization Records, Emergency Cart Inspection Logs, Medication Expiry Checklists).

#### 3.3 Acceptance Criteria
- [ ] ISO 7101 / Healthcare requirements selectable during audit scheduling for `HEALTH_CENTER`.
- [ ] Health Center Quality Officer is blocked from uploading files without ticking the privacy de-identification acknowledgment.
- [ ] Predefined evidence checklist displays required clinical and administrative documents.

---

### Stage 4: Minimum Approved Audit Workflow for Pilot

#### 4.1 Objective & Prerequisites
- **Objective:** Activate and implement the minimum necessary workflow transitions to allow a complete pilot audit from evidence collection to quality review.
- **Prerequisites:** Stage 1, 2, and 3 completed; university governance approval for T-03 and T-04 activation.
- **Estimated Complexity:** `High`
- **Governance Dependencies:** **GOVERNANCE BLOCKER**: Formal activation of transition T-03 (`EvidenceCollection → Assessment`) and T-04 (`Assessment → QualityReview`). Approval of Lead Auditor sole evaluation authority.

#### 4.2 Scope of Work
- **Transition T-03 Activation (`EvidenceCollection → Assessment`):**
  - Implement precondition checks:
    - Mandatory actor: `ROLE_LEAD_AUDITOR` assigned to this audit.
    - Audit has at least 1 mapped evidence document or explicit justification.
    - Collection window has elapsed or Lead Auditor initiates early assessment.
- **Audit Findings Subsystem:**
  - Backend: Implement `FindingsController.cs` and `FindingService.cs`:
    - `POST /api/v1/audits/{id}/findings` (Lead Auditor logs Major/Minor/Observation/OFI).
    - `POST /api/v1/audits/{id}/findings/{findingId}/cap-response` (Quality Officer submits Corrective Action Plan).
    - `POST /api/v1/audits/{id}/findings/{findingId}/cap-evaluation` (Lead Auditor approves/rejects CAP).
  - Frontend: Implement `AuditFindingsManager.tsx` with role-scoped capabilities.
- **Transition T-04 Activation (`Assessment → QualityReview`):**
  - Actor: `ROLE_LEAD_AUDITOR` submits completed assessment to Quality Manager.
  - Preconditions: All mapped requirements evaluated; all nonconformities have assigned severity and CAP deadline.

#### 4.3 Acceptance Criteria
- [ ] Lead Auditor successfully transitions audit T-02 -> T-03.
- [ ] Lead Auditor logs a Minor Nonconformity linked to an ISO requirement.
- [ ] Health Center Quality Officer views the finding and submits a Corrective Action Plan (CAP).
- [ ] Lead Auditor approves the CAP and transitions audit T-03 -> T-04.
- [ ] Quality Manager receives the audit in `QualityReview` state.

---

### Stage 5: Advanced Multi-Agent System Integration

#### 5.1 Objective & Prerequisites
- **Objective:** Deploy the external Python Agent Service and integrate AI agents into the Lead Auditor's assessment workflow under strict human oversight gates.
- **Prerequisites:** Stage 4 completed; Python FastAPI microservice infrastructure provisioned; LLM API keys secured.
- **Estimated Complexity:** `High`
- **Governance Dependencies:** Approval of AI Auditing Ethics & Data Protection Policy (ISO 42001); approval of human-in-the-loop review mandates.

#### 5.2 Scope of Work
- **Agent Service Deployment:**
  - Deploy `zu-iso-agent-service` (FastAPI + LangGraph + PyPDF/Tesseract).
  - Implement the 6 specialized agents: Lead Orchestrator, Applicability, Evidence Analysis & Citation, Compliance Gap, Verification Critic, and Reporting Agent.
- **Backend AI Integration Endpoints:**
  - Implement `POST /api/v1/audits/{id}/agent/evaluate` in `AuditsController`.
  - Implement database staging table `agent_proposed_findings`.
  - Implement SignalR notification hub `AuditHub` for streaming analysis progress.
- **Frontend AI Review Workspace:**
  - Build `AgentReviewModal.tsx`:
    - Displays extracted text citations side-by-side with original PDF viewer.
    - Displays Compliance Gap score, rationale, and proposed finding type.
    - Displays Verification Critic confidence and hallucination score.
    - Action buttons: "Accept into Findings", "Edit Proposed Finding", "Reject".

#### 5.3 Acceptance Criteria
- [ ] Lead Auditor triggers AI evaluation on an uploaded Health Center policy document.
- [ ] Evidence Analysis Agent extracts text and identifies Clause 7.1.5 citations within 90 seconds.
- [ ] Gap Analysis Agent proposes a finding; Critic Agent validates the citation against source text.
- [ ] Proposed finding appears in Lead Auditor's staging view without mutating official audit status.
- [ ] Lead Auditor accepts the finding, which writes cleanly to `audit_findings` with `source = 'AI_ASSISTED'`.

---

### Stage 6: Controlled Pilot Evaluation & Final Audit Closure

#### 6.1 Objective & Prerequisites
- **Objective:** Conduct live pilot audits in the Quality Management Department and Health Center, followed by implementing the final institutional approval transitions (T-05 through T-10).
- **Prerequisites:** Stages 1 through 5 completed and validated in staging environment.
- **Estimated Complexity:** `High`
- **Governance Dependencies:** Approval of Dean of Quality sign-off protocols and transition engine T-05 to T-10.

#### 6.2 Scope of Work
- **Transitions T-05 to T-10 Implementation:**
  - T-05 (`QualityReview → SubmittedToDean`): Quality Manager submits reviewed audit report to the Dean.
  - T-06 (`SubmittedToDean → UnderRevision`): Dean requests procedural amendments.
  - T-07 (`SubmittedToDean → DeanApproved`): Dean formally signs off on the audit.
  - T-10 (`DeanApproved → Closed`): Quality Manager executes final closure after CAP verification.
- **Institutional 10-Section Report Export:**
  - Backend service generates branded PDF/Word audit report matching Zarqa University Deanship of Academic Development standards.
- **Pilot Audit Execution:**
  - Execute Pilot 1: Internal Quality Management Department Audit.
  - Execute Pilot 2: Health Center Quality & Clinical Safety Audit.

#### 6.3 Acceptance Criteria
- [ ] Both pilot audits successfully navigate the complete lifecycle from `Draft` to `Closed`.
- [ ] Dean of Quality executes electronic approval (T-07).
- [ ] Final 10-section PDF report generated, downloaded, and archived.
- [ ] Pilot evaluation report published with quantitative accuracy, time savings, and user satisfaction metrics.

---

## Roadmap Summary & Governance Dependencies Table

| Stage | Name | Target Environment | Key Technical Deliverables | Critical Governance Dependency | Complexity |
| :---: | :--- | :--- | :--- | :--- | :---: |
| **Stage 1** | Core Foundation & Login Repair | All Roles | Fix 4-digit regex; role-gated UI tabs; Evidence Requirement Mapping modal. | None (Engineering Bug Fix) | `Low` |
| **Stage 2** | Quality Management Polish | Quality Management | Audit reschedule/cancel; unit hierarchy tree; active vs historical officer metrics. | Audit cancellation policy | `Medium` |
| **Stage 3** | Health Center Pilot Readiness | Health Center | ISO 7101 standards seed; patient privacy disclaimer; clinical evidence checklist. | ISO 7101 adoption & privacy policy | `Medium` |
| **Stage 4** | Minimum Audit Workflow | All Roles | Activate T-03 & T-04; findings logging; CAP submission & evaluation engine. | **DEC-01 / T-03 Activation Approval** | `High` |
| **Stage 5** | Multi-Agent System Integration | Lead Auditors & QM | Python Agent Service; OCR extraction; verification critic; AI review UI. | AI Auditing & Ethics Policy (ISO 42001) | `High` |
| **Stage 6** | Pilot Evaluation & Audit Closure | Deanship & University | Activate T-05..T-10; 10-section PDF report generator; live pilot execution. | Dean approval sign-off protocol | `High` |
