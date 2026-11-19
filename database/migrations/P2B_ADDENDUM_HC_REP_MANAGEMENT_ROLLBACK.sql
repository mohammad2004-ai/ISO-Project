-- =============================================================================
-- ZU-ISO-System — Phase 2B Addendum Rollback
-- Reverts P2B_ADDENDUM_HC_REP_MANAGEMENT_MIGRATION.sql cleanly.
-- =============================================================================

BEGIN;

DROP TRIGGER IF EXISTS trg_p2b_addendum_enforce_hc_rep_history ON public.health_center_rep_assignments;
DROP FUNCTION IF EXISTS public.fn_p2b_addendum_enforce_hc_rep_history();

DROP TRIGGER IF EXISTS trg_p2b_addendum_enforce_hc_rep_role_unit ON public.user_role_assignments;
DROP FUNCTION IF EXISTS public.fn_p2b_addendum_enforce_hc_rep_role_unit();

DROP INDEX IF EXISTS public.uq_user_role_assignments_single_active_hc_rep;
DROP INDEX IF EXISTS public.uq_hc_rep_assignments_single_active;
DROP INDEX IF EXISTS public.idx_hc_rep_assignments_user_id;
DROP INDEX IF EXISTS public.idx_hc_rep_assignments_history;

DROP TABLE IF EXISTS public.health_center_rep_assignments;

COMMIT;

