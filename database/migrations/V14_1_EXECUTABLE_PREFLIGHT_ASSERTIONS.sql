-- =============================================================================
-- ZU-ISO-SYSTEM — V14.1 EXECUTABLE PREFLIGHT ASSERTIONS (READ-ONLY)
-- Target Database: zu_iso_test_db ONLY (PostgreSQL 18.6)
-- Behavior: Fail-closed assertions (DO $$ ... RAISE EXCEPTION ... $$).
--           Executes zero DDL/DML modifications. Safe to run repeatedly pre-V14.1.
-- =============================================================================

DO $$
DECLARE
    v_audits_oid OID;
    v_missing_tables TEXT[];
    v_cap_or_ai_tables TEXT[];
    v_bad_fk_summary TEXT;
    v_inbound_fk_count INTEGER;
    v_has_cls BOOLEAN;
    v_has_exm BOOLEAN;
    v_expected_inbound INTEGER := 5;
    v_orphan_count BIGINT;
    v_bad_hash_count BIGINT;
    v_bad_tech_status_count BIGINT;
    v_dup_req_code_count BIGINT;
    v_blocking_locks INTEGER;
    v_prepared_xact_count INTEGER;
    v_role TEXT;
    v_overlap_roles TEXT;
BEGIN
    -- [PRE-ASSERT-01] Fail-closed Database Identity & Supported PostgreSQL Major Version Guard
    IF current_database() IS DISTINCT FROM 'zu_iso_test_db' THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-01]: Current database is "%" (expected "zu_iso_test_db").',
            current_database();
    END IF;

    IF (current_setting('server_version_num')::integer / 10000) <> 18 THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-01]: Unsupported PostgreSQL major version % (expected 18).',
            current_setting('server_version');
    END IF;

    IF EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_security_scan_events' AND column_name = 'result_received_at_utc'
    ) THEN
        IF EXISTS (SELECT 1 FROM public.evidence_security_scan_events WHERE result_received_at_utc IS NULL) THEN
            RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-01]: Pre-existing public.evidence_security_scan_events rows contain NULL result_received_at_utc.';
        END IF;
    END IF;

    -- [PRE-ASSERT-02] Verify required application role and pre-provisioned DBA scanner service role
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_test_user') THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-02]: Required role "zu_iso_test_user" does not exist.';
    END IF;

    IF NOT EXISTS (
        SELECT 1
        FROM pg_roles
        WHERE rolname = 'zu_iso_scanner_service'
          AND rolcanlogin IS FALSE
          AND rolsuper IS FALSE
          AND rolcreatedb IS FALSE
          AND rolcreaterole IS FALSE
          AND rolinherit IS FALSE
          AND rolreplication IS FALSE
          AND rolbypassrls IS FALSE
    ) THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-02]: Pre-provisioned NOLOGIN least-privilege role "zu_iso_scanner_service" is missing or misconfigured. Have a DBA review and run V14_1_DBA_CLUSTER_ROLE_PROVISIONING.sql first.';
    END IF;

    -- Transitive / effective role separation checks (MEMBER = effective/SET ROLE, USAGE = inheritance, SET = SET ROLE)
    FOREACH v_role IN ARRAY ARRAY['zu_iso_test_user', 'zu_iso_user'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_role) THEN
            IF pg_has_role(v_role, 'zu_iso_scanner_service', 'MEMBER')
               OR pg_has_role(v_role, 'zu_iso_scanner_service', 'USAGE')
               OR pg_has_role(v_role, 'zu_iso_scanner_service', 'SET')
               OR pg_has_role('zu_iso_scanner_service', v_role, 'MEMBER')
               OR pg_has_role('zu_iso_scanner_service', v_role, 'USAGE')
               OR pg_has_role('zu_iso_scanner_service', v_role, 'SET') THEN
                RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-02]: Bidirectional/transitive role crossover detected between "%" and "zu_iso_scanner_service".',
                    v_role;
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
               OR (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_test_user')
                   AND (pg_has_role(r.rolname, 'zu_iso_test_user', 'MEMBER')
                        OR pg_has_role(r.rolname, 'zu_iso_test_user', 'USAGE')
                        OR pg_has_role(r.rolname, 'zu_iso_test_user', 'SET')))
               OR (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user')
                   AND (pg_has_role(r.rolname, 'zu_iso_user', 'MEMBER')
                        OR pg_has_role(r.rolname, 'zu_iso_user', 'USAGE')
                        OR pg_has_role(r.rolname, 'zu_iso_user', 'SET')))
           )
       );

    IF v_overlap_roles IS NOT NULL THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-02]: Indirect/nested scanner capability member(s) overlap ordinary app/PUBLIC identity: %.',
            v_overlap_roles;
    END IF;

    -- [PRE-ASSERT-03] Verify all 14 baseline tables exist in public schema
    SELECT array_agg(req_tbl ORDER BY req_tbl)
    INTO v_missing_tables
    FROM unnest(ARRAY[
        'audit_cycles',
        'audit_findings',
        'audits',
        'evidence_documents',
        'evidence_requirement_mappings',
        'evidence_versions',
        'iso_clauses',
        'iso_requirements',
        'iso_standards',
        'organizational_units',
        'quality_officer_appointments',
        'user_role_assignments',
        'users',
        'workflow_transitions'
    ]) AS req_tbl
    WHERE NOT EXISTS (
        SELECT 1
        FROM information_schema.tables t
        WHERE t.table_schema = 'public'
          AND t.table_name = req_tbl
          AND t.table_type = 'BASE TABLE'
    );

    IF v_missing_tables IS NOT NULL THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-03]: Missing baseline public table(s): %.', v_missing_tables;
    END IF;

    -- [PRE-ASSERT-04] Verify strictly ZERO CAP or speculative AI tables exist
    SELECT array_agg(t.table_name ORDER BY t.table_name)
    INTO v_cap_or_ai_tables
    FROM information_schema.tables t
    WHERE t.table_schema = 'public'
      AND (
          t.table_name IN ('audit_finding_action_events', 'audit_finding_action_projections')
          OR t.table_name LIKE 'ai_%'
      );

    IF v_cap_or_ai_tables IS NOT NULL THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-04]: Found excluded CAP/AI table(s): %.', v_cap_or_ai_tables;
    END IF;

    -- [PRE-ASSERT-05] Complete inbound FK inventory check referencing public.audits
    v_audits_oid := 'public.audits'::regclass;

    SELECT EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'public' AND table_name = 'audit_scope_classifications'
    ) INTO v_has_cls;

    SELECT EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'public' AND table_name = 'audit_scope_exemptions'
    ) INTO v_has_exm;

    IF v_has_cls THEN v_expected_inbound := v_expected_inbound + 1; END IF;
    IF v_has_exm THEN v_expected_inbound := v_expected_inbound + 1; END IF;

    SELECT count(*)
    INTO v_inbound_fk_count
    FROM pg_constraint c
    WHERE c.confrelid = v_audits_oid
      AND c.contype = 'f';

    IF v_inbound_fk_count <> v_expected_inbound THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-05]: Expected % inbound FK(s) to public.audits, found %.',
            v_expected_inbound, v_inbound_fk_count;
    END IF;

    SELECT string_agg(
        format('%s.%s.%s(%s)', n.nspname, cl.relname, c.conname, pg_get_constraintdef(c.oid, true)),
        '; '
    )
    INTO v_bad_fk_summary
    FROM pg_constraint c
    JOIN pg_class cl ON cl.oid = c.conrelid
    JOIN pg_namespace n ON n.oid = cl.relnamespace
    LEFT JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = c.conkey[1]
    LEFT JOIN pg_attribute pa ON pa.attrelid = v_audits_oid AND pa.attnum = c.confkey[1]
    WHERE c.confrelid = v_audits_oid
      AND c.contype = 'f'
      AND (
          n.nspname IS DISTINCT FROM 'public'
          OR array_length(c.conkey, 1) IS DISTINCT FROM 1
          OR array_length(c.confkey, 1) IS DISTINCT FROM 1
          OR pa.attname IS DISTINCT FROM 'id'
          OR c.confupdtype NOT IN ('a', 'r')
          OR c.confmatchtype IS DISTINCT FROM 's'
          OR c.condeferrable IS TRUE
          OR c.condeferred IS TRUE
          OR c.convalidated IS NOT TRUE
          OR NOT (
              (cl.relname = 'audit_findings' AND a.attname = 'audit_id') OR
              (cl.relname = 'workflow_transitions' AND a.attname = 'audit_id') OR
              (cl.relname = 'evidence_requirement_mappings' AND a.attname = 'audit_id') OR
              (cl.relname = 'evidence_versions' AND a.attname = 'audit_id') OR
              (cl.relname = 'audits' AND a.attname = 'previous_audit_id') OR
              (v_has_cls AND cl.relname = 'audit_scope_classifications' AND a.attname = 'audit_id') OR
              (v_has_exm AND cl.relname = 'audit_scope_exemptions' AND a.attname = 'audit_id')
          )
      );

    IF v_bad_fk_summary IS NOT NULL THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-05]: Unsupported or unexpected inbound audit FK(s): %.', v_bad_fk_summary;
    END IF;

    -- [PRE-ASSERT-06] Verify zero orphan audit references across child tables
    SELECT (
        (SELECT count(*) FROM public.audit_findings af WHERE NOT EXISTS (SELECT 1 FROM public.audits a WHERE a.id = af.audit_id)) +
        (SELECT count(*) FROM public.workflow_transitions wt WHERE NOT EXISTS (SELECT 1 FROM public.audits a WHERE a.id = wt.audit_id)) +
        (SELECT count(*) FROM public.evidence_requirement_mappings erm WHERE NOT EXISTS (SELECT 1 FROM public.audits a WHERE a.id = erm.audit_id)) +
        (SELECT count(*) FROM public.evidence_versions ev WHERE ev.audit_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM public.audits a WHERE a.id = ev.audit_id)) +
        (SELECT count(*) FROM public.audits a1 WHERE a1.previous_audit_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM public.audits a2 WHERE a2.id = a1.previous_audit_id))
    ) INTO v_orphan_count;

    IF v_orphan_count <> 0 THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-06]: Found % orphan audit reference row(s).', v_orphan_count;
    END IF;

    -- [PRE-ASSERT-07] Verify existing evidence_versions hashes & technical validation status domain
    SELECT count(*) INTO v_bad_hash_count
    FROM public.evidence_versions
    WHERE sha256_hash IS NULL OR lower(btrim(sha256_hash)) !~ '^[0-9a-f]{64}$';

    IF v_bad_hash_count <> 0 THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-07]: Found % evidence_versions row(s) with invalid sha256_hash.', v_bad_hash_count;
    END IF;

    SELECT count(*) INTO v_bad_tech_status_count
    FROM public.evidence_versions
    WHERE technical_validation_status IS NULL
       OR technical_validation_status NOT IN ('PendingValidation', 'Validated', 'FailedValidation', 'Passed', 'Failed', 'Quarantined');

    IF v_bad_tech_status_count <> 0 THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-07]: Found % evidence_versions row(s) violating technical_validation_status domain.', v_bad_tech_status_count;
    END IF;

    -- [PRE-ASSERT-08] Verify iso_requirements (id, requirement_code) uniqueness baseline
    SELECT count(*) INTO v_dup_req_code_count
    FROM (
        SELECT id, requirement_code
        FROM public.iso_requirements
        GROUP BY id, requirement_code
        HAVING count(*) > 1 OR requirement_code IS NULL OR btrim(requirement_code) = ''
    ) dup;

    IF v_dup_req_code_count <> 0 THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-08]: Found % invalid or duplicate (id, requirement_code) group(s) in iso_requirements.', v_dup_req_code_count;
    END IF;

    -- [PRE-ASSERT-09] Verify clean lock & prepared transaction state
    SELECT count(*) INTO v_prepared_xact_count FROM pg_prepared_xacts WHERE database = current_database();
    IF v_prepared_xact_count <> 0 THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-09]: Found % unresolved prepared transaction(s) on %.', v_prepared_xact_count, current_database();
    END IF;

    SELECT count(*) INTO v_blocking_locks
    FROM pg_stat_activity
    WHERE datname = current_database()
      AND pid <> pg_backend_pid()
      AND wait_event_type = 'Lock';

    IF v_blocking_locks <> 0 THEN
        RAISE EXCEPTION 'PREFLIGHT_ABORT [PRE-ASSERT-09]: Detected % active Lock-waiting session(s) on %; resolve contention before DDL.',
            v_blocking_locks, current_database();
    END IF;

    RAISE NOTICE 'PREFLIGHT_PASS: All V14.1 preflight assertions passed on database "%".', current_database();
END $$;

