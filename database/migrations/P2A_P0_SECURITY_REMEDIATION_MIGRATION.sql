-- =============================================================================
-- ZU-ISO-System — Phase 2A (P0 Security Remediation) Migration
-- Scope:
--   1) P0-B: Duplicate active-role safety check and filtered partial unique
--      indexes on public.user_role_assignments (WHERE revoked_at_utc IS NULL)
--      so revoked role history is preserved while preventing duplicate active
--      role/unit assignments for both global and unit-scoped roles.
--   2) P0-D: Database-layer immutability trigger on public.official_audit_reports
--      rejecting UPDATE mutations once report_status = 'Finalized', while
--      preserving INSERT, DraftPreview edits, DraftPreview -> Finalized
--      transitions, exports, and DEV-09 / DEV-09.1 provenance gates.
-- =============================================================================

BEGIN;

-- -----------------------------------------------------------------------------
-- 1. P0-B: Active Role Assignment Filtered Uniqueness
-- -----------------------------------------------------------------------------
DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM information_schema.columns
        WHERE table_schema = 'public'
          AND table_name = 'user_role_assignments'
          AND column_name = 'revoked_at_utc'
    ) THEN
        ALTER TABLE public.user_role_assignments
            ADD COLUMN revoked_at_utc TIMESTAMPTZ NULL;
    END IF;
END $$;

DO $$
DECLARE
    v_dup_count BIGINT;
    v_sample_dup TEXT;
BEGIN
    SELECT
        COUNT(*),
        MIN(user_id::text || ' / ' || role_name || ' / ' || COALESCE(organizational_unit_id::text, 'GLOBAL'))
    INTO v_dup_count, v_sample_dup
    FROM (
        SELECT user_id, role_name, organizational_unit_id
        FROM public.user_role_assignments
        WHERE revoked_at_utc IS NULL
        GROUP BY user_id, role_name, organizational_unit_id
        HAVING COUNT(*) > 1
    ) dups;

    IF COALESCE(v_dup_count, 0) > 0 THEN
        RAISE EXCEPTION 'P2A_DUPLICATE_ACTIVE_ROLE_ASSIGNMENTS: Found % duplicate active role assignment group(s) (sample: %). Resolve active duplicates before applying filtered uniqueness.',
            v_dup_count, v_sample_dup
            USING ERRCODE = '23505';
    END IF;
END $$;

ALTER TABLE public.user_role_assignments DROP CONSTRAINT IF EXISTS uq_user_role_scope;
DROP INDEX IF EXISTS public.uq_user_role_scope;
DROP INDEX IF EXISTS public.uq_user_role_assignments_active_unit;
DROP INDEX IF EXISTS public.uq_user_role_assignments_active_global;
DROP INDEX IF EXISTS public.idx_user_role_assignments_active_user;

CREATE UNIQUE INDEX uq_user_role_assignments_active_unit
    ON public.user_role_assignments (user_id, role_name, organizational_unit_id)
    WHERE revoked_at_utc IS NULL AND organizational_unit_id IS NOT NULL;

CREATE UNIQUE INDEX uq_user_role_assignments_active_global
    ON public.user_role_assignments (user_id, role_name)
    WHERE revoked_at_utc IS NULL AND organizational_unit_id IS NULL;

CREATE INDEX idx_user_role_assignments_active_user
    ON public.user_role_assignments (user_id, role_name)
    WHERE revoked_at_utc IS NULL;

-- -----------------------------------------------------------------------------
-- 2. P0-D: Finalized Official Audit Report Database Immutability Protection
-- -----------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.fn_p2a_protect_finalized_official_audit_report()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    IF OLD.report_status = 'Finalized' THEN
        RAISE EXCEPTION 'P2A_FINALIZED_REPORT_IMMUTABLE: Official audit report "%" (audit_id=%) is Finalized and cannot be modified or downgraded at the database layer.',
            OLD.report_number, OLD.audit_id
            USING ERRCODE = '23514';
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_p2a_protect_finalized_official_audit_report ON public.official_audit_reports;
CREATE TRIGGER trg_p2a_protect_finalized_official_audit_report
    BEFORE UPDATE ON public.official_audit_reports
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_p2a_protect_finalized_official_audit_report();

COMMIT;
