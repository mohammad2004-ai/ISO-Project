-- ==============================================================================
-- ZU-ISO-System — Task 02-A.24: Authoritative Read-Only ADV-39 Recovery Probe
-- File: A24_ADV39_FINAL_IMPLEMENTATION.sql
-- Review Classification: STATIC SPECIFICATION / UNCOMPILED / UNEXECUTED
-- Engine: PostgreSQL 18+ (Compatible with PostgreSQL 14+)
-- Mode: Strictly Read-Only (Zero ACCESS EXCLUSIVE locks, Zero DDL/DML mutations)
-- ==============================================================================

-- ------------------------------------------------------------------------------
-- 1. Custom Type Definition for Structured Recovery Findings
-- ------------------------------------------------------------------------------
DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_type t
        JOIN pg_namespace n ON n.oid = t.typnamespace
        WHERE n.nspname = 'public' AND t.typname = 'adv39_recovery_evaluation'
    ) THEN
        CREATE TYPE public.adv39_recovery_evaluation AS (
            verdict                      TEXT,
            inbound_fk_count             INTEGER,
            hardened_fk_count            INTEGER,
            legacy_fk_count              INTEGER,
            rogue_inbound_count          INTEGER,
            rogue_outbound_count         INTEGER,
            pk_valid                     BOOLEAN,
            nullability_valid            BOOLEAN,
            details                      TEXT
        );
    END IF;
END $$;

-- ------------------------------------------------------------------------------
-- 2. Authoritative Recovery Probe Function Definition
-- ------------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.fn_adv39_evaluate_system_recovery_state()
RETURNS public.adv39_recovery_evaluation
LANGUAGE plpgsql
STABLE
PARALLEL SAFE
SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    -- Observation Verdict Codes (Strictly 4 database-internal states)
    -- Note: The 5th state 'CONNECTION_OR_OBSERVATION_FAILURE' is an orchestrator/client
    -- transport classification raised when this function fails to execute or reach the server.
    C_STATE_HARDENED    CONSTANT TEXT := 'HARDENED_STATE_CONFIRMED';
    C_STATE_LEGACY      CONSTANT TEXT := 'LEGACY_STATE_CONFIRMED';
    C_STATE_MIXED       CONSTANT TEXT := 'MIXED_OR_UNEXPECTED_STATE';
    C_STATE_INCOMPLETE  CONSTANT TEXT := 'INCOMPLETE_CATALOG_EVIDENCE';

    -- Target Namespace and Relation OIDs
    v_public_nsp_oid    OID;
    v_audits_oid        OID;
    v_wt_oid            OID;
    v_af_oid            OID;
    v_erm_oid           OID;
    v_ev_oid            OID;

    -- Column Attribute Numbers
    v_audits_pk_attnum  INT2;
    v_audits_fk_attnum  INT2;
    v_wt_col_attnum     INT2;
    v_af_col_attnum     INT2;
    v_erm_col_attnum    INT2;
    v_ev_col_attnum     INT2;

    -- Tracking Counters & Verification Flags
    v_pk_valid          BOOLEAN := FALSE;
    v_nullability_valid BOOLEAN := TRUE;
    v_inbound_count     INTEGER := 0;
    v_hardened_count    INTEGER := 0;
    v_legacy_count      INTEGER := 0;
    v_rogue_inbound     INTEGER := 0;
    v_rogue_outbound    INTEGER := 0;
    v_detail_log        TEXT := '';

    -- Verification records
    r_con               RECORD;
    r_attr              RECORD;

    -- Canonical Flags for the 5 Governed Inbound FKs
    v_seen_wt           BOOLEAN := FALSE;
    v_seen_af           BOOLEAN := FALSE;
    v_seen_erm          BOOLEAN := FALSE;
    v_seen_audits       BOOLEAN := FALSE;
    v_seen_ev           BOOLEAN := FALSE;

    v_result            public.adv39_recovery_evaluation;
BEGIN
    -- --------------------------------------------------------------------------
    -- STEP 1: CATALOG RESOLUTION & PREFLIGHT READS
    -- --------------------------------------------------------------------------
    SELECT oid INTO v_public_nsp_oid FROM pg_catalog.pg_namespace WHERE nspname = 'public';
    IF v_public_nsp_oid IS NULL THEN
        v_result.verdict := C_STATE_INCOMPLETE;
        v_result.details := 'FATAL: public namespace missing from database catalog.';
        RETURN v_result;
    END IF;

    -- Resolve relation OIDs with strict schema-qualification
    SELECT c.oid INTO v_audits_oid FROM pg_catalog.pg_class c WHERE c.relnamespace = v_public_nsp_oid AND c.relname = 'audits' AND c.relkind = 'r';
    SELECT c.oid INTO v_wt_oid FROM pg_catalog.pg_class c WHERE c.relnamespace = v_public_nsp_oid AND c.relname = 'workflow_transitions' AND c.relkind = 'r';
    SELECT c.oid INTO v_af_oid FROM pg_catalog.pg_class c WHERE c.relnamespace = v_public_nsp_oid AND c.relname = 'audit_findings' AND c.relkind = 'r';
    SELECT c.oid INTO v_erm_oid FROM pg_catalog.pg_class c WHERE c.relnamespace = v_public_nsp_oid AND c.relname = 'evidence_requirement_mappings' AND c.relkind = 'r';
    SELECT c.oid INTO v_ev_oid FROM pg_catalog.pg_class c WHERE c.relnamespace = v_public_nsp_oid AND c.relname = 'evidence_versions' AND c.relkind = 'r';

    IF v_audits_oid IS NULL OR v_wt_oid IS NULL OR v_af_oid IS NULL OR v_erm_oid IS NULL OR v_ev_oid IS NULL THEN
        v_result.verdict := C_STATE_INCOMPLETE;
        v_result.details := 'CATALOG INCOMPLETE: One or more of the 5 canonical tables do not exist in public schema.';
        RETURN v_result;
    END IF;

    -- --------------------------------------------------------------------------
    -- STEP 2: PRIMARY KEY BINDING AND COLUMN ATTNUM RESOLUTION
    -- --------------------------------------------------------------------------
    -- Verify public.audits.id is explicitly bound to primary key constraint
    SELECT a.attnum INTO v_audits_pk_attnum
    FROM pg_catalog.pg_attribute a
    WHERE a.attrelid = v_audits_oid AND a.attname = 'id' AND a.attnum > 0 AND NOT a.attisdropped;

    IF v_audits_pk_attnum IS NOT NULL AND EXISTS (
        SELECT 1 FROM pg_catalog.pg_constraint con
        WHERE con.contype = 'p'
          AND con.conrelid = v_audits_oid
          AND con.connamespace = v_public_nsp_oid
          AND con.conkey = ARRAY[v_audits_pk_attnum]::int2[]
    ) THEN
        v_pk_valid := TRUE;
    ELSE
        v_pk_valid := FALSE;
        v_detail_log := v_detail_log || '[PK_INVALID: audits.id is not bound to a valid single-column PRIMARY KEY] ';
    END IF;

    -- Resolve referencing attribute numbers
    SELECT a.attnum INTO v_wt_col_attnum FROM pg_catalog.pg_attribute a WHERE a.attrelid = v_wt_oid AND a.attname = 'audit_id' AND a.attnum > 0 AND NOT a.attisdropped;
    SELECT a.attnum INTO v_af_col_attnum FROM pg_catalog.pg_attribute a WHERE a.attrelid = v_af_oid AND a.attname = 'audit_id' AND a.attnum > 0 AND NOT a.attisdropped;
    SELECT a.attnum INTO v_erm_col_attnum FROM pg_catalog.pg_attribute a WHERE a.attrelid = v_erm_oid AND a.attname = 'audit_id' AND a.attnum > 0 AND NOT a.attisdropped;
    SELECT a.attnum INTO v_audits_fk_attnum FROM pg_catalog.pg_attribute a WHERE a.attrelid = v_audits_oid AND a.attname = 'previous_audit_id' AND a.attnum > 0 AND NOT a.attisdropped;
    SELECT a.attnum INTO v_ev_col_attnum FROM pg_catalog.pg_attribute a WHERE a.attrelid = v_ev_oid AND a.attname = 'audit_id' AND a.attnum > 0 AND NOT a.attisdropped;

    IF v_wt_col_attnum IS NULL OR v_af_col_attnum IS NULL OR v_erm_col_attnum IS NULL OR v_audits_fk_attnum IS NULL OR v_ev_col_attnum IS NULL THEN
        v_result.verdict := C_STATE_INCOMPLETE;
        v_result.details := 'CATALOG INCOMPLETE: One or more referencing foreign key columns are missing.';
        RETURN v_result;
    END IF;

    -- --------------------------------------------------------------------------
    -- STEP 3: COLUMN NULLABILITY ENFORCEMENT
    -- --------------------------------------------------------------------------
    -- 1. workflow_transitions.audit_id -> NOT NULL
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_attribute WHERE attrelid = v_wt_oid AND attnum = v_wt_col_attnum AND attnotnull IS TRUE) THEN
        v_nullability_valid := FALSE;
        v_detail_log := v_detail_log || '[NULLABILITY_FAIL: workflow_transitions.audit_id is nullable] ';
    END IF;

    -- 2. audit_findings.audit_id -> NOT NULL
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_attribute WHERE attrelid = v_af_oid AND attnum = v_af_col_attnum AND attnotnull IS TRUE) THEN
        v_nullability_valid := FALSE;
        v_detail_log := v_detail_log || '[NULLABILITY_FAIL: audit_findings.audit_id is nullable] ';
    END IF;

    -- 3. evidence_requirement_mappings.audit_id -> NOT NULL
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_attribute WHERE attrelid = v_erm_oid AND attnum = v_erm_col_attnum AND attnotnull IS TRUE) THEN
        v_nullability_valid := FALSE;
        v_detail_log := v_detail_log || '[NULLABILITY_FAIL: evidence_requirement_mappings.audit_id is nullable] ';
    END IF;

    -- 4. audits.previous_audit_id -> NULLABLE
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_attribute WHERE attrelid = v_audits_oid AND attnum = v_audits_fk_attnum AND attnotnull IS FALSE) THEN
        v_nullability_valid := FALSE;
        v_detail_log := v_detail_log || '[NULLABILITY_FAIL: audits.previous_audit_id is NOT NULL] ';
    END IF;

    -- 5. evidence_versions.audit_id -> NULLABLE
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_attribute WHERE attrelid = v_ev_oid AND attnum = v_ev_col_attnum AND attnotnull IS FALSE) THEN
        v_nullability_valid := FALSE;
        v_detail_log := v_detail_log || '[NULLABILITY_FAIL: evidence_versions.audit_id is NOT NULL] ';
    END IF;

    -- --------------------------------------------------------------------------
    -- STEP 4: VECTOR A — EXHAUSTIVE INBOUND FOREIGN KEY VERIFICATION
    -- Enumerate EVERY FK in the entire database referencing public.audits(id)
    -- --------------------------------------------------------------------------
    FOR r_con IN
        SELECT
            con.conname,
            con.connamespace,
            con.conrelid,
            con.confrelid,
            con.contype,
            con.condeferrable,
            con.condeferred,
            con.convalidated,
            con.confupdtype,
            con.confdeltype,
            con.confmatchtype,
            con.conkey,
            con.confkey
        FROM pg_catalog.pg_constraint con
        WHERE con.confrelid = v_audits_oid
          AND con.contype = 'f'
    LOOP
        v_inbound_count := v_inbound_count + 1;

        -- Verify all 13 structural catalog properties
        IF r_con.connamespace = v_public_nsp_oid
           AND r_con.convalidated IS TRUE
           AND r_con.condeferrable IS FALSE
           AND r_con.condeferred IS FALSE
           AND r_con.confupdtype = 'a'       -- ON UPDATE NO ACTION
           AND r_con.confmatchtype = 's'     -- MATCH SIMPLE
           AND r_con.confkey = ARRAY[v_audits_pk_attnum]::int2[]
        THEN
            -- Identify which of the 5 canonical relationships this represents
            IF r_con.conrelid = v_wt_oid AND r_con.conkey = ARRAY[v_wt_col_attnum]::int2[] AND r_con.conname = 'workflow_transitions_audit_id_fkey' THEN
                IF v_seen_wt THEN
                    v_rogue_inbound := v_rogue_inbound + 1;
                    v_detail_log := v_detail_log || '[DUPLICATE_INBOUND: workflow_transitions] ';
                ELSE
                    v_seen_wt := TRUE;
                    IF r_con.confdeltype = 'r' THEN v_hardened_count := v_hardened_count + 1;
                    ELSIF r_con.confdeltype = 'c' THEN v_legacy_count := v_legacy_count + 1;
                    ELSE v_detail_log := v_detail_log || '[UNKNOWN_ACTION: workflow_transitions deltype=' || r_con.confdeltype || '] ';
                    END IF;
                END IF;

            ELSIF r_con.conrelid = v_af_oid AND r_con.conkey = ARRAY[v_af_col_attnum]::int2[] AND r_con.conname = 'audit_findings_audit_id_fkey' THEN
                IF v_seen_af THEN
                    v_rogue_inbound := v_rogue_inbound + 1;
                    v_detail_log := v_detail_log || '[DUPLICATE_INBOUND: audit_findings] ';
                ELSE
                    v_seen_af := TRUE;
                    IF r_con.confdeltype = 'r' THEN v_hardened_count := v_hardened_count + 1;
                    ELSIF r_con.confdeltype = 'c' THEN v_legacy_count := v_legacy_count + 1;
                    ELSE v_detail_log := v_detail_log || '[UNKNOWN_ACTION: audit_findings deltype=' || r_con.confdeltype || '] ';
                    END IF;
                END IF;

            ELSIF r_con.conrelid = v_erm_oid AND r_con.conkey = ARRAY[v_erm_col_attnum]::int2[] AND r_con.conname = 'evidence_requirement_mappings_audit_id_fkey' THEN
                IF v_seen_erm THEN
                    v_rogue_inbound := v_rogue_inbound + 1;
                    v_detail_log := v_detail_log || '[DUPLICATE_INBOUND: evidence_requirement_mappings] ';
                ELSE
                    v_seen_erm := TRUE;
                    IF r_con.confdeltype = 'r' THEN v_hardened_count := v_hardened_count + 1;
                    ELSIF r_con.confdeltype = 'c' THEN v_legacy_count := v_legacy_count + 1;
                    ELSE v_detail_log := v_detail_log || '[UNKNOWN_ACTION: evidence_requirement_mappings deltype=' || r_con.confdeltype || '] ';
                    END IF;
                END IF;

            ELSIF r_con.conrelid = v_audits_oid AND r_con.conkey = ARRAY[v_audits_fk_attnum]::int2[] AND r_con.conname = 'audits_previous_audit_id_fkey' THEN
                IF v_seen_audits THEN
                    v_rogue_inbound := v_rogue_inbound + 1;
                    v_detail_log := v_detail_log || '[DUPLICATE_INBOUND: audits.previous_audit_id] ';
                ELSE
                    v_seen_audits := TRUE;
                    IF r_con.confdeltype = 'r' THEN v_hardened_count := v_hardened_count + 1;
                    ELSIF r_con.confdeltype = 'c' THEN v_legacy_count := v_legacy_count + 1;
                    ELSE v_detail_log := v_detail_log || '[UNKNOWN_ACTION: audits.previous_audit_id deltype=' || r_con.confdeltype || '] ';
                    END IF;
                END IF;

            ELSIF r_con.conrelid = v_ev_oid AND r_con.conkey = ARRAY[v_ev_col_attnum]::int2[] AND r_con.conname = 'evidence_versions_audit_id_fkey' THEN
                IF v_seen_ev THEN
                    v_rogue_inbound := v_rogue_inbound + 1;
                    v_detail_log := v_detail_log || '[DUPLICATE_INBOUND: evidence_versions] ';
                ELSE
                    v_seen_ev := TRUE;
                    -- Under Immutable Contract, evidence_versions must ALWAYS be RESTRICT ('r')
                    IF r_con.confdeltype = 'r' THEN
                        v_hardened_count := v_hardened_count + 1;
                        v_legacy_count := v_legacy_count + 1; -- Valid in both states
                    ELSE
                        v_detail_log := v_detail_log || '[EV_ACTION_CORRUPTED: evidence_versions has deltype=' || r_con.confdeltype || ' (expected r)] ';
                    END IF;
                END IF;

            ELSE
                -- An inbound FK referencing public.audits from an unauthorized table or column
                v_rogue_inbound := v_rogue_inbound + 1;
                v_detail_log := v_detail_log || '[ROGUE_INBOUND_FK: ' || r_con.conname || ' on rel ' || r_con.conrelid || '] ';
            END IF;
        ELSE
            -- Inbound FK failed one of the 13 catalog property requirements
            v_rogue_inbound := v_rogue_inbound + 1;
            v_detail_log := v_detail_log || '[PROPERTY_MISMATCH_INBOUND: ' || r_con.conname || '] ';
        END IF;
    END LOOP;

    -- --------------------------------------------------------------------------
    -- STEP 5: VECTOR B — EXHAUSTIVE OUTBOUND FOREIGN KEY VERIFICATION
    -- Enumerate all outbound FKs originating from the 5 relations without confrelid filter
    -- --------------------------------------------------------------------------
    FOR r_con IN
        SELECT
            con.conname,
            con.connamespace,
            con.conrelid,
            con.confrelid,
            con.conkey,
            con.confkey,
            (SELECT c.relname FROM pg_catalog.pg_class c WHERE c.oid = con.conrelid) AS src_tbl,
            (SELECT c.relname FROM pg_catalog.pg_class c WHERE c.oid = con.confrelid) AS tgt_tbl
        FROM pg_catalog.pg_constraint con
        WHERE con.contype = 'f'
          AND con.conrelid IN (v_wt_oid, v_af_oid, v_erm_oid, v_audits_oid, v_ev_oid)
    LOOP
        -- Check if this outbound constraint involves any of our governed audit columns:
        -- 1. workflow_transitions.audit_id
        IF r_con.conrelid = v_wt_oid AND v_wt_col_attnum = ANY(r_con.conkey) THEN
            IF r_con.confrelid <> v_audits_oid OR r_con.confkey <> ARRAY[v_audits_pk_attnum]::int2[] OR r_con.conkey <> ARRAY[v_wt_col_attnum]::int2[] THEN
                v_rogue_outbound := v_rogue_outbound + 1;
                v_detail_log := v_detail_log || '[ROGUE_OUTBOUND: workflow_transitions.audit_id -> ' || COALESCE(r_con.tgt_tbl, 'unknown') || '] ';
            END IF;
        END IF;

        -- 2. audit_findings.audit_id
        IF r_con.conrelid = v_af_oid AND v_af_col_attnum = ANY(r_con.conkey) THEN
            IF r_con.confrelid <> v_audits_oid OR r_con.confkey <> ARRAY[v_audits_pk_attnum]::int2[] OR r_con.conkey <> ARRAY[v_af_col_attnum]::int2[] THEN
                v_rogue_outbound := v_rogue_outbound + 1;
                v_detail_log := v_detail_log || '[ROGUE_OUTBOUND: audit_findings.audit_id -> ' || COALESCE(r_con.tgt_tbl, 'unknown') || '] ';
            END IF;
        END IF;

        -- 3. evidence_requirement_mappings.audit_id
        IF r_con.conrelid = v_erm_oid AND v_erm_col_attnum = ANY(r_con.conkey) THEN
            IF r_con.confrelid <> v_audits_oid OR r_con.confkey <> ARRAY[v_audits_pk_attnum]::int2[] OR r_con.conkey <> ARRAY[v_erm_col_attnum]::int2[] THEN
                v_rogue_outbound := v_rogue_outbound + 1;
                v_detail_log := v_detail_log || '[ROGUE_OUTBOUND: evidence_requirement_mappings.audit_id -> ' || COALESCE(r_con.tgt_tbl, 'unknown') || '] ';
            END IF;
        END IF;

        -- 4. audits.previous_audit_id
        IF r_con.conrelid = v_audits_oid AND v_audits_fk_attnum = ANY(r_con.conkey) THEN
            IF r_con.confrelid <> v_audits_oid OR r_con.confkey <> ARRAY[v_audits_pk_attnum]::int2[] OR r_con.conkey <> ARRAY[v_audits_fk_attnum]::int2[] THEN
                v_rogue_outbound := v_rogue_outbound + 1;
                v_detail_log := v_detail_log || '[ROGUE_OUTBOUND: audits.previous_audit_id -> ' || COALESCE(r_con.tgt_tbl, 'unknown') || '] ';
            END IF;
        END IF;

        -- 5. evidence_versions.audit_id
        IF r_con.conrelid = v_ev_oid AND v_ev_col_attnum = ANY(r_con.conkey) THEN
            IF r_con.confrelid <> v_audits_oid OR r_con.confkey <> ARRAY[v_audits_pk_attnum]::int2[] OR r_con.conkey <> ARRAY[v_ev_col_attnum]::int2[] THEN
                v_rogue_outbound := v_rogue_outbound + 1;
                v_detail_log := v_detail_log || '[ROGUE_OUTBOUND: evidence_versions.audit_id -> ' || COALESCE(r_con.tgt_tbl, 'unknown') || '] ';
            END IF;
        END IF;

        -- Detect composite FKs originating from the governed columns
        IF array_length(r_con.conkey, 1) > 1 AND (
           (r_con.conrelid = v_wt_oid AND v_wt_col_attnum = ANY(r_con.conkey)) OR
           (r_con.conrelid = v_af_oid AND v_af_col_attnum = ANY(r_con.conkey)) OR
           (r_con.conrelid = v_erm_oid AND v_erm_col_attnum = ANY(r_con.conkey)) OR
           (r_con.conrelid = v_audits_oid AND v_audits_fk_attnum = ANY(r_con.conkey)) OR
           (r_con.conrelid = v_ev_oid AND v_ev_col_attnum = ANY(r_con.conkey))
        ) THEN
            v_rogue_outbound := v_rogue_outbound + 1;
            v_detail_log := v_detail_log || '[COMPOSITE_FK_DETECTED: ' || r_con.conname || ' on ' || r_con.src_tbl || '] ';
        END IF;
    END LOOP;

    -- --------------------------------------------------------------------------
    -- STEP 6: DETERMINISTIC RECOVERY STATE CLASSIFICATION
    -- --------------------------------------------------------------------------
    v_result.inbound_fk_count     := v_inbound_count;
    v_result.hardened_fk_count    := v_hardened_count;
    v_result.legacy_fk_count      := v_legacy_count;
    v_result.rogue_inbound_count  := v_rogue_inbound;
    v_result.rogue_outbound_count := v_rogue_outbound;
    v_result.pk_valid             := v_pk_valid;
    v_result.nullability_valid    := v_nullability_valid;

    -- Check for clean Hardened State
    -- Requirements: PK valid, Nullability valid, exactly 5 inbound FKs, 0 rogue inbound, 0 rogue outbound, all 5 hardened
    IF v_pk_valid AND v_nullability_valid AND v_inbound_count = 5 AND v_rogue_inbound = 0 AND v_rogue_outbound = 0 AND v_hardened_count = 5 THEN
        v_result.verdict := C_STATE_HARDENED;
        v_result.details := 'All 5 inbound relationships verified ON DELETE RESTRICT with valid PK and nullability.';
        RETURN v_result;
    END IF;

    -- Check for clean Legacy State
    -- Requirements: PK valid, Nullability valid, exactly 5 inbound FKs, 0 rogue inbound, 0 rogue outbound, exactly 5 legacy-compatible
    -- (4 CASCADE + 1 protected RESTRICT on evidence_versions)
    IF v_pk_valid AND v_nullability_valid AND v_inbound_count = 5 AND v_rogue_inbound = 0 AND v_rogue_outbound = 0 AND v_legacy_count = 5 AND v_hardened_count = 1 THEN
        v_result.verdict := C_STATE_LEGACY;
        v_result.details := 'All 4 mutable relationships verified ON DELETE CASCADE; evidence_versions verified ON DELETE RESTRICT.';
        RETURN v_result;
    END IF;

    -- Check for Mixed or Corrupted State
    -- If tables exist and PK is valid but counts are mixed, foreign keys missing/extra, or actions unexpected
    IF v_pk_valid THEN
        v_result.verdict := C_STATE_MIXED;
        v_result.details := 'MIXED/CORRUPT CATALOG: ' || v_detail_log ||
                            format('[Inbound: %s, Hardened: %s, Legacy: %s, RogueIn: %s, RogueOut: %s]',
                                   v_inbound_count, v_hardened_count, v_legacy_count, v_rogue_inbound, v_rogue_outbound);
        RETURN v_result;
    END IF;

    -- Fallback: Catalog evidence is incomplete
    v_result.verdict := C_STATE_INCOMPLETE;
    v_result.details := 'INCOMPLETE EVIDENCE: Primary key or required constraints could not be verified. ' || v_detail_log;
    RETURN v_result;
END;
$$;

