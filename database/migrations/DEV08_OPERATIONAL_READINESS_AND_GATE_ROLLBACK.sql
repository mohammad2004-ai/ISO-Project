-- =============================================================================
-- ZU-ISO-SYSTEM — DEV-08 OPERATIONAL READINESS & AUTHORIZATION GATE ROLLBACK
-- Scope: Clean reversal of DEV-08 constraints and triggers back to DEV-07 schema state.
-- =============================================================================

BEGIN;

DROP TRIGGER IF EXISTS trg_audit_closure_require_authorized_gate ON public.audits;
DROP FUNCTION IF EXISTS public.fn_dev08_require_authorized_gate_for_closure();

DROP TRIGGER IF EXISTS trg_official_report_require_authorized_gate ON public.official_audit_reports;
DROP FUNCTION IF EXISTS public.fn_dev08_require_authorized_gate_for_report();

DROP TRIGGER IF EXISTS trg_audit_auth_gate_no_diagnostic_promotion ON public.audit_authorization_gates;
DROP FUNCTION IF EXISTS public.fn_dev08_prevent_diagnostic_promotion();

ALTER TABLE IF EXISTS public.audit_authorization_gates
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_ref_required,
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_no_historical_cycle;

DO $$
BEGIN
    IF to_regclass('public.audit_findings') IS NOT NULL THEN
        ALTER TABLE public.audit_findings
            DROP CONSTRAINT IF EXISTS chk_audit_findings_req_or_question;

        ALTER TABLE public.audit_findings
            ADD CONSTRAINT chk_audit_findings_req_or_question
            CHECK (iso_requirement_id IS NOT NULL OR checklist_question_id IS NOT NULL);
    END IF;
END $$;

COMMIT;

