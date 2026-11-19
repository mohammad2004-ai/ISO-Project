-- =============================================================================
-- ZU-ISO-SYSTEM — DEV-07 ROLLBACK SCRIPT
-- Scope: Clean, fail-closed reversal of DEV-07 Official Checklist & Report Alignment.
-- Safety: Aborts if any live audit checklist assessments, evidence links,
--         finding links, authorization gates, or standalone report recommendations exist.
-- =============================================================================

BEGIN;

DO $$
DECLARE
    v_tbl TEXT;
    v_cnt BIGINT;
    v_non_empty TEXT := '';
    v_operational_tables TEXT[] := ARRAY[
        'audit_checklist_assessments',
        'audit_checklist_evidence_slot_observations',
        'audit_checklist_evidence_links',
        'audit_checklist_finding_links',
        'audit_authorization_gates',
        'official_audit_report_recommendations'
    ];
BEGIN
    FOREACH v_tbl IN ARRAY v_operational_tables
    LOOP
        IF to_regclass('public.' || v_tbl) IS NOT NULL THEN
            EXECUTE format('SELECT COUNT(*) FROM public.%I', v_tbl) INTO v_cnt;
            IF v_cnt > 0 THEN
                v_non_empty := v_non_empty || format('%s=%s ', v_tbl, v_cnt);
            END IF;
        END IF;
    END LOOP;

    IF to_regclass('public.audit_findings') IS NOT NULL
       AND EXISTS (
           SELECT 1 FROM information_schema.columns
           WHERE table_schema = 'public' AND table_name = 'audit_findings' AND column_name = 'checklist_question_id'
       ) THEN
        EXECUTE 'SELECT COUNT(*) FROM public.audit_findings WHERE checklist_question_id IS NOT NULL' INTO v_cnt;
        IF v_cnt > 0 THEN
            v_non_empty := v_non_empty || format('audit_findings.checklist_question_id=%s ', v_cnt);
        END IF;
    END IF;

    IF v_non_empty <> '' THEN
        RAISE EXCEPTION 'DEV07_ROLLBACK_ABORTED_NON_EMPTY_DATA: Persisted DEV-07 operational records exist [%]. Archive or clear test fixtures before rolling back.', btrim(v_non_empty);
    END IF;
END $$;

DROP TRIGGER IF EXISTS trg_prevent_delete_official_report_recs ON public.official_audit_report_recommendations;
DROP TRIGGER IF EXISTS trg_prevent_delete_audit_authorization_gates ON public.audit_authorization_gates;
DROP TRIGGER IF EXISTS trg_prevent_delete_audit_checklist_finding_links ON public.audit_checklist_finding_links;
DROP TRIGGER IF EXISTS trg_prevent_delete_audit_checklist_ev_links ON public.audit_checklist_evidence_links;
DROP TRIGGER IF EXISTS trg_prevent_delete_audit_checklist_assessments ON public.audit_checklist_assessments;
DROP TRIGGER IF EXISTS trg_prevent_delete_institutional_historical_records ON public.institutional_historical_records;
DROP TRIGGER IF EXISTS trg_prevent_delete_institutional_checklists ON public.institutional_checklists;

DROP FUNCTION IF EXISTS public.fn_dev07_prevent_destructive_delete();

ALTER TABLE IF EXISTS public.official_audit_reports
    DROP CONSTRAINT IF EXISTS chk_official_report_institutional_rating_ar,
    DROP COLUMN IF EXISTS checklist_version,
    DROP COLUMN IF EXISTS checklist_id,
    DROP COLUMN IF EXISTS institutional_rating_en,
    DROP COLUMN IF EXISTS institutional_rating_ar;

ALTER TABLE IF EXISTS public.audit_findings
    DROP CONSTRAINT IF EXISTS chk_audit_findings_req_or_question,
    DROP COLUMN IF EXISTS checklist_question_id;

DO $$
BEGIN
    IF to_regclass('public.audit_findings') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM public.audit_findings WHERE iso_requirement_id IS NULL) THEN
        ALTER TABLE public.audit_findings ALTER COLUMN iso_requirement_id SET NOT NULL;
    END IF;
END $$;

DROP TABLE IF EXISTS public.official_audit_report_recommendations;
DROP TABLE IF EXISTS public.audit_authorization_gates;
DROP TABLE IF EXISTS public.institutional_historical_records;
DROP TABLE IF EXISTS public.audit_checklist_finding_links;
DROP TABLE IF EXISTS public.audit_checklist_evidence_links;
DROP TABLE IF EXISTS public.audit_checklist_evidence_slot_observations;
DROP TABLE IF EXISTS public.audit_checklist_assessments;
DROP TABLE IF EXISTS public.institutional_question_required_evidence;
DROP TABLE IF EXISTS public.institutional_required_evidence_items;
DROP TABLE IF EXISTS public.institutional_checklist_questions;
DROP TABLE IF EXISTS public.institutional_audit_domains;
DROP TABLE IF EXISTS public.institutional_checklists;

COMMIT;

