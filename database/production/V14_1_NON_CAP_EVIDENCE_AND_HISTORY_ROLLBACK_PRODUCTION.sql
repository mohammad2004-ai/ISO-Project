-- =============================================================================
-- ZU-ISO-SYSTEM — V14.1 CLEANUP-ONLY SCRIPT (NOT A COMPLETE ROLLBACK)
-- Target Database: zu_iso_db ONLY (DBA Production Variant) (PostgreSQL 18.6)
--
-- HONESTY & RECOVERY WARNING (P1-11):
--   1. THIS SCRIPT IS CLEANUP-ONLY. It DOES NOT constitute a complete or lossless rollback.
--   2. This script DOES NOT revert `ON DELETE RESTRICT` foreign keys on `public.audits`
--      back to pre-V14.1 `ON DELETE CASCADE` / `ON DELETE SET NULL` rules because PostgreSQL
--      catalog state of dropped/replaced FKs and prior defaults is not losslessly replayed here.
--   3. This script DOES NOT restore prior `evidence_requirement_mappings` rows updated during
--      Option B backfill (`PendingScan`, `RevokedByRemediation`, `SupersededByRevision`, `is_active = FALSE`).
--   4. SOLE COMPLETE RECOVERY MECHANISM: Restore verified pre-V14.1 backup dump
--      `C:\Users\moham\Desktop\ISO_DB_Backups\zu_iso_test_db_PRE_V14_1_20261112.dump`
--      using `pg_restore --clean --if-exists`.
--   5. DATA-LOSS GUARD: If any V14.1 table or column contains populated/non-default rows,
--      execution ABORTS unless operator explicitly sets in the same transaction:
--      SET LOCAL zu.confirm_destructive_v14_1_cleanup = 'YES_DESTRUCTIVE_CLEANUP';
-- =============================================================================

-- 0. FAIL-CLOSED DATABASE IDENTITY GUARD (Mandatory P0-1)
DO $$
BEGIN
    IF current_database() IS DISTINCT FROM 'zu_iso_db' THEN
        RAISE EXCEPTION 'DB_IDENTITY_GUARD_ABORT: Refusing V14.1 cleanup script on database "%" (required: "zu_iso_db").',
            current_database();
    END IF;
END $$;

BEGIN;

SET LOCAL lock_timeout = '10s';
SET LOCAL statement_timeout = '30s';

-- 1. EXPLICIT DATA-LOSS PRECHECK GUARD BEFORE ANY DROP
DO $$
DECLARE
    v_confirm TEXT := COALESCE(current_setting('zu.confirm_destructive_v14_1_cleanup', true), '');
    v_scan_events_cnt BIGINT := 0;
    v_trusted_scanners_cnt BIGINT := 0;
    v_exm_cnt BIGINT := 0;
    v_cls_cnt BIGINT := 0;
    v_rat_cnt BIGINT := 0;
    v_ev_populated_cnt BIGINT := 0;
    v_erm_populated_cnt BIGINT := 0;
BEGIN
    IF to_regclass('public.evidence_security_scan_events') IS NOT NULL THEN
        SELECT count(*) INTO v_scan_events_cnt FROM public.evidence_security_scan_events;
    END IF;

    IF to_regclass('public.trusted_security_scanner_identities') IS NOT NULL THEN
        SELECT count(*) INTO v_trusted_scanners_cnt FROM public.trusted_security_scanner_identities;
    END IF;

    IF to_regclass('public.audit_scope_exemptions') IS NOT NULL THEN
        SELECT count(*) INTO v_exm_cnt FROM public.audit_scope_exemptions;
    END IF;

    IF to_regclass('public.audit_scope_classifications') IS NOT NULL THEN
        SELECT count(*) INTO v_cls_cnt FROM public.audit_scope_classifications;
    END IF;

    IF to_regclass('public.catalog_ratifications') IS NOT NULL THEN
        SELECT count(*) INTO v_rat_cnt FROM public.catalog_ratifications;
    END IF;

    IF EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'file_security_scan_status'
    ) THEN
        EXECUTE $q$
            SELECT count(*)
            FROM public.evidence_versions
            WHERE file_security_scan_status IS DISTINCT FROM 'PendingScan'
               OR lifecycle_status IS DISTINCT FROM 'Active'
               OR superseded_by_version_id IS NOT NULL
               OR scanner_identity IS NOT NULL
               OR scanner_name IS NOT NULL
               OR scanner_engine_version IS NOT NULL
               OR scanner_definition_version IS NOT NULL
               OR scanned_file_sha256 IS NOT NULL
               OR scan_report_correlation_id IS NOT NULL
               OR security_scanned_at_utc IS NOT NULL
        $q$ INTO v_ev_populated_cnt;
    END IF;

    IF EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_requirement_mappings' AND column_name = 'mapping_operational_status'
    ) THEN
        EXECUTE $q$
            SELECT count(*)
            FROM public.evidence_requirement_mappings
            WHERE mapping_operational_status IS DISTINCT FROM 'PendingScan'
               OR is_active IS TRUE
               OR status_reason IS NOT NULL
        $q$ INTO v_erm_populated_cnt;
    END IF;

    IF (v_scan_events_cnt + v_trusted_scanners_cnt + v_exm_cnt + v_cls_cnt + v_rat_cnt + v_ev_populated_cnt + v_erm_populated_cnt) > 0
       AND v_confirm IS DISTINCT FROM 'YES_DESTRUCTIVE_CLEANUP' THEN
        RAISE EXCEPTION
            'CLEANUP_DATA_LOSS_GUARD_ABORT: Non-empty V14.1 state detected (scan_events=%, trusted_scanners=%, exemptions=%, classifications=%, ratifications=%, ev_non_default=%, erm_non_default=%). For full recovery use pg_restore from verified backup. To force destructive schema cleanup, run inside transaction: SET LOCAL zu.confirm_destructive_v14_1_cleanup = ''YES_DESTRUCTIVE_CLEANUP'';',
            v_scan_events_cnt, v_trusted_scanners_cnt, v_exm_cnt, v_cls_cnt, v_rat_cnt, v_ev_populated_cnt, v_erm_populated_cnt;
    END IF;
END $$;

-- 2. Drop V14.1 triggers & functions (non-destructive if already absent)
DROP TRIGGER IF EXISTS trg_a_enforce_version_quarantine_revocation ON public.evidence_versions;
DROP TRIGGER IF EXISTS trg_b_enforce_evidence_version_supersession ON public.evidence_versions;
DROP TRIGGER IF EXISTS trg_c_cascade_version_status_to_mappings ON public.evidence_versions;
DROP TRIGGER IF EXISTS trg_enforce_version_quarantine_revocation ON public.evidence_versions;
DROP TRIGGER IF EXISTS trg_enforce_evidence_version_supersession ON public.evidence_versions;
DROP TRIGGER IF EXISTS trg_cascade_version_status_to_mappings ON public.evidence_versions;
DROP TRIGGER IF EXISTS trg_prevent_inactive_version_mapping ON public.evidence_requirement_mappings;
DROP TRIGGER IF EXISTS trg_enforce_scan_event_ledger ON public.evidence_security_scan_events;
DROP TRIGGER IF EXISTS trg_enforce_ratification_immutability ON public.catalog_ratifications;
DROP TRIGGER IF EXISTS trg_protect_iso_requirement_identity ON public.iso_requirements;
DROP TRIGGER IF EXISTS trg_protect_audit_scope_snapshot ON public.audit_scope_classifications;
DROP TRIGGER IF EXISTS trg_protect_audit_scope_exemption ON public.audit_scope_exemptions;

DROP FUNCTION IF EXISTS public.fn_record_authoritative_security_scan(UUID, VARCHAR, VARCHAR, VARCHAR, VARCHAR, VARCHAR, CHAR, VARCHAR, TIMESTAMPTZ, TIMESTAMPTZ, TEXT);
DROP FUNCTION IF EXISTS public.fn_record_authoritative_security_scan(UUID, VARCHAR, VARCHAR, VARCHAR, VARCHAR, VARCHAR, CHAR, VARCHAR, TIMESTAMPTZ, TEXT);
DROP FUNCTION IF EXISTS public.fn_enforce_version_quarantine_revocation();
DROP FUNCTION IF EXISTS public.fn_enforce_evidence_version_supersession();
DROP FUNCTION IF EXISTS public.fn_enforce_scan_event_ledger();
DROP FUNCTION IF EXISTS public.fn_prevent_inactive_version_mapping();
DROP FUNCTION IF EXISTS public.fn_cascade_version_status_to_mappings();
DROP FUNCTION IF EXISTS public.fn_enforce_ratification_immutability();
DROP FUNCTION IF EXISTS public.fn_protect_iso_requirement_identity();
DROP FUNCTION IF EXISTS public.fn_protect_audit_scope_snapshot();
DROP FUNCTION IF EXISTS public.fn_protect_audit_scope_exemption();

-- 3. Drop new non-CAP V14.1 tables (strictly cascade-free dependency order)
DROP TABLE IF EXISTS public.evidence_security_scan_events;
DROP INDEX IF EXISTS public.idx_trusted_scanners_role_active;
DROP TABLE IF EXISTS public.trusted_security_scanner_identities;
DROP TABLE IF EXISTS public.audit_scope_exemptions;
DROP TABLE IF EXISTS public.audit_scope_classifications;
DROP TABLE IF EXISTS public.catalog_ratifications;

-- 4. Drop V14.1 constraints and columns on existing tables
ALTER TABLE public.iso_requirements DROP CONSTRAINT IF EXISTS uq_iso_requirements_id_code;

ALTER TABLE public.evidence_requirement_mappings DROP CONSTRAINT IF EXISTS chk_evidence_req_mappings_active_consistency;
ALTER TABLE public.evidence_requirement_mappings DROP CONSTRAINT IF EXISTS chk_evidence_req_mappings_sufficiency_status;
ALTER TABLE public.evidence_requirement_mappings DROP CONSTRAINT IF EXISTS chk_evidence_req_mappings_op_status;
DROP INDEX IF EXISTS public.idx_erm_version_operational_status;
ALTER TABLE public.evidence_requirement_mappings DROP COLUMN IF EXISTS is_active;
ALTER TABLE public.evidence_requirement_mappings DROP COLUMN IF EXISTS status_reason;
ALTER TABLE public.evidence_requirement_mappings DROP COLUMN IF EXISTS mapping_operational_status;

ALTER TABLE public.evidence_versions DROP CONSTRAINT IF EXISTS chk_evidence_versions_scan_provenance_consistency;
ALTER TABLE public.evidence_versions DROP CONSTRAINT IF EXISTS chk_evidence_versions_failed_quarantined_not_active;
ALTER TABLE public.evidence_versions DROP CONSTRAINT IF EXISTS chk_evidence_versions_supersession_lifecycle_consistency;
ALTER TABLE public.evidence_versions DROP CONSTRAINT IF EXISTS chk_evidence_versions_no_self_supersession;
ALTER TABLE public.evidence_versions DROP CONSTRAINT IF EXISTS chk_evidence_versions_tech_val_status;
ALTER TABLE public.evidence_versions DROP CONSTRAINT IF EXISTS chk_evidence_versions_lifecycle_status;
ALTER TABLE public.evidence_versions DROP CONSTRAINT IF EXISTS chk_evidence_versions_security_scan_status;
DROP INDEX IF EXISTS public.idx_evidence_versions_superseded_by;
ALTER TABLE public.evidence_versions DROP COLUMN IF EXISTS security_scanned_at_utc;
ALTER TABLE public.evidence_versions DROP COLUMN IF EXISTS scan_report_correlation_id;
ALTER TABLE public.evidence_versions DROP COLUMN IF EXISTS scanned_file_sha256;
ALTER TABLE public.evidence_versions DROP COLUMN IF EXISTS scanner_definition_version;
ALTER TABLE public.evidence_versions DROP COLUMN IF EXISTS scanner_engine_version;
ALTER TABLE public.evidence_versions DROP COLUMN IF EXISTS scanner_name;
ALTER TABLE public.evidence_versions DROP COLUMN IF EXISTS scanner_identity;
ALTER TABLE public.evidence_versions DROP COLUMN IF EXISTS superseded_by_version_id;
ALTER TABLE public.evidence_versions DROP COLUMN IF EXISTS lifecycle_status;
ALTER TABLE public.evidence_versions DROP COLUMN IF EXISTS file_security_scan_status;

-- NOTE: Baseline privileges on evidence_versions / evidence_requirement_mappings /
--       audits inbound RESTRICT FKs must be restored via pg_restore from verified dump
--       for complete pre-V14.1 parity.
-- NOTE: Cluster-global role "zu_iso_scanner_service" is NOT dropped by database-scoped cleanup;
--       manage cluster roles separately via DBA governance.

COMMIT;
