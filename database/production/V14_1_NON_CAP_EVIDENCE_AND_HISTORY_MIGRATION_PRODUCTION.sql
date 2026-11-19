-- =============================================================================
-- ZU-ISO-SYSTEM — MIGRATION V14.1 (STANDALONE NON-CAP — REVISED SECURITY & INTEGRITY)
-- Subsystem: Non-CAP Evidence Lifecycle (Option B), Durable Scan Provenance,
--            Audit Scope & Historical Protection
-- Target Database: zu_iso_db ONLY (DBA Production Variant) (PostgreSQL 18.6)
-- Execution Role: postgres / DB owner
-- Trusted Runtime Identities:
--   - Ordinary App Role(s): zu_iso_test_user, zu_iso_user
--       * Allowed: Upload evidence versions ('PendingScan' ONLY), map requirements,
--         supersede/revoke lifecycle, evaluate sufficiency, manage scope classifications.
--       * FORBIDDEN: Directly setting file_security_scan_status to 'Passed' or writing
--         scan provenance columns / evidence_security_scan_events.
--   - Authoritative Scanner Role: zu_iso_scanner_service (NOLOGIN by default; DBA-provisioned
--     dedicated scanner connection / membership for university-configurable scanner worker)
--       * Allowed: Record authoritative scan outcomes ('Passed'|'Failed'|'Quarantined')
--         SOLELY via EXECUTE on SECURITY DEFINER public.fn_record_authoritative_security_scan(...)
--         plus read-only SELECT (zero direct INSERT/UPDATE/DELETE privileges on tables).
-- Exclusions (STRICTLY PRESERVED):
--   - V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql remains untouched.
--   - V15 / CAP objects and speculative AI tables remain strictly excluded.
-- =============================================================================

-- 0. FAIL-CLOSED DATABASE IDENTITY GUARD (Mandatory P0-1)
DO $$
BEGIN
    IF current_database() IS DISTINCT FROM 'zu_iso_db' THEN
        RAISE EXCEPTION 'DB_IDENTITY_GUARD_ABORT: Refusing to execute V14.1 migration on database "%" (required: "zu_iso_db").',
            current_database();
    END IF;
END $$;

BEGIN;

SET LOCAL lock_timeout = '10s';
SET LOCAL statement_timeout = '30s';

-- Transactional advisory lock for V14.1 serialization
SELECT pg_advisory_xact_lock(21001, 2026141);

-- =============================================================================
-- 1. COMPLETE AUDIT INBOUND FK INVENTORY DISCOVERY & RESTRICT HARDENING (P0-2)
-- =============================================================================

DO $$
DECLARE
    v_audits_oid OID;
    v_expected_pre_count INTEGER := 5;
    v_has_cls BOOLEAN := FALSE;
    v_has_exm BOOLEAN := FALSE;
    v_total_inbound_fks INTEGER := 0;
    r RECORD;
    v_fk_col NAME;
    v_pri_col NAME;
    v_pair_count INTEGER;
    v_on_update_clause TEXT;
BEGIN
    SELECT c.oid
    INTO v_audits_oid
    FROM pg_class c
    JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'public'
      AND c.relname = 'audits'
      AND c.relkind = 'r';

    IF v_audits_oid IS NULL THEN
        RAISE EXCEPTION 'PRECONDITION_FAILED: Relation public.audits does not exist.';
    END IF;

    SELECT EXISTS (
        SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = 'public' AND c.relname = 'audit_scope_classifications' AND c.relkind = 'r'
    ) INTO v_has_cls;

    SELECT EXISTS (
        SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = 'public' AND c.relname = 'audit_scope_exemptions' AND c.relkind = 'r'
    ) INTO v_has_exm;

    IF v_has_cls THEN v_expected_pre_count := v_expected_pre_count + 1; END IF;
    IF v_has_exm THEN v_expected_pre_count := v_expected_pre_count + 1; END IF;

    SELECT count(*)
    INTO v_total_inbound_fks
    FROM pg_constraint c
    WHERE c.confrelid = v_audits_oid
      AND c.contype = 'f';

    IF v_total_inbound_fks <> v_expected_pre_count THEN
        RAISE EXCEPTION 'AUDIT_FK_INVENTORY_MISMATCH: Expected % inbound FK(s) referencing public.audits before DDL, found %.',
            v_expected_pre_count, v_total_inbound_fks;
    END IF;

    FOR r IN (
        SELECT c.oid AS conoid,
               n.nspname AS child_schema,
               cl.relname AS child_table,
               c.conname,
               c.conkey,
               c.confkey,
               c.confdeltype,
               c.confupdtype,
               c.confmatchtype,
               c.condeferrable,
               c.condeferred,
               c.convalidated,
               pg_get_constraintdef(c.oid, true) AS original_def
        FROM pg_constraint c
        JOIN pg_class cl ON cl.oid = c.conrelid
        JOIN pg_namespace n ON n.oid = cl.relnamespace
        WHERE c.confrelid = v_audits_oid
          AND c.contype = 'f'
        ORDER BY n.nspname, cl.relname, c.conname
    ) LOOP
        IF r.child_schema IS DISTINCT FROM 'public' THEN
            RAISE EXCEPTION 'AUDIT_FK_UNEXPECTED_SCHEMA: Inbound FK % on %.% is outside schema public.',
                r.conname, r.child_schema, r.child_table;
        END IF;

        IF array_length(r.conkey, 1) IS DISTINCT FROM 1 OR array_length(r.confkey, 1) IS DISTINCT FROM 1 THEN
            RAISE EXCEPTION 'AUDIT_FK_COMPOSITE_UNSUPPORTED: Inbound FK % on %.% (%) is composite; refusing unsafe partial rebuild.',
                r.conname, r.child_schema, r.child_table, r.original_def;
        END IF;

        SELECT a.attname INTO STRICT v_fk_col
        FROM pg_attribute a
        WHERE a.attrelid = (format('%I.%I', r.child_schema, r.child_table))::regclass
          AND a.attnum = r.conkey[1]
          AND NOT a.attisdropped;

        SELECT a.attname INTO STRICT v_pri_col
        FROM pg_attribute a
        WHERE a.attrelid = v_audits_oid
          AND a.attnum = r.confkey[1]
          AND NOT a.attisdropped;

        IF v_pri_col IS DISTINCT FROM 'id' THEN
            RAISE EXCEPTION 'AUDIT_FK_PRINCIPAL_COLUMN_UNEXPECTED: FK % on %.%(%) targets public.audits(%) instead of (id).',
                r.conname, r.child_schema, r.child_table, v_fk_col, v_pri_col;
        END IF;

        IF NOT (
            (r.child_table = 'audit_findings' AND v_fk_col = 'audit_id') OR
            (r.child_table = 'workflow_transitions' AND v_fk_col = 'audit_id') OR
            (r.child_table = 'evidence_requirement_mappings' AND v_fk_col = 'audit_id') OR
            (r.child_table = 'evidence_versions' AND v_fk_col = 'audit_id') OR
            (r.child_table = 'audits' AND v_fk_col = 'previous_audit_id') OR
            (v_has_cls AND r.child_table = 'audit_scope_classifications' AND v_fk_col = 'audit_id') OR
            (v_has_exm AND r.child_table = 'audit_scope_exemptions' AND v_fk_col = 'audit_id')
        ) THEN
            RAISE EXCEPTION 'AUDIT_FK_UNEXPECTED_REFERENCE: Inbound FK % on %.%(%) is outside the approved V14.1 audit FK inventory.',
                r.conname, r.child_schema, r.child_table, v_fk_col;
        END IF;

        SELECT count(*) INTO v_pair_count
        FROM pg_constraint c2
        JOIN pg_class cl2 ON cl2.oid = c2.conrelid
        JOIN pg_namespace n2 ON n2.oid = cl2.relnamespace
        JOIN pg_attribute a2 ON a2.attrelid = c2.conrelid AND a2.attnum = c2.conkey[1]
        WHERE c2.confrelid = v_audits_oid
          AND c2.contype = 'f'
          AND n2.nspname = r.child_schema
          AND cl2.relname = r.child_table
          AND array_length(c2.conkey, 1) = 1
          AND a2.attname = v_fk_col;

        IF v_pair_count IS DISTINCT FROM 1 THEN
            RAISE EXCEPTION 'AUDIT_FK_DUPLICATE_DETECTED: Found % FKs on %.%(%) targeting public.audits.',
                v_pair_count, r.child_schema, r.child_table, v_fk_col;
        END IF;

        IF r.confupdtype NOT IN ('a', 'r')
           OR r.confmatchtype IS DISTINCT FROM 's'
           OR r.condeferrable IS TRUE
           OR r.condeferred IS TRUE
           OR r.convalidated IS NOT TRUE THEN
            RAISE EXCEPTION 'AUDIT_FK_UNSUPPORTED_DEFINITION: FK % on %.% has unsupported definition attributes (updtype=%, match=%, deferrable=%, deferred=%, validated=%, def=%).',
                r.conname, r.child_schema, r.child_table,
                r.confupdtype, r.confmatchtype, r.condeferrable, r.condeferred, r.convalidated, r.original_def;
        END IF;

        IF r.confdeltype IS DISTINCT FROM 'r' THEN
            v_on_update_clause := CASE r.confupdtype
                WHEN 'r' THEN 'ON UPDATE RESTRICT'
                ELSE 'ON UPDATE NO ACTION'
            END;

            RAISE NOTICE 'Capturing original FK before RESTRICT hardening: %.% constraint % (updtype=%, match=%, deferrable=%, deferred=%) => %',
                r.child_schema, r.child_table, r.conname, r.confupdtype, r.confmatchtype, r.condeferrable, r.condeferred, r.original_def;

            EXECUTE format('ALTER TABLE %I.%I DROP CONSTRAINT %I', r.child_schema, r.child_table, r.conname);
            EXECUTE format(
                'ALTER TABLE %I.%I ADD CONSTRAINT %I FOREIGN KEY (%I) REFERENCES public.audits (id) MATCH SIMPLE ON DELETE RESTRICT %s NOT DEFERRABLE INITIALLY IMMEDIATE',
                r.child_schema, r.child_table, r.conname, v_fk_col, v_on_update_clause
            );

            RAISE NOTICE 'Hardened FK % on %.%(%) to MATCH SIMPLE ON DELETE RESTRICT % NOT DEFERRABLE INITIALLY IMMEDIATE',
                r.conname, r.child_schema, r.child_table, v_fk_col, v_on_update_clause;
        END IF;
    END LOOP;
END $$;

-- =============================================================================
-- 2. SCANNER ROLE VERIFICATION, EVIDENCE LIFECYCLE & DURABLE PROVENANCE (P0-1, P0-6, P1-4)
-- =============================================================================

DO $$
DECLARE
    v_role_rec RECORD;
    v_app_role TEXT;
    v_overlap_roles TEXT;
BEGIN
    SELECT rolname, rolcanlogin, rolsuper, rolcreatedb, rolcreaterole, rolinherit, rolreplication, rolbypassrls
    INTO v_role_rec
    FROM pg_roles
    WHERE rolname = 'zu_iso_scanner_service';

    IF NOT FOUND THEN
        RAISE EXCEPTION 'SCANNER_ROLE_MISSING: Cluster role "zu_iso_scanner_service" must be provisioned beforehand via V14_1_DBA_CLUSTER_ROLE_PROVISIONING.sql.';
    END IF;

    IF v_role_rec.rolcanlogin IS NOT FALSE
       OR v_role_rec.rolsuper IS NOT FALSE
       OR v_role_rec.rolcreatedb IS NOT FALSE
       OR v_role_rec.rolcreaterole IS NOT FALSE
       OR v_role_rec.rolinherit IS NOT FALSE
       OR v_role_rec.rolreplication IS NOT FALSE
       OR v_role_rec.rolbypassrls IS NOT FALSE THEN
        RAISE EXCEPTION 'SCANNER_ROLE_MISCONFIGURED: Role "zu_iso_scanner_service" violates NOLOGIN least-privilege profile (canlogin=%, super=%, createdb=%, createrole=%, inherit=%, replication=%, bypassrls=%).',
            v_role_rec.rolcanlogin, v_role_rec.rolsuper, v_role_rec.rolcreatedb,
            v_role_rec.rolcreaterole, v_role_rec.rolinherit, v_role_rec.rolreplication, v_role_rec.rolbypassrls;
    END IF;

    -- Transitive / effective role separation guard (P0-1)
    FOREACH v_app_role IN ARRAY ARRAY['zu_iso_test_user', 'zu_iso_user'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_app_role) THEN
            IF pg_has_role(v_app_role, 'zu_iso_scanner_service', 'MEMBER')
               OR pg_has_role(v_app_role, 'zu_iso_scanner_service', 'USAGE')
               OR pg_has_role(v_app_role, 'zu_iso_scanner_service', 'SET')
               OR pg_has_role('zu_iso_scanner_service', v_app_role, 'MEMBER')
               OR pg_has_role('zu_iso_scanner_service', v_app_role, 'USAGE')
               OR pg_has_role('zu_iso_scanner_service', v_app_role, 'SET') THEN
                RAISE EXCEPTION 'SCANNER_ROLE_TRANSITIVE_CROSSOVER: Application role "%" and "zu_iso_scanner_service" share transitive membership/inheritance.',
                    v_app_role;
            END IF;
        END IF;
    END LOOP;

    WITH RECURSIVE scanner_members AS (
        SELECT am.member AS role_oid
        FROM pg_auth_members am
        JOIN pg_roles sr ON sr.oid = am.roleid
        WHERE sr.rolname = 'zu_iso_scanner_service'
        UNION
        SELECT am.member
        FROM pg_auth_members am
        JOIN scanner_members sm ON am.roleid = sm.role_oid
    )
    SELECT string_agg(COALESCE(r.rolname, 'PUBLIC'), ', ' ORDER BY COALESCE(r.rolname, 'PUBLIC'))
    INTO v_overlap_roles
    FROM scanner_members sm
    LEFT JOIN pg_roles r ON r.oid = sm.role_oid
    WHERE sm.role_oid = 0
       OR (
           r.rolsuper IS FALSE
           AND (
               r.rolname IN ('zu_iso_test_user', 'zu_iso_user')
               OR (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_test_user') AND pg_has_role(r.rolname, 'zu_iso_test_user', 'MEMBER'))
               OR (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user') AND pg_has_role(r.rolname, 'zu_iso_user', 'MEMBER'))
           )
       );

    IF v_overlap_roles IS NOT NULL THEN
        RAISE EXCEPTION 'SCANNER_ROLE_TRANSITIVE_CROSSOVER: Prohibited scanner capability member(s) overlap ordinary application/PUBLIC identity: %.',
            v_overlap_roles;
    END IF;
END $$;

-- Trusted DB-bound scanner identity registry (prevents arbitrary identity label spoofing)
CREATE TABLE IF NOT EXISTS public.trusted_security_scanner_identities (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    scanner_identity VARCHAR(150) NOT NULL UNIQUE,
    bound_db_role NAME NOT NULL,
    approved_scanner_name VARCHAR(100) NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    CONSTRAINT chk_trusted_scanner_nonblank CHECK (
        btrim(scanner_identity) <> ''
        AND btrim(approved_scanner_name) <> ''
        AND bound_db_role NOT IN ('zu_iso_test_user', 'zu_iso_user', 'postgres', 'PUBLIC')
    )
);

CREATE INDEX IF NOT EXISTS idx_trusted_scanners_role_active
    ON public.trusted_security_scanner_identities (bound_db_role, is_active);

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'file_security_scan_status') THEN
        ALTER TABLE public.evidence_versions ADD COLUMN file_security_scan_status VARCHAR(50) NOT NULL DEFAULT 'PendingScan';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'lifecycle_status') THEN
        ALTER TABLE public.evidence_versions ADD COLUMN lifecycle_status VARCHAR(50) NOT NULL DEFAULT 'Active';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'superseded_by_version_id') THEN
        ALTER TABLE public.evidence_versions ADD COLUMN superseded_by_version_id UUID NULL REFERENCES public.evidence_versions(id) ON DELETE RESTRICT;
    END IF;

    -- Durable university-configurable scan-provenance columns (nullable on PendingScan uploads)
    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'scanner_identity') THEN
        ALTER TABLE public.evidence_versions ADD COLUMN scanner_identity VARCHAR(150) NULL;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'scanner_name') THEN
        ALTER TABLE public.evidence_versions ADD COLUMN scanner_name VARCHAR(100) NULL;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'scanner_engine_version') THEN
        ALTER TABLE public.evidence_versions ADD COLUMN scanner_engine_version VARCHAR(50) NULL;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'scanner_definition_version') THEN
        ALTER TABLE public.evidence_versions ADD COLUMN scanner_definition_version VARCHAR(100) NULL;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'scanned_file_sha256') THEN
        ALTER TABLE public.evidence_versions ADD COLUMN scanned_file_sha256 CHAR(64) NULL;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'scan_report_correlation_id') THEN
        ALTER TABLE public.evidence_versions ADD COLUMN scan_report_correlation_id VARCHAR(120) NULL;
    END IF;

    -- Dedicated authoritative security-scan timestamp (distinct from technical validation_scanned_at_utc)
    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'security_scanned_at_utc') THEN
        ALTER TABLE public.evidence_versions ADD COLUMN security_scanned_at_utc TIMESTAMPTZ NULL;
    END IF;
END $$;

ALTER TABLE public.evidence_versions ALTER COLUMN technical_validation_status SET DEFAULT 'PendingValidation';
ALTER TABLE public.evidence_versions ALTER COLUMN file_security_scan_status SET DEFAULT 'PendingScan';
ALTER TABLE public.evidence_versions ALTER COLUMN lifecycle_status SET DEFAULT 'Active';

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_versions'::regclass AND conname = 'chk_evidence_versions_security_scan_status') THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_security_scan_status
            CHECK (file_security_scan_status IN ('PendingScan', 'Passed', 'Failed', 'Quarantined'));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_versions'::regclass AND conname = 'chk_evidence_versions_lifecycle_status') THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_lifecycle_status
            CHECK (lifecycle_status IN ('Active', 'Superseded', 'Revoked'));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_versions'::regclass AND conname = 'chk_evidence_versions_tech_val_status') THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_tech_val_status
            CHECK (technical_validation_status IN ('PendingValidation', 'Validated', 'FailedValidation', 'Passed', 'Failed', 'Quarantined'));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_versions'::regclass AND conname = 'chk_evidence_versions_no_self_supersession') THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_no_self_supersession
            CHECK (superseded_by_version_id IS NULL OR superseded_by_version_id <> id);
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_versions'::regclass AND conname = 'chk_evidence_versions_supersession_lifecycle_consistency') THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_supersession_lifecycle_consistency
            CHECK (
                (lifecycle_status = 'Superseded' AND superseded_by_version_id IS NOT NULL)
                OR (lifecycle_status IN ('Active', 'Revoked') AND superseded_by_version_id IS NULL)
            );
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_versions'::regclass AND conname = 'chk_evidence_versions_failed_quarantined_not_active') THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_failed_quarantined_not_active
            CHECK (file_security_scan_status NOT IN ('Failed', 'Quarantined') OR lifecycle_status IN ('Revoked', 'Superseded'));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_versions'::regclass AND conname = 'chk_evidence_versions_scan_provenance_consistency')
       OR EXISTS (
           SELECT 1 FROM pg_constraint c
           WHERE c.conrelid = 'public.evidence_versions'::regclass
             AND c.conname = 'chk_evidence_versions_scan_provenance_consistency'
             AND pg_get_constraintdef(c.oid, true) NOT LIKE '%security_scanned_at_utc%'
       ) THEN
        ALTER TABLE public.evidence_versions DROP CONSTRAINT IF EXISTS chk_evidence_versions_scan_provenance_consistency;
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_scan_provenance_consistency
            CHECK (
                (
                    file_security_scan_status = 'PendingScan'
                    AND scanner_identity IS NULL
                    AND scanner_name IS NULL
                    AND scanner_engine_version IS NULL
                    AND scanner_definition_version IS NULL
                    AND scanned_file_sha256 IS NULL
                    AND scan_report_correlation_id IS NULL
                    AND security_scanned_at_utc IS NULL
                )
                OR
                (
                    file_security_scan_status IN ('Passed', 'Failed', 'Quarantined')
                    AND scanner_identity IS NOT NULL AND btrim(scanner_identity) <> ''
                    AND scanner_name IS NOT NULL AND btrim(scanner_name) <> ''
                    AND scanner_engine_version IS NOT NULL AND btrim(scanner_engine_version) <> ''
                    AND scanned_file_sha256 IS NOT NULL AND scanned_file_sha256 ~ '^[0-9a-f]{64}$'
                    AND scanned_file_sha256 = lower(sha256_hash)
                    AND scan_report_correlation_id IS NOT NULL AND btrim(scan_report_correlation_id) <> ''
                    AND security_scanned_at_utc IS NOT NULL
                )
            );
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS idx_evidence_versions_superseded_by
    ON public.evidence_versions (superseded_by_version_id)
    WHERE superseded_by_version_id IS NOT NULL;

-- Append-only durable scan event ledger (non-CAP security audit trail)
CREATE TABLE IF NOT EXISTS public.evidence_security_scan_events (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    evidence_version_id UUID NOT NULL REFERENCES public.evidence_versions(id) ON DELETE RESTRICT,
    scanner_identity VARCHAR(150) NOT NULL,
    scanner_name VARCHAR(100) NOT NULL,
    scanner_engine_version VARCHAR(50) NOT NULL,
    scanner_definition_version VARCHAR(100) NULL,
    scanned_at_utc TIMESTAMPTZ NOT NULL,
    result_received_at_utc TIMESTAMPTZ NOT NULL,
    scanned_file_sha256 CHAR(64) NOT NULL,
    scan_result VARCHAR(50) NOT NULL,
    scan_report_correlation_id VARCHAR(120) NOT NULL,
    scanner_notes TEXT NULL,
    recorded_by_db_role VARCHAR(100) NOT NULL DEFAULT session_user,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    CONSTRAINT uq_ev_scan_events_scanner_correlation UNIQUE (scanner_identity, scan_report_correlation_id),
    CONSTRAINT chk_ev_scan_events_result CHECK (scan_result IN ('Passed', 'Failed', 'Quarantined')),
    CONSTRAINT chk_ev_scan_events_identity_nonblank CHECK (btrim(scanner_identity) <> '' AND btrim(scanner_name) <> '' AND btrim(scanner_engine_version) <> ''),
    CONSTRAINT chk_ev_scan_events_corr_nonblank CHECK (btrim(scan_report_correlation_id) <> ''),
    CONSTRAINT chk_ev_scan_events_sha256_hex CHECK (scanned_file_sha256 ~ '^[0-9a-f]{64}$')
);

ALTER TABLE public.evidence_security_scan_events ALTER COLUMN scanned_at_utc DROP DEFAULT;
DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_security_scan_events' AND column_name = 'result_received_at_utc'
    ) THEN
        ALTER TABLE public.evidence_security_scan_events ADD COLUMN result_received_at_utc TIMESTAMPTZ NULL;
    END IF;

    IF EXISTS (SELECT 1 FROM public.evidence_security_scan_events WHERE result_received_at_utc IS NULL) THEN
        RAISE EXCEPTION 'PRE_NOT_NULL_VIOLATION: public.evidence_security_scan_events contains NULL result_received_at_utc rows.';
    END IF;

    ALTER TABLE public.evidence_security_scan_events ALTER COLUMN result_received_at_utc DROP DEFAULT;
    ALTER TABLE public.evidence_security_scan_events ALTER COLUMN result_received_at_utc SET NOT NULL;
END $$;

-- Authoritative DB ingestion ordering (created_at_utc DESC, id DESC) rather than scanner-reported clock
DROP INDEX IF EXISTS public.idx_ev_scan_events_version_time;
CREATE INDEX idx_ev_scan_events_version_time
    ON public.evidence_security_scan_events (evidence_version_id, created_at_utc DESC, id DESC);

-- =============================================================================
-- 3. EVIDENCE REQUIREMENT MAPPINGS — OPTION B & FAIL-CLOSED DEFAULTS
-- =============================================================================

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_requirement_mappings' AND column_name = 'mapping_operational_status') THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD COLUMN mapping_operational_status VARCHAR(50) NOT NULL DEFAULT 'PendingScan';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_requirement_mappings' AND column_name = 'status_reason') THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD COLUMN status_reason VARCHAR(500) NULL;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_requirement_mappings' AND column_name = 'is_active') THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD COLUMN is_active BOOLEAN NOT NULL DEFAULT FALSE;
    END IF;
END $$;

ALTER TABLE public.evidence_requirement_mappings ALTER COLUMN sufficiency_status SET DEFAULT 'NotEvaluated';
ALTER TABLE public.evidence_requirement_mappings ALTER COLUMN mapping_operational_status SET DEFAULT 'PendingScan';
ALTER TABLE public.evidence_requirement_mappings ALTER COLUMN is_active SET DEFAULT FALSE;

-- Backfill pre-existing mappings tied to non-Passed OR non-Active versions into Option B safe inactive state
UPDATE public.evidence_requirement_mappings m
SET is_active = FALSE,
    mapping_operational_status = CASE
        WHEN ev.file_security_scan_status IN ('Failed', 'Quarantined') THEN 'RevokedByRemediation'
        WHEN ev.lifecycle_status = 'Revoked' THEN 'RevokedByRemediation'
        WHEN ev.lifecycle_status = 'Superseded' THEN 'SupersededByRevision'
        ELSE 'PendingScan'
    END,
    status_reason = COALESCE(m.status_reason, 'Initialized during V14.1 migration awaiting authoritative security scan.')
FROM public.evidence_versions ev
WHERE m.evidence_version_id = ev.id
  AND (
      ev.file_security_scan_status IS DISTINCT FROM 'Passed'
      OR ev.lifecycle_status IS DISTINCT FROM 'Active'
  )
  AND (
      m.is_active IS DISTINCT FROM FALSE
      OR m.mapping_operational_status = 'Active'
  );

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_requirement_mappings'::regclass AND conname = 'chk_evidence_req_mappings_op_status') THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD CONSTRAINT chk_evidence_req_mappings_op_status
            CHECK (mapping_operational_status IN (
                'PendingScan', 'Active', 'Deactivated', 'Superseded', 'SupersededByRevision', 'Revoked', 'RevokedByRemediation'
            ));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_requirement_mappings'::regclass AND conname = 'chk_evidence_req_mappings_sufficiency_status') THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD CONSTRAINT chk_evidence_req_mappings_sufficiency_status
            CHECK (sufficiency_status IN ('NotEvaluated', 'Sufficient', 'PartiallySufficient', 'Insufficient'));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_requirement_mappings'::regclass AND conname = 'chk_evidence_req_mappings_active_consistency') THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD CONSTRAINT chk_evidence_req_mappings_active_consistency
            CHECK (
                (mapping_operational_status = 'Active' AND is_active = TRUE)
                OR
                (mapping_operational_status IN (
                    'PendingScan', 'Deactivated', 'Superseded', 'SupersededByRevision', 'Revoked', 'RevokedByRemediation'
                ) AND is_active = FALSE)
            );
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS idx_erm_version_operational_status
    ON public.evidence_requirement_mappings (evidence_version_id, mapping_operational_status, is_active);

-- =============================================================================
-- 4. STANDARDS IMMUTABILITY & AUDIT SCOPE INTEGRITY (P0-4, P0-5, NON-CAP)
-- =============================================================================

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.iso_requirements'::regclass AND conname = 'uq_iso_requirements_id_code') THEN
        ALTER TABLE public.iso_requirements
            ADD CONSTRAINT uq_iso_requirements_id_code UNIQUE (id, requirement_code);
    END IF;
END $$;

CREATE TABLE IF NOT EXISTS public.audit_scope_classifications (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT ON UPDATE NO ACTION,
    iso_requirement_id UUID NOT NULL,
    requirement_code VARCHAR(50) NOT NULL,
    applicability_status VARCHAR(50) NOT NULL DEFAULT 'NotClassified',
    non_applicability_justification TEXT NULL,
    classified_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    classified_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    CONSTRAINT uq_audit_scope_classification UNIQUE (audit_id, iso_requirement_id),
    CONSTRAINT uq_audit_scope_classification_code UNIQUE (audit_id, requirement_code),
    CONSTRAINT chk_audit_scope_applicability_status CHECK (applicability_status IN ('Applicable', 'NotApplicable', 'NotClassified')),
    CONSTRAINT chk_audit_scope_justification_required CHECK (
        (applicability_status = 'NotApplicable' AND non_applicability_justification IS NOT NULL AND btrim(non_applicability_justification) <> '')
        OR (applicability_status <> 'NotApplicable')
    ),
    CONSTRAINT fk_audit_scope_class_req_composite
        FOREIGN KEY (iso_requirement_id, requirement_code)
        REFERENCES public.iso_requirements(id, requirement_code)
        ON UPDATE RESTRICT
        ON DELETE RESTRICT
);

-- If fk_audit_scope_class_req_composite existed from an earlier draft with ON UPDATE CASCADE, replace with ON UPDATE RESTRICT
DO $$
DECLARE
    v_updtype CHAR(1);
    v_deltype CHAR(1);
BEGIN
    SELECT c.confupdtype, c.confdeltype
    INTO v_updtype, v_deltype
    FROM pg_constraint c
    WHERE c.conrelid = 'public.audit_scope_classifications'::regclass
      AND c.conname = 'fk_audit_scope_class_req_composite';

    IF v_updtype IS DISTINCT FROM 'r' OR v_deltype IS DISTINCT FROM 'r' THEN
        IF v_updtype IS NOT NULL THEN
            ALTER TABLE public.audit_scope_classifications
                DROP CONSTRAINT fk_audit_scope_class_req_composite;
        END IF;
        ALTER TABLE public.audit_scope_classifications
            ADD CONSTRAINT fk_audit_scope_class_req_composite
            FOREIGN KEY (iso_requirement_id, requirement_code)
            REFERENCES public.iso_requirements(id, requirement_code)
            ON UPDATE RESTRICT
            ON DELETE RESTRICT;
    END IF;
END $$;

CREATE TABLE IF NOT EXISTS public.audit_scope_exemptions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT ON UPDATE NO ACTION,
    decree_reference VARCHAR(200) NOT NULL,
    justification TEXT NOT NULL,
    authorized_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    authorized_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    CONSTRAINT uq_audit_scope_exemption_audit UNIQUE (audit_id),
    CONSTRAINT chk_audit_scope_exemption_decree CHECK (length(btrim(decree_reference)) >= 3),
    CONSTRAINT chk_audit_scope_exemption_justification CHECK (length(btrim(justification)) >= 10)
);

CREATE TABLE IF NOT EXISTS public.catalog_ratifications (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    iso_standard_id UUID NOT NULL REFERENCES public.iso_standards(id) ON DELETE RESTRICT,
    ratification_status VARCHAR(50) NOT NULL DEFAULT 'PendingRatification',
    ratification_decree_ref VARCHAR(200) NOT NULL,
    catalog_sha256_fingerprint CHAR(64) NOT NULL,
    ratified_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    ratified_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    revoked_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    revoked_at_utc TIMESTAMPTZ NULL,
    revocation_reason VARCHAR(500) NULL,
    CONSTRAINT uq_catalog_ratification_standard UNIQUE (iso_standard_id),
    CONSTRAINT chk_catalog_ratification_status CHECK (ratification_status IN ('PendingRatification', 'Ratified', 'Revoked')),
    CONSTRAINT chk_catalog_ratification_ratified_provenance CHECK (
        ratification_status <> 'Ratified'
        OR (
            length(btrim(COALESCE(ratification_decree_ref, ''))) >= 3
            AND upper(btrim(ratification_decree_ref)) NOT IN ('PENDING', 'TBD', 'N/A', 'NONE')
            AND catalog_sha256_fingerprint ~ '^[0-9a-fA-F]{64}$'
        )
    ),
    CONSTRAINT chk_catalog_ratification_revoked_metadata CHECK (
        (ratification_status = 'Revoked'
         AND revoked_by_user_id IS NOT NULL
         AND revoked_at_utc IS NOT NULL
         AND length(btrim(COALESCE(revocation_reason, ''))) >= 5)
        OR
        (ratification_status <> 'Revoked'
         AND revoked_by_user_id IS NULL
         AND revoked_at_utc IS NULL
         AND revocation_reason IS NULL)
    )
);

-- Enforce fail-closed defaults on scope/ratification tables even during idempotent re-run
ALTER TABLE public.audit_scope_classifications ALTER COLUMN applicability_status SET DEFAULT 'NotClassified';
ALTER TABLE public.catalog_ratifications ALTER COLUMN ratification_status SET DEFAULT 'PendingRatification';

-- Verify complete global inbound FK count = 7 after V14.1 scope table creation
DO $$
DECLARE
    v_audits_oid OID;
    v_global_fk_count INTEGER;
    v_non_restrict_count INTEGER;
    v_composite_count INTEGER;
BEGIN
    v_audits_oid := 'public.audits'::regclass;

    SELECT count(*),
           count(*) FILTER (WHERE c.confdeltype IS DISTINCT FROM 'r' OR c.convalidated IS NOT TRUE),
           count(*) FILTER (WHERE array_length(c.conkey, 1) IS DISTINCT FROM 1 OR array_length(c.confkey, 1) IS DISTINCT FROM 1)
    INTO v_global_fk_count, v_non_restrict_count, v_composite_count
    FROM pg_constraint c
    WHERE c.confrelid = v_audits_oid
      AND c.contype = 'f';

    IF v_global_fk_count <> 7 OR v_non_restrict_count <> 0 OR v_composite_count <> 0 THEN
        RAISE EXCEPTION 'AUDIT_POST_DDL_FK_ASSERTION_FAILED: count=%, non_restrict=%, composite=%. Expected (7, 0, 0).',
            v_global_fk_count, v_non_restrict_count, v_composite_count;
    END IF;
END $$;

-- =============================================================================
-- 5. TRIGGER FUNCTIONS & ORDERED ENFORCEMENT (P0-3, P0-4, P0-5, P0-6, P1-7..10)
-- =============================================================================

-- 5.1 Security Scan Provenance Gate & Quarantine Auto-Revocation
--     (trg_a_ runs alphabetically BEFORE trg_b_ on BEFORE INSERT OR UPDATE)
CREATE OR REPLACE FUNCTION public.fn_enforce_version_quarantine_revocation()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = pg_catalog, public
AS $fn$
DECLARE
    v_is_scanner_authority BOOLEAN;
    v_in_authoritative_proc BOOLEAN;
    v_scan_fields_changed BOOLEAN := FALSE;
BEGIN
    v_is_scanner_authority := (
        session_user = 'postgres'
        OR (
            pg_has_role(session_user, 'zu_iso_scanner_service', 'MEMBER')
            AND session_user NOT IN ('zu_iso_test_user', 'zu_iso_user')
            AND NOT (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_test_user') AND pg_has_role(session_user, 'zu_iso_test_user', 'MEMBER'))
            AND NOT (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user') AND pg_has_role(session_user, 'zu_iso_user', 'MEMBER'))
        )
    );
    v_in_authoritative_proc := (
        current_setting('zu.authoritative_scan_proc_active', true) = 'on'
    );

    IF TG_OP = 'INSERT' THEN
        -- Enforce zero false-success on upload: every newly inserted version starts PendingScan / Active
        IF NEW.file_security_scan_status = 'Passed' THEN
            RAISE EXCEPTION 'EVIDENCE_DIRECT_SCAN_ATTESTATION_FORBIDDEN: New evidence versions cannot be inserted directly with scan status Passed.';
        END IF;

        IF NOT (v_is_scanner_authority AND (v_in_authoritative_proc OR session_user = 'postgres')) THEN
            IF NEW.file_security_scan_status IS DISTINCT FROM 'PendingScan' THEN
                RAISE EXCEPTION 'EVIDENCE_SCANNER_ROLE_REQUIRED: Caller "%" cannot insert pre-failed/quarantined or non-PendingScan scan results outside authoritative scanner boundary.', session_user;
            END IF;
            IF NEW.lifecycle_status IS DISTINCT FROM 'Active' OR NEW.superseded_by_version_id IS NOT NULL THEN
                RAISE EXCEPTION 'EVIDENCE_INVALID_INITIAL_LIFECYCLE: Ordinary application role "%" must insert PendingScan evidence versions strictly as Active without supersession (got lifecycle_status=%).',
                    session_user, NEW.lifecycle_status;
            END IF;
        END IF;

        IF NEW.file_security_scan_status IN ('Failed', 'Quarantined') THEN
            IF NOT (v_is_scanner_authority AND (v_in_authoritative_proc OR session_user = 'postgres')) THEN
                RAISE EXCEPTION 'EVIDENCE_SCANNER_ROLE_REQUIRED: Caller "%" cannot insert pre-failed/quarantined scan results outside authoritative scanner boundary.', session_user;
            END IF;
            NEW.scanned_file_sha256 := lower(btrim(COALESCE(NEW.scanned_file_sha256, '')));
            IF btrim(COALESCE(NEW.scanner_identity, '')) = ''
               OR btrim(COALESCE(NEW.scanner_name, '')) = ''
               OR btrim(COALESCE(NEW.scanner_engine_version, '')) = ''
               OR btrim(COALESCE(NEW.scan_report_correlation_id, '')) = ''
               OR NEW.security_scanned_at_utc IS NULL
               OR NEW.scanned_file_sha256 !~ '^[0-9a-f]{64}$'
               OR NEW.scanned_file_sha256 IS DISTINCT FROM lower(NEW.sha256_hash) THEN
                RAISE EXCEPTION 'EVIDENCE_SCANNER_PROVENANCE_INVALID: Complete scan provenance matching stored sha256_hash is required.';
            END IF;
            NEW.lifecycle_status := 'Revoked';
            NEW.superseded_by_version_id := NULL;
        ELSIF NEW.file_security_scan_status = 'PendingScan' THEN
            IF NEW.lifecycle_status IS DISTINCT FROM 'Active' OR NEW.superseded_by_version_id IS NOT NULL THEN
                RAISE EXCEPTION 'EVIDENCE_INVALID_INITIAL_LIFECYCLE: New PendingScan evidence version must start with lifecycle_status = Active and superseded_by_version_id IS NULL (got lifecycle_status=%).',
                    NEW.lifecycle_status;
            END IF;
            -- PendingScan upload must start clean without forged security scan provenance
            -- Note: technical validation_scanned_at_utc IS permitted during UploadVersionAsync
            IF NEW.scanner_identity IS NOT NULL
               OR NEW.scanner_name IS NOT NULL
               OR NEW.scanner_engine_version IS NOT NULL
               OR NEW.scanner_definition_version IS NOT NULL
               OR NEW.scanned_file_sha256 IS NOT NULL
               OR NEW.scan_report_correlation_id IS NOT NULL
               OR NEW.security_scanned_at_utc IS NOT NULL THEN
                RAISE EXCEPTION 'EVIDENCE_SCANNER_PROVENANCE_INVALID: PendingScan version upload must not pre-populate security scan provenance.';
            END IF;
        ELSE
            RAISE EXCEPTION 'EVIDENCE_INVALID_SCAN_STATUS: Invalid initial file_security_scan_status "%".', NEW.file_security_scan_status;
        END IF;

        RETURN NEW;
    END IF;

    -- TG_OP = 'UPDATE'
    v_scan_fields_changed := (
        NEW.file_security_scan_status IS DISTINCT FROM OLD.file_security_scan_status
        OR NEW.scanner_identity IS DISTINCT FROM OLD.scanner_identity
        OR NEW.scanner_name IS DISTINCT FROM OLD.scanner_name
        OR NEW.scanner_engine_version IS DISTINCT FROM OLD.scanner_engine_version
        OR NEW.scanner_definition_version IS DISTINCT FROM OLD.scanner_definition_version
        OR NEW.scanned_file_sha256 IS DISTINCT FROM OLD.scanned_file_sha256
        OR NEW.scan_report_correlation_id IS DISTINCT FROM OLD.scan_report_correlation_id
        OR NEW.security_scanned_at_utc IS DISTINCT FROM OLD.security_scanned_at_utc
    );

    IF v_scan_fields_changed THEN
        IF NOT (v_is_scanner_authority AND (v_in_authoritative_proc OR session_user = 'postgres')) THEN
            RAISE EXCEPTION 'EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED: Caller "%" must execute scan updates through fn_record_authoritative_security_scan.',
                session_user;
        END IF;

        IF OLD.lifecycle_status IN ('Superseded', 'Revoked') THEN
            RAISE EXCEPTION 'EVIDENCE_IMMUTABLE_VERSION_STATE_MODIFICATION: Cannot alter scan outcome or provenance of terminal lifecycle version (%).',
                OLD.lifecycle_status;
        END IF;

        IF OLD.file_security_scan_status IN ('Failed', 'Quarantined')
           AND NEW.file_security_scan_status IN ('Passed', 'PendingScan') THEN
            RAISE EXCEPTION 'EVIDENCE_IMMUTABLE_VERSION_STATE_MODIFICATION: Failed/Quarantined security scan cannot revert to %.',
                NEW.file_security_scan_status;
        END IF;

        IF NEW.file_security_scan_status IN ('Passed', 'Failed', 'Quarantined') THEN
            NEW.scanned_file_sha256 := lower(btrim(COALESCE(NEW.scanned_file_sha256, '')));
            IF btrim(COALESCE(NEW.scanner_identity, '')) = ''
               OR btrim(COALESCE(NEW.scanner_name, '')) = ''
               OR btrim(COALESCE(NEW.scanner_engine_version, '')) = ''
               OR btrim(COALESCE(NEW.scan_report_correlation_id, '')) = ''
               OR NEW.security_scanned_at_utc IS NULL THEN
                RAISE EXCEPTION 'EVIDENCE_SCANNER_PROVENANCE_INVALID: Authoritative scan update requires scanner_identity, scanner_name, scanner_engine_version, scan_report_correlation_id, and security_scanned_at_utc.';
            END IF;

            IF NEW.scanned_file_sha256 !~ '^[0-9a-f]{64}$'
               OR NEW.scanned_file_sha256 IS DISTINCT FROM lower(NEW.sha256_hash) THEN
                RAISE EXCEPTION 'EVIDENCE_SCANNER_HASH_MISMATCH: Scanned file SHA-256 (%) does not match version hash (%).',
                    NEW.scanned_file_sha256, lower(NEW.sha256_hash);
            END IF;
        END IF;
    END IF;

    IF NEW.file_security_scan_status IN ('Failed', 'Quarantined') AND NEW.lifecycle_status = 'Active' THEN
        NEW.lifecycle_status := 'Revoked';
        NEW.superseded_by_version_id := NULL;
    END IF;

    RETURN NEW;
END;
$fn$;

DROP TRIGGER IF EXISTS trg_enforce_version_quarantine_revocation ON public.evidence_versions;
DROP TRIGGER IF EXISTS trg_a_enforce_version_quarantine_revocation ON public.evidence_versions;
CREATE TRIGGER trg_a_enforce_version_quarantine_revocation
    BEFORE INSERT OR UPDATE ON public.evidence_versions
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_enforce_version_quarantine_revocation();

-- 5.2 Evidence Version Supersession & Immutability (trg_b_ runs AFTER trg_a_)
CREATE OR REPLACE FUNCTION public.fn_enforce_evidence_version_supersession()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = pg_catalog, public
AS $fn$
DECLARE
    v_target_doc_id UUID;
    v_target_audit_id UUID;
    v_target_lifecycle VARCHAR(50);
    v_target_scan_status VARCHAR(50);
    v_target_superseded_by UUID;
    v_cycle_detected BOOLEAN := FALSE;
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.file_security_scan_status NOT IN ('Failed', 'Quarantined')
           AND NEW.lifecycle_status IS DISTINCT FROM 'Active' THEN
            RAISE EXCEPTION 'EVIDENCE_INVALID_INITIAL_LIFECYCLE: New PendingScan/non-quarantined evidence version must start Active.';
        END IF;
        IF NEW.superseded_by_version_id IS NOT NULL THEN
            RAISE EXCEPTION 'EVIDENCE_INVALID_INITIAL_SUPERSESSION: New evidence version cannot be created already superseded.';
        END IF;
    END IF;

    IF TG_OP = 'UPDATE' THEN
        IF OLD.id IS DISTINCT FROM NEW.id
           OR OLD.sha256_hash IS DISTINCT FROM NEW.sha256_hash
           OR OLD.storage_path IS DISTINCT FROM NEW.storage_path
           OR OLD.file_size_bytes IS DISTINCT FROM NEW.file_size_bytes
           OR OLD.mime_type IS DISTINCT FROM NEW.mime_type
           OR OLD.evidence_document_id IS DISTINCT FROM NEW.evidence_document_id
           OR OLD.version_number IS DISTINCT FROM NEW.version_number
           OR OLD.audit_id IS DISTINCT FROM NEW.audit_id
           OR OLD.uploaded_by_user_id IS DISTINCT FROM NEW.uploaded_by_user_id
           OR OLD.uploaded_at_utc IS DISTINCT FROM NEW.uploaded_at_utc THEN
            RAISE EXCEPTION 'EVIDENCE_IMMUTABLE_VERSION_STATE_MODIFICATION: Immutable evidence version attributes cannot be modified.';
        END IF;

        IF OLD.lifecycle_status IN ('Superseded', 'Revoked') THEN
            IF NEW.lifecycle_status IS DISTINCT FROM OLD.lifecycle_status
               OR NEW.superseded_by_version_id IS DISTINCT FROM OLD.superseded_by_version_id THEN
                RAISE EXCEPTION 'EVIDENCE_VERSION_ALREADY_SUPERSEDED_OR_REVOKED: Terminal lifecycle status (%) cannot be reactivated or modified.',
                    OLD.lifecycle_status;
            END IF;
        END IF;
    END IF;

    IF NEW.superseded_by_version_id IS NOT NULL THEN
        IF NEW.superseded_by_version_id = NEW.id THEN
            RAISE EXCEPTION 'EVIDENCE_SELF_SUPERSESSION_FORBIDDEN: An evidence version cannot supersede itself.';
        END IF;

        SELECT evidence_document_id, audit_id, lifecycle_status, file_security_scan_status, superseded_by_version_id
        INTO v_target_doc_id, v_target_audit_id, v_target_lifecycle, v_target_scan_status, v_target_superseded_by
        FROM public.evidence_versions
        WHERE id = NEW.superseded_by_version_id
        FOR UPDATE;

        IF NOT FOUND THEN
            RAISE EXCEPTION 'EVIDENCE_VERSION_NOT_FOUND: Replacement version % does not exist.', NEW.superseded_by_version_id;
        END IF;

        IF v_target_doc_id IS DISTINCT FROM NEW.evidence_document_id THEN
            RAISE EXCEPTION 'EVIDENCE_SUPERSESSION_CROSS_DOCUMENT_FORBIDDEN: Cannot supersede across different evidence documents.';
        END IF;

        IF v_target_audit_id IS DISTINCT FROM NEW.audit_id THEN
            RAISE EXCEPTION 'EVIDENCE_SUPERSESSION_CROSS_AUDIT_FORBIDDEN: Cannot supersede across different audits.';
        END IF;

        IF v_target_lifecycle IS DISTINCT FROM 'Active' OR v_target_superseded_by IS NOT NULL THEN
            RAISE EXCEPTION 'EVIDENCE_SUPERSESSION_TARGET_NOT_ACTIVE: Replacement version % must be Active and not superseded.', NEW.superseded_by_version_id;
        END IF;

        IF v_target_scan_status IN ('Failed', 'Quarantined') THEN
            RAISE EXCEPTION 'EVIDENCE_SUPERSESSION_TARGET_INSECURE: Replacement version % failed security scanning (%).',
                NEW.superseded_by_version_id, v_target_scan_status;
        END IF;

        WITH RECURSIVE chain AS (
            SELECT id, superseded_by_version_id, ARRAY[NEW.id, id] AS visited_path, (id = NEW.id) AS is_cycle
            FROM public.evidence_versions
            WHERE id = NEW.superseded_by_version_id
            UNION ALL
            SELECT ev.id, ev.superseded_by_version_id, c.visited_path || ev.id, (ev.id = ANY(c.visited_path))
            FROM public.evidence_versions ev
            JOIN chain c ON ev.id = c.superseded_by_version_id
            WHERE NOT c.is_cycle
        )
        SELECT EXISTS (SELECT 1 FROM chain WHERE is_cycle) INTO v_cycle_detected;

        IF v_cycle_detected THEN
            RAISE EXCEPTION 'EVIDENCE_SUPERSESSION_CYCLE_DETECTED: Supersession chain contains a cycle.';
        END IF;
    END IF;

    RETURN NEW;
END;
$fn$;

DROP TRIGGER IF EXISTS trg_enforce_evidence_version_supersession ON public.evidence_versions;
DROP TRIGGER IF EXISTS trg_b_enforce_evidence_version_supersession ON public.evidence_versions;
CREATE TRIGGER trg_b_enforce_evidence_version_supersession
    BEFORE INSERT OR UPDATE ON public.evidence_versions
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_enforce_evidence_version_supersession();

-- 5.3 Scan Events Ledger Append-Only & Hash Consistency Trigger
CREATE OR REPLACE FUNCTION public.fn_enforce_scan_event_ledger()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = pg_catalog, public
AS $fn$
DECLARE
    v_version_sha256 CHAR(64);
BEGIN
    IF TG_OP IN ('UPDATE', 'DELETE') THEN
        RAISE EXCEPTION 'EVIDENCE_SCAN_EVENT_IMMUTABLE: security scan event ledger records are append-only and cannot be modified or deleted.';
    END IF;

    IF session_user IS DISTINCT FROM 'postgres' AND NOT pg_has_role(session_user, 'zu_iso_scanner_service', 'MEMBER') THEN
        RAISE EXCEPTION 'EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED: Session role "%" cannot record authoritative scan events.', session_user;
    END IF;

    IF current_setting('zu.authoritative_scan_proc_active', true) IS DISTINCT FROM 'on' AND session_user IS DISTINCT FROM 'postgres' THEN
        RAISE EXCEPTION 'EVIDENCE_SCANNER_PATH_VIOLATION: Scan events must be written via fn_record_authoritative_security_scan.';
    END IF;

    IF NEW.scanned_at_utc IS NULL OR NEW.result_received_at_utc IS NULL THEN
        RAISE EXCEPTION 'EVIDENCE_SCANNER_PROVENANCE_INVALID: Scan event requires non-null scanned_at_utc and result_received_at_utc timestamps.';
    END IF;

    NEW.scanned_file_sha256 := lower(btrim(COALESCE(NEW.scanned_file_sha256, '')));
    NEW.recorded_by_db_role := session_user;
    -- Preserve authoritative database event-ingestion clock regardless of caller payload
    NEW.created_at_utc := clock_timestamp();

    SELECT lower(sha256_hash)
    INTO v_version_sha256
    FROM public.evidence_versions
    WHERE id = NEW.evidence_version_id
    FOR SHARE;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'EVIDENCE_VERSION_NOT_FOUND: Evidence version % does not exist.', NEW.evidence_version_id;
    END IF;

    IF NEW.scanned_file_sha256 IS DISTINCT FROM v_version_sha256 THEN
        RAISE EXCEPTION 'EVIDENCE_SCANNER_HASH_MISMATCH: Scan event SHA-256 (%) does not match stored evidence version SHA-256 (%).',
            NEW.scanned_file_sha256, v_version_sha256;
    END IF;

    RETURN NEW;
END;
$fn$;

DROP TRIGGER IF EXISTS trg_enforce_scan_event_ledger ON public.evidence_security_scan_events;
CREATE TRIGGER trg_enforce_scan_event_ledger
    BEFORE INSERT OR UPDATE OR DELETE ON public.evidence_security_scan_events
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_enforce_scan_event_ledger();

-- 5.4 Authoritative Security Scan Recorded via Hardened SECURITY DEFINER Procedure (P0-3 & P0-6)
DROP FUNCTION IF EXISTS public.fn_record_authoritative_security_scan(UUID, VARCHAR, VARCHAR, VARCHAR, VARCHAR, VARCHAR, CHAR, VARCHAR, TIMESTAMPTZ, TEXT);
CREATE OR REPLACE FUNCTION public.fn_record_authoritative_security_scan(
    p_evidence_version_id UUID,
    p_scan_status VARCHAR(50),
    p_scanner_identity VARCHAR(150),
    p_scanner_name VARCHAR(100),
    p_scanner_engine_version VARCHAR(50),
    p_scanner_definition_version VARCHAR(100),
    p_expected_file_sha256 CHAR(64),
    p_scan_report_correlation_id VARCHAR(120),
    p_scanned_at_utc TIMESTAMPTZ,
    p_result_received_at_utc TIMESTAMPTZ,
    p_notes TEXT DEFAULT NULL
)
RETURNS TABLE (
    version_id UUID,
    resulting_scan_status VARCHAR(50),
    resulting_lifecycle_status VARCHAR(50),
    promoted_mapping_count INTEGER,
    revoked_mapping_count INTEGER,
    scanner_reported_at_utc TIMESTAMPTZ,
    result_received_at_utc TIMESTAMPTZ,
    event_ingested_at_utc TIMESTAMPTZ
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, public
AS $fn$
DECLARE
    v_ev_row public.evidence_versions%ROWTYPE;
    v_norm_sha256 CHAR(64);
    v_norm_identity VARCHAR(150);
    v_norm_name VARCHAR(100);
    v_norm_engine VARCHAR(50);
    v_norm_def VARCHAR(100);
    v_norm_corr VARCHAR(120);
    v_scan_ts TIMESTAMPTZ;
    v_received_ts TIMESTAMPTZ;
    v_ingested_ts TIMESTAMPTZ;
    v_bound_role NAME;
    v_promoted INTEGER := 0;
    v_revoked INTEGER := 0;
BEGIN
    IF session_user IS DISTINCT FROM 'postgres' AND (
        NOT pg_has_role(session_user, 'zu_iso_scanner_service', 'MEMBER')
        OR session_user IN ('zu_iso_test_user', 'zu_iso_user')
        OR (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_test_user') AND pg_has_role(session_user, 'zu_iso_test_user', 'MEMBER'))
        OR (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user') AND pg_has_role(session_user, 'zu_iso_user', 'MEMBER'))
    ) THEN
        RAISE EXCEPTION 'EVIDENCE_SCANNER_AUTHORIZATION_REQUIRED: Session role "%" is not permitted to record authoritative security scans.', session_user;
    END IF;

    IF p_scan_status NOT IN ('Passed', 'Failed', 'Quarantined') THEN
        RAISE EXCEPTION 'EVIDENCE_INVALID_SCAN_STATUS: Invalid scan status "%".', p_scan_status;
    END IF;

    IF p_scanned_at_utc IS NULL THEN
        RAISE EXCEPTION 'EVIDENCE_SCANNER_PROVENANCE_INVALID: Scanner-reported scanned_at_utc timestamp is required and cannot default to database clock.';
    END IF;

    IF p_result_received_at_utc IS NULL THEN
        RAISE EXCEPTION 'EVIDENCE_SCANNER_PROVENANCE_INVALID: Application result_received_at_utc timestamp is required and cannot be NULL.';
    END IF;

    v_norm_sha256 := lower(btrim(COALESCE(p_expected_file_sha256, '')));
    IF v_norm_sha256 !~ '^[0-9a-f]{64}$' THEN
        RAISE EXCEPTION 'EVIDENCE_SCANNER_PROVENANCE_INVALID: Expected SHA-256 must be 64 hexadecimal characters.';
    END IF;

    v_norm_identity := btrim(COALESCE(p_scanner_identity, ''));
    v_norm_name := btrim(COALESCE(p_scanner_name, ''));
    v_norm_engine := btrim(COALESCE(p_scanner_engine_version, ''));
    v_norm_def := NULLIF(btrim(COALESCE(p_scanner_definition_version, '')), '');
    v_norm_corr := btrim(COALESCE(p_scan_report_correlation_id, ''));
    v_scan_ts := p_scanned_at_utc;
    v_received_ts := p_result_received_at_utc;

    IF v_norm_identity = '' OR v_norm_name = '' OR v_norm_engine = '' OR v_norm_corr = '' THEN
        RAISE EXCEPTION 'EVIDENCE_SCANNER_PROVENANCE_INVALID: Scanner identity, engine name/version, and correlation ID are required.';
    END IF;

    -- Prevent arbitrary scanner_identity spoofing via DBA-registered binding table
    SELECT t.bound_db_role
    INTO v_bound_role
    FROM public.trusted_security_scanner_identities t
    WHERE t.scanner_identity = v_norm_identity
      AND t.approved_scanner_name = v_norm_name
      AND t.is_active IS TRUE;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'EVIDENCE_SCANNER_IDENTITY_UNTRUSTED: Scanner identity "%" with provider "%" is not an active approved scanner registration.',
            v_norm_identity, v_norm_name;
    END IF;

    IF session_user IS DISTINCT FROM 'postgres'
       AND session_user IS DISTINCT FROM v_bound_role
       AND NOT pg_has_role(session_user, v_bound_role, 'MEMBER') THEN
        RAISE EXCEPTION 'EVIDENCE_SCANNER_ROLE_MISMATCH: Session role "%" is not bound to trusted scanner identity "%".',
            session_user, v_norm_identity;
    END IF;

    IF v_bound_role IN ('zu_iso_test_user', 'zu_iso_user', 'postgres', 'PUBLIC')
       OR (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_test_user') AND pg_has_role(v_bound_role, 'zu_iso_test_user', 'MEMBER'))
       OR (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user') AND pg_has_role(v_bound_role, 'zu_iso_user', 'MEMBER')) THEN
        RAISE EXCEPTION 'EVIDENCE_SCANNER_ROLE_MISMATCH: Bound role "%" overlaps an ordinary application or prohibited role.', v_bound_role;
    END IF;

    SELECT *
    INTO v_ev_row
    FROM public.evidence_versions
    WHERE id = p_evidence_version_id
    FOR UPDATE;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'EVIDENCE_VERSION_NOT_FOUND: Evidence version % not found.', p_evidence_version_id;
    END IF;

    IF v_ev_row.lifecycle_status IS DISTINCT FROM 'Active' THEN
        RAISE EXCEPTION 'EVIDENCE_IMMUTABLE_VERSION_STATE_MODIFICATION: Cannot record scan on non-Active version (%).', v_ev_row.lifecycle_status;
    END IF;

    IF v_norm_sha256 IS DISTINCT FROM lower(v_ev_row.sha256_hash) THEN
        RAISE EXCEPTION 'EVIDENCE_SCANNER_HASH_MISMATCH: Expected SHA-256 (%) does not match version SHA-256 (%).',
            v_norm_sha256, lower(v_ev_row.sha256_hash);
    END IF;

    PERFORM set_config('zu.authoritative_scan_proc_active', 'on', true);

    INSERT INTO public.evidence_security_scan_events (
        evidence_version_id,
        scanner_identity,
        scanner_name,
        scanner_engine_version,
        scanner_definition_version,
        scanned_at_utc,
        result_received_at_utc,
        scanned_file_sha256,
        scan_result,
        scan_report_correlation_id,
        scanner_notes,
        recorded_by_db_role
    ) VALUES (
        p_evidence_version_id,
        v_norm_identity,
        v_norm_name,
        v_norm_engine,
        v_norm_def,
        v_scan_ts,
        v_received_ts,
        v_norm_sha256,
        p_scan_status,
        v_norm_corr,
        p_notes,
        session_user
    )
    RETURNING created_at_utc INTO v_ingested_ts;

    UPDATE public.evidence_versions
    SET file_security_scan_status = p_scan_status,
        scanner_identity = v_norm_identity,
        scanner_name = v_norm_name,
        scanner_engine_version = v_norm_engine,
        scanner_definition_version = v_norm_def,
        scanned_file_sha256 = v_norm_sha256,
        scan_report_correlation_id = v_norm_corr,
        security_scanned_at_utc = v_scan_ts
    WHERE id = p_evidence_version_id;

    PERFORM set_config('zu.authoritative_scan_proc_active', 'off', true);

    IF p_scan_status = 'Passed' THEN
        UPDATE public.evidence_requirement_mappings
        SET mapping_operational_status = 'Active',
            is_active = TRUE,
            status_reason = format('Activated after authoritative scan (%s %s).', v_norm_name, v_norm_engine)
        WHERE evidence_version_id = p_evidence_version_id
          AND mapping_operational_status = 'PendingScan';
        GET DIAGNOSTICS v_promoted = ROW_COUNT;
    ELSE
        SELECT count(*)::integer INTO v_revoked
        FROM public.evidence_requirement_mappings
        WHERE evidence_version_id = p_evidence_version_id
          AND mapping_operational_status = 'RevokedByRemediation';
    END IF;

    RETURN QUERY
    SELECT ev.id, ev.file_security_scan_status, ev.lifecycle_status, v_promoted, v_revoked, ev.security_scanned_at_utc, v_received_ts, v_ingested_ts
    FROM public.evidence_versions ev
    WHERE ev.id = p_evidence_version_id;
EXCEPTION
    WHEN OTHERS THEN
        PERFORM set_config('zu.authoritative_scan_proc_active', 'off', true);
        RAISE;
END;
$fn$;

-- 5.5 Evidence Mapping Activation Gate & Identity Immutability (BEFORE INSERT OR UPDATE)
CREATE OR REPLACE FUNCTION public.fn_prevent_inactive_version_mapping()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = pg_catalog, public
AS $fn$
DECLARE
    v_lifecycle_status VARCHAR(50);
    v_security_scan_status VARCHAR(50);
    v_version_audit_id UUID;
BEGIN
    IF TG_OP = 'UPDATE' THEN
        IF OLD.id IS DISTINCT FROM NEW.id
           OR OLD.audit_id IS DISTINCT FROM NEW.audit_id
           OR OLD.iso_requirement_id IS DISTINCT FROM NEW.iso_requirement_id
           OR OLD.evidence_version_id IS DISTINCT FROM NEW.evidence_version_id
           OR OLD.created_at_utc IS DISTINCT FROM NEW.created_at_utc THEN
            RAISE EXCEPTION 'EVIDENCE_MAPPING_IMMUTABLE_IDENTITY: Mapping identity keys (id, audit_id, iso_requirement_id, evidence_version_id, created_at_utc) cannot be altered.';
        END IF;
    END IF;

    IF (NEW.is_active IS TRUE OR NEW.mapping_operational_status = 'Active') THEN
        SELECT lifecycle_status, file_security_scan_status, audit_id
        INTO v_lifecycle_status, v_security_scan_status, v_version_audit_id
        FROM public.evidence_versions
        WHERE id = NEW.evidence_version_id
        FOR SHARE;

        IF NOT FOUND OR v_lifecycle_status IS NULL THEN
            RAISE EXCEPTION 'EVIDENCE_VERSION_NOT_FOUND: Version % does not exist.', NEW.evidence_version_id;
        END IF;

        IF v_lifecycle_status IS DISTINCT FROM 'Active' THEN
            RAISE EXCEPTION 'EVIDENCE_INACTIVE_VERSION_MAPPING_FORBIDDEN: Cannot activate mapping for version % because lifecycle is %.',
                NEW.evidence_version_id, v_lifecycle_status;
        END IF;

        IF v_security_scan_status IS DISTINCT FROM 'Passed' THEN
            RAISE EXCEPTION 'EVIDENCE_UNSCANNED_OR_INSECURE_VERSION_MAPPING_FORBIDDEN: Cannot activate mapping for version % because scan is %.',
                NEW.evidence_version_id, v_security_scan_status;
        END IF;

        IF v_version_audit_id IS NOT NULL AND v_version_audit_id IS DISTINCT FROM NEW.audit_id THEN
            RAISE EXCEPTION 'EVIDENCE_CROSS_AUDIT_MAPPING_FORBIDDEN: Version belongs to audit % but mapping targets audit %.',
                v_version_audit_id, NEW.audit_id;
        END IF;
    END IF;

    RETURN NEW;
END;
$fn$;

DROP TRIGGER IF EXISTS trg_prevent_inactive_version_mapping ON public.evidence_requirement_mappings;
CREATE TRIGGER trg_prevent_inactive_version_mapping
    BEFORE INSERT OR UPDATE ON public.evidence_requirement_mappings
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_prevent_inactive_version_mapping();

-- 5.6 Cascading Version Status to Mappings (trg_c_ runs AFTER UPDATE on evidence_versions)
CREATE OR REPLACE FUNCTION public.fn_cascade_version_status_to_mappings()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = pg_catalog, public
AS $fn$
BEGIN
    IF NEW.lifecycle_status = 'Superseded' AND (OLD.lifecycle_status IS DISTINCT FROM 'Superseded') THEN
        PERFORM 1
        FROM public.evidence_requirement_mappings
        WHERE evidence_version_id = NEW.id
        ORDER BY id
        FOR UPDATE;

        UPDATE public.evidence_requirement_mappings
        SET mapping_operational_status = 'SupersededByRevision',
            is_active = FALSE,
            status_reason = COALESCE(status_reason, 'Deactivated automatically: version was superseded.')
        WHERE evidence_version_id = NEW.id
          AND (is_active IS TRUE OR mapping_operational_status IN ('Active', 'PendingScan'));
    END IF;

    IF (NEW.lifecycle_status = 'Revoked' AND OLD.lifecycle_status IS DISTINCT FROM 'Revoked') OR
       (NEW.file_security_scan_status IN ('Failed', 'Quarantined') AND OLD.file_security_scan_status NOT IN ('Failed', 'Quarantined')) THEN
        PERFORM 1
        FROM public.evidence_requirement_mappings
        WHERE evidence_version_id = NEW.id
        ORDER BY id
        FOR UPDATE;

        UPDATE public.evidence_requirement_mappings
        SET mapping_operational_status = 'RevokedByRemediation',
            is_active = FALSE,
            status_reason = 'Revoked automatically: version lifecycle/scan transitioned to ' || NEW.lifecycle_status || '/' || NEW.file_security_scan_status || '.'
        WHERE evidence_version_id = NEW.id
          AND (is_active IS TRUE OR mapping_operational_status IN ('Active', 'PendingScan'));
    END IF;

    IF NEW.file_security_scan_status = 'PendingScan' AND OLD.file_security_scan_status = 'Passed' THEN
        PERFORM 1
        FROM public.evidence_requirement_mappings
        WHERE evidence_version_id = NEW.id
        ORDER BY id
        FOR UPDATE;

        UPDATE public.evidence_requirement_mappings
        SET mapping_operational_status = 'PendingScan',
            is_active = FALSE,
            status_reason = 'Deactivated automatically: security scan reset to PendingScan.'
        WHERE evidence_version_id = NEW.id AND is_active IS TRUE;
    END IF;

    RETURN NEW;
END;
$fn$;

DROP TRIGGER IF EXISTS trg_cascade_version_status_to_mappings ON public.evidence_versions;
DROP TRIGGER IF EXISTS trg_c_cascade_version_status_to_mappings ON public.evidence_versions;
CREATE TRIGGER trg_c_cascade_version_status_to_mappings
    AFTER UPDATE OF lifecycle_status, file_security_scan_status ON public.evidence_versions
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_cascade_version_status_to_mappings();

-- 5.7 Ratification Record Validation & Immutability (BEFORE INSERT OR UPDATE OR DELETE) (P0-4)
CREATE OR REPLACE FUNCTION public.fn_enforce_ratification_immutability()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = pg_catalog, public
AS $fn$
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF OLD.ratification_status IN ('Ratified', 'Revoked') THEN
            RAISE EXCEPTION 'RATIFICATION_RECORD_IMMUTABLE: Cannot delete ratified or revoked catalog records.';
        END IF;
        RETURN OLD;
    END IF;

    IF TG_OP = 'INSERT' THEN
        IF NEW.ratification_status = 'Revoked' THEN
            RAISE EXCEPTION 'RATIFICATION_INVALID_INITIAL_STATE: Catalog ratification cannot be inserted directly as Revoked.';
        END IF;

        NEW.catalog_sha256_fingerprint := lower(btrim(COALESCE(NEW.catalog_sha256_fingerprint, '')));

        IF NEW.ratification_status = 'Ratified' THEN
            IF length(btrim(COALESCE(NEW.ratification_decree_ref, ''))) < 3
               OR upper(btrim(NEW.ratification_decree_ref)) IN ('PENDING', 'TBD', 'N/A', 'NONE') THEN
                RAISE EXCEPTION 'RATIFICATION_INVALID_DECREE: Ratified catalog requires a valid non-PENDING decree reference.';
            END IF;

            IF NEW.catalog_sha256_fingerprint !~ '^[0-9a-f]{64}$' THEN
                RAISE EXCEPTION 'RATIFICATION_INVALID_FINGERPRINT: Ratified catalog requires a valid 64-character hex SHA-256 fingerprint.';
            END IF;
        END IF;

        RETURN NEW;
    END IF;

    -- TG_OP = 'UPDATE'
    IF NEW.id IS DISTINCT FROM OLD.id OR NEW.iso_standard_id IS DISTINCT FROM OLD.iso_standard_id THEN
        RAISE EXCEPTION 'RATIFICATION_IDENTITY_IMMUTABLE: Cannot alter id or iso_standard_id on catalog_ratifications.';
    END IF;

    IF OLD.ratification_status = 'Revoked' THEN
        RAISE EXCEPTION 'RATIFICATION_RECORD_TERMINAL: Cannot modify a revoked standard ratification record.';
    END IF;

    IF OLD.ratification_status = 'PendingRatification' AND NEW.ratification_status = 'Revoked' THEN
        RAISE EXCEPTION 'RATIFICATION_INVALID_TRANSITION: Cannot transition directly from PendingRatification to Revoked.';
    END IF;

    IF OLD.ratification_status = 'Ratified' THEN
        IF NEW.ratification_status = 'PendingRatification' THEN
            RAISE EXCEPTION 'RATIFICATION_DOWNGRADE_FORBIDDEN: Cannot transition standard from Ratified back to PendingRatification.';
        END IF;

        IF NEW.ratification_decree_ref IS DISTINCT FROM OLD.ratification_decree_ref
           OR lower(NEW.catalog_sha256_fingerprint) IS DISTINCT FROM lower(OLD.catalog_sha256_fingerprint)
           OR NEW.ratified_by_user_id IS DISTINCT FROM OLD.ratified_by_user_id
           OR NEW.ratified_at_utc IS DISTINCT FROM OLD.ratified_at_utc THEN
            RAISE EXCEPTION 'RATIFICATION_RECORD_IMMUTABLE: Cannot alter decree reference, fingerprint, or ratification provenance on a ratified/revoked catalog.';
        END IF;

        IF NEW.ratification_status = 'Revoked' THEN
            IF length(btrim(COALESCE(NEW.revocation_reason, ''))) < 5
               OR NEW.revoked_by_user_id IS NULL
               OR NEW.revoked_at_utc IS NULL THEN
                RAISE EXCEPTION 'RATIFICATION_REVOCATION_METADATA_REQUIRED: Revoking a ratified catalog requires revoked_by_user_id, revoked_at_utc, and revocation_reason.';
            END IF;
        END IF;
    END IF;

    NEW.catalog_sha256_fingerprint := lower(btrim(COALESCE(NEW.catalog_sha256_fingerprint, '')));

    IF NEW.ratification_status = 'Ratified' THEN
        IF length(btrim(COALESCE(NEW.ratification_decree_ref, ''))) < 3
           OR upper(btrim(NEW.ratification_decree_ref)) IN ('PENDING', 'TBD', 'N/A', 'NONE') THEN
            RAISE EXCEPTION 'RATIFICATION_INVALID_DECREE: Ratified standard requires a formal non-PENDING decree reference.';
        END IF;

        IF NEW.catalog_sha256_fingerprint !~ '^[0-9a-f]{64}$' THEN
            RAISE EXCEPTION 'RATIFICATION_INVALID_FINGERPRINT: Catalog fingerprint must be a 64-character hex SHA-256 string.';
        END IF;
    END IF;

    RETURN NEW;
END;
$fn$;

DROP TRIGGER IF EXISTS trg_enforce_ratification_immutability ON public.catalog_ratifications;
CREATE TRIGGER trg_enforce_ratification_immutability
    BEFORE INSERT OR UPDATE OR DELETE ON public.catalog_ratifications
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_enforce_ratification_immutability();

-- 5.8 ISO Requirement Identity & Historical Scope Snapshot Protection (P0-2, P0-5)
CREATE OR REPLACE FUNCTION public.fn_protect_iso_requirement_identity()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = pg_catalog, public
AS $fn$
DECLARE
    v_is_referenced BOOLEAN := FALSE;
    v_old_ratified BOOLEAN := FALSE;
    v_new_ratified BOOLEAN := FALSE;
    v_old_standard_id UUID;
    v_new_standard_id UUID;
BEGIN
    IF TG_OP = 'INSERT' THEN
        SELECT c.iso_standard_id,
               EXISTS (
                   SELECT 1
                   FROM public.catalog_ratifications cr
                   WHERE cr.iso_standard_id = c.iso_standard_id
                     AND cr.ratification_status IN ('Ratified', 'Revoked')
               )
        INTO v_new_standard_id, v_new_ratified
        FROM public.iso_clauses c
        WHERE c.id = NEW.iso_clause_id;

        IF v_new_ratified THEN
            RAISE EXCEPTION 'ISO_CATALOG_RATIFIED_IMMUTABLE: Cannot insert requirement "%" into Ratified or Revoked standard %.',
                NEW.requirement_code, v_new_standard_id;
        END IF;

        RETURN NEW;
    END IF;

    SELECT (
        EXISTS (SELECT 1 FROM public.audit_scope_classifications WHERE iso_requirement_id = OLD.id)
        OR EXISTS (SELECT 1 FROM public.audit_findings WHERE iso_requirement_id = OLD.id)
        OR EXISTS (SELECT 1 FROM public.evidence_requirement_mappings WHERE iso_requirement_id = OLD.id)
    ) INTO v_is_referenced;

    SELECT c.iso_standard_id,
           EXISTS (
               SELECT 1
               FROM public.catalog_ratifications cr
               WHERE cr.iso_standard_id = c.iso_standard_id
                 AND cr.ratification_status IN ('Ratified', 'Revoked')
           )
    INTO v_old_standard_id, v_old_ratified
    FROM public.iso_clauses c
    WHERE c.id = OLD.iso_clause_id;

    IF TG_OP = 'DELETE' THEN
        IF v_is_referenced OR v_old_ratified THEN
            RAISE EXCEPTION 'ISO_REQUIREMENT_IMMUTABLE: Cannot delete requirement "%" referenced by audits or belonging to a Ratified/Revoked standard.',
                OLD.requirement_code;
        END IF;
        RETURN OLD;
    END IF;

    -- TG_OP = 'UPDATE': evaluate BOTH OLD.iso_clause_id and NEW.iso_clause_id
    SELECT c.iso_standard_id,
           EXISTS (
               SELECT 1
               FROM public.catalog_ratifications cr
               WHERE cr.iso_standard_id = c.iso_standard_id
                 AND cr.ratification_status IN ('Ratified', 'Revoked')
           )
    INTO v_new_standard_id, v_new_ratified
    FROM public.iso_clauses c
    WHERE c.id = NEW.iso_clause_id;

    IF (v_old_standard_id IS DISTINCT FROM v_new_standard_id)
       AND (v_is_referenced OR v_old_ratified OR v_new_ratified) THEN
        RAISE EXCEPTION 'ISO_REQUIREMENT_STANDARD_TRANSFER_FORBIDDEN: Cannot move requirement "%" across standards (% -> %) when referenced or involving a Ratified/Revoked catalog.',
            OLD.requirement_code, v_old_standard_id, v_new_standard_id;
    END IF;

    IF (NEW.id IS DISTINCT FROM OLD.id OR NEW.requirement_code IS DISTINCT FROM OLD.requirement_code)
       AND (v_is_referenced OR v_old_ratified OR v_new_ratified) THEN
        RAISE EXCEPTION 'ISO_REQUIREMENT_CODE_IMMUTABLE: Cannot alter requirement identity ("%" -> "%") when referenced by audits or belonging to a Ratified/Revoked standard.',
            OLD.requirement_code, NEW.requirement_code;
    END IF;

    -- Enumerate every canonical mutable column of public.iso_requirements:
    --   id, iso_clause_id, requirement_code, description_ar, description_en,
    --   is_mandatory, default_evidence_guidance
    IF (v_old_ratified OR v_new_ratified OR v_is_referenced) AND (
        NEW.id IS DISTINCT FROM OLD.id
        OR NEW.iso_clause_id IS DISTINCT FROM OLD.iso_clause_id
        OR NEW.requirement_code IS DISTINCT FROM OLD.requirement_code
        OR NEW.description_ar IS DISTINCT FROM OLD.description_ar
        OR NEW.description_en IS DISTINCT FROM OLD.description_en
        OR NEW.is_mandatory IS DISTINCT FROM OLD.is_mandatory
        OR NEW.default_evidence_guidance IS DISTINCT FROM OLD.default_evidence_guidance
    ) THEN
        RAISE EXCEPTION 'ISO_CATALOG_RATIFIED_IMMUTABLE: Cannot mutate canonical requirement "%" columns when referenced by audits or involving a Ratified/Revoked catalog.',
            OLD.requirement_code;
    END IF;

    RETURN NEW;
END;
$fn$;

DROP TRIGGER IF EXISTS trg_protect_iso_requirement_identity ON public.iso_requirements;
CREATE TRIGGER trg_protect_iso_requirement_identity
    BEFORE INSERT OR UPDATE OR DELETE ON public.iso_requirements
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_protect_iso_requirement_identity();

CREATE OR REPLACE FUNCTION public.fn_protect_audit_scope_snapshot()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, public
AS $fn$
DECLARE
    v_target_audit_id UUID;
    v_audit_status VARCHAR(50);
BEGIN
    v_target_audit_id := CASE WHEN TG_OP = 'INSERT' THEN NEW.audit_id ELSE OLD.audit_id END;

    SELECT current_status INTO v_audit_status
    FROM public.audits
    WHERE id = v_target_audit_id
    FOR SHARE;

    IF v_audit_status = 'Closed' THEN
        RAISE EXCEPTION 'AUDIT_SCOPE_CLOSED_IMMUTABLE: Cannot insert, modify, or delete scope classifications for Closed audit %.', v_target_audit_id;
    END IF;

    IF TG_OP = 'INSERT' THEN
        RETURN NEW;
    END IF;

    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'AUDIT_SCOPE_CLASSIFICATION_DELETE_FORBIDDEN: Scope classification records cannot be deleted once recorded.';
    END IF;

    IF NEW.id IS DISTINCT FROM OLD.id
       OR NEW.audit_id IS DISTINCT FROM OLD.audit_id
       OR NEW.iso_requirement_id IS DISTINCT FROM OLD.iso_requirement_id
       OR NEW.requirement_code IS DISTINCT FROM OLD.requirement_code
       OR NEW.classified_by_user_id IS DISTINCT FROM OLD.classified_by_user_id
       OR NEW.classified_at_utc IS DISTINCT FROM OLD.classified_at_utc THEN
        RAISE EXCEPTION 'AUDIT_SCOPE_IDENTITY_IMMUTABLE: Cannot alter classification identity or historical requirement code snapshot.';
    END IF;

    RETURN NEW;
END;
$fn$;

DROP TRIGGER IF EXISTS trg_protect_audit_scope_snapshot ON public.audit_scope_classifications;
CREATE TRIGGER trg_protect_audit_scope_snapshot
    BEFORE INSERT OR UPDATE OR DELETE ON public.audit_scope_classifications
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_protect_audit_scope_snapshot();

CREATE OR REPLACE FUNCTION public.fn_protect_audit_scope_exemption()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, public
AS $fn$
DECLARE
    v_target_audit_id UUID;
    v_audit_status VARCHAR(50);
BEGIN
    v_target_audit_id := CASE WHEN TG_OP = 'INSERT' THEN NEW.audit_id ELSE OLD.audit_id END;

    SELECT current_status INTO v_audit_status
    FROM public.audits
    WHERE id = v_target_audit_id
    FOR SHARE;

    IF v_audit_status = 'Closed' THEN
        RAISE EXCEPTION 'AUDIT_EXEMPTION_CLOSED_IMMUTABLE: Cannot insert, alter, or remove exemption record on Closed audit %.', v_target_audit_id;
    END IF;

    IF TG_OP = 'INSERT' THEN
        RETURN NEW;
    END IF;

    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'AUDIT_EXEMPTION_IMMUTABLE: Authorization exemption decrees cannot be deleted.';
    END IF;

    IF NEW.id IS DISTINCT FROM OLD.id
       OR NEW.audit_id IS DISTINCT FROM OLD.audit_id
       OR NEW.decree_reference IS DISTINCT FROM OLD.decree_reference
       OR NEW.authorized_by_user_id IS DISTINCT FROM OLD.authorized_by_user_id
       OR NEW.authorized_at_utc IS DISTINCT FROM OLD.authorized_at_utc THEN
        RAISE EXCEPTION 'AUDIT_EXEMPTION_IMMUTABLE: Authorization exemption decree identity fields cannot be modified.';
    END IF;

    RETURN NEW;
END;
$fn$;

DROP TRIGGER IF EXISTS trg_protect_audit_scope_exemption ON public.audit_scope_exemptions;
CREATE TRIGGER trg_protect_audit_scope_exemption
    BEFORE INSERT OR UPDATE OR DELETE ON public.audit_scope_exemptions
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_protect_audit_scope_exemption();

-- =============================================================================
-- 6. STRICT ROLE-SEPARATED & COLUMN-LEVEL PRIVILEGE CONFIGURATION (P0-3)
-- =============================================================================

-- Baseline lock-down on newly/hardened tables
REVOKE ALL ON TABLE public.evidence_versions FROM PUBLIC;
REVOKE ALL ON TABLE public.evidence_requirement_mappings FROM PUBLIC;
REVOKE ALL ON TABLE public.evidence_security_scan_events FROM PUBLIC;
REVOKE ALL ON TABLE public.trusted_security_scanner_identities FROM PUBLIC;
REVOKE ALL ON TABLE public.audit_scope_classifications FROM PUBLIC;
REVOKE ALL ON TABLE public.audit_scope_exemptions FROM PUBLIC;
REVOKE ALL ON TABLE public.catalog_ratifications FROM PUBLIC;

REVOKE ALL ON FUNCTION public.fn_enforce_version_quarantine_revocation() FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_enforce_evidence_version_supersession() FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_enforce_scan_event_ledger() FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_record_authoritative_security_scan(UUID, VARCHAR, VARCHAR, VARCHAR, VARCHAR, VARCHAR, CHAR, VARCHAR, TIMESTAMPTZ, TIMESTAMPTZ, TEXT) FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_prevent_inactive_version_mapping() FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_cascade_version_status_to_mappings() FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_enforce_ratification_immutability() FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_protect_iso_requirement_identity() FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_protect_audit_scope_snapshot() FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_protect_audit_scope_exemption() FROM PUBLIC;

DO $$
DECLARE
    v_role TEXT;
BEGIN
    FOREACH v_role IN ARRAY ARRAY['zu_iso_test_user', 'zu_iso_user'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_role) THEN
            -- Revoke any broad pre-existing DML on evidence_versions & mappings first
            EXECUTE 'REVOKE ALL ON TABLE public.evidence_versions FROM ' || quote_ident(v_role);
            EXECUTE 'REVOKE ALL ON TABLE public.evidence_requirement_mappings FROM ' || quote_ident(v_role);
            EXECUTE 'REVOKE ALL ON TABLE public.evidence_security_scan_events FROM ' || quote_ident(v_role);
            EXECUTE 'REVOKE ALL ON TABLE public.trusted_security_scanner_identities FROM ' || quote_ident(v_role);
            EXECUTE 'REVOKE ALL ON TABLE public.audit_scope_classifications FROM ' || quote_ident(v_role);
            EXECUTE 'REVOKE ALL ON TABLE public.audit_scope_exemptions FROM ' || quote_ident(v_role);
            EXECUTE 'REVOKE ALL ON TABLE public.catalog_ratifications FROM ' || quote_ident(v_role);

            -- evidence_versions: SELECT + INSERT + column-restricted UPDATE ONLY (NO security scan status/timestamp/provenance columns)
            EXECUTE 'GRANT SELECT, INSERT ON TABLE public.evidence_versions TO ' || quote_ident(v_role);
            EXECUTE 'GRANT UPDATE (lifecycle_status, superseded_by_version_id, technical_validation_status, validation_scanned_at_utc, validation_notes) ON TABLE public.evidence_versions TO ' || quote_ident(v_role);

            -- evidence_requirement_mappings: SELECT + INSERT + column-restricted UPDATE (identity keys excluded)
            EXECUTE 'GRANT SELECT, INSERT ON TABLE public.evidence_requirement_mappings TO ' || quote_ident(v_role);
            EXECUTE 'GRANT UPDATE (sufficiency_status, mapping_operational_status, status_reason, is_active, reviewed_by_user_id, reviewed_at_utc, auditor_comments) ON TABLE public.evidence_requirement_mappings TO ' || quote_ident(v_role);

            -- evidence_security_scan_events: strictly read-only for ordinary app roles
            EXECUTE 'GRANT SELECT ON TABLE public.evidence_security_scan_events TO ' || quote_ident(v_role);

            -- Scope & Catalog least-privilege grants (NO DELETE, NO TRUNCATE)
            EXECUTE 'GRANT SELECT, INSERT ON TABLE public.audit_scope_classifications TO ' || quote_ident(v_role);
            EXECUTE 'GRANT UPDATE (applicability_status, non_applicability_justification) ON TABLE public.audit_scope_classifications TO ' || quote_ident(v_role);

            EXECUTE 'GRANT SELECT, INSERT ON TABLE public.audit_scope_exemptions TO ' || quote_ident(v_role);

            EXECUTE 'GRANT SELECT, INSERT ON TABLE public.catalog_ratifications TO ' || quote_ident(v_role);
            EXECUTE 'GRANT UPDATE (ratification_status, ratification_decree_ref, catalog_sha256_fingerprint, ratified_by_user_id, ratified_at_utc, revoked_by_user_id, revoked_at_utc, revocation_reason) ON TABLE public.catalog_ratifications TO ' || quote_ident(v_role);

            EXECUTE 'GRANT SELECT ON TABLE public.iso_requirements, public.iso_standards, public.iso_clauses TO ' || quote_ident(v_role);

            -- Explicitly deny direct execution of SECURITY DEFINER authoritative scanner procedure to ordinary app roles
            EXECUTE 'REVOKE ALL ON FUNCTION public.fn_record_authoritative_security_scan(UUID, VARCHAR, VARCHAR, VARCHAR, VARCHAR, VARCHAR, CHAR, VARCHAR, TIMESTAMPTZ, TIMESTAMPTZ, TEXT) FROM ' || quote_ident(v_role);

            -- Trigger helper functions executed inside INVOKER triggers
            EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_enforce_version_quarantine_revocation() TO ' || quote_ident(v_role);
            EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_enforce_evidence_version_supersession() TO ' || quote_ident(v_role);
            EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_prevent_inactive_version_mapping() TO ' || quote_ident(v_role);
            EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_cascade_version_status_to_mappings() TO ' || quote_ident(v_role);
            EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_enforce_ratification_immutability() TO ' || quote_ident(v_role);
            EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_protect_iso_requirement_identity() TO ' || quote_ident(v_role);
            EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_protect_audit_scope_snapshot() TO ' || quote_ident(v_role);
            EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_protect_audit_scope_exemption() TO ' || quote_ident(v_role);
        END IF;
    END LOOP;
END $$;

-- Authoritative Scanner Role Least-Privilege Boundary (P1-1: Single Authoritative Path ONLY)
-- Revoke any legacy direct write privileges; scanner must call fn_record_authoritative_security_scan(...)
REVOKE ALL ON TABLE public.evidence_versions FROM zu_iso_scanner_service;
REVOKE ALL ON TABLE public.evidence_security_scan_events FROM zu_iso_scanner_service;
REVOKE ALL ON TABLE public.evidence_requirement_mappings FROM zu_iso_scanner_service;
REVOKE ALL ON TABLE public.trusted_security_scanner_identities FROM zu_iso_scanner_service;

GRANT USAGE ON SCHEMA public TO zu_iso_scanner_service;
GRANT SELECT ON TABLE public.evidence_documents TO zu_iso_scanner_service;
GRANT SELECT ON TABLE public.evidence_versions TO zu_iso_scanner_service;
GRANT SELECT ON TABLE public.evidence_security_scan_events TO zu_iso_scanner_service;
GRANT SELECT ON TABLE public.evidence_requirement_mappings TO zu_iso_scanner_service;

GRANT EXECUTE ON FUNCTION public.fn_record_authoritative_security_scan(UUID, VARCHAR, VARCHAR, VARCHAR, VARCHAR, VARCHAR, CHAR, VARCHAR, TIMESTAMPTZ, TIMESTAMPTZ, TEXT) TO zu_iso_scanner_service;

-- =============================================================================
-- 7. STRUCTURAL IDEMPOTENCY & IN-TRANSACTION CATALOG VERIFICATION (P1-9)
-- =============================================================================

DO $$
DECLARE
    v_col RECORD;
    v_actual_type TEXT;
    v_actual_notnull BOOLEAN;
    v_missing_or_drifted INTEGER := 0;
    v_unexpected_table_count INTEGER := 0;
    v_default_drift_count INTEGER := 0;
    v_app_role TEXT;
BEGIN
    FOR v_col IN
        SELECT * FROM (VALUES
            ('evidence_versions', 'file_security_scan_status', 'character varying(50)', TRUE),
            ('evidence_versions', 'lifecycle_status', 'character varying(50)', TRUE),
            ('evidence_versions', 'superseded_by_version_id', 'uuid', FALSE),
            ('evidence_versions', 'scanner_identity', 'character varying(150)', FALSE),
            ('evidence_versions', 'scanner_name', 'character varying(100)', FALSE),
            ('evidence_versions', 'scanner_engine_version', 'character varying(50)', FALSE),
            ('evidence_versions', 'scanner_definition_version', 'character varying(100)', FALSE),
            ('evidence_versions', 'scanned_file_sha256', 'character(64)', FALSE),
            ('evidence_versions', 'scan_report_correlation_id', 'character varying(120)', FALSE),
            ('evidence_versions', 'security_scanned_at_utc', 'timestamp with time zone', FALSE),
            ('trusted_security_scanner_identities', 'scanner_identity', 'character varying(150)', TRUE),
            ('trusted_security_scanner_identities', 'bound_db_role', 'name', TRUE),
            ('trusted_security_scanner_identities', 'approved_scanner_name', 'character varying(100)', TRUE),
            ('evidence_requirement_mappings', 'mapping_operational_status', 'character varying(50)', TRUE),
            ('evidence_requirement_mappings', 'status_reason', 'character varying(500)', FALSE),
            ('evidence_requirement_mappings', 'is_active', 'boolean', TRUE),
            ('evidence_security_scan_events', 'scanned_at_utc', 'timestamp with time zone', TRUE),
            ('evidence_security_scan_events', 'result_received_at_utc', 'timestamp with time zone', TRUE),
            ('evidence_security_scan_events', 'scanned_file_sha256', 'character(64)', TRUE),
            ('evidence_security_scan_events', 'scan_result', 'character varying(50)', TRUE),
            ('evidence_security_scan_events', 'created_at_utc', 'timestamp with time zone', TRUE),
            ('audit_scope_classifications', 'requirement_code', 'character varying(50)', TRUE),
            ('audit_scope_exemptions', 'decree_reference', 'character varying(200)', TRUE),
            ('catalog_ratifications', 'catalog_sha256_fingerprint', 'character(64)', TRUE)
        ) AS t(tbl_name, col_name, expected_type, expected_notnull)
    LOOP
        SELECT format_type(a.atttypid, a.atttypmod), a.attnotnull
        INTO v_actual_type, v_actual_notnull
        FROM pg_attribute a
        JOIN pg_class c ON c.oid = a.attrelid
        JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = 'public'
          AND c.relname = v_col.tbl_name
          AND a.attname = v_col.col_name
          AND NOT a.attisdropped;

        IF v_actual_type IS DISTINCT FROM v_col.expected_type OR v_actual_notnull IS DISTINCT FROM v_col.expected_notnull THEN
            RAISE EXCEPTION 'STRUCTURAL_IDEMPOTENCY_DRIFT: %.% expected (%, notnull=%), found (%, notnull=%).',
                v_col.tbl_name, v_col.col_name, v_col.expected_type, v_col.expected_notnull, v_actual_type, v_actual_notnull;
        END IF;
    END LOOP;

    SELECT count(*) INTO v_default_drift_count
    FROM (VALUES
        ('evidence_versions', 'technical_validation_status', '''PendingValidation''::character varying'),
        ('evidence_versions', 'file_security_scan_status', '''PendingScan''::character varying'),
        ('evidence_versions', 'lifecycle_status', '''Active''::character varying'),
        ('evidence_requirement_mappings', 'sufficiency_status', '''NotEvaluated''::character varying'),
        ('evidence_requirement_mappings', 'mapping_operational_status', '''PendingScan''::character varying'),
        ('evidence_requirement_mappings', 'is_active', 'false'),
        ('audit_scope_classifications', 'applicability_status', '''NotClassified''::character varying'),
        ('catalog_ratifications', 'ratification_status', '''PendingRatification''::character varying')
    ) AS d(tbl_name, col_name, expected_def)
    JOIN pg_class c ON c.relname = d.tbl_name
    JOIN pg_namespace n ON n.oid = c.relnamespace AND n.nspname = 'public'
    JOIN pg_attribute a ON a.attrelid = c.oid AND a.attname = d.col_name AND NOT a.attisdropped
    LEFT JOIN pg_attrdef ad ON ad.adrelid = c.oid AND ad.adnum = a.attnum
    WHERE pg_get_expr(ad.adbin, ad.adrelid) IS DISTINCT FROM d.expected_def;

    IF v_default_drift_count <> 0 THEN
        RAISE EXCEPTION 'STRUCTURAL_DEFAULT_DRIFT: Found % column(s) with non-matching fail-closed DEFAULT expressions.',
            v_default_drift_count;
    END IF;

    SELECT count(*) INTO v_missing_or_drifted
    FROM pg_constraint c
    JOIN pg_namespace n ON n.oid = c.connamespace
    WHERE n.nspname = 'public'
      AND c.conname IN (
        'chk_evidence_versions_security_scan_status',
        'chk_evidence_versions_lifecycle_status',
        'chk_evidence_versions_tech_val_status',
        'chk_evidence_versions_no_self_supersession',
        'chk_evidence_versions_supersession_lifecycle_consistency',
        'chk_evidence_versions_failed_quarantined_not_active',
        'chk_evidence_versions_scan_provenance_consistency',
        'chk_evidence_req_mappings_op_status',
        'chk_evidence_req_mappings_sufficiency_status',
        'chk_evidence_req_mappings_active_consistency',
        'uq_iso_requirements_id_code',
        'fk_audit_scope_class_req_composite',
        'chk_catalog_ratification_ratified_provenance',
        'chk_catalog_ratification_revoked_metadata',
        'uq_ev_scan_events_scanner_correlation',
        'chk_trusted_scanner_nonblank'
    )
    AND c.convalidated IS TRUE;

    IF v_missing_or_drifted <> 16 THEN
        RAISE EXCEPTION 'STRUCTURAL_CONSTRAINT_COUNT_MISMATCH: Expected 16 validated V14.1 core constraints, found %.', v_missing_or_drifted;
    END IF;

    -- Strictly enforce the exact 19-table non-CAP / non-AI allowlist in public schema
    SELECT count(*) INTO v_unexpected_table_count
    FROM information_schema.tables
    WHERE table_schema = 'public'
      AND table_type = 'BASE TABLE'
      AND table_name NOT IN (
          'audit_cycles', 'audit_findings', 'audits', 'evidence_documents',
          'evidence_requirement_mappings', 'evidence_versions', 'iso_clauses',
          'iso_requirements', 'iso_standards', 'organizational_units',
          'quality_officer_appointments', 'user_role_assignments', 'users',
          'workflow_transitions',
          'trusted_security_scanner_identities', 'evidence_security_scan_events',
          'audit_scope_classifications', 'audit_scope_exemptions', 'catalog_ratifications'
      );

    IF v_unexpected_table_count <> 0 THEN
        RAISE EXCEPTION 'PUBLIC_SCHEMA_ALLOWLIST_VIOLATION: Found % unexpected table(s) outside the 19 approved non-CAP V14.1 tables.',
            v_unexpected_table_count;
    END IF;

    FOREACH v_app_role IN ARRAY ARRAY['zu_iso_test_user', 'zu_iso_user'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_app_role)
           AND (
               pg_has_role(v_app_role, 'zu_iso_scanner_service', 'MEMBER')
               OR pg_has_role(v_app_role, 'zu_iso_scanner_service', 'USAGE')
               OR pg_has_role(v_app_role, 'zu_iso_scanner_service', 'SET')
               OR pg_has_role('zu_iso_scanner_service', v_app_role, 'MEMBER')
           ) THEN
            RAISE EXCEPTION 'SCANNER_ROLE_TRANSITIVE_CROSSOVER: Role "%" overlaps with "zu_iso_scanner_service" at commit boundary.', v_app_role;
        END IF;
    END LOOP;
END $$;

COMMIT;
