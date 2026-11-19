# ZU-ISO-System — System Overview & Architecture Topology

> **Document ID:** `ARCH-DOC-01`  
> **Status:** Draft Proposal for Phase 1 Review  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)  
> **Classification:** Institutional Internal

---

## 1. Executive Summary & Purpose

The **ZU-ISO-System** is an enterprise institutional audit and evidence management platform engineered for **Zarqa University (ZU)**. The system governs the lifecycle of internal and external quality assurance audits against international standards (including ISO 9001:2015 for Quality Management Systems, and ISO 21001:2018 for Educational Organizations Management Systems *[Flagged: edition and scope subject to verification against the applicable official standard and Zarqa University requirements]*, along with related institutional benchmarks).

The system addresses four primary operational imperatives:
1. **Auditable Evidence Integrity:** Elimination of untracked physical papers or ad-hoc shared drives through immutable, SHA-256 fingerprinted, versioned evidence repositories.
2. **Deterministic Quality Governance:** Strict separation between organizational units under audit and the independent Quality Assurance Deanship, enforcing immutable authorization rules and transparent audit trails.
3. **Assisted Gap Analysis (AI-in-the-Loop):** Air-gapped, on-premise local machine intelligence that assists human auditors in matching institutional documentation against ISO clause criteria without delegating final compliance decisions to an algorithm.
4. **Bilingual University Operations:** Seamless, native Arabic (RTL) and English (LTR) experiences reflecting official Zarqa University administrative workflows.

---

## 2. High-Level Architecture Topology

The system is organized as a decoupled, multi-tiered architecture with strict domain boundaries and clear responsibilities:

```mermaid
flowchart TD
    subgraph ClientTier["Client Tier (Untrusted Browser Environment)"]
        SPA["React 18 + TypeScript SPA\n(Bilingual Arabic RTL / English LTR)"]
    end

    subgraph SecurityBoundary["Institutional Network / API Perimeter"]
        direction TB

        subgraph BackendTier["Core Backend Service (ASP.NET Core 9 Web API - Modular Monolith)"]
            API_GW["API Controllers & Middleware\n(/api/v1/*)\n(AuthN, AuthZ, Rate-Limiting, Idempotency)"]
            
            subgraph Modules["Domain Modules (In-Process Decoupled Modules)"]
                MOD_IDENTITY["Identity & Organizational Hierarchy Module"]
                MOD_AUDIT["Audit & Workflow Management Module"]
                MOD_EVIDENCE["Evidence Lifecycle & Document Management Module"]
                MOD_AI_CLIENT["AI Orchestration & Integration Client"]
                MOD_AUDIT_TRAIL["Immutable Audit Trail & Compliance Log"]
            end

            API_GW --> MOD_IDENTITY
            API_GW --> MOD_AUDIT
            API_GW --> MOD_EVIDENCE
            API_GW --> MOD_AUDIT_TRAIL
            MOD_AUDIT <--> MOD_EVIDENCE
            MOD_EVIDENCE --> MOD_AI_CLIENT
        end

        subgraph StorageTier["Data & Persistence Tier"]
            PG[("PostgreSQL 16+\n(Relational Schema, JSONB Logs,\nTemporal Lineage)")]
            FS[("Evidence File Storage Abstraction\n(Local Dev Filesystem / Secure Institutional SAN)")]
        end

        subgraph AITier["AI Processing Tier (Isolated Local Service)"]
            PY_AI["FastAPI Python Microservice\n(Local CPU/GPU Inference, PyPDF/Docx Parser,\nSemantic Matcher, Advisory Scoring)"]
        end
    end

    SPA <-->|"HTTP/HTTPS REST (/api/v1)\nStrict Auth & CORS"| API_GW
    MOD_IDENTITY <-->|"EF Core 9 / Npgsql"| PG
    MOD_AUDIT <-->|"EF Core 9 / Npgsql"| PG
    MOD_EVIDENCE <-->|"EF Core 9 / Npgsql"| PG
    MOD_AUDIT_TRAIL <-->|"EF Core 9 (Append-Only)"| PG
    MOD_EVIDENCE <-->|"Streaming I/O (SHA-256 Verification)"| FS
    MOD_AI_CLIENT <-->|"Internal Loopback HTTP/mTLS\n(Strict JSON Schema, Job Tickets)"| PY_AI

    classDef client fill:#e1f5fe,stroke:#0288d1,stroke-width:2px;
    classDef backend fill:#e8f5e9,stroke:#2e7d32,stroke-width:2px;
    classDef storage fill:#fff3e0,stroke:#f57c00,stroke-width:2px;
    classDef ai fill:#f3e5f5,stroke:#7b1fa2,stroke-width:2px;
    class SPA client;
    class API_GW,MOD_IDENTITY,MOD_AUDIT,MOD_EVIDENCE,MOD_AI_CLIENT,MOD_AUDIT_TRAIL backend;
    class PG,FS storage;
    class PY_AI ai;
```

---

## 3. Subsystems and Technical Responsibilities

| Subsystem | Technology Stack | Core Responsibilities | Architectural Constraints |
| :--- | :--- | :--- | :--- |
| **Frontend Client** | React 18, TypeScript, Tailwind CSS, Radix UI | - Responsive bilingual UI (Arabic RTL & English LTR).<br>- Role-tailored dashboards and task queues.<br>- Resumable file upload coordination and progress display.<br>- Visual representation of ISO compliance workflows. | - **Zero Security Authority:** All access permissions must be re-validated on the server.<br>- No direct communication with Python AI service or database. |
| **Core Web API** | ASP.NET Core 9 (C#), Modular Monolith | - Sole authority for authentication, RBAC, and ABAC.<br>- State machine enforcement for audit lifecycle transitions.<br>- File ingestion, validation, hashing (SHA-256), and metadata storage.<br>- Orchestration of AI background jobs and dispatching.<br>- Immutable audit trail generation for every state change. | - Modular Monolith: cross-module boundaries enforced in-process.<br>- All official compliance determinations owned in C# domain logic. |
| **Relational Database** | PostgreSQL 16+ | - Relational storage for organizational hierarchy, audits, requirements, findings, and evidence metadata.<br>- Append-only audit logs with transactional consistency.<br>- JSONB document storage for unstructured clause checklists and AI output snapshots. | - Normalized relational design for critical foreign keys.<br>- No direct database access from Python or React frontend. |
| **File Storage Subsystem** | `IStorageProvider` abstraction (Local dev disk initially) | - Binary storage of evidence files with SHA-256 content-addressable or UUID-based naming.<br>- Quarantine area for files undergoing technical validation.<br>- Read streaming through backend authorization gate. | - No public direct web URLs (files never served unauthenticated).<br>- Ready to swap to institutional S3/SAN without code changes. |
| **AI Assessment Service** | Python 3.11+, FastAPI, Pydantic V2 | - Document text extraction (OCR, PDF, DOCX).<br>- Clause extraction and semantic matching against ISO requirements.<br>- Identification of missing artifacts and confidence scoring.<br>- Structured JSON recommendations returned to C# API. | - **Advisory Only:** Cannot transition audit states or issue compliance certificates.<br>- **Air-gapped / Local:** Institutional evidence must NEVER leave local infrastructure. |

---

## 4. Trust Boundaries and Security Perimeters

```mermaid
flowchart LR
    subgraph TB1["Untrusted Zone"]
        User["End User Browser\n(Student, Faculty, Officer, Auditor)"]
    end

    subgraph TB2["Perimeter A: Transport & Authentication Gate"]
        Gateway["Reverse Proxy / TLS 1.3 / WAF\nCORS Policy & Rate Limiting"]
    end

    subgraph TB3["Perimeter B: Core Authorization Domain (C# ASP.NET Core)"]
        AuthZ["C# Authorization Engine\n(Quality Manager Exclusivity, OU Scoping)"]
        Domain["C# Domain & Workflow Engine\n(State Machine, Event Dispatcher)"]
    end

    subgraph TB4["Perimeter C: Internal Isolated Subsystems"]
        DB[("PostgreSQL\n(Authenticated Connection Pool)")]
        Storage[("Quarantine & Evidence Storage\n(Protected OS Directory / ACLs)")]
        PyAI["Python AI Service\n(Loopback Only: 127.0.0.1, No External Route)"]
    end

    User <-->|"HTTPS (Untrusted Payload)"| Gateway
    Gateway <-->|"Validated HTTP Request"| AuthZ
    AuthZ --> Domain
    Domain <-->|"Parameterized SQL"| DB
    Domain <-->|"Buffered Stream (SHA-256)"| Storage
    Domain <-->|"Internal Job JSON"| PyAI

    classDef red fill:#ffebee,stroke:#c62828,stroke-width:2px;
    classDef yellow fill:#fffde7,stroke:#fbc02d,stroke-width:2px;
    classDef green fill:#e8f5e9,stroke:#2e7d32,stroke-width:2px;
    class TB1 red;
    class TB2,TB4 yellow;
    class TB3 green;
```

### Trust Boundary Analysis

1. **Perimeter A: Browser Client to ASP.NET Core Web API**
   - **Threat Model:** Spoofed request headers, unauthorized role escalation, forged tokens, malicious file uploads (macros, executables, zip bombs), XSS, CSRF.
   - **Mitigation:** Server-side token/session validation, claims-based authorization handlers, strict CORS, multipart request limits, antivirus/magic-byte file inspection before file acceptance.

2. **Perimeter B: Core Backend to Python AI Service**
   - **Threat Model:** Unauthorized AI invocation, model poisoning, prompt injection in evidence text, denial-of-service via massive PDF payloads.
   - **Mitigation:** Loopback-only binding (`127.0.0.1` or isolated container network); strict JSON schema validation via Pydantic; sanitized text inputs; timeout and bounded resource limits per job; AI output treated as untrusted user input requiring human auditor verification.

3. **Perimeter C: Institutional Evidence Isolation (Air-Gap Constraint)**
   - **Constraint:** Zarqa University internal documentation, faculty assessments, and institutional audit records must **never** be transmitted to public cloud LLMs (OpenAI, public Gemini API, Anthropic, etc.).
   - **Enforcement:** The AI service must run purely locally (e.g., local Ollama, ONNX runtime, HuggingFace Transformers, or institutional dedicated offline inference). Outbound internet access from the AI worker environment is firewalled by default.

---

## 5. Domain Authority & Decision Ownership

A foundational architectural rule of ZU-ISO-System is the **explicit separation between algorithmic advisory analysis and legal institutional authority**:

| Capability / Action | C# Backend Modular Monolith | Python AI Service | Human Role (Auditor / QM) |
| :--- | :---: | :---: | :---: |
| Authenticate User Identity | **Sole Authority** | No Access | Passive Subject |
| Verify Role Permissions & OU Scopes | **Sole Authority** | No Access | Subject to Check |
| Appoint or Replace Quality Officers | **Sole Authority** | No Access | Quality Manager Only |
| Accept & Hash Evidence File (SHA-256) | **Sole Authority** | No Access | Uploader Action |
| Extract Text & Match Against Clauses | Orchestrator | **Execution Engine** | None |
| Generate Gap Analysis & Recommendations | Consumer of Output | **Advisory Generator** | None |
| Evaluate Evidence Sufficiency | Records Decision | Provides Suggestion | **Auditor Determination** |
| Execute Audit Workflow State Transitions | **State Machine Gatekeeper** | **FORBIDDEN** | Authorized Role Action |
| Final ISO Compliance Approval & Audit Closure | Enforces Rule & Signature | **FORBIDDEN** | **Quality Manager Solely** *(Proposed rule pending ZU confirmation; Lead Auditor recommends)* |
| Controlled Audit Reopening | Enforces Justification & Revision | **FORBIDDEN** | **Quality Manager Solely** *(Proposed rule pending ZU confirmation)* |

---

## 6. Organizational Hierarchy Model

Zarqa University operates with a structured, multi-level academic and administrative hierarchy that directly dictates data access and audit scoping:

```mermaid
flowchart TD
    ZU["Zarqa University (Presidency / Board)"]
    QA["Deanship of Quality Assurance & Accreditation\n(Quality Manager: System-Wide Authority)"]
    
    COLLEGES["Colleges / Faculties\n(e.g., Faculty of IT, Faculty of Nursing)"]
    DIRECTORATES["Administrative Directorates\n(e.g., HR, Admissions & Registration, IT Center)"]
    CENTERS["Specialized Centers & Facilities\n(e.g., Energy Research Center, Library, Health Clinic)"]

    DEPTS["Academic Departments\n(e.g., Computer Science, Software Engineering)"]

    ZU --> QA
    ZU --> COLLEGES
    ZU --> DIRECTORATES
    ZU --> CENTERS
    COLLEGES --> DEPTS

    QA -.->|"Appoints & Oversees Quality Officers"| COLLEGES
    QA -.->|"Appoints & Oversees Quality Officers"| DIRECTORATES
    QA -.->|"Appoints & Oversees Quality Officers"| CENTERS
```

- **Scope 1: University-Wide** — The Presidency and the Deanship of Quality Assurance possess university-wide oversight. The Quality Manager exercises administrative jurisdiction over quality compliance across all units.
- **Scope 2: Organizational Unit (OU)** — Each College, Directorate, Center, or Facility is an independent auditable unit.
- **Scope 3: Sub-Unit (Department)** — Specific academic departments or administrative divisions nested beneath a primary organizational unit.
- **Scope 4: Audit Cycle & Assignment** — Internal Auditors are assigned by the Quality Manager to specific audit engagements, granting time-bounded, scope-restricted access to the targeted unit's evidence and checklists.

