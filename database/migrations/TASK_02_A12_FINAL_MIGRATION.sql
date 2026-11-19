-- ==============================================================================
-- ZU-ISO-System — Task 02-A.12: Definitive Pure SQL Hardened Migration Script
-- Target Database: PostgreSQL 18+ (zu_iso_db / zu_iso_test_db)
-- Execution Environment: Npgsql / ADO.NET / EF Core / psql (Pure SQL Payload)
-- Objective: Transition Audit Foreign Keys from CASCADE/SET NULL to RESTRICT
-- Standard: ISO 21001:2025 Audit Trail Immutability & Referential Retention
--
-- ARCHITECTURAL GUARANTEES:
-- 1. Correct Statement Sequencing: lock_timeout established BEFORE advisory lock
-- 2. Two-Key Transactional Advisory Lock: pg_advisory_xact_lock(21001, 202602)
-- 3. Zero-DDL / Zero-Exclusive-Table-Lock Preflight: Bypasses DDL if fully compliant
-- 4. Relation Identity Anchoring: Resolves and binds using immutable table OIDs
-- 5. Comprehensive Composite FK Detection: Rejects composite FKs containing target columns
-- 6. Outbound Foreign Key Inspection: Detects and purges wrong-target constraints
-- 7. Global Inbound FK Verification: Asserts exact count = 5 across all schemas
-- 8. Zero-Touch on evidence_versions: Never altered or locked in ACCESS EXCLUSIVE
-- 9. Explicit Pre-DDL Verification of evidence_versions: 18-point catalog assertion
-- 10. Two-Stage Nullability Verification on 4 Mutable Tables: Pre-lock and post-lock under lock
-- 11. Strict Per-Relationship Manifest Verification: All 9 catalog properties checked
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
-- Key 1 (classid): 21001 (ISO 21001 Management System domain)
-- Key 2 (objid):   202602 (Task 02 Audit Cascade Hardening Migration)
SELECT pg_advisory_xact_lock(21001, 202602);

-- ------------------------------------------------------------------------------
-- 3. Phase 1: Zero-DDL / Zero-Exclusive-Table-Lock Idempotency Preflight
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
    v_rel_count INTEGER;
    v_ev_fk_count INTEGER;
    v_all_compliant BOOLEAN := TRUE;
    rec RECORD;
    existing_con RECORD;
    manifest_items CURSOR FOR
        SELECT v_wt_oid AS dep_oid, 'workflow_transitions'::text AS tbl, 'audit_id'::text AS col, 'workflow_transitions_audit_id_fkey'::text AS expected_name, TRUE AS is_not_null
        UNION ALL SELECT v_af_oid, 'audit_findings', 'audit_id', 'audit_findings_audit_id_fkey', TRUE
        UNION ALL SELECT v_erm_oid, 'evidence_requirement_mappings', 'audit_id', 'evidence_requirement_mappings_audit_id_fkey', TRUE
        UNION ALL SELECT v_audits_oid, 'audits', 'previous_audit_id', 'audits_previous_audit_id_fkey', FALSE
        UNION ALL SELECT v_ev_oid, 'evidence_versions', 'audit_id', 'evidence_versions_audit_id_fkey', FALSE;
BEGIN
    -- 3.1 Resolve immutable table OIDs within schema 'public'
    SELECT c.oid INTO v_audits_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'audits' AND c.relkind = 'r';
    SELECT c.oid INTO v_wt_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'workflow_transitions' AND c.relkind = 'r';
    SELECT c.oid INTO v_af_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'audit_findings' AND c.relkind = 'r';
    SELECT c.oid INTO v_erm_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'evidence_requirement_mappings' AND c.relkind = 'r';
    SELECT c.oid INTO v_ev_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'evidence_versions' AND c.relkind = 'r';

    IF v_audits_oid IS NULL OR v_wt_oid IS NULL OR v_af_oid IS NULL OR v_erm_oid IS NULL OR v_ev_oid IS NULL THEN
        RAISE EXCEPTION 'PREFLIGHT CRITICAL FAILURE: One or more target tables do not exist in schema public.';
    END IF;

    -- 3.2 Global Inbound Check: Count ALL foreign keys in the entire database pointing to public.audits
    SELECT count(*) INTO v_global_fk_count
    FROM pg_constraint con
    WHERE con.contype = 'f' AND con.confrelid = v_audits_oid;

    IF v_global_fk_count <> 5 THEN
        v_all_compliant := FALSE;
    END IF;

    -- 3.3 Detect any foreign key referencing public.audits originating outside the 5 approved public tables
    SELECT count(*) INTO v_unexpected_fk_count
    FROM pg_constraint con
    WHERE con.contype = 'f'
      AND con.confrelid = v_audits_oid
      AND con.conrelid NOT IN (v_wt_oid, v_af_oid, v_erm_oid, v_audits_oid, v_ev_oid);

    IF v_unexpected_fk_count > 0 THEN
        v_all_compliant := FALSE;
    END IF;

    -- 3.4 Outbound & Composite Foreign Key Inspection across all 5 tables (Defect A / P0-01)
    IF v_all_compliant THEN
        FOR rec IN manifest_items LOOP
            FOR existing_con IN
                SELECT
                    con.conname,
                    con.confrelid,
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
                -- If this foreign key involves the target column:
                IF rec.col = ANY(existing_con.actual_dep_cols) THEN
                    -- Check for composite foreign key containing the target column
                    IF array_length(existing_con.actual_dep_cols, 1) > 1 THEN
                        v_all_compliant := FALSE;
                        EXIT;
                    END IF;

                    -- Single-column foreign key: verify it points to public.audits(id)
                    IF existing_con.confrelid <> v_audits_oid OR existing_con.actual_pri_cols <> ARRAY['id']::text[] THEN
                        v_all_compliant := FALSE;
                        EXIT;
                    END IF;
                END IF;
            END LOOP;

            IF NOT v_all_compliant THEN
                EXIT;
            END IF;
        END LOOP;
    END IF;

    -- 3.5 Explicit Outbound Pre-DDL Verification for public.evidence_versions (Critical Defect C)
    IF v_all_compliant THEN
        -- Count single-column FKs on evidence_versions.audit_id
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
            v_all_compliant := FALSE;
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
            v_all_compliant := FALSE;
        END IF;
    END IF;

    -- 3.6 Per-Relationship Strict 9-Property Verification on remaining tables
    IF v_all_compliant THEN
        FOR rec IN manifest_items LOOP
            SELECT count(*) INTO v_rel_count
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

            IF v_rel_count <> 1 THEN
                v_all_compliant := FALSE;
                EXIT;
            END IF;

            -- Check column nullability expectation in Preflight
            IF EXISTS (
                SELECT 1 FROM pg_attribute
                WHERE attrelid = rec.dep_oid AND attname = rec.col AND attnotnull <> rec.is_not_null
            ) THEN
                v_all_compliant := FALSE;
                EXIT;
            END IF;
        END LOOP;
    END IF;

    -- Save compliance state to session variable
    PERFORM set_config('zu_iso.migration_already_compliant', v_all_compliant::text, true);

    IF v_all_compliant THEN
        RAISE NOTICE 'PREFLIGHT: Schema is already 100%% compliant with Hardened Manifest. Skipping all DDL and exclusive table locks.';
    ELSE
        RAISE NOTICE 'PREFLIGHT: Schema requires hardening. Transitioning to Phase 2 (DDL Replacement).';
    END IF;
END $$;

-- ------------------------------------------------------------------------------
-- 4. Phase 2: DDL Hardening Execution (Bypassed if already compliant)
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
    v_unexpected_fk_count INTEGER;
    v_ev_fk_count INTEGER;
    rel_manifest RECORD;
    existing_con RECORD;
    v_recreate_needed BOOLEAN;
    v_exact_match_found BOOLEAN;
    manifest_mutables CURSOR FOR
        SELECT v_wt_oid AS dep_oid, 'workflow_transitions'::text AS tbl, 'audit_id'::text AS col, 'workflow_transitions_audit_id_fkey'::text AS expected_name, TRUE AS is_not_null
        UNION ALL SELECT v_af_oid, 'audit_findings', 'audit_id', 'audit_findings_audit_id_fkey', TRUE
        UNION ALL SELECT v_erm_oid, 'evidence_requirement_mappings', 'audit_id', 'evidence_requirement_mappings_audit_id_fkey', TRUE
        UNION ALL SELECT v_audits_oid, 'audits', 'previous_audit_id', 'audits_previous_audit_id_fkey', FALSE;
    manifest_all CURSOR FOR
        SELECT v_wt_oid AS dep_oid, 'workflow_transitions'::text AS tbl, 'audit_id'::text AS col, TRUE AS is_not_null
        UNION ALL SELECT v_af_oid, 'audit_findings', 'audit_id', TRUE
        UNION ALL SELECT v_erm_oid, 'evidence_requirement_mappings', 'audit_id', TRUE
        UNION ALL SELECT v_audits_oid, 'audits', 'previous_audit_id', FALSE
        UNION ALL SELECT v_ev_oid, 'evidence_versions', 'audit_id', FALSE;
BEGIN
    v_is_compliant := current_setting('zu_iso.migration_already_compliant', true)::boolean;
    IF v_is_compliant THEN
        RETURN;
    END IF;

    -- 4.1 Resolve OIDs
    SELECT c.oid INTO STRICT v_audits_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'audits' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_wt_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'workflow_transitions' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_af_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'audit_findings' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_erm_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'evidence_requirement_mappings' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_ev_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'evidence_versions' AND c.relkind = 'r';

    -- 4.2 Stage 1: Pre-Lock Fast-Fail Nullability Check across all 5 tables (Critical Defect B)
    FOR rel_manifest IN manifest_all LOOP
        IF NOT EXISTS (
            SELECT 1 FROM pg_attribute
            WHERE attrelid = rel_manifest.dep_oid AND attname = rel_manifest.col AND attnotnull = rel_manifest.is_not_null
        ) THEN
            RAISE EXCEPTION 'PRECONDITION FAILED (PRE-LOCK): Column public.%.% nullability mismatch (expected attnotnull=%).',
                rel_manifest.tbl, rel_manifest.col, rel_manifest.is_not_null;
        END IF;
    END LOOP;

    -- 4.3 Precondition: Detect any Composite Foreign Key involving the target column across all 5 tables (Critical Defect D / P0-01)
    FOR rel_manifest IN manifest_all LOOP
        FOR existing_con IN
            SELECT
                con.conname,
                (
                    SELECT array_agg(a.attname::text ORDER BY k.ord)
                    FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
                    JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
                ) AS actual_dep_cols
            FROM pg_constraint con
            WHERE con.contype = 'f' AND con.conrelid = rel_manifest.dep_oid
        LOOP
            IF rel_manifest.col = ANY(existing_con.actual_dep_cols) AND array_length(existing_con.actual_dep_cols, 1) > 1 THEN
                RAISE EXCEPTION 'PRECONDITION FAILED: Composite foreign key "%" on public.% contains column "%" (referencing columns: %), which is not authorized for automated migration.',
                    existing_con.conname, rel_manifest.tbl, rel_manifest.col, existing_con.actual_dep_cols;
            END IF;
        END LOOP;
    END LOOP;

    -- 4.4 Explicit Pre-DDL Catalog Verification for public.evidence_versions (Critical Defect C)
    -- Derived strictly from catalog counts, not inferred from IF EXISTS
    SELECT count(*) INTO v_ev_fk_count
    FROM pg_constraint con
    WHERE con.contype = 'f'
      AND con.conrelid = v_ev_oid
      AND (
          SELECT array_agg(a.attname::text ORDER BY k.ord)
          FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
          JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
      ) = ARRAY['audit_id']::text[];

    IF v_ev_fk_count = 0 THEN
        RAISE EXCEPTION 'PRECONDITION FAILED (PRE-DDL): Missing canonical foreign key on public.evidence_versions.audit_id.';
    ELSIF v_ev_fk_count > 1 THEN
        RAISE EXCEPTION 'PRECONDITION FAILED (PRE-DDL): Found % duplicate foreign keys on public.evidence_versions.audit_id.', v_ev_fk_count;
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
        RAISE EXCEPTION 'PRECONDITION FAILED (PRE-DDL): Canonical constraint evidence_versions_audit_id_fkey on public.evidence_versions has invalid properties or does not reference public.audits(id).';
    END IF;

    -- 4.5 Operational Check: Advisory check for active long-running queries (> 10s)
    IF EXISTS (
        SELECT 1 FROM pg_stat_activity
        WHERE pid <> pg_backend_pid()
          AND state = 'active'
          AND query_start < clock_timestamp() - INTERVAL '10 seconds'
          AND query ~* '(audits|workflow_transitions|audit_findings|evidence_requirement_mappings)'
    ) THEN
        RAISE EXCEPTION 'PREFLIGHT ABORT: Active long-running queries detected on audit tables. Migration aborted to protect application.';
    END IF;

    -- 4.6 Acquire ACCESS EXCLUSIVE locks in deterministic alphabetical order on the 4 mutable tables ONLY
    -- Note: public.evidence_versions is strictly EXCLUDED from ACCESS EXCLUSIVE locking under the Zero-Touch contract.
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
    RAISE NOTICE 'POST-LOCK OID VERIFICATION SUCCESS: All 5 relation OIDs verified identical post-lock.';

    -- 4.7 Stage 2: Post-Lock Nullability Re-Check Under Acquired Lock on 4 Mutable Tables (Critical Defect B)
    FOR rel_manifest IN manifest_mutables LOOP
        IF NOT EXISTS (
            SELECT 1 FROM pg_attribute
            WHERE attrelid = rel_manifest.dep_oid AND attname = rel_manifest.col AND attnotnull = rel_manifest.is_not_null
        ) THEN
            RAISE EXCEPTION 'POST-LOCK INTEGRITY FAILURE: Column public.%.% nullability was altered prior to lock acquisition.',
                rel_manifest.tbl, rel_manifest.col;
        END IF;
    END LOOP;

    -- 4.8 Data Precondition: Verify zero orphaned rows across all five relationships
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

    -- 4.9 Global Inbound Guard: Reject any unexpected foreign key referencing public.audits globally
    SELECT count(*) INTO v_unexpected_fk_count
    FROM pg_constraint con
    WHERE con.contype = 'f'
      AND con.confrelid = v_audits_oid
      AND con.conrelid NOT IN (v_wt_oid, v_af_oid, v_erm_oid, v_audits_oid, v_ev_oid);

    IF v_unexpected_fk_count > 0 THEN
        RAISE EXCEPTION 'PRECONDITION FAILED: Detected % unexpected foreign key(s) referencing public.audits.', v_unexpected_fk_count;
    END IF;

    -- 4.10 Outbound Foreign Key Inspection & Safe DDL Replacement for the 4 mutable relationships
    FOR rel_manifest IN manifest_mutables LOOP
        v_recreate_needed := TRUE;
        v_exact_match_found := FALSE;

        -- Inspect all outbound foreign keys originating from this dependent table
        FOR existing_con IN
            SELECT
                con.oid,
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
            WHERE con.contype = 'f' AND con.conrelid = rel_manifest.dep_oid
        LOOP
            -- If this foreign key involves the target column:
            IF rel_manifest.col = ANY(existing_con.actual_dep_cols) THEN
                -- Defensive assertion: composite FK abort
                IF array_length(existing_con.actual_dep_cols, 1) > 1 THEN
                    RAISE EXCEPTION 'FATAL: Composite foreign key % detected on mutable table % during DDL phase.',
                        existing_con.conname, rel_manifest.tbl;
                END IF;

                -- Single-column FK on target column:
                IF existing_con.confrelid <> v_audits_oid THEN
                    RAISE NOTICE 'Dropping outbound foreign key % on public.% referencing wrong principal relation OID % (expected public.audits OID %)',
                        existing_con.conname, rel_manifest.tbl, existing_con.confrelid, v_audits_oid;
                    EXECUTE format('ALTER TABLE public.%I DROP CONSTRAINT %I', rel_manifest.tbl, existing_con.conname);
                ELSIF existing_con.actual_pri_cols <> ARRAY['id']::text[] THEN
                    RAISE NOTICE 'Dropping foreign key % on public.% referencing wrong principal column(s) % (expected id)',
                        existing_con.conname, rel_manifest.tbl, existing_con.actual_pri_cols;
                    EXECUTE format('ALTER TABLE public.%I DROP CONSTRAINT %I', rel_manifest.tbl, existing_con.conname);
                ELSE
                    -- References public.audits(id)
                    IF existing_con.confdeltype = 'r' AND
                       existing_con.confupdtype = 'a' AND
                       existing_con.confmatchtype = 's' AND
                       existing_con.convalidated IS TRUE AND
                       existing_con.condeferrable IS FALSE AND
                       existing_con.condeferred IS FALSE AND
                       existing_con.conname = rel_manifest.expected_name AND
                       NOT v_exact_match_found THEN
                        v_recreate_needed := FALSE;
                        v_exact_match_found := TRUE;
                    ELSE
                        RAISE NOTICE 'Dropping legacy/duplicate constraint % on public.%', existing_con.conname, rel_manifest.tbl;
                        EXECUTE format('ALTER TABLE public.%I DROP CONSTRAINT %I', rel_manifest.tbl, existing_con.conname);
                    END IF;
                END IF;
            END IF;
        END LOOP;

        IF v_recreate_needed THEN
            RAISE NOTICE 'Adding canonical RESTRICT constraint % on public.% (%)', rel_manifest.expected_name, rel_manifest.tbl, rel_manifest.col;
            EXECUTE format(
                'ALTER TABLE public.%I ADD CONSTRAINT %I FOREIGN KEY (%I) REFERENCES public.audits(id) ON DELETE RESTRICT ON UPDATE NO ACTION',
                rel_manifest.tbl, rel_manifest.expected_name, rel_manifest.col
            );
        END IF;
    END LOOP;
END $$;

-- ------------------------------------------------------------------------------
-- 5. Phase 3: Post-Migration Independent Manifest Verification
-- ------------------------------------------------------------------------------
DO $$
DECLARE
    v_audits_oid OID;
    v_wt_oid OID;
    v_af_oid OID;
    v_erm_oid OID;
    v_ev_oid OID;
    v_global_fk_count INTEGER;
    v_rel_count INTEGER;
    chk_con RECORD;
    rel RECORD;
    manifest_items CURSOR FOR
        SELECT v_wt_oid AS dep_oid, 'workflow_transitions'::text AS tbl, 'audit_id'::text AS col, 'workflow_transitions_audit_id_fkey'::text AS expected_name, TRUE AS is_not_null
        UNION ALL SELECT v_af_oid, 'audit_findings', 'audit_id', 'audit_findings_audit_id_fkey', TRUE
        UNION ALL SELECT v_erm_oid, 'evidence_requirement_mappings', 'audit_id', 'evidence_requirement_mappings_audit_id_fkey', TRUE
        UNION ALL SELECT v_audits_oid, 'audits', 'previous_audit_id', 'audits_previous_audit_id_fkey', FALSE
        UNION ALL SELECT v_ev_oid, 'evidence_versions', 'audit_id', 'evidence_versions_audit_id_fkey', FALSE;
BEGIN
    SELECT c.oid INTO STRICT v_audits_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'audits' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_wt_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'workflow_transitions' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_af_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'audit_findings' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_erm_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'evidence_requirement_mappings' AND c.relkind = 'r';
    SELECT c.oid INTO STRICT v_ev_oid FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relname = 'evidence_versions' AND c.relkind = 'r';

    -- 5.1 Assert global count of inbound foreign keys on public.audits is exactly 5 across all schemas
    SELECT count(*) INTO v_global_fk_count
    FROM pg_constraint con
    WHERE con.contype = 'f' AND con.confrelid = v_audits_oid;

    IF v_global_fk_count <> 5 THEN
        RAISE EXCEPTION 'POST-VERIFICATION FAILED: Expected exactly 5 global inbound foreign keys on public.audits, found %.', v_global_fk_count;
    END IF;

    -- 5.2 Assert each relationship satisfies the complete 9-property manifest and has zero composite or wrong-target FKs
    FOR rel IN manifest_items LOOP
        -- Assert zero composite foreign keys involving this column
        IF EXISTS (
            SELECT 1 FROM pg_constraint con
            WHERE con.contype = 'f'
              AND con.conrelid = rel.dep_oid
              AND EXISTS (
                  SELECT 1
                  FROM unnest(con.conkey) AS k(attnum)
                  JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
                  WHERE a.attname::text = rel.col
              )
              AND array_length(con.conkey, 1) > 1
        ) THEN
            RAISE EXCEPTION 'POST-VERIFICATION FAILED: Composite foreign key detected involving %.%.', rel.tbl, rel.col;
        END IF;

        -- Assert zero foreign keys on this column pointing to wrong principal relation
        IF EXISTS (
            SELECT 1 FROM pg_constraint con
            WHERE con.contype = 'f'
              AND con.conrelid = rel.dep_oid
              AND (
                  SELECT array_agg(a.attname::text ORDER BY k.ord)
                  FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
                  JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
              ) = ARRAY[rel.col]::text[]
              AND con.confrelid <> v_audits_oid
        ) THEN
            RAISE EXCEPTION 'POST-VERIFICATION FAILED: Outbound foreign key on %.% points to wrong principal relation.', rel.tbl, rel.col;
        END IF;

        -- Assert exactly 1 canonical foreign key exists on rel.dep_oid -> v_audits_oid on rel.col
        SELECT count(*) INTO v_rel_count
        FROM pg_constraint con
        WHERE con.contype = 'f'
          AND con.conrelid = rel.dep_oid
          AND con.confrelid = v_audits_oid
          AND (
              SELECT array_agg(a.attname::text ORDER BY k.ord)
              FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
              JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
          ) = ARRAY[rel.col]::text[]
          AND (
              SELECT array_agg(a.attname::text ORDER BY fk.ord)
              FROM unnest(con.confkey) WITH ORDINALITY AS fk(attnum, ord)
              JOIN pg_attribute a ON a.attrelid = con.confrelid AND a.attnum = fk.attnum
          ) = ARRAY['id']::text[];

        IF v_rel_count = 0 THEN
            RAISE EXCEPTION 'POST-VERIFICATION FAILED: Missing foreign key constraint for %.% -> audits(id).', rel.tbl, rel.col;
        ELSIF v_rel_count > 1 THEN
            RAISE EXCEPTION 'POST-VERIFICATION FAILED: Found % duplicate foreign keys for %.% -> audits(id).', v_rel_count, rel.tbl, rel.col;
        END IF;

        SELECT
            con.conname,
            con.confdeltype,
            con.confupdtype,
            con.confmatchtype,
            con.convalidated,
            con.condeferrable,
            con.condeferred
        INTO chk_con
        FROM pg_constraint con
        WHERE con.contype = 'f'
          AND con.conrelid = rel.dep_oid
          AND con.confrelid = v_audits_oid
          AND (
              SELECT array_agg(a.attname::text ORDER BY k.ord)
              FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
              JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
          ) = ARRAY[rel.col]::text[];

        IF chk_con.conname <> rel.expected_name THEN
            RAISE EXCEPTION 'POST-VERIFICATION FAILED: Constraint on %.% has name "%" (expected "%").',
                rel.tbl, rel.col, chk_con.conname, rel.expected_name;
        END IF;

        IF chk_con.confdeltype IS NULL OR chk_con.confdeltype <> 'r' OR
           chk_con.confupdtype IS NULL OR chk_con.confupdtype <> 'a' OR
           chk_con.confmatchtype IS NULL OR chk_con.confmatchtype <> 's' OR
           chk_con.convalidated IS NOT TRUE OR
           chk_con.condeferrable IS NOT FALSE OR
           chk_con.condeferred IS NOT FALSE THEN
            RAISE EXCEPTION 'POST-VERIFICATION FAILED: Constraint % on %.% has non-compliant properties: del=%, upd=%, match=%, valid=%, defer=%, deferred=%',
                chk_con.conname, rel.tbl, rel.col,
                chk_con.confdeltype, chk_con.confupdtype, chk_con.confmatchtype,
                chk_con.convalidated, chk_con.condeferrable, chk_con.condeferred;
        END IF;

        -- Verify column nullability remains untouched
        IF EXISTS (
            SELECT 1 FROM pg_attribute
            WHERE attrelid = rel.dep_oid AND attname = rel.col AND attnotnull <> rel.is_not_null
        ) THEN
            RAISE EXCEPTION 'POST-VERIFICATION FAILED: Column nullability on %.% was altered.', rel.tbl, rel.col;
        END IF;

        RAISE NOTICE 'Manifest Verified: %.% -> audits(id) | Constraint: % [RESTRICT, VALIDATED]',
            rel.tbl, rel.col, chk_con.conname;
    END LOOP;

    RAISE NOTICE 'MIGRATION COMPLETE: All 5 relationships verified independently against Target Hardened Manifest.';
END $$;

COMMIT;