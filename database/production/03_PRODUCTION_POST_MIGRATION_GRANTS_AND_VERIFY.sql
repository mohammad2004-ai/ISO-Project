-- =============================================================================
-- ZU-ISO-System — Production Post-Migration Runtime Grants & Verification
-- Target Database: zu_iso_db ONLY (PostgreSQL 18+)
-- Execution Role: postgres / DBA owner
-- Run ONLY AFTER completing chronological migrations PRE_A12 -> DEV09_1.
-- =============================================================================

DO $$
BEGIN
    IF current_database() IS DISTINCT FROM 'zu_iso_db' THEN
        RAISE EXCEPTION 'PRODUCTION_POST_ABORT: Expected database "zu_iso_db", got "%".', current_database();
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user') THEN
        RAISE EXCEPTION 'PRODUCTION_POST_ABORT: Runtime role "zu_iso_user" does not exist.';
    END IF;
END $$;

GRANT SELECT, INSERT, UPDATE ON
    public.audit_scope_snapshots,
    public.quality_policies,
    public.quality_policy_versions,
    public.quality_policy_requirement_links,
    public.quality_policy_audit_links,
    public.official_audit_reports,
    public.ai_analysis_runs,
    public.ai_analysis_run_evidence_versions,
    public.ai_finding_drafts,
    public.ai_agent_traces,
    public.ai_draft_review_decisions,
    public.unit_submission_requests,
    public.unit_submission_revisions,
    public.unit_submission_events,
    public.health_center_rep_assignments
TO zu_iso_user;

GRANT SELECT, INSERT ON TABLE public.unit_submission_attachments TO zu_iso_user;
GRANT UPDATE (description, is_removed, removed_at_utc, removed_by_user_id, promoted_evidence_document_id, promoted_evidence_version_id, promoted_by_user_id, promoted_at_utc) ON TABLE public.unit_submission_attachments TO zu_iso_user;
GRANT SELECT ON TABLE public.unit_submission_attachment_scan_events TO zu_iso_user;

GRANT EXECUTE ON FUNCTION public.fn_dev09_get_active_academic_cycle() TO zu_iso_user;

DO $$
DECLARE
    v_table_count INTEGER;
    v_user_count INTEGER;
    v_domain_count INTEGER;
    v_question_count INTEGER;
    v_evidence_item_count INTEGER;
    v_cycle_label TEXT;
BEGIN
    SELECT count(*) INTO v_table_count
    FROM information_schema.tables
    WHERE table_schema = 'public' AND table_type = 'BASE TABLE';

    IF v_table_count <> 52 THEN
        RAISE EXCEPTION 'PRODUCTION_POST_ABORT: Expected 52 base tables in schema public, found %.', v_table_count;
    END IF;

    SELECT count(*) INTO v_user_count FROM public.users;
    IF v_user_count <> 0 THEN
        RAISE EXCEPTION 'PRODUCTION_POST_ABORT: Clean production bootstrap must contain 0 seeded test users prior to institutional onboarding (found %).', v_user_count;
    END IF;

    SELECT count(*) INTO v_domain_count FROM public.institutional_audit_domains;
    SELECT count(*) INTO v_question_count FROM public.institutional_checklist_questions;
    SELECT count(*) INTO v_evidence_item_count FROM public.institutional_required_evidence_items;

    IF v_domain_count <> 13 OR v_question_count <> 31 OR v_evidence_item_count <> 36 THEN
        RAISE EXCEPTION 'PRODUCTION_POST_ABORT: Official checklist counts mismatch (expected 13/31/36, got %/%/%).',
            v_domain_count, v_question_count, v_evidence_item_count;
    END IF;

    SELECT public.fn_dev09_get_active_academic_cycle() INTO v_cycle_label;
    IF v_cycle_label IS DISTINCT FROM '2026/2027' THEN
        RAISE EXCEPTION 'PRODUCTION_POST_ABORT: Expected active academic cycle "2026/2027", got "%".', v_cycle_label;
    END IF;

    RAISE NOTICE 'PRODUCTION_SCHEMA_VERIFIED: 52 tables, 0 test users, official checklist 13/31/36 intact, active cycle %.', v_cycle_label;
END $$;

