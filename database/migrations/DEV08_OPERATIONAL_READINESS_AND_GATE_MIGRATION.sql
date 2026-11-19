-- =============================================================================
-- ZU-ISO-SYSTEM — DEV-08 OPERATIONAL READINESS & AUTHORIZATION GATE MIGRATION
-- Target: PostgreSQL 18+
-- Purpose:
--   1. Remediate DEFECT DEV08-01: Harden audit_findings source constraint to strict
--      mutually-exclusive XOR ((iso_requirement_id IS NOT NULL) <> (checklist_question_id IS NOT NULL))
--      so checklist findings cannot be ambiguously attributed to ISO normative clauses.
--   2. Remediate DEFECT DEV08-02: Enforce Workstream C authorization gates at the
--      PostgreSQL layer (constraints + fail-closed BEFORE triggers):
--        - Block TOP-0365 / TOP0365 / 2025-2026 / 2025/2026 in BOTH programme_reference_code
--          and cycle_label.
--        - Require non-placeholder traceable programme_reference_code (>= 6 chars, letter+digit)
--          and non-null authorized_by_user_id / authorized_at_utc when AuthorizedByReference.
--        - Prevent silent DiagnosticPreAuditOnly -> AuthorizedByReference promotion.
--        - Block Finalized Official Reports and Formal Audit Closure (-> Closed) unless
--          AuthorizedByReference is recorded for the audit.
-- =============================================================================

BEGIN;

-- -----------------------------------------------------------------------------
-- 1. Pre-flight integrity check & strict XOR hardening on public.audit_findings
-- -----------------------------------------------------------------------------
DO $$
DECLARE
    v_ambiguous_cnt BIGINT;
    v_orphan_cnt BIGINT;
BEGIN
    IF to_regclass('public.audit_findings') IS NULL THEN
        RAISE EXCEPTION 'DEV08_PREFLIGHT_MISSING_TABLE: public.audit_findings must exist before running DEV-08 migration.';
    END IF;

    SELECT COUNT(*) INTO v_ambiguous_cnt
    FROM public.audit_findings
    WHERE iso_requirement_id IS NOT NULL AND checklist_question_id IS NOT NULL;

    IF v_ambiguous_cnt > 0 THEN
        RAISE EXCEPTION 'DEV08_AMBIGUOUS_FINDINGS_PRESENT: % row(s) in public.audit_findings set both iso_requirement_id and checklist_question_id. Resolve ambiguous source attribution before enforcing XOR.', v_ambiguous_cnt;
    END IF;

    SELECT COUNT(*) INTO v_orphan_cnt
    FROM public.audit_findings
    WHERE iso_requirement_id IS NULL AND checklist_question_id IS NULL;

    IF v_orphan_cnt > 0 THEN
        RAISE EXCEPTION 'DEV08_ORPHAN_FINDINGS_PRESENT: % row(s) in public.audit_findings have neither iso_requirement_id nor checklist_question_id.', v_orphan_cnt;
    END IF;

    IF EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_audit_findings_req_or_question') THEN
        ALTER TABLE public.audit_findings
            DROP CONSTRAINT chk_audit_findings_req_or_question;
    END IF;

    ALTER TABLE public.audit_findings
        ADD CONSTRAINT chk_audit_findings_req_or_question
        CHECK ((iso_requirement_id IS NOT NULL) <> (checklist_question_id IS NOT NULL));
END $$;

-- -----------------------------------------------------------------------------
-- 2. Harden public.audit_authorization_gates constraints
-- -----------------------------------------------------------------------------
DO $$
DECLARE
    v_invalid_gate_cnt BIGINT;
BEGIN
    IF to_regclass('public.audit_authorization_gates') IS NULL THEN
        RAISE EXCEPTION 'DEV08_PREFLIGHT_MISSING_TABLE: public.audit_authorization_gates must exist before running DEV-08 migration.';
    END IF;

    SELECT COUNT(*) INTO v_invalid_gate_cnt
    FROM public.audit_authorization_gates
    WHERE (
        programme_reference_code IS NOT NULL AND (
            UPPER(REPLACE(programme_reference_code, ' ', '')) LIKE '%TOP-0365%'
            OR UPPER(REPLACE(programme_reference_code, ' ', '')) LIKE '%TOP0365%'
            OR REPLACE(programme_reference_code, ' ', '') LIKE '%2025-2026%'
            OR REPLACE(programme_reference_code, ' ', '') LIKE '%2025/2026%'
        )
    ) OR (
        cycle_label IS NOT NULL AND (
            UPPER(REPLACE(cycle_label, ' ', '')) LIKE '%TOP-0365%'
            OR UPPER(REPLACE(cycle_label, ' ', '')) LIKE '%TOP0365%'
            OR REPLACE(cycle_label, ' ', '') LIKE '%2025-2026%'
            OR REPLACE(cycle_label, ' ', '') LIKE '%2025/2026%'
        )
    ) OR (
        authorization_status = 'AuthorizedByReference' AND (
            programme_reference_code IS NULL
            OR LENGTH(BTRIM(programme_reference_code)) < 6
            OR programme_reference_code !~ '[A-Za-z]'
            OR programme_reference_code !~ '[0-9]'
            OR UPPER(REPLACE(BTRIM(programme_reference_code), ' ', '')) IN (
                'PENDING', 'TBD', 'NONE', 'NULL', 'N/A', 'NA', 'TEST', 'DEMO',
                'TEMP', 'DUMMY', 'FAKE', 'DEFAULT', 'PLACEHOLDER', 'UNKNOWN', 'DRAFT', '000000'
            )
            OR authorized_by_user_id IS NULL
            OR authorized_at_utc IS NULL
        )
    );

    IF v_invalid_gate_cnt > 0 THEN
        RAISE EXCEPTION 'DEV08_INVALID_AUTH_GATE_ROWS: % row(s) in public.audit_authorization_gates fail DEV-08 historical/placeholder/actor validation.', v_invalid_gate_cnt;
    END IF;

    ALTER TABLE public.audit_authorization_gates
        DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_no_historical_cycle,
        DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_ref_required;

    ALTER TABLE public.audit_authorization_gates
        ADD CONSTRAINT chk_audit_auth_gate_no_historical_cycle CHECK (
            (
                programme_reference_code IS NULL OR (
                    UPPER(REPLACE(programme_reference_code, ' ', '')) NOT LIKE '%TOP-0365%'
                    AND UPPER(REPLACE(programme_reference_code, ' ', '')) NOT LIKE '%TOP0365%'
                    AND REPLACE(programme_reference_code, ' ', '') NOT LIKE '%2025-2026%'
                    AND REPLACE(programme_reference_code, ' ', '') NOT LIKE '%2025/2026%'
                )
            )
            AND
            (
                cycle_label IS NULL OR (
                    UPPER(REPLACE(cycle_label, ' ', '')) NOT LIKE '%TOP-0365%'
                    AND UPPER(REPLACE(cycle_label, ' ', '')) NOT LIKE '%TOP0365%'
                    AND REPLACE(cycle_label, ' ', '') NOT LIKE '%2025-2026%'
                    AND REPLACE(cycle_label, ' ', '') NOT LIKE '%2025/2026%'
                )
            )
        ),
        ADD CONSTRAINT chk_audit_auth_gate_ref_required CHECK (
            authorization_status <> 'AuthorizedByReference'
            OR (
                programme_reference_code IS NOT NULL
                AND LENGTH(BTRIM(programme_reference_code)) >= 6
                AND programme_reference_code ~ '[A-Za-z]'
                AND programme_reference_code ~ '[0-9]'
                AND UPPER(REPLACE(BTRIM(programme_reference_code), ' ', '')) NOT IN (
                    'PENDING', 'TBD', 'NONE', 'NULL', 'N/A', 'NA', 'TEST', 'DEMO',
                    'TEMP', 'DUMMY', 'FAKE', 'DEFAULT', 'PLACEHOLDER', 'UNKNOWN', 'DRAFT', '000000'
                )
                AND authorized_by_user_id IS NOT NULL
                AND authorized_at_utc IS NOT NULL
            )
        );
END $$;

-- -----------------------------------------------------------------------------
-- 3. Fail-Closed Database Triggers for Authorization Gate Enforcement
-- -----------------------------------------------------------------------------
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

