-- =============================================================================
-- ZU-ISO-System — Stage A & B CAP Event Store & Projection Rollback (Post-V14.1)
-- Fail-closed rollback: refuses to drop CAP tables if non-empty.
-- Leaves V14.1 evidence-version & scan-provenance triggers untouched.
-- =============================================================================

BEGIN;

SET LOCAL lock_timeout = '10s';
SET LOCAL statement_timeout = '30s';

SELECT pg_advisory_xact_lock(21001, 2026015);

DO $$
DECLARE
    v_events_count BIGINT := 0;
    v_proj_count BIGINT := 0;
BEGIN
    IF to_regclass('public.audit_finding_action_events') IS NOT NULL THEN
        EXECUTE 'SELECT count(*) FROM public.audit_finding_action_events' INTO v_events_count;
    END IF;

    IF to_regclass('public.audit_finding_action_projections') IS NOT NULL THEN
        EXECUTE 'SELECT count(*) FROM public.audit_finding_action_projections' INTO v_proj_count;
    END IF;

    IF v_events_count > 0 OR v_proj_count > 0 THEN
        RAISE EXCEPTION 'CAP_ROLLBACK_DATA_LOSS_ABORT: Refusing to drop non-empty CAP tables (events=%, projections=%).',
            v_events_count, v_proj_count;
    END IF;
END $$;

DROP TRIGGER IF EXISTS trg_enforce_cap_projection_integrity ON public.audit_finding_action_projections;
DROP TRIGGER IF EXISTS trg_enforce_cap_event_store_integrity ON public.audit_finding_action_events;

DROP FUNCTION IF EXISTS public.fn_rebuild_finding_action_projection(UUID, UUID);
DROP FUNCTION IF EXISTS public.fn_submit_cap_event(UUID, UUID, VARCHAR, UUID, VARCHAR, JSONB);
DROP FUNCTION IF EXISTS public.fn_enforce_cap_projection_integrity();
DROP FUNCTION IF EXISTS public.fn_enforce_cap_event_store_integrity();
DROP FUNCTION IF EXISTS public.fn_validate_and_compute_cap_transition(VARCHAR, UUID, VARCHAR, JSONB, BOOLEAN);
DROP FUNCTION IF EXISTS public.fn_derive_int64_lock_key(INT, UUID);

DROP TABLE IF EXISTS public.audit_finding_action_projections;
DROP TABLE IF EXISTS public.audit_finding_action_events;

COMMIT;

