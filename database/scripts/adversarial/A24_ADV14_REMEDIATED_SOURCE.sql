-- ==============================================================================
-- ZU-ISO-System — Task 02-A.24: ADV-14 Exact Row Manifest & Child-First Teardown
-- File: A24_ADV14_REMEDIATED_SOURCE.sql
-- Review Classification: STATIC SPECIFICATION / UNCOMPILED / UNEXECUTED
-- Engine: PostgreSQL 18+ (Compatible with PostgreSQL 14+)
-- Security Policy: Exact-Two Row Manifest, Length-Framed V1-SHA256, Explicit Child-First Deletion
-- ==============================================================================

-- ------------------------------------------------------------------------------
-- 1. FIXTURE SETUP: ROW INSERTION & LENGTH-FRAMED V1-SHA256 MANIFEST
-- ------------------------------------------------------------------------------
DO $$
DECLARE
    v_audits_oid      OID;
    v_findings_oid    OID;

    v_audit_pk        UUID := gen_random_uuid();
    v_finding_pk      UUID := gen_random_uuid();

    v_audit_title     TEXT := 'ADV14_FIXTURE_PARENT_AUDIT';
    v_finding_desc    TEXT := 'ADV14_FIXTURE_CHILD_FINDING';

    v_canonical_audit TEXT;
    v_canonical_find  TEXT;
    v_hash_audit      TEXT;
    v_hash_find       TEXT;

    v_manifest_count  INTEGER;
    v_parent_count    INTEGER;
    v_child_count     INTEGER;
BEGIN
    -- 1.1 Pin search path
    SET LOCAL search_path = pg_catalog, pg_temp;

    -- 1.2 Resolve Target Table OIDs
    SELECT c.oid INTO v_audits_oid
    FROM pg_catalog.pg_class c
    JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'public' AND c.relname = 'audits' AND c.relkind = 'r';

    SELECT c.oid INTO v_findings_oid
    FROM pg_catalog.pg_class c
    JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'public' AND c.relname = 'audit_findings' AND c.relkind = 'r';

    IF v_audits_oid IS NULL OR v_findings_oid IS NULL THEN
        RAISE EXCEPTION 'ADV-14 SETUP FAILED: public.audits or public.audit_findings relation not found.';
    END IF;

    -- 1.3 Create Temporary Row Manifest Table
    CREATE TEMP TABLE IF NOT EXISTS adv14_row_manifest (
        manifest_id       SERIAL PRIMARY KEY,
        deletion_order    INT NOT NULL, -- 1 = Child (audit_findings), 2 = Parent (audits)
        schema_name       TEXT NOT NULL,
        table_name        TEXT NOT NULL,
        registered_oid    OID NOT NULL,
        row_pk            UUID NOT NULL,
        hash_version      TEXT NOT NULL,
        expected_hash     TEXT NOT NULL,
        created_at        TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
    );
    TRUNCATE TABLE adv14_row_manifest;

    -- 1.4 Insert Fixture Parent Row (public.audits)
    INSERT INTO public.audits (id, title, status, created_at)
    VALUES (v_audit_pk, v_audit_title, 'IN_PROGRESS', clock_timestamp());

    -- 1.5 Insert Fixture Child Row (public.audit_findings referencing parent)
    INSERT INTO public.audit_findings (id, audit_id, description, status, created_at)
    VALUES (v_finding_pk, v_audit_pk, v_finding_desc, 'OPEN', clock_timestamp());

    -- 1.6 Compute Length-Framed V1-SHA256 Hashes
    -- Format: V1-SHA256:len|val|len|val...
    v_canonical_find := length(v_finding_pk::text) || '|' || v_finding_pk::text || '|' ||
                        length(v_audit_pk::text)   || '|' || v_audit_pk::text   || '|' ||
                        length(v_finding_desc)     || '|' || v_finding_desc;
    v_hash_find := 'V1-SHA256:' || encode(digest(v_canonical_find, 'sha256'), 'hex');

    v_canonical_audit := length(v_audit_pk::text)   || '|' || v_audit_pk::text   || '|' ||
                         length(v_audit_title)      || '|' || v_audit_title;
    v_hash_audit := 'V1-SHA256:' || encode(digest(v_canonical_audit, 'sha256'), 'hex');

    -- 1.7 Register Exactly Two Manifest Records with Explicit Deletion Order
    -- Order 1: Child record
    INSERT INTO adv14_row_manifest (deletion_order, schema_name, table_name, registered_oid, row_pk, hash_version, expected_hash)
    VALUES (1, 'public', 'audit_findings', v_findings_oid, v_finding_pk, 'V1-SHA256', v_hash_find);

    -- Order 2: Parent record
    INSERT INTO adv14_row_manifest (deletion_order, schema_name, table_name, registered_oid, row_pk, hash_version, expected_hash)
    VALUES (2, 'public', 'audits', v_audits_oid, v_audit_pk, 'V1-SHA256', v_hash_audit);

    -- 1.8 Verify Setup Manifest Invariants
    SELECT count(*) INTO v_manifest_count FROM adv14_row_manifest;
    IF v_manifest_count <> 2 THEN
        RAISE EXCEPTION 'ADV-14 SETUP INTEGRITY FAILURE: Manifest must contain exactly 2 entries, found %', v_manifest_count;
    END IF;

    SELECT count(*) INTO v_child_count FROM adv14_row_manifest WHERE deletion_order = 1 AND table_name = 'audit_findings';
    IF v_child_count <> 1 THEN
        RAISE EXCEPTION 'ADV-14 SETUP INTEGRITY FAILURE: Expected exactly 1 child entry at deletion_order=1, found %', v_child_count;
    END IF;

    SELECT count(*) INTO v_parent_count FROM adv14_row_manifest WHERE deletion_order = 2 AND table_name = 'audits';
    IF v_parent_count <> 1 THEN
        RAISE EXCEPTION 'ADV-14 SETUP INTEGRITY FAILURE: Expected exactly 1 parent entry at deletion_order=2, found %', v_parent_count;
    END IF;

    RAISE NOTICE 'ADV-14 SETUP SUCCESS: Fixture rows inserted and registered with V1-SHA256 hashes.';
END $$;


-- ------------------------------------------------------------------------------
-- 2. OWNERSHIP-PROVEN SAFE TEARDOWN (EXPLICIT CHILD-FIRST DELETION ORDER)
-- ------------------------------------------------------------------------------
DO $$
DECLARE
    v_total_manifest_count  INTEGER;
    v_child_entry_count     INTEGER;
    v_parent_entry_count    INTEGER;

    v_rec_child             RECORD;
    v_rec_parent            RECORD;

    v_live_findings_oid     OID;
    v_live_audits_oid       OID;

    v_actual_finding_desc   TEXT;
    v_actual_finding_aud_id UUID;
    v_actual_audit_title    TEXT;

    v_computed_find_hash    TEXT;
    v_computed_audit_hash   TEXT;

    v_deleted_count         INTEGER;
BEGIN
    -- 2.1 Enforce schema path isolation
    SET LOCAL search_path = pg_catalog, pg_temp;

    -- 2.2 Pre-Teardown Verification 1: Manifest Presence and Exact-Two Cardinality
    IF NOT EXISTS (
        SELECT 1 FROM pg_catalog.pg_class c
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE c.relname = 'adv14_row_manifest'
    ) THEN
        RAISE EXCEPTION 'ADV-14 TEARDOWN ABORT: Manifest table adv14_row_manifest not found.';
    END IF;

    SELECT count(*) INTO v_total_manifest_count FROM adv14_row_manifest;
    IF v_total_manifest_count <> 2 THEN
        RAISE EXCEPTION 'ADV-14 TEARDOWN ABORT: Cardinality violation. Expected exactly 2 manifest records, found %', v_total_manifest_count;
    END IF;

    -- 2.3 Pre-Teardown Verification 2: Verify Exactly One Child and Exactly One Parent Entry
    SELECT count(*) INTO v_child_entry_count
    FROM adv14_row_manifest
    WHERE deletion_order = 1 AND schema_name = 'public' AND table_name = 'audit_findings';

    IF v_child_entry_count <> 1 THEN
        RAISE EXCEPTION 'ADV-14 TEARDOWN ABORT: Expected exactly 1 child entry for public.audit_findings, found %', v_child_entry_count;
    END IF;

    SELECT count(*) INTO v_parent_entry_count
    FROM adv14_row_manifest
    WHERE deletion_order = 2 AND schema_name = 'public' AND table_name = 'audits';

    IF v_parent_entry_count <> 1 THEN
        RAISE EXCEPTION 'ADV-14 TEARDOWN ABORT: Expected exactly 1 parent entry for public.audits, found %', v_parent_entry_count;
    END IF;

    -- Retrieve records
    SELECT * INTO v_rec_child FROM adv14_row_manifest WHERE deletion_order = 1;
    SELECT * INTO v_rec_parent FROM adv14_row_manifest WHERE deletion_order = 2;

    -- 2.4 Pre-Teardown Verification 3: Table OID Identity Matches Live Catalog
    SELECT c.oid INTO v_live_findings_oid
    FROM pg_catalog.pg_class c
    JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'public' AND c.relname = 'audit_findings' AND c.relkind = 'r';

    IF v_live_findings_oid <> v_rec_child.registered_oid THEN
        RAISE EXCEPTION 'ADV-14 OWNERSHIP VIOLATION: audit_findings live OID (%) <> registered OID (%).',
            v_live_findings_oid, v_rec_child.registered_oid;
    END IF;

    SELECT c.oid INTO v_live_audits_oid
    FROM pg_catalog.pg_class c
    JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'public' AND c.relname = 'audits' AND c.relkind = 'r';

    IF v_live_audits_oid <> v_rec_parent.registered_oid THEN
        RAISE EXCEPTION 'ADV-14 OWNERSHIP VIOLATION: audits live OID (%) <> registered OID (%).',
            v_live_audits_oid, v_rec_parent.registered_oid;
    END IF;

    -- 2.5 Pre-Teardown Verification 4: Hash Version & Value Verification for Child Row
    IF v_rec_child.hash_version <> 'V1-SHA256' THEN
        RAISE EXCEPTION 'ADV-14 TEARDOWN ABORT: Unsupported hash version % for child row', v_rec_child.hash_version;
    END IF;

    SELECT description, audit_id INTO v_actual_finding_desc, v_actual_finding_aud_id
    FROM public.audit_findings
    WHERE id = v_rec_child.row_pk;

    IF v_actual_finding_desc IS NULL THEN
        RAISE EXCEPTION 'ADV-14 TEARDOWN ABORT: Child row with PK % not found in public.audit_findings.', v_rec_child.row_pk;
    END IF;

    v_computed_find_hash := 'V1-SHA256:' || encode(digest(
        length(v_rec_child.row_pk::text)   || '|' || v_rec_child.row_pk::text   || '|' ||
        length(v_actual_finding_aud_id::text) || '|' || v_actual_finding_aud_id::text || '|' ||
        length(v_actual_finding_desc)      || '|' || v_actual_finding_desc,
        'sha256'
    ), 'hex');

    IF v_computed_find_hash <> v_rec_child.expected_hash THEN
        RAISE EXCEPTION 'ADV-14 OWNERSHIP VIOLATION: Child row hash mismatch! Expected %, computed %',
            v_rec_child.expected_hash, v_computed_find_hash;
    END IF;

    -- 2.6 Pre-Teardown Verification 5: Hash Version & Value Verification for Parent Row
    IF v_rec_parent.hash_version <> 'V1-SHA256' THEN
        RAISE EXCEPTION 'ADV-14 TEARDOWN ABORT: Unsupported hash version % for parent row', v_rec_parent.hash_version;
    END IF;

    SELECT title INTO v_actual_audit_title
    FROM public.audits
    WHERE id = v_rec_parent.row_pk;

    IF v_actual_audit_title IS NULL THEN
        RAISE EXCEPTION 'ADV-14 TEARDOWN ABORT: Parent row with PK % not found in public.audits.', v_rec_parent.row_pk;
    END IF;

    v_computed_audit_hash := 'V1-SHA256:' || encode(digest(
        length(v_rec_parent.row_pk::text) || '|' || v_rec_parent.row_pk::text || '|' ||
        length(v_actual_audit_title)      || '|' || v_actual_audit_title,
        'sha256'
    ), 'hex');

    IF v_computed_audit_hash <> v_rec_parent.expected_hash THEN
        RAISE EXCEPTION 'ADV-14 OWNERSHIP VIOLATION: Parent row hash mismatch! Expected %, computed %',
            v_rec_parent.expected_hash, v_computed_audit_hash;
    END IF;

    -- ALL PRE-TEARDOWN VERIFICATIONS COMPLETE BEFORE ANY DELETE STATEMENT
    RAISE NOTICE 'ADV-14 TEARDOWN: All ownership proofs, OID identities, and hashes verified. Beginning child-first deletion.';

    -- 2.7 EXECUTE DELETION STEP 1: Child Row (public.audit_findings)
    DELETE FROM public.audit_findings WHERE id = v_rec_child.row_pk;
    GET DIAGNOSTICS v_deleted_count = ROW_COUNT;
    IF v_deleted_count <> 1 THEN
        RAISE EXCEPTION 'ADV-14 TEARDOWN FAILURE: Expected exactly 1 child row deleted from audit_findings, deleted %', v_deleted_count;
    END IF;
    RAISE NOTICE 'ADV-14 TEARDOWN: Child row successfully deleted from public.audit_findings.';

    -- 2.8 EXECUTE DELETION STEP 2: Parent Row (public.audits)
    DELETE FROM public.audits WHERE id = v_rec_parent.row_pk;
    GET DIAGNOSTICS v_deleted_count = ROW_COUNT;
    IF v_deleted_count <> 1 THEN
        RAISE EXCEPTION 'ADV-14 TEARDOWN FAILURE: Expected exactly 1 parent row deleted from audits, deleted %', v_deleted_count;
    END IF;
    RAISE NOTICE 'ADV-14 TEARDOWN: Parent row successfully deleted from public.audits.';

    -- 2.9 Cleanup Manifest
    DROP TABLE adv14_row_manifest;
    RAISE NOTICE 'ADV-14 TEARDOWN COMPLETE: All fixture rows safely removed in child-first order and manifest cleaned.';
END $$;

