-- =============================================================================
-- ZU-ISO-System — Phase 2B Migration
-- Scope:
--   Health Center Submission & Quality Manager Review Workflow
--   Additive pilot extension for HEALTH_CENTER + ROLE_HEALTH_CENTER_REP:
--     1. public.unit_submission_requests
--     2. public.unit_submission_revisions
--     3. public.unit_submission_attachments
--     4. public.unit_submission_attachment_scan_events (append-only scan ledger)
--     5. public.unit_submission_events (append-only workflow audit timeline)
--     6. Strict unit_code = 'HEALTH_CENTER' & audit-unit binding triggers
--     7. Submitted-revision & reviewed-revision immutability triggers
--     8. Attachment security-scan DB isolation + SECURITY DEFINER procedure
--        public.fn_record_submission_attachment_security_scan(...)
--     9. Least-privilege runtime & scanner role grants
-- =============================================================================

BEGIN;

-- -----------------------------------------------------------------------------
-- 1. Tables
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.unit_submission_requests (
    id UUID PRIMARY KEY,
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    organizational_unit_id UUID NOT NULL REFERENCES public.organizational_units(id) ON DELETE RESTRICT,
    unit_code VARCHAR(50) NOT NULL DEFAULT 'HEALTH_CENTER'
        CHECK (unit_code = 'HEALTH_CENTER'),
    title VARCHAR(300) NOT NULL,
    description TEXT NOT NULL,
    required_report_fields_json JSONB NOT NULL DEFAULT '[]'::jsonb,
    required_evidence_descriptions_json JSONB NOT NULL DEFAULT '[]'::jsonb,
    status VARCHAR(50) NOT NULL DEFAULT 'Requested'
        CHECK (status IN (
            'Requested',
            'DraftInProgress',
            'Submitted',
            'UnderReview',
            'ReturnedForCorrection',
            'Resubmitted',
            'AcceptedForAuditReview'
        )),
    due_date DATE NULL,
    created_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    latest_revision_id UUID NULL,
    latest_revision_number INTEGER NOT NULL DEFAULT 0 CHECK (latest_revision_number >= 0),
    accepted_at_utc TIMESTAMPTZ NULL,
    accepted_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    idempotency_key VARCHAR(128) NULL,
    version_token INTEGER NOT NULL DEFAULT 1 CHECK (version_token >= 1)
);

CREATE TABLE IF NOT EXISTS public.unit_submission_revisions (
    id UUID PRIMARY KEY,
    submission_request_id UUID NOT NULL REFERENCES public.unit_submission_requests(id) ON DELETE RESTRICT,
    revision_number INTEGER NOT NULL CHECK (revision_number >= 1),
    parent_revision_id UUID NULL REFERENCES public.unit_submission_revisions(id) ON DELETE RESTRICT,
    status VARCHAR(50) NOT NULL DEFAULT 'Draft'
        CHECK (status IN (
            'Draft',
            'Submitted',
            'UnderReview',
            'ReturnedForCorrection',
            'AcceptedForAuditReview'
        )),
    executive_summary TEXT NOT NULL DEFAULT '',
    activities_completed TEXT NOT NULL DEFAULT '',
    challenges_and_risks TEXT NOT NULL DEFAULT '',
    corrective_actions_summary TEXT NOT NULL DEFAULT '',
    additional_notes TEXT NOT NULL DEFAULT '',
    response_payload_json JSONB NOT NULL DEFAULT '{}'::jsonb,
    package_sha256 CHAR(64) NULL CHECK (package_sha256 IS NULL OR package_sha256 ~ '^[0-9a-f]{64}$'),
    created_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    submitted_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    submitted_at_utc TIMESTAMPTZ NULL,
    review_started_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    review_started_at_utc TIMESTAMPTZ NULL,
    reviewed_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    reviewed_at_utc TIMESTAMPTZ NULL,
    review_decision VARCHAR(50) NULL
        CHECK (review_decision IS NULL OR review_decision IN ('ReturnedForCorrection', 'AcceptedForAuditReview')),
    review_comment TEXT NULL,
    submit_idempotency_key VARCHAR(128) NULL,
    CONSTRAINT uq_unit_submission_revisions_req_rev UNIQUE (submission_request_id, revision_number)
);

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM pg_constraint
        WHERE conname = 'fk_unit_submission_requests_latest_revision'
          AND conrelid = 'public.unit_submission_requests'::regclass
    ) THEN
        ALTER TABLE public.unit_submission_requests
            ADD CONSTRAINT fk_unit_submission_requests_latest_revision
            FOREIGN KEY (latest_revision_id)
            REFERENCES public.unit_submission_revisions(id)
            ON DELETE RESTRICT
            DEFERRABLE INITIALLY DEFERRED;
    END IF;
END $$;

CREATE TABLE IF NOT EXISTS public.unit_submission_attachments (
    id UUID PRIMARY KEY,
    submission_request_id UUID NOT NULL REFERENCES public.unit_submission_requests(id) ON DELETE RESTRICT,
    submission_revision_id UUID NOT NULL REFERENCES public.unit_submission_revisions(id) ON DELETE RESTRICT,
    original_file_name VARCHAR(255) NOT NULL,
    sanitized_file_name VARCHAR(255) NOT NULL,
    mime_type VARCHAR(150) NOT NULL,
    file_size_bytes BIGINT NOT NULL CHECK (file_size_bytes > 0),
    sha256_hash CHAR(64) NOT NULL CHECK (sha256_hash ~ '^[0-9a-f]{64}$'),
    storage_path VARCHAR(500) NOT NULL,
    description VARCHAR(500) NULL,
    uploaded_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    uploaded_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    is_removed BOOLEAN NOT NULL DEFAULT FALSE,
    removed_at_utc TIMESTAMPTZ NULL,
    removed_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    file_security_scan_status VARCHAR(50) NOT NULL DEFAULT 'PendingScan'
        CHECK (file_security_scan_status IN ('PendingScan', 'Passed', 'Failed', 'Quarantined')),
    scanner_identity VARCHAR(150) NULL,
    scanner_name VARCHAR(100) NULL,
    scanner_engine_version VARCHAR(50) NULL,
    scanner_definition_version VARCHAR(100) NULL,
    scanned_file_sha256 CHAR(64) NULL,
    scan_report_correlation_id VARCHAR(120) NULL,
    security_scanned_at_utc TIMESTAMPTZ NULL,
    security_scan_received_at_utc TIMESTAMPTZ NULL,
    security_scan_notes TEXT NULL,
    promoted_evidence_document_id UUID NULL REFERENCES public.evidence_documents(id) ON DELETE RESTRICT,
    promoted_evidence_version_id UUID NULL REFERENCES public.evidence_versions(id) ON DELETE RESTRICT,
    promoted_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    promoted_at_utc TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS public.unit_submission_attachment_scan_events (
    id UUID PRIMARY KEY,
    attachment_id UUID NOT NULL REFERENCES public.unit_submission_attachments(id) ON DELETE RESTRICT,
    scan_status VARCHAR(50) NOT NULL
        CHECK (scan_status IN ('Passed', 'Failed', 'Quarantined')),
    scanner_identity VARCHAR(150) NOT NULL,
    scanner_name VARCHAR(100) NOT NULL,
    scanner_engine_version VARCHAR(50) NOT NULL,
    scanner_definition_version VARCHAR(100) NULL,
    scanned_file_sha256 CHAR(64) NOT NULL CHECK (scanned_file_sha256 ~ '^[0-9a-f]{64}$'),
    scan_report_correlation_id VARCHAR(120) NOT NULL UNIQUE,
    scanner_reported_at_utc TIMESTAMPTZ NOT NULL,
    result_received_at_utc TIMESTAMPTZ NOT NULL,
    event_ingested_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    notes TEXT NULL
);

CREATE TABLE IF NOT EXISTS public.unit_submission_events (
    id UUID PRIMARY KEY,
    submission_request_id UUID NOT NULL REFERENCES public.unit_submission_requests(id) ON DELETE RESTRICT,
    submission_revision_id UUID NULL REFERENCES public.unit_submission_revisions(id) ON DELETE RESTRICT,
    attachment_id UUID NULL REFERENCES public.unit_submission_attachments(id) ON DELETE RESTRICT,
    event_type VARCHAR(80) NOT NULL
        CHECK (event_type IN (
            'RequestCreated',
            'DraftSaved',
            'AttachmentUploaded',
            'AttachmentRemoved',
            'AttachmentScanned',
            'Submitted',
            'ReviewStarted',
            'ReturnedForCorrection',
            'Resubmitted',
            'AcceptedForAuditReview',
            'AttachmentPromotedToEvidence'
        )),
    from_status VARCHAR(50) NULL,
    to_status VARCHAR(50) NULL,
    revision_number INTEGER NULL,
    actor_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    actor_role VARCHAR(80) NOT NULL,
    comment_text TEXT NULL,
    package_sha256 CHAR(64) NULL,
    metadata_json JSONB NULL,
    idempotency_key VARCHAR(128) NULL,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- -----------------------------------------------------------------------------
-- 2. Indexes & Filtered Uniqueness
-- -----------------------------------------------------------------------------
CREATE UNIQUE INDEX IF NOT EXISTS uq_unit_submission_requests_idempotency
    ON public.unit_submission_requests (idempotency_key)
    WHERE idempotency_key IS NOT NULL;

CREATE INDEX IF NOT EXISTS idx_unit_submission_requests_audit_status
    ON public.unit_submission_requests (audit_id, status);

CREATE INDEX IF NOT EXISTS idx_unit_submission_requests_unit_status
    ON public.unit_submission_requests (organizational_unit_id, status, updated_at_utc DESC);

CREATE UNIQUE INDEX IF NOT EXISTS uq_unit_submission_revisions_submit_idemp
    ON public.unit_submission_revisions (submission_request_id, submit_idempotency_key)
    WHERE submit_idempotency_key IS NOT NULL;

CREATE INDEX IF NOT EXISTS idx_unit_submission_attachments_rev_active
    ON public.unit_submission_attachments (submission_revision_id, is_removed, file_security_scan_status);

CREATE INDEX IF NOT EXISTS idx_unit_submission_attachments_req
    ON public.unit_submission_attachments (submission_request_id, uploaded_at_utc DESC);

CREATE INDEX IF NOT EXISTS idx_unit_submission_scan_events_att
    ON public.unit_submission_attachment_scan_events (attachment_id, event_ingested_at_utc DESC);

CREATE INDEX IF NOT EXISTS idx_unit_submission_events_req_created
    ON public.unit_submission_events (submission_request_id, created_at_utc, id);

CREATE UNIQUE INDEX IF NOT EXISTS uq_unit_submission_events_idempotency
    ON public.unit_submission_events (submission_request_id, event_type, idempotency_key)
    WHERE idempotency_key IS NOT NULL;

-- -----------------------------------------------------------------------------
-- 3. Database Integrity & Immutability Triggers
-- -----------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.fn_p2b_enforce_hc_submission_request()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, public
AS $p2b$
DECLARE
    v_unit_code VARCHAR(50);
    v_audit_unit_id UUID;
    v_audit_status VARCHAR(50);
    v_transition_allowed BOOLEAN := FALSE;
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'P2B_SUBMISSION_REQUEST_DELETE_FORBIDDEN: Submission requests cannot be deleted.'
            USING ERRCODE = '23514';
    END IF;

    SELECT code INTO v_unit_code
    FROM public.organizational_units
    WHERE id = NEW.organizational_unit_id;

    IF NOT FOUND OR v_unit_code IS DISTINCT FROM 'HEALTH_CENTER' OR NEW.unit_code IS DISTINCT FROM 'HEALTH_CENTER' THEN
        RAISE EXCEPTION 'P2B_HEALTH_CENTER_UNIT_REQUIRED: Submission requests are strictly restricted to pilot unit HEALTH_CENTER in V1.'
            USING ERRCODE = '23514';
    END IF;

    SELECT organizational_unit_id, current_status
    INTO v_audit_unit_id, v_audit_status
    FROM public.audits
    WHERE id = NEW.audit_id;

    IF NOT FOUND OR v_audit_unit_id IS DISTINCT FROM NEW.organizational_unit_id THEN
        RAISE EXCEPTION 'P2B_AUDIT_UNIT_MISMATCH: Audit "%" does not belong to HEALTH_CENTER unit "%".',
            NEW.audit_id, NEW.organizational_unit_id
            USING ERRCODE = '23514';
    END IF;

    IF TG_OP = 'INSERT' THEN
        IF v_audit_status = 'Closed' THEN
            RAISE EXCEPTION 'P2B_AUDIT_CLOSED_FOR_SUBMISSION: Cannot create submission request for closed audit "%".',
                NEW.audit_id
                USING ERRCODE = '23514';
        END IF;

        IF NEW.status IS DISTINCT FROM 'Requested' THEN
            RAISE EXCEPTION 'P2B_INVALID_INITIAL_STATUS: New submission requests must start in Requested status.'
                USING ERRCODE = '23514';
        END IF;

        RETURN NEW;
    END IF;

    -- UPDATE checks
    IF NEW.audit_id IS DISTINCT FROM OLD.audit_id
       OR NEW.organizational_unit_id IS DISTINCT FROM OLD.organizational_unit_id
       OR NEW.unit_code IS DISTINCT FROM OLD.unit_code
       OR NEW.created_by_user_id IS DISTINCT FROM OLD.created_by_user_id
       OR NEW.created_at_utc IS DISTINCT FROM OLD.created_at_utc THEN
        RAISE EXCEPTION 'P2B_SUBMISSION_REQUEST_IDENTITY_IMMUTABLE: Audit, unit, and creator metadata cannot be modified.'
            USING ERRCODE = '23514';
    END IF;

    IF OLD.status = 'AcceptedForAuditReview' AND (
        NEW.status IS DISTINCT FROM OLD.status
        OR NEW.accepted_at_utc IS DISTINCT FROM OLD.accepted_at_utc
        OR NEW.accepted_by_user_id IS DISTINCT FROM OLD.accepted_by_user_id
    ) THEN
        RAISE EXCEPTION 'P2B_ACCEPTED_SUBMISSION_IMMUTABLE: Accepted submission request "%" cannot change status or acceptance metadata.',
            OLD.id
            USING ERRCODE = '23514';
    END IF;

    IF NEW.status = OLD.status THEN
        v_transition_allowed := TRUE;
    ELSIF OLD.status = 'Requested' AND NEW.status IN ('DraftInProgress', 'Submitted') THEN
        v_transition_allowed := TRUE;
    ELSIF OLD.status = 'DraftInProgress' AND NEW.status = 'Submitted' AND COALESCE(NEW.latest_revision_number, 1) <= 1 THEN
        v_transition_allowed := TRUE;
    ELSIF OLD.status = 'DraftInProgress' AND NEW.status = 'Resubmitted' AND COALESCE(NEW.latest_revision_number, 1) > 1 THEN
        v_transition_allowed := TRUE;
    ELSIF OLD.status = 'Submitted' AND NEW.status = 'UnderReview' THEN
        v_transition_allowed := TRUE;
    ELSIF OLD.status = 'UnderReview' AND NEW.status IN ('ReturnedForCorrection', 'AcceptedForAuditReview') THEN
        v_transition_allowed := TRUE;
    ELSIF OLD.status = 'ReturnedForCorrection' AND NEW.status IN ('DraftInProgress', 'Resubmitted') THEN
        v_transition_allowed := TRUE;
    ELSIF OLD.status = 'Resubmitted' AND NEW.status = 'UnderReview' THEN
        v_transition_allowed := TRUE;
    END IF;

    IF NOT v_transition_allowed THEN
        RAISE EXCEPTION 'P2B_INVALID_SUBMISSION_TRANSITION: Invalid submission request transition from "%" to "%".',
            OLD.status, NEW.status
            USING ERRCODE = '23514';
    END IF;

    RETURN NEW;
END;
$p2b$;

DROP TRIGGER IF EXISTS trg_p2b_enforce_hc_submission_request ON public.unit_submission_requests;
CREATE TRIGGER trg_p2b_enforce_hc_submission_request
    BEFORE INSERT OR UPDATE OR DELETE ON public.unit_submission_requests
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_p2b_enforce_hc_submission_request();

CREATE OR REPLACE FUNCTION public.fn_p2b_protect_submission_revision_immutability()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, public
AS $p2b$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'P2B_SUBMISSION_REVISION_DELETE_FORBIDDEN: Submission revisions cannot be deleted.'
            USING ERRCODE = '23514';
    END IF;

    IF NEW.id IS DISTINCT FROM OLD.id
       OR NEW.submission_request_id IS DISTINCT FROM OLD.submission_request_id
       OR NEW.revision_number IS DISTINCT FROM OLD.revision_number
       OR NEW.parent_revision_id IS DISTINCT FROM OLD.parent_revision_id
       OR NEW.created_by_user_id IS DISTINCT FROM OLD.created_by_user_id
       OR NEW.created_at_utc IS DISTINCT FROM OLD.created_at_utc THEN
        RAISE EXCEPTION 'P2B_REVISION_IDENTITY_IMMUTABLE: Revision structural identity cannot be modified.'
            USING ERRCODE = '23514';
    END IF;

    -- Once submitted (or non-Draft), package content fields and submitted metadata are strictly immutable
    IF OLD.status IS DISTINCT FROM 'Draft' OR OLD.submitted_at_utc IS NOT NULL THEN
        IF NEW.executive_summary IS DISTINCT FROM OLD.executive_summary
           OR NEW.activities_completed IS DISTINCT FROM OLD.activities_completed
           OR NEW.challenges_and_risks IS DISTINCT FROM OLD.challenges_and_risks
           OR NEW.corrective_actions_summary IS DISTINCT FROM OLD.corrective_actions_summary
           OR NEW.additional_notes IS DISTINCT FROM OLD.additional_notes
           OR NEW.response_payload_json IS DISTINCT FROM OLD.response_payload_json
           OR NEW.package_sha256 IS DISTINCT FROM OLD.package_sha256
           OR NEW.submitted_by_user_id IS DISTINCT FROM OLD.submitted_by_user_id
           OR NEW.submitted_at_utc IS DISTINCT FROM OLD.submitted_at_utc
           OR NEW.submit_idempotency_key IS DISTINCT FROM OLD.submit_idempotency_key THEN
            RAISE EXCEPTION 'P2B_SUBMITTED_REVISION_IMMUTABLE: Submitted revision #% of request "%" cannot modify content or submission metadata.',
                OLD.revision_number, OLD.submission_request_id
                USING ERRCODE = '23514';
        END IF;

        IF OLD.status IN ('ReturnedForCorrection', 'AcceptedForAuditReview') THEN
            RAISE EXCEPTION 'P2B_REVIEWED_REVISION_IMMUTABLE: Finalized revision #% with decision "%" is immutable.',
                OLD.revision_number, OLD.status
                USING ERRCODE = '23514';
        END IF;

        IF OLD.status = 'Submitted' AND NEW.status NOT IN ('Submitted', 'UnderReview') THEN
            RAISE EXCEPTION 'P2B_INVALID_REVISION_TRANSITION: Submitted revision cannot transition directly to "%".',
                NEW.status
                USING ERRCODE = '23514';
        END IF;

        IF OLD.status = 'UnderReview' AND NEW.status NOT IN ('UnderReview', 'ReturnedForCorrection', 'AcceptedForAuditReview') THEN
            RAISE EXCEPTION 'P2B_INVALID_REVISION_TRANSITION: UnderReview revision cannot transition directly to "%".',
                NEW.status
                USING ERRCODE = '23514';
        END IF;

        IF NEW.status = 'ReturnedForCorrection' AND NULLIF(btrim(COALESCE(NEW.review_comment, '')), '') IS NULL THEN
            RAISE EXCEPTION 'P2B_RETURN_COMMENT_REQUIRED: Returning a submission for correction requires an explicit review comment.'
                USING ERRCODE = '23514';
        END IF;
    ELSE
        -- Transition from Draft -> Submitted requires hash and timestamp
        IF NEW.status IS DISTINCT FROM 'Draft' THEN
            IF NEW.status IS DISTINCT FROM 'Submitted'
               OR NEW.submitted_at_utc IS NULL
               OR NEW.submitted_by_user_id IS NULL
               OR NEW.package_sha256 IS NULL THEN
                RAISE EXCEPTION 'P2B_INVALID_REVISION_SUBMIT: Transitioning Draft revision to "%" requires Submitted status, hash, and actor timestamp.',
                    NEW.status
                    USING ERRCODE = '23514';
            END IF;
        END IF;
    END IF;

    RETURN NEW;
END;
$p2b$;

DROP TRIGGER IF EXISTS trg_p2b_protect_submission_revision_immutability ON public.unit_submission_revisions;
CREATE TRIGGER trg_p2b_protect_submission_revision_immutability
    BEFORE UPDATE OR DELETE ON public.unit_submission_revisions
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_p2b_protect_submission_revision_immutability();

CREATE OR REPLACE FUNCTION public.fn_p2b_protect_submission_attachment_security()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, public
AS $p2b$
DECLARE
    v_rev_status VARCHAR(50);
    v_rev_req_id UUID;
    v_rev_sub_at TIMESTAMPTZ;
    v_req_status VARCHAR(50);
    v_scanner_bypass BOOLEAN := (current_setting('zu.p2b_scanner_bypass', true) = 'on');
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'P2B_SUBMISSION_ATTACHMENT_DELETE_FORBIDDEN: Attachment records cannot be deleted directly.'
            USING ERRCODE = '23514';
    END IF;

    IF TG_OP = 'INSERT' THEN
        IF NEW.file_security_scan_status IS DISTINCT FROM 'PendingScan'
           OR NEW.scanner_identity IS NOT NULL
           OR NEW.scanner_name IS NOT NULL
           OR NEW.scanner_engine_version IS NOT NULL
           OR NEW.scanner_definition_version IS NOT NULL
           OR NEW.scanned_file_sha256 IS NOT NULL
           OR NEW.scan_report_correlation_id IS NOT NULL
           OR NEW.security_scanned_at_utc IS NOT NULL
           OR NEW.security_scan_received_at_utc IS NOT NULL
           OR NEW.promoted_evidence_document_id IS NOT NULL
           OR NEW.promoted_evidence_version_id IS NOT NULL
           OR NEW.promoted_by_user_id IS NOT NULL
           OR NEW.promoted_at_utc IS NOT NULL THEN
            RAISE EXCEPTION 'P2B_ATTACHMENT_INITIAL_SCAN_INVARIANT: Uploaded attachments must start in PendingScan without forged scan or promotion metadata.'
                USING ERRCODE = '23514';
        END IF;

        SELECT submission_request_id, status, submitted_at_utc
        INTO v_rev_req_id, v_rev_status, v_rev_sub_at
        FROM public.unit_submission_revisions
        WHERE id = NEW.submission_revision_id;

        IF NOT FOUND OR v_rev_req_id IS DISTINCT FROM NEW.submission_request_id THEN
            RAISE EXCEPTION 'P2B_ATTACHMENT_REVISION_MISMATCH: Attachment revision does not belong to submission request "%".',
                NEW.submission_request_id
                USING ERRCODE = '23514';
        END IF;

        IF v_rev_status IS DISTINCT FROM 'Draft' OR v_rev_sub_at IS NOT NULL THEN
            RAISE EXCEPTION 'P2B_ATTACHMENT_SUBMITTED_REVISION_LOCKED: Attachments can only be added while revision is in Draft status.'
                USING ERRCODE = '23514';
        END IF;

        RETURN NEW;
    END IF;

    -- UPDATE checks
    IF NEW.id IS DISTINCT FROM OLD.id
       OR NEW.submission_request_id IS DISTINCT FROM OLD.submission_request_id
       OR NEW.submission_revision_id IS DISTINCT FROM OLD.submission_revision_id
       OR NEW.original_file_name IS DISTINCT FROM OLD.original_file_name
       OR NEW.sanitized_file_name IS DISTINCT FROM OLD.sanitized_file_name
       OR NEW.mime_type IS DISTINCT FROM OLD.mime_type
       OR NEW.file_size_bytes IS DISTINCT FROM OLD.file_size_bytes
       OR NEW.sha256_hash IS DISTINCT FROM OLD.sha256_hash
       OR NEW.storage_path IS DISTINCT FROM OLD.storage_path
       OR NEW.uploaded_by_user_id IS DISTINCT FROM OLD.uploaded_by_user_id
       OR NEW.uploaded_at_utc IS DISTINCT FROM OLD.uploaded_at_utc THEN
        RAISE EXCEPTION 'P2B_ATTACHMENT_IDENTITY_IMMUTABLE: Attachment cryptographic and upload identity cannot be modified.'
            USING ERRCODE = '23514';
    END IF;

    IF NEW.file_security_scan_status IS DISTINCT FROM OLD.file_security_scan_status
       OR NEW.scanner_identity IS DISTINCT FROM OLD.scanner_identity
       OR NEW.scanner_name IS DISTINCT FROM OLD.scanner_name
       OR NEW.scanner_engine_version IS DISTINCT FROM OLD.scanner_engine_version
       OR NEW.scanner_definition_version IS DISTINCT FROM OLD.scanner_definition_version
       OR NEW.scanned_file_sha256 IS DISTINCT FROM OLD.scanned_file_sha256
       OR NEW.scan_report_correlation_id IS DISTINCT FROM OLD.scan_report_correlation_id
       OR NEW.security_scanned_at_utc IS DISTINCT FROM OLD.security_scanned_at_utc
       OR NEW.security_scan_received_at_utc IS DISTINCT FROM OLD.security_scan_received_at_utc
       OR NEW.security_scan_notes IS DISTINCT FROM OLD.security_scan_notes THEN
        IF NOT v_scanner_bypass THEN
            RAISE EXCEPTION 'P2B_ATTACHMENT_SCAN_DIRECT_WRITE_FORBIDDEN: Attachment security scan fields can only be updated via authoritative scanner procedure.'
                USING ERRCODE = '42501';
        END IF;
    END IF;

    IF NEW.is_removed IS DISTINCT FROM OLD.is_removed THEN
        IF OLD.is_removed IS TRUE OR NEW.is_removed IS FALSE THEN
            RAISE EXCEPTION 'P2B_ATTACHMENT_REMOVAL_IRREVERSIBLE: Removed attachments cannot be restored.'
                USING ERRCODE = '23514';
        END IF;

        SELECT status, submitted_at_utc
        INTO v_rev_status, v_rev_sub_at
        FROM public.unit_submission_revisions
        WHERE id = OLD.submission_revision_id;

        IF v_rev_status IS DISTINCT FROM 'Draft' OR v_rev_sub_at IS NOT NULL THEN
            RAISE EXCEPTION 'P2B_ATTACHMENT_REMOVAL_LOCKED: Attachments cannot be removed after revision submission.'
                USING ERRCODE = '23514';
        END IF;
    END IF;

    IF NEW.promoted_evidence_document_id IS DISTINCT FROM OLD.promoted_evidence_document_id
       OR NEW.promoted_evidence_version_id IS DISTINCT FROM OLD.promoted_evidence_version_id
       OR NEW.promoted_by_user_id IS DISTINCT FROM OLD.promoted_by_user_id
       OR NEW.promoted_at_utc IS DISTINCT FROM OLD.promoted_at_utc THEN
        IF OLD.promoted_evidence_version_id IS NOT NULL THEN
            RAISE EXCEPTION 'P2B_ATTACHMENT_ALREADY_PROMOTED: Attachment "%" has already been promoted to official evidence.',
                OLD.id
                USING ERRCODE = '23514';
        END IF;

        IF NEW.is_removed IS TRUE OR NEW.file_security_scan_status IS DISTINCT FROM 'Passed' THEN
            RAISE EXCEPTION 'P2B_ATTACHMENT_PROMOTION_REQUIRES_PASSED_SCAN: Only non-removed attachments with Passed security scan status may be promoted.'
                USING ERRCODE = '23514';
        END IF;

        SELECT status INTO v_req_status
        FROM public.unit_submission_requests
        WHERE id = OLD.submission_request_id;

        IF v_req_status IS DISTINCT FROM 'AcceptedForAuditReview' THEN
            RAISE EXCEPTION 'P2B_ATTACHMENT_PROMOTION_REQUIRES_ACCEPTANCE: Attachment promotion is only permitted after submission request status is AcceptedForAuditReview.'
                USING ERRCODE = '23514';
        END IF;

        IF NEW.promoted_evidence_document_id IS NULL
           OR NEW.promoted_evidence_version_id IS NULL
           OR NEW.promoted_by_user_id IS NULL
           OR NEW.promoted_at_utc IS NULL THEN
            RAISE EXCEPTION 'P2B_ATTACHMENT_PROMOTION_INCOMPLETE: Promotion requires document, version, actor, and timestamp provenance.'
                USING ERRCODE = '23514';
        END IF;
    END IF;

    RETURN NEW;
END;
$p2b$;

DROP TRIGGER IF EXISTS trg_p2b_protect_submission_attachment_security ON public.unit_submission_attachments;
CREATE TRIGGER trg_p2b_protect_submission_attachment_security
    BEFORE INSERT OR UPDATE OR DELETE ON public.unit_submission_attachments
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_p2b_protect_submission_attachment_security();

CREATE OR REPLACE FUNCTION public.fn_p2b_block_append_only_mutation()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $p2b$
BEGIN
    RAISE EXCEPTION 'P2B_APPEND_ONLY_IMMUTABLE: Append-only table "%.%" cannot be modified, deleted, or truncated.',
        TG_TABLE_SCHEMA, TG_TABLE_NAME
        USING ERRCODE = '23514';
END;
$p2b$;

DROP TRIGGER IF EXISTS trg_p2b_block_events_mutation ON public.unit_submission_events;
CREATE TRIGGER trg_p2b_block_events_mutation
    BEFORE UPDATE OR DELETE ON public.unit_submission_events
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_p2b_block_append_only_mutation();

DROP TRIGGER IF EXISTS trg_p2b_block_events_truncate ON public.unit_submission_events;
CREATE TRIGGER trg_p2b_block_events_truncate
    BEFORE TRUNCATE ON public.unit_submission_events
    FOR EACH STATEMENT
    EXECUTE FUNCTION public.fn_p2b_block_append_only_mutation();

DROP TRIGGER IF EXISTS trg_p2b_block_scan_events_mutation ON public.unit_submission_attachment_scan_events;
CREATE TRIGGER trg_p2b_block_scan_events_mutation
    BEFORE UPDATE OR DELETE ON public.unit_submission_attachment_scan_events
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_p2b_block_append_only_mutation();

DROP TRIGGER IF EXISTS trg_p2b_block_scan_events_truncate ON public.unit_submission_attachment_scan_events;
CREATE TRIGGER trg_p2b_block_scan_events_truncate
    BEFORE TRUNCATE ON public.unit_submission_attachment_scan_events
    FOR EACH STATEMENT
    EXECUTE FUNCTION public.fn_p2b_block_append_only_mutation();

-- -----------------------------------------------------------------------------
-- 4. Authoritative Security Scanner SECURITY DEFINER Procedure
-- -----------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.fn_record_submission_attachment_security_scan(
    p_attachment_id UUID,
    p_scan_status VARCHAR(50),
    p_scanner_identity VARCHAR(150),
    p_scanner_name VARCHAR(100),
    p_scanner_engine_version VARCHAR(50),
    p_scanner_definition_version VARCHAR(100),
    p_expected_file_sha256 CHAR(64),
    p_scan_report_correlation_id VARCHAR(120),
    p_scanned_at_utc TIMESTAMPTZ,
    p_result_received_at_utc TIMESTAMPTZ,
    p_notes TEXT DEFAULT NULL
)
RETURNS TABLE (
    attachment_id UUID,
    resulting_scan_status VARCHAR(50),
    scanner_reported_at_utc TIMESTAMPTZ,
    result_received_at_utc TIMESTAMPTZ,
    event_ingested_at_utc TIMESTAMPTZ
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, public
AS $fn$
DECLARE
    v_att_row public.unit_submission_attachments%ROWTYPE;
    v_req_status VARCHAR(50);
    v_norm_sha256 CHAR(64);
    v_norm_identity VARCHAR(150);
    v_norm_name VARCHAR(100);
    v_norm_engine VARCHAR(50);
    v_norm_def VARCHAR(100);
    v_norm_corr VARCHAR(120);
    v_scan_ts TIMESTAMPTZ;
    v_received_ts TIMESTAMPTZ;
    v_ingested_ts TIMESTAMPTZ;
    v_bound_role NAME;
BEGIN
    IF session_user IS DISTINCT FROM 'postgres' AND (
        NOT pg_has_role(session_user, 'zu_iso_scanner_service', 'MEMBER')
        OR session_user IN ('zu_iso_test_user', 'zu_iso_user')
        OR (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_test_user') AND pg_has_role(session_user, 'zu_iso_test_user', 'MEMBER'))
        OR (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user') AND pg_has_role(session_user, 'zu_iso_user', 'MEMBER'))
    ) THEN
        RAISE EXCEPTION 'P2B_SCANNER_AUTHORIZATION_REQUIRED: Session role "%" is not permitted to record authoritative attachment security scans.',
            session_user
            USING ERRCODE = '42501';
    END IF;

    IF p_scan_status NOT IN ('Passed', 'Failed', 'Quarantined') THEN
        RAISE EXCEPTION 'P2B_INVALID_SCAN_STATUS: Invalid scan status "%".', p_scan_status
            USING ERRCODE = '23514';
    END IF;

    IF p_scanned_at_utc IS NULL OR p_result_received_at_utc IS NULL THEN
        RAISE EXCEPTION 'P2B_SCANNER_PROVENANCE_INVALID: Scanner-reported and result-received UTC timestamps are required.'
            USING ERRCODE = '23514';
    END IF;

    v_norm_sha256 := lower(btrim(COALESCE(p_expected_file_sha256, '')));
    IF v_norm_sha256 !~ '^[0-9a-f]{64}$' THEN
        RAISE EXCEPTION 'P2B_SCANNER_PROVENANCE_INVALID: Expected SHA-256 must be 64 hexadecimal characters.'
            USING ERRCODE = '23514';
    END IF;

    v_norm_identity := btrim(COALESCE(p_scanner_identity, ''));
    v_norm_name := btrim(COALESCE(p_scanner_name, ''));
    v_norm_engine := btrim(COALESCE(p_scanner_engine_version, ''));
    v_norm_def := NULLIF(btrim(COALESCE(p_scanner_definition_version, '')), '');
    v_norm_corr := btrim(COALESCE(p_scan_report_correlation_id, ''));
    v_scan_ts := p_scanned_at_utc;
    v_received_ts := p_result_received_at_utc;

    IF v_norm_identity = '' OR v_norm_name = '' OR v_norm_engine = '' OR v_norm_corr = '' THEN
        RAISE EXCEPTION 'P2B_SCANNER_PROVENANCE_INVALID: Scanner identity, engine name/version, and correlation ID are required.'
            USING ERRCODE = '23514';
    END IF;

    SELECT t.bound_db_role
    INTO v_bound_role
    FROM public.trusted_security_scanner_identities t
    WHERE t.scanner_identity = v_norm_identity
      AND t.approved_scanner_name = v_norm_name
      AND t.is_active IS TRUE;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'P2B_SCANNER_IDENTITY_UNTRUSTED: Scanner identity "%" with provider "%" is not registered and active.',
            v_norm_identity, v_norm_name
            USING ERRCODE = '42501';
    END IF;

    IF session_user IS DISTINCT FROM 'postgres'
       AND session_user IS DISTINCT FROM v_bound_role
       AND NOT pg_has_role(session_user, v_bound_role, 'MEMBER') THEN
        RAISE EXCEPTION 'P2B_SCANNER_ROLE_MISMATCH: Session role "%" is not bound to trusted scanner identity "%".',
            session_user, v_norm_identity
            USING ERRCODE = '42501';
    END IF;

    SELECT *
    INTO v_att_row
    FROM public.unit_submission_attachments
    WHERE id = p_attachment_id
    FOR UPDATE;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'P2B_ATTACHMENT_NOT_FOUND: Submission attachment "%" not found.', p_attachment_id
            USING ERRCODE = 'P0002';
    END IF;

    IF v_att_row.is_removed IS TRUE THEN
        RAISE EXCEPTION 'P2B_ATTACHMENT_REMOVED: Removed attachment "%" cannot be scanned.', p_attachment_id
            USING ERRCODE = '23514';
    END IF;

    IF v_att_row.file_security_scan_status IS DISTINCT FROM 'PendingScan' THEN
        RAISE EXCEPTION 'P2B_ATTACHMENT_SCAN_IMMUTABLE: Attachment "%" already has terminal scan status "%".',
            p_attachment_id, v_att_row.file_security_scan_status
            USING ERRCODE = '23514';
    END IF;

    IF lower(btrim(v_att_row.sha256_hash)) IS DISTINCT FROM v_norm_sha256 THEN
        RAISE EXCEPTION 'P2B_SCANNER_HASH_MISMATCH: Attachment SHA-256 "%" does not match scanned SHA-256 "%".',
            v_att_row.sha256_hash, v_norm_sha256
            USING ERRCODE = '23514';
    END IF;

    INSERT INTO public.unit_submission_attachment_scan_events (
        id,
        attachment_id,
        scan_status,
        scanner_identity,
        scanner_name,
        scanner_engine_version,
        scanner_definition_version,
        scanned_file_sha256,
        scan_report_correlation_id,
        scanner_reported_at_utc,
        result_received_at_utc,
        notes
    ) VALUES (
        gen_random_uuid(),
        p_attachment_id,
        p_scan_status,
        v_norm_identity,
        v_norm_name,
        v_norm_engine,
        v_norm_def,
        v_norm_sha256,
        v_norm_corr,
        v_scan_ts,
        v_received_ts,
        NULLIF(btrim(COALESCE(p_notes, '')), '')
    )
    RETURNING public.unit_submission_attachment_scan_events.event_ingested_at_utc
    INTO v_ingested_ts;

    PERFORM set_config('zu.p2b_scanner_bypass', 'on', true);

    UPDATE public.unit_submission_attachments
    SET file_security_scan_status = p_scan_status,
        scanner_identity = v_norm_identity,
        scanner_name = v_norm_name,
        scanner_engine_version = v_norm_engine,
        scanner_definition_version = v_norm_def,
        scanned_file_sha256 = v_norm_sha256,
        scan_report_correlation_id = v_norm_corr,
        security_scanned_at_utc = v_scan_ts,
        security_scan_received_at_utc = v_received_ts,
        security_scan_notes = NULLIF(btrim(COALESCE(p_notes, '')), '')
    WHERE id = p_attachment_id;

    PERFORM set_config('zu.p2b_scanner_bypass', 'off', true);

    SELECT status INTO v_req_status
    FROM public.unit_submission_requests
    WHERE id = v_att_row.submission_request_id;

    INSERT INTO public.unit_submission_events (
        id,
        submission_request_id,
        submission_revision_id,
        attachment_id,
        event_type,
        from_status,
        to_status,
        actor_user_id,
        actor_role,
        comment_text,
        created_at_utc
    ) VALUES (
        gen_random_uuid(),
        v_att_row.submission_request_id,
        v_att_row.submission_revision_id,
        p_attachment_id,
        'AttachmentScanned',
        v_req_status,
        v_req_status,
        NULL,
        'ROLE_SECURITY_SCANNER_SERVICE',
        p_scan_status || ' (' || v_norm_identity || ')',
        v_ingested_ts
    );

    RETURN QUERY
    SELECT p_attachment_id,
           p_scan_status,
           v_scan_ts,
           v_received_ts,
           v_ingested_ts;
END;
$fn$;

-- -----------------------------------------------------------------------------
-- 5. Least-Privilege Privilege Isolation
-- -----------------------------------------------------------------------------
REVOKE ALL ON FUNCTION public.fn_record_submission_attachment_security_scan(
    UUID, VARCHAR, VARCHAR, VARCHAR, VARCHAR, VARCHAR, CHAR, VARCHAR, TIMESTAMPTZ, TIMESTAMPTZ, TEXT
) FROM PUBLIC;

REVOKE ALL ON FUNCTION public.fn_p2b_enforce_hc_submission_request() FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_p2b_protect_submission_revision_immutability() FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_p2b_protect_submission_attachment_security() FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_p2b_block_append_only_mutation() FROM PUBLIC;

DO $$
DECLARE
    v_role TEXT;
BEGIN
    FOREACH v_role IN ARRAY ARRAY['zu_iso_user', 'zu_iso_test_user']
    LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_role) THEN
            EXECUTE 'REVOKE ALL ON TABLE public.unit_submission_attachments FROM ' || quote_ident(v_role);
            EXECUTE 'REVOKE ALL ON TABLE public.unit_submission_attachment_scan_events FROM ' || quote_ident(v_role);
            EXECUTE 'REVOKE ALL ON TABLE public.unit_submission_events FROM ' || quote_ident(v_role);

            EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.unit_submission_requests TO ' || quote_ident(v_role);
            EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.unit_submission_revisions TO ' || quote_ident(v_role);
            EXECUTE 'GRANT SELECT, INSERT ON TABLE public.unit_submission_attachments TO ' || quote_ident(v_role);
            EXECUTE 'GRANT UPDATE (description, is_removed, removed_at_utc, removed_by_user_id, promoted_evidence_document_id, promoted_evidence_version_id, promoted_by_user_id, promoted_at_utc) ON TABLE public.unit_submission_attachments TO ' || quote_ident(v_role);
            EXECUTE 'GRANT SELECT ON TABLE public.unit_submission_attachment_scan_events TO ' || quote_ident(v_role);
            EXECUTE 'GRANT SELECT, INSERT ON TABLE public.unit_submission_events TO ' || quote_ident(v_role);

            EXECUTE 'REVOKE ALL ON FUNCTION public.fn_record_submission_attachment_security_scan(UUID, VARCHAR, VARCHAR, VARCHAR, VARCHAR, VARCHAR, CHAR, VARCHAR, TIMESTAMPTZ, TIMESTAMPTZ, TEXT) FROM ' || quote_ident(v_role);
        END IF;
    END LOOP;

    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_scanner_service') THEN
        REVOKE ALL ON TABLE public.unit_submission_attachments FROM zu_iso_scanner_service;
        REVOKE ALL ON TABLE public.unit_submission_attachment_scan_events FROM zu_iso_scanner_service;
        REVOKE ALL ON TABLE public.unit_submission_events FROM zu_iso_scanner_service;
        REVOKE ALL ON TABLE public.unit_submission_requests FROM zu_iso_scanner_service;
        REVOKE ALL ON TABLE public.unit_submission_revisions FROM zu_iso_scanner_service;

        GRANT SELECT ON TABLE public.unit_submission_requests TO zu_iso_scanner_service;
        GRANT SELECT ON TABLE public.unit_submission_revisions TO zu_iso_scanner_service;
        GRANT SELECT ON TABLE public.unit_submission_attachments TO zu_iso_scanner_service;
        GRANT SELECT ON TABLE public.unit_submission_attachment_scan_events TO zu_iso_scanner_service;

        GRANT EXECUTE ON FUNCTION public.fn_record_submission_attachment_security_scan(
            UUID, VARCHAR, VARCHAR, VARCHAR, VARCHAR, VARCHAR, CHAR, VARCHAR, TIMESTAMPTZ, TIMESTAMPTZ, TEXT
        ) TO zu_iso_scanner_service;
    END IF;
END $$;

COMMIT;
