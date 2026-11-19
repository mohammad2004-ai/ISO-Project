-- =============================================================================
-- ZU-ISO-System — Phase 2B Rollback
-- Reverts P2B_HEALTH_CENTER_SUBMISSION_MIGRATION.sql cleanly.
-- =============================================================================

BEGIN;

DROP TRIGGER IF EXISTS trg_p2b_block_scan_events_truncate ON public.unit_submission_attachment_scan_events;
DROP TRIGGER IF EXISTS trg_p2b_block_scan_events_mutation ON public.unit_submission_attachment_scan_events;
DROP TRIGGER IF EXISTS trg_p2b_block_events_truncate ON public.unit_submission_events;
DROP TRIGGER IF EXISTS trg_p2b_block_events_mutation ON public.unit_submission_events;
DROP TRIGGER IF EXISTS trg_p2b_protect_submission_attachment_security ON public.unit_submission_attachments;
DROP TRIGGER IF EXISTS trg_p2b_protect_submission_revision_immutability ON public.unit_submission_revisions;
DROP TRIGGER IF EXISTS trg_p2b_enforce_hc_submission_request ON public.unit_submission_requests;

DROP FUNCTION IF EXISTS public.fn_record_submission_attachment_security_scan(
    UUID, VARCHAR, VARCHAR, VARCHAR, VARCHAR, VARCHAR, CHAR, VARCHAR, TIMESTAMPTZ, TIMESTAMPTZ, TEXT
);
DROP FUNCTION IF EXISTS public.fn_p2b_block_append_only_mutation();
DROP FUNCTION IF EXISTS public.fn_p2b_protect_submission_attachment_security();
DROP FUNCTION IF EXISTS public.fn_p2b_protect_submission_revision_immutability();
DROP FUNCTION IF EXISTS public.fn_p2b_enforce_hc_submission_request();

ALTER TABLE IF EXISTS public.unit_submission_requests
    DROP CONSTRAINT IF EXISTS fk_unit_submission_requests_latest_revision;

DROP TABLE IF EXISTS public.unit_submission_events;
DROP TABLE IF EXISTS public.unit_submission_attachment_scan_events;
DROP TABLE IF EXISTS public.unit_submission_attachments;
DROP TABLE IF EXISTS public.unit_submission_revisions;
DROP TABLE IF EXISTS public.unit_submission_requests;

COMMIT;

