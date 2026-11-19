-- ZU-ISO-System PostgreSQL Schema and Baseline Reference Data
-- Database: zu_iso_db

CREATE EXTENSION IF NOT EXISTS "pgcrypto";

-- PRODUCTION SAFETY GUARD: Explicitly prevent accidental destruction of production database
DO $$
BEGIN
    IF current_database() NOT LIKE '%test%' AND current_database() NOT LIKE '%dev%' AND current_database() NOT LIKE '%local%' THEN
        IF current_setting('zu.allow_destructive_bootstrap', true) IS DISTINCT FROM 'true' THEN
            RAISE EXCEPTION 'CRITICAL SECURITY GUARD: Destructive bootstrap script aborted on database "%". Set "SET zu.allow_destructive_bootstrap = ''true'';" to override if intentional.', current_database();
        END IF;
    END IF;
END $$;

-- Drop existing tables in reverse dependency order if recreating
DROP TABLE IF EXISTS ai_assessment_results CASCADE;
DROP TABLE IF EXISTS ai_assessment_jobs CASCADE;
DROP TABLE IF EXISTS audit_findings CASCADE;
DROP TABLE IF EXISTS evidence_requirement_mappings CASCADE;
DROP TABLE IF EXISTS evidence_versions CASCADE;
DROP TABLE IF EXISTS evidence_documents CASCADE;
DROP TABLE IF EXISTS workflow_transitions CASCADE;
DROP TABLE IF EXISTS audits CASCADE;
DROP TABLE IF EXISTS audit_cycles CASCADE;
DROP TABLE IF EXISTS quality_officer_appointments CASCADE;
DROP TABLE IF EXISTS user_role_assignments CASCADE;
DROP TABLE IF EXISTS iso_requirements CASCADE;
DROP TABLE IF EXISTS iso_clauses CASCADE;
DROP TABLE IF EXISTS iso_standards CASCADE;
DROP TABLE IF EXISTS users CASCADE;
DROP TABLE IF EXISTS organizational_units CASCADE;

-- 1. Organizational Hierarchy
CREATE TABLE organizational_units (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    code VARCHAR(50) NOT NULL UNIQUE,
    name_ar VARCHAR(255) NOT NULL,
    name_en VARCHAR(255) NOT NULL,
    unit_type VARCHAR(50) NOT NULL, -- 'Presidency', 'Deanship', 'Faculty', 'Department', 'Center'
    parent_unit_id UUID NULL REFERENCES organizational_units(id) ON DELETE RESTRICT,
    head_user_id UUID NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
);

CREATE INDEX idx_org_units_parent ON organizational_units(parent_unit_id);

-- 2. Users and Roles
CREATE TABLE users (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    username VARCHAR(100) NOT NULL UNIQUE,
    email VARCHAR(255) NOT NULL UNIQUE,
    full_name_ar VARCHAR(255) NOT NULL,
    full_name_en VARCHAR(255) NOT NULL,
    password_hash VARCHAR(255) NULL,
    phone_number VARCHAR(50) NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
);

ALTER TABLE organizational_units 
    ADD CONSTRAINT fk_org_units_head FOREIGN KEY (head_user_id) REFERENCES users(id) ON DELETE SET NULL;

CREATE TABLE user_role_assignments (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    role_name VARCHAR(50) NOT NULL, -- 'ROLE_QUALITY_MANAGER', 'ROLE_LEAD_AUDITOR', 'ROLE_INTERNAL_AUDITOR', 'ROLE_QUALITY_OFFICER', 'ROLE_UNIT_HEAD'
    organizational_unit_id UUID NULL REFERENCES organizational_units(id) ON DELETE CASCADE,
    assigned_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    assigned_by_user_id UUID NULL REFERENCES users(id) ON DELETE RESTRICT,
    CONSTRAINT uq_user_role_scope UNIQUE (user_id, role_name, organizational_unit_id)
);

CREATE TABLE quality_officer_appointments (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    organizational_unit_id UUID NOT NULL REFERENCES organizational_units(id) ON DELETE RESTRICT,
    previous_officer_user_id UUID NULL REFERENCES users(id) ON DELETE RESTRICT,
    new_officer_user_id UUID NOT NULL REFERENCES users(id) ON DELETE RESTRICT,
    appointed_by_user_id UUID NOT NULL REFERENCES users(id) ON DELETE RESTRICT,
    appointment_status VARCHAR(20) NOT NULL DEFAULT 'Active', -- 'Active', 'Superceded', 'Terminated'
    effective_from_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    effective_to_utc TIMESTAMPTZ NULL,
    reason TEXT NOT NULL,
    task_handover_summary JSONB NULL,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
);

CREATE INDEX idx_qo_appts_unit_active ON quality_officer_appointments(organizational_unit_id) 
    WHERE appointment_status = 'Active';

-- 3. ISO Standards Catalogue
CREATE TABLE iso_standards (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    code VARCHAR(50) NOT NULL UNIQUE,
    title_ar VARCHAR(255) NOT NULL,
    title_en VARCHAR(255) NOT NULL,
    version_year INT NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE
);

CREATE TABLE iso_clauses (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    iso_standard_id UUID NOT NULL REFERENCES iso_standards(id) ON DELETE RESTRICT,
    clause_number VARCHAR(50) NOT NULL,
    title_ar VARCHAR(255) NOT NULL,
    title_en VARCHAR(255) NOT NULL,
    parent_clause_id UUID NULL REFERENCES iso_clauses(id),
    CONSTRAINT uq_standard_clause UNIQUE (iso_standard_id, clause_number)
);

CREATE TABLE iso_requirements (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    iso_clause_id UUID NOT NULL REFERENCES iso_clauses(id) ON DELETE RESTRICT,
    requirement_code VARCHAR(50) NOT NULL UNIQUE,
    description_ar TEXT NOT NULL,
    description_en TEXT NOT NULL,
    is_mandatory BOOLEAN NOT NULL DEFAULT TRUE,
    default_evidence_guidance TEXT NULL
);

-- 4. Audit Management
CREATE TABLE audit_cycles (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    code VARCHAR(50) NOT NULL UNIQUE,
    name_ar VARCHAR(255) NOT NULL,
    name_en VARCHAR(255) NOT NULL,
    start_date DATE NOT NULL,
    end_date DATE NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
);

CREATE TABLE audits (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_cycle_id UUID NULL REFERENCES audit_cycles(id) ON DELETE RESTRICT,
    organizational_unit_id UUID NOT NULL REFERENCES organizational_units(id) ON DELETE RESTRICT,
    iso_standard_id UUID NOT NULL REFERENCES iso_standards(id) ON DELETE RESTRICT,
    current_status VARCHAR(50) NOT NULL DEFAULT 'Draft', -- 'Draft', 'Ready', 'EvidenceCollection', 'Assessment', 'QualityReview', 'CapPlanRequired', 'ReadyForClosure', 'Closed'
    start_date DATE NOT NULL,
    end_date DATE NOT NULL,
    lead_auditor_user_id UUID NULL REFERENCES users(id) ON DELETE RESTRICT,
    previous_audit_id UUID NULL REFERENCES audits(id) ON DELETE SET NULL,
    closure_summary TEXT NULL,
    final_compliance_rating VARCHAR(50) NULL, -- 'Compliant', 'MinorNonConformities', 'MajorNonConformities'
    closed_at_utc TIMESTAMPTZ NULL,
    closed_by_user_id UUID NULL REFERENCES users(id) ON DELETE RESTRICT,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
);

CREATE INDEX idx_audits_unit_status ON audits(organizational_unit_id, current_status);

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

-- 5. Evidence Documents & Versions
CREATE TABLE evidence_documents (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    organizational_unit_id UUID NOT NULL REFERENCES organizational_units(id) ON DELETE RESTRICT,
    document_code VARCHAR(100) NOT NULL,
    title VARCHAR(255) NOT NULL,
    category VARCHAR(100) NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    CONSTRAINT uq_unit_doc_code UNIQUE (organizational_unit_id, document_code)
);

CREATE TABLE evidence_versions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    evidence_document_id UUID NOT NULL REFERENCES evidence_documents(id) ON DELETE RESTRICT,
    audit_id UUID NULL REFERENCES audits(id) ON DELETE RESTRICT,
    version_number INT NOT NULL,
    sha256_hash CHAR(64) NOT NULL,
    storage_path VARCHAR(500) NOT NULL,
    file_size_bytes BIGINT NOT NULL,
    mime_type VARCHAR(100) NOT NULL,
    uploaded_by_user_id UUID NOT NULL REFERENCES users(id) ON DELETE RESTRICT,
    uploaded_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    revision_reason TEXT NOT NULL,
    technical_validation_status VARCHAR(50) NOT NULL DEFAULT 'PendingValidation', -- 'Passed', 'Failed', 'Quarantined'
    validation_scanned_at_utc TIMESTAMPTZ NULL,
    validation_notes TEXT NULL,
    CONSTRAINT uq_doc_version UNIQUE (evidence_document_id, version_number)
);

CREATE INDEX idx_evidence_versions_hash ON evidence_versions(sha256_hash);
CREATE INDEX idx_evidence_versions_audit_id ON evidence_versions(audit_id);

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

-- 6. Findings and Corrective Actions
CREATE TABLE audit_findings (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES audits(id) ON DELETE CASCADE,
    iso_requirement_id UUID NOT NULL REFERENCES iso_requirements(id) ON DELETE RESTRICT,
    finding_type VARCHAR(50) NOT NULL, -- 'MajorNonConformance', 'MinorNonConformance', 'Observation', 'Opportunity'
    description TEXT NOT NULL,
    logged_by_user_id UUID NOT NULL REFERENCES users(id) ON DELETE RESTRICT,
    logged_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    status VARCHAR(50) NOT NULL DEFAULT 'Open', -- 'Open', 'ResponseSubmitted', 'VerifiedAndClosed'
    response_due_date DATE NOT NULL,
    corrective_action_response TEXT NULL,
    response_submitted_by UUID NULL REFERENCES users(id) ON DELETE RESTRICT,
    response_submitted_at_utc TIMESTAMPTZ NULL,
    closed_by_user_id UUID NULL REFERENCES users(id) ON DELETE RESTRICT,
    closed_at_utc TIMESTAMPTZ NULL
);

-- 7. Baseline Seed Data

-- 7.1 Organizational Units
INSERT INTO organizational_units (id, code, name_ar, name_en, unit_type, parent_unit_id) VALUES
('11111111-1111-1111-1111-111111111111', 'PRESIDENCY', 'رئاسة جامعة الزرقاء', 'Zarqa University Presidency', 'Presidency', NULL),
('22222222-2222-2222-2222-222222222222', 'DEAN_QUALITY', 'عمادة التطوير الأكاديمي وضمان الجودة', 'Deanship of Academic Development and Quality Assurance', 'Deanship', '11111111-1111-1111-1111-111111111111'),
('33333333-3333-3333-3333-333333333333', 'FAC_IT', 'كلية تكنولوجيا المعلومات', 'Faculty of Information Technology', 'Faculty', '11111111-1111-1111-1111-111111111111'),
('44444444-4444-4444-4444-444444444444', 'FAC_NURSING', 'كلية التمريض', 'Faculty of Nursing', 'Faculty', '11111111-1111-1111-1111-111111111111'),
('55555555-5555-5555-5555-555555555555', 'FAC_PHARMACY', 'كلية الصيدلة', 'Faculty of Pharmacy', 'Faculty', '11111111-1111-1111-1111-111111111111'),
('66666666-6666-6666-6666-666666666666', 'HEALTH_CENTER', 'وحدة المركز الصحي', 'Health Center Unit', 'Center', '11111111-1111-1111-1111-111111111111');

-- 7.2 Core Users (Permitted Dev Identity for Quality Manager)
INSERT INTO users (id, username, email, full_name_ar, full_name_en, is_active) VALUES
('aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', 'qm.dev', 'qm.dev@zu.edu.jo', 'د. أحمد الزعبي [حساب تجريبي للتطوير]', 'Dr. Ahmad Al-Zoubi [Dev Test Account]', TRUE),
('bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 'auditor.lead', 'lead.auditor@zu.edu.jo', 'أ. سارة القضاة [المدقق الرئيس]', 'Sara Al-Qudah [Lead Auditor]', TRUE),
('cccccccc-cccc-cccc-cccc-cccccccccccc', 'qo.it', 'qo.it@zu.edu.jo', 'م. عمر العبادي [مسؤول جودة IT]', 'Eng. Omar Al-Abbadi [IT Quality Officer]', TRUE);

-- 7.3 Role Assignments
INSERT INTO user_role_assignments (user_id, role_name, organizational_unit_id, assigned_by_user_id) VALUES
('aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', 'ROLE_QUALITY_MANAGER', NULL, 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa'),
('bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 'ROLE_LEAD_AUDITOR', NULL, 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa'),
('cccccccc-cccc-cccc-cccc-cccccccccccc', 'ROLE_QUALITY_OFFICER', '33333333-3333-3333-3333-333333333333', 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa');

-- 7.4 Quality Officer Initial Appointment for IT Faculty
INSERT INTO quality_officer_appointments (organizational_unit_id, previous_officer_user_id, new_officer_user_id, appointed_by_user_id, appointment_status, reason) VALUES
('33333333-3333-3333-3333-333333333333', NULL, 'cccccccc-cccc-cccc-cccc-cccccccccccc', 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', 'Active', 'التكليف المعتمد لمسؤول الجودة لكلية تكنولوجيا المعلومات');

-- 7.5 ISO 9001:2015 Standard and Key Clauses
INSERT INTO iso_standards (id, code, title_ar, title_en, version_year, is_active) VALUES
('99999999-9999-9999-9999-999999999999', 'ISO_9001_2015', 'نظام إدارة الجودة — المتطلبات (ISO 9001:2015)', 'Quality Management Systems — Requirements (ISO 9001:2015)', 2015, TRUE);

INSERT INTO iso_clauses (id, iso_standard_id, clause_number, title_ar, title_en) VALUES
('11111111-2222-3333-4444-000000000001', '99999999-9999-9999-9999-999999999999', '4.1', 'فهم المنظمة وسياقها', 'Understanding the organization and its context'),
('11111111-2222-3333-4444-000000000002', '99999999-9999-9999-9999-999999999999', '5.2', 'سياسة الجودة', 'Quality Policy'),
('11111111-2222-3333-4444-000000000003', '99999999-9999-9999-9999-999999999999', '7.5', 'المعلومات الموثقة', 'Documented Information'),
('11111111-2222-3333-4444-000000000004', '99999999-9999-9999-9999-999999999999', '8.5', 'تقديم الخدمات والإنتاج', 'Production and Service Provision'),
('11111111-2222-3333-4444-000000000005', '99999999-9999-9999-9999-999999999999', '9.2', 'التدقيق الداخلي', 'Internal Audit');

INSERT INTO iso_requirements (id, iso_clause_id, requirement_code, description_ar, description_en, is_mandatory) VALUES
('22222222-3333-4444-5555-000000000001', '11111111-2222-3333-4444-000000000001', 'REQ-9001-4.1-A', 'تحديد القضايا الداخلية والخارجية ذات الصلة بغرض المنظمة وتوجهها الاستراتيجي', 'Determine external and internal issues relevant to organization purpose and strategic direction', TRUE),
('22222222-3333-4444-5555-000000000002', '11111111-2222-3333-4444-000000000002', 'REQ-9001-5.2-A', 'إنشاء وتطبيق والمحافظة على سياسة جودة ملائمة لغرض وسياق المنظمة', 'Establish, implement and maintain a quality policy appropriate to purpose and context', TRUE),
('22222222-3333-4444-5555-000000000003', '11111111-2222-3333-4444-000000000003', 'REQ-9001-7.5-A', 'التحكم في المعلومات الموثقة لضمان توفرها وحمايتها وملاءمتها للاستخدام', 'Control of documented information to ensure availability, suitability and protection', TRUE),
('22222222-3333-4444-5555-000000000004', '11111111-2222-3333-4444-000000000004', 'REQ-9001-8.5-A', 'تطبيق شروط محددة ومضبوطة لتقديم الخدمات والعمليات الأكاديمية والمساندة', 'Implement controlled conditions for service provision and operations', TRUE),
('22222222-3333-4444-5555-000000000005', '11111111-2222-3333-4444-000000000005', 'REQ-9001-9.2-A', 'إجراء تدقيقات داخلية على فترات مخططة لتقديم معلومات حول مدى مطابقة نظام إدارة الجودة', 'Conduct internal audits at planned intervals to provide information on QMS conformity', TRUE);

-- 7.6 Active Audit Cycle
INSERT INTO audit_cycles (id, code, name_ar, name_en, start_date, end_date, is_active) VALUES
('88888888-8888-8888-8888-888888888888', 'CYCLE-2025-2026', 'الدورة السنوية لتدقيق الجودة 2025/2026', 'Annual Quality Audit Cycle 2025/2026', '2025-10-01', '2026-09-30', TRUE);
