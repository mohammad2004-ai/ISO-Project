-- =============================================================================
-- ZU-ISO-SYSTEM — DEV-09 AUTHORIZATION PROVENANCE & EXACT ACADEMIC CYCLE ENFORCEMENT
-- Scope:
--   1) Central PostgreSQL active academic cycle configuration (ACTIVE_ACADEMIC_CYCLE = '2026/2027')
--      with fail-closed lookup function fn_dev09_get_active_academic_cycle().
--   2) Full institutional authorization provenance columns & constraints on audit_authorization_gates.
--   3) Append-only, immutable audit_authorization_gate_events history table (UPDATE/DELETE blocked).
--   4) Frozen authorization provenance snapshot columns on official_audit_reports.
--   5) Total post-finalization freeze of audit_authorization_gates and audit unit/cycle scope,
--      plus snapshot consistency enforcement on Finalized reports and Closed audits.
-- Notice: Records QM attestation + supporting document metadata internally; automated verification
--         against an external university registry is not claimed or simulated.
-- =============================================================================

BEGIN;

-- -----------------------------------------------------------------------------
-- 1. Central Active Academic Cycle Configuration (Fail-Closed)
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.institutional_cycle_config (
    config_key VARCHAR(80) PRIMARY KEY,
    config_value VARCHAR(80) NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    updated_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    updated_at_utc TIMESTAMPTZ NOT NULL DEFAULT now()
);

ALTER TABLE public.institutional_cycle_config
    DROP CONSTRAINT IF EXISTS chk_institutional_cycle_config_format;

ALTER TABLE public.institutional_cycle_config
    ADD CONSTRAINT chk_institutional_cycle_config_format
    CHECK (
        config_key <> 'ACTIVE_ACADEMIC_CYCLE'
        OR (
            config_value ~ '^\d{4}/\d{4}$'
            AND config_value NOT LIKE '%2025/2026%'
            AND config_value NOT LIKE '%2024/2025%'
        )
    );

INSERT INTO public.institutional_cycle_config (config_key, config_value, is_active, updated_at_utc)
VALUES ('ACTIVE_ACADEMIC_CYCLE', '2026/2027', TRUE, now())
ON CONFLICT (config_key) DO NOTHING;

CREATE OR REPLACE FUNCTION public.fn_dev09_get_active_academic_cycle()
RETURNS VARCHAR(80)
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_cycle VARCHAR(80);
    v_is_active BOOLEAN;
    v_start_year INT;
    v_end_year INT;
BEGIN
    SELECT c.config_value, c.is_active
    INTO v_cycle, v_is_active
    FROM public.institutional_cycle_config c
    WHERE c.config_key = 'ACTIVE_ACADEMIC_CYCLE';

    IF v_cycle IS NULL OR v_is_active IS DISTINCT FROM TRUE THEN
        RAISE EXCEPTION 'DEV09_ACTIVE_CYCLE_UNCONFIGURED: Active academic cycle configuration missing or inactive (Fail-Closed).'
            USING ERRCODE = '23514';
    END IF;

    v_cycle := BTRIM(v_cycle);
    IF v_cycle !~ '^\d{4}/\d{4}$' THEN
        RAISE EXCEPTION 'DEV09_ACTIVE_CYCLE_INVALID_FORMAT: Configured active academic cycle "%" is malformed (expected YYYY/YYYY).', v_cycle
            USING ERRCODE = '23514';
    END IF;

    v_start_year := CAST(SPLIT_PART(v_cycle, '/', 1) AS INT);
    v_end_year := CAST(SPLIT_PART(v_cycle, '/', 2) AS INT);

    IF v_end_year <> v_start_year + 1 OR v_start_year < 2026 THEN
        RAISE EXCEPTION 'DEV09_ACTIVE_CYCLE_HISTORICAL_OR_INVALID: Configured active academic cycle "%" cannot authorize current audits.', v_cycle
            USING ERRCODE = '23514';
    END IF;

    RETURN v_cycle;
END;
$$;

-- -----------------------------------------------------------------------------
-- 2. Provenance Columns & Constraints on audit_authorization_gates
-- -----------------------------------------------------------------------------
ALTER TABLE public.audit_authorization_gates
    ADD COLUMN IF NOT EXISTS issuing_authority VARCHAR(250) NULL,
    ADD COLUMN IF NOT EXISTS document_title VARCHAR(300) NULL,
    ADD COLUMN IF NOT EXISTS issue_date DATE NULL,
    ADD COLUMN IF NOT EXISTS applicable_unit_code VARCHAR(50) NULL,
    ADD COLUMN IF NOT EXISTS source_document_id VARCHAR(150) NULL,
    ADD COLUMN IF NOT EXISTS source_document_sha256 VARCHAR(64) NULL,
    ADD COLUMN IF NOT EXISTS provenance_status VARCHAR(60) NOT NULL DEFAULT 'Unverified',
    ADD COLUMN IF NOT EXISTS attested_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    ADD COLUMN IF NOT EXISTS attested_at_utc TIMESTAMPTZ NULL,
    ADD COLUMN IF NOT EXISTS attestation_statement TEXT NULL,
    ADD COLUMN IF NOT EXISTS revision_number INT NOT NULL DEFAULT 1;

ALTER TABLE public.audit_authorization_gates
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_provenance_enum,
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_sha256_hex,
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_authorized_provenance,
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_no_placeholder_ref,
    DROP CONSTRAINT IF EXISTS chk_audit_auth_gate_no_placeholder_doc_id;

ALTER TABLE public.audit_authorization_gates
    ADD CONSTRAINT chk_audit_auth_gate_provenance_enum
    CHECK (provenance_status IN (
        'Unverified',
        'ReferenceEnteredPendingEvidence',
        'SupportingDocumentRecordedPendingAttestation',
        'DiagnosticPreAuditOnly',
        'QmAttestedWithSupportingDocument',
        'ExternallyVerified'
    )),
    ADD CONSTRAINT chk_audit_auth_gate_sha256_hex
    CHECK (source_document_sha256 IS NULL OR source_document_sha256 ~ '^[0-9a-fA-F]{64}$'),
    ADD CONSTRAINT chk_audit_auth_gate_authorized_provenance
    CHECK (
        authorization_status <> 'AuthorizedByReference'
        OR (
            provenance_status IN ('QmAttestedWithSupportingDocument', 'ExternallyVerified')
            AND issuing_authority IS NOT NULL AND LENGTH(BTRIM(issuing_authority)) >= 3
            AND document_title IS NOT NULL AND LENGTH(BTRIM(document_title)) >= 5
            AND issue_date IS NOT NULL
            AND applicable_unit_code IS NOT NULL AND LENGTH(BTRIM(applicable_unit_code)) > 0
            AND source_document_id IS NOT NULL AND LENGTH(BTRIM(source_document_id)) >= 3
            AND attested_by_user_id IS NOT NULL
            AND attested_at_utc IS NOT NULL
            AND attestation_statement IS NOT NULL AND LENGTH(BTRIM(attestation_statement)) >= 10
        )
    ),
    ADD CONSTRAINT chk_audit_auth_gate_no_placeholder_ref
    CHECK (
        programme_reference_code IS NULL
        OR UPPER(BTRIM(programme_reference_code)) NOT IN (
            'TOP-0365', 'TOP0365', 'PLACEHOLDER', 'TBD', 'N/A', 'NA', 'NONE',
            'NULL', 'TEST', 'DUMMY', 'SAMPLE', 'EXAMPLE', 'FAKE', 'PENDING',
            'DRAFT', 'TEMP', 'UNKNOWN', '000000', 'XXXXXX'
        )
    ),
    ADD CONSTRAINT chk_audit_auth_gate_no_placeholder_doc_id
    CHECK (
        source_document_id IS NULL
        OR UPPER(BTRIM(source_document_id)) NOT IN (
            'TOP-0365', 'TOP0365', 'PLACEHOLDER', 'TBD', 'N/A', 'NA', 'NONE',
            'NULL', 'TEST', 'DUMMY', 'SAMPLE', 'EXAMPLE', 'FAKE', 'PENDING',
            'DRAFT', 'TEMP', 'UNKNOWN', '000000', 'XXXXXX'
        )
    );

-- -----------------------------------------------------------------------------
-- 3. Append-Only Immutable Authorization History Table
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.audit_authorization_gate_events (
    id UUID PRIMARY KEY,
    audit_authorization_gate_id UUID NOT NULL REFERENCES public.audit_authorization_gates(id) ON DELETE RESTRICT,
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    revision_number INT NOT NULL,
    previous_authorization_status VARCHAR(50) NULL,
    new_authorization_status VARCHAR(50) NOT NULL,
    previous_provenance_status VARCHAR(60) NULL,
    new_provenance_status VARCHAR(60) NOT NULL,
    programme_reference_code VARCHAR(150) NULL,
    cycle_label VARCHAR(80) NULL,
    applicable_unit_code VARCHAR(50) NULL,
    issuing_authority VARCHAR(250) NULL,
    document_title VARCHAR(300) NULL,
    issue_date DATE NULL,
    source_document_id VARCHAR(150) NULL,
    source_document_sha256 VARCHAR(64) NULL,
    attestation_statement TEXT NULL,
    change_reason TEXT NULL,
    actor_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    recorded_at_utc TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_audit_auth_gate_events_audit
    ON public.audit_authorization_gate_events (audit_id, recorded_at_utc DESC);

CREATE UNIQUE INDEX IF NOT EXISTS ux_audit_auth_gate_events_gate_rev
    ON public.audit_authorization_gate_events (audit_authorization_gate_id, revision_number);

CREATE OR REPLACE FUNCTION public.fn_dev09_prevent_gate_event_mutation()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    RAISE EXCEPTION 'DEV09_GATE_EVENT_IMMUTABLE: audit_authorization_gate_events rows are append-only and cannot be %d.', TG_OP
        USING ERRCODE = '23514';
END;
$$;

DROP TRIGGER IF EXISTS trg_dev09_prevent_gate_event_mutation ON public.audit_authorization_gate_events;
CREATE TRIGGER trg_dev09_prevent_gate_event_mutation
BEFORE UPDATE OR DELETE ON public.audit_authorization_gate_events
FOR EACH ROW EXECUTE FUNCTION public.fn_dev09_prevent_gate_event_mutation();

-- -----------------------------------------------------------------------------
-- 4. Frozen Authorization Provenance Snapshot Columns on official_audit_reports
-- -----------------------------------------------------------------------------
ALTER TABLE public.official_audit_reports
    ADD COLUMN IF NOT EXISTS authorization_gate_id UUID NULL,
    ADD COLUMN IF NOT EXISTS authorization_status_snapshot VARCHAR(50) NULL,
    ADD COLUMN IF NOT EXISTS authorization_ref_snapshot VARCHAR(150) NULL,
    ADD COLUMN IF NOT EXISTS authorization_cycle_snapshot VARCHAR(80) NULL,
    ADD COLUMN IF NOT EXISTS authorization_unit_snapshot VARCHAR(50) NULL,
    ADD COLUMN IF NOT EXISTS authorization_provenance_snapshot VARCHAR(60) NULL,
    ADD COLUMN IF NOT EXISTS authorization_issuing_authority_snapshot VARCHAR(250) NULL,
    ADD COLUMN IF NOT EXISTS authorization_doc_title_snapshot VARCHAR(300) NULL,
    ADD COLUMN IF NOT EXISTS authorization_source_doc_id_snapshot VARCHAR(150) NULL,
    ADD COLUMN IF NOT EXISTS authorization_source_sha256_snapshot VARCHAR(64) NULL,
    ADD COLUMN IF NOT EXISTS authorization_attested_at_snapshot TIMESTAMPTZ NULL;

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
            AND authorization_provenance_snapshot IN ('QmAttestedWithSupportingDocument', 'ExternallyVerified')
            AND authorization_source_doc_id_snapshot IS NOT NULL
            AND authorization_attested_at_snapshot IS NOT NULL
        )
    );

-- -----------------------------------------------------------------------------
-- 5. Hardened Triggers on audit_authorization_gates, official_audit_reports, audits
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
    SELECT u.code INTO v_audit_unit_code
    FROM public.audits a
    JOIN public.organizational_units u ON u.id = a.organizational_unit_id
    WHERE a.id = NEW.audit_id;

    IF v_audit_unit_code IS NULL THEN
        RAISE EXCEPTION 'DEV09_AUDIT_NOT_FOUND: Audit % does not exist or lacks organizational unit.', NEW.audit_id
            USING ERRCODE = '23503';
    END IF;

    -- Total post-finalization freeze: zero mutations of any field once Finalized report exists.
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

        IF NEW.provenance_status NOT IN ('QmAttestedWithSupportingDocument', 'ExternallyVerified') THEN
            RAISE EXCEPTION 'DEV09_PROVENANCE_REQUIRED: Cannot authorize without QmAttestedWithSupportingDocument provenance (got "%").', NEW.provenance_status
                USING ERRCODE = '23514';
        END IF;
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_audit_auth_gate_no_diagnostic_promotion ON public.audit_authorization_gates;
DROP TRIGGER IF EXISTS trg_dev09_enforce_auth_gate_invariants ON public.audit_authorization_gates;
CREATE TRIGGER trg_dev09_enforce_auth_gate_invariants
BEFORE INSERT OR UPDATE ON public.audit_authorization_gates
FOR EACH ROW EXECUTE FUNCTION public.fn_dev09_enforce_auth_gate_invariants();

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
          AND g.provenance_status IN ('QmAttestedWithSupportingDocument', 'ExternallyVerified')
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
            RAISE EXCEPTION 'DEV08_REPORT_FINALIZATION_REQUIRES_CURRENT_AUTHORIZATION: Audit % lacks validated active-cycle provenance authorization.', NEW.audit_id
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
          AND g.provenance_status IN ('QmAttestedWithSupportingDocument', 'ExternallyVerified')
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
            RAISE EXCEPTION 'DEV08_AUDIT_CLOSURE_REQUIRES_CURRENT_AUTHORIZATION: Audit % cannot transition to Closed without verified active-cycle provenance authorization.', NEW.id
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

DROP TRIGGER IF EXISTS trg_audit_closure_require_authorized_gate ON public.audits;
CREATE TRIGGER trg_audit_closure_require_authorized_gate
BEFORE UPDATE OF current_status ON public.audits
FOR EACH ROW EXECUTE FUNCTION public.fn_dev08_require_authorized_gate_for_closure();

CREATE OR REPLACE FUNCTION public.fn_dev09_prevent_audit_scope_mutation_after_report()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    IF (NEW.organizational_unit_id IS DISTINCT FROM OLD.organizational_unit_id
        OR NEW.audit_cycle_id IS DISTINCT FROM OLD.audit_cycle_id)
       AND EXISTS (
           SELECT 1
           FROM public.official_audit_reports r
           WHERE r.audit_id = NEW.id
             AND r.report_status = 'Finalized'
       ) THEN
        RAISE EXCEPTION 'DEV09_AUDIT_SCOPE_FROZEN_AFTER_FINALIZATION: Audit % unit or cycle cannot change after official report finalization.', NEW.id
            USING ERRCODE = '23514';
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_dev09_prevent_audit_scope_mutation_after_report ON public.audits;
CREATE TRIGGER trg_dev09_prevent_audit_scope_mutation_after_report
BEFORE UPDATE OF organizational_unit_id, audit_cycle_id ON public.audits
FOR EACH ROW EXECUTE FUNCTION public.fn_dev09_prevent_audit_scope_mutation_after_report();

-- -----------------------------------------------------------------------------
-- 6. Least-Privilege Grants for Application & Test Roles
-- -----------------------------------------------------------------------------
DO $$
DECLARE
    v_role TEXT;
BEGIN
    FOREACH v_role IN ARRAY ARRAY['zu_iso_test_user', 'zu_iso_user'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_role) THEN
            EXECUTE 'GRANT SELECT, INSERT ON TABLE public.audit_authorization_gate_events TO ' || quote_ident(v_role);
            EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_dev09_get_active_academic_cycle() TO ' || quote_ident(v_role);
        END IF;
    END LOOP;

    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user') THEN
        EXECUTE 'GRANT SELECT ON TABLE public.institutional_cycle_config TO zu_iso_user';
    END IF;

    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_test_user') THEN
        EXECUTE 'GRANT SELECT, UPDATE ON TABLE public.institutional_cycle_config TO zu_iso_test_user';
    END IF;
END $$;

COMMIT;
