-- =============================================================================
-- ZU-ISO-SYSTEM — V14.1 UNIFIED PREFLIGHT / POSTFLIGHT EXECUTION ENTRYPOINT
-- Target Database: zu_iso_test_db ONLY (PostgreSQL 18.6)
--
-- Usage:
--   - Before executing V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql:
--       Run V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql
--   - After executing V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql:
--       Run V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS.sql
--
-- This combined script runs fail-closed DB identity checks and executes the
-- appropriate phase assertions based on whether V14.1 columns are already applied,
-- plus emits read-only summary row counts for audit logging.
-- =============================================================================

DO $$
DECLARE
    v_is_post BOOLEAN;
    v_audits_oid OID;
    v_inbound_fk_count INTEGER;
    v_expected_inbound INTEGER := 5;
    v_has_cls BOOLEAN;
    v_has_exm BOOLEAN;
    v_bad_fk_count INTEGER;
    v_missing_tables TEXT[];
    v_cap_ai_count INTEGER;
    v_bad_rows BIGINT;
    v_role TEXT;
BEGIN
    IF current_database() IS DISTINCT FROM 'zu_iso_test_db' THEN
        RAISE EXCEPTION 'DB_IDENTITY_GUARD_ABORT: Refusing V14.1 check script on database "%" (required: "zu_iso_test_db").',
            current_database();
    END IF;

    IF (current_setting('server_version_num')::integer / 10000) <> 18 THEN
        RAISE EXCEPTION 'CHECK_ABORT: Unsupported PostgreSQL major version % (expected 18).',
            current_setting('server_version');
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_roles
        WHERE rolname = 'zu_iso_scanner_service'
          AND rolcanlogin IS FALSE
          AND rolsuper IS FALSE
          AND rolcreatedb IS FALSE
          AND rolcreaterole IS FALSE
          AND rolinherit IS FALSE
          AND rolreplication IS FALSE
          AND rolbypassrls IS FALSE
    ) THEN
        RAISE EXCEPTION 'CHECK_ABORT: Pre-provisioned NOLOGIN least-privilege role "zu_iso_scanner_service" missing or misconfigured (see V14_1_DBA_CLUSTER_ROLE_PROVISIONING.sql).';
    END IF;

    SELECT EXISTS (
        SELECT 1
        FROM information_schema.columns
        WHERE table_schema = 'public'
          AND table_name = 'evidence_versions'
          AND column_name = 'file_security_scan_status'
    ) INTO v_is_post;

    v_audits_oid := 'public.audits'::regclass;

    -- Shared CAP / AI exclusion assertion (both pre and post)
    SELECT count(*) INTO v_cap_ai_count
    FROM information_schema.tables
    WHERE table_schema = 'public'
      AND (table_name IN ('audit_finding_action_events', 'audit_finding_action_projections') OR table_name LIKE 'ai_%');

    IF v_cap_ai_count <> 0 THEN
        RAISE EXCEPTION 'CHECK_ABORT: Excluded CAP/AI table(s) detected (%).', v_cap_ai_count;
    END IF;

    -- Shared transitive scanner-role isolation assertion (pre & postflight)
    FOREACH v_role IN ARRAY ARRAY['zu_iso_test_user', 'zu_iso_user'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_role)
           AND EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_scanner_service')
           AND (
               pg_has_role(v_role, 'zu_iso_scanner_service', 'MEMBER')
               OR pg_has_role(v_role, 'zu_iso_scanner_service', 'USAGE')
               OR pg_has_role(v_role, 'zu_iso_scanner_service', 'SET')
               OR pg_has_role('zu_iso_scanner_service', v_role, 'MEMBER')
               OR pg_has_role('zu_iso_scanner_service', v_role, 'USAGE')
               OR pg_has_role('zu_iso_scanner_service', v_role, 'SET')
           ) THEN
            RAISE EXCEPTION 'CHECK_ABORT: Transitive role crossover detected between "%" and "zu_iso_scanner_service".', v_role;
        END IF;
    END LOOP;

    IF NOT v_is_post THEN
        -- Preflight fail-closed checks
        SELECT array_agg(req_tbl ORDER BY req_tbl)
        INTO v_missing_tables
        FROM unnest(ARRAY[
            'audit_cycles', 'audit_findings', 'audits', 'evidence_documents',
            'evidence_requirement_mappings', 'evidence_versions', 'iso_clauses',
            'iso_requirements', 'iso_standards', 'organizational_units',
            'quality_officer_appointments', 'user_role_assignments', 'users',
            'workflow_transitions'
        ]) AS req_tbl
        WHERE NOT EXISTS (
            SELECT 1 FROM information_schema.tables t
            WHERE t.table_schema = 'public' AND t.table_name = req_tbl
        );

        IF v_missing_tables IS NOT NULL THEN
            RAISE EXCEPTION 'PREFLIGHT_ABORT: Missing baseline table(s): %.', v_missing_tables;
        END IF;

        SELECT EXISTS (
            SELECT 1 FROM information_schema.tables t
            WHERE t.table_schema = 'public'
              AND t.table_name = 'audit_scope_classifications'
              AND t.table_type = 'BASE TABLE'
        ) INTO v_has_cls;

        SELECT EXISTS (
            SELECT 1 FROM information_schema.tables t
            WHERE t.table_schema = 'public'
              AND t.table_name = 'audit_scope_exemptions'
              AND t.table_type = 'BASE TABLE'
        ) INTO v_has_exm;

        IF v_has_cls THEN v_expected_inbound := v_expected_inbound + 1; END IF;
        IF v_has_exm THEN v_expected_inbound := v_expected_inbound + 1; END IF;

        SELECT count(*) INTO v_inbound_fk_count
        FROM pg_constraint c
        WHERE c.confrelid = v_audits_oid AND c.contype = 'f';

        IF v_inbound_fk_count <> v_expected_inbound THEN
            RAISE EXCEPTION 'PREFLIGHT_ABORT: Expected % baseline inbound FK(s) on public.audits, found %.', v_expected_inbound, v_inbound_fk_count;
        END IF;

        IF EXISTS (
            SELECT 1 FROM pg_constraint c
            WHERE c.confrelid = v_audits_oid AND c.contype = 'f'
              AND (
                  array_length(c.conkey, 1) IS DISTINCT FROM 1
                  OR array_length(c.confkey, 1) IS DISTINCT FROM 1
                  OR c.confmatchtype IS DISTINCT FROM 's'
                  OR c.condeferrable IS TRUE
                  OR c.condeferred IS TRUE
                  OR c.convalidated IS NOT TRUE
              )
        ) THEN
            RAISE EXCEPTION 'PREFLIGHT_ABORT: Unsupported FK definition (composite, non-SIMPLE MATCH, deferrable, or unvalidated) referencing public.audits detected.';
        END IF;

        RAISE NOTICE 'MODE=PREFLIGHT PASS: Baseline verified on "%". Next run V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql for exhaustive pre-DDL checks.',
            current_database();
    ELSE
        -- Postflight fail-closed summary assertions
        SELECT count(*),
               count(*) FILTER (
                   WHERE c.confdeltype IS DISTINCT FROM 'r'
                      OR c.convalidated IS NOT TRUE
                      OR array_length(c.conkey, 1) IS DISTINCT FROM 1
               )
        INTO v_inbound_fk_count, v_bad_fk_count
        FROM pg_constraint c
        WHERE c.confrelid = v_audits_oid AND c.contype = 'f';

        IF v_inbound_fk_count <> 7 OR v_bad_fk_count <> 0 THEN
            RAISE EXCEPTION 'POSTFLIGHT_ABORT: Expected 7 validated single-column ON DELETE RESTRICT audit FKs, found count=%, bad=%.',
                v_inbound_fk_count, v_bad_fk_count;
        END IF;

        FOREACH v_role IN ARRAY ARRAY['zu_iso_test_user', 'zu_iso_user'] LOOP
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_role)
               AND (
                   has_column_privilege(v_role, 'public.evidence_versions', 'file_security_scan_status', 'UPDATE')
                   OR has_column_privilege(v_role, 'public.evidence_versions', 'security_scanned_at_utc', 'UPDATE')
               ) THEN
                RAISE EXCEPTION 'POSTFLIGHT_ABORT: Role % still has direct UPDATE privilege on security scan columns.', v_role;
            END IF;
        END LOOP;

        IF has_table_privilege('zu_iso_scanner_service', 'public.evidence_versions', 'INSERT')
           OR has_table_privilege('zu_iso_scanner_service', 'public.evidence_versions', 'UPDATE')
           OR has_table_privilege('zu_iso_scanner_service', 'public.evidence_security_scan_events', 'INSERT')
           OR has_table_privilege('zu_iso_scanner_service', 'public.evidence_requirement_mappings', 'UPDATE') THEN
            RAISE EXCEPTION 'POSTFLIGHT_ABORT: zu_iso_scanner_service must not hold direct table write privileges.';
        END IF;

        SELECT count(*) INTO v_bad_rows
        FROM public.evidence_requirement_mappings m
        JOIN public.evidence_versions ev ON ev.id = m.evidence_version_id
        WHERE (m.is_active IS TRUE OR m.mapping_operational_status = 'Active')
          AND (ev.file_security_scan_status IS DISTINCT FROM 'Passed' OR ev.lifecycle_status IS DISTINCT FROM 'Active');

        IF v_bad_rows <> 0 THEN
            RAISE EXCEPTION 'POSTFLIGHT_ABORT: Found % active mapping(s) tied to non-Passed or non-Active evidence versions.', v_bad_rows;
        END IF;

        IF NOT EXISTS (
            SELECT 1
            FROM pg_attribute a
            JOIN pg_class c ON c.oid = a.attrelid
            JOIN pg_namespace n ON n.oid = c.relnamespace
            LEFT JOIN pg_attrdef ad ON ad.adrelid = a.attrelid AND ad.adnum = a.attnum
            WHERE n.nspname = 'public'
              AND c.relname = 'evidence_security_scan_events'
              AND a.attname = 'result_received_at_utc'
              AND NOT a.attisdropped
              AND a.attnotnull IS TRUE
              AND ad.adbin IS NULL
        ) THEN
            RAISE EXCEPTION 'POSTFLIGHT_ABORT: evidence_security_scan_events.result_received_at_utc must be NOT NULL with no default.';
        END IF;

        RAISE NOTICE 'MODE=POSTFLIGHT PASS: Core postflight invariants verified on "%". Run V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS.sql for full 8-point certification.',
            current_database();
    END IF;
END $$;

-- Read-only diagnostic summary (PostgreSQL catalog & counts)
SELECT current_database() AS target_database,
       EXISTS (
           SELECT 1 FROM information_schema.columns
           WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'file_security_scan_status'
       ) AS v14_1_applied,
       (SELECT count(*) FROM pg_constraint WHERE confrelid = 'public.audits'::regclass AND contype = 'f') AS inbound_audit_fks,
       (SELECT count(*) FROM public.evidence_versions) AS evidence_versions_total,
       (SELECT count(*) FROM public.evidence_requirement_mappings) AS evidence_mappings_total;
