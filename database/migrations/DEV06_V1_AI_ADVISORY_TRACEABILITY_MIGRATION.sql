-- =============================================================================
-- ZU-ISO-SYSTEM — DEV-06-A UNEXECUTED MIGRATION (AI ADVISORY TRACEABILITY)
-- Target Tables: ai_analysis_runs, ai_analysis_run_evidence_versions,
--                ai_finding_drafts, ai_agent_traces, ai_draft_review_decisions
-- Status: READY FOR CONTROLLED DEPLOYMENT — DO NOT EXECUTE WITHOUT DBA APPROVAL
--
-- EXECUTION ORDER REQUIREMENT (CRITICAL):
--   Must execute STRICTLY AFTER:
--     1) V14_CONSOLIDATED_* and V14_1_* baseline scripts
--     2) V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS.sql
--        (NOTE: POST-ASSERT-02 asserts 0 ai_% tables/functions at V14.1 stage.)
--     3) DEV04_V1_SCOPE_POLICY_AND_REPORT_MIGRATION.sql
--
-- Preserves all V14_1_* files untouched. Strictly non-CAP, HEALTH_CENTER &
-- ROLE_QUALITY_MANAGER advisory-only governance boundary enforced at DB level.
-- =============================================================================

BEGIN;

-- 1. AI Advisory Analysis Runs (Append-friendly historical log of every run, including degraded/failed runs)
CREATE TABLE IF NOT EXISTS public.ai_analysis_runs (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    run_number INT NOT NULL CHECK (run_number >= 1),
    session_id VARCHAR(120) NOT NULL UNIQUE,
    correlation_id VARCHAR(128) NOT NULL,
    requested_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    requested_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    completed_at_utc TIMESTAMPTZ NULL,
    execution_status VARCHAR(60) NOT NULL DEFAULT 'RUNNING',
    advisory_only BOOLEAN NOT NULL DEFAULT TRUE,
    degraded_mode BOOLEAN NOT NULL DEFAULT TRUE,
    used_llm_inference BOOLEAN NOT NULL DEFAULT FALSE,
    configured_model VARCHAR(120) NULL,
    used_model_names_json JSONB NOT NULL DEFAULT '[]'::jsonb,
    scope_snapshot_sha256 VARCHAR(64) NULL,
    policy_context_json JSONB NOT NULL DEFAULT '[]'::jsonb,
    evaluated_evidence_version_ids_json JSONB NOT NULL DEFAULT '[]'::jsonb,
    epistemic_summary_json JSONB NULL,
    summary_by_category_json JSONB NOT NULL DEFAULT '{}'::jsonb,
    extraction_warnings_json JSONB NOT NULL DEFAULT '[]'::jsonb,
    agent_errors_json JSONB NOT NULL DEFAULT '[]'::jsonb,
    agent_errors_count INT NOT NULL DEFAULT 0 CHECK (agent_errors_count >= 0),
    findings_count INT NOT NULL DEFAULT 0 CHECK (findings_count >= 0),
    traces_count INT NOT NULL DEFAULT 0 CHECK (traces_count >= 0),
    advisory_notice TEXT NOT NULL DEFAULT '',
    error_code VARCHAR(80) NULL,
    error_message TEXT NULL,
    python_service_url VARCHAR(255) NOT NULL DEFAULT '',
    duration_ms DOUBLE PRECISION NULL CHECK (duration_ms IS NULL OR duration_ms >= 0),
    CONSTRAINT uq_ai_analysis_runs_audit_run_num UNIQUE (audit_id, run_number),
    CONSTRAINT chk_ai_analysis_runs_advisory_only CHECK (advisory_only = TRUE),
    CONSTRAINT chk_ai_analysis_runs_status CHECK (
        execution_status IN (
            'RUNNING',
            'COMPLETED_WITH_LLM',
            'DEGRADED_NO_LLM',
            'AGENT_ERROR',
            'SERVICE_UNAVAILABLE',
            'INFERENCE_UNAVAILABLE',
            'TIMEOUT',
            'MALFORMED_RESPONSE',
            'CIRCUIT_OPEN',
            'CANCELLED'
        )
    ),
    CONSTRAINT chk_ai_analysis_runs_scope_sha256 CHECK (
        scope_snapshot_sha256 IS NULL OR scope_snapshot_sha256 ~ '^[0-9a-f]{64}$'
    )
);

CREATE INDEX IF NOT EXISTS ix_ai_analysis_runs_audit_requested
    ON public.ai_analysis_runs (audit_id, requested_at_utc DESC);

CREATE INDEX IF NOT EXISTS ix_ai_analysis_runs_correlation
    ON public.ai_analysis_runs (correlation_id);

-- 2. Evaluated Evidence Version Pinning (Append-only snapshot of versions sent for each run)
CREATE TABLE IF NOT EXISTS public.ai_analysis_run_evidence_versions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    run_id UUID NOT NULL REFERENCES public.ai_analysis_runs(id) ON DELETE RESTRICT,
    evidence_version_id UUID NOT NULL REFERENCES public.evidence_versions(id) ON DELETE RESTRICT,
    evidence_document_id UUID NOT NULL REFERENCES public.evidence_documents(id) ON DELETE RESTRICT,
    version_number INT NOT NULL CHECK (version_number >= 1),
    document_code VARCHAR(100) NOT NULL,
    original_file_name VARCHAR(255) NOT NULL,
    sha256_hash VARCHAR(64) NOT NULL,
    transmission_mode VARCHAR(50) NOT NULL DEFAULT 'MetadataOnly',
    extraction_note VARCHAR(500) NULL,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_ai_run_evidence_version UNIQUE (run_id, evidence_version_id),
    CONSTRAINT chk_ai_run_ev_sha256 CHECK (sha256_hash ~ '^[0-9a-f]{64}$'),
    CONSTRAINT chk_ai_run_ev_mode CHECK (
        transmission_mode IN ('Base64File', 'Utf8Text', 'MetadataOnly', 'Skipped')
    )
);

-- 3. Immutable AI Finding Drafts + Separate Human QM Review State
CREATE TABLE IF NOT EXISTS public.ai_finding_drafts (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    run_id UUID NOT NULL REFERENCES public.ai_analysis_runs(id) ON DELETE RESTRICT,
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    iso_requirement_id UUID NULL REFERENCES public.iso_requirements(id) ON DELETE RESTRICT,
    criterion_code VARCHAR(120) NOT NULL,
    item_code VARCHAR(120) NOT NULL DEFAULT '',
    clause_number VARCHAR(100) NOT NULL DEFAULT '',
    criteria_text TEXT NOT NULL DEFAULT '',
    advisory_only BOOLEAN NOT NULL DEFAULT TRUE,
    ai_conclusion_category VARCHAR(80) NOT NULL,
    ai_summary_ar TEXT NOT NULL DEFAULT '',
    ai_rationale_ar TEXT NOT NULL DEFAULT '',
    adequacy_status VARCHAR(80) NULL,
    candidate_similarity_score DOUBLE PRECISION NOT NULL DEFAULT 0,
    critic_verdict VARCHAR(80) NULL,
    critic_notes TEXT NULL,
    cited_locators_json JSONB NOT NULL DEFAULT '[]'::jsonb,
    absence_provenance_json JSONB NULL,
    epistemic_breakdown_json JSONB NULL,
    used_model_names_json JSONB NOT NULL DEFAULT '[]'::jsonb,
    review_state VARCHAR(60) NOT NULL DEFAULT 'ProposedByAi',
    qm_final_category VARCHAR(80) NULL,
    qm_edited_summary_ar TEXT NULL,
    qm_decision_reason TEXT NULL,
    qm_decided_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    qm_decided_at_utc TIMESTAMPTZ NULL,
    promoted_finding_id UUID NULL REFERENCES public.audit_findings(id) ON DELETE RESTRICT,
    promoted_at_utc TIMESTAMPTZ NULL,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_ai_finding_draft_run_criterion UNIQUE (run_id, criterion_code),
    CONSTRAINT chk_ai_finding_draft_advisory_only CHECK (advisory_only = TRUE),
    CONSTRAINT chk_ai_finding_draft_review_state CHECK (
        review_state IN (
            'ProposedByAi',
            'AcceptedByQualityManager',
            'EditedAndAcceptedByQualityManager',
            'OverriddenByQualityManager',
            'RejectedByQualityManager'
        )
    )
);

CREATE INDEX IF NOT EXISTS ix_ai_finding_drafts_audit_run
    ON public.ai_finding_drafts (audit_id, run_id);

-- 4. Append-Only Agent Execution Traces
CREATE TABLE IF NOT EXISTS public.ai_agent_traces (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    run_id UUID NOT NULL REFERENCES public.ai_analysis_runs(id) ON DELETE RESTRICT,
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    sequence_number INT NOT NULL CHECK (sequence_number >= 1),
    trace_id VARCHAR(120) NOT NULL,
    criterion_id VARCHAR(120) NOT NULL,
    agent_role VARCHAR(80) NOT NULL,
    agent_status VARCHAR(60) NOT NULL,
    model_name VARCHAR(120) NULL,
    execution_time_ms DOUBLE PRECISION NOT NULL DEFAULT 0 CHECK (execution_time_ms >= 0),
    input_summary TEXT NOT NULL DEFAULT '',
    output_summary TEXT NOT NULL DEFAULT '',
    critic_verdict VARCHAR(80) NULL,
    critic_notes TEXT NULL,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_ai_agent_trace_run_seq UNIQUE (run_id, sequence_number)
);

-- 5. Append-Only Quality Manager Review & Promotion History
CREATE TABLE IF NOT EXISTS public.ai_draft_review_decisions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    draft_id UUID NOT NULL REFERENCES public.ai_finding_drafts(id) ON DELETE RESTRICT,
    run_id UUID NOT NULL REFERENCES public.ai_analysis_runs(id) ON DELETE RESTRICT,
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    sequence_number INT NOT NULL CHECK (sequence_number >= 1),
    decision_action VARCHAR(60) NOT NULL,
    previous_review_state VARCHAR(60) NOT NULL,
    new_review_state VARCHAR(60) NOT NULL,
    ai_original_category VARCHAR(80) NOT NULL,
    qm_selected_category VARCHAR(80) NULL,
    edited_summary_ar TEXT NULL,
    decision_reason TEXT NULL,
    promoted_finding_id UUID NULL REFERENCES public.audit_findings(id) ON DELETE RESTRICT,
    correlation_id VARCHAR(128) NOT NULL DEFAULT '',
    decided_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    decided_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_ai_draft_decision_seq UNIQUE (draft_id, sequence_number),
    CONSTRAINT chk_ai_decision_action CHECK (
        decision_action IN ('Accept', 'EditAndAccept', 'Override', 'Reject', 'PromoteToFormalFinding')
    ),
    CONSTRAINT chk_ai_decision_reason_required CHECK (
        decision_action IN ('Accept', 'PromoteToFormalFinding')
        OR (decision_reason IS NOT NULL AND length(btrim(decision_reason)) > 0)
    ),
    CONSTRAINT chk_ai_decision_override_category CHECK (
        decision_action <> 'Override'
        OR (qm_selected_category IS NOT NULL AND length(btrim(qm_selected_category)) > 0)
    ),
    CONSTRAINT chk_ai_decision_edit_summary CHECK (
        decision_action <> 'EditAndAccept'
        OR (edited_summary_ar IS NOT NULL AND length(btrim(edited_summary_ar)) > 0)
    )
);

CREATE INDEX IF NOT EXISTS ix_ai_draft_review_decisions_draft_seq
    ON public.ai_draft_review_decisions (draft_id, sequence_number);

-- 6. Immutability & Non-Destructive History Protection Triggers (AI Traceability)
CREATE OR REPLACE FUNCTION public.fn_ai_block_destructive_delete()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    RAISE EXCEPTION 'DESTRUCTIVE_AI_HISTORY_DELETE_FORBIDDEN: Table public.% is immutable historical traceability and forbids DELETE.', TG_TABLE_NAME;
END;
$$;

CREATE OR REPLACE FUNCTION public.fn_ai_append_only_guard()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    RAISE EXCEPTION 'APPEND_ONLY_AI_HISTORY_VIOLATION: Table public.% is append-only; % is forbidden.', TG_TABLE_NAME, TG_OP;
END;
$$;

CREATE OR REPLACE FUNCTION public.fn_ai_finding_draft_preserve_ai_origin()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    IF NEW.id IS DISTINCT FROM OLD.id
       OR NEW.run_id IS DISTINCT FROM OLD.run_id
       OR NEW.audit_id IS DISTINCT FROM OLD.audit_id
       OR NEW.iso_requirement_id IS DISTINCT FROM OLD.iso_requirement_id
       OR NEW.criterion_code IS DISTINCT FROM OLD.criterion_code
       OR NEW.item_code IS DISTINCT FROM OLD.item_code
       OR NEW.clause_number IS DISTINCT FROM OLD.clause_number
       OR NEW.criteria_text IS DISTINCT FROM OLD.criteria_text
       OR NEW.advisory_only IS DISTINCT FROM OLD.advisory_only
       OR NEW.ai_conclusion_category IS DISTINCT FROM OLD.ai_conclusion_category
       OR NEW.ai_summary_ar IS DISTINCT FROM OLD.ai_summary_ar
       OR NEW.ai_rationale_ar IS DISTINCT FROM OLD.ai_rationale_ar
       OR NEW.adequacy_status IS DISTINCT FROM OLD.adequacy_status
       OR NEW.candidate_similarity_score IS DISTINCT FROM OLD.candidate_similarity_score
       OR NEW.critic_verdict IS DISTINCT FROM OLD.critic_verdict
       OR NEW.critic_notes IS DISTINCT FROM OLD.critic_notes
       OR NEW.cited_locators_json IS DISTINCT FROM OLD.cited_locators_json
       OR NEW.absence_provenance_json IS DISTINCT FROM OLD.absence_provenance_json
       OR NEW.epistemic_breakdown_json IS DISTINCT FROM OLD.epistemic_breakdown_json
       OR NEW.used_model_names_json IS DISTINCT FROM OLD.used_model_names_json
       OR NEW.created_at_utc IS DISTINCT FROM OLD.created_at_utc THEN
        RAISE EXCEPTION 'AI_DRAFT_ORIGINAL_FIELDS_IMMUTABLE: Original AI draft columns on public.ai_finding_drafts cannot be overwritten.';
    END IF;
    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_prevent_delete_ai_analysis_runs ON public.ai_analysis_runs;
CREATE TRIGGER trg_prevent_delete_ai_analysis_runs
BEFORE DELETE ON public.ai_analysis_runs
FOR EACH ROW EXECUTE FUNCTION public.fn_ai_block_destructive_delete();

DROP TRIGGER IF EXISTS trg_append_only_ai_run_evidence_versions ON public.ai_analysis_run_evidence_versions;
CREATE TRIGGER trg_append_only_ai_run_evidence_versions
BEFORE UPDATE OR DELETE ON public.ai_analysis_run_evidence_versions
FOR EACH ROW EXECUTE FUNCTION public.fn_ai_append_only_guard();

DROP TRIGGER IF EXISTS trg_prevent_delete_ai_finding_drafts ON public.ai_finding_drafts;
CREATE TRIGGER trg_prevent_delete_ai_finding_drafts
BEFORE DELETE ON public.ai_finding_drafts
FOR EACH ROW EXECUTE FUNCTION public.fn_ai_block_destructive_delete();

DROP TRIGGER IF EXISTS trg_preserve_ai_origin_on_drafts ON public.ai_finding_drafts;
CREATE TRIGGER trg_preserve_ai_origin_on_drafts
BEFORE UPDATE ON public.ai_finding_drafts
FOR EACH ROW EXECUTE FUNCTION public.fn_ai_finding_draft_preserve_ai_origin();

DROP TRIGGER IF EXISTS trg_append_only_ai_agent_traces ON public.ai_agent_traces;
CREATE TRIGGER trg_append_only_ai_agent_traces
BEFORE UPDATE OR DELETE ON public.ai_agent_traces
FOR EACH ROW EXECUTE FUNCTION public.fn_ai_append_only_guard();

DROP TRIGGER IF EXISTS trg_append_only_ai_draft_review_decisions ON public.ai_draft_review_decisions;
CREATE TRIGGER trg_append_only_ai_draft_review_decisions
BEFORE UPDATE OR DELETE ON public.ai_draft_review_decisions
FOR EACH ROW EXECUTE FUNCTION public.fn_ai_append_only_guard();

COMMIT;

