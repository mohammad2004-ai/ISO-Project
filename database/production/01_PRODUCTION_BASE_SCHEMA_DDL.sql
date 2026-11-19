-- =============================================================================
-- ZU-ISO-System — Production Base Schema DDL (Clean, Seed-Free)
-- Target Database: zu_iso_db ONLY (PostgreSQL 18+)
-- Execution Role: postgres / DBA owner
-- Security Policy:
--   * Zero DROP TABLE / destructive cleanup statements.
--   * Zero synthetic users, test hashes (ZuIso@2026!), sample ISO-9001 clauses,
--     or historical 2025/2026 development seed cycles.
--   * Must execute on an empty 'zu_iso_db' prior to chronological migrations.
-- =============================================================================

DO $$
BEGIN
    IF current_database() IS DISTINCT FROM 'zu_iso_db' THEN
        RAISE EXCEPTION 'PRODUCTION_DDL_ABORT: Refusing to execute production base schema on database "%" (expected "zu_iso_db").',
            current_database();
    END IF;

    IF (current_setting('server_version_num')::integer / 10000) <> 18 THEN
        RAISE EXCEPTION 'PRODUCTION_DDL_ABORT: Unsupported PostgreSQL major version % (expected 18).',
            current_setting('server_version');
    END IF;
END $$;

BEGIN;

CREATE EXTENSION IF NOT EXISTS "pgcrypto";

-- 1. Organizational Units & Hierarchy
CREATE TABLE IF NOT EXISTS public.organizational_units (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    code VARCHAR(50) NOT NULL UNIQUE,
    name_ar VARCHAR(255) NOT NULL,
    name_en VARCHAR(255) NOT NULL,
    unit_type VARCHAR(50) NOT NULL, -- 'Presidency', 'Deanship', 'Faculty', 'Center', 'AdminUnit'
    parent_unit_id UUID NULL REFERENCES public.organizational_units(id) ON DELETE RESTRICT,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
);

-- 2. Users & Role Assignments
CREATE TABLE IF NOT EXISTS public.users (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    username VARCHAR(100) NOT NULL UNIQUE,
    email VARCHAR(255) NOT NULL UNIQUE,
    full_name_ar VARCHAR(255) NOT NULL,
    full_name_en VARCHAR(255) NOT NULL,
    employee_number VARCHAR(50) NULL,
    password_hash TEXT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
);

CREATE UNIQUE INDEX IF NOT EXISTS uq_users_employee_number
    ON public.users(employee_number) WHERE employee_number IS NOT NULL;

CREATE TABLE IF NOT EXISTS public.user_role_assignments (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE CASCADE,
    role_name VARCHAR(100) NOT NULL, -- 'ROLE_QUALITY_MANAGER', 'ROLE_QUALITY_OFFICER', 'ROLE_LEAD_AUDITOR', 'ROLE_SECURITY_SCANNER_SERVICE'
    organizational_unit_id UUID NULL REFERENCES public.organizational_units(id) ON DELETE RESTRICT,
    assigned_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    assigned_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    revoked_at_utc TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS public.quality_officer_appointments (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    organizational_unit_id UUID NOT NULL REFERENCES public.organizational_units(id) ON DELETE RESTRICT,
    previous_officer_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    new_officer_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    appointed_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    appointment_status VARCHAR(50) NOT NULL DEFAULT 'Active', -- 'Active', 'Superseded', 'Terminated'
    reason TEXT NOT NULL,
    termination_reason TEXT NULL,
    appointed_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    ended_at_utc TIMESTAMPTZ NULL
);

CREATE INDEX IF NOT EXISTS idx_qo_appointments_unit_status
    ON public.quality_officer_appointments(organizational_unit_id, appointment_status);

-- 3. ISO Standards Catalog (Empty normative structure; populated/ratified per institutional governance)
CREATE TABLE IF NOT EXISTS public.iso_standards (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    code VARCHAR(50) NOT NULL UNIQUE,
    title_ar VARCHAR(255) NOT NULL,
    title_en VARCHAR(255) NOT NULL,
    version_year INT NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE
);

CREATE TABLE IF NOT EXISTS public.iso_clauses (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    iso_standard_id UUID NOT NULL REFERENCES public.iso_standards(id) ON DELETE RESTRICT,
    clause_number VARCHAR(50) NOT NULL,
    title_ar VARCHAR(255) NOT NULL,
    title_en VARCHAR(255) NOT NULL,
    CONSTRAINT uq_standard_clause UNIQUE (iso_standard_id, clause_number)
);

CREATE TABLE IF NOT EXISTS public.iso_requirements (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    iso_clause_id UUID NOT NULL REFERENCES public.iso_clauses(id) ON DELETE RESTRICT,
    requirement_code VARCHAR(50) NOT NULL UNIQUE,
    description_ar TEXT NOT NULL,
    description_en TEXT NOT NULL,
    is_mandatory BOOLEAN NOT NULL DEFAULT TRUE
);

-- 4. Audits & Authoritative State Ledger
CREATE TABLE IF NOT EXISTS public.audit_cycles (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    code VARCHAR(50) NOT NULL UNIQUE,
    name_ar VARCHAR(255) NOT NULL,
    name_en VARCHAR(255) NOT NULL,
    start_date DATE NOT NULL,
    end_date DATE NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
);

CREATE TABLE IF NOT EXISTS public.audits (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_cycle_id UUID NULL REFERENCES public.audit_cycles(id) ON DELETE RESTRICT,
    organizational_unit_id UUID NOT NULL REFERENCES public.organizational_units(id) ON DELETE RESTRICT,
    iso_standard_id UUID NOT NULL REFERENCES public.iso_standards(id) ON DELETE RESTRICT,
    current_status VARCHAR(50) NOT NULL DEFAULT 'Draft',
    start_date DATE NOT NULL,
    end_date DATE NOT NULL,
    lead_auditor_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    previous_audit_id UUID NULL REFERENCES public.audits(id) ON DELETE SET NULL,
    closure_summary TEXT NULL,
    final_compliance_rating VARCHAR(50) NULL,
    closed_at_utc TIMESTAMPTZ NULL,
    closed_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
);

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_audits_status') THEN
        ALTER TABLE public.audits
            ADD CONSTRAINT chk_audits_status
            CHECK (current_status IN (
                'Draft',
                'Ready',
                'EvidenceCollection',
                'Assessment',
                'QualityReview',
                'CapPlanRequired',
                'CorrectiveActions',
                'ReadyForClosure',
                'Closed'
            ));
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS idx_audits_unit_status ON public.audits(organizational_unit_id, current_status);

CREATE TABLE IF NOT EXISTS public.workflow_transitions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE CASCADE,
    from_status VARCHAR(50) NOT NULL,
    to_status VARCHAR(50) NOT NULL,
    triggered_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    transitioned_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    reason TEXT NOT NULL,
    idempotency_key VARCHAR(100) NOT NULL,
    metadata JSONB NULL,
    CONSTRAINT uq_transition_idempotency UNIQUE (idempotency_key)
);

CREATE INDEX IF NOT EXISTS idx_wf_trans_audit ON public.workflow_transitions(audit_id, transitioned_at_utc DESC);

-- 5. Evidence Documents & Versions
CREATE TABLE IF NOT EXISTS public.evidence_documents (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    organizational_unit_id UUID NOT NULL REFERENCES public.organizational_units(id) ON DELETE RESTRICT,
    document_code VARCHAR(100) NOT NULL,
    title VARCHAR(255) NOT NULL,
    category VARCHAR(100) NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    CONSTRAINT uq_unit_doc_code UNIQUE (organizational_unit_id, document_code)
);

CREATE TABLE IF NOT EXISTS public.evidence_versions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    evidence_document_id UUID NOT NULL REFERENCES public.evidence_documents(id) ON DELETE RESTRICT,
    audit_id UUID NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    version_number INT NOT NULL,
    sha256_hash CHAR(64) NOT NULL,
    storage_path VARCHAR(500) NOT NULL,
    file_size_bytes BIGINT NOT NULL,
    mime_type VARCHAR(100) NOT NULL,
    uploaded_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    uploaded_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    revision_reason TEXT NOT NULL,
    technical_validation_status VARCHAR(50) NOT NULL DEFAULT 'PendingValidation',
    validation_scanned_at_utc TIMESTAMPTZ NULL,
    validation_notes TEXT NULL,
    CONSTRAINT uq_doc_version UNIQUE (evidence_document_id, version_number)
);

CREATE INDEX IF NOT EXISTS idx_evidence_versions_hash ON public.evidence_versions(sha256_hash);
CREATE INDEX IF NOT EXISTS idx_evidence_versions_audit_id ON public.evidence_versions(audit_id);

CREATE TABLE IF NOT EXISTS public.evidence_requirement_mappings (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE CASCADE,
    iso_requirement_id UUID NOT NULL REFERENCES public.iso_requirements(id) ON DELETE RESTRICT,
    evidence_version_id UUID NOT NULL REFERENCES public.evidence_versions(id) ON DELETE RESTRICT,
    sufficiency_status VARCHAR(50) NOT NULL DEFAULT 'NotEvaluated',
    reviewed_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    reviewed_at_utc TIMESTAMPTZ NULL,
    auditor_comments TEXT NULL,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    CONSTRAINT uq_audit_req_version UNIQUE (audit_id, iso_requirement_id, evidence_version_id)
);

-- 6. Findings and Corrective Actions
CREATE TABLE IF NOT EXISTS public.audit_findings (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE CASCADE,
    iso_requirement_id UUID NOT NULL REFERENCES public.iso_requirements(id) ON DELETE RESTRICT,
    finding_type VARCHAR(50) NOT NULL,
    description TEXT NOT NULL,
    logged_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    logged_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    status VARCHAR(50) NOT NULL DEFAULT 'Open',
    response_due_date DATE NOT NULL,
    corrective_action_response TEXT NULL,
    response_submitted_by UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    response_submitted_at_utc TIMESTAMPTZ NULL,
    closed_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    closed_at_utc TIMESTAMPTZ NULL
);

COMMIT;

