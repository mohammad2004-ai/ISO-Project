-- =============================================================================
-- ZU-ISO-SYSTEM — DEV-04 UNEXECUTED MIGRATION (SCOPE SNAPSHOTS, QUALITY POLICIES, OFFICIAL REPORTS)
-- Status: READY FOR CONTROLLED DEPLOYMENT — DO NOT EXECUTE WITHOUT DBA APPROVAL
-- Preserves V14_CONSOLIDATED and V14_1 scripts completely untouched.
-- Strictly non-CAP, V1 Quality Manager & HEALTH_CENTER scope aligned.
-- =============================================================================

BEGIN;

-- 1. Immutable Audit Scope Snapshots
CREATE TABLE IF NOT EXISTS public.audit_scope_snapshots (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL UNIQUE REFERENCES public.audits(id) ON DELETE RESTRICT,
    iso_standard_id UUID NOT NULL REFERENCES public.iso_standards(id) ON DELETE RESTRICT,
    catalog_sha256_fingerprint VARCHAR(64) NOT NULL,
    scope_snapshot_sha256 VARCHAR(64) NOT NULL,
    total_requirements_count INT NOT NULL CHECK (total_requirements_count >= 0),
    applicable_count INT NOT NULL CHECK (applicable_count >= 0),
    not_applicable_count INT NOT NULL CHECK (not_applicable_count >= 0),
    snapshot_payload JSONB NOT NULL DEFAULT '[]'::jsonb,
    ratification_notes TEXT NULL,
    ratified_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    ratified_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_audit_scope_snapshot_counts CHECK (applicable_count + not_applicable_count = total_requirements_count),
    CONSTRAINT chk_audit_scope_snapshot_sha256 CHECK (scope_snapshot_sha256 ~ '^[0-9a-f]{64}$'),
    CONSTRAINT chk_audit_scope_catalog_sha256 CHECK (catalog_sha256_fingerprint ~ '^[0-9a-f]{64}$')
);

-- 2. Quality Policy Registry (Non-Destructive, Versioned)
CREATE TABLE IF NOT EXISTS public.quality_policies (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    policy_code VARCHAR(100) NOT NULL UNIQUE,
    organizational_unit_id UUID NOT NULL REFERENCES public.organizational_units(id) ON DELETE RESTRICT,
    unit_code VARCHAR(50) NOT NULL DEFAULT 'HEALTH_CENTER',
    category VARCHAR(100) NOT NULL DEFAULT 'QualityPolicy',
    status VARCHAR(50) NOT NULL DEFAULT 'Draft',
    owner_name_ar VARCHAR(200) NOT NULL DEFAULT '',
    owner_name_en VARCHAR(200) NOT NULL DEFAULT '',
    current_version_number INT NOT NULL DEFAULT 1 CHECK (current_version_number >= 1),
    current_version_id UUID NULL,
    created_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    updated_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    archived_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    archived_at_utc TIMESTAMPTZ NULL,
    archive_reason VARCHAR(500) NULL,
    CONSTRAINT chk_quality_policies_category CHECK (category IN ('QualityPolicy', 'Procedure', 'HealthCenterProtocol', 'Guideline', 'Form')),
    CONSTRAINT chk_quality_policies_status CHECK (status IN ('Draft', 'Active', 'UnderReview', 'Archived')),
    CONSTRAINT chk_quality_policies_unit_v1 CHECK (upper(btrim(unit_code)) = 'HEALTH_CENTER')
);

CREATE TABLE IF NOT EXISTS public.quality_policy_versions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    quality_policy_id UUID NOT NULL REFERENCES public.quality_policies(id) ON DELETE RESTRICT,
    version_number INT NOT NULL CHECK (version_number >= 1),
    version_label VARCHAR(50) NOT NULL DEFAULT '1.0',
    title_ar VARCHAR(300) NOT NULL,
    title_en VARCHAR(300) NOT NULL DEFAULT '',
    summary_ar TEXT NOT NULL DEFAULT '',
    summary_en TEXT NOT NULL DEFAULT '',
    iso_clause_reference VARCHAR(150) NULL,
    lifecycle_status VARCHAR(50) NOT NULL DEFAULT 'Draft',
    superseded_by_version_id UUID NULL REFERENCES public.quality_policy_versions(id) ON DELETE RESTRICT,
    superseded_at_utc TIMESTAMPTZ NULL,
    effective_date TIMESTAMPTZ NULL,
    review_due_date TIMESTAMPTZ NULL,
    document_reference VARCHAR(500) NULL,
    original_file_name VARCHAR(255) NULL,
    mime_type VARCHAR(150) NULL,
    file_size_bytes BIGINT NULL CHECK (file_size_bytes IS NULL OR file_size_bytes >= 0),
    sha256_hash VARCHAR(64) NULL,
    storage_path VARCHAR(500) NULL,
    change_notes VARCHAR(500) NULL,
    created_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_quality_policy_version UNIQUE (quality_policy_id, version_number),
    CONSTRAINT chk_quality_policy_version_status CHECK (lifecycle_status IN ('Draft', 'Active', 'UnderReview', 'Superseded', 'Archived')),
    CONSTRAINT chk_quality_policy_version_sha256 CHECK (sha256_hash IS NULL OR sha256_hash ~ '^[0-9a-f]{64}$'),
    CONSTRAINT chk_quality_policy_version_no_self_supersede CHECK (superseded_by_version_id IS NULL OR superseded_by_version_id <> id)
);

-- 3. Policy <-> ISO Requirement Links
CREATE TABLE IF NOT EXISTS public.quality_policy_requirement_links (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    quality_policy_id UUID NOT NULL REFERENCES public.quality_policies(id) ON DELETE RESTRICT,
    iso_requirement_id UUID NOT NULL REFERENCES public.iso_requirements(id) ON DELETE RESTRICT,
    notes VARCHAR(500) NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    linked_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    linked_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_quality_policy_req_link UNIQUE (quality_policy_id, iso_requirement_id)
);

-- 4. Policy <-> Audit Scope Links (Pinned Version)
CREATE TABLE IF NOT EXISTS public.quality_policy_audit_links (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    quality_policy_id UUID NOT NULL REFERENCES public.quality_policies(id) ON DELETE RESTRICT,
    quality_policy_version_id UUID NULL REFERENCES public.quality_policy_versions(id) ON DELETE RESTRICT,
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    notes VARCHAR(500) NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    linked_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    linked_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_quality_policy_audit_link UNIQUE (quality_policy_id, audit_id)
);

-- 5. Official 10-Section Audit Reports
CREATE TABLE IF NOT EXISTS public.official_audit_reports (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL UNIQUE REFERENCES public.audits(id) ON DELETE RESTRICT,
    report_number VARCHAR(100) NOT NULL UNIQUE,
    audit_type VARCHAR(50) NOT NULL DEFAULT 'Periodic',
    report_status VARCHAR(50) NOT NULL DEFAULT 'DraftPreview',
    compliance_level_ar VARCHAR(150) NOT NULL DEFAULT 'غير محدد',
    compliance_level_en VARCHAR(150) NOT NULL DEFAULT 'Unspecified',
    compliance_percentage DOUBLE PRECISION NULL CHECK (compliance_percentage IS NULL OR (compliance_percentage >= 0 AND compliance_percentage <= 100)),
    risk_level_ar VARCHAR(150) NOT NULL DEFAULT 'غير محدد',
    risk_level_en VARCHAR(150) NOT NULL DEFAULT 'Unspecified',
    conclusion_summary_ar TEXT NULL,
    conclusion_summary_en TEXT NULL,
    auditor_signoff_name VARCHAR(200) NULL,
    team_lead_signoff_name VARCHAR(200) NULL,
    entity_representative_signoff_name VARCHAR(200) NULL,
    finalized_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    finalized_at_utc TIMESTAMPTZ NULL,
    content_sha256 VARCHAR(64) NOT NULL DEFAULT '',
    snapshot_payload JSONB NOT NULL DEFAULT '{}'::jsonb,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_official_report_type CHECK (audit_type IN ('Periodic', 'FollowUp', 'Special')),
    CONSTRAINT chk_official_report_status CHECK (report_status IN ('DraftPreview', 'Finalized')),
    CONSTRAINT chk_official_report_sha256 CHECK (content_sha256 = '' OR content_sha256 ~ '^[0-9a-f]{64}$')
);

-- 6. Historical Non-Destructive Delete Protection Trigger
CREATE OR REPLACE FUNCTION public.fn_prevent_destructive_history_delete()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    RAISE EXCEPTION 'DESTRUCTIVE_HISTORY_DELETE_FORBIDDEN: Table public.% is protected against destructive DELETE; use status/archival workflow instead.', TG_TABLE_NAME;
END;
$$;

DROP TRIGGER IF EXISTS trg_prevent_delete_audit_scope_snapshots ON public.audit_scope_snapshots;
CREATE TRIGGER trg_prevent_delete_audit_scope_snapshots
BEFORE DELETE ON public.audit_scope_snapshots
FOR EACH ROW EXECUTE FUNCTION public.fn_prevent_destructive_history_delete();

DROP TRIGGER IF EXISTS trg_prevent_delete_quality_policies ON public.quality_policies;
CREATE TRIGGER trg_prevent_delete_quality_policies
BEFORE DELETE ON public.quality_policies
FOR EACH ROW EXECUTE FUNCTION public.fn_prevent_destructive_history_delete();

DROP TRIGGER IF EXISTS trg_prevent_delete_quality_policy_versions ON public.quality_policy_versions;
CREATE TRIGGER trg_prevent_delete_quality_policy_versions
BEFORE DELETE ON public.quality_policy_versions
FOR EACH ROW EXECUTE FUNCTION public.fn_prevent_destructive_history_delete();

DROP TRIGGER IF EXISTS trg_prevent_delete_official_audit_reports ON public.official_audit_reports;
CREATE TRIGGER trg_prevent_delete_official_audit_reports
BEFORE DELETE ON public.official_audit_reports
FOR EACH ROW EXECUTE FUNCTION public.fn_prevent_destructive_history_delete();

COMMIT;

