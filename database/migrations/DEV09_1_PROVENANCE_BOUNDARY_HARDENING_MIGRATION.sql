-- =============================================================================
-- ZU-ISO-SYSTEM — DEV-09.1 PROVENANCE BOUNDARY HARDENING MIGRATION
-- Scope:
--   1) Disallow reserved provenance value 'ExternallyVerified' in V1 across
--      CHECK constraints and triggers (INSERT and UPDATE) while ExternalVerificationSupported = false.
--   2) Restrict active authorizing provenance strictly to 'QmAttestedWithSupportingDocument'.
--   3) Add BEFORE TRUNCATE statement trigger and explicit REVOKE UPDATE, DELETE, TRUNCATE
--      on audit_authorization_gate_events (preserving documented DBA/superuser limitation notes).
-- =============================================================================

BEGIN;

-- -----------------------------------------------------------------------------
-- 1. Verify No Unverified ExternallyVerified Rows Exist Before Tightening Constraints
-- -----------------------------------------------------------------------------
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM public.audit_authorization_gates WHERE provenance_status = 'ExternallyVerified')
       OR EXISTS (SELECT 1 FROM public.official_audit_reports WHERE authorization_provenance_snapshot = 'ExternallyVerified')
       OR EXISTS (SELECT 1 FROM public.audit_authorization_gate_events WHERE new_provenance_status = 'ExternallyVerified' OR previous_provenance_status = 'ExternallyVerified') THEN
        RAISE EXCEPTION 'DEV091_EXISTING_EXTERNALLY_VERIFIED_DATA: Unexpected ExternallyVerified rows found in V1 database.'
            USING ERRCODE = '23514';
    END IF;
END $$;

-- -----------------------------------------------------------------------------
-- 2. Tighten Check Constraints to Exclude Reserved 'ExternallyVerified' in V1
-- -----------------------------------------------------------------------------
ALTER TABLE public.audit_authorization_gates
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_provenance_enum,
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_authorized_provenance;

ALTER TABLE public.audit_authorization_gates
    ADD CONSTRAINT chk_audit_auth_gate_provenance_enum
    CHECK (provenance_status IN (
        'Unverified',
        'ReferenceEnteredPendingEvidence',
        'SupportingDocumentRecordedPendingAttestation',
        'DiagnosticPreAuditOnly',
        'QmAttestedWithSupportingDocument'
    )),
    ADD CONSTRAINT chk_audit_auth_gate_authorized_provenance
    CHECK (
        authorization_status <> 'AuthorizedByReference'
        OR (
            provenance_status = 'QmAttestedWithSupportingDocument'
            AND issuing_authority IS NOT NULL AND LENGTH(BTRIM(issuing_authority)) >= 3
            AND document_title IS NOT NULL AND LENGTH(BTRIM(document_title)) >= 5
            AND issue_date IS NOT NULL
            AND applicable_unit_code IS NOT NULL AND LENGTH(BTRIM(applicable_unit_code)) > 0
            AND source_document_id IS NOT NULL AND LENGTH(BTRIM(source_document_id)) >= 3
            AND attested_by_user_id IS NOT NULL
            AND attested_at_utc IS NOT NULL
            AND attestation_statement IS NOT NULL AND LENGTH(BTRIM(attestation_statement)) >= 10
        )
    );

ALTER TABLE public.official_audit_reports
    DROP CONSTRAINT IF EXISTS chk_official_report_finalized_auth_snapshot;

ALTER TABLE public.official_audit_reports
    ADD CONSTRAINT chk_official_report_finalized_auth_snapshot
    CHECK (
        report_status <> 'Finalized'
        OR (
            authorization_gate_id IS NOT NULL
            AND authorization_status_snapshot = 'AuthorizedByReference'
            AND authorization_ref_snapshot IS NOT NULL
            AND authorization_cycle_snapshot IS NOT NULL
            AND authorization_unit_snapshot IS NOT NULL
            AND authorization_provenance_snapshot = 'QmAttestedWithSupportingDocument'
            AND authorization_source_doc_id_snapshot IS NOT NULL
            AND authorization_attested_at_snapshot IS NOT NULL
        )
    );

ALTER TABLE public.audit_authorization_gate_events
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_events_no_external_v1;

ALTER TABLE public.audit_authorization_gate_events
    ADD CONSTRAINT chk_audit_auth_gate_events_no_external_v1
    CHECK (
        (previous_provenance_status IS NULL OR previous_provenance_status <> 'ExternallyVerified')
        AND new_provenance_status <> 'ExternallyVerified'
    );

-- -----------------------------------------------------------------------------
-- 3. Harden Gate, Report, and Closure Triggers Against 'ExternallyVerified'
-- -----------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.fn_dev09_enforce_auth_gate_invariants()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_active_cycle VARCHAR(80);
    v_audit_unit_code VARCHAR(50);
    v_upper_ref TEXT;
    v_upper_doc TEXT;
BEGIN
    IF NEW.provenance_status = 'ExternallyVerified' THEN
        RAISE EXCEPTION 'DEV091_EXTERNAL_VERIFICATION_UNSUPPORTED: provenance_status ExternallyVerified is disabled in V1 while ExternalVerificationSupported = false.'
            USING ERRCODE = '23514';
    END IF;

    SELECT u.code INTO v_audit_unit_code
    FROM public.audits a
    JOIN public.organizational_units u ON u.id = a.organizational_unit_id
    WHERE a.id = NEW.audit_id;

    IF v_audit_unit_code IS NULL THEN
        RAISE EXCEPTION 'DEV09_AUDIT_NOT_FOUND: Audit % does not exist or lacks organizational unit.', NEW.audit_id
            USING ERRCODE = '23503';
    END IF;

    IF TG_OP = 'UPDATE' AND EXISTS (
        SELECT 1
        FROM public.official_audit_reports r
        WHERE r.audit_id = NEW.audit_id
          AND r.report_status = 'Finalized'
    ) THEN
        RAISE EXCEPTION 'DEV09_GATE_FROZEN_AFTER_FINALIZATION: Authorization gate for audit % is permanently frozen after official report finalization.', NEW.audit_id
            USING ERRCODE = '23514';
    END IF;

    IF TG_OP = 'UPDATE'
       AND OLD.authorization_status = 'DiagnosticPreAuditOnly'
       AND NEW.authorization_status <> 'DiagnosticPreAuditOnly' THEN
        RAISE EXCEPTION 'DEV08_DIAGNOSTIC_PROMOTION_FORBIDDEN: DiagnosticPreAuditOnly audit % cannot silently transition to %.', NEW.audit_id, NEW.authorization_status
            USING ERRCODE = '23514';
    END IF;

    IF NEW.applicable_unit_code IS NOT NULL AND NEW.applicable_unit_code <> v_audit_unit_code THEN
        RAISE EXCEPTION 'DEV09_UNIT_MISMATCH: Gate unit scope "%" does not match audit unit "%".', NEW.applicable_unit_code, v_audit_unit_code
            USING ERRCODE = '23514';
    END IF;

    v_upper_ref := UPPER(REGEXP_REPLACE(COALESCE(NEW.programme_reference_code, ''), '[^A-Za-z0-9]', '', 'g'));
    v_upper_doc := UPPER(REGEXP_REPLACE(COALESCE(NEW.source_document_id, ''), '[^A-Za-z0-9]', '', 'g'));

    IF v_upper_ref LIKE '%TOP0365%' OR v_upper_ref LIKE '%20252026%' OR v_upper_doc LIKE '%TOP0365%' THEN
        RAISE EXCEPTION 'DEV09_HISTORICAL_REF_FORBIDDEN: Historical reference TOP-0365 cannot authorize current-cycle audit %.', NEW.audit_id
            USING ERRCODE = '23514';
    END IF;

    IF NEW.cycle_label IS NOT NULL THEN
        IF BTRIM(NEW.cycle_label) ~ '2025\s*[/\-]?\s*2026' OR BTRIM(NEW.cycle_label) ~ '2024\s*[/\-]?\s*2025' THEN
            RAISE EXCEPTION 'DEV09_HISTORICAL_CYCLE_FORBIDDEN: Historical cycle "%" is forbidden on audit %.', NEW.cycle_label, NEW.audit_id
                USING ERRCODE = '23514';
        END IF;
    END IF;

    IF NEW.authorization_status = 'AuthorizedByReference' THEN
        v_active_cycle := public.fn_dev09_get_active_academic_cycle();

        IF NEW.cycle_label IS NULL OR NEW.cycle_label <> v_active_cycle THEN
            RAISE EXCEPTION 'DEV09_CYCLE_MISMATCH: Authorization cycle "%" must exactly match active academic cycle "%".', COALESCE(NEW.cycle_label, '<NULL>'), v_active_cycle
                USING ERRCODE = '23514';
        END IF;

        IF NEW.applicable_unit_code IS NULL OR NEW.applicable_unit_code <> v_audit_unit_code THEN
            RAISE EXCEPTION 'DEV09_UNIT_MISMATCH: Authorized gate unit "%" must match audit unit "%".', COALESCE(NEW.applicable_unit_code, '<NULL>'), v_audit_unit_code
                USING ERRCODE = '23514';
        END IF;

        IF NEW.provenance_status <> 'QmAttestedWithSupportingDocument' THEN
            RAISE EXCEPTION 'DEV09_PROVENANCE_REQUIRED: V1 requires QmAttestedWithSupportingDocument provenance (got "%").', NEW.provenance_status
                USING ERRCODE = '23514';
        END IF;
    END IF;

    RETURN NEW;
END;
$$;

CREATE OR REPLACE FUNCTION public.fn_dev08_require_authorized_gate_for_report()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_active_cycle VARCHAR(80);
    v_gate RECORD;
BEGIN
    IF NEW.report_status = 'Finalized' THEN
        v_active_cycle := public.fn_dev09_get_active_academic_cycle();

        SELECT g.*, u.code AS audit_unit_code
        INTO v_gate
        FROM public.audit_authorization_gates g
        JOIN public.audits a ON a.id = g.audit_id
        JOIN public.organizational_units u ON u.id = a.organizational_unit_id
        WHERE g.audit_id = NEW.audit_id
          AND g.authorization_status = 'AuthorizedByReference'
          AND g.provenance_status = 'QmAttestedWithSupportingDocument'
          AND g.cycle_label = v_active_cycle
          AND g.applicable_unit_code = u.code
          AND g.programme_reference_code IS NOT NULL
          AND LENGTH(BTRIM(g.programme_reference_code)) >= 6
          AND g.issuing_authority IS NOT NULL
          AND g.document_title IS NOT NULL
          AND g.issue_date IS NOT NULL
          AND g.source_document_id IS NOT NULL
          AND g.authorized_by_user_id IS NOT NULL
          AND g.authorized_at_utc IS NOT NULL
          AND g.attested_by_user_id IS NOT NULL
          AND g.attested_at_utc IS NOT NULL;

        IF NOT FOUND THEN
            RAISE EXCEPTION 'DEV08_REPORT_FINALIZATION_REQUIRES_CURRENT_AUTHORIZATION: Audit % lacks validated active-cycle QmAttestedWithSupportingDocument authorization.', NEW.audit_id
                USING ERRCODE = '23514';
        END IF;

        IF NEW.authorization_gate_id IS DISTINCT FROM v_gate.id
           OR NEW.authorization_status_snapshot IS DISTINCT FROM v_gate.authorization_status
           OR NEW.authorization_ref_snapshot IS DISTINCT FROM v_gate.programme_reference_code
           OR NEW.authorization_cycle_snapshot IS DISTINCT FROM v_gate.cycle_label
           OR NEW.authorization_unit_snapshot IS DISTINCT FROM v_gate.applicable_unit_code
           OR NEW.authorization_provenance_snapshot IS DISTINCT FROM v_gate.provenance_status
           OR NEW.authorization_source_doc_id_snapshot IS DISTINCT FROM v_gate.source_document_id
           OR NEW.authorization_attested_at_snapshot IS DISTINCT FROM v_gate.attested_at_utc THEN
            RAISE EXCEPTION 'DEV09_REPORT_SNAPSHOT_MISMATCH: Finalized official report authorization snapshot must exactly match current validated gate.'
                USING ERRCODE = '23514';
        END IF;
    END IF;

    RETURN NEW;
END;
$$;

CREATE OR REPLACE FUNCTION public.fn_dev08_require_authorized_gate_for_closure()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_active_cycle VARCHAR(80);
    v_gate RECORD;
    v_report RECORD;
BEGIN
    IF NEW.current_status = 'Closed' AND OLD.current_status IS DISTINCT FROM 'Closed' THEN
        v_active_cycle := public.fn_dev09_get_active_academic_cycle();

        SELECT g.*, u.code AS audit_unit_code
        INTO v_gate
        FROM public.audit_authorization_gates g
        JOIN public.audits a ON a.id = g.audit_id
        JOIN public.organizational_units u ON u.id = a.organizational_unit_id
        WHERE g.audit_id = NEW.id
          AND g.authorization_status = 'AuthorizedByReference'
          AND g.provenance_status = 'QmAttestedWithSupportingDocument'
          AND g.cycle_label = v_active_cycle
          AND g.applicable_unit_code = u.code
          AND g.programme_reference_code IS NOT NULL
          AND LENGTH(BTRIM(g.programme_reference_code)) >= 6
          AND g.issuing_authority IS NOT NULL
          AND g.document_title IS NOT NULL
          AND g.issue_date IS NOT NULL
          AND g.source_document_id IS NOT NULL
          AND g.authorized_by_user_id IS NOT NULL
          AND g.authorized_at_utc IS NOT NULL
          AND g.attested_by_user_id IS NOT NULL
          AND g.attested_at_utc IS NOT NULL;

        IF NOT FOUND THEN
            RAISE EXCEPTION 'DEV08_AUDIT_CLOSURE_REQUIRES_CURRENT_AUTHORIZATION: Audit % cannot transition to Closed without verified active-cycle QmAttestedWithSupportingDocument authorization.', NEW.id
                USING ERRCODE = '23514';
        END IF;

        SELECT r.*
        INTO v_report
        FROM public.official_audit_reports r
        WHERE r.audit_id = NEW.id
          AND r.report_status = 'Finalized';

        IF FOUND THEN
            IF v_report.authorization_gate_id IS DISTINCT FROM v_gate.id
               OR v_report.authorization_ref_snapshot IS DISTINCT FROM v_gate.programme_reference_code
               OR v_report.authorization_cycle_snapshot IS DISTINCT FROM v_gate.cycle_label
               OR v_report.authorization_unit_snapshot IS DISTINCT FROM v_gate.applicable_unit_code
               OR v_report.authorization_provenance_snapshot IS DISTINCT FROM v_gate.provenance_status THEN
                RAISE EXCEPTION 'DEV09_CLOSURE_SNAPSHOT_MISMATCH: Finalized report authorization snapshot mismatches gate for audit %.', NEW.id
                    USING ERRCODE = '23514';
            END IF;
        END IF;
    END IF;

    RETURN NEW;
END;
$$;

-- -----------------------------------------------------------------------------
-- 4. Statement-Level TRUNCATE Protection & Defensive Least-Privilege Revokes
-- -----------------------------------------------------------------------------
DROP TRIGGER IF EXISTS trg_dev091_prevent_gate_event_truncate ON public.audit_authorization_gate_events;
CREATE TRIGGER trg_dev091_prevent_gate_event_truncate
BEFORE TRUNCATE ON public.audit_authorization_gate_events
FOR EACH STATEMENT EXECUTE FUNCTION public.fn_dev09_prevent_gate_event_mutation();

REVOKE UPDATE, DELETE, TRUNCATE ON TABLE public.audit_authorization_gate_events FROM PUBLIC;

DO $$
DECLARE
    v_role TEXT;
BEGIN
    FOREACH v_role IN ARRAY ARRAY['zu_iso_test_user', 'zu_iso_user', 'zu_iso_scanner_service', 'zu_iso_scanner_worker'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_role) THEN
            EXECUTE 'REVOKE UPDATE, DELETE, TRUNCATE ON TABLE public.audit_authorization_gate_events FROM ' || quote_ident(v_role);
        END IF;
    END LOOP;
END $$;

COMMIT;

