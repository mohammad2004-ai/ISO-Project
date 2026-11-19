-- =============================================================================
-- ZU-ISO-System — Pre-A12 Additive Schema Alignment Migration (V1-PG-01)
-- Adds public.evidence_versions.audit_id (mapped in Entities.cs / IsoDbContext.cs),
-- creates idx_evidence_versions_audit_id, backfills unambiguous mappings, and
-- establishes evidence_versions_audit_id_fkey with ON DELETE RESTRICT.
-- Idempotent and safe against fresh or existing pre-A12 databases.
-- =============================================================================

BEGIN;

SET LOCAL lock_timeout = '10s';
SET LOCAL statement_timeout = '30s';

SELECT pg_advisory_xact_lock(21001, 2026001);

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_class c
        JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = 'public' AND c.relname = 'audits' AND c.relkind = 'r'
    ) OR NOT EXISTS (
        SELECT 1 FROM pg_class c
        JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = 'public' AND c.relname = 'evidence_versions' AND c.relkind = 'r'
    ) THEN
        RAISE EXCEPTION 'PRE_A12_PRECONDITION_FAILED: Required tables public.audits or public.evidence_versions do not exist.';
    END IF;
END $$;

ALTER TABLE public.evidence_versions
    ADD COLUMN IF NOT EXISTS audit_id UUID NULL;

CREATE INDEX IF NOT EXISTS idx_evidence_versions_audit_id
    ON public.evidence_versions (audit_id);

DO $$
DECLARE
    v_ambiguous_count INTEGER := 0;
    v_orphan_count INTEGER := 0;
    v_has_fk BOOLEAN := FALSE;
    v_has_req_mappings BOOLEAN := FALSE;
BEGIN
    SELECT EXISTS (
        SELECT 1 FROM pg_class c
        JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = 'public' AND c.relname = 'evidence_requirement_mappings' AND c.relkind = 'r'
    ) INTO v_has_req_mappings;

    IF v_has_req_mappings THEN
        -- Fail closed if an unlinked version is mapped across multiple distinct audits
        SELECT count(*)
        INTO v_ambiguous_count
        FROM (
            SELECT erm.evidence_version_id
            FROM public.evidence_requirement_mappings erm
            JOIN public.evidence_versions ev ON ev.id = erm.evidence_version_id
            WHERE ev.audit_id IS NULL
            GROUP BY erm.evidence_version_id
            HAVING count(DISTINCT erm.audit_id) > 1
        ) ambiguous;

        IF v_ambiguous_count > 0 THEN
            RAISE EXCEPTION 'PRE_A12_AMBIGUOUS_BACKFILL: Found % evidence_versions row(s) with NULL audit_id mapped to multiple distinct audits.', v_ambiguous_count;
        END IF;

        -- Deterministic backfill where an unlinked version maps cleanly to exactly one audit
        UPDATE public.evidence_versions ev
        SET audit_id = single_map.audit_id
        FROM (
            SELECT erm.evidence_version_id, MIN(erm.audit_id::text)::uuid AS audit_id
            FROM public.evidence_requirement_mappings erm
            GROUP BY erm.evidence_version_id
            HAVING count(DISTINCT erm.audit_id) = 1
        ) single_map
        WHERE ev.id = single_map.evidence_version_id
          AND ev.audit_id IS NULL;
    END IF;

    -- Verify zero orphan audit references exist prior to FK validation
    SELECT count(*)
    INTO v_orphan_count
    FROM public.evidence_versions ev
    WHERE ev.audit_id IS NOT NULL
      AND NOT EXISTS (SELECT 1 FROM public.audits a WHERE a.id = ev.audit_id);

    IF v_orphan_count > 0 THEN
        RAISE EXCEPTION 'PRE_A12_ORPHAN_AUDIT_REFERENCE: Found % evidence_versions row(s) referencing non-existent public.audits rows.', v_orphan_count;
    END IF;

    -- Ensure FK referencing public.audits(id) exists with ON DELETE RESTRICT
    SELECT EXISTS (
        SELECT 1
        FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = c.conkey[1]
        WHERE c.conrelid = 'public.evidence_versions'::regclass
          AND c.confrelid = 'public.audits'::regclass
          AND c.contype = 'f'
          AND array_length(c.conkey, 1) = 1
          AND a.attname = 'audit_id'
    ) INTO v_has_fk;

    IF NOT v_has_fk THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT evidence_versions_audit_id_fkey
            FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE RESTRICT;
    END IF;
END $$;

COMMIT;

