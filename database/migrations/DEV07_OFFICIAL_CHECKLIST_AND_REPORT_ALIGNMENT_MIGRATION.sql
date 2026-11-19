-- =============================================================================
-- ZU-ISO-SYSTEM — DEV-07 MIGRATION (OFFICIAL UNIVERSITY CHECKLIST & REPORT ALIGNMENT)
-- Scope: First-class Versioned Institutional Audit Checklist (13 Domains, 31 Qs, 36 Evs),
--        Per-Audit Question Assessments, Evidence Linking/Slot Observations,
--        Finding/CAP Traceability, Historical Baseline Records (TOP-0563/0564/0585/1556),
--        Current Audit Authorization Gate (distinguishing TOP-0365 2025/2026 history),
--        Standalone Section 7 Recommendations & 5-Tier Official Assessment Scale Alignment.
-- Strictly separate from iso_standards / iso_clauses / iso_requirements.
-- Idempotent, Transaction-Safe, Least-Privilege, Reversible (see DEV07 rollback).
-- =============================================================================

BEGIN;

-- =============================================================================
-- 1. Institutional Checklist Header, Domains, Questions & Required Evidence
-- =============================================================================

CREATE TABLE IF NOT EXISTS public.institutional_checklists (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    checklist_code VARCHAR(100) NOT NULL,
    version VARCHAR(50) NOT NULL,
    title_ar VARCHAR(300) NOT NULL,
    title_en VARCHAR(300) NOT NULL,
    source_document_name VARCHAR(300) NOT NULL,
    source_form_code VARCHAR(120) NOT NULL,
    source_sha256 VARCHAR(64) NULL,
    status VARCHAR(50) NOT NULL DEFAULT 'Approved',
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    published_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_institutional_checklists_code_ver UNIQUE (checklist_code, version),
    CONSTRAINT chk_inst_checklist_status CHECK (status IN ('Draft', 'Approved', 'Superseded')),
    CONSTRAINT chk_inst_checklist_sha256 CHECK (source_sha256 IS NULL OR source_sha256 ~ '^[0-9a-f]{64}$')
);

CREATE TABLE IF NOT EXISTS public.institutional_audit_domains (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    checklist_id UUID NOT NULL REFERENCES public.institutional_checklists(id) ON DELETE RESTRICT,
    domain_code VARCHAR(20) NOT NULL,
    domain_scope VARCHAR(40) NOT NULL,
    applicable_unit_code VARCHAR(50) NULL,
    sequence_order INT NOT NULL CHECK (sequence_order >= 1),
    title_ar VARCHAR(300) NOT NULL,
    title_en VARCHAR(300) NOT NULL,
    official_source_section VARCHAR(200) NOT NULL,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_inst_domains_checklist_code UNIQUE (checklist_id, domain_code),
    CONSTRAINT uq_inst_domains_checklist_seq UNIQUE (checklist_id, sequence_order),
    CONSTRAINT chk_inst_domain_scope CHECK (domain_scope IN ('Shared', 'UnitSpecific')),
    CONSTRAINT chk_inst_domain_unit_consistency CHECK (
        (domain_scope = 'Shared' AND applicable_unit_code IS NULL)
        OR (domain_scope = 'UnitSpecific' AND applicable_unit_code IS NOT NULL AND btrim(applicable_unit_code) <> '')
    )
);

CREATE INDEX IF NOT EXISTS ix_inst_domains_checklist_scope
    ON public.institutional_audit_domains (checklist_id, domain_scope, applicable_unit_code, sequence_order);

CREATE TABLE IF NOT EXISTS public.institutional_checklist_questions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    domain_id UUID NOT NULL REFERENCES public.institutional_audit_domains(id) ON DELETE RESTRICT,
    question_code VARCHAR(30) NOT NULL,
    sequence_in_domain INT NOT NULL CHECK (sequence_in_domain >= 1),
    sequence_global INT NOT NULL CHECK (sequence_global >= 1),
    question_text_ar TEXT NOT NULL,
    question_text_en TEXT NOT NULL,
    iso_clause_hint VARCHAR(150) NULL,
    is_mandatory BOOLEAN NOT NULL DEFAULT TRUE,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_inst_questions_domain_code UNIQUE (domain_id, question_code),
    CONSTRAINT uq_inst_questions_domain_seq UNIQUE (domain_id, sequence_in_domain)
);

CREATE TABLE IF NOT EXISTS public.institutional_required_evidence_items (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    domain_id UUID NOT NULL REFERENCES public.institutional_audit_domains(id) ON DELETE RESTRICT,
    evidence_code VARCHAR(30) NOT NULL,
    sequence_in_domain INT NOT NULL CHECK (sequence_in_domain >= 1),
    evidence_name_ar VARCHAR(300) NOT NULL,
    evidence_name_en VARCHAR(300) NOT NULL,
    iso_clause_hint VARCHAR(150) NULL,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_inst_req_ev_domain_code UNIQUE (domain_id, evidence_code),
    CONSTRAINT uq_inst_req_ev_domain_seq UNIQUE (domain_id, sequence_in_domain)
);

CREATE TABLE IF NOT EXISTS public.institutional_question_required_evidence (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    question_id UUID NOT NULL REFERENCES public.institutional_checklist_questions(id) ON DELETE RESTRICT,
    required_evidence_item_id UUID NOT NULL REFERENCES public.institutional_required_evidence_items(id) ON DELETE RESTRICT,
    display_order INT NOT NULL DEFAULT 1 CHECK (display_order >= 1),
    CONSTRAINT uq_inst_q_req_ev UNIQUE (question_id, required_evidence_item_id)
);

-- =============================================================================
-- 2. Per-Audit Checklist Execution, Evidence Slot Linking & Finding Traceability
-- =============================================================================

CREATE TABLE IF NOT EXISTS public.audit_checklist_assessments (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    checklist_id UUID NOT NULL REFERENCES public.institutional_checklists(id) ON DELETE RESTRICT,
    checklist_version VARCHAR(50) NOT NULL,
    question_id UUID NOT NULL REFERENCES public.institutional_checklist_questions(id) ON DELETE RESTRICT,
    assessment_status VARCHAR(40) NOT NULL DEFAULT 'NotAssessed',
    auditor_observation TEXT NULL,
    assessed_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    assessed_at_utc TIMESTAMPTZ NULL,
    human_verification_status VARCHAR(40) NOT NULL DEFAULT 'PendingHumanReview',
    updated_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_audit_checklist_assessment UNIQUE (audit_id, question_id),
    CONSTRAINT chk_audit_checklist_assessment_status CHECK (assessment_status IN ('NotAssessed', 'مطابق', 'غير مطابق')),
    CONSTRAINT chk_audit_checklist_human_verification CHECK (human_verification_status IN ('PendingHumanReview', 'HumanVerified'))
);

CREATE INDEX IF NOT EXISTS ix_audit_checklist_assessments_audit
    ON public.audit_checklist_assessments (audit_id, assessment_status);

CREATE TABLE IF NOT EXISTS public.audit_checklist_evidence_slot_observations (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    required_evidence_item_id UUID NOT NULL REFERENCES public.institutional_required_evidence_items(id) ON DELETE RESTRICT,
    slot_condition VARCHAR(40) NOT NULL DEFAULT 'NotSubmitted',
    observation_note TEXT NULL,
    updated_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    updated_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_audit_checklist_slot_obs UNIQUE (audit_id, required_evidence_item_id),
    CONSTRAINT chk_audit_checklist_slot_condition CHECK (
        slot_condition IN ('NotSubmitted', 'Submitted', 'Missing', 'Outdated', 'DraftUnsigned', 'Verified')
    )
);

CREATE TABLE IF NOT EXISTS public.audit_checklist_evidence_links (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    required_evidence_item_id UUID NOT NULL REFERENCES public.institutional_required_evidence_items(id) ON DELETE RESTRICT,
    evidence_document_id UUID NOT NULL REFERENCES public.evidence_documents(id) ON DELETE RESTRICT,
    evidence_version_id UUID NOT NULL REFERENCES public.evidence_versions(id) ON DELETE RESTRICT,
    observation_note TEXT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    linked_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    linked_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE UNIQUE INDEX IF NOT EXISTS uq_audit_checklist_ev_link_active
    ON public.audit_checklist_evidence_links (audit_id, required_evidence_item_id, evidence_version_id)
    WHERE is_active = TRUE;

CREATE INDEX IF NOT EXISTS ix_audit_checklist_ev_links_audit_item
    ON public.audit_checklist_evidence_links (audit_id, required_evidence_item_id, is_active);

-- Extend audit_findings to allow official checklist-question findings without inventing fake ISO clauses
DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'audit_findings' AND column_name = 'checklist_question_id'
    ) THEN
        ALTER TABLE public.audit_findings
            ADD COLUMN checklist_question_id UUID NULL
            REFERENCES public.institutional_checklist_questions(id) ON DELETE RESTRICT;
    END IF;

    IF EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'audit_findings' AND column_name = 'iso_requirement_id' AND is_nullable = 'NO'
    ) THEN
        ALTER TABLE public.audit_findings
            ALTER COLUMN iso_requirement_id DROP NOT NULL;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'chk_audit_findings_req_or_question'
    ) THEN
        ALTER TABLE public.audit_findings
            ADD CONSTRAINT chk_audit_findings_req_or_question
            CHECK (iso_requirement_id IS NOT NULL OR checklist_question_id IS NOT NULL);
    END IF;
END $$;

CREATE TABLE IF NOT EXISTS public.audit_checklist_finding_links (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    question_id UUID NOT NULL REFERENCES public.institutional_checklist_questions(id) ON DELETE RESTRICT,
    audit_finding_id UUID NOT NULL REFERENCES public.audit_findings(id) ON DELETE RESTRICT,
    notes TEXT NULL,
    linked_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    linked_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_audit_checklist_finding_link UNIQUE (audit_id, question_id, audit_finding_id)
);

-- =============================================================================
-- 3. Historical Baseline Records & Current Audit Authorization Gate
-- =============================================================================

CREATE TABLE IF NOT EXISTS public.institutional_historical_records (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    record_code VARCHAR(50) NOT NULL UNIQUE,
    unit_code VARCHAR(50) NOT NULL,
    document_title_ar VARCHAR(300) NOT NULL,
    document_title_en VARCHAR(300) NOT NULL,
    record_date VARCHAR(40) NOT NULL,
    form_code VARCHAR(100) NULL,
    classification VARCHAR(120) NOT NULL,
    signoff_gap_summary_ar TEXT NOT NULL,
    signoff_gap_summary_en TEXT NOT NULL,
    handwritten_notes_summary_ar TEXT NULL,
    linked_domain_codes VARCHAR(200) NOT NULL,
    evidence_weight VARCHAR(60) NOT NULL DEFAULT 'HistoricalBaselineOnly',
    source_archive_path VARCHAR(500) NOT NULL,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_inst_hist_weight CHECK (evidence_weight IN ('HistoricalBaselineOnly'))
);

CREATE TABLE IF NOT EXISTS public.audit_authorization_gates (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL UNIQUE REFERENCES public.audits(id) ON DELETE RESTRICT,
    authorization_status VARCHAR(50) NOT NULL DEFAULT 'PendingCurrentAuthorization',
    programme_reference_code VARCHAR(150) NULL,
    cycle_label VARCHAR(80) NULL,
    notes TEXT NULL,
    historical_reference_code VARCHAR(50) NOT NULL DEFAULT 'TOP-0365',
    authorized_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    authorized_at_utc TIMESTAMPTZ NULL,
    updated_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_audit_auth_gate_status CHECK (
        authorization_status IN ('PendingCurrentAuthorization', 'AuthorizedByReference', 'DiagnosticPreAuditOnly')
    ),
    CONSTRAINT chk_audit_auth_gate_no_top0365_forgery CHECK (
        programme_reference_code IS NULL
        OR UPPER(BTRIM(programme_reference_code)) NOT IN ('TOP-0365', 'TOP0365')
    )
);

-- =============================================================================
-- 4. Official Report Extensions: Standalone Section 7 Recommendations & Section 8/Checklist Links
-- =============================================================================

CREATE TABLE IF NOT EXISTS public.official_audit_report_recommendations (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    checklist_question_id UUID NULL REFERENCES public.institutional_checklist_questions(id) ON DELETE RESTRICT,
    recommendation_ar TEXT NOT NULL,
    recommendation_en TEXT NULL,
    action_type_ar VARCHAR(120) NOT NULL DEFAULT 'تحسينية / وقائية',
    action_type_en VARCHAR(120) NOT NULL DEFAULT 'Preventive / Improvement',
    responsible_ar VARCHAR(200) NOT NULL DEFAULT 'الجهة المعنية / المركز الصحي',
    responsible_en VARCHAR(200) NOT NULL DEFAULT 'Health Center / Audited Unit',
    timeline VARCHAR(120) NOT NULL DEFAULT '90 يوم',
    provenance VARCHAR(50) NOT NULL DEFAULT 'ManualStandalone',
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_report_rec_provenance CHECK (provenance IN ('ManualStandalone', 'ChecklistLinked'))
);

CREATE INDEX IF NOT EXISTS ix_official_report_recs_audit
    ON public.official_audit_report_recommendations (audit_id, is_active, created_at_utc);

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'official_audit_reports' AND column_name = 'institutional_rating_ar'
    ) THEN
        ALTER TABLE public.official_audit_reports
            ADD COLUMN institutional_rating_ar VARCHAR(50) NULL;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'official_audit_reports' AND column_name = 'institutional_rating_en'
    ) THEN
        ALTER TABLE public.official_audit_reports
            ADD COLUMN institutional_rating_en VARCHAR(50) NULL;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'official_audit_reports' AND column_name = 'checklist_id'
    ) THEN
        ALTER TABLE public.official_audit_reports
            ADD COLUMN checklist_id UUID NULL
            REFERENCES public.institutional_checklists(id) ON DELETE RESTRICT;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'official_audit_reports' AND column_name = 'checklist_version'
    ) THEN
        ALTER TABLE public.official_audit_reports
            ADD COLUMN checklist_version VARCHAR(50) NULL;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'chk_official_report_institutional_rating_ar'
    ) THEN
        ALTER TABLE public.official_audit_reports
            ADD CONSTRAINT chk_official_report_institutional_rating_ar
            CHECK (institutional_rating_ar IS NULL OR institutional_rating_ar IN ('ممتاز', 'جيد جداً', 'جيد', 'مقبول', 'ضعيف'));
    END IF;
END $$;

-- =============================================================================
-- 5. Historical Immutability Protection Triggers for New DEV-07 Governance Tables
-- =============================================================================

CREATE OR REPLACE FUNCTION public.fn_dev07_prevent_destructive_delete()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    RAISE EXCEPTION 'DEV07_DESTRUCTIVE_DELETE_FORBIDDEN: Table public.% is protected against destructive DELETE.', TG_TABLE_NAME;
END;
$$;

DROP TRIGGER IF EXISTS trg_prevent_delete_institutional_checklists ON public.institutional_checklists;
CREATE TRIGGER trg_prevent_delete_institutional_checklists
BEFORE DELETE ON public.institutional_checklists
FOR EACH ROW EXECUTE FUNCTION public.fn_dev07_prevent_destructive_delete();

DROP TRIGGER IF EXISTS trg_prevent_delete_institutional_historical_records ON public.institutional_historical_records;
CREATE TRIGGER trg_prevent_delete_institutional_historical_records
BEFORE DELETE ON public.institutional_historical_records
FOR EACH ROW EXECUTE FUNCTION public.fn_dev07_prevent_destructive_delete();

DROP TRIGGER IF EXISTS trg_prevent_delete_audit_checklist_assessments ON public.audit_checklist_assessments;
CREATE TRIGGER trg_prevent_delete_audit_checklist_assessments
BEFORE DELETE ON public.audit_checklist_assessments
FOR EACH ROW EXECUTE FUNCTION public.fn_dev07_prevent_destructive_delete();

DROP TRIGGER IF EXISTS trg_prevent_delete_audit_checklist_ev_links ON public.audit_checklist_evidence_links;
CREATE TRIGGER trg_prevent_delete_audit_checklist_ev_links
BEFORE DELETE ON public.audit_checklist_evidence_links
FOR EACH ROW EXECUTE FUNCTION public.fn_dev07_prevent_destructive_delete();

DROP TRIGGER IF EXISTS trg_prevent_delete_audit_checklist_finding_links ON public.audit_checklist_finding_links;
CREATE TRIGGER trg_prevent_delete_audit_checklist_finding_links
BEFORE DELETE ON public.audit_checklist_finding_links
FOR EACH ROW EXECUTE FUNCTION public.fn_dev07_prevent_destructive_delete();

DROP TRIGGER IF EXISTS trg_prevent_delete_audit_authorization_gates ON public.audit_authorization_gates;
CREATE TRIGGER trg_prevent_delete_audit_authorization_gates
BEFORE DELETE ON public.audit_authorization_gates
FOR EACH ROW EXECUTE FUNCTION public.fn_dev07_prevent_destructive_delete();

DROP TRIGGER IF EXISTS trg_prevent_delete_official_report_recs ON public.official_audit_report_recommendations;
CREATE TRIGGER trg_prevent_delete_official_report_recs
BEFORE DELETE ON public.official_audit_report_recommendations
FOR EACH ROW EXECUTE FUNCTION public.fn_dev07_prevent_destructive_delete();

-- =============================================================================
-- 6. Seed Official Zarqa University Internal Audit Book Checklist (13 Domains / 31 Qs / 36 Evs)
-- Source: OFFICIAL_UNIVERSITY_CHECKLIST_MASTER_AR.csv (verbatim)
-- =============================================================================

INSERT INTO public.institutional_checklists (
    id, checklist_code, version, title_ar, title_en, source_document_name, source_form_code, source_sha256, status, is_active
) VALUES (
    'd7000001-0000-0000-0000-000000000001',
    'ZU_OFFICIAL_INTERNAL_AUDIT_BOOK',
    '1.0',
    'قائمة التدقيق الداخلي الرسمية لجامعة الزرقاء — المركز الصحي (13 مجالاً / 31 سؤالاً / 36 دليلاً)',
    'Zarqa University Official Internal Audit Checklist — Health Center (13 Domains / 31 Questions / 36 Evidence Items)',
    'كتاب تعليمات التدقيق الداخلي جامعة_الزرقاء (1).pdf / OFFICIAL_UNIVERSITY_CHECKLIST_MASTER_AR.csv',
    'ZU/QP02F003 (Official Instruction Book Alignment)',
    '4ce12c9bbb681225e9c49c75cc97d51c0ac9e29f4c7238327afe5ad8ecbe4734',
    'Approved',
    TRUE
) ON CONFLICT (id) DO NOTHING;

-- 6.1 Seed 13 Domains (9 Shared + 4 Health Center-Specific)
INSERT INTO public.institutional_audit_domains (
    id, checklist_id, domain_code, domain_scope, applicable_unit_code, sequence_order, title_ar, title_en, official_source_section
) VALUES
    ('d7000002-0000-0000-0000-000000000001', 'd7000001-0000-0000-0000-000000000001', 'A01', 'Shared', NULL, 1, 'الهيكل التنظيمي', 'Organizational Structure', 'Part 1: Shared Audit Domains (All University Units) — pp. 2–3'),
    ('d7000002-0000-0000-0000-000000000002', 'd7000001-0000-0000-0000-000000000001', 'A02', 'Shared', NULL, 2, 'الوصف الوظيفي', 'Job Descriptions', 'Part 1: Shared Audit Domains (All University Units) — pp. 2–3'),
    ('d7000002-0000-0000-0000-000000000003', 'd7000001-0000-0000-0000-000000000001', 'A03', 'Shared', NULL, 3, 'ضبط الوثائق والسجلات', 'Document and Record Control', 'Part 1: Shared Audit Domains (All University Units) — pp. 2–3'),
    ('d7000002-0000-0000-0000-000000000004', 'd7000001-0000-0000-0000-000000000001', 'A04', 'Shared', NULL, 4, 'الخطة الاستراتيجية', 'Strategic Plan', 'Part 1: Shared Audit Domains (All University Units) — pp. 2–3'),
    ('d7000002-0000-0000-0000-000000000005', 'd7000001-0000-0000-0000-000000000001', 'A05', 'Shared', NULL, 5, 'مؤشرات الأداء', 'Key Performance Indicators (KPIs)', 'Part 1: Shared Audit Domains (All University Units) — pp. 2–3'),
    ('d7000002-0000-0000-0000-000000000006', 'd7000001-0000-0000-0000-000000000001', 'A06', 'Shared', NULL, 6, 'تحليل SWOT', 'SWOT Analysis', 'Part 1: Shared Audit Domains (All University Units) — pp. 2–3'),
    ('d7000002-0000-0000-0000-000000000007', 'd7000001-0000-0000-0000-000000000001', 'A07', 'Shared', NULL, 7, 'إدارة المخاطر', 'Risk Management', 'Part 1: Shared Audit Domains (All University Units) — pp. 2–3'),
    ('d7000002-0000-0000-0000-000000000008', 'd7000001-0000-0000-0000-000000000001', 'A08', 'Shared', NULL, 8, 'التدريب والكفاءة', 'Training and Competence', 'Part 1: Shared Audit Domains (All University Units) — pp. 2–3'),
    ('d7000002-0000-0000-0000-000000000009', 'd7000001-0000-0000-0000-000000000001', 'A09', 'Shared', NULL, 9, 'الشكاوى ورضا المستفيدين', 'Complaints and Beneficiary Satisfaction', 'Part 1: Shared Audit Domains (All University Units) — pp. 2–3'),
    ('d7000002-0000-0000-0000-000000000010', 'd7000001-0000-0000-0000-000000000001', 'H01', 'UnitSpecific', 'HEALTH_CENTER', 10, 'السلامة الصحية', 'Health Safety', 'Part 2: Unit-Specific Domain Annex — Health Center — p. 5'),
    ('d7000002-0000-0000-0000-000000000011', 'd7000001-0000-0000-0000-000000000001', 'H02', 'UnitSpecific', 'HEALTH_CENTER', 11, 'مكافحة العدوى', 'Infection Control', 'Part 2: Unit-Specific Domain Annex — Health Center — p. 5'),
    ('d7000002-0000-0000-0000-000000000012', 'd7000001-0000-0000-0000-000000000001', 'H03', 'UnitSpecific', 'HEALTH_CENTER', 12, 'الطوارئ', 'Emergencies', 'Part 2: Unit-Specific Domain Annex — Health Center — p. 5'),
    ('d7000002-0000-0000-0000-000000000013', 'd7000001-0000-0000-0000-000000000001', 'H04', 'UnitSpecific', 'HEALTH_CENTER', 13, 'إدارة النفايات الطبية', 'Medical Waste Management', 'Part 2: Unit-Specific Domain Annex — Health Center — p. 5')
ON CONFLICT (id) DO NOTHING;

-- 6.2 Seed 31 Verbatim Official Questions (24 Shared + 7 Health Center-Specific)
INSERT INTO public.institutional_checklist_questions (
    id, domain_id, question_code, sequence_in_domain, sequence_global, question_text_ar, question_text_en, iso_clause_hint, is_mandatory
) VALUES
    ('d7000003-0000-0000-0000-000000000001', 'd7000002-0000-0000-0000-000000000001', 'A01-Q01', 1, 1, 'هل يوجد هيكل تنظيمي معتمد ومحدث؟', 'Is there an approved and up-to-date organizational structure?', 'Advisory hint: ISO 21001 Cl. 5.3', TRUE),
    ('d7000003-0000-0000-0000-000000000002', 'd7000002-0000-0000-0000-000000000001', 'A01-Q02', 2, 2, 'هل يوضح خطوط السلطة والمسؤوليات؟', 'Does it clarify lines of authority and responsibilities?', 'Advisory hint: ISO 21001 Cl. 5.3', TRUE),
    ('d7000003-0000-0000-0000-000000000003', 'd7000002-0000-0000-0000-000000000001', 'A01-Q03', 3, 3, 'هل يتم مراجعته وتعميمه دورياً؟', 'Is it reviewed and circulated periodically?', 'Advisory hint: ISO 21001 Cl. 5.3', TRUE),

    ('d7000003-0000-0000-0000-000000000004', 'd7000002-0000-0000-0000-000000000002', 'A02-Q01', 1, 4, 'هل يوجد وصف وظيفي لكل موظف؟', 'Does each employee have a job description?', 'Advisory hint: ISO 21001 Cl. 5.3 / 7.1.2 / 7.2', TRUE),
    ('d7000003-0000-0000-0000-000000000005', 'd7000002-0000-0000-0000-000000000002', 'A02-Q02', 2, 5, 'هل يتوافق مع المهام الفعلية؟', 'Does it align with actual duties performed?', 'Advisory hint: ISO 21001 Cl. 5.3 / 7.1.2 / 7.2', TRUE),
    ('d7000003-0000-0000-0000-000000000006', 'd7000002-0000-0000-0000-000000000002', 'A02-Q03', 3, 6, 'هل يتم تحديثه بشكل دوري؟', 'Is it updated periodically?', 'Advisory hint: ISO 21001 Cl. 5.3 / 7.1.2 / 7.2', TRUE),

    ('d7000003-0000-0000-0000-000000000007', 'd7000002-0000-0000-0000-000000000003', 'A03-Q01', 1, 7, 'هل يتم تطبيق إجراء ضبط الوثائق؟', 'Is the document control procedure implemented?', 'Advisory hint: ISO 21001 Cl. 7.5', TRUE),
    ('d7000003-0000-0000-0000-000000000008', 'd7000002-0000-0000-0000-000000000003', 'A03-Q02', 2, 8, 'هل يتم التحكم بالإصدارات؟', 'Are document versions controlled?', 'Advisory hint: ISO 21001 Cl. 7.5', TRUE),
    ('d7000003-0000-0000-0000-000000000009', 'd7000002-0000-0000-0000-000000000003', 'A03-Q03', 3, 9, 'هل يتم أرشفة الوثائق وإتاحتها؟', 'Are documents archived and accessible?', 'Advisory hint: ISO 21001 Cl. 7.5', TRUE),

    ('d7000003-0000-0000-0000-000000000010', 'd7000002-0000-0000-0000-000000000004', 'A04-Q01', 1, 10, 'هل توجد خطة استراتيجية معتمدة؟', 'Is there an approved strategic plan?', 'Advisory hint: ISO 21001 Cl. 4.1 / 6.2 / 6.3', TRUE),
    ('d7000003-0000-0000-0000-000000000011', 'd7000002-0000-0000-0000-000000000004', 'A04-Q02', 2, 11, 'هل تتماشى مع رؤية الجامعة؟', 'Does it align with the university vision?', 'Advisory hint: ISO 21001 Cl. 4.1 / 6.2 / 6.3', TRUE),
    ('d7000003-0000-0000-0000-000000000012', 'd7000002-0000-0000-0000-000000000004', 'A04-Q03', 3, 12, 'هل يتم تتبع تنفيذها؟', 'Is its implementation tracked?', 'Advisory hint: ISO 21001 Cl. 4.1 / 6.2 / 6.3', TRUE),

    ('d7000003-0000-0000-0000-000000000013', 'd7000002-0000-0000-0000-000000000005', 'A05-Q01', 1, 13, 'هل توجد مؤشرات أداء واضحة؟', 'Are clear key performance indicators defined?', 'Advisory hint: ISO 21001 Cl. 6.2 / 9.1', TRUE),
    ('d7000003-0000-0000-0000-000000000014', 'd7000002-0000-0000-0000-000000000005', 'A05-Q02', 2, 14, 'هل يتم قياسها وتحليلها دورياً؟', 'Are they measured and analyzed periodically?', 'Advisory hint: ISO 21001 Cl. 6.2 / 9.1', TRUE),
    ('d7000003-0000-0000-0000-000000000015', 'd7000002-0000-0000-0000-000000000005', 'A05-Q03', 3, 15, 'هل تُتخذ إجراءات بناءً على النتائج؟', 'Are actions taken based on the results?', 'Advisory hint: ISO 21001 Cl. 6.2 / 9.1', TRUE),

    ('d7000003-0000-0000-0000-000000000016', 'd7000002-0000-0000-0000-000000000006', 'A06-Q01', 1, 16, 'هل تم إعداد تحليل SWOT؟', 'Has a SWOT analysis been prepared?', 'Advisory hint: ISO 21001 Cl. 4.1 / 4.2 / 6.1', TRUE),
    ('d7000003-0000-0000-0000-000000000017', 'd7000002-0000-0000-0000-000000000006', 'A06-Q02', 2, 17, 'هل يتم تحديثه واستخدامه في التخطيط؟', 'Is it updated and used in planning?', 'Advisory hint: ISO 21001 Cl. 4.1 / 4.2 / 6.1', TRUE),

    ('d7000003-0000-0000-0000-000000000018', 'd7000002-0000-0000-0000-000000000007', 'A07-Q01', 1, 18, 'هل تم تحديد وتقييم المخاطر؟', 'Have risks been identified and evaluated?', 'Advisory hint: ISO 21001 Cl. 6.1', TRUE),
    ('d7000003-0000-0000-0000-000000000019', 'd7000002-0000-0000-0000-000000000007', 'A07-Q02', 2, 19, 'هل توجد خطط معالجة ومراجعة دورية؟', 'Are there treatment plans and periodic reviews?', 'Advisory hint: ISO 21001 Cl. 6.1', TRUE),

    ('d7000003-0000-0000-0000-000000000020', 'd7000002-0000-0000-0000-000000000008', 'A08-Q01', 1, 20, 'هل توجد خطة تدريب سنوية؟', 'Is there an annual training plan?', 'Advisory hint: ISO 21001 Cl. 7.2 / 7.3', TRUE),
    ('d7000003-0000-0000-0000-000000000021', 'd7000002-0000-0000-0000-000000000008', 'A08-Q02', 2, 21, 'هل يتم تنفيذها وتقييم أثرها؟', 'Is it implemented and its impact evaluated?', 'Advisory hint: ISO 21001 Cl. 7.2 / 7.3', TRUE),

    ('d7000003-0000-0000-0000-000000000022', 'd7000002-0000-0000-0000-000000000009', 'A09-Q01', 1, 22, 'هل توجد آلية فعّالة للشكاوى؟', 'Is there an effective complaints mechanism?', 'Advisory hint: ISO 21001 Cl. 8.5.1 / 9.1.2 / 10.3', TRUE),
    ('d7000003-0000-0000-0000-000000000023', 'd7000002-0000-0000-0000-000000000009', 'A09-Q02', 2, 23, 'هل يتم تحليل الشكاوى وقياس رضا المستفيدين؟', 'Are complaints analyzed and beneficiary satisfaction measured?', 'Advisory hint: ISO 21001 Cl. 8.5.1 / 9.1.2 / 10.3', TRUE),
    ('d7000003-0000-0000-0000-000000000024', 'd7000002-0000-0000-0000-000000000009', 'A09-Q03', 3, 24, 'هل تُنفذ تحسينات؟', 'Are improvements implemented?', 'Advisory hint: ISO 21001 Cl. 8.5.1 / 9.1.2 / 10.3', TRUE),

    ('d7000003-0000-0000-0000-000000000025', 'd7000002-0000-0000-0000-000000000010', 'H01-Q01', 1, 25, 'هل تُطبق سياسات السلامة؟', 'Are health safety policies applied?', 'Advisory hint: ISO 21001 Cl. 7.1.3 / 8.1 / 8.5', TRUE),
    ('d7000003-0000-0000-0000-000000000026', 'd7000002-0000-0000-0000-000000000010', 'H01-Q02', 2, 26, 'هل تُراجع دورياً؟', 'Are they reviewed periodically?', 'Advisory hint: ISO 21001 Cl. 7.1.3 / 8.1 / 8.5', TRUE),

    ('d7000003-0000-0000-0000-000000000027', 'd7000002-0000-0000-0000-000000000011', 'H02-Q01', 1, 27, 'هل تُطبق إجراءات مكافحة العدوى؟', 'Are infection control procedures applied?', 'Advisory hint: ISO 21001 Cl. 7.1.3 / 7.2 / 8.5', TRUE),
    ('d7000003-0000-0000-0000-000000000028', 'd7000002-0000-0000-0000-000000000011', 'H02-Q02', 2, 28, 'هل يتم تدريب الكادر؟', 'Is staff trained?', 'Advisory hint: ISO 21001 Cl. 7.1.3 / 7.2 / 8.5', TRUE),

    ('d7000003-0000-0000-0000-000000000029', 'd7000002-0000-0000-0000-000000000012', 'H03-Q01', 1, 29, 'هل توجد خطة طوارئ؟', 'Is there an emergency plan?', 'Advisory hint: ISO 21001 Cl. 6.1 / 8.1 / 8.5', TRUE),
    ('d7000003-0000-0000-0000-000000000030', 'd7000002-0000-0000-0000-000000000012', 'H03-Q02', 2, 30, 'هل تُنفذ تدريبات؟', 'Are emergency drills conducted?', 'Advisory hint: ISO 21001 Cl. 6.1 / 8.1 / 8.5', TRUE),

    ('d7000003-0000-0000-0000-000000000031', 'd7000002-0000-0000-0000-000000000013', 'H04-Q01', 1, 31, 'هل تُدار النفايات وفق المعايير؟', 'Is medical waste managed according to standards?', 'Advisory hint: ISO 21001 Cl. 7.1.3 / 8.1 / 8.5', TRUE)
ON CONFLICT (id) DO NOTHING;

-- 6.3 Seed 36 Verbatim Official Required Evidence Items (28 Shared + 8 Health Center-Specific)
INSERT INTO public.institutional_required_evidence_items (
    id, domain_id, evidence_code, sequence_in_domain, evidence_name_ar, evidence_name_en, iso_clause_hint
) VALUES
    ('d7000004-0000-0000-0000-000000000001', 'd7000002-0000-0000-0000-000000000001', 'A01-E01', 1, 'نسخة الهيكل المعتمد', 'Approved organizational structure copy', 'Advisory hint: ISO 21001 Cl. 5.3'),
    ('d7000004-0000-0000-0000-000000000002', 'd7000002-0000-0000-0000-000000000001', 'A01-E02', 2, 'قرار الاعتماد', 'Approval decision', 'Advisory hint: ISO 21001 Cl. 5.3'),
    ('d7000004-0000-0000-0000-000000000003', 'd7000002-0000-0000-0000-000000000001', 'A01-E03', 3, 'سجل التحديثات', 'Revision/update register', 'Advisory hint: ISO 21001 Cl. 5.3'),
    ('d7000004-0000-0000-0000-000000000004', 'd7000002-0000-0000-0000-000000000001', 'A01-E04', 4, 'تعميم داخلي', 'Internal circular', 'Advisory hint: ISO 21001 Cl. 5.3'),

    ('d7000004-0000-0000-0000-000000000005', 'd7000002-0000-0000-0000-000000000002', 'A02-E01', 1, 'بطاقات الوصف الوظيفي', 'Job description cards', 'Advisory hint: ISO 21001 Cl. 5.3 / 7.1.2 / 7.2'),
    ('d7000004-0000-0000-0000-000000000006', 'd7000002-0000-0000-0000-000000000002', 'A02-E02', 2, 'تواقيع الموظفين', 'Employee acknowledgment signatures', 'Advisory hint: ISO 21001 Cl. 5.3 / 7.1.2 / 7.2'),
    ('d7000004-0000-0000-0000-000000000007', 'd7000002-0000-0000-0000-000000000002', 'A02-E03', 3, 'سجل التحديث', 'Update register', 'Advisory hint: ISO 21001 Cl. 5.3 / 7.1.2 / 7.2'),

    ('d7000004-0000-0000-0000-000000000008', 'd7000002-0000-0000-0000-000000000003', 'A03-E01', 1, 'سجل الوثائق', 'Master document register', 'Advisory hint: ISO 21001 Cl. 7.5'),
    ('d7000004-0000-0000-0000-000000000009', 'd7000002-0000-0000-0000-000000000003', 'A03-E02', 2, 'سجل الإصدارات', 'Version control register', 'Advisory hint: ISO 21001 Cl. 7.5'),
    ('d7000004-0000-0000-0000-000000000010', 'd7000002-0000-0000-0000-000000000003', 'A03-E03', 3, 'طلبات تعديل الوثائق', 'Document change requests', 'Advisory hint: ISO 21001 Cl. 7.5'),
    ('d7000004-0000-0000-0000-000000000011', 'd7000002-0000-0000-0000-000000000003', 'A03-E04', 4, 'نظام الأرشفة', 'Archiving system', 'Advisory hint: ISO 21001 Cl. 7.5'),

    ('d7000004-0000-0000-0000-000000000012', 'd7000002-0000-0000-0000-000000000004', 'A04-E01', 1, 'وثيقة الخطة', 'Strategic plan document', 'Advisory hint: ISO 21001 Cl. 4.1 / 6.2 / 6.3'),
    ('d7000004-0000-0000-0000-000000000013', 'd7000002-0000-0000-0000-000000000004', 'A04-E02', 2, 'تقارير متابعة', 'Follow-up reports', 'Advisory hint: ISO 21001 Cl. 4.1 / 6.2 / 6.3'),
    ('d7000004-0000-0000-0000-000000000014', 'd7000002-0000-0000-0000-000000000004', 'A04-E03', 3, 'مؤشرات الأداء', 'Performance indicators', 'Advisory hint: ISO 21001 Cl. 4.1 / 6.2 / 6.3'),

    ('d7000004-0000-0000-0000-000000000015', 'd7000002-0000-0000-0000-000000000005', 'A05-E01', 1, 'تقارير KPI', 'KPI reports', 'Advisory hint: ISO 21001 Cl. 6.2 / 9.1'),
    ('d7000004-0000-0000-0000-000000000016', 'd7000002-0000-0000-0000-000000000005', 'A05-E02', 2, 'تحليل الأداء', 'Performance analysis', 'Advisory hint: ISO 21001 Cl. 6.2 / 9.1'),
    ('d7000004-0000-0000-0000-000000000017', 'd7000002-0000-0000-0000-000000000005', 'A05-E03', 3, 'خطط التحسين', 'Improvement plans', 'Advisory hint: ISO 21001 Cl. 6.2 / 9.1'),

    ('d7000004-0000-0000-0000-000000000018', 'd7000002-0000-0000-0000-000000000006', 'A06-E01', 1, 'تقرير SWOT', 'SWOT report', 'Advisory hint: ISO 21001 Cl. 4.1 / 4.2 / 6.1'),
    ('d7000004-0000-0000-0000-000000000019', 'd7000002-0000-0000-0000-000000000006', 'A06-E02', 2, 'محاضر الاجتماعات', 'Meeting minutes', 'Advisory hint: ISO 21001 Cl. 4.1 / 4.2 / 6.1'),

    ('d7000004-0000-0000-0000-000000000020', 'd7000002-0000-0000-0000-000000000007', 'A07-E01', 1, 'سجل المخاطر', 'Risk register', 'Advisory hint: ISO 21001 Cl. 6.1'),
    ('d7000004-0000-0000-0000-000000000021', 'd7000002-0000-0000-0000-000000000007', 'A07-E02', 2, 'خطة المعالجة', 'Risk treatment plan', 'Advisory hint: ISO 21001 Cl. 6.1'),
    ('d7000004-0000-0000-0000-000000000022', 'd7000002-0000-0000-0000-000000000007', 'A07-E03', 3, 'تقارير المراجعة', 'Review reports', 'Advisory hint: ISO 21001 Cl. 6.1'),

    ('d7000004-0000-0000-0000-000000000023', 'd7000002-0000-0000-0000-000000000008', 'A08-E01', 1, 'خطة تدريب', 'Training plan', 'Advisory hint: ISO 21001 Cl. 7.2 / 7.3'),
    ('d7000004-0000-0000-0000-000000000024', 'd7000002-0000-0000-0000-000000000008', 'A08-E02', 2, 'سجلات حضور', 'Attendance records', 'Advisory hint: ISO 21001 Cl. 7.2 / 7.3'),
    ('d7000004-0000-0000-0000-000000000025', 'd7000002-0000-0000-0000-000000000008', 'A08-E03', 3, 'تقارير التقييم', 'Evaluation reports', 'Advisory hint: ISO 21001 Cl. 7.2 / 7.3'),

    ('d7000004-0000-0000-0000-000000000026', 'd7000002-0000-0000-0000-000000000009', 'A09-E01', 1, 'نماذج الشكاوى', 'Complaint forms', 'Advisory hint: ISO 21001 Cl. 8.5.1 / 9.1.2 / 10.3'),
    ('d7000004-0000-0000-0000-000000000027', 'd7000002-0000-0000-0000-000000000009', 'A09-E02', 2, 'تقارير التحليل', 'Analysis reports', 'Advisory hint: ISO 21001 Cl. 8.5.1 / 9.1.2 / 10.3'),
    ('d7000004-0000-0000-0000-000000000028', 'd7000002-0000-0000-0000-000000000009', 'A09-E03', 3, 'استبانات الرضا', 'Satisfaction surveys', 'Advisory hint: ISO 21001 Cl. 8.5.1 / 9.1.2 / 10.3'),

    ('d7000004-0000-0000-0000-000000000029', 'd7000002-0000-0000-0000-000000000010', 'H01-E01', 1, 'سياسات', 'Safety policies', 'Advisory hint: ISO 21001 Cl. 7.1.3 / 8.1 / 8.5'),
    ('d7000004-0000-0000-0000-000000000030', 'd7000002-0000-0000-0000-000000000010', 'H01-E02', 2, 'تقارير التفتيش', 'Inspection reports', 'Advisory hint: ISO 21001 Cl. 7.1.3 / 8.1 / 8.5'),

    ('d7000004-0000-0000-0000-000000000031', 'd7000002-0000-0000-0000-000000000011', 'H02-E01', 1, 'سجلات التعقيم', 'Sterilization logs', 'Advisory hint: ISO 21001 Cl. 7.1.3 / 7.2 / 8.5'),
    ('d7000004-0000-0000-0000-000000000032', 'd7000002-0000-0000-0000-000000000011', 'H02-E02', 2, 'سجلات التدريب', 'Training records', 'Advisory hint: ISO 21001 Cl. 7.1.3 / 7.2 / 8.5'),

    ('d7000004-0000-0000-0000-000000000033', 'd7000002-0000-0000-0000-000000000012', 'H03-E01', 1, 'خطة الطوارئ', 'Emergency plan', 'Advisory hint: ISO 21001 Cl. 6.1 / 8.1 / 8.5'),
    ('d7000004-0000-0000-0000-000000000034', 'd7000002-0000-0000-0000-000000000012', 'H03-E02', 2, 'سجلات التدريب', 'Drill/training records', 'Advisory hint: ISO 21001 Cl. 6.1 / 8.1 / 8.5'),

    ('d7000004-0000-0000-0000-000000000035', 'd7000002-0000-0000-0000-000000000013', 'H04-E01', 1, 'سجلات التخلص', 'Disposal manifests/records', 'Advisory hint: ISO 21001 Cl. 7.1.3 / 8.1 / 8.5'),
    ('d7000004-0000-0000-0000-000000000036', 'd7000002-0000-0000-0000-000000000013', 'H04-E02', 2, 'تقارير التفتيش', 'Inspection reports', 'Advisory hint: ISO 21001 Cl. 7.1.3 / 8.1 / 8.5')
ON CONFLICT (id) DO NOTHING;

-- 6.4 Seed Domain-Scoped Question -> Required Evidence M:N Links (90 Links matching Master CSV)
INSERT INTO public.institutional_question_required_evidence (question_id, required_evidence_item_id, display_order)
SELECT q.id, e.id, e.sequence_in_domain
FROM public.institutional_checklist_questions q
JOIN public.institutional_required_evidence_items e ON e.domain_id = q.domain_id
ON CONFLICT (question_id, required_evidence_item_id) DO NOTHING;

-- =============================================================================
-- 7. Seed Verified Historical Health Center Records (Intelligence Reference Only)
-- =============================================================================

INSERT INTO public.institutional_historical_records (
    id, record_code, unit_code, document_title_ar, document_title_en, record_date, form_code,
    classification, signoff_gap_summary_ar, signoff_gap_summary_en, handwritten_notes_summary_ar,
    linked_domain_codes, evidence_weight, source_archive_path
) VALUES
    ('d7000005-0000-0000-0000-000000000001', 'TOP-0563', 'HEALTH_CENTER', 'ملف التدقيق الداخلي الممسوح للمركز الصحي (4 صفحات)', 'Scanned Signed Health Center Internal Audit Packet (4 pages)', '2026-05-11', 'ZU/QP02F004 + ZU/QP02F003 + Improvement Plan', 'HistoricalPhysicalScan', 'الصفحة 2 موقعة من المدقق وممثل الجهة بتاريخ 11/5/2026 مع بقاء خانة رئيس الفريق فارغة تماماً؛ الصفحة 3 موقعة وبها 5 ملاحظات بخط اليد رغم تسجيل لا يوجد في الصفحة 1.', 'Page 2 signed by Auditor and Entity Representative (2026-05-11) while Team Lead signature cell is BLANK; Page 3 contains 5 critical handwritten gap notes despite NC=0 on Page 1.', 'صف 12 (A07): خطة قديمة 2022 | صف 13 (A08/H02): تدريب الكادر الطبي / أدلة | صف 15 (H03): اعتمادها من قبل المركز الصحي بكتاب رسمي | صف 18 (H04): بروتوكولات يجب ان تكون رسمية معتمدة ختم توقيع + نماذج التخلص من النفايات حديثة | صفوف 19-22 (A09/H01/H02): نظام جرد/سجل للأدوية صيدلية + أجهزة طبية + شكاوى/استبانات.', 'A07,A08,A09,H01,H02,H03,H04', 'HistoricalBaselineOnly', 'secrete\تدقيق داخلي وخارجي2026\تقارير 2026\المركز الصحي\المركز الصحي.pdf'),
    ('d7000005-0000-0000-0000-000000000002', 'TOP-0564', 'HEALTH_CENTER', 'تقرير المركز الصحي (نسخة الوورد التاريخية)', 'Historical Health Center Audit Report (DOCX)', '2026-05-11', 'ZU/QP02F004 Rev 01', 'HistoricalReportDraft', 'توقيع رئيس الفريق فارغ في النسخة الممسوحة TOP-0563؛ يسجل NC=0 (التزام تام) مع 3 توصيات دون تتبع فجوات الصفحة 3.', 'Team Lead signature blank in corresponding physical scan TOP-0563; reports NC=0 and Full Compliance with 3 recommendations omitting handwritten checklist gaps.', '3 توصيات فقط (الاستبيان الإلكتروني، الدليل الصحي الإلكتروني والتحويلات، حوافز الكادر والبحث الطبي).', 'A05,A09', 'HistoricalBaselineOnly', 'secrete\تدقيق داخلي وخارجي2026\تقارير 2026\المركز الصحي\تقرير المركز الصحي.docx'),
    ('d7000005-0000-0000-0000-000000000003', 'TOP-0585', 'HEALTH_CENTER', 'الخطة التحسينية للمركز الصحي', 'Health Center Historical Improvement Plan', '2026-05-11', 'Improvement Plan Matrix', 'HistoricalImprovementPlan', 'يغطي توصيتي TOP-0564 #1 و #2 فقط بدون سجلات إغلاق أو تحقق؛ الصفوف 3-6 فارغة والتوصية #3 غير مدرجة.', 'Captures only TOP-0564 recommendations #1-#2 with zero closure verification artifacts; rows 3-6 blank.', 'خطة تحسين مقترحة من دورتين فقط دون إثبات تنفيذ فعلي.', 'A05,A09', 'HistoricalBaselineOnly', 'secrete\تدقيق داخلي وخارجي2026\تقارير 2026\المركز الصحي\الخطة التحسينية للمركز الصحي.docx'),
    ('d7000005-0000-0000-0000-000000000004', 'TOP-1556', 'HEALTH_CENTER', 'آلية الخدمات الصحية وذوي الاحتياجات (مسودة غير موقعة)', 'Health Services & Special Needs SOP Draft (Unsigned)', '2026-03-15', 'ZU/QP 75 Rev 00', 'UnsignedDraftSOP', 'البند 7 (الاعتماد) فارغ وغير موقع؛ لا يصلح كدليل معياري معتمد قبل التوقيع والاعتماد.', 'Clause 7 approval block is blank/unsigned; cannot serve as approved normative evidence until ratified.', 'وثيقة مسودة تحدد نطاق العيادات ورعاية الطلبة ومؤشرات الأداء.', 'A03,H01', 'HistoricalBaselineOnly', 'secrete\الية الخدمات الصحية وذوي الاحتياجات.docx'),
    ('d7000005-0000-0000-0000-000000000005', 'TOP-0365', 'HEALTH_CENTER', 'الخطة السنوية للتدقيق الداخلي لعام 2025-2026', 'Annual Internal Audit Programme 2025-2026', '2026-04-16', 'ZU/QP02F002', 'HistoricalAnnualProgramme', 'مرجع تاريخي معتمد لدورة 2025/2026 فقط (ديوان الرئاسة #5006، ص 4 صف 9: 4–11/5/2026) — لا يغني عن التفويض الحالي لدورة 2026/2027 أو الدورات اللاحقة.', 'Approved HISTORICAL 2025/2026 annual audit schedule (Presidency Diwan #5006, p. 4 row 9: May 4-11, 2026) — historical reference only, not a current 2026/2027 cycle authorization.', 'يُحفظ كمرجع برنامج التدقيق لعام 2025/2026 ويمنع إعادة استخدامه كقرار تفويض حالي.', 'A01,A03,A04,A05,A06,A07,A08,A09,H01,H02,H03,H04', 'HistoricalBaselineOnly', 'secrete\تدقيق داخلي وخارجي2026\تقارير 2026\الخطة السنوية للتدقيق الداخلي لعام 2025-2026.pdf'),
    ('d7000005-0000-0000-0000-000000000006', 'TOP-0367', 'HEALTH_CENTER', 'تقرير التدقيق الداخلي الشامل لجامعة الزرقاء 2025-2026', 'University-Wide Comprehensive Internal Audit Report 2025-2026', '2026-05-17', 'Management Review Report', 'UniversityHistoricalReport', 'تقرير مجمّع على مستوى الجامعة (5–17/5/2026، ص 8 موقعة)؛ يوثق ملاحظات مؤسسية عامة وفترات متابعة CAPA.', 'Signed university-wide summary report (2026-05-05 to 2026-05-17); establishes university-wide findings and CAPA cadence.', 'يؤكد الحاجة لمعالجة ضبط الوثائق والمخاطر والتدريب والاستبانات مؤسسياً.', 'A03,A04,A07,A08,A09', 'HistoricalBaselineOnly', 'secrete\تدقيق داخلي وخارجي2026\تقارير 2026\تقرير التدقيق الداخلي الشامل لجامعة الزرقاء 20252026.pdf'),
    ('d7000005-0000-0000-0000-000000000007', 'TOP-0876', 'HEALTH_CENTER', 'قائمة فحص المركز الصحي القديمة (نسخة متقادمة)', 'Obsolete Legacy Health Center Checklist (Corona Era)', 'Historical', 'ZU/QP02F003 Rev 00', 'ObsoleteTemplate', 'نموذج متقادم فارغ من حقبة كورونا يجب أرشفته ضمن ضبط الوثائق (A03-Q02).', 'Obsolete blank Corona-era form requiring retirement under document version control (A03-Q02).', 'نموذج متقادم غير مطابق لكتاب التعليمات المعتمد.', 'A03,H01', 'HistoricalBaselineOnly', 'secrete\المركز الصحي.xls')
ON CONFLICT (id) DO NOTHING;

-- =============================================================================
-- 8. Least-Privilege Grants for Application Roles
-- =============================================================================

DO $$
DECLARE
    v_role TEXT;
BEGIN
    FOREACH v_role IN ARRAY ARRAY['zu_iso_test_user', 'zu_iso_user'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_role) THEN
            EXECUTE 'GRANT SELECT ON TABLE
                public.institutional_checklists,
                public.institutional_audit_domains,
                public.institutional_checklist_questions,
                public.institutional_required_evidence_items,
                public.institutional_question_required_evidence,
                public.institutional_historical_records
                TO ' || quote_ident(v_role);

            EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE
                public.audit_checklist_assessments,
                public.audit_checklist_evidence_slot_observations,
                public.audit_checklist_evidence_links,
                public.audit_checklist_finding_links,
                public.audit_authorization_gates,
                public.official_audit_report_recommendations
                TO ' || quote_ident(v_role);

            EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_dev07_prevent_destructive_delete() TO ' || quote_ident(v_role);
        END IF;
    END LOOP;
END $$;

COMMIT;

