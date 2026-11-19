-- =============================================================================
-- ZU-ISO-System — Phase 2A (P0 Security Remediation) Rollback
-- Reverts P2A_P0_SECURITY_REMEDIATION_MIGRATION.sql cleanly while preserving
-- all DEV-04 .. DEV-09.1 schema, data, and constraints.
-- =============================================================================

BEGIN;

DROP TRIGGER IF EXISTS trg_p2a_protect_finalized_official_audit_report ON public.official_audit_reports;
DROP FUNCTION IF EXISTS public.fn_p2a_protect_finalized_official_audit_report();

DROP INDEX IF EXISTS public.idx_user_role_assignments_active_user;
DROP INDEX IF EXISTS public.uq_user_role_assignments_active_global;
DROP INDEX IF EXISTS public.uq_user_role_assignments_active_unit;

COMMIT;

