# ZU-ISO-System — Architecture Decisions Record (ADR)

> **Document ID:** `ARCH-DOC-02`  
> **Status:** Draft Proposal for Phase 1 Review  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)

---

## 1. Architecture Decision Framework

This document tracks all formal Architecture Decision Records (ADRs) for the ZU-ISO-System. Decisions are categorized by lifecycle state:
- **APPROVED:** Evaluated and ratified as the foundational baseline.
- **OPEN:** Explicitly unresolved; alternatives, trade-offs, and required information are documented.
- **REJECTED:** Considered and rejected with explicit rationale.

---

## 2. Approved Architecture Decisions

### ADR-01: Core Backend Framework — ASP.NET Core Web API (C#)
- **Status:** APPROVED
- **Context:** Enterprise audit compliance requires high-throughput I/O, strong static typing, robust security middleware, enterprise database drivers, and compile-time correctness.
- **Decision:** Build the core backend as an **ASP.NET Core 9 Web API** in C#.
- **Rationale:** Native support for claims-based authorization, enterprise Entity Framework Core tooling, cross-platform performance on Linux/Windows, and strict separation of concerns.

### ADR-02: Backend Architectural Pattern — Modular Monolith
- **Status:** APPROVED
- **Context:** The system needs domain isolation between Identity, Audit Management, Evidence Handling, and AI Orchestration, but does not warrant the operational complexity and network latency of microservices.
- **Decision:** Structure the backend as a **Modular Monolith** using in-process module boundaries, explicit public interfaces, and dedicated database schemas.
- **Rationale:** Prevents "distributed monolith" pitfalls while ensuring high developer velocity, atomic database transactions when needed, and future extractability if a module later requires independent scaling.

### ADR-03: Primary Database Engine — PostgreSQL 16+
- **Status:** APPROVED
- **Context:** System requires ACID transactional safety for audit status transitions, robust relational foreign keys for organizational hierarchies, and native JSONB querying for unstructured ISO checklists and AI payloads.
- **Decision:** Utilize **PostgreSQL 16+** as the primary relational data store.
- **Rationale:** Open-source, battle-tested, rich JSONB indexing (`GIN`), row-level security capabilities, and excellent EF Core provider (`Npgsql`) support.

### ADR-04: Frontend Client Framework — React 18+ with TypeScript
- **Status:** APPROVED
- **Context:** The university user base spans administrative officers, quality managers, and auditors requiring responsive, interactive dashboards, rich table filtering, file upload tracking, and dynamic Arabic (RTL) / English (LTR) bidirectional switching.
- **Decision:** Develop a Single Page Application (SPA) using **React 18+**, **TypeScript (Strict Mode)**, and modern build tooling (Vite).
- **Rationale:** Rich ecosystem for component libraries, deterministic type contracts shared with backend OpenAPI specifications, and robust support for CSS Logical Properties.

### ADR-05: AI Service Isolation — Dedicated Local Python Microservice
- **Status:** APPROVED
- **Context:** ISO document parsing (PDF, DOCX, OCR), semantic embedding, and clause-level matching rely heavily on Python-centric scientific and NLP libraries (PyPDF, LangChain, PyTorch, HuggingFace, FastAPI).
- **Decision:** Implement AI capabilities in a **separate, local Python service (FastAPI)** communicating with the C# backend via internal HTTP REST contracts.
- **Rationale:** Isolates memory-intensive NLP runtimes from the primary C# web transaction pipeline; prevents Python crashes from disrupting official audit workflows.

### ADR-06: Strict Data Sovereign Air-Gap — Zero External AI Transmission
- **Status:** APPROVED
- **Context:** University accreditation records, faculty evaluations, and audit evidence contain sensitive institutional and personal data protected by university confidentiality policies.
- **Decision:** Institutional evidence and documents must **NEVER be transmitted to public cloud LLM endpoints** (e.g., OpenAI API, public Anthropic or Google Gemini cloud endpoints).
- **Rationale:** Compliance with institutional data governance, privacy regulations, and prevention of confidential evidence leakage. All AI inference runs on university-controlled infrastructure.

### ADR-07: Business Authority & Decision Ownership — C# Backend Exclusivity
- **Status:** APPROVED
- **Context:** There must be zero ambiguity regarding which subsystem has legal authority to transition audit workflows, grant permissions, or validate compliance.
- **Decision:** The **C# backend is the sole authority** for all authentication, authorization, state transitions, and audit records. The Python AI service is strictly **advisory** and cannot independently approve compliance, alter an audit status, or close an audit.
- **Rationale:** Guarantees deterministic business rules, strict auditability, and prevents non-deterministic algorithmic outputs from making binding institutional decisions.

### ADR-08: File Storage Abstraction — Local Dev Disk with Storage Provider Interface
- **Status:** APPROVED
- **Context:** Early local development needs zero cloud infrastructure dependencies, while production will require enterprise institutional storage.
- **Decision:** Implement storage behind an `IStorageProvider` interface. Initial implementation uses protected local filesystem directories with SHA-256 fingerprinting.
- **Rationale:** Decouples file persistence from application logic; enables seamless transition to institutional S3/SAN storage without modifying domain services.

### ADR-09: API Versioning Convention — `/api/v1` Prefix
- **Status:** APPROVED
- **Context:** Future revisions of mobile clients, external university portals, or upgraded AI interfaces must not break established API contracts.
- **Decision:** Enforce URL path versioning using `/api/v1/` across all Web API endpoints.
- **Rationale:** Explicit, human-readable, simple to route in reverse proxies, and compatible with OpenAPI / Swagger tooling.

### ADR-10: Deployment Assumptions — Local Development First
- **Status:** APPROVED
- **Context:** Immediate objective is rapid, verifiable local implementation and testing across developer workstations before provisioning institutional server clusters.
- **Decision:** Assume a local development environment (Docker Compose / native local services) as the baseline. Production infrastructure decisions remain formally open.

### ADR-11: Audit Closure & Reopening Authority — Exclusive Quality Manager Rule
- **Status:** PROPOSED (Pending confirmation against Zarqa University policy)
- **Context:** Audit closure has legal and accreditation ramifications. Authority must be deterministic and centralized.
- **Decision:** Only the **Quality Manager (`ROLE_QUALITY_MANAGER`)** is authorized to close an audit (`ReadyForClosure → Closed`) and execute controlled reopening (`Closed → Reopened`). Lead Auditors synthesize findings and recommend closure, but do not possess closure authority.
- **Rationale:** Ensures single-point institutional accountability, prevents premature closure by auditing teams, and aligns with the university quality deanship governance model.

### ADR-12: Quality Officer Appointment & Manual Task-by-Task Handover
- **Status:** PROVISIONAL USER-APPROVED (Pending formal institutional confirmation)
- **Context:** Replacing a Quality Officer during active audit cycles leaves in-flight drafts and open corrective actions requiring unambiguous transfer.
- **Decision:** The Quality Manager possesses exclusive authority to appoint and replace Quality Officers. Open tasks are transferred via an itemized, manual task-by-task disposition matrix (reassign to incoming officer, archive draft, or escalate to Faculty Dean), while historical submitted evidence permanently preserves the original author's attribution.
- **Rationale:** Eliminates uninspected bulk reassignment and avoids arbitrary grace periods; provides complete forensic transparency.

### ADR-13: Standard Adoption — ISO 21001:2018 Verification Status
- **Status:** FLAGGED FOR VERIFICATION
- **Context:** Multiple standards are referenced in project discussions, but applicable accreditation editions must match official university charters.
- **Decision:** Retain ISO 9001:2015 as the primary ratified standard. Explicitly flag ISO 21001:2018 as requiring formal verification regarding the applicable edition and university accreditation scope before frozen implementation.
- **Rationale:** Prevents building hardcoded standard schemas against an unratified educational standard edition.

---

## 3. Rejected Alternatives & Rationale

| Alternative Considered | Rejection Rationale |
| :--- | :--- |
| **Microservices Architecture (from Day 1)** | Excessive operational overhead, distributed transaction failures, network latency, and premature complexity for the initial university deployment scale. |
| **Direct Browser-to-Python AI Calls** | Bypasses C# authorization boundaries, risks exposing internal AI inference endpoints to end users, and breaks centralized audit logging. |
| **Direct Database Sharing between C# and Python** | Violates data ownership principles, risks database connection exhaustion, and creates tight coupling that complicates schema migrations. |
| **Public Cloud AI APIs (OpenAI, Anthropic, Cloud Gemini)** | Direct violation of institutional privacy and evidence confidentiality rules. University evidence must remain on-premise / air-gapped. |
| **Pure Multi-Tenant SaaS Partitioning (Tenant ID per Unit)** | Inappropriate for a university structure. Internal auditors and Quality Deanship must conduct cross-departmental rollups and university-wide oversight. |
| **Client-Side Authorization Enforcement Only** | Disabling or hiding buttons in React provides zero real security. All checks must be enforced in C# authorization handlers. |

---

## 4. Open Architecture Decisions (Under Investigation)

The following 10 architectural decisions remain **explicitly open** pending requirements verification and institutional stakeholder input:

```mermaid
flowchart TD
    subgraph OpenDecisions["10 Explicitly Open Architectural Decisions"]
        OD1["1. React/API Auth Transport\n(HttpOnly Cookies vs Bearer JWT)"]
        OD2["2. Institutional SSO / Active Directory\n(LDAP, ADFS, SAML 2.0, OAuth2)"]
        OD3["3. Production File Storage Provider\n(MinIO, Ceph, Local SAN, S3-Compatible)"]
        OD4["4. File Scanning & Antivirus Solution\n(ClamAV Daemon, Windows Defender API, ICAP)"]
        OD5["5. File Quotas, Size Limits & Retention Policy\n(50MB vs 100MB, Retention Duration)"]
        OD6["6. Production Hosting & Deployment Topology\n(Linux VMs, K8s, Docker Swarm, Windows Server)"]
        OD7["7. Disaster Recovery: RTO / RPO Targets\n(Backup cadence, WAL archiving, replica nodes)"]
        OD8["8. AI Model Selection & Local Hardware Specs\n(Model size: 7B vs 14B vs 8B quantized; GPU vs CPU)"]
        OD9["9. Performance & Acceptance Benchmarks\n(P95 API latency, concurrent auditor capacity)"]
        OD10["10. Final Database Schema Field Specification\n(Pending formal approval of clause checklist schemas)"]
    end

    classDef open fill:#fff9c4,stroke:#fbc02d,stroke-width:2px;
    class OD1,OD2,OD3,OD4,OD5,OD6,OD7,OD8,OD9,OD10 open;
```

Detailed impact analysis, trade-offs, and stakeholder questionnaires for each open decision are maintained in `docs/architecture/08-open-decisions-and-risks.md`.

