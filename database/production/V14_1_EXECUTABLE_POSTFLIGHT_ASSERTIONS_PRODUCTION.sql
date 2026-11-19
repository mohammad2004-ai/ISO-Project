-- =============================================================================
-- ZU-ISO-SYSTEM — V14.1 EXECUTABLE POSTFLIGHT ASSERTIONS (READ-ONLY)
-- Target Database: zu_iso_db ONLY (DBA Production Variant) (PostgreSQL 18.6)
-- Behavior: Fail-closed assertions (DO $$ ... RAISE EXCEPTION ... $$).
--           Executes zero DDL/DML modifications. Must be run immediately after V14.1.
-- =============================================================================

DO $$
DECLARE
    v_audits_oid OID;
    v_cap_ai_count INTEGER;
    v_global_fk_count INTEGER;
    v_bad_fk_count INTEGER;
    v_cls_req_updtype CHAR(1);
    v_cls_req_deltype CHAR(1);
    v_col RECORD;
    v_con RECORD;
    v_idx RECORD;
    v_trg RECORD;
    v_fn RECORD;
    v_actual_type TEXT;
    v_actual_notnull BOOLEAN;
    v_actual_default TEXT;
    v_con_relid OID;
    v_con_type CHAR(1);
    v_con_valid BOOLEAN;
    v_con_deferrable BOOLEAN;
    v_con_deferred BOOLEAN;
    v_con_keys TEXT[];
    v_con_frelid OID;
    v_con_fkeys TEXT[];
    v_con_updtype CHAR(1);
    v_con_deltype CHAR(1);
    v_con_matchtype CHAR(1);
    v_con_def TEXT;
    v_tok TEXT;
    v_idx_tbl OID;
    v_idx_am NAME;
    v_idx_valid BOOLEAN;
    v_idx_ready BOOLEAN;
    v_idx_live BOOLEAN;
    v_idx_unique BOOLEAN;
    v_idx_keys TEXT[];
    v_idx_desc BOOLEAN[];
    v_idx_pred TEXT;
    v_trg_relid OID;
    v_trg_foid OID;
    v_trg_enabled CHAR(1);
    v_trg_type SMALLINT;
    v_trg_has_when BOOLEAN;
    v_trg_cols TEXT[];
    v_fn_oid OID;
    v_fn_secdef BOOLEAN;
    v_fn_kind CHAR(1);
    v_fn_rettype OID;
    v_fn_owner NAME;
    v_fn_config TEXT[];
    v_overlap_roles TEXT;
    v_untrusted_bindings TEXT;
    v_priv_leak_count INTEGER := 0;
    v_scanner_can_exec BOOLEAN;
    v_app_can_exec BOOLEAN;
    v_scan_proc_oid OID;
    v_role TEXT;
    v_tbl TEXT;
    v_bad_rows BIGINT;
    v_cycle_rows BIGINT;
BEGIN
    -- [POST-ASSERT-01] Fail-closed Database Identity Guard
    IF current_database() IS DISTINCT FROM 'zu_iso_db' THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-01]: Current database is "%" (expected "zu_iso_db").',
            current_database();
    END IF;

    -- [POST-ASSERT-01] Fail-closed PostgreSQL Major Version Guard
    IF (current_setting('server_version_num')::integer / 10000) <> 18 THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-01]: Unsupported PostgreSQL major version % (expected 18).',
            current_setting('server_version');
    END IF;

    -- [POST-ASSERT-02] Strictly zero V15/CAP or AI tables/functions
    SELECT (
        (SELECT count(*) FROM information_schema.tables
         WHERE table_schema = 'public'
           AND (table_name IN ('audit_finding_action_events', 'audit_finding_action_projections') OR table_name LIKE 'ai_%'))
        +
        (SELECT count(*) FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
         WHERE n.nspname = 'public' AND (p.proname LIKE '%cap_event%' OR p.proname LIKE 'ai_%'))
    ) INTO v_cap_ai_count;

    IF v_cap_ai_count <> 0 THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-02]: Detected % excluded CAP or AI object(s).', v_cap_ai_count;
    END IF;

    -- [POST-ASSERT-03] Global Inbound Audit FK Inventory = 7, zero composite, RESTRICT delete, exact match/deferrability
    v_audits_oid := 'public.audits'::regclass;

    SELECT count(*),
           count(*) FILTER (
               WHERE c.confdeltype IS DISTINCT FROM 'r'
                  OR c.confupdtype NOT IN ('a', 'r')
                  OR c.confmatchtype IS DISTINCT FROM 's'
                  OR c.condeferrable IS TRUE
                  OR c.condeferred IS TRUE
                  OR c.convalidated IS NOT TRUE
                  OR array_length(c.conkey, 1) IS DISTINCT FROM 1
                  OR array_length(c.confkey, 1) IS DISTINCT FROM 1
                  OR n.nspname IS DISTINCT FROM 'public'
                  OR pg_get_constraintdef(c.oid, true) NOT LIKE 'FOREIGN KEY (%) REFERENCES %audits(id)%ON DELETE RESTRICT%'
           )
    INTO v_global_fk_count, v_bad_fk_count
    FROM pg_constraint c
    JOIN pg_class cl ON cl.oid = c.conrelid
    JOIN pg_namespace n ON n.oid = cl.relnamespace
    WHERE c.confrelid = v_audits_oid
      AND c.contype = 'f';

    IF v_global_fk_count <> 7 OR v_bad_fk_count <> 0 THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-03]: Audit inbound FK failure: count=%, non_compliant=% (expected 7, 0).',
            v_global_fk_count, v_bad_fk_count;
    END IF;

    -- [POST-ASSERT-04] Verify fk_audit_scope_class_req_composite enforces ON UPDATE RESTRICT & ON DELETE RESTRICT
    SELECT c.confupdtype, c.confdeltype
    INTO v_cls_req_updtype, v_cls_req_deltype
    FROM pg_constraint c
    WHERE c.conrelid = 'public.audit_scope_classifications'::regclass
      AND c.conname = 'fk_audit_scope_class_req_composite'
      AND c.confmatchtype = 's'
      AND c.condeferrable IS FALSE
      AND c.condeferred IS FALSE
      AND c.convalidated IS TRUE
      AND pg_get_constraintdef(c.oid, true) LIKE 'FOREIGN KEY (iso_requirement_id, requirement_code) REFERENCES %iso_requirements(id, requirement_code) ON UPDATE RESTRICT ON DELETE RESTRICT%';

    IF v_cls_req_updtype IS DISTINCT FROM 'r' OR v_cls_req_deltype IS DISTINCT FROM 'r' THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-04]: fk_audit_scope_class_req_composite has (updtype=%, deltype=%); expected (r, r) with exact RESTRICT definition.',
            v_cls_req_updtype, v_cls_req_deltype;
    END IF;

    -- [POST-ASSERT-05] Exact Column Type, Nullability, and Safe Defaults Contract
    FOR v_col IN
        SELECT * FROM (VALUES
            ('evidence_versions', 'technical_validation_status', 'character varying(50)', TRUE, '''PendingValidation''::character varying'),
            ('evidence_versions', 'validation_scanned_at_utc', 'timestamp with time zone', FALSE, NULL),
            ('evidence_versions', 'file_security_scan_status', 'character varying(50)', TRUE, '''PendingScan''::character varying'),
            ('evidence_versions', 'lifecycle_status', 'character varying(50)', TRUE, '''Active''::character varying'),
            ('evidence_versions', 'superseded_by_version_id', 'uuid', FALSE, NULL),
            ('evidence_versions', 'scanner_identity', 'character varying(150)', FALSE, NULL),
            ('evidence_versions', 'scanner_name', 'character varying(100)', FALSE, NULL),
            ('evidence_versions', 'scanner_engine_version', 'character varying(50)', FALSE, NULL),
            ('evidence_versions', 'scanner_definition_version', 'character varying(100)', FALSE, NULL),
            ('evidence_versions', 'scanned_file_sha256', 'character(64)', FALSE, NULL),
            ('evidence_versions', 'scan_report_correlation_id', 'character varying(120)', FALSE, NULL),
            ('evidence_versions', 'security_scanned_at_utc', 'timestamp with time zone', FALSE, NULL),
            ('trusted_security_scanner_identities', 'scanner_identity', 'character varying(150)', TRUE, NULL),
            ('trusted_security_scanner_identities', 'bound_db_role', 'name', TRUE, NULL),
            ('trusted_security_scanner_identities', 'approved_scanner_name', 'character varying(100)', TRUE, NULL),
            ('trusted_security_scanner_identities', 'is_active', 'boolean', TRUE, 'true'),
            ('evidence_requirement_mappings', 'sufficiency_status', 'character varying(50)', TRUE, '''NotEvaluated''::character varying'),
            ('evidence_requirement_mappings', 'mapping_operational_status', 'character varying(50)', TRUE, '''PendingScan''::character varying'),
            ('evidence_requirement_mappings', 'status_reason', 'character varying(500)', FALSE, NULL),
            ('evidence_requirement_mappings', 'is_active', 'boolean', TRUE, 'false'),
            ('evidence_security_scan_events', 'evidence_version_id', 'uuid', TRUE, NULL),
            ('evidence_security_scan_events', 'scanner_identity', 'character varying(150)', TRUE, NULL),
            ('evidence_security_scan_events', 'scanner_name', 'character varying(100)', TRUE, NULL),
            ('evidence_security_scan_events', 'scanner_engine_version', 'character varying(50)', TRUE, NULL),
            ('evidence_security_scan_events', 'scanner_definition_version', 'character varying(100)', FALSE, NULL),
            ('evidence_security_scan_events', 'scanned_at_utc', 'timestamp with time zone', TRUE, NULL),
            ('evidence_security_scan_events', 'result_received_at_utc', 'timestamp with time zone', TRUE, NULL),
            ('evidence_security_scan_events', 'created_at_utc', 'timestamp with time zone', TRUE, 'clock_timestamp()'),
            ('evidence_security_scan_events', 'scanned_file_sha256', 'character(64)', TRUE, NULL),
            ('evidence_security_scan_events', 'scan_result', 'character varying(50)', TRUE, NULL),
            ('evidence_security_scan_events', 'scan_report_correlation_id', 'character varying(120)', TRUE, NULL),
            ('evidence_security_scan_events', 'recorded_by_db_role', 'character varying(100)', TRUE, NULL),
            ('audit_scope_classifications', 'applicability_status', 'character varying(50)', TRUE, '''NotClassified''::character varying'),
            ('audit_scope_exemptions', 'decree_reference', 'character varying(200)', TRUE, NULL),
            ('catalog_ratifications', 'ratification_status', 'character varying(50)', TRUE, '''PendingRatification''::character varying'),
            ('catalog_ratifications', 'catalog_sha256_fingerprint', 'character(64)', TRUE, NULL)
        ) AS spec(tbl_name, col_name, expected_type, expected_notnull, expected_default)
    LOOP
        SELECT format_type(a.atttypid, a.atttypmod),
               a.attnotnull,
               pg_get_expr(ad.adbin, ad.adrelid)
        INTO v_actual_type, v_actual_notnull, v_actual_default
        FROM pg_attribute a
        JOIN pg_class c ON c.oid = a.attrelid
        JOIN pg_namespace n ON n.oid = c.relnamespace
        LEFT JOIN pg_attrdef ad ON ad.adrelid = a.attrelid AND ad.adnum = a.attnum
        WHERE n.nspname = 'public'
          AND c.relname = v_col.tbl_name
          AND a.attname = v_col.col_name
          AND NOT a.attisdropped;

        IF v_actual_type IS DISTINCT FROM v_col.expected_type
           OR v_actual_notnull IS DISTINCT FROM v_col.expected_notnull
           OR (v_col.expected_default IS NOT NULL AND v_actual_default IS DISTINCT FROM v_col.expected_default)
           OR (v_col.tbl_name = 'evidence_security_scan_events' AND v_col.col_name IN ('scanned_at_utc', 'result_received_at_utc') AND v_actual_default IS NOT NULL) THEN
            RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-05]: Column %.% mismatch: actual=(%, notnull=%, def=%), expected=(%, notnull=%, def=%).',
                v_col.tbl_name, v_col.col_name, v_actual_type, v_actual_notnull, v_actual_default,
                v_col.expected_type, v_col.expected_notnull, v_col.expected_default;
        END IF;
    END LOOP;

    -- [POST-ASSERT-06] Structural Catalog & Semantic Assertions for Constraints, Indexes, Triggers & Functions (P1-3)
    -- Constraints: exact catalog verification (table, type, validated, non-deferrable, key/FK columns, FK rules)
    -- plus partial semantic token assertions on normalized pg_get_constraintdef text.
    FOR v_con IN
        SELECT * FROM (VALUES
            ('chk_evidence_versions_security_scan_status', 'evidence_versions', 'c', ARRAY[]::TEXT[], NULL::TEXT, ARRAY[]::TEXT[], NULL::CHAR(1), NULL::CHAR(1),
                ARRAY['file_security_scan_status', 'PendingScan', 'Passed', 'Failed', 'Quarantined']),
            ('chk_evidence_versions_lifecycle_status', 'evidence_versions', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['lifecycle_status', 'Active', 'Superseded', 'Revoked']),
            ('chk_evidence_versions_tech_val_status', 'evidence_versions', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['technical_validation_status', 'PendingValidation', 'Validated', 'FailedValidation']),
            ('chk_evidence_versions_no_self_supersession', 'evidence_versions', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['superseded_by_version_id', 'id']),
            ('chk_evidence_versions_supersession_lifecycle_consistency', 'evidence_versions', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['Superseded', 'superseded_by_version_id']),
            ('chk_evidence_versions_failed_quarantined_not_active', 'evidence_versions', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['Failed', 'Quarantined', 'Revoked', 'Superseded']),
            ('chk_evidence_versions_scan_provenance_consistency', 'evidence_versions', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['PendingScan', 'Passed', 'Failed', 'Quarantined', 'scanner_identity', 'scanner_name', 'scanner_engine_version', 'scanned_file_sha256', 'scan_report_correlation_id', 'security_scanned_at_utc', 'sha256_hash']),
            ('uq_ev_scan_events_scanner_correlation', 'evidence_security_scan_events', 'u', ARRAY['scanner_identity', 'scan_report_correlation_id'], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['UNIQUE', 'scanner_identity', 'scan_report_correlation_id']),
            ('chk_ev_scan_events_result', 'evidence_security_scan_events', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['scan_result', 'Passed', 'Failed', 'Quarantined']),
            ('chk_ev_scan_events_identity_nonblank', 'evidence_security_scan_events', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['scanner_identity', 'scanner_name', 'scanner_engine_version']),
            ('chk_ev_scan_events_corr_nonblank', 'evidence_security_scan_events', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['scan_report_correlation_id']),
            ('chk_ev_scan_events_sha256_hex', 'evidence_security_scan_events', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['scanned_file_sha256', '^[0-9a-f]{64}$']),
            ('chk_trusted_scanner_nonblank', 'trusted_security_scanner_identities', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['scanner_identity', 'approved_scanner_name', 'bound_db_role', 'zu_iso_test_user', 'zu_iso_user']),
            ('chk_evidence_req_mappings_op_status', 'evidence_requirement_mappings', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['mapping_operational_status', 'Active', 'PendingScan', 'RevokedByRemediation', 'SupersededByRevision']),
            ('chk_evidence_req_mappings_sufficiency_status', 'evidence_requirement_mappings', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['sufficiency_status', 'NotEvaluated', 'Sufficient', 'PartiallySufficient', 'Insufficient']),
            ('chk_evidence_req_mappings_active_consistency', 'evidence_requirement_mappings', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['is_active', 'mapping_operational_status', 'Active']),
            ('uq_iso_requirements_id_code', 'iso_requirements', 'u', ARRAY['id', 'requirement_code'], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['UNIQUE', 'id', 'requirement_code']),
            ('uq_audit_scope_classification', 'audit_scope_classifications', 'u', ARRAY['audit_id', 'iso_requirement_id'], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['UNIQUE', 'audit_id', 'iso_requirement_id']),
            ('uq_audit_scope_classification_code', 'audit_scope_classifications', 'u', ARRAY['audit_id', 'requirement_code'], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['UNIQUE', 'audit_id', 'requirement_code']),
            ('chk_audit_scope_applicability_status', 'audit_scope_classifications', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['applicability_status', 'NotClassified', 'Applicable', 'NotApplicable']),
            ('chk_audit_scope_justification_required', 'audit_scope_classifications', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['NotApplicable', 'non_applicability_justification']),
            ('fk_audit_scope_class_req_composite', 'audit_scope_classifications', 'f', ARRAY['iso_requirement_id', 'requirement_code'], 'iso_requirements', ARRAY['id', 'requirement_code'], 'r'::CHAR(1), 'r'::CHAR(1),
                ARRAY['FOREIGN KEY', 'ON UPDATE RESTRICT', 'ON DELETE RESTRICT']),
            ('uq_audit_scope_exemption_audit', 'audit_scope_exemptions', 'u', ARRAY['audit_id'], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['UNIQUE', 'audit_id']),
            ('chk_audit_scope_exemption_decree', 'audit_scope_exemptions', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['decree_reference']),
            ('chk_audit_scope_exemption_justification', 'audit_scope_exemptions', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['length(btrim(justification))', '>= 10']),
            ('uq_catalog_ratification_standard', 'catalog_ratifications', 'u', ARRAY['iso_standard_id'], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['UNIQUE', 'iso_standard_id']),
            ('chk_catalog_ratification_status', 'catalog_ratifications', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['ratification_status', 'PendingRatification', 'Ratified', 'Revoked']),
            ('chk_catalog_ratification_ratified_provenance', 'catalog_ratifications', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['Ratified', 'ratification_decree_ref', 'catalog_sha256_fingerprint', '^[0-9a-fA-F]{64}$']),
            ('chk_catalog_ratification_revoked_metadata', 'catalog_ratifications', 'c', ARRAY[]::TEXT[], NULL, ARRAY[]::TEXT[], NULL, NULL,
                ARRAY['Revoked', 'revoked_at_utc', 'revocation_reason'])
        ) AS spec(conname, tblname, expected_type, expected_keys, expected_frel, expected_fkeys, expected_updtype, expected_deltype, required_tokens)
    LOOP
        SELECT c.conrelid,
               c.contype,
               c.convalidated,
               c.condeferrable,
               c.condeferred,
               COALESCE(
                   (SELECT array_agg(a.attname::TEXT ORDER BY k.ord)
                    FROM unnest(c.conkey) WITH ORDINALITY AS k(attnum, ord)
                    JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.attnum),
                   ARRAY[]::TEXT[]
               ),
               c.confrelid,
               COALESCE(
                   (SELECT array_agg(a.attname::TEXT ORDER BY k.ord)
                    FROM unnest(c.confkey) WITH ORDINALITY AS k(attnum, ord)
                    JOIN pg_attribute a ON a.attrelid = c.confrelid AND a.attnum = k.attnum),
                   ARRAY[]::TEXT[]
               ),
               c.confupdtype,
               c.confdeltype,
               c.confmatchtype,
               regexp_replace(pg_get_constraintdef(c.oid, true), '\s+', ' ', 'g')
        INTO v_con_relid, v_con_type, v_con_valid, v_con_deferrable, v_con_deferred,
             v_con_keys, v_con_frelid, v_con_fkeys, v_con_updtype, v_con_deltype, v_con_matchtype, v_con_def
        FROM pg_constraint c
        JOIN pg_namespace n ON n.oid = c.connamespace
        WHERE n.nspname = 'public'
          AND c.conname = v_con.conname;

        IF v_con_relid IS DISTINCT FROM ('public.' || v_con.tblname)::regclass
           OR v_con_type IS DISTINCT FROM v_con.expected_type
           OR v_con_valid IS NOT TRUE
           OR v_con_deferrable IS TRUE
           OR v_con_deferred IS TRUE
           OR v_con_def IS NULL THEN
            RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-06]: Constraint % on public.% missing, unvalidated, deferrable, or drifted (def="%").',
                v_con.conname, v_con.tblname, v_con_def;
        END IF;

        IF array_length(v_con.expected_keys, 1) IS NOT NULL AND v_con_keys IS DISTINCT FROM v_con.expected_keys THEN
            RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-06]: Constraint % exact key columns mismatch: actual=%, expected=%.',
                v_con.conname, v_con_keys, v_con.expected_keys;
        END IF;

        IF v_con.expected_frel IS NOT NULL THEN
            IF v_con_frelid IS DISTINCT FROM ('public.' || v_con.expected_frel)::regclass
               OR v_con_fkeys IS DISTINCT FROM v_con.expected_fkeys
               OR v_con_updtype IS DISTINCT FROM v_con.expected_updtype
               OR v_con_deltype IS DISTINCT FROM v_con.expected_deltype
               OR v_con_matchtype IS DISTINCT FROM 's' THEN
                RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-06]: FK constraint % target/columns/actions mismatch.', v_con.conname;
            END IF;
        END IF;

        FOREACH v_tok IN ARRAY v_con.required_tokens LOOP
            IF position(v_tok IN v_con_def) = 0 THEN
                RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-06]: Constraint % semantic token "%" missing from normalized definition "%".',
                    v_con.conname, v_tok, v_con_def;
            END IF;
        END LOOP;
    END LOOP;

    -- Indexes: exact table, btree method, validity/readiness/liveness, uniqueness, ordered keys, DESC flags, and predicate
    FOR v_idx IN
        SELECT * FROM (VALUES
            ('idx_evidence_versions_superseded_by', 'evidence_versions', FALSE, ARRAY['superseded_by_version_id'], ARRAY[FALSE], '(superseded_by_version_id IS NOT NULL)'),
            ('idx_ev_scan_events_version_time', 'evidence_security_scan_events', FALSE, ARRAY['evidence_version_id', 'created_at_utc', 'id'], ARRAY[FALSE, TRUE, TRUE], NULL::TEXT),
            ('idx_erm_version_operational_status', 'evidence_requirement_mappings', FALSE, ARRAY['evidence_version_id', 'mapping_operational_status', 'is_active'], ARRAY[FALSE, FALSE, FALSE], NULL::TEXT),
            ('idx_trusted_scanners_role_active', 'trusted_security_scanner_identities', FALSE, ARRAY['bound_db_role', 'is_active'], ARRAY[FALSE, FALSE], NULL::TEXT)
        ) AS spec(idxname, tblname, expected_unique, expected_keys, expected_desc, expected_pred)
    LOOP
        SELECT ix.indrelid,
               am.amname,
               ix.indisvalid,
               ix.indisready,
               ix.indislive,
               ix.indisunique,
               (SELECT array_agg(a.attname::TEXT ORDER BY k.ord)
                FROM unnest(ix.indkey) WITH ORDINALITY AS k(attnum, ord)
                JOIN pg_attribute a ON a.attrelid = ix.indrelid AND a.attnum = k.attnum),
               (SELECT array_agg(((o.opt & 1) = 1) ORDER BY o.ord)
                FROM unnest(ix.indoption) WITH ORDINALITY AS o(opt, ord)),
               btrim(regexp_replace(pg_get_expr(ix.indpred, ix.indrelid), '\s+', ' ', 'g'))
        INTO v_idx_tbl, v_idx_am, v_idx_valid, v_idx_ready, v_idx_live, v_idx_unique, v_idx_keys, v_idx_desc, v_idx_pred
        FROM pg_index ix
        JOIN pg_class c ON c.oid = ix.indexrelid
        JOIN pg_am am ON am.oid = c.relam
        JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = 'public'
          AND c.relname = v_idx.idxname;

        IF v_idx_tbl IS DISTINCT FROM ('public.' || v_idx.tblname)::regclass
           OR v_idx_am IS DISTINCT FROM 'btree'
           OR v_idx_valid IS NOT TRUE
           OR v_idx_ready IS NOT TRUE
           OR v_idx_live IS NOT TRUE
           OR v_idx_unique IS DISTINCT FROM v_idx.expected_unique
           OR v_idx_keys IS DISTINCT FROM v_idx.expected_keys
           OR v_idx_desc IS DISTINCT FROM v_idx.expected_desc
           OR v_idx_pred IS DISTINCT FROM v_idx.expected_pred THEN
            RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-06]: Index % on public.% structural mismatch (tbl=%, am=%, valid=%, ready=%, live=%, keys=%, desc=%, pred="%").',
                v_idx.idxname, v_idx.tblname, v_idx_tbl, v_idx_am, v_idx_valid, v_idx_ready, v_idx_live, v_idx_keys, v_idx_desc, v_idx_pred;
        END IF;
    END LOOP;

    -- Triggers: exact table, function OID, timing/row/event tgtype, enabled='O', absence of WHEN (tgqual IS NULL), exact update column set
    FOR v_trg IN
        SELECT * FROM (VALUES
            ('trg_a_enforce_version_quarantine_revocation', 'evidence_versions', 'fn_enforce_version_quarantine_revocation', 23::SMALLINT, ARRAY[]::TEXT[]),
            ('trg_b_enforce_evidence_version_supersession', 'evidence_versions', 'fn_enforce_evidence_version_supersession', 23::SMALLINT, ARRAY[]::TEXT[]),
            ('trg_c_cascade_version_status_to_mappings', 'evidence_versions', 'fn_cascade_version_status_to_mappings', 17::SMALLINT, ARRAY['file_security_scan_status', 'lifecycle_status']),
            ('trg_enforce_scan_event_ledger', 'evidence_security_scan_events', 'fn_enforce_scan_event_ledger', 31::SMALLINT, ARRAY[]::TEXT[]),
            ('trg_prevent_inactive_version_mapping', 'evidence_requirement_mappings', 'fn_prevent_inactive_version_mapping', 23::SMALLINT, ARRAY[]::TEXT[]),
            ('trg_enforce_ratification_immutability', 'catalog_ratifications', 'fn_enforce_ratification_immutability', 31::SMALLINT, ARRAY[]::TEXT[]),
            ('trg_protect_iso_requirement_identity', 'iso_requirements', 'fn_protect_iso_requirement_identity', 31::SMALLINT, ARRAY[]::TEXT[]),
            ('trg_protect_audit_scope_snapshot', 'audit_scope_classifications', 'fn_protect_audit_scope_snapshot', 31::SMALLINT, ARRAY[]::TEXT[]),
            ('trg_protect_audit_scope_exemption', 'audit_scope_exemptions', 'fn_protect_audit_scope_exemption', 31::SMALLINT, ARRAY[]::TEXT[])
        ) AS spec(tgname, tblname, fnname, expected_tgtype, expected_cols)
    LOOP
        SELECT tg.tgrelid,
               tg.tgfoid,
               tg.tgenabled,
               tg.tgtype,
               (tg.tgqual IS NOT NULL),
               COALESCE(
                   (SELECT array_agg(a.attname::TEXT ORDER BY a.attname)
                    FROM unnest(tg.tgattr) AS col_attnum
                    JOIN pg_attribute a ON a.attrelid = tg.tgrelid AND a.attnum = col_attnum),
                   ARRAY[]::TEXT[]
               )
        INTO v_trg_relid, v_trg_foid, v_trg_enabled, v_trg_type, v_trg_has_when, v_trg_cols
        FROM pg_trigger tg
        JOIN pg_class c ON c.oid = tg.tgrelid
        JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = 'public'
          AND NOT tg.tgisinternal
          AND tg.tgname = v_trg.tgname;

        IF v_trg_relid IS DISTINCT FROM ('public.' || v_trg.tblname)::regclass
           OR v_trg_foid IS DISTINCT FROM ('public.' || v_trg.fnname || '()')::regprocedure
           OR v_trg_enabled IS DISTINCT FROM 'O'
           OR v_trg_type IS DISTINCT FROM v_trg.expected_tgtype
           OR v_trg_has_when IS TRUE
           OR v_trg_cols IS DISTINCT FROM v_trg.expected_cols THEN
            RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-06]: Trigger % on public.% structural mismatch (relid=%, foid=%, enabled=%, tgtype=%, has_when=%, cols=%).',
                v_trg.tgname, v_trg.tblname, v_trg_relid, v_trg_foid, v_trg_enabled, v_trg_type, v_trg_has_when, v_trg_cols;
        END IF;
    END LOOP;

    -- Functions: exact identity arguments, return type, kind, SECURITY DEFINER/INVOKER, owner, pinned search_path
    FOR v_fn IN
        SELECT * FROM (VALUES
            ('fn_record_authoritative_security_scan', 'uuid, character varying, character varying, character varying, character varying, character varying, character, character varying, timestamp with time zone, timestamp with time zone, text', 'record', TRUE),
            ('fn_protect_audit_scope_snapshot', '', 'trigger', TRUE),
            ('fn_protect_audit_scope_exemption', '', 'trigger', TRUE),
            ('fn_enforce_version_quarantine_revocation', '', 'trigger', FALSE),
            ('fn_enforce_evidence_version_supersession', '', 'trigger', FALSE),
            ('fn_enforce_scan_event_ledger', '', 'trigger', FALSE),
            ('fn_prevent_inactive_version_mapping', '', 'trigger', FALSE),
            ('fn_cascade_version_status_to_mappings', '', 'trigger', FALSE),
            ('fn_enforce_ratification_immutability', '', 'trigger', FALSE),
            ('fn_protect_iso_requirement_identity', '', 'trigger', FALSE)
        ) AS spec(fnname, identity_args, expected_rettype, expected_secdef)
    LOOP
        SELECT p.oid, p.prosecdef, p.prokind, p.prorettype, r.rolname, p.proconfig
        INTO v_fn_oid, v_fn_secdef, v_fn_kind, v_fn_rettype, v_fn_owner, v_fn_config
        FROM pg_proc p
        JOIN pg_namespace n ON n.oid = p.pronamespace
        JOIN pg_roles r ON r.oid = p.proowner
        WHERE n.nspname = 'public'
          AND p.proname = v_fn.fnname
          AND oidvectortypes(p.proargtypes) = v_fn.identity_args;

        IF v_fn_oid IS NULL
           OR v_fn_secdef IS DISTINCT FROM v_fn.expected_secdef
           OR v_fn_kind IS DISTINCT FROM 'f'
           OR v_fn_rettype IS DISTINCT FROM v_fn.expected_rettype::regtype
           OR v_fn_owner IN ('zu_iso_test_user', 'zu_iso_user', 'zu_iso_scanner_service', 'PUBLIC')
           OR NOT EXISTS (
               SELECT 1
               FROM unnest(COALESCE(v_fn_config, ARRAY[]::TEXT[])) cfg
               WHERE replace(cfg, ' ', '') = 'search_path=pg_catalog,public'
           ) THEN
            RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-06]: Function public.%(%) failed security/signature verification (oid=%, secdef=%, kind=%, rettype=%, owner=%, proconfig=%).',
                v_fn.fnname, v_fn.identity_args, v_fn_oid, v_fn_secdef, v_fn_kind, v_fn_rettype, v_fn_owner, v_fn_config;
        END IF;
    END LOOP;

    -- [POST-ASSERT-07] Privilege Boundary, Transitive Role Separation & Single Scanner Path (P0-1, P0-3, P1-1, P1-3)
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
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-07]: NOLOGIN least-privilege role zu_iso_scanner_service missing or misconfigured.';
    END IF;

    -- Bidirectional transitive role separation check via pg_has_role(..., 'MEMBER' | 'USAGE' | 'SET')
    FOREACH v_role IN ARRAY ARRAY['zu_iso_test_user', 'zu_iso_user'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_role) THEN
            IF pg_has_role(v_role, 'zu_iso_scanner_service', 'MEMBER')
               OR pg_has_role(v_role, 'zu_iso_scanner_service', 'USAGE')
               OR pg_has_role(v_role, 'zu_iso_scanner_service', 'SET')
               OR pg_has_role('zu_iso_scanner_service', v_role, 'MEMBER')
               OR pg_has_role('zu_iso_scanner_service', v_role, 'USAGE')
               OR pg_has_role('zu_iso_scanner_service', v_role, 'SET') THEN
                RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-07]: Transitive/bidirectional role crossover detected between "%" and "zu_iso_scanner_service".', v_role;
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
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-07]: Indirect/nested role overlap in zu_iso_scanner_service membership tree: %.',
            v_overlap_roles;
    END IF;

    -- Verify active trusted_security_scanner_identities bound DB roles do not overlap app roles
    SELECT string_agg(t.scanner_identity || '->' || t.bound_db_role::TEXT, ', ')
    INTO v_untrusted_bindings
    FROM public.trusted_security_scanner_identities t
    LEFT JOIN pg_roles r ON r.rolname = t.bound_db_role
    WHERE t.is_active IS TRUE
      AND (
          r.oid IS NULL
          OR r.rolsuper IS TRUE
          OR NOT pg_has_role(t.bound_db_role, 'zu_iso_scanner_service', 'MEMBER')
          OR t.bound_db_role IN ('zu_iso_test_user', 'zu_iso_user', 'postgres', 'PUBLIC')
          OR (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_test_user')
              AND (pg_has_role(t.bound_db_role, 'zu_iso_test_user', 'MEMBER')
                   OR pg_has_role(t.bound_db_role, 'zu_iso_test_user', 'USAGE')
                   OR pg_has_role(t.bound_db_role, 'zu_iso_test_user', 'SET')))
          OR (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user')
              AND (pg_has_role(t.bound_db_role, 'zu_iso_user', 'MEMBER')
                   OR pg_has_role(t.bound_db_role, 'zu_iso_user', 'USAGE')
                   OR pg_has_role(t.bound_db_role, 'zu_iso_user', 'SET')))
      );

    IF v_untrusted_bindings IS NOT NULL THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-07]: Invalid or overlapping trusted_security_scanner_identities binding(s): %.',
            v_untrusted_bindings;
    END IF;

    SELECT p.oid
    INTO v_scan_proc_oid
    FROM pg_proc p
    JOIN pg_namespace n ON n.oid = p.pronamespace
    WHERE n.nspname = 'public'
      AND p.proname = 'fn_record_authoritative_security_scan'
      AND p.pronargs = 11
      AND p.pronargdefaults = 1
      AND oidvectortypes(p.proargtypes) = 'uuid, character varying, character varying, character varying, character varying, character varying, character, character varying, timestamp with time zone, timestamp with time zone, text';

    IF v_scan_proc_oid IS NULL THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-07]: Procedure fn_record_authoritative_security_scan does not exist with expected signature.';
    END IF;

    SELECT has_function_privilege('zu_iso_scanner_service', v_scan_proc_oid, 'EXECUTE')
    INTO v_scanner_can_exec;

    IF v_scanner_can_exec IS NOT TRUE THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-07]: zu_iso_scanner_service lacks EXECUTE on fn_record_authoritative_security_scan.';
    END IF;

    -- Scanner role must ONLY read and call fn_record_authoritative_security_scan; zero direct table writes
    FOREACH v_tbl IN ARRAY ARRAY[
        'public.evidence_versions',
        'public.evidence_security_scan_events',
        'public.evidence_requirement_mappings',
        'public.trusted_security_scanner_identities'
    ] LOOP
        IF has_table_privilege('zu_iso_scanner_service', v_tbl, 'INSERT')
           OR has_table_privilege('zu_iso_scanner_service', v_tbl, 'UPDATE')
           OR has_table_privilege('zu_iso_scanner_service', v_tbl, 'DELETE')
           OR has_table_privilege('zu_iso_scanner_service', v_tbl, 'TRUNCATE') THEN
            RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-07]: zu_iso_scanner_service holds unauthorized direct write privilege on %.', v_tbl;
        END IF;
    END LOOP;

    IF has_table_privilege('zu_iso_scanner_service', 'public.trusted_security_scanner_identities', 'SELECT') THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-07]: zu_iso_scanner_service must not have direct SELECT on trusted_security_scanner_identities.';
    END IF;

    FOREACH v_role IN ARRAY ARRAY['zu_iso_test_user', 'zu_iso_user'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_role) THEN
            IF has_column_privilege(v_role, 'public.evidence_versions', 'file_security_scan_status', 'UPDATE')
               OR has_column_privilege(v_role, 'public.evidence_versions', 'scanner_identity', 'UPDATE')
               OR has_column_privilege(v_role, 'public.evidence_versions', 'scanner_name', 'UPDATE')
               OR has_column_privilege(v_role, 'public.evidence_versions', 'scanner_engine_version', 'UPDATE')
               OR has_column_privilege(v_role, 'public.evidence_versions', 'scanner_definition_version', 'UPDATE')
               OR has_column_privilege(v_role, 'public.evidence_versions', 'scanned_file_sha256', 'UPDATE')
               OR has_column_privilege(v_role, 'public.evidence_versions', 'scan_report_correlation_id', 'UPDATE')
               OR has_column_privilege(v_role, 'public.evidence_versions', 'security_scanned_at_utc', 'UPDATE')
               OR NOT has_column_privilege(v_role, 'public.evidence_versions', 'validation_scanned_at_utc', 'UPDATE')
               OR has_table_privilege(v_role, 'public.evidence_security_scan_events', 'INSERT')
               OR has_table_privilege(v_role, 'public.evidence_security_scan_events', 'UPDATE')
               OR has_table_privilege(v_role, 'public.evidence_security_scan_events', 'DELETE')
               OR has_table_privilege(v_role, 'public.trusted_security_scanner_identities', 'SELECT')
               OR has_table_privilege(v_role, 'public.trusted_security_scanner_identities', 'INSERT')
               OR has_table_privilege(v_role, 'public.trusted_security_scanner_identities', 'UPDATE')
               OR has_table_privilege(v_role, 'public.trusted_security_scanner_identities', 'DELETE')
               OR has_table_privilege(v_role, 'public.catalog_ratifications', 'DELETE')
               OR has_table_privilege(v_role, 'public.catalog_ratifications', 'TRUNCATE')
               OR has_table_privilege(v_role, 'public.audit_scope_classifications', 'DELETE')
               OR has_table_privilege(v_role, 'public.audit_scope_classifications', 'TRUNCATE')
               OR has_table_privilege(v_role, 'public.audit_scope_exemptions', 'UPDATE')
               OR has_table_privilege(v_role, 'public.audit_scope_exemptions', 'DELETE')
               OR has_table_privilege(v_role, 'public.audit_scope_exemptions', 'TRUNCATE') THEN
                v_priv_leak_count := v_priv_leak_count + 1;
            END IF;

            SELECT has_function_privilege(v_role, v_scan_proc_oid, 'EXECUTE')
            INTO v_app_can_exec;

            IF v_app_can_exec IS TRUE THEN
                v_priv_leak_count := v_priv_leak_count + 1;
            END IF;
        END IF;
    END LOOP;

    IF v_priv_leak_count <> 0 THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-07]: Privilege boundary leak detected across ordinary application role(s).';
    END IF;

    -- [POST-ASSERT-08] Live Data Invariants & Authoritative Event-Ingestion Consistency (P1-4, P1-5)
    SELECT count(*) INTO v_bad_rows
    FROM public.evidence_requirement_mappings m
    JOIN public.evidence_versions ev ON ev.id = m.evidence_version_id
    WHERE (m.is_active IS TRUE OR m.mapping_operational_status = 'Active')
      AND (
          ev.file_security_scan_status IS DISTINCT FROM 'Passed'
          OR ev.lifecycle_status IS DISTINCT FROM 'Active'
          OR (ev.audit_id IS NOT NULL AND ev.audit_id IS DISTINCT FROM m.audit_id)
      );

    IF v_bad_rows <> 0 THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-08]: Found % active mapping(s) referencing unscanned, non-Passed, revoked/superseded, or cross-audit version.', v_bad_rows;
    END IF;

    -- Latest authoritative recorded event determined by DB ingestion order (created_at_utc DESC, id DESC)
    SELECT count(*) INTO v_bad_rows
    FROM public.evidence_versions ev
    LEFT JOIN LATERAL (
        SELECT se.*
        FROM public.evidence_security_scan_events se
        WHERE se.evidence_version_id = ev.id
        ORDER BY se.created_at_utc DESC, se.id DESC
        LIMIT 1
    ) latest ON TRUE
    WHERE ev.file_security_scan_status IN ('Passed', 'Failed', 'Quarantined')
      AND (
          latest.id IS NULL
          OR latest.scan_result IS DISTINCT FROM ev.file_security_scan_status
          OR latest.scanner_identity IS DISTINCT FROM ev.scanner_identity
          OR latest.scanned_file_sha256 IS DISTINCT FROM lower(ev.sha256_hash)
          OR latest.scanned_file_sha256 IS DISTINCT FROM ev.scanned_file_sha256
          OR latest.scan_report_correlation_id IS DISTINCT FROM ev.scan_report_correlation_id
          OR latest.scanner_name IS DISTINCT FROM ev.scanner_name
          OR latest.scanner_engine_version IS DISTINCT FROM ev.scanner_engine_version
          OR latest.scanner_definition_version IS DISTINCT FROM ev.scanner_definition_version
          OR latest.scanned_at_utc IS DISTINCT FROM ev.security_scanned_at_utc
          OR latest.result_received_at_utc IS NULL
          OR latest.created_at_utc IS NULL
          OR btrim(COALESCE(latest.recorded_by_db_role::TEXT, '')) = ''
      );

    IF v_bad_rows <> 0 THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-08]: Found % scanned evidence version(s) inconsistent with latest evidence_security_scan_events record.', v_bad_rows;
    END IF;

    SELECT count(*) INTO v_bad_rows
    FROM public.evidence_versions ev
    WHERE ev.file_security_scan_status IN ('Failed', 'Quarantined')
      AND ev.lifecycle_status = 'Active';

    IF v_bad_rows <> 0 THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-08]: Found % Failed/Quarantined evidence version(s) still Active.', v_bad_rows;
    END IF;

    WITH RECURSIVE walk AS (
        SELECT id, superseded_by_version_id, ARRAY[id] AS path, FALSE AS is_cycle
        FROM public.evidence_versions
        WHERE superseded_by_version_id IS NOT NULL
        UNION ALL
        SELECT ev.id, ev.superseded_by_version_id, w.path || ev.id, (ev.id = ANY(w.path))
        FROM public.evidence_versions ev
        JOIN walk w ON ev.id = w.superseded_by_version_id
        WHERE NOT w.is_cycle AND w.superseded_by_version_id IS NOT NULL
    )
    SELECT count(*) INTO v_cycle_rows FROM walk WHERE is_cycle;

    IF v_cycle_rows <> 0 THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-08]: Detected % cycle(s) in evidence_versions supersession graph.', v_cycle_rows;
    END IF;

    SELECT count(*) INTO v_bad_rows
    FROM public.catalog_ratifications
    WHERE ratification_status = 'Ratified'
      AND (
          length(btrim(COALESCE(ratification_decree_ref, ''))) < 3
          OR upper(btrim(ratification_decree_ref)) IN ('PENDING', 'TBD', 'N/A', 'NONE')
          OR catalog_sha256_fingerprint !~ '^[0-9a-f]{64}$'
      );

    IF v_bad_rows <> 0 THEN
        RAISE EXCEPTION 'POSTFLIGHT_ABORT [POST-ASSERT-08]: Found % invalid Ratified record(s) in catalog_ratifications.', v_bad_rows;
    END IF;

    RAISE NOTICE 'POSTFLIGHT_PASS: All V14.1 structural, privilege, FK, and data-invariant assertions passed on "%".', current_database();
END $$;
