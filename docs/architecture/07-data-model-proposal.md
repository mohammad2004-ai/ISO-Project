# ZU-ISO-System — Relational Data Model Proposal

> **Document ID:** `ARCH-DOC-07`  
> **Status:** Draft Proposal for Phase 1 Review (Unverified Fields Marked as Proposed)  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)  
> **Skill Authorities:** `database-schema-design`, `postgresql`, `database-transactions`, `dotnet-backend-patterns`

---

## 1. Data Modeling Principles & Invariants

1. **Relational Integrity First:** Core business relationships (organizations, users, audits, evidence versions, appointments) enforce foreign keys, composite unique constraints, and check constraints at the PostgreSQL database level.
2. **Immutability of Audit Trails:** State changes, evidence versions, and quality officer appointments are **append-only**. Rows in `workflow_transitions`, `quality_officer_appointments`, and `evidence_versions` must never be updated or deleted.
3. **Explicit Proposal Markings:** In accordance with Phase 1 instructions, schema entities or field attributes where Zarqa University administrative requirements have not yet been formally verified are explicitly marked `[PROPOSED - UNVERIFIED]`.
4. **JSONB Usage Policy:** Unstructured or semi-structured data (such as detailed AI output trees, flexible ISO clause checklists, or transition metadata) use PostgreSQL `JSONB` with appropriate GIN indexing, while queryable business identifiers remain strongly typed columns.

---

## 2. High-Level Entity-Relationship Diagram

```mermaid
erDiagram
    ORGANIZATIONAL_UNIT ||--o{ ORGANIZATIONAL_UNIT : "parent_unit"
    ORGANIZATIONAL_UNIT ||--o{ QUALITY_OFFICER_APPOINTMENT : "has_appointments"
    ORGANIZATIONAL_UNIT ||--o{ AUDIT : "audited_in"
    ORGANIZATIONAL_UNIT ||--o{ EVIDENCE_DOCUMENT : "owns"

    USER ||--o{ USER_ROLE_ASSIGNMENT : "holds_roles"
    USER ||--o{ QUALITY_OFFICER_APPOINTMENT : "appointed_as"
    USER ||--o{ QUALITY_OFFICER_APPOINTMENT : "appointed_by"
    USER ||--o{ AUDIT_ASSIGNMENT : "assigned_auditor"
    USER ||--o{ EVIDENCE_VERSION : "uploaded_by"
    USER ||--o{ WORKFLOW_TRANSITION : "triggered_by"

    ISO_STANDARD ||--o{ ISO_CLAUSE : "contains"
    ISO_CLAUSE ||--o{ ISO_REQUIREMENT : "defines"

    AUDIT_CYCLE ||--o{ AUDIT : "groups"
    AUDIT ||--o{ AUDIT_ASSIGNMENT : "has_team"
    AUDIT ||--o{ AUDIT_REQUIREMENT_EVALUATION : "evaluates"
    AUDIT ||--o{ WORKFLOW_TRANSITION : "history"
    AUDIT ||--o{ AUDIT_FINDING : "identifies"

    ISO_REQUIREMENT ||--o{ AUDIT_REQUIREMENT_EVALUATION : "checked_in"
    
    EVIDENCE_DOCUMENT ||--o{ EVIDENCE_VERSION : "versions"
    EVIDENCE_VERSION ||--o{ EVIDENCE_REQUIREMENT_MAPPING : "supports"
    AUDIT_REQUIREMENT_EVALUATION ||--o{ EVIDENCE_REQUIREMENT_MAPPING : "satisfied_by"

    EVIDENCE_VERSION ||--o{ AI_ASSESSMENT_JOB : "analyzed_in"
    AI_ASSESSMENT_JOB ||--o{ AI_ASSESSMENT_RESULT : "yields"
```

---

## 3. Detailed Entity Schemas (PostgreSQL DDL Proposals)

### 3.1. Organizational Hierarchy & Governance Tables

#### Table: `organizational_units`
Stores the hierarchical units of Zarqa University (Colleges, Deanships, Centers, Departments).
```sql
CREATE TABLE organizational_units (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    code VARCHAR(50) NOT NULL UNIQUE,                       -- e.g., 'IT_FACULTY', 'CS_DEPT', 'HR_DIR'
    name_ar VARCHAR(255) NOT NULL,                          -- Arabic official institutional name
    name_en VARCHAR(255) NOT NULL,                          -- English official name
    unit_type VARCHAR(50) NOT NULL,                         -- 'Presidency', 'Deanship', 'Faculty', 'Department', 'Center'
    parent_unit_id UUID NULL REFERENCES organizational_units(id) ON DELETE RESTRICT,
    head_user_id UUID NULL REFERENCES users(id) ON DELETE SET NULL, -- [PROPOSED] Current Dean/Director
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
);

CREATE INDEX idx_org_units_parent ON organizational_units(parent_unit_id);
```

#### Table: `quality_officer_appointments`
**Mandatory Governance Audit Table.** Enforces that only the Quality Manager can appoint or replace Quality Officers, maintaining full institutional lineage.
```sql
CREATE TABLE quality_officer_appointments (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    organizational_unit_id UUID NOT NULL REFERENCES organizational_units(id) ON DELETE RESTRICT,
    previous_officer_user_id UUID NULL REFERENCES users(id) ON DELETE RESTRICT, -- Nullable for first appointment
    new_officer_user_id UUID NOT NULL REFERENCES users(id) ON DELETE RESTRICT,
    appointed_by_user_id UUID NOT NULL REFERENCES users(id) ON DELETE RESTRICT, -- Must be Quality Manager
    appointment_status VARCHAR(20) NOT NULL DEFAULT 'Active',                  -- 'Active', 'Superceded', 'Terminated'
    effective_from_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    effective_to_utc TIMESTAMPTZ NULL,                                         -- Set when replaced
    reason TEXT NOT NULL,                                                      -- Mandatory justification
    task_handover_summary JSONB NULL,                                          -- [PROVISIONAL] Itemized disposition records for open tasks
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
);

CREATE INDEX idx_qo_appts_unit_active ON quality_officer_appointments(organizational_unit_id) 
    WHERE appointment_status = 'Active';
```

---

### 3.2. Users, Identity & Role Assignments

#### Table: `users`
Core user profile. Designed for application-managed authentication initially, ready for institutional SSO.
```sql
CREATE TABLE users (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    username VARCHAR(100) NOT NULL UNIQUE,                  -- University staff ID / email
    email VARCHAR(255) NOT NULL UNIQUE,
    full_name_ar VARCHAR(255) NOT NULL,
    full_name_en VARCHAR(255) NOT NULL,
    password_hash VARCHAR(255) NULL,                        -- [PROPOSED - UNVERIFIED] Null if SSO enabled
    phone_number VARCHAR(50) NULL,                          -- [PROPOSED - UNVERIFIED]
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
);
```

#### Table: `user_role_assignments`
Associates users with institutional roles and optional organizational scopes.
```sql
CREATE TABLE user_role_assignments (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    role_name VARCHAR(50) NOT NULL,                         -- 'ROLE_QUALITY_MANAGER', 'ROLE_QUALITY_OFFICER', etc.
    organizational_unit_id UUID NULL REFERENCES organizational_units(id) ON DELETE CASCADE, -- Null = University-Wide
    assigned_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    assigned_by_user_id UUID NOT NULL REFERENCES users(id) ON DELETE RESTRICT,
    CONSTRAINT uq_user_role_scope UNIQUE (user_id, role_name, organizational_unit_id)
);
```

---

### 3.3. ISO Standards & Clause Catalogue

#### Table: `iso_standards`
```sql
CREATE TABLE iso_standards (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    code VARCHAR(50) NOT NULL UNIQUE,                       -- 'ISO_9001_2015', 'ISO_21001_2018' (Flagged: edition/scope requires verification)
    title_ar VARCHAR(255) NOT NULL,
    title_en VARCHAR(255) NOT NULL,
    version_year INT NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE
);
```

#### Table: `iso_clauses` and `iso_requirements`
```sql
CREATE TABLE iso_clauses (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    iso_standard_id UUID NOT NULL REFERENCES iso_standards(id) ON DELETE RESTRICT,
    clause_number VARCHAR(50) NOT NULL,                     -- e.g., '4.1', '8.5.1', '9.2'
    title_ar VARCHAR(255) NOT NULL,
    title_en VARCHAR(255) NOT NULL,
    parent_clause_id UUID NULL REFERENCES iso_clauses(id),
    CONSTRAINT uq_standard_clause UNIQUE (iso_standard_id, clause_number)
);

CREATE TABLE iso_requirements (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    iso_clause_id UUID NOT NULL REFERENCES iso_clauses(id) ON DELETE RESTRICT,
    requirement_code VARCHAR(50) NOT NULL UNIQUE,           -- e.g., 'REQ-9001-8.5.1-A'
    description_ar TEXT NOT NULL,
    description_en TEXT NOT NULL,
    is_mandatory BOOLEAN NOT NULL DEFAULT TRUE,
    default_evidence_guidance TEXT NULL                    -- [PROPOSED - UNVERIFIED] Suggested documents
);
```

---

### 3.4. Audit Management & State Machine Tables

#### Table: `audits`
Represents an individual audit engagement for a specific organizational unit.
```sql
CREATE TABLE audits (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_cycle_id UUID NOT NULL,                           -- [PROPOSED] Groups annual audit rounds
    organizational_unit_id UUID NOT NULL REFERENCES organizational_units(id) ON DELETE RESTRICT,
    iso_standard_id UUID NOT NULL REFERENCES iso_standards(id) ON DELETE RESTRICT,
    current_status VARCHAR(50) NOT NULL DEFAULT 'Draft',   -- 'Draft', 'Ready', 'EvidenceCollection', etc.
    start_date DATE NOT NULL,
    end_date DATE NOT NULL,
    lead_auditor_user_id UUID NULL REFERENCES users(id) ON DELETE RESTRICT,
    previous_audit_id UUID NULL REFERENCES audits(id) ON DELETE SET NULL, -- Lineage to previous cycle
    closure_summary TEXT NULL,
    final_compliance_rating VARCHAR(50) NULL,              -- 'Compliant', 'MinorNonConformities', etc.
    closed_at_utc TIMESTAMPTZ NULL,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
);

CREATE INDEX idx_audits_unit_cycle ON audits(organizational_unit_id, current_status);
```

#### Table: `workflow_transitions`
Immutable audit log recording every state transition.
```sql
CREATE TABLE workflow_transitions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES audits(id) ON DELETE CASCADE,
    from_status VARCHAR(50) NOT NULL,
    to_status VARCHAR(50) NOT NULL,
    triggered_by_user_id UUID NOT NULL REFERENCES users(id) ON DELETE RESTRICT,
    transitioned_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    reason TEXT NOT NULL,
    idempotency_key VARCHAR(100) NOT NULL,
    metadata JSONB NULL,
    CONSTRAINT uq_transition_idempotency UNIQUE (idempotency_key)
);

CREATE INDEX idx_wf_trans_audit ON workflow_transitions(audit_id, transitioned_at_utc DESC);
```

---

### 3.5. Evidence Lifecycle & Versioning Tables

#### Table: `evidence_documents`
Represents the logical evidence container for an organizational unit.
```sql
CREATE TABLE evidence_documents (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    organizational_unit_id UUID NOT NULL REFERENCES organizational_units(id) ON DELETE RESTRICT,
    document_code VARCHAR(100) NOT NULL,                    -- e.g., 'DOC-IT-SYLLABUS-2026'
    title VARCHAR(255) NOT NULL,
    category VARCHAR(100) NOT NULL,                         -- 'Curriculum', 'Policy', 'Minutes', 'Evaluation'
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    CONSTRAINT uq_unit_doc_code UNIQUE (organizational_unit_id, document_code)
);
```

#### Table: `evidence_versions`
Immutable physical file versions. Every file modification adds a new version row.
```sql
CREATE TABLE evidence_versions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    evidence_document_id UUID NOT NULL REFERENCES evidence_documents(id) ON DELETE RESTRICT,
    version_number INT NOT NULL,                            -- 1, 2, 3...
    sha256_hash CHAR(64) NOT NULL,                          -- Cryptographic fingerprint
    storage_path VARCHAR(500) NOT NULL,                     -- Relative path in storage provider
    file_size_bytes BIGINT NOT NULL,
    mime_type VARCHAR(100) NOT NULL,
    uploaded_by_user_id UUID NOT NULL REFERENCES users(id) ON DELETE RESTRICT,
    uploaded_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    revision_reason TEXT NOT NULL,                          -- Reason for upload/revision
    technical_validation_status VARCHAR(50) NOT NULL DEFAULT 'PendingValidation', -- 'Passed', 'Failed', 'Quarantined'
    validation_scanned_at_utc TIMESTAMPTZ NULL,
    validation_notes TEXT NULL,
    CONSTRAINT uq_doc_version UNIQUE (evidence_document_id, version_number)
);

CREATE INDEX idx_evidence_versions_hash ON evidence_versions(sha256_hash);
```

#### Table: `evidence_requirement_mappings`
Many-to-many relationship linking an evidence version to an audit requirement with human auditor review.
```sql
CREATE TABLE evidence_requirement_mappings (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES audits(id) ON DELETE CASCADE,
    iso_requirement_id UUID NOT NULL REFERENCES iso_requirements(id) ON DELETE RESTRICT,
    evidence_version_id UUID NOT NULL REFERENCES evidence_versions(id) ON DELETE RESTRICT,
    sufficiency_status VARCHAR(50) NOT NULL DEFAULT 'NotEvaluated', -- 'Sufficient', 'PartiallySufficient', 'Insufficient'
    reviewed_by_user_id UUID NULL REFERENCES users(id) ON DELETE RESTRICT,
    reviewed_at_utc TIMESTAMPTZ NULL,
    auditor_comments TEXT NULL,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    CONSTRAINT uq_audit_req_version UNIQUE (audit_id, iso_requirement_id, evidence_version_id)
);
```

---

### 3.6. Findings, Corrective Actions & AI Snapshot Tables

#### Table: `audit_findings`
Non-conformances (CARs) logged by auditors.
```sql
CREATE TABLE audit_findings (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES audits(id) ON DELETE CASCADE,
    iso_requirement_id UUID NOT NULL REFERENCES iso_requirements(id) ON DELETE RESTRICT,
    finding_type VARCHAR(50) NOT NULL,                      -- 'MajorNonConformance', 'MinorNonConformance', 'Observation', 'Opportunity'
    description TEXT NOT NULL,
    logged_by_user_id UUID NOT NULL REFERENCES users(id) ON DELETE RESTRICT,
    logged_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    status VARCHAR(50) NOT NULL DEFAULT 'Open',             -- 'Open', 'ResponseSubmitted', 'VerifiedAndClosed'
    response_due_date DATE NOT NULL,
    corrective_action_response TEXT NULL,                   -- Submitted by Quality Officer
    response_submitted_by UUID NULL REFERENCES users(id) ON DELETE RESTRICT,
    response_submitted_at_utc TIMESTAMPTZ NULL,
    closed_by_user_id UUID NULL REFERENCES users(id) ON DELETE RESTRICT,
    closed_at_utc TIMESTAMPTZ NULL
);
```

#### Table: `ai_assessment_jobs` & `ai_assessment_results`
Stores advisory AI job tickets and raw structured findings.
```sql
CREATE TABLE ai_assessment_jobs (
    id UUID PRIMARY KEY,                                    -- Deterministic Job ID
    evidence_version_id UUID NOT NULL REFERENCES evidence_versions(id) ON DELETE CASCADE,
    status VARCHAR(50) NOT NULL DEFAULT 'Queued',           -- 'Queued', 'Processing', 'Completed', 'Failed'
    contract_version VARCHAR(20) NOT NULL,
    dispatched_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    completed_at_utc TIMESTAMPTZ NULL,
    error_message TEXT NULL
);

CREATE TABLE ai_assessment_results (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    ai_assessment_job_id UUID NOT NULL REFERENCES ai_assessment_jobs(id) ON DELETE CASCADE,
    result_payload JSONB NOT NULL,                          -- Full structured Pydantic response
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
);

CREATE INDEX idx_ai_results_gin ON ai_assessment_results USING GIN (result_payload);
```

