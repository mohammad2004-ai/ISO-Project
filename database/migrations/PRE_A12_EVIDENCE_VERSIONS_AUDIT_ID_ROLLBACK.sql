-- =============================================================================
-- ZU-ISO-System — Pre-A12 Evidence Versions AuditId Rollback (V1-PG-01)
-- Fail-closed rollback: refuses to drop evidence_versions.audit_id if any rows
-- carry non-NULL audit_id values or if downstream hardened triggers/functions
-- depend on evidence_versions.audit_id.
-- =============================================================================

BEGIN;

SET LOCAL lock_timeout = '10s';
SET LOCAL statement_timeout = '30s';

SELECT pg_advisory_xact_lock(21001, 2026002);

DO $$
DECLARE
    v_populated_rows BIGINT := 0;
BEGIN
    IF EXISTS (
        SELECT 1 FROM pg_proc p
        JOIN pg_namespace n ON n.oid = p.pronamespace
        WHERE n.nspname = 'public'
          AND p.proname IN (
              'fn_enforce_evidence_version_supersession',
              'fn_prevent_inactive_version_mapping',
              'fn_record_authoritative_security_scan'
          )
    ) THEN
        RAISE EXCEPTION 'PRE_A12_ROLLBACK_BLOCKED: Downstream V14/V14.1 trigger/function dependencies exist; roll back downstream migrations first.';
    END IF;

    IF EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public'
          AND table_name = 'evidence_versions'
          AND column_name = 'audit_id'
    ) THEN
        EXECUTE 'SELECT count(*) FROM public.evidence_versions WHERE audit_id IS NOT NULL'
        INTO v_populated_rows;

        IF v_populated_rows > 0 THEN
            RAISE EXCEPTION 'PRE_A12_ROLLBACK_DATA_LOSS_ABORT: Refusing to drop public.evidence_versions.audit_id while % row(s) contain non-NULL audit_id values.', v_populated_rows;
        END IF;

        ALTER TABLE public.evidence_versions
            DROP CONSTRAINT IF EXISTS evidence_versions_audit_id_fkey;

        DROP INDEX IF EXISTS public.idx_evidence_versions_audit_id;

        ALTER TABLE public.evidence_versions
            DROP COLUMN IF EXISTS audit_id;
    END IF;
END $$;

COMMIT;

