-- ==============================================================================
-- ZU-ISO-System — Task 02-A.24: ADV-47 / ADV-48 Schema-Safe Fixture & Teardown
-- File: A24_ADV47_48_REMEDIATED_SOURCE.sql
-- Review Classification: STATIC SPECIFICATION / UNCOMPILED / UNEXECUTED
-- Engine: PostgreSQL 18+ (Compatible with PostgreSQL 14+)
-- Security Policy: 100% CASCADE-Free, Explicit Search Path Pinning, Exact-One Manifest Registration
-- ==============================================================================

-- ------------------------------------------------------------------------------
-- 1. FIXTURE SETUP: ISOLATED SHADOW SCHEMA & TABLE REGISTRATION
-- ------------------------------------------------------------------------------
DO $$
DECLARE
    v_schema_oid   OID;
    v_table_oid    OID;
    v_schema_count INTEGER;
    v_table_count  INTEGER;
BEGIN
    -- 1.1 Pin search path to avoid accidental resolution to active working schemas
    SET LOCAL search_path = pg_catalog, pg_temp;

    -- 1.2 Create Session Temporary Manifest Table
    CREATE TEMP TABLE IF NOT EXISTS adv47_ownership_manifest (
        resource_id       SERIAL PRIMARY KEY,
        resource_type     TEXT NOT NULL,
        schema_name       TEXT NOT NULL,
        object_name       TEXT NOT NULL,
        registered_oid    OID NOT NULL,
        created_at        TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp()
    );
    TRUNCATE TABLE adv47_ownership_manifest;

    -- 1.3 Create Adversarial Shadow Schema
    CREATE SCHEMA IF NOT EXISTS adv47_isolated_tenant;

    SELECT oid INTO v_schema_oid
    FROM pg_catalog.pg_namespace
    WHERE nspname = 'adv47_isolated_tenant';

    IF v_schema_oid IS NULL THEN
        RAISE EXCEPTION 'ADV-47 SETUP FAILED: Schema adv47_isolated_tenant could not be created or resolved.';
    END IF;

    -- Register Schema in Manifest (Exact-One Record)
    INSERT INTO adv47_ownership_manifest (resource_type, schema_name, object_name, registered_oid)
    VALUES ('SCHEMA', 'adv47_isolated_tenant', 'adv47_isolated_tenant', v_schema_oid);

    -- 1.4 Create Adversarial Shadow Table within Isolated Schema
    CREATE TABLE IF NOT EXISTS adv47_isolated_tenant.adv47_audits_shadow (
        id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
        audit_title TEXT NOT NULL,
        tamper_flag BOOLEAN NOT NULL DEFAULT true
    );

    SELECT c.oid INTO v_table_oid
    FROM pg_catalog.pg_class c
    WHERE c.relnamespace = v_schema_oid AND c.relname = 'adv47_audits_shadow' AND c.relkind = 'r';

    IF v_table_oid IS NULL THEN
        RAISE EXCEPTION 'ADV-47 SETUP FAILED: Table adv47_isolated_tenant.adv47_audits_shadow could not be created or resolved.';
    END IF;

    -- Register Table in Manifest (Exact-One Record)
    INSERT INTO adv47_ownership_manifest (resource_type, schema_name, object_name, registered_oid)
    VALUES ('TABLE', 'adv47_isolated_tenant', 'adv47_audits_shadow', v_table_oid);

    -- 1.5 Assert Exact-One Manifest Integrity at Setup Completion
    SELECT count(*) INTO v_schema_count FROM adv47_ownership_manifest WHERE resource_type = 'SCHEMA';
    IF v_schema_count <> 1 THEN
        RAISE EXCEPTION 'ADV-47 SETUP INTEGRITY FAILURE: Expected exactly 1 SCHEMA registered, found %', v_schema_count;
    END IF;

    SELECT count(*) INTO v_table_count FROM adv47_ownership_manifest WHERE resource_type = 'TABLE';
    IF v_table_count <> 1 THEN
        RAISE EXCEPTION 'ADV-47 SETUP INTEGRITY FAILURE: Expected exactly 1 TABLE registered, found %', v_table_count;
    END IF;

    RAISE NOTICE 'ADV-47 SETUP SUCCESS: Isolated schema and table created and registered in ownership manifest.';
END $$;


-- ------------------------------------------------------------------------------
-- 2. OWNERSHIP-PROVEN SAFE TEARDOWN (100% CASCADE-FREE RESTRICT CLEANUP)
-- ------------------------------------------------------------------------------
DO $$
DECLARE
    v_total_manifest_count  INTEGER;
    v_schema_entry_count    INTEGER;
    v_table_entry_count     INTEGER;

    v_registered_schema_oid OID;
    v_registered_table_oid  OID;
    v_live_schema_oid       OID;
    v_live_table_oid        OID;
    v_remaining_objects     INTEGER;
BEGIN
    -- 2.1 Enforce strict schema path isolation during teardown
    SET LOCAL search_path = pg_catalog, pg_temp;

    -- 2.2 Verify Manifest Existence & Exact-One Cardinality Validation
    IF NOT EXISTS (
        SELECT 1 FROM pg_catalog.pg_class c
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE c.relname = 'adv47_ownership_manifest'
    ) THEN
        RAISE EXCEPTION 'ADV-47 TEARDOWN ABORT: adv47_ownership_manifest missing. Refusing to perform unverified drops.';
    END IF;

    -- Total count must equal exactly 2 (1 SCHEMA + 1 TABLE)
    SELECT count(*) INTO v_total_manifest_count FROM adv47_ownership_manifest;
    IF v_total_manifest_count <> 2 THEN
        RAISE EXCEPTION 'ADV-47 TEARDOWN ABORT: Manifest cardinality violation. Expected exactly 2 total entries, found %.', v_total_manifest_count;
    END IF;

    -- Exact-One entry for Schema
    SELECT count(*), min(registered_oid) INTO v_schema_entry_count, v_registered_schema_oid
    FROM adv47_ownership_manifest
    WHERE resource_type = 'SCHEMA' AND schema_name = 'adv47_isolated_tenant' AND object_name = 'adv47_isolated_tenant';

    IF v_schema_entry_count <> 1 THEN
        RAISE EXCEPTION 'ADV-47 TEARDOWN ABORT: Manifest must contain exactly 1 entry for schema adv47_isolated_tenant, found %.', v_schema_entry_count;
    END IF;

    -- Exact-One entry for Table
    SELECT count(*), min(registered_oid) INTO v_table_entry_count, v_registered_table_oid
    FROM adv47_ownership_manifest
    WHERE resource_type = 'TABLE' AND schema_name = 'adv47_isolated_tenant' AND object_name = 'adv47_audits_shadow';

    IF v_table_entry_count <> 1 THEN
        RAISE EXCEPTION 'ADV-47 TEARDOWN ABORT: Manifest must contain exactly 1 entry for table adv47_audits_shadow, found %.', v_table_entry_count;
    END IF;

    -- 2.3 Verify Live Schema Identity & OID Match
    SELECT oid INTO v_live_schema_oid
    FROM pg_catalog.pg_namespace
    WHERE nspname = 'adv47_isolated_tenant';

    IF v_live_schema_oid IS NULL THEN
        RAISE EXCEPTION 'ADV-47 TEARDOWN ABORT: Schema adv47_isolated_tenant not found in catalog.';
    END IF;

    IF v_live_schema_oid <> v_registered_schema_oid THEN
        RAISE EXCEPTION 'ADV-47 OWNERSHIP VIOLATION: Schema OID mismatch. Live OID (%) <> Registered OID (%). Dropping aborted.',
            v_live_schema_oid, v_registered_schema_oid;
    END IF;

    -- 2.4 Verify Live Table Identity & OID Match
    SELECT c.oid INTO v_live_table_oid
    FROM pg_catalog.pg_class c
    WHERE c.relnamespace = v_live_schema_oid AND c.relname = 'adv47_audits_shadow' AND c.relkind = 'r';

    IF v_live_table_oid IS NULL THEN
        RAISE EXCEPTION 'ADV-47 TEARDOWN ABORT: Table adv47_audits_shadow not found in schema adv47_isolated_tenant.';
    END IF;

    IF v_live_table_oid <> v_registered_table_oid THEN
        RAISE EXCEPTION 'ADV-47 OWNERSHIP VIOLATION: Table OID mismatch. Live OID (%) <> Registered OID (%). Dropping aborted.',
            v_live_table_oid, v_registered_table_oid;
    END IF;

    -- 2.5 Stage 1: Safe Drop Table strictly using RESTRICT (Zero CASCADE)
    EXECUTE 'DROP TABLE adv47_isolated_tenant.adv47_audits_shadow RESTRICT;';
    RAISE NOTICE 'ADV-47 TEARDOWN: Table adv47_isolated_tenant.adv47_audits_shadow successfully dropped with RESTRICT.';

    -- 2.6 Verify No Remaining Objects in Isolated Schema Before Dropping Schema
    SELECT count(*) INTO v_remaining_objects
    FROM pg_catalog.pg_class c
    WHERE c.relnamespace = v_live_schema_oid;

    IF v_remaining_objects > 0 THEN
        RAISE EXCEPTION 'ADV-47 TEARDOWN ABORT: Schema adv47_isolated_tenant contains % untracked objects. Refusing to drop schema.', v_remaining_objects;
    END IF;

    -- 2.7 Stage 2: Safe Drop Schema strictly using RESTRICT (Zero CASCADE)
    EXECUTE 'DROP SCHEMA adv47_isolated_tenant RESTRICT;';
    RAISE NOTICE 'ADV-47 TEARDOWN: Schema adv47_isolated_tenant successfully dropped with RESTRICT.';

    -- 2.8 Cleanup Manifest
    DROP TABLE adv47_ownership_manifest;
    RAISE NOTICE 'ADV-47 TEARDOWN COMPLETE: All fixture resources verified, safely removed, and manifest dropped.';
END $$;

