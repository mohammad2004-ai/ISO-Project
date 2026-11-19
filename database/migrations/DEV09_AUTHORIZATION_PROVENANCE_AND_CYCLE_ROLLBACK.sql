-- =============================================================================
-- ZU-ISO-SYSTEM — DEV-09 AUTHORIZATION PROVENANCE & EXACT ACADEMIC CYCLE ROLLBACK
-- Scope: Clean reversal of DEV-09 schema/triggers back to DEV-08 state.
-- =============================================================================

BEGIN;

DROP TRIGGER IF EXISTS trg_dev09_prevent_audit_scope_mutation_after_report ON public.audits;
DROP FUNCTION IF EXISTS public.fn_dev09_prevent_audit_scope_mutation_after_report();

DROP TRIGGER IF EXISTS trg_dev09_enforce_auth_gate_invariants ON public.audit_authorization_gates;
DROP FUNCTION IF EXISTS public.fn_dev09_enforce_auth_gate_invariants();

DROP TRIGGER IF EXISTS trg_dev09_prevent_gate_event_mutation ON public.audit_authorization_gate_events;
DROP FUNCTION IF EXISTS public.fn_dev09_prevent_gate_event_mutation();
DROP TABLE IF EXISTS public.audit_authorization_gate_events;

ALTER TABLE IF EXISTS public.official_audit_reports
    DROP CONSTRAINT IF EXISTS chk_official_report_finalized_auth_snapshot;

ALTER TABLE IF EXISTS public.official_audit_reports
    DROP COLUMN IF EXISTS authorization_gate_id,
    DROP COLUMN IF EXISTS authorization_status_snapshot,
    DROP COLUMN IF EXISTS authorization_ref_snapshot,
    DROP COLUMN IF EXISTS authorization_cycle_snapshot,
    DROP COLUMN IF EXISTS authorization_unit_snapshot,
    DROP COLUMN IF EXISTS authorization_provenance_snapshot,
    DROP COLUMN IF EXISTS authorization_issuing_authority_snapshot,
    DROP COLUMN IF EXISTS authorization_doc_title_snapshot,
    DROP COLUMN IF EXISTS authorization_source_doc_id_snapshot,
    DROP COLUMN IF EXISTS authorization_source_sha256_snapshot,
    DROP COLUMN IF EXISTS authorization_attested_at_snapshot;

ALTER TABLE IF EXISTS public.audit_authorization_gates
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_provenance_enum,
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_sha256_hex,
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_authorized_provenance,
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_no_placeholder_ref,
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_no_placeholder_doc_id;

ALTER TABLE IF EXISTS public.audit_authorization_gates
    DROP COLUMN IF EXISTS issuing_authority,
    DROP COLUMN IF EXISTS document_title,
    DROP COLUMN IF EXISTS issue_date,
    DROP COLUMN IF EXISTS applicable_unit_code,
    DROP COLUMN IF EXISTS source_document_id,
    DROP COLUMN IF EXISTS source_document_sha256,
    DROP COLUMN IF EXISTS provenance_status,
    DROP COLUMN IF EXISTS attested_by_user_id,
    DROP COLUMN IF EXISTS attested_at_utc,
    DROP COLUMN IF EXISTS attestation_statement,
    DROP COLUMN IF EXISTS revision_number;

DROP FUNCTION IF EXISTS public.fn_dev09_get_active_academic_cycle();
DROP TABLE IF EXISTS public.institutional_cycle_config;

-- Restore DEV-08 trigger functions on existing tables
CREATE OR REPLACE FUNCTION public.fn_dev08_prevent_diagnostic_promotion()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    IF OLD.authorization_status = 'DiagnosticPreAuditOnly'
       AND NEW.authorization_status <> 'DiagnosticPreAuditOnly' THEN
        RAISE EXCEPTION 'DEV08_DIAGNOSTIC_PROMOTION_FORBIDDEN: DiagnosticPreAuditOnly audit % cannot silently transition to %.', NEW.audit_id, NEW.authorization_status
            USING ERRCODE = '23514';
    END IF;

    IF NEW.authorization_status <> 'AuthorizedByReference'
       AND EXISTS (
           SELECT 1
           FROM public.official_audit_reports r
           WHERE r.audit_id = NEW.audit_id
             AND r.report_status = 'Finalized'
       ) THEN
        RAISE EXCEPTION 'DEV08_FINALIZED_REPORT_REQUIRES_AUTHORIZED_GATE: Audit % has a Finalized official report and cannot move to %.', NEW.audit_id, NEW.authorization_status
            USING ERRCODE = '23514';
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_audit_auth_gate_no_diagnostic_promotion ON public.audit_authorization_gates;
CREATE TRIGGER trg_audit_auth_gate_no_diagnostic_promotion
BEFORE UPDATE ON public.audit_authorization_gates
FOR EACH ROW EXECUTE FUNCTION public.fn_dev08_prevent_diagnostic_promotion();

CREATE OR REPLACE FUNCTION public.fn_dev08_require_authorized_gate_for_report()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_gate_status VARCHAR(50);
BEGIN
    IF NEW.report_status = 'Finalized' THEN
        SELECT g.authorization_status INTO v_gate_status
        FROM public.audit_authorization_gates g
        WHERE g.audit_id = NEW.audit_id
          AND g.authorization_status = 'AuthorizedByReference'
          AND g.programme_reference_code IS NOT NULL
          AND LENGTH(BTRIM(g.programme_reference_code)) >= 6
          AND g.authorized_by_user_id IS NOT NULL
          AND g.authorized_at_utc IS NOT NULL;

        IF v_gate_status IS NULL THEN
            RAISE EXCEPTION 'DEV08_REPORT_FINALIZATION_REQUIRES_CURRENT_AUTHORIZATION: Audit % cannot finalize official report without AuthorizedByReference gate.', NEW.audit_id
                USING ERRCODE = '23514';
        END IF;
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_official_report_require_authorized_gate ON public.official_audit_reports;
CREATE TRIGGER trg_official_report_require_authorized_gate
BEFORE INSERT OR UPDATE ON public.official_audit_reports
FOR EACH ROW EXECUTE FUNCTION public.fn_dev08_require_authorized_gate_for_report();

CREATE OR REPLACE FUNCTION public.fn_dev08_require_authorized_gate_for_closure()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_gate_status VARCHAR(50);
BEGIN
    IF NEW.current_status = 'Closed' AND OLD.current_status IS DISTINCT FROM 'Closed' THEN
        SELECT g.authorization_status INTO v_gate_status
        FROM public.audit_authorization_gates g
        WHERE g.audit_id = NEW.id
          AND g.authorization_status = 'AuthorizedByReference'
          AND g.programme_reference_code IS NOT NULL
          AND LENGTH(BTRIM(g.programme_reference_code)) >= 6
          AND g.authorized_by_user_id IS NOT NULL
          AND g.authorized_at_utc IS NOT NULL;

        IF v_gate_status IS NULL THEN
            RAISE EXCEPTION 'DEV08_AUDIT_CLOSURE_REQUIRES_CURRENT_AUTHORIZATION: Audit % cannot transition to Closed without AuthorizedByReference gate.', NEW.id
                USING ERRCODE = '23514';
        END IF;
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_audit_closure_require_authorized_gate ON public.audits;
CREATE TRIGGER trg_audit_closure_require_authorized_gate
BEFORE UPDATE OF current_status ON public.audits
FOR EACH ROW EXECUTE FUNCTION public.fn_dev08_require_authorized_gate_for_closure();

COMMIT;
