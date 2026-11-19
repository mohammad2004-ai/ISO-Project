-- ==============================================================================
-- ZU-ISO-System — Task 02-A.12: Definitive Pure SQL Hardened Rollback Script
-- Target Database: PostgreSQL 18+ (zu_iso_db / zu_iso_test_db)
-- Execution Environment: Npgsql / ADO.NET / EF Core / psql (Pure SQL Payload)
-- Objective: Safely Revert the 4 Audit Constraints to Legacy CASCADE/SET NULL
--
-- CRITICAL SAFETY GUARANTEES:
-- 1. Correct Statement Sequencing: lock_timeout established BEFORE advisory lock
-- 2. Two-Key Transactional Advisory Lock: pg_advisory_xact_lock(21001, 202602)
-- 3. Comprehensive Outbound-FK Preflight: Inspects all outbound FKs on target columns (Defect A)
-- 4. Rejection of Rogue Outbound FKs: Rejects FKs pointing to wrong principal relations (e.g. archive.audits)
-- 5. Rejection of Duplicate & Composite FKs: Enforces exactly 1 single-column canonical FK per target column
-- 6. Idempotent Pre-Rollback Check: Bypasses DDL if schema is already rolled back
-- 7. Pre-Rollback Hardened State Assertion: Confirms hardened RESTRICT before reverting
-- 8. Zero-Touch on evidence_versions: Retained as RESTRICT, never altered or locked
-- 9. Outbound Inspection on evidence_versions: Proves EV is unchanged and compliant
-- 10. Global Inbound FK Verification: Verifies exact total across all schemas (v_global_fk_count = 5)
-- 11. Two-Stage Nullability Verification: Pre-lock check on 5 tables AND post-lock re-check on 4 tables
-- 12. Exhaustive Post-Rollback Verification: Asserts exact canonical status and absence of extra FKs
-- ==============================================================================

BEGIN;

-- ------------------------------------------------------------------------------
-- 1. Fast-Fail Safety Parameters
-- ------------------------------------------------------------------------------
-- CRITICAL ORDERING: lock_timeout and statement_timeout MUST be established
-- BEFORE acquiring the transactional advisory lock to prevent indefinite hangs.
SET LOCAL lock_timeout = '3s';
SET LOCAL statement_timeout = '15s';

-- ------------------------------------------------------------------------------
-- 2. Concurrency Synchronization: Two-Key Transactional Advisory Lock
-- ------------------------------------------------------------------------------
SELECT pg_advisory_xact_lock(21001, 202602);

-- ------------------------------------------------------------------------------
-- 3. Phase 1: Pre-Rollback Verification & Idempotency Check
-- ------------------------------------------------------------------------------
DO $$
DECLARE
    v_audits_oid OID;
    v_wt_oid OID;
    v_af_oid OID;
    v_erm_oid OID;
    v_ev_oid OID;
    v_post_audits_oid OID;
    v_post_wt_oid OID;
    v_post_af_oid OID;
    v_post_erm_oid OID;
    v_post_ev_oid OID;
    v_global_fk_count INTEGER;
    v_unexpected_fk_count INTEGER;
    v_ev_fk_count INTEGER;
    v_col_fk_count INTEGER;
    v_already_rolled_back BOOLEAN := TRUE;
    chk_con RECORD;
    rec RECORD;
    existing_con RECORD;
    manifest_all CURSOR FOR
        SELECT v_wt_oid AS dep_oid, 'workflow_transitions'::text AS tbl, 'audit_id'::text AS col, 'workflow_transitions_audit_id_fkey'::text AS expected_name, 'c'::char AS legacy_del, TRUE AS is_not_null
        UNION ALL SELECT v_af_oid, 'audit_findings', 'audit_id', 'audit_findings_audit_id_fkey', 'c', TRUE
        UNION ALL SELECT v_erm_oid, 'evidence_requirement_mappings', 'audit_id', 'evidence_requirement_mappings_audit_id_fkey', 'c', TRUE
        UNION ALL SELECT v_audits_oid, 'audits', 'previous_audit_id', 'audits_previous_audit_id_fkey', 'n', FALSE
        UNION ALL SELECT v_ev_oid, 'evidence_versions', 'audit_id', 'evidence_versions_audit_id_fkey', 'r', FALSE;
    manifest_mutables CURSOR FOR
        SELECT v_wt_oid AS dep_oid, 'workflow_transitions'::text AS tbl, 'audit_id'::text AS col, 'workflow_transitions_audit_id_fkey'::text AS expected_name, 'c'::char AS legacy_del, TRUE AS is_not_null
        UNION ALL SELECT v_af_oid, 'audit_findings', 'audit_id', 'audit_findings_audit_id_fkey', 'c', TRUE
        UNION ALL SELECT v_erm_oid, 'evidence_requirement_mappings', 'audit_id', 'evidence_requirement_mappings_audit_id_fkey', 'c', TRUE
        UNION ALL SELECT v_audits_oid, 'audits', 'previous_audit_id', 'audits_previous_audit_id_fkey', 'n', FALSE;
BEGIN
    SELECT c.oid INTO STRICT v_audits_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'audits' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_wt_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'workflow_transitions' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_af_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'audit_findings' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_erm_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'evidence_requirement_mappings' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_ev_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'evidence_versions' AND c.relkind = 'r';

    -- 3.1 Stage 1: Pre-Lock Column Nullability Verification across all 5 tables
    FOR rec IN manifest_all LOOP
        IF NOT EXISTS (
            SELECT 1 FROM pg_attribute
            WHERE attrelid = rec.dep_oid AND attname = rec.col AND attnotnull = rec.is_not_null
        ) THEN
            RAISE EXCEPTION 'PRE-ROLLBACK FAILED (PRE-LOCK): Column public.%.% nullability mismatch (expected attnotnull=%).',
                rec.tbl, rec.col, rec.is_not_null;
        END IF;
    END LOOP;

    -- 3.2 Comprehensive Outbound-FK Preflight on all 5 tables (Defect A Remediation)
    -- Inspects every foreign key originating from each dependent table using relation OIDs and column arrays.
    FOR rec IN manifest_all LOOP
        v_col_fk_count := 0;

        FOR existing_con IN
            SELECT
                con.conname,
                con.confrelid,
                con.confdeltype,
                con.confupdtype,
                con.confmatchtype,
                con.convalidated,
                con.condeferrable,
                con.condeferred,
                (
                    SELECT array_agg(a.attname::text ORDER BY k.ord)
                    FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
                    JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
                ) AS actual_dep_cols,
                (
                    SELECT array_agg(a.attname::text ORDER BY fk.ord)
                    FROM unnest(con.confkey) WITH ORDINALITY AS fk(attnum, ord)
                    JOIN pg_attribute a ON a.attrelid = con.confrelid AND a.attnum = fk.attnum
                ) AS actual_pri_cols
            FROM pg_constraint con
            WHERE con.contype = 'f' AND con.conrelid = rec.dep_oid
        LOOP
            -- Check if target column participates in this foreign key:
            IF rec.col = ANY(existing_con.actual_dep_cols) THEN
                v_col_fk_count := v_col_fk_count + 1;

                -- 1. Reject Composite Foreign Key involving the target column (Item 6)
                IF array_length(existing_con.actual_dep_cols, 1) > 1 THEN
                    RAISE EXCEPTION 'PRE-ROLLBACK FAILED: Composite foreign key "%" on public.% contains column "%" (referencing columns: %), which is not authorized.',
                        existing_con.conname, rec.tbl, rec.col, existing_con.actual_dep_cols;
                END IF;

                -- 2. Reject Foreign Key pointing to any principal relation other than exact public.audits OID (Item 7)
                IF existing_con.confrelid <> v_audits_oid THEN
                    RAISE EXCEPTION 'PRE-ROLLBACK FAILED: Outbound foreign key "%" on public.% column "%" references unexpected principal relation OID % (expected public.audits OID %).',
                        existing_con.conname, rec.tbl, rec.col, existing_con.confrelid, v_audits_oid;
                END IF;

                -- 3. Reject Foreign Key referencing columns other than canonical (id) (Item 8)
                IF existing_con.actual_pri_cols <> ARRAY['id']::text[] THEN
                    RAISE EXCEPTION 'PRE-ROLLBACK FAILED: Outbound foreign key "%" on public.% column "%" references columns %, expected ["id"].',
                        existing_con.conname, rec.tbl, rec.col, existing_con.actual_pri_cols;
                END IF;

                -- 4. Reject Non-Canonical Constraint Name (Item 11)
                IF existing_con.conname <> rec.expected_name THEN
                    RAISE EXCEPTION 'PRE-ROLLBACK FAILED: Foreign key on public.%.% has unexpected constraint name "%" (expected "%").',
                        rec.tbl, rec.col, existing_con.conname, rec.expected_name;
                END IF;

                -- 5. Reject Invalid Constraint Flags (Item 11)
                IF existing_con.confupdtype <> 'a' OR existing_con.confmatchtype <> 's' OR
                   existing_con.convalidated IS NOT TRUE OR existing_con.condeferrable IS NOT FALSE OR existing_con.condeferred IS NOT FALSE THEN
                    RAISE EXCEPTION 'PRE-ROLLBACK FAILED: Constraint "%" on public.%.% has non-compliant catalog properties (upd=%, match=%, valid=%, deferrable=%, deferred=%).',
                        existing_con.conname, rec.tbl, rec.col, existing_con.confupdtype, existing_con.confmatchtype, existing_con.convalidated, existing_con.condeferrable, existing_con.condeferred;
                END IF;
            END IF;
        END LOOP;

        -- Require exactly one foreign key on the target column (Items 9 & 10)
        IF v_col_fk_count <> 1 THEN
            RAISE EXCEPTION 'PRE-ROLLBACK FAILED: Expected exactly 1 foreign key involving column public.%.%, found %.',
                rec.tbl, rec.col, v_col_fk_count;
        END IF;
    END LOOP;

    -- 3.3 Detect any foreign key referencing public.audits originating outside the 5 approved tables
    SELECT count(*) INTO v_unexpected_fk_count
    FROM pg_constraint con
    WHERE con.contype = 'f'
      AND con.confrelid = v_audits_oid
      AND con.conrelid NOT IN (v_wt_oid, v_af_oid, v_erm_oid, v_audits_oid, v_ev_oid);

    IF v_unexpected_fk_count > 0 THEN
        RAISE EXCEPTION 'PRE-ROLLBACK FAILED: Found % foreign keys referencing public.audits outside the approved tables.', v_unexpected_fk_count;
    END IF;

    -- 3.4 Global Inbound Count Assertion: Exactly 5 foreign keys referencing public.audits globally
    SELECT count(*) INTO v_global_fk_count
    FROM pg_constraint con
    WHERE con.contype = 'f' AND con.confrelid = v_audits_oid;

    IF v_global_fk_count <> 5 THEN
        RAISE EXCEPTION 'PRE-ROLLBACK FAILED: Expected exactly 5 global foreign keys referencing public.audits, found %.', v_global_fk_count;
    END IF;

    -- 3.5 Check if schema is already in legacy baseline state (Zero-DDL Idempotency)
    FOR rec IN manifest_mutables LOOP
        SELECT count(*) INTO v_col_fk_count
        FROM pg_constraint con
        WHERE con.contype = 'f'
          AND con.conrelid = rec.dep_oid
          AND con.confrelid = v_audits_oid
          AND con.conname = rec.expected_name
          AND con.confdeltype = rec.legacy_del
          AND con.confupdtype = 'a'
          AND con.confmatchtype = 's'
          AND con.convalidated IS TRUE
          AND con.condeferrable IS FALSE
          AND con.condeferred IS FALSE
          AND (
              SELECT array_agg(a.attname::text ORDER BY k.ord)
              FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
              JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
          ) = ARRAY[rec.col]::text[]
          AND (
              SELECT array_agg(a.attname::text ORDER BY fk.ord)
              FROM unnest(con.confkey) WITH ORDINALITY AS fk(attnum, ord)
              JOIN pg_attribute a ON a.attrelid = con.confrelid AND a.attnum = fk.attnum
          ) = ARRAY['id']::text[];

        IF v_col_fk_count <> 1 THEN
            v_already_rolled_back := FALSE;
            EXIT;
        END IF;
    END LOOP;

    -- Also verify evidence_versions is RESTRICT
    IF NOT EXISTS (
        SELECT 1
        FROM pg_constraint con
        WHERE con.contype = 'f'
          AND con.conrelid = v_ev_oid
          AND con.confrelid = v_audits_oid
          AND con.conname = 'evidence_versions_audit_id_fkey'
          AND con.confdeltype = 'r'
          AND con.confupdtype = 'a'
          AND con.confmatchtype = 's'
          AND con.convalidated IS TRUE
          AND con.condeferrable IS FALSE
          AND con.condeferred IS FALSE
          AND (
              SELECT array_agg(a.attname::text ORDER BY k.ord)
              FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
              JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
          ) = ARRAY['audit_id']::text[]
          AND (
              SELECT array_agg(a.attname::text ORDER BY fk.ord)
              FROM unnest(con.confkey) WITH ORDINALITY AS fk(attnum, ord)
              JOIN pg_attribute a ON a.attrelid = con.confrelid AND a.attnum = fk.attnum
          ) = ARRAY['id']::text[]
    ) THEN
        v_already_rolled_back := FALSE;
    END IF;

    IF v_already_rolled_back THEN
        PERFORM set_config('zu_iso.rollback_already_compliant', 'true', true);
        RAISE NOTICE 'ZERO-DDL PREFLIGHT SUCCESS: Schema is already in legacy baseline state. Bypassing Phase 2.';
        RETURN;
    END IF;

    -- 3.6 Assert Hardened RESTRICT State on all 4 mutable tables before allowing revert
    FOR rec IN manifest_mutables LOOP
        SELECT count(*) INTO v_col_fk_count
        FROM pg_constraint con
        WHERE con.contype = 'f'
          AND con.conrelid = rec.dep_oid
          AND con.confrelid = v_audits_oid
          AND con.conname = rec.expected_name
          AND con.confdeltype = 'r'
          AND con.confupdtype = 'a'
          AND con.confmatchtype = 's'
          AND con.convalidated IS TRUE
          AND con.condeferrable IS FALSE
          AND con.condeferred IS FALSE
          AND (
              SELECT array_agg(a.attname::text ORDER BY k.ord)
              FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
              JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
          ) = ARRAY[rec.col]::text[]
          AND (
              SELECT array_agg(a.attname::text ORDER BY fk.ord)
              FROM unnest(con.confkey) WITH ORDINALITY AS fk(attnum, ord)
              JOIN pg_attribute a ON a.attrelid = con.confrelid AND a.attnum = fk.attnum
          ) = ARRAY['id']::text[];

        IF v_col_fk_count <> 1 THEN
            RAISE EXCEPTION 'PRE-ROLLBACK FAILED: Constraint "%" on public.% is not in the expected hardened RESTRICT state. Refusing to roll back unknown state.',
                rec.expected_name, rec.tbl;
        END IF;
    END LOOP;

    PERFORM set_config('zu_iso.rollback_already_compliant', 'false', true);
    RAISE NOTICE 'PRE-ROLLBACK AUDIT COMPLETE: Hardened RESTRICT state verified across all constraints. Proceeding to Phase 2.';
END $$;

-- ------------------------------------------------------------------------------
-- 4. Phase 2: DDL Rollback Execution (Bypassed if already compliant)
-- ------------------------------------------------------------------------------
DO $$
DECLARE
    v_is_compliant BOOLEAN;
    v_audits_oid OID;
    v_wt_oid OID;
    v_af_oid OID;
    v_erm_oid OID;
    v_ev_oid OID;
    v_post_audits_oid OID;
    v_post_wt_oid OID;
    v_post_af_oid OID;
    v_post_erm_oid OID;
    v_post_ev_oid OID;
    v_orphan_count INTEGER;
    v_global_fk_count INTEGER;
    v_unexpected_fk_count INTEGER;
    v_ev_fk_count INTEGER;
    v_col_fk_count INTEGER;
    rec RECORD;
    chk_con RECORD;
    existing_con RECORD;
    manifest_mutables CURSOR FOR
        SELECT v_wt_oid AS dep_oid, 'workflow_transitions'::text AS tbl, 'audit_id'::text AS col, 'workflow_transitions_audit_id_fkey'::text AS expected_name, 'c'::char AS legacy_del, TRUE AS is_not_null
        UNION ALL SELECT v_af_oid, 'audit_findings', 'audit_id', 'audit_findings_audit_id_fkey', 'c', TRUE
        UNION ALL SELECT v_erm_oid, 'evidence_requirement_mappings', 'audit_id', 'evidence_requirement_mappings_audit_id_fkey', 'c', TRUE
        UNION ALL SELECT v_audits_oid, 'audits', 'previous_audit_id', 'audits_previous_audit_id_fkey', 'n', FALSE;
    manifest_all CURSOR FOR
        SELECT v_wt_oid AS dep_oid, 'workflow_transitions'::text AS tbl, 'audit_id'::text AS col, 'workflow_transitions_audit_id_fkey'::text AS expected_name, 'c'::char AS legacy_del, TRUE AS is_not_null
        UNION ALL SELECT v_af_oid, 'audit_findings', 'audit_id', 'audit_findings_audit_id_fkey', 'c', TRUE
        UNION ALL SELECT v_erm_oid, 'evidence_requirement_mappings', 'audit_id', 'evidence_requirement_mappings_audit_id_fkey', 'c', TRUE
        UNION ALL SELECT v_audits_oid, 'audits', 'previous_audit_id', 'audits_previous_audit_id_fkey', 'n', FALSE
        UNION ALL SELECT v_ev_oid, 'evidence_versions', 'audit_id', 'evidence_versions_audit_id_fkey', 'r', FALSE;
BEGIN
    v_is_compliant := current_setting('zu_iso.rollback_already_compliant', true)::boolean;
    IF v_is_compliant THEN
        RETURN;
    END IF;

    -- 4.1 Resolve OIDs
    SELECT c.oid INTO STRICT v_audits_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'audits' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_wt_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'workflow_transitions' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_af_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'audit_findings' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_erm_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'evidence_requirement_mappings' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_ev_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'evidence_versions' AND c.relkind = 'r';

    -- 4.2 Stage 1: Pre-Lock Fast-Fail Nullability Check across all 5 tables
    FOR rec IN manifest_all LOOP
        IF NOT EXISTS (
            SELECT 1 FROM pg_attribute
            WHERE attrelid = rec.dep_oid AND attname = rec.col AND attnotnull = rec.is_not_null
        ) THEN
            RAISE EXCEPTION 'PRE-ROLLBACK FAILED (PRE-LOCK): Column public.%.% nullability mismatch (expected attnotnull=%).',
                rec.tbl, rec.col, rec.is_not_null;
        END IF;
    END LOOP;

    -- 4.3 Precondition: Detect any Composite Foreign Key involving the target column across all 5 tables
    FOR rec IN manifest_all LOOP
        FOR existing_con IN
            SELECT
                con.conname,
                (
                    SELECT array_agg(a.attname::text ORDER BY k.ord)
                    FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
                    JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
                ) AS actual_dep_cols
            FROM pg_constraint con
            WHERE con.contype = 'f' AND con.conrelid = rec.dep_oid
        LOOP
            IF rec.col = ANY(existing_con.actual_dep_cols) AND array_length(existing_con.actual_dep_cols, 1) > 1 THEN
                RAISE EXCEPTION 'PRE-ROLLBACK FAILED: Composite foreign key "%" on public.% contains column "%" (columns: %), which is not authorized.',
                    existing_con.conname, rec.tbl, rec.col, existing_con.actual_dep_cols;
            END IF;
        END LOOP;
    END LOOP;

    -- 4.4 Explicit Pre-DDL Catalog Verification for public.evidence_versions
    SELECT count(*) INTO v_ev_fk_count
    FROM pg_constraint con
    WHERE con.contype = 'f'
      AND con.conrelid = v_ev_oid
      AND (
          SELECT array_agg(a.attname::text ORDER BY k.ord)
          FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
          JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
      ) = ARRAY['audit_id']::text[];

    IF v_ev_fk_count <> 1 THEN
        RAISE EXCEPTION 'PRE-ROLLBACK FAILED: Expected exactly 1 foreign key on public.evidence_versions.audit_id, found %.', v_ev_fk_count;
    END IF;

    IF NOT EXISTS (
        SELECT 1
        FROM pg_constraint con
        WHERE con.contype = 'f'
          AND con.conrelid = v_ev_oid
          AND con.confrelid = v_audits_oid
          AND con.conname = 'evidence_versions_audit_id_fkey'
          AND con.confdeltype = 'r'
          AND con.confupdtype = 'a'
          AND con.confmatchtype = 's'
          AND con.convalidated IS TRUE
          AND con.condeferrable IS FALSE
          AND con.condeferred IS FALSE
          AND (
              SELECT array_agg(a.attname::text ORDER BY k.ord)
              FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
              JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
          ) = ARRAY['audit_id']::text[]
          AND (
              SELECT array_agg(a.attname::text ORDER BY fk.ord)
              FROM unnest(con.confkey) WITH ORDINALITY AS fk(attnum, ord)
              JOIN pg_attribute a ON a.attrelid = con.confrelid AND a.attnum = fk.attnum
          ) = ARRAY['id']::text[]
    ) THEN
        RAISE EXCEPTION 'PRE-ROLLBACK FAILED: Canonical constraint evidence_versions_audit_id_fkey on public.evidence_versions is missing, invalid, or not RESTRICT.';
    END IF;

    -- 4.5 Operational Check: Advisory check for active long-running queries (> 10s)
    IF EXISTS (
        SELECT 1 FROM pg_stat_activity
        WHERE pid <> pg_backend_pid()
          AND state = 'active'
          AND now() - query_start > interval '10 seconds'
          AND query ILIKE '%audits%'
    ) THEN
        RAISE WARNING 'OPERATIONAL NOTICE: Long-running queries (>10s) detected on audits relations. Lock acquisition may queue.';
    END IF;

    -- 4.6 Deterministic Table Locking in Alphabetical Order strictly on the 4 Mutable Tables
    -- EVIDENCE_VERSIONS IS STRICTLY EXCLUDED UNDER THE ZERO-TOUCH CONTRACT
    LOCK TABLE public.audit_findings IN ACCESS EXCLUSIVE MODE;
    LOCK TABLE public.audits IN ACCESS EXCLUSIVE MODE;
    LOCK TABLE public.evidence_requirement_mappings IN ACCESS EXCLUSIVE MODE;
    LOCK TABLE public.workflow_transitions IN ACCESS EXCLUSIVE MODE;

    -- 4.6.1 Mandatory Post-Lock Relation OID Identity Re-Resolution (Task 02-A.23 Workstream A)
    -- Under acquired ACCESS EXCLUSIVE locks, re-query pg_class to guarantee no concurrent DDL replaced any relation.
    SELECT c.oid INTO STRICT v_post_audits_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'audits' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_post_wt_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'workflow_transitions' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_post_af_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'audit_findings' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_post_erm_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'evidence_requirement_mappings' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_post_ev_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'evidence_versions' AND c.relkind = 'r';

    IF v_post_audits_oid <> v_audits_oid THEN
        RAISE EXCEPTION 'POST-LOCK OID MISMATCH: public.audits OID changed post-lock (pre: %, post: %)', v_audits_oid, v_post_audits_oid;
    END IF;
    IF v_post_wt_oid <> v_wt_oid THEN
        RAISE EXCEPTION 'POST-LOCK OID MISMATCH: public.workflow_transitions OID changed post-lock (pre: %, post: %)', v_wt_oid, v_post_wt_oid;
    END IF;
    IF v_post_af_oid <> v_af_oid THEN
        RAISE EXCEPTION 'POST-LOCK OID MISMATCH: public.audit_findings OID changed post-lock (pre: %, post: %)', v_af_oid, v_post_af_oid;
    END IF;
    IF v_post_erm_oid <> v_erm_oid THEN
        RAISE EXCEPTION 'POST-LOCK OID MISMATCH: public.evidence_requirement_mappings OID changed post-lock (pre: %, post: %)', v_erm_oid, v_post_erm_oid;
    END IF;
    IF v_post_ev_oid <> v_ev_oid THEN
        RAISE EXCEPTION 'POST-LOCK OID MISMATCH: public.evidence_versions OID changed post-lock (pre: %, post: %)', v_ev_oid, v_post_ev_oid;
    END IF;
    RAISE NOTICE 'POST-LOCK OID VERIFICATION SUCCESS: All 5 relation OIDs verified identical post-lock in rollback.';

    -- 4.7 Stage 2: Post-Lock Nullability Re-Check Under Acquired Lock on 4 Mutable Tables
    FOR rec IN manifest_mutables LOOP
        IF NOT EXISTS (
            SELECT 1 FROM pg_attribute
            WHERE attrelid = rec.dep_oid AND attname = rec.col AND attnotnull = rec.is_not_null
        ) THEN
            RAISE EXCEPTION 'POST-LOCK INTEGRITY FAILURE: Column public.%.% nullability was altered prior to lock acquisition.',
                rec.tbl, rec.col;
        END IF;
    END LOOP;

    -- 4.8 Data Precondition: Verify zero orphaned rows across all 5 relationships
    SELECT count(*) INTO v_orphan_count FROM public.workflow_transitions wt LEFT JOIN public.audits a ON wt.audit_id = a.id WHERE a.id IS NULL;
    IF v_orphan_count > 0 THEN RAISE EXCEPTION 'PRECONDITION FAILED: Found % orphaned workflow_transitions records.', v_orphan_count; END IF;

    SELECT count(*) INTO v_orphan_count FROM public.audit_findings af LEFT JOIN public.audits a ON af.audit_id = a.id WHERE a.id IS NULL;
    IF v_orphan_count > 0 THEN RAISE EXCEPTION 'PRECONDITION FAILED: Found % orphaned audit_findings records.', v_orphan_count; END IF;

    SELECT count(*) INTO v_orphan_count FROM public.evidence_requirement_mappings erm LEFT JOIN public.audits a ON erm.audit_id = a.id WHERE a.id IS NULL;
    IF v_orphan_count > 0 THEN RAISE EXCEPTION 'PRECONDITION FAILED: Found % orphaned evidence_requirement_mappings records.', v_orphan_count; END IF;

    SELECT count(*) INTO v_orphan_count FROM public.audits a1 LEFT JOIN public.audits a2 ON a1.previous_audit_id = a2.id WHERE a1.previous_audit_id IS NOT NULL AND a2.id IS NULL;
    IF v_orphan_count > 0 THEN RAISE EXCEPTION 'PRECONDITION FAILED: Found % orphaned previous_audit_id references.', v_orphan_count; END IF;

    SELECT count(*) INTO v_orphan_count FROM public.evidence_versions ev LEFT JOIN public.audits a ON ev.audit_id = a.id WHERE ev.audit_id IS NOT NULL AND a.id IS NULL;
    IF v_orphan_count > 0 THEN RAISE EXCEPTION 'PRECONDITION FAILED: Found % orphaned evidence_versions.audit_id references.', v_orphan_count; END IF;

    -- 4.9 Global Inbound Guard: Reject any unexpected foreign keys referencing public.audits
    SELECT count(*) INTO v_unexpected_fk_count
    FROM pg_constraint con
    WHERE con.contype = 'f'
      AND con.confrelid = v_audits_oid
      AND con.conrelid NOT IN (v_wt_oid, v_af_oid, v_erm_oid, v_audits_oid, v_ev_oid);

    IF v_unexpected_fk_count > 0 THEN
        RAISE EXCEPTION 'POST-LOCK INTEGRITY FAILURE: Found % unauthorized foreign keys referencing public.audits.', v_unexpected_fk_count;
    END IF;

    -- 4.10 Revert Relationship 1: public.workflow_transitions.audit_id -> CASCADE
    ALTER TABLE public.workflow_transitions DROP CONSTRAINT IF EXISTS workflow_transitions_audit_id_fkey;
    ALTER TABLE public.workflow_transitions
        ADD CONSTRAINT workflow_transitions_audit_id_fkey
        FOREIGN KEY (audit_id) REFERENCES public.audits(id)
        ON DELETE CASCADE ON UPDATE NO ACTION;

    -- 4.11 Revert Relationship 2: public.audit_findings.audit_id -> CASCADE
    ALTER TABLE public.audit_findings DROP CONSTRAINT IF EXISTS audit_findings_audit_id_fkey;
    ALTER TABLE public.audit_findings
        ADD CONSTRAINT audit_findings_audit_id_fkey
        FOREIGN KEY (audit_id) REFERENCES public.audits(id)
        ON DELETE CASCADE ON UPDATE NO ACTION;

    -- 4.12 Revert Relationship 3: public.evidence_requirement_mappings.audit_id -> CASCADE
    ALTER TABLE public.evidence_requirement_mappings DROP CONSTRAINT IF EXISTS evidence_requirement_mappings_audit_id_fkey;
    ALTER TABLE public.evidence_requirement_mappings
        ADD CONSTRAINT evidence_requirement_mappings_audit_id_fkey
        FOREIGN KEY (audit_id) REFERENCES public.audits(id)
        ON DELETE CASCADE ON UPDATE NO ACTION;

    -- 4.13 Revert Relationship 4: public.audits.previous_audit_id -> SET NULL
    ALTER TABLE public.audits DROP CONSTRAINT IF EXISTS audits_previous_audit_id_fkey;
    ALTER TABLE public.audits
        ADD CONSTRAINT audits_previous_audit_id_fkey
        FOREIGN KEY (previous_audit_id) REFERENCES public.audits(id)
        ON DELETE SET NULL ON UPDATE NO ACTION;

    -- 4.14 Post-DDL Verification for Relationship 5: public.evidence_versions (Zero-Touch Validation)
    -- Verify evidence_versions was NOT modified, remains RESTRICT, and exactly 1 constraint exists
    SELECT count(*) INTO v_ev_fk_count
    FROM pg_constraint con
    WHERE con.contype = 'f'
      AND con.conrelid = v_ev_oid
      AND (
          SELECT array_agg(a.attname::text ORDER BY k.ord)
          FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
          JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
      ) = ARRAY['audit_id']::text[];

    IF v_ev_fk_count <> 1 THEN
        RAISE EXCEPTION 'POST-ROLLBACK VERIFICATION FAILED: Expected exactly 1 foreign key on public.evidence_versions.audit_id, found %.', v_ev_fk_count;
    END IF;

    IF NOT EXISTS (
        SELECT 1
        FROM pg_constraint con
        WHERE con.contype = 'f'
          AND con.conrelid = v_ev_oid
          AND con.confrelid = v_audits_oid
          AND con.conname = 'evidence_versions_audit_id_fkey'
          AND con.confdeltype = 'r'
          AND con.confupdtype = 'a'
          AND con.confmatchtype = 's'
          AND con.convalidated IS TRUE
          AND con.condeferrable IS FALSE
          AND con.condeferred IS FALSE
          AND (
              SELECT array_agg(a.attname::text ORDER BY k.ord)
              FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
              JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
          ) = ARRAY['audit_id']::text[]
          AND (
              SELECT array_agg(a.attname::text ORDER BY fk.ord)
              FROM unnest(con.confkey) WITH ORDINALITY AS fk(attnum, ord)
              JOIN pg_attribute a ON a.attrelid = con.confrelid AND a.attnum = fk.attnum
          ) = ARRAY['id']::text[]
    ) THEN
        RAISE EXCEPTION 'POST-ROLLBACK VERIFICATION FAILED: public.evidence_versions constraint was altered or corrupted during rollback.';
    END IF;

    -- 4.15 Exhaustive Post-DDL Verification of the 4 Reverted Constraints & Absence of Extra Outbound FKs
    FOR rec IN manifest_mutables LOOP
        -- A. Verify that exactly ONE foreign key involves the target column:
        v_col_fk_count := 0;
        FOR existing_con IN
            SELECT
                con.conname,
                (
                    SELECT array_agg(a.attname::text ORDER BY k.ord)
                    FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
                    JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
                ) AS actual_dep_cols
            FROM pg_constraint con
            WHERE con.contype = 'f' AND con.conrelid = rec.dep_oid
        LOOP
            IF rec.col = ANY(existing_con.actual_dep_cols) THEN
                v_col_fk_count := v_col_fk_count + 1;
            END IF;
        END LOOP;

        IF v_col_fk_count <> 1 THEN
            RAISE EXCEPTION 'POST-ROLLBACK VERIFICATION FAILED: Expected exactly 1 foreign key involving column public.%.%, found %.',
                rec.tbl, rec.col, v_col_fk_count;
        END IF;

        -- B. Verify all 9 catalog properties of the canonical constraint:
        SELECT
            con.conname, con.confdeltype, con.confupdtype, con.confmatchtype,
            con.convalidated, con.condeferrable, con.condeferred,
            (SELECT array_agg(a.attname::text ORDER BY k.ord) FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord) JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum) AS dep_cols,
            (SELECT array_agg(a.attname::text ORDER BY fk.ord) FROM unnest(con.confkey) WITH ORDINALITY AS fk(attnum, ord) JOIN pg_attribute a ON a.attrelid = con.confrelid AND a.attnum = fk.attnum) AS pri_cols
        INTO STRICT chk_con
        FROM pg_constraint con
        WHERE con.contype = 'f'
          AND con.conrelid = rec.dep_oid
          AND con.confrelid = v_audits_oid
          AND con.conname = rec.expected_name;

        IF chk_con.confdeltype IS NULL OR chk_con.confdeltype <> rec.legacy_del THEN
            RAISE EXCEPTION 'POST-ROLLBACK VERIFICATION FAILED: Constraint % confdeltype is %, expected %.', rec.expected_name, chk_con.confdeltype, rec.legacy_del;
        END IF;
        IF chk_con.confupdtype IS NULL OR chk_con.confupdtype <> 'a' THEN
            RAISE EXCEPTION 'POST-ROLLBACK VERIFICATION FAILED: Constraint % confupdtype is %, expected a.', rec.expected_name, chk_con.confupdtype;
        END IF;
        IF chk_con.confmatchtype IS NULL OR chk_con.confmatchtype <> 's' THEN
            RAISE EXCEPTION 'POST-ROLLBACK VERIFICATION FAILED: Constraint % confmatchtype is %, expected s.', rec.expected_name, chk_con.confmatchtype;
        END IF;
        IF chk_con.convalidated IS NOT TRUE THEN
            RAISE EXCEPTION 'POST-ROLLBACK VERIFICATION FAILED: Constraint % is not validated.', rec.expected_name;
        END IF;
        IF chk_con.condeferrable IS NOT FALSE OR chk_con.condeferred IS NOT FALSE THEN
            RAISE EXCEPTION 'POST-ROLLBACK VERIFICATION FAILED: Constraint % has invalid deferrable settings.', rec.expected_name;
        END IF;
        IF chk_con.dep_cols <> ARRAY[rec.col]::text[] THEN
            RAISE EXCEPTION 'POST-ROLLBACK VERIFICATION FAILED: Constraint % dep_cols is %, expected [%].', rec.expected_name, chk_con.dep_cols, rec.col;
        END IF;
        IF chk_con.pri_cols <> ARRAY['id']::text[] THEN
            RAISE EXCEPTION 'POST-ROLLBACK VERIFICATION FAILED: Constraint % pri_cols is %, expected [id].', rec.expected_name, chk_con.pri_cols;
        END IF;
    END LOOP;

    -- 4.16 Final Global Inbound Constraint Count Assertion
    SELECT count(*) INTO v_global_fk_count
    FROM pg_constraint con
    WHERE con.contype = 'f' AND con.confrelid = v_audits_oid;

    IF v_global_fk_count <> 5 THEN
        RAISE EXCEPTION 'POST-ROLLBACK VERIFICATION FAILED: Expected exactly 5 global foreign keys referencing public.audits, found %.', v_global_fk_count;
    END IF;

    RAISE NOTICE 'POST-ROLLBACK SUCCESS: All 4 mutable constraints successfully reverted to legacy CASCADE/SET NULL behaviors. evidence_versions remains intact with RESTRICT.';
END $$;

COMMIT;
