# ZU-ISO-System — Open Decisions, Institutional Dependencies & Risk Register

> **Document ID:** `ARCH-DOC-08`  
> **Status:** Active Working Document for Phase 1 Stakeholder Review  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)

---

## 1. Overview & Purpose

In compliance with Phase 1 architectural guidelines, undecided technical and institutional choices are **never silently converted into approved decisions**. This document formalizes the **10 mandatory open decisions**, evaluating the architectural impact, candidate options, trade-offs, initial recommendations, and the specific information required from Zarqa University to reach final closure.

---

## 2. Formal Analysis of the 10 Open Decisions

### Decision 1: React / Web API Authentication Transport
- **Impact:** Dictates frontend token management, CSRF attack surface, cross-tab session synchronization, and reverse proxy routing.
- **Candidate Options:**
  1. *Option A (HttpOnly, Secure, SameSite Cookies):* Eliminates JavaScript access to session tokens, neutralizing XSS token theft. Requires CSRF anti-forgery protection and careful sub-domain cookie configuration.
  2. *Option B (Authorization Header Bearer JWT in Memory):* Simple CORS handling across different domains, stateless backend verification. Susceptible to token loss on page refresh (unless refreshed via silent refresh) and XSS vulnerability if persisted in `localStorage`.
- **Architectural Trade-Off:** Option A provides superior security posture for browser-only institutional applications; Option B simplifies cross-origin mobile/desktop clients if envisioned in the future.
- **Recommendation:** **Option A (HttpOnly Secure Cookies with ASP.NET Core Antiforgery)** for local and web production, as ZU-ISO-System is a sensitive administrative web portal.
- **Information Needed from University:** Will the web client and API be hosted on the same origin / top-level domain (e.g., `iso.zu.edu.jo` and `iso.zu.edu.jo/api`) or separate subdomains?

---

### Decision 2: Institutional SSO & Active Directory Integration
- **Impact:** Determines whether users authenticate via Zarqa University institutional credentials or local database credentials.
- **Candidate Options:**
  1. *Option A (Microsoft Entra ID / Office 365 OAuth2/OIDC):* If Zarqa University uses Microsoft 365 for faculty/staff emails.
  2. *Option B (On-Premise Active Directory / ADFS / LDAP):* Direct Kerberos/LDAP integration against university domain controllers.
  3. *Option C (Hybrid Identity):* Local application-managed identity in Phase 1; pluggable external identity provider in Phase 2.
- **Architectural Trade-Off:** External SSO reduces password sprawl and automates de-provisioning, but requires network routes to university identity servers and institutional IT permissions.
- **Recommendation:** Proceed with **Option C (Local Identity with ASP.NET Core Identity)** during local development, keeping the user identity schema decoupled via external provider keys (`SubjectId`, `Issuer`) for seamless cutover.
- **Information Needed from University:** What identity provider does Zarqa University utilize for staff portals (Microsoft 365 OIDC, Google Workspace, ADFS, or LDAP)?

---

### Decision 3: Production File Storage Provider
- **Impact:** Determines evidence storage scaling, disaster recovery backups, high-availability replication, and filesystem permissions.
- **Candidate Options:**
  1. *Option A (Local Protected Filesystem / Institutional NAS/SAN):* Mounted directory via NFS/SMB on the university private server cluster. Simple, no external dependencies.
  2. *Option B (On-Premise Object Storage - MinIO / Ceph S3):* High-durability, S3-compatible API, built-in bucket replication and object locking (WORM).
- **Architectural Trade-Off:** Option A is easiest to maintain for university sysadmins; Option B provides true immutability and cloud-native scaling without lock-in.
- **Recommendation:** Abstract storage behind `IStorageProvider`. Use **Local Filesystem** for development; evaluate **MinIO** or **University SAN** for production.
- **Information Needed from University:** What enterprise storage infrastructure (SAN, NAS, or S3-compatible cluster) is available in the Zarqa University Computer Center?

---

### Decision 4: File-Scanning and Malware-Validation Solution
- **Impact:** Determines how uploaded documents are verified before promotion out of quarantine.
- **Candidate Options:**
  1. *Option A (ClamAV Daemon via TCP/Socket):* Open-source, local on-premise container, no external telemetry.
  2. *Option B (Windows Defender / Server Native Antivirus CLI):* Integrates with host OS protection if deployed on Windows Server.
  3. *Option C (Institutional ICAP Antivirus Appliance):* Network-level AV integration.
- **Architectural Trade-Off:** ClamAV is container-friendly and portable; Windows Defender is effective on Windows host environments.
- **Recommendation:** Define `IVirusScanner` interface. Provide a mock pass-through for offline unit testing, and a **ClamAV socket adapter** as the default production candidate.
- **Information Needed from University:** Does the university require integration with an existing campus-wide endpoint security solution (e.g., Kaspersky, Defender, Fortinet)?

---

### Decision 5: File Size Limits, Allowed File Types & Retention Policy
- **Impact:** Affects disk capacity planning, request timeout thresholds, and legal audit archival compliance.
- **Candidate Options:**
  - *File Size Limit:* 25 MB vs 50 MB vs 100 MB per file.
  - *MIME Types:* Strict whitelist (PDF, DOCX, XLSX, PNG, JPG) vs permissive archives (ZIP, RAR).
  - *Retention Period:* 5 years (standard ISO 9001 audit cycle) vs 10 years (Jordanian Higher Education accreditation regulations).
- **Architectural Trade-Off:** Larger file limits allow large curriculum annexes but increase upload latency and scanning memory footprint; permitting archives (ZIP) creates nested malware risks.
- **Recommendation:** Whitelist **PDF, DOCX, XLSX, PNG, JPG** only (disallow ZIP archives in Phase 1). Set maximum upload limit to **50 MB** per file. Propose a **7-year retention policy** for closed audit cycles.
- **Information Needed from University:** What is the legal retention duration mandate from the Deanship of Quality Assurance and Accreditation?

---

### Decision 6: Production Hosting & Deployment Topology
- **Impact:** Dictates CI/CD automation, orchestration, SSL certificate termination, and OS licensing.
- **Candidate Options:**
  1. *Option A (Docker Compose on Hardened Linux VM - Ubuntu 24.04 LTS):* Low operational complexity, reproducible container builds, simple monitoring.
  2. *Option B (Kubernetes Cluster / Rancher / OpenShift):* Advanced scalability and rolling updates; high operational complexity.
  3. *Option C (Windows Server 2022 + IIS):* Traditional university Windows environment.
- **Architectural Trade-Off:** Docker Compose on Linux is cost-effective and sufficient for university internal workloads (under 10,000 active staff/students).
- **Recommendation:** **Option A (Containerized Linux Stack via Docker Compose)** with Nginx reverse proxy.
- **Information Needed from University:** What virtual machine hosting environment is standard at Zarqa University (VMware vSphere on Linux, Hyper-V, or bare metal)?

---

### Decision 7: Disaster Recovery: RTO and RPO Targets
- **Impact:** Dictates PostgreSQL replication architecture, backup cadence, and snapshot frequency.
- **Candidate Options:**
  - *High Tier:* RPO < 15 minutes (continuous WAL archiving), RTO < 2 hours (hot standby replica).
  - *Medium Tier:* RPO < 24 hours (nightly pg_dump), RTO < 8 hours (cold restore).
- **Architectural Trade-Off:** Continuous replication requires secondary standby database servers and monitoring; nightly backups are simple but risk losing up to 24 hours of uploaded evidence during a catastrophic disk failure.
- **Recommendation:** Propose **RPO < 1 hour** (hourly WAL archiving) and **RTO < 4 hours** for production.
- **Information Needed from University:** What is the university's approved business continuity tier for administrative accreditation systems?

---

### Decision 8: Final AI Model Selection & Local Hardware Specifications
- **Impact:** Determines local server hardware procurement (VRAM, GPU vs CPU) and inference latency for Arabic/English document parsing.
- **Candidate Options:**
  1. *Option A (Local 7B/8B Parameter Quantized Model - e.g., Llama 3.1 8B Q4, Qwen 2.5 7B):* Runs on single consumer GPU (16GB VRAM) or high-core server CPU; fast inference, solid Arabic comprehension.
  2. *Option B (Local 14B/32B Parameter Model):* Superior clause nuance and reasoning; requires dual enterprise GPUs (2x RTX 4090 or A5000/A100) or slow CPU offloading.
  3. *Option C (Deterministic Rules + Embeddings Only):* Zero LLM inference; relies on BM25 + BGE-M3 multilingual embeddings for cosine similarity matching. Extremely lightweight, but lacks natural language synthesis.
- **Architectural Trade-Off:** High-parameter LLMs provide richer guidance but have steep GPU server cost; embedding-only approaches are lightweight but rigid.
- **Recommendation:** Implement a **hybrid pipeline**: BGE-M3 multilingual embeddings for rapid clause retrieval, combined with an 8B quantized model (e.g., Llama 3.1 8B or Qwen 2.5 7B) for advisory report generation.
- **Information Needed from University:** What dedicated server hardware (specifically NVIDIA GPU availability or server CPU cores/RAM) will be provisioned in the university data center for local AI?

---

### Decision 9: Measurable Performance & Acceptance Thresholds
- **Impact:** Defines the non-functional testing criteria (load testing, p95 latency, concurrency).
- **Candidate Options:**
  - *P95 Web API Response Time:* < 250 ms (read queries), < 800 ms (mutations).
  - *Concurrent Active Users:* 50 concurrent auditors and officers during peak audit submission weeks.
  - *AI Background Job Completion:* < 45 seconds for a 20-page document.
- **Recommendation:** Adopt the candidate thresholds above as Phase 1 non-functional design targets.
- **Information Needed from University:** What is the maximum expected number of simultaneous internal auditors and officers active during peak institutional audit cycles?

---

### Decision 10: Final Database Schema Field Specification
- **Impact:** Prevents premature database migration lock-in before ISO clause taxonomy and institutional forms are finalized.
- **Current Status:** The core entities in `docs/architecture/07-data-model-proposal.md` represent the structural baseline. Specific checklist questions, institutional accreditation codes, and departmental taxonomy remain open proposals.
- **Information Needed from University:** Official Zarqa University Quality Assurance audit templates, clause checklists, and non-conformance classification guidelines.

---

## 2.1. Institutional Governance Policies Pending Formal Ratification

| Policy Item | Proposed Specification Baseline | Current Status | Information Needed from Zarqa University |
| :--- | :--- | :---: | :--- |
| **G-01: Audit Closure & Reopening Authority** | Only the **Quality Manager** may close (`ReadyForClosure → Closed`) or reopen (`Closed → Reopened`) an audit. Lead Auditors recommend closure and synthesize findings, but cannot close an audit. | **PROPOSED RULE** | Formal confirmation that university accreditation bylaws restrict audit closure exclusively to the Quality Assurance Director. |
| **G-02: Quality Officer In-Flight Handover** | Manual, task-by-task disposition matrix administered directly by the Quality Manager during replacement (reassign, archive, escalate). | **PROVISIONAL USER-APPROVED** | Confirmation from Deans' Council on whether outgoing officers are permitted to retain temporary review on specific in-flight drafts. |
| **G-03: ISO 21001 Standard Adoption Scope** | ISO 9001:2015 is ratified baseline. ISO 21001:2018 is tracked as a provisional standard catalog entry. | **FLAGGED FOR VERIFICATION** | Written confirmation from Quality Deanship regarding whether ISO 21001:2018 is mandated for all academic faculties or specific pilot units. |

---

## 3. Architectural Risk Register & Mitigations

| Risk ID | Risk Description | Severity | Likelihood | Impact Area | Architectural Mitigation Strategy |
| :--- | :--- | :---: | :---: | :--- | :--- |
| **RSK-01** | **Confidential Evidence Leakage via Public AI APIs** | Critical | Low | Legal / Privacy | Hard architectural air-gap. C# backend only connects to local loopback Python service. No outbound internet routes allowed. |
| **RSK-02** | **Unauthorized Quality Officer Manipulation** | Critical | Low | Governance | C# policy strictly restricts appointment to Quality Manager. Hard deny for Unit Heads and SysAdmins. Audit log captures all attempts. |
| **RSK-03** | **Orphaned Tasks upon Officer Replacement** | High | Medium | Workflow | Explicit handover logic in C#: Quality Manager administers manual task-by-task disposition (reassign, archive, escalate); historical author IDs permanently preserved. |
| **RSK-04** | **Local AI Out-of-Memory / Server Freeze** | High | Medium | Reliability | Process isolation (FastAPI separate from C#); job queues with bounded concurrency; circuit breaker pattern in C# client. |
| **RSK-05** | **Evidence Tampering or Revision Erasure** | High | Low | Compliance | Append-only versioning with streaming SHA-256 calculation. Old files are never overwritten or deleted. |
| **RSK-06** | **Arabic RTL UI Usability Breakdown** | Medium | Medium | User Adoption | Strict adoption of `arabic-rtl-engineering` skill: CSS Logical Properties, Cairo typography, bidirectional icon rules, and WCAG 2.2 testing. |
| **RSK-07** | **Large File Upload DOS Attack** | Medium | Medium | Security | Multipart streaming with hard 50MB cap, magic-byte sniffing, and mandatory quarantine before user access. |

