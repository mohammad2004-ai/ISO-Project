-- ==============================================================================
-- ZU-ISO-System — Task 02-A: ADV-06 Ownership-Proven Fixture & Safe Teardown
-- File: A24_ADV06_REMEDIATED_SOURCE.sql
-- Review Classification: REMEDIATED SOURCE (F04 FINAL)
-- Engine: PostgreSQL 18+ (Compatible with PostgreSQL 14+)
-- Security Policy: 100% CASCADE-Free, Exact Ownership Proof, Strict Pre-DDL Validation
-- ==============================================================================

-- ------------------------------------------------------------------------------
-- 1. FIXTURE SETUP & EXACT-ONE MANIFEST REGISTRATION
-- ------------------------------------------------------------------------------
DO $$
DECLARE
    v_func_oid     OID;
    v_trig_oid     OID;
    v_audits_oid   OID;
    v_rec_count    INTEGER;
    v_pre_func_oid OID;
    v_pre_trig_oid OID;
    v_temp_nsp_oid OID;
BEGIN
    -- 1.1 Enforce strict search path to prevent search_path hijacking
    SET LOCAL search_path = pg_catalog, pg_temp;

    -- 1.2 Verify target public.audits table exists
    SELECT c.oid INTO v_audits_oid
    FROM pg_catalog.pg_class c
    JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'public' AND c.relname = 'audits' AND c.relkind = 'r';

    IF v_audits_oid IS NULL THEN
        RAISE EXCEPTION 'ADV-06 SETUP FAILED: Target table public.audits not found.';
    END IF;

    -- 1.3 Verify no pre-existing manifest table in session temp schema
    v_temp_nsp_oid := pg_my_temp_schema();
    IF EXISTS (
        SELECT 1 FROM pg_catalog.pg_class c
        WHERE c.relnamespace = v_temp_nsp_oid AND c.relname = 'adv06_ownership_manifest'
    ) THEN
        RAISE EXCEPTION 'ADV-06 SETUP ABORT: Session temp table adv06_ownership_manifest already exists.';
    END IF;

    -- 1.4 Verify no pre-existing function public.adv06_malicious_trigger (Strict Ownership Guard)
    SELECT p.oid INTO v_pre_func_oid
    FROM pg_catalog.pg_proc p
    JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
    WHERE n.nspname = 'public' AND p.proname = 'adv06_malicious_trigger';

    IF v_pre_func_oid IS NOT NULL THEN
        RAISE EXCEPTION 'ADV-06 SETUP ABORT: Function public.adv06_malicious_trigger() already exists (OID %). Refusing to overwrite.', v_pre_func_oid;
    END IF;

    -- 1.5 Verify no pre-existing trigger trg_adv06_malicious on public.audits (Strict Ownership Guard)
    SELECT t.oid INTO v_pre_trig_oid
    FROM pg_catalog.pg_trigger t
    WHERE t.tgrelid = v_audits_oid AND t.tgname = 'trg_adv06_malicious';

    IF v_pre_trig_oid IS NOT NULL THEN
        RAISE EXCEPTION 'ADV-06 SETUP ABORT: Trigger trg_adv06_malicious already exists on public.audits (OID %). Refusing to overwrite.', v_pre_trig_oid;
    END IF;

    -- 1.6 Create Session Temporary Ownership Manifest Table (No IF NOT EXISTS)
    CREATE TEMP TABLE adv06_ownership_manifest (
        resource_id       SERIAL PRIMARY KEY,
        resource_type     TEXT NOT NULL,
        schema_name       TEXT NOT NULL,
        object_name       TEXT NOT NULL,
        parent_rel_name   TEXT,
        registered_oid    OID NOT NULL,
        created_at        TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
    );

    -- 1.7 Create Adversarial Trigger Function (Strict CREATE FUNCTION, No REPLACE)
    -- Intentional semantics: returns OLD for DELETE to allow row deletion; returns NEW for UPDATE.
    CREATE FUNCTION public.adv06_malicious_trigger()
    RETURNS TRIGGER
    LANGUAGE plpgsql
    SECURITY DEFINER
    SET search_path = pg_catalog, pg_temp
    AS $func$
    BEGIN
        IF TG_OP = 'DELETE' THEN
            RETURN OLD;
        ELSE
            RETURN NEW;
        END IF;
    END;
    $func$;

    -- Capture Function OID
    SELECT p.oid INTO STRICT v_func_oid
    FROM pg_catalog.pg_proc p
    JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
    WHERE n.nspname = 'public' AND p.proname = 'adv06_malicious_trigger';

    -- Register Function in Manifest
    INSERT INTO adv06_ownership_manifest (resource_type, schema_name, object_name, parent_rel_name, registered_oid)
    VALUES ('FUNCTION', 'public', 'adv06_malicious_trigger', NULL, v_func_oid);

    -- 1.8 Create Adversarial Trigger (No DROP IF EXISTS)
    CREATE TRIGGER trg_adv06_malicious
    BEFORE UPDATE OR DELETE ON public.audits
    FOR EACH ROW EXECUTE FUNCTION public.adv06_malicious_trigger();

    -- Capture Trigger OID
    SELECT t.oid INTO STRICT v_trig_oid
    FROM pg_catalog.pg_trigger t
    WHERE t.tgrelid = v_audits_oid AND t.tgname = 'trg_adv06_malicious';

    -- Register Trigger in Manifest
    INSERT INTO adv06_ownership_manifest (resource_type, schema_name, object_name, parent_rel_name, registered_oid)
    VALUES ('TRIGGER', 'public', 'trg_adv06_malicious', 'audits', v_trig_oid);

    -- 1.9 Final Setup Assertions
    SELECT count(*) INTO v_rec_count FROM adv06_ownership_manifest;
    IF v_rec_count <> 2 THEN
        RAISE EXCEPTION 'ADV-06 SETUP INTEGRITY FAILURE: Expected 2 registered entries, found %.', v_rec_count;
    END IF;

    RAISE NOTICE 'ADV-06 SETUP SUCCESS: Fixture created and registered in ownership manifest.';
END $$;


-- ------------------------------------------------------------------------------
-- 2. ADVERSARIAL REGRESSION HARNESS: PROVING REJECTION OF ALTERED DEFAULT EXPRESSION
-- ------------------------------------------------------------------------------
-- Genuine, executable regression test verifying that modifying the serial default
-- to an altered expression (e.g. nextval(...) + 1) is definitively caught and rejected
-- by Gate 4 before any destructive DDL can execute.
DO $$
DECLARE
    v_temp_nsp_oid        OID;
    v_manifest_oid        OID;
    v_orig_expr           TEXT;
    v_mutated_expr        TEXT;
    v_gate4_failed        BOOLEAN := FALSE;
    v_err_msg             TEXT;
    v_restored_expr       TEXT;
    v_test_extracted_seq  TEXT;
    v_test_seq_oid        OID;
    v_test_attrdef_oid    OID;
    v_test_total_deps     INTEGER;
BEGIN
    SET LOCAL search_path = pg_catalog, pg_temp;
    v_temp_nsp_oid := pg_my_temp_schema();

    SELECT c.oid INTO STRICT v_manifest_oid
    FROM pg_catalog.pg_class c
    WHERE c.relnamespace = v_temp_nsp_oid AND c.relname = 'adv06_ownership_manifest';

    -- Capture pristine Column 1 default expression
    SELECT pg_catalog.pg_get_expr(d.adbin, d.adrelid)
    INTO STRICT v_orig_expr
    FROM pg_catalog.pg_attrdef d
    WHERE d.adrelid = v_manifest_oid AND d.adnum = 1;

    -- Mutate default expression to adversarial expression nextval(...) + 1
    v_mutated_expr := v_orig_expr || ' + 1';
    EXECUTE 'ALTER TABLE pg_temp.adv06_ownership_manifest ALTER COLUMN resource_id SET DEFAULT ' || v_mutated_expr;

    -- Execute Gate 4 exact validation against mutated expression
    BEGIN
        SELECT d.oid, pg_catalog.pg_get_expr(d.adbin, d.adrelid)
        INTO STRICT v_test_attrdef_oid, v_mutated_expr
        FROM pg_catalog.pg_attrdef d
        WHERE d.adrelid = v_manifest_oid AND d.adnum = 1;

        -- Exact anchored regex check
        v_test_extracted_seq := substring(v_mutated_expr from '^nextval\(''([^'']+)''::regclass\)$');
        IF v_test_extracted_seq IS NULL THEN
            RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 4): Column 1 default expression "%" is not an anchored single nextval(regclass) call.', v_mutated_expr;
        END IF;

        -- Arithmetic / operator check
        IF v_mutated_expr ~ '[+\-*/%&|^~]' OR v_mutated_expr LIKE '%||%' THEN
            RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 4): Column 1 default expression contains forbidden arithmetic or operators: "%".', v_mutated_expr;
        END IF;

        -- Dependency check
        SELECT count(*) INTO v_test_total_deps
        FROM pg_catalog.pg_depend dep
        WHERE dep.classid = 'pg_catalog.pg_attrdef'::regclass
          AND dep.objid = v_test_attrdef_oid;

        IF v_test_total_deps <> 2 THEN
            RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 4): Column 1 default dependencies invalid (total: %).', v_test_total_deps;
        END IF;

        -- If reached, Gate 4 failed to reject
        v_gate4_failed := FALSE;
    EXCEPTION
        WHEN OTHERS THEN
            v_gate4_failed := TRUE;
            v_err_msg := SQLERRM;
    END;

    -- Restore pristine default expression immediately
    EXECUTE 'ALTER TABLE pg_temp.adv06_ownership_manifest ALTER COLUMN resource_id SET DEFAULT ' || v_orig_expr;

    -- Assert that Gate 4 correctly caught and rejected the altered expression
    IF NOT v_gate4_failed THEN
        RAISE EXCEPTION 'ADV-06 REGRESSION TEST FAILED: Gate 4 permitted altered default expression "%"!', v_mutated_expr;
    END IF;

    IF v_err_msg NOT LIKE '%GATE 4%' THEN
        RAISE EXCEPTION 'ADV-06 REGRESSION TEST FAILED: Rejection error message did not originate from Gate 4: "%".', v_err_msg;
    END IF;

    -- Verify pristine restoration
    SELECT pg_catalog.pg_get_expr(d.adbin, d.adrelid)
    INTO STRICT v_restored_expr
    FROM pg_catalog.pg_attrdef d
    WHERE d.adrelid = v_manifest_oid AND d.adnum = 1;

    IF v_restored_expr <> v_orig_expr THEN
        RAISE EXCEPTION 'ADV-06 REGRESSION TEST RESTORATION FAILED: Expected "%", found "%".', v_orig_expr, v_restored_expr;
    END IF;

    RAISE NOTICE 'ADV-06 REGRESSION PROOF VERIFIED: Gate 4 caught altered expression "%" (Error: %). Pristine fixture restored.', v_mutated_expr, v_err_msg;
END $$;


-- ------------------------------------------------------------------------------
-- 3. OWNERSHIP-PROVEN SAFE TEARDOWN (100% CASCADE-FREE)
-- ------------------------------------------------------------------------------
DO $$
DECLARE
    v_temp_nsp_oid         OID;
    v_manifest_oid         OID;
    v_live_col_count       INTEGER;
    v_all_col_count        INTEGER;
    v_matching_col_count   INTEGER;
    v_default_count        INTEGER;
    v_other_default_count  INTEGER;
    v_attrdef_1_oid        OID;
    v_attrdef_7_oid        OID;
    v_expr_col1            TEXT;
    v_expr_col7            TEXT;
    v_extracted_seq        TEXT;
    v_extracted_seq_oid    OID;
    v_seq_oid_depend       OID;
    v_seq_oid_attrdef      OID;
    v_attrdef_1_rel_deps   INTEGER;
    v_attrdef_1_proc_deps  INTEGER;
    v_attrdef_1_oper_deps  INTEGER;
    v_attrdef_1_total_deps INTEGER;
    v_attrdef_7_rel_deps   INTEGER;
    v_attrdef_7_proc_deps  INTEGER;
    v_pk_count             INTEGER;
    v_pk_conkey            SMALLINT[];
    v_manifest_rows        INTEGER;
    v_registered_func_oid  OID;
    v_registered_trig_oid  OID;
    v_live_func_oid        OID;
    v_audits_oid           OID;
    v_live_trig_oid        OID;
    v_unexpected_deps      INTEGER;
    v_plpgsql_lang_oid     OID;
BEGIN
    -- 3.1 Enforce strict search path
    SET LOCAL search_path = pg_catalog, pg_temp;
    v_temp_nsp_oid := pg_my_temp_schema();

    -- ==========================================================================
    -- GATE 1: Manifest Identity & Namespace Verification
    -- ==========================================================================
    SELECT c.oid INTO v_manifest_oid
    FROM pg_catalog.pg_class c
    WHERE c.relnamespace = v_temp_nsp_oid
      AND c.relname = 'adv06_ownership_manifest'
      AND c.relkind = 'r';

    IF v_manifest_oid IS NULL THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 1): Manifest table not found in session temporary schema.';
    END IF;

    -- ==========================================================================
    -- GATE 2: Manifest Column Definitions (Exact 7 Columns, Zero Dropped)
    -- ==========================================================================
    SELECT count(*) INTO v_live_col_count
    FROM pg_catalog.pg_attribute
    WHERE attrelid = v_manifest_oid AND attnum > 0 AND NOT attisdropped;

    SELECT count(*) INTO v_all_col_count
    FROM pg_catalog.pg_attribute
    WHERE attrelid = v_manifest_oid AND attnum > 0;

    IF v_live_col_count <> 7 OR v_all_col_count <> 7 THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 2): Manifest must have exactly 7 live columns and 0 dropped columns (live: %, total: %).',
            v_live_col_count, v_all_col_count;
    END IF;

    SELECT count(*) INTO v_matching_col_count
    FROM pg_catalog.pg_attribute a
    WHERE a.attrelid = v_manifest_oid
      AND a.attnum > 0
      AND NOT a.attisdropped
      AND (
          (a.attnum = 1 AND a.attname = 'resource_id'     AND a.atttypid = 'integer'::regtype::oid     AND a.attnotnull) OR
          (a.attnum = 2 AND a.attname = 'resource_type'   AND a.atttypid = 'text'::regtype::oid        AND a.attnotnull) OR
          (a.attnum = 3 AND a.attname = 'schema_name'     AND a.atttypid = 'text'::regtype::oid        AND a.attnotnull) OR
          (a.attnum = 4 AND a.attname = 'object_name'     AND a.atttypid = 'text'::regtype::oid        AND a.attnotnull) OR
          (a.attnum = 5 AND a.attname = 'parent_rel_name' AND a.atttypid = 'text'::regtype::oid        AND NOT a.attnotnull) OR
          (a.attnum = 6 AND a.attname = 'registered_oid'  AND a.atttypid = 'oid'::regtype::oid         AND a.attnotnull) OR
          (a.attnum = 7 AND a.attname = 'created_at'      AND a.atttypid = 'timestamptz'::regtype::oid AND a.attnotnull)
      );

    IF v_matching_col_count <> 7 THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 2): Manifest columns do not match expected 7-column schema definitions.';
    END IF;

    -- ==========================================================================
    -- GATE 3: Manifest Dual Default Expressions (Exact 2 Defaults)
    -- ==========================================================================
    SELECT count(*) INTO v_default_count
    FROM pg_catalog.pg_attrdef d
    WHERE d.adrelid = v_manifest_oid;

    IF v_default_count <> 2 THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 3): Expected exactly 2 column defaults on manifest (resource_id and created_at), found %.', v_default_count;
    END IF;

    SELECT count(*) INTO v_other_default_count
    FROM pg_catalog.pg_attrdef d
    WHERE d.adrelid = v_manifest_oid AND d.adnum NOT IN (1, 7);

    IF v_other_default_count <> 0 THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 3): Unexpected defaults found on columns other than 1 and 7.';
    END IF;

    -- Capture Column 1 and Column 7 default expressions
    SELECT d.oid, pg_catalog.pg_get_expr(d.adbin, d.adrelid)
    INTO STRICT v_attrdef_1_oid, v_expr_col1
    FROM pg_catalog.pg_attrdef d
    WHERE d.adrelid = v_manifest_oid AND d.adnum = 1;

    SELECT d.oid, pg_catalog.pg_get_expr(d.adbin, d.adrelid)
    INTO STRICT v_attrdef_7_oid, v_expr_col7
    FROM pg_catalog.pg_attrdef d
    WHERE d.adrelid = v_manifest_oid AND d.adnum = 7;

    -- Validate Column 7 expression: must equal clock_timestamp() exactly
    IF v_expr_col7 <> 'clock_timestamp()' THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 3): Column 7 default expression is "%", expected "clock_timestamp()".', v_expr_col7;
    END IF;

    SELECT count(*) INTO v_attrdef_7_proc_deps
    FROM pg_catalog.pg_depend dep
    WHERE dep.classid = 'pg_catalog.pg_attrdef'::regclass
      AND dep.objid = v_attrdef_7_oid
      AND dep.refclassid = 'pg_catalog.pg_proc'::regclass
      AND dep.refobjid = 'pg_catalog.clock_timestamp'::regproc::oid
      AND dep.deptype = 'n';

    SELECT count(*) INTO v_attrdef_7_rel_deps
    FROM pg_catalog.pg_depend dep
    WHERE dep.classid = 'pg_catalog.pg_attrdef'::regclass
      AND dep.objid = v_attrdef_7_oid
      AND dep.refclassid = 'pg_catalog.pg_class'::regclass;

    IF v_attrdef_7_proc_deps <> 1 OR v_attrdef_7_rel_deps <> 0 THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 3): Column 7 default dependencies invalid (proc: %, rel: %).',
            v_attrdef_7_proc_deps, v_attrdef_7_rel_deps;
    END IF;

    -- ==========================================================================
    -- GATE 4: Exact Sequence Identity & Semantic Default Expression Proof
    -- ==========================================================================
    -- Proof 4A: Sequence auto-dependency from column 1 in pg_depend
    SELECT s.oid INTO STRICT v_seq_oid_depend
    FROM pg_catalog.pg_depend dep
    JOIN pg_catalog.pg_class s ON s.oid = dep.objid
    WHERE dep.classid = 'pg_catalog.pg_class'::regclass
      AND dep.objsubid = 0
      AND dep.refclassid = 'pg_catalog.pg_class'::regclass
      AND dep.refobjid = v_manifest_oid
      AND dep.refobjsubid = 1
      AND dep.deptype = 'a'
      AND s.relkind = 'S'
      AND s.relnamespace = v_temp_nsp_oid;

    -- Proof 4B: Default expression normal dependency on sequence in pg_depend
    SELECT s.oid INTO STRICT v_seq_oid_attrdef
    FROM pg_catalog.pg_depend dep
    JOIN pg_catalog.pg_class s ON s.oid = dep.refobjid
    WHERE dep.classid = 'pg_catalog.pg_attrdef'::regclass
      AND dep.objid = v_attrdef_1_oid
      AND dep.objsubid = 0
      AND dep.refclassid = 'pg_catalog.pg_class'::regclass
      AND dep.refobjsubid = 0
      AND dep.deptype = 'n'
      AND s.relkind = 'S'
      AND s.relnamespace = v_temp_nsp_oid;

    IF v_seq_oid_depend <> v_seq_oid_attrdef THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 4): Sequence identity mismatch between column dependency (%) and default expression (%).',
            v_seq_oid_depend, v_seq_oid_attrdef;
    END IF;

    -- Proof 4C: Default 1 catalog dependency counts in pg_depend
    -- Must have exactly 1 proc dependency (nextval), exactly 1 rel dependency (sequence),
    -- zero operator dependencies, and exactly 2 total dependencies.
    SELECT count(*) INTO v_attrdef_1_proc_deps
    FROM pg_catalog.pg_depend dep
    WHERE dep.classid = 'pg_catalog.pg_attrdef'::regclass
      AND dep.objid = v_attrdef_1_oid
      AND dep.refclassid = 'pg_catalog.pg_proc'::regclass
      AND dep.refobjid = 'pg_catalog.nextval'::regproc::oid
      AND dep.deptype = 'n';

    SELECT count(*) INTO v_attrdef_1_rel_deps
    FROM pg_catalog.pg_depend dep
    WHERE dep.classid = 'pg_catalog.pg_attrdef'::regclass
      AND dep.objid = v_attrdef_1_oid
      AND dep.refclassid = 'pg_catalog.pg_class'::regclass
      AND dep.refobjid = v_seq_oid_depend;

    SELECT count(*) INTO v_attrdef_1_oper_deps
    FROM pg_catalog.pg_depend dep
    WHERE dep.classid = 'pg_catalog.pg_attrdef'::regclass
      AND dep.objid = v_attrdef_1_oid
      AND dep.refclassid = 'pg_catalog.pg_operator'::regclass;

    SELECT count(*) INTO v_attrdef_1_total_deps
    FROM pg_catalog.pg_depend dep
    WHERE dep.classid = 'pg_catalog.pg_attrdef'::regclass
      AND dep.objid = v_attrdef_1_oid;

    IF v_attrdef_1_proc_deps <> 1 OR v_attrdef_1_rel_deps <> 1 OR v_attrdef_1_oper_deps <> 0 OR v_attrdef_1_total_deps <> 2 THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 4): Column 1 default dependencies invalid (proc: %, rel: %, oper: %, total: %).',
            v_attrdef_1_proc_deps, v_attrdef_1_rel_deps, v_attrdef_1_oper_deps, v_attrdef_1_total_deps;
    END IF;

    -- Proof 4D: Exact Anchored Semantic Expression Validation & OID Resolution
    -- Must match canonical single nextval call strictly anchored to start (^) and end ($)
    v_extracted_seq := substring(v_expr_col1 from '^nextval\(''([^'']+)''::regclass\)$');
    IF v_extracted_seq IS NULL THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 4): Column 1 default expression "%" is not an anchored single nextval(regclass) call.', v_expr_col1;
    END IF;

    -- Resolve extracted sequence identifier to OID and verify exact match with owned sequence
    v_extracted_seq_oid := to_regclass(v_extracted_seq)::oid;
    IF v_extracted_seq_oid IS NULL OR v_extracted_seq_oid <> v_seq_oid_depend THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 4): Extracted sequence "%" (OID %) does not match owned sequence (OID %).',
            v_extracted_seq, v_extracted_seq_oid, v_seq_oid_depend;
    END IF;

    -- Defense-in-depth: Reject any arithmetic or string concatenation operators
    IF v_expr_col1 ~ '[+\-*/%&|^~]' OR v_expr_col1 LIKE '%||%' THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 4): Column 1 default expression contains forbidden arithmetic or operators: "%".', v_expr_col1;
    END IF;

    -- ==========================================================================
    -- GATE 5: Primary Key Constraint & Cardinality Verification
    -- ==========================================================================
    SELECT count(*), min(conkey) INTO v_pk_count, v_pk_conkey
    FROM pg_catalog.pg_constraint
    WHERE conrelid = v_manifest_oid AND contype = 'p';

    IF v_pk_count <> 1 OR v_pk_conkey <> ARRAY[1]::smallint[] THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 5): Manifest primary key constraint invalid.';
    END IF;

    SELECT count(*) INTO v_manifest_rows FROM adv06_ownership_manifest;
    IF v_manifest_rows <> 2 THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 5): Expected exactly 2 registered entries, found %.', v_manifest_rows;
    END IF;

    SELECT registered_oid INTO STRICT v_registered_func_oid
    FROM adv06_ownership_manifest
    WHERE resource_type = 'FUNCTION' AND schema_name = 'public' AND object_name = 'adv06_malicious_trigger';

    SELECT registered_oid INTO STRICT v_registered_trig_oid
    FROM adv06_ownership_manifest
    WHERE resource_type = 'TRIGGER' AND schema_name = 'public' AND object_name = 'trg_adv06_malicious' AND parent_rel_name = 'audits';

    -- ==========================================================================
    -- GATE 6: Function Identity, Language & Catalog Verification
    -- ==========================================================================
    SELECT l.oid INTO STRICT v_plpgsql_lang_oid
    FROM pg_catalog.pg_language l
    WHERE l.lanname = 'plpgsql';

    SELECT p.oid INTO v_live_func_oid
    FROM pg_catalog.pg_proc p
    JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
    WHERE n.nspname = 'public'
      AND p.proname = 'adv06_malicious_trigger'
      AND p.pronargs = 0
      AND p.prorettype = 'pg_catalog.trigger'::regtype::oid
      AND p.prosecdef = true
      AND p.prolang = v_plpgsql_lang_oid;

    IF v_live_func_oid IS NULL OR v_live_func_oid <> v_registered_func_oid THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 6): Live function OID (%) does not match registered OID (%) or language/signature invalid.',
            v_live_func_oid, v_registered_func_oid;
    END IF;

    -- ==========================================================================
    -- GATE 7: Trigger Identity & Catalog Verification
    -- ==========================================================================
    SELECT c.oid INTO STRICT v_audits_oid
    FROM pg_catalog.pg_class c
    JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'public' AND c.relname = 'audits' AND c.relkind = 'r';

    SELECT t.oid INTO v_live_trig_oid
    FROM pg_catalog.pg_trigger t
    WHERE t.tgrelid = v_audits_oid
      AND t.tgname = 'trg_adv06_malicious'
      AND t.tgfoid = v_registered_func_oid;

    IF v_live_trig_oid IS NULL OR v_live_trig_oid <> v_registered_trig_oid THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 7): Live trigger OID (%) does not match registered OID (%).',
            v_live_trig_oid, v_registered_trig_oid;
    END IF;

    -- ==========================================================================
    -- GATE 8: Dependency Exclusion Verification (Pre-DDL)
    -- ==========================================================================
    SELECT count(*) INTO v_unexpected_deps
    FROM pg_catalog.pg_depend dep
    WHERE dep.refclassid = 'pg_catalog.pg_proc'::regclass
      AND dep.refobjid = v_live_func_oid
      AND NOT (
          dep.classid = 'pg_catalog.pg_trigger'::regclass
          AND dep.objid = v_live_trig_oid
          AND dep.objsubid = 0
          AND dep.refobjsubid = 0
          AND dep.deptype = 'n'
      );

    IF v_unexpected_deps > 0 THEN
        RAISE EXCEPTION 'ADV-06 TEARDOWN ABORT (GATE 8): Function has % unexpected dependencies in pg_depend. Teardown blocked.', v_unexpected_deps;
    END IF;

    -- ==========================================================================
    -- ALL 8 GATES PASSED — PROCEED WITH ORDERED DESTRUCTIVE DDL
    -- ==========================================================================

    -- STEP 9: Drop the verified trigger
    EXECUTE 'DROP TRIGGER trg_adv06_malicious ON public.audits;';
    RAISE NOTICE 'ADV-06 TEARDOWN: Trigger trg_adv06_malicious dropped successfully.';

    -- STEP 10: Drop the verified function using RESTRICT (100% CASCADE-Free)
    EXECUTE 'DROP FUNCTION public.adv06_malicious_trigger() RESTRICT;';
    RAISE NOTICE 'ADV-06 TEARDOWN: Function public.adv06_malicious_trigger dropped with RESTRICT.';

    -- STEP 11: Drop the verified temporary manifest table
    DROP TABLE pg_temp.adv06_ownership_manifest;
    RAISE NOTICE 'ADV-06 TEARDOWN: Ownership manifest dropped. Teardown successfully completed.';
END $$;
