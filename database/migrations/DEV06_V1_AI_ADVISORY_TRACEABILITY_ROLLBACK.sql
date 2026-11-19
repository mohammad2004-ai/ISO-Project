-- =============================================================================
-- ZU-ISO-SYSTEM — DEV-06-A ROLLBACK SCRIPT (AI ADVISORY TRACEABILITY)
-- Status: READY FOR CONTROLLED ROLLBACK ONLY — UNEXECUTED
-- Safety: Aborts if any persisted AI advisory run, draft, trace, or QM decision exists.
-- =============================================================================

BEGIN;

DO $$
DECLARE
    v_tbl TEXT;
    v_cnt BIGINT;
    v_non_empty_details TEXT := '';
    v_tables TEXT[] := ARRAY[
        'ai_draft_review_decisions',
        'ai_agent_traces',
        'ai_finding_drafts',
        'ai_analysis_run_evidence_versions',
        'ai_analysis_runs'
    ];
BEGIN
    FOREACH v_tbl IN ARRAY v_tables
    LOOP
        IF to_regclass('public.' || v_tbl) IS NOT NULL THEN
            EXECUTE format('SELECT COUNT(*) FROM public.%I', v_tbl) INTO v_cnt;
            IF v_cnt > 0 THEN
                v_non_empty_details := v_non_empty_details || format('%s=%s ', v_tbl, v_cnt);
            END IF;
        END IF;
    END LOOP;

    IF v_non_empty_details <> '' THEN
        RAISE EXCEPTION 'ROLLBACK_ABORTED_NON_EMPTY_TABLES: Controlled DEV-06 rollback refused because persisted AI advisory records exist [%]. Archive and verify before rolling back.', btrim(v_non_empty_details);
    END IF;
END
$$;

DROP TRIGGER IF EXISTS trg_append_only_ai_draft_review_decisions ON public.ai_draft_review_decisions;
DROP TRIGGER IF EXISTS trg_append_only_ai_agent_traces ON public.ai_agent_traces;
DROP TRIGGER IF EXISTS trg_preserve_ai_origin_on_drafts ON public.ai_finding_drafts;
DROP TRIGGER IF EXISTS trg_prevent_delete_ai_finding_drafts ON public.ai_finding_drafts;
DROP TRIGGER IF EXISTS trg_append_only_ai_run_evidence_versions ON public.ai_analysis_run_evidence_versions;
DROP TRIGGER IF EXISTS trg_prevent_delete_ai_analysis_runs ON public.ai_analysis_runs;

DROP FUNCTION IF EXISTS public.fn_ai_finding_draft_preserve_ai_origin();
DROP FUNCTION IF EXISTS public.fn_ai_append_only_guard();
DROP FUNCTION IF EXISTS public.fn_ai_block_destructive_delete();

DROP TABLE IF EXISTS public.ai_draft_review_decisions;
DROP TABLE IF EXISTS public.ai_agent_traces;
DROP TABLE IF EXISTS public.ai_finding_drafts;
DROP TABLE IF EXISTS public.ai_analysis_run_evidence_versions;
DROP TABLE IF EXISTS public.ai_analysis_runs;

COMMIT;

