-- =============================================================================
-- ZU-ISO-SYSTEM — DEV-04 ROLLBACK SCRIPT
-- Status: READY FOR CONTROLLED ROLLBACK ONLY — UNEXECUTED
-- =============================================================================

BEGIN;

-- Safety Precondition: Abort rollback if any historical DEV-04 records exist.
-- Prevents bypassing delete-protection triggers to wipe persisted history.
DO $$
DECLARE
    v_tbl TEXT;
    v_cnt BIGINT;
    v_non_empty_details TEXT := '';
    v_tables TEXT[] := ARRAY[
        'audit_scope_snapshots',
        'quality_policies',
        'quality_policy_versions',
        'quality_policy_requirement_links',
        'quality_policy_audit_links',
        'official_audit_reports'
    ];
BEGIN
    FOREACH v_tbl IN ARRAY v_tables
    LOOP
        IF to_regclass('public.' || v_tbl) IS NOT NULL THEN
            EXECUTE format('SELECT COUNT(*) FROM public.%I', v_tbl) INTO v_cnt;
            IF v_cnt > 0 THEN
                v_non_empty_details := v_non_empty_details || format('%s=%s ', v_tbl, v_cnt);
            END IF;
        END IF;
    END LOOP;

    IF v_non_empty_details <> '' THEN
        RAISE EXCEPTION 'ROLLBACK_ABORTED_NON_EMPTY_TABLES: Controlled rollback refused because persisted records exist [%]. Archive and verify before rolling back.', btrim(v_non_empty_details);
    END IF;
END
$$;

DROP TRIGGER IF EXISTS trg_prevent_delete_official_audit_reports ON public.official_audit_reports;
DROP TRIGGER IF EXISTS trg_prevent_delete_quality_policy_versions ON public.quality_policy_versions;
DROP TRIGGER IF EXISTS trg_prevent_delete_quality_policies ON public.quality_policies;
DROP TRIGGER IF EXISTS trg_prevent_delete_audit_scope_snapshots ON public.audit_scope_snapshots;

DROP FUNCTION IF EXISTS public.fn_prevent_destructive_history_delete();

DROP TABLE IF EXISTS public.official_audit_reports;
DROP TABLE IF EXISTS public.quality_policy_audit_links;
DROP TABLE IF EXISTS public.quality_policy_requirement_links;
DROP TABLE IF EXISTS public.quality_policy_versions;
DROP TABLE IF EXISTS public.quality_policies;
DROP TABLE IF EXISTS public.audit_scope_snapshots;

COMMIT;

