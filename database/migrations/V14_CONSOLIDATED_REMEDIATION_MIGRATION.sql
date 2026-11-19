-- =============================================================================
-- ZU-ISO-System — V14 Consolidated Remediation Migration (PostgreSQL 18)
-- Stages A, B, C, D, E, F, G
-- Catalog-Idempotent, Transaction-Safe, Zero False-Success Defaults
-- =============================================================================

BEGIN;

-- =============================================================================
-- 1. STAGE E & D — Evidence Versions Lifecycle, Security Scan & Supersession
-- =============================================================================

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'file_security_scan_status'
    ) THEN
        ALTER TABLE public.evidence_versions
            ADD COLUMN file_security_scan_status VARCHAR(50) NOT NULL DEFAULT 'PendingScan';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'lifecycle_status'
    ) THEN
        ALTER TABLE public.evidence_versions
            ADD COLUMN lifecycle_status VARCHAR(50) NOT NULL DEFAULT 'Active';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'superseded_by_version_id'
    ) THEN
        ALTER TABLE public.evidence_versions
            ADD COLUMN superseded_by_version_id UUID NULL
            REFERENCES public.evidence_versions(id) ON DELETE RESTRICT;
    END IF;
END $$;

-- Ensure safe default on technical_validation_status (NEVER 'Passed' or 'Validated' by default)
ALTER TABLE public.evidence_versions
    ALTER COLUMN technical_validation_status SET DEFAULT 'PendingValidation';

ALTER TABLE public.evidence_versions
    ALTER COLUMN file_security_scan_status SET DEFAULT 'PendingScan';

ALTER TABLE public.evidence_versions
    ALTER COLUMN lifecycle_status SET DEFAULT 'Active';

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'chk_evidence_versions_security_scan_status'
    ) THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_security_scan_status
            CHECK (file_security_scan_status IN ('PendingScan', 'Passed', 'Failed', 'Quarantined'));
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'chk_evidence_versions_lifecycle_status'
    ) THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_lifecycle_status
            CHECK (lifecycle_status IN ('Active', 'Superseded', 'Revoked'));
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'chk_evidence_versions_no_self_supersession'
    ) THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_no_self_supersession
            CHECK (superseded_by_version_id IS NULL OR superseded_by_version_id <> id);
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'chk_evidence_versions_supersession_lifecycle_consistency'
    ) THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_supersession_lifecycle_consistency
            CHECK (
                (lifecycle_status = 'Superseded' AND superseded_by_version_id IS NOT NULL)
                OR (lifecycle_status IN ('Active', 'Revoked') AND superseded_by_version_id IS NULL)
            );
    END IF;
END $$;

-- =============================================================================
-- 2. STAGE D — Evidence Requirement Mappings Operational Status & Cascading
-- =============================================================================

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_requirement_mappings' AND column_name = 'mapping_operational_status'
    ) THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD COLUMN mapping_operational_status VARCHAR(50) NOT NULL DEFAULT 'Active';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_requirement_mappings' AND column_name = 'status_reason'
    ) THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD COLUMN status_reason VARCHAR(500) NULL;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_requirement_mappings' AND column_name = 'is_active'
    ) THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD COLUMN is_active BOOLEAN NOT NULL DEFAULT TRUE;
    END IF;
END $$;

ALTER TABLE public.evidence_requirement_mappings
    ALTER COLUMN sufficiency_status SET DEFAULT 'NotEvaluated';

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'chk_mapping_operational_status'
    ) THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD CONSTRAINT chk_mapping_operational_status
            CHECK (mapping_operational_status IN ('Active', 'SupersededByRevision', 'RevokedByRemediation'));
    END IF;
END $$;

-- =============================================================================
-- 3. STAGE D — Trigger: Enforce Evidence Version Supersession & Immutability
--              Safe across BOTH INSERT and UPDATE (guards OLD references)
-- =============================================================================

CREATE OR REPLACE FUNCTION public.fn_enforce_evidence_version_supersession()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_target_doc_id UUID;
    v_target_audit_id UUID;
    v_target_lifecycle VARCHAR(50);
    v_target_superseded_by UUID;
    v_cycle_detected BOOLEAN := FALSE;
BEGIN
    -- 1. If UPDATE, forbid mutating immutable content columns or reactivating terminal states
    IF TG_OP = 'UPDATE' THEN
        IF OLD.sha256_hash <> NEW.sha256_hash
           OR OLD.storage_path <> NEW.storage_path
           OR OLD.file_size_bytes <> NEW.file_size_bytes
           OR OLD.evidence_document_id <> NEW.evidence_document_id
           OR OLD.version_number <> NEW.version_number THEN
            RAISE EXCEPTION 'EVIDENCE_IMMUTABLE_VERSION_STATE_MODIFICATION: Immutable evidence version attributes cannot be modified.';
        END IF;

        IF OLD.lifecycle_status IN ('Superseded', 'Revoked') THEN
            IF NEW.lifecycle_status <> OLD.lifecycle_status
               OR NEW.superseded_by_version_id IS DISTINCT FROM OLD.superseded_by_version_id THEN
                RAISE EXCEPTION 'EVIDENCE_VERSION_ALREADY_SUPERSEDED_OR_REVOKED: Terminal lifecycle status (%) cannot be reactivated or modified.', OLD.lifecycle_status;
            END IF;
        END IF;
    END IF;

    -- 2. Validate supersession target on INSERT or UPDATE whenever superseded_by_version_id is set
    IF NEW.superseded_by_version_id IS NOT NULL THEN
        IF NEW.superseded_by_version_id = NEW.id THEN
            RAISE EXCEPTION 'EVIDENCE_SELF_SUPERSESSION_FORBIDDEN: An evidence version cannot supersede itself.';
        END IF;

        -- Lock and inspect target replacement version
        SELECT evidence_document_id, audit_id, lifecycle_status, superseded_by_version_id
          INTO v_target_doc_id, v_target_audit_id, v_target_lifecycle, v_target_superseded_by
          FROM public.evidence_versions
         WHERE id = NEW.superseded_by_version_id
           FOR UPDATE;

        IF NOT FOUND THEN
            RAISE EXCEPTION 'EVIDENCE_VERSION_NOT_FOUND: Replacement version % does not exist.', NEW.superseded_by_version_id;
        END IF;

        IF v_target_doc_id <> NEW.evidence_document_id THEN
            RAISE EXCEPTION 'EVIDENCE_SUPERSESSION_CROSS_DOCUMENT_FORBIDDEN: Cannot supersede across different evidence documents.';
        END IF;

        IF v_target_audit_id IS DISTINCT FROM NEW.audit_id THEN
            RAISE EXCEPTION 'EVIDENCE_SUPERSESSION_CROSS_AUDIT_FORBIDDEN: Cannot supersede across different audits.';
        END IF;

        IF v_target_lifecycle <> 'Active' OR v_target_superseded_by IS NOT NULL THEN
            RAISE EXCEPTION 'EVIDENCE_SUPERSESSION_TARGET_NOT_ACTIVE: Replacement version % must be Active and not superseded.', NEW.superseded_by_version_id;
        END IF;

        -- Recursive cycle check
        WITH RECURSIVE chain AS (
            SELECT id, superseded_by_version_id, ARRAY[NEW.id, id] AS visited_path, (id = NEW.id) AS is_cycle
              FROM public.evidence_versions
             WHERE id = NEW.superseded_by_version_id
            UNION ALL
            SELECT ev.id, ev.superseded_by_version_id, c.visited_path || ev.id, (ev.id = ANY(c.visited_path))
              FROM public.evidence_versions ev
              JOIN chain c ON ev.id = c.superseded_by_version_id
             WHERE NOT c.is_cycle
        )
        SELECT EXISTS (SELECT 1 FROM chain WHERE is_cycle) INTO v_cycle_detected;

        IF v_cycle_detected THEN
            RAISE EXCEPTION 'EVIDENCE_SUPERSESSION_CYCLE_DETECTED: Supersession chain contains a cycle.';
        END IF;
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_enforce_evidence_version_supersession ON public.evidence_versions;
CREATE TRIGGER trg_enforce_evidence_version_supersession
BEFORE INSERT OR UPDATE ON public.evidence_versions
FOR EACH ROW
EXECUTE FUNCTION public.fn_enforce_evidence_version_supersession();

-- =============================================================================
-- 4. STAGE D — Trigger: Cascade Version Lifecycle Changes to Requirement Mappings
--              & Block Mapping to Inactive / Cross-Audit Versions
-- =============================================================================

CREATE OR REPLACE FUNCTION public.fn_cascade_version_status_to_mappings()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    IF TG_OP = 'UPDATE' AND OLD.lifecycle_status = 'Active' AND NEW.lifecycle_status IN ('Superseded', 'Revoked') THEN
        UPDATE public.evidence_requirement_mappings
           SET mapping_operational_status = CASE
                   WHEN NEW.lifecycle_status = 'Superseded' THEN 'SupersededByRevision'
                   ELSE 'RevokedByRemediation'
               END,
               is_active = FALSE,
               status_reason = COALESCE(status_reason, 'Cascaded from evidence version lifecycle transition to ' || NEW.lifecycle_status)
         WHERE evidence_version_id = NEW.id
           AND (is_active = TRUE OR mapping_operational_status = 'Active');
    END IF;
    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_cascade_version_status_to_mappings ON public.evidence_versions;
CREATE TRIGGER trg_cascade_version_status_to_mappings
AFTER UPDATE ON public.evidence_versions
FOR EACH ROW
EXECUTE FUNCTION public.fn_cascade_version_status_to_mappings();

CREATE OR REPLACE FUNCTION public.fn_prevent_inactive_version_mapping()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_lifecycle VARCHAR(50);
    v_superseded_by UUID;
    v_version_audit_id UUID;
BEGIN
    SELECT lifecycle_status, superseded_by_version_id, audit_id
      INTO v_lifecycle, v_superseded_by, v_version_audit_id
      FROM public.evidence_versions
     WHERE id = NEW.evidence_version_id;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'EVIDENCE_VERSION_NOT_FOUND: Evidence version % does not exist.', NEW.evidence_version_id;
    END IF;

    IF v_version_audit_id IS NOT NULL AND v_version_audit_id <> NEW.audit_id THEN
        RAISE EXCEPTION 'EVIDENCE_SUPERSESSION_CROSS_AUDIT_FORBIDDEN: Cannot map evidence version belonging to audit % into audit %.', v_version_audit_id, NEW.audit_id;
    END IF;

    IF (NEW.is_active = TRUE OR NEW.mapping_operational_status = 'Active')
       AND (v_lifecycle <> 'Active' OR v_superseded_by IS NOT NULL) THEN
        RAISE EXCEPTION 'EVIDENCE_INACTIVE_OR_UNSCANNED_VERSION_MAPPING_FORBIDDEN: Cannot create or keep an active mapping to a non-active evidence version (lifecycle=%).', v_lifecycle;
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_prevent_inactive_version_mapping ON public.evidence_requirement_mappings;
CREATE TRIGGER trg_prevent_inactive_version_mapping
BEFORE INSERT OR UPDATE ON public.evidence_requirement_mappings
FOR EACH ROW
EXECUTE FUNCTION public.fn_prevent_inactive_version_mapping();

-- =============================================================================
-- 5. STAGE C — T04 Scope Classifications, Exemptions & Catalog Ratifications
-- =============================================================================

CREATE TABLE IF NOT EXISTS public.audit_scope_classifications (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    iso_requirement_id UUID NOT NULL REFERENCES public.iso_requirements(id) ON DELETE RESTRICT,
    requirement_code VARCHAR(50) NOT NULL,
    applicability_status VARCHAR(50) NOT NULL DEFAULT 'NotClassified',
    non_applicability_justification TEXT NULL,
    classified_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    classified_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_audit_scope_classification_req UNIQUE (audit_id, iso_requirement_id),
    CONSTRAINT uq_audit_scope_classification_code UNIQUE (audit_id, requirement_code),
    CONSTRAINT chk_audit_scope_applicability_status CHECK (
        applicability_status IN ('NotClassified', 'Applicable', 'NotApplicable')
    ),
    CONSTRAINT chk_audit_scope_non_app_justification CHECK (
        applicability_status <> 'NotApplicable'
        OR (non_applicability_justification IS NOT NULL AND length(btrim(non_applicability_justification)) > 0)
    )
);

CREATE TABLE IF NOT EXISTS public.audit_scope_exemptions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL UNIQUE REFERENCES public.audits(id) ON DELETE RESTRICT,
    decree_reference VARCHAR(200) NOT NULL,
    justification TEXT NOT NULL,
    authorized_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    authorized_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_audit_scope_exemption_decree CHECK (
        length(btrim(decree_reference)) > 0 AND upper(btrim(decree_reference)) <> 'PENDING'
    ),
    CONSTRAINT chk_audit_scope_exemption_justification CHECK (
        length(btrim(justification)) > 0
    )
);

CREATE TABLE IF NOT EXISTS public.catalog_ratifications (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    iso_standard_id UUID NOT NULL UNIQUE REFERENCES public.iso_standards(id) ON DELETE RESTRICT,
    ratification_status VARCHAR(50) NOT NULL DEFAULT 'PendingRatification',
    ratification_decree_ref VARCHAR(200) NOT NULL,
    catalog_sha256_fingerprint VARCHAR(64) NOT NULL,
    ratified_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    ratified_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_catalog_ratification_status CHECK (
        ratification_status IN ('PendingRatification', 'Ratified', 'Revoked')
    ),
    CONSTRAINT chk_catalog_ratification_decree CHECK (
        ratification_status <> 'Ratified'
        OR (length(btrim(ratification_decree_ref)) > 0 AND upper(btrim(ratification_decree_ref)) <> 'PENDING' AND length(btrim(catalog_sha256_fingerprint)) = 64)
    )
);

-- =============================================================================
-- 6. STAGE A & B — CAP Event Store & Projection Tables + Security Enforcement
-- =============================================================================

CREATE TABLE IF NOT EXISTS public.audit_finding_action_events (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    finding_id UUID NOT NULL REFERENCES public.audit_findings(id) ON DELETE RESTRICT,
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    sequence_number INT NOT NULL,
    event_type VARCHAR(100) NOT NULL,
    actor_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    occurred_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    idempotency_key VARCHAR(100) NOT NULL UNIQUE,
    payload JSONB NOT NULL DEFAULT '{}'::jsonb,
    CONSTRAINT uq_cap_event_finding_sequence UNIQUE (finding_id, sequence_number),
    CONSTRAINT chk_cap_event_sequence_positive CHECK (sequence_number >= 1),
    CONSTRAINT chk_cap_event_type CHECK (
        event_type IN (
            'ActionAssigned',
            'ActionPlanSubmitted',
            'ActionPlanRejected',
            'ActionPlanApproved',
            'VerificationEvidenceSubmitted',
            'VerificationEvidenceRejected',
            'ActionVerifiedAndClosed'
        )
    ),
    CONSTRAINT chk_cap_event_payload_object CHECK (jsonb_typeof(payload) = 'object')
);

CREATE TABLE IF NOT EXISTS public.audit_finding_action_projections (
    finding_id UUID PRIMARY KEY REFERENCES public.audit_findings(id) ON DELETE RESTRICT,
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    current_action_state VARCHAR(50) NOT NULL DEFAULT 'NotAssigned',
    assigned_to_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    latest_sequence_number INT NOT NULL DEFAULT 0,
    last_event_id UUID NULL REFERENCES public.audit_finding_action_events(id) ON DELETE RESTRICT,
    updated_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_cap_projection_state CHECK (
        current_action_state IN (
            'NotAssigned',
            'Assigned',
            'PlanSubmitted',
            'PlanRejected',
            'PlanApproved',
            'EvidenceSubmitted',
            'EvidenceRejected',
            'Closed'
        )
    ),
    CONSTRAINT chk_cap_projection_sequence_non_negative CHECK (latest_sequence_number >= 0)
);

-- =============================================================================
-- 6.1 Authoritative Shared Deterministic Advisory Lock Key Function (SHA-256)
--     Identical to C# DeterministicLockKeyProvider.DeriveInt64LockKey:
--       Bytes 0..3:  32-bit signed p_lock_namespace in big-endian byte order
--       Bytes 4..19: 16-byte RFC 4122 big-endian UUID binary representation
--       Digest:      SHA-256 (pg_catalog.sha256)
--       Output:      First 8 digest bytes interpreted as signed 64-bit big-endian BIGINT
--     CAP Finding Namespace = 268500993 (0x10010001)
-- =============================================================================
CREATE OR REPLACE FUNCTION public.fn_derive_int64_lock_key(
    p_lock_namespace INT,
    p_entity_id UUID
)
RETURNS BIGINT
LANGUAGE plpgsql
IMMUTABLE
PARALLEL SAFE
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_ns_hex TEXT;
    v_uuid_hex TEXT;
    v_input_bytes BYTEA;
    v_hash_bytes BYTEA;
BEGIN
    IF p_lock_namespace IS NULL THEN
        RAISE EXCEPTION 'LOCK_KEY_INVALID_NAMESPACE: Lock namespace cannot be NULL.';
    END IF;

    IF p_entity_id IS NULL OR p_entity_id = '00000000-0000-0000-0000-000000000000'::uuid THEN
        RAISE EXCEPTION 'LOCK_KEY_INVALID_ENTITY_ID: Lock target entity identifier cannot be NULL or Guid.Empty.';
    END IF;

    v_ns_hex := lpad(to_hex((p_lock_namespace::bigint) & 4294967295), 8, '0');
    v_uuid_hex := replace(p_entity_id::text, '-', '');
    v_input_bytes := pg_catalog.decode(v_ns_hex || v_uuid_hex, 'hex');
    v_hash_bytes := pg_catalog.sha256(v_input_bytes);

    RETURN ('x' || substr(pg_catalog.encode(v_hash_bytes, 'hex'), 1, 16))::bit(64)::bigint;
END;
$$;

-- =============================================================================
-- 6.2 Authoritative Shared CAP State-Machine Evaluator (C# / SQL Parity)
--     Identical contract to C# CapService.ValidateAndComputeTransition:
--       - Enforces exact 7-event vocabulary (rejects NULL, empty, whitespace, unknown)
--       - Enforces legal source states per event type
--       - Enforces JSON object payload and required property types/values
--       - Enforces non-null/non-empty current_assignee on ActionPlanSubmitted
--       - Uses is_rebuild to select between live error codes and CAP_CORRUPTED_HISTORICAL_EVENT
-- =============================================================================
CREATE OR REPLACE FUNCTION public.fn_validate_and_compute_cap_transition(
    p_current_state VARCHAR(50),
    p_current_assignee UUID,
    p_event_type VARCHAR(100),
    p_payload JSONB,
    p_is_rebuild BOOLEAN DEFAULT FALSE,
    OUT next_state VARCHAR(50),
    OUT next_assignee UUID
)
LANGUAGE plpgsql
IMMUTABLE
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_assigned_prop JSONB;
    v_assigned_str TEXT;
    v_assigned_uuid UUID;
    v_plan_prop JSONB;
    v_notes_prop JSONB;
    v_ev_prop JSONB;
    v_ev_str TEXT;
    v_ev_uuid UUID;
BEGIN
    IF p_event_type IS NULL OR length(btrim(p_event_type)) = 0 THEN
        IF p_is_rebuild THEN
            RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: Event type is missing or empty.';
        ELSE
            RAISE EXCEPTION 'CAP_UNKNOWN_EVENT_TYPE: Event type is missing or empty.';
        END IF;
    END IF;

    IF p_payload IS NULL OR pg_catalog.jsonb_typeof(p_payload) <> 'object' THEN
        IF p_is_rebuild THEN
            RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: Event payload must be a valid JSON object.';
        ELSE
            RAISE EXCEPTION 'CAP_INVALID_PAYLOAD: Event payload must be a valid JSON object.';
        END IF;
    END IF;

    IF p_event_type = 'ActionAssigned' THEN
        IF p_current_state <> 'NotAssigned' THEN
            RAISE EXCEPTION 'CAP_ILLEGAL_STATE_TRANSITION: Cannot execute ActionAssigned from state %. Required state: NotAssigned.', p_current_state;
        END IF;

        v_assigned_prop := p_payload->'assignedToUserId';
        IF v_assigned_prop IS NULL OR pg_catalog.jsonb_typeof(v_assigned_prop) <> 'string' THEN
            IF p_is_rebuild THEN
                RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: assignedToUserId must be a valid UUID string for ActionAssigned.';
            ELSE
                RAISE EXCEPTION 'CAP_INVALID_PAYLOAD: assignedToUserId must be a valid UUID string for ActionAssigned.';
            END IF;
        END IF;

        v_assigned_str := btrim(p_payload->>'assignedToUserId');
        BEGIN
            v_assigned_uuid := v_assigned_str::uuid;
        EXCEPTION WHEN OTHERS THEN
            v_assigned_uuid := NULL;
        END;

        IF v_assigned_uuid IS NULL OR v_assigned_uuid = '00000000-0000-0000-0000-000000000000'::uuid THEN
            IF p_is_rebuild THEN
                RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: assignedToUserId must be a non-empty UUID for ActionAssigned.';
            ELSE
                RAISE EXCEPTION 'CAP_INVALID_PAYLOAD: assignedToUserId must be a non-empty UUID for ActionAssigned.';
            END IF;
        END IF;

        next_state := 'Assigned';
        next_assignee := v_assigned_uuid;
        RETURN;

    ELSIF p_event_type = 'ActionPlanSubmitted' THEN
        IF p_current_state NOT IN ('Assigned', 'PlanRejected') THEN
            RAISE EXCEPTION 'CAP_ILLEGAL_STATE_TRANSITION: Cannot execute ActionPlanSubmitted from state %. Required state: Assigned or PlanRejected.', p_current_state;
        END IF;

        v_plan_prop := p_payload->'actionPlanDetails';
        IF v_plan_prop IS NULL
           OR pg_catalog.jsonb_typeof(v_plan_prop) <> 'string'
           OR length(btrim(p_payload->>'actionPlanDetails')) = 0 THEN
            IF p_is_rebuild THEN
                RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: actionPlanDetails is required and must be a non-whitespace string for ActionPlanSubmitted.';
            ELSE
                RAISE EXCEPTION 'CAP_INVALID_PAYLOAD: actionPlanDetails is required and must be a non-whitespace string for ActionPlanSubmitted.';
            END IF;
        END IF;

        IF p_current_assignee IS NULL OR p_current_assignee = '00000000-0000-0000-0000-000000000000'::uuid THEN
            IF p_is_rebuild THEN
                RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: Cannot execute ActionPlanSubmitted without a valid assigned user.';
            ELSE
                RAISE EXCEPTION 'CAP_ILLEGAL_STATE_TRANSITION: Cannot execute ActionPlanSubmitted without a valid assigned user.';
            END IF;
        END IF;

        next_state := 'PlanSubmitted';
        next_assignee := p_current_assignee;
        RETURN;

    ELSIF p_event_type = 'ActionPlanRejected' THEN
        IF p_current_state <> 'PlanSubmitted' THEN
            RAISE EXCEPTION 'CAP_ILLEGAL_STATE_TRANSITION: Cannot execute ActionPlanRejected from state %. Required state: PlanSubmitted.', p_current_state;
        END IF;

        v_notes_prop := p_payload->'reviewNotes';
        IF v_notes_prop IS NULL
           OR pg_catalog.jsonb_typeof(v_notes_prop) <> 'string'
           OR length(btrim(p_payload->>'reviewNotes')) = 0 THEN
            IF p_is_rebuild THEN
                RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: reviewNotes is required and must be a non-whitespace string for ActionPlanRejected.';
            ELSE
                RAISE EXCEPTION 'CAP_INVALID_PAYLOAD: reviewNotes is required and must be a non-whitespace string for ActionPlanRejected.';
            END IF;
        END IF;

        next_state := 'PlanRejected';
        next_assignee := p_current_assignee;
        RETURN;

    ELSIF p_event_type = 'ActionPlanApproved' THEN
        IF p_current_state <> 'PlanSubmitted' THEN
            RAISE EXCEPTION 'CAP_ILLEGAL_STATE_TRANSITION: Cannot execute ActionPlanApproved from state %. Required state: PlanSubmitted.', p_current_state;
        END IF;

        next_state := 'PlanApproved';
        next_assignee := p_current_assignee;
        RETURN;

    ELSIF p_event_type = 'VerificationEvidenceSubmitted' THEN
        IF p_current_state NOT IN ('PlanApproved', 'EvidenceRejected') THEN
            RAISE EXCEPTION 'CAP_ILLEGAL_STATE_TRANSITION: Cannot execute VerificationEvidenceSubmitted from state %. Required state: PlanApproved or EvidenceRejected.', p_current_state;
        END IF;

        v_ev_prop := p_payload->'evidenceVersionId';
        IF v_ev_prop IS NULL OR pg_catalog.jsonb_typeof(v_ev_prop) <> 'string' THEN
            IF p_is_rebuild THEN
                RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: evidenceVersionId must be a valid UUID string for VerificationEvidenceSubmitted.';
            ELSE
                RAISE EXCEPTION 'CAP_INVALID_PAYLOAD: evidenceVersionId must be a valid UUID string for VerificationEvidenceSubmitted.';
            END IF;
        END IF;

        v_ev_str := btrim(p_payload->>'evidenceVersionId');
        BEGIN
            v_ev_uuid := v_ev_str::uuid;
        EXCEPTION WHEN OTHERS THEN
            v_ev_uuid := NULL;
        END;

        IF v_ev_uuid IS NULL OR v_ev_uuid = '00000000-0000-0000-0000-000000000000'::uuid THEN
            IF p_is_rebuild THEN
                RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: evidenceVersionId must be a non-empty UUID for VerificationEvidenceSubmitted.';
            ELSE
                RAISE EXCEPTION 'CAP_INVALID_PAYLOAD: evidenceVersionId must be a non-empty UUID for VerificationEvidenceSubmitted.';
            END IF;
        END IF;

        next_state := 'EvidenceSubmitted';
        next_assignee := p_current_assignee;
        RETURN;

    ELSIF p_event_type = 'VerificationEvidenceRejected' THEN
        IF p_current_state <> 'EvidenceSubmitted' THEN
            RAISE EXCEPTION 'CAP_ILLEGAL_STATE_TRANSITION: Cannot execute VerificationEvidenceRejected from state %. Required state: EvidenceSubmitted.', p_current_state;
        END IF;

        v_notes_prop := p_payload->'reviewNotes';
        IF v_notes_prop IS NULL
           OR pg_catalog.jsonb_typeof(v_notes_prop) <> 'string'
           OR length(btrim(p_payload->>'reviewNotes')) = 0 THEN
            IF p_is_rebuild THEN
                RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: reviewNotes is required and must be a non-whitespace string for VerificationEvidenceRejected.';
            ELSE
                RAISE EXCEPTION 'CAP_INVALID_PAYLOAD: reviewNotes is required and must be a non-whitespace string for VerificationEvidenceRejected.';
            END IF;
        END IF;

        next_state := 'EvidenceRejected';
        next_assignee := p_current_assignee;
        RETURN;

    ELSIF p_event_type = 'ActionVerifiedAndClosed' THEN
        IF p_current_state <> 'EvidenceSubmitted' THEN
            RAISE EXCEPTION 'CAP_ILLEGAL_STATE_TRANSITION: Cannot execute ActionVerifiedAndClosed from state %. Required state: EvidenceSubmitted.', p_current_state;
        END IF;

        next_state := 'Closed';
        next_assignee := p_current_assignee;
        RETURN;

    ELSE
        IF p_is_rebuild THEN
            RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: Unknown or unsupported CAP event type %.', p_event_type;
        ELSE
            RAISE EXCEPTION 'CAP_UNKNOWN_EVENT_TYPE: Unknown or unsupported CAP event type %.', p_event_type;
        END IF;
    END IF;
END;
$$;

-- =============================================================================
-- 6.3 Authoritative Database Trigger Enforcing CAP Event Store Integrity
--     Enforces Append-Only Immutability, Finding-to-Audit Match, V1 Pilot Scope,
--     Active ROLE_QUALITY_MANAGER Actor, Contiguous Sequence Continuity,
--     Shared State-Machine Transition, Assignee Active Check, and Evidence Check.
-- =============================================================================
CREATE OR REPLACE FUNCTION public.fn_enforce_cap_event_store_integrity()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_finding_audit_id UUID;
    v_unit_code VARCHAR(50);
    v_actor_active BOOLEAN := FALSE;
    v_actor_is_qm BOOLEAN := FALSE;
    v_max_seq INT;
    v_current_state VARCHAR(50) := 'NotAssigned';
    v_current_assignee UUID := NULL;
    v_next_state VARCHAR(50);
    v_next_assignee UUID;
    v_assignee_active BOOLEAN := FALSE;
    v_ev_uuid UUID;
    v_ev_audit_id UUID;
    v_ev_lifecycle VARCHAR(50);
    v_ev_superseded_by UUID;
    v_ev_tech_status VARCHAR(50);
    v_ev_scan_status VARCHAR(50);
BEGIN
    IF TG_OP = 'UPDATE' OR TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'CAP_DIRECT_BYPASS_REJECTED: CAP event store records are append-only and immutable.';
    END IF;

    IF NEW.id IS NULL OR NEW.id = '00000000-0000-0000-0000-000000000000'::uuid THEN
        RAISE EXCEPTION 'CAP_INVALID_PAYLOAD: Event id cannot be NULL or Guid.Empty.';
    END IF;

    IF NEW.idempotency_key IS NULL OR length(btrim(NEW.idempotency_key)) = 0 OR length(btrim(NEW.idempotency_key)) > 100 THEN
        RAISE EXCEPTION 'CAP_INVALID_IDEMPOTENCY_KEY: IdempotencyKey is required and must not exceed 100 characters.';
    END IF;

    -- 1. Verify Finding belongs to Audit and lock parent AuditFinding row to serialize concurrent appends
    SELECT audit_id INTO v_finding_audit_id
      FROM public.audit_findings
     WHERE id = NEW.finding_id
       FOR UPDATE;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'CAP_FINDING_NOT_FOUND: Finding % does not exist.', NEW.finding_id;
    END IF;

    IF v_finding_audit_id <> NEW.audit_id THEN
        RAISE EXCEPTION 'CAP_FINDING_AUDIT_MISMATCH: Finding % belongs to audit %, not %.', NEW.finding_id, v_finding_audit_id, NEW.audit_id;
    END IF;

    -- 2. Enforce V1 Pilot Organizational Scope (HEALTH_CENTER only)
    SELECT ou.code INTO v_unit_code
      FROM public.audits a
      JOIN public.organizational_units ou ON ou.id = a.organizational_unit_id
     WHERE a.id = NEW.audit_id;

    IF NOT FOUND OR upper(btrim(v_unit_code)) <> 'HEALTH_CENTER' THEN
        RAISE EXCEPTION 'CAP_ORGANIZATIONAL_SCOPE_VIOLATION: V1 CAP operations are restricted exclusively to HEALTH_CENTER.';
    END IF;

    -- 3. Verify Actor User is active and holds ROLE_QUALITY_MANAGER
    SELECT u.is_active INTO v_actor_active
      FROM public.users u
     WHERE u.id = NEW.actor_user_id;

    IF NOT FOUND OR NOT COALESCE(v_actor_active, FALSE) THEN
        RAISE EXCEPTION 'CAP_INVALID_ACTOR_IDENTITY: Actor user % does not exist or is inactive.', NEW.actor_user_id;
    END IF;

    SELECT EXISTS (
        SELECT 1
          FROM public.user_role_assignments ura
         WHERE ura.user_id = NEW.actor_user_id
           AND upper(btrim(ura.role_name)) = 'ROLE_QUALITY_MANAGER'
    ) INTO v_actor_is_qm;

    IF NOT COALESCE(v_actor_is_qm, FALSE) THEN
        RAISE EXCEPTION 'CAP_UNAUTHORIZED_ACTOR: Actor user % does not hold ROLE_QUALITY_MANAGER.', NEW.actor_user_id;
    END IF;

    -- 4. Verify contiguous sequence number
    SELECT COALESCE(MAX(sequence_number), 0) INTO v_max_seq
      FROM public.audit_finding_action_events
     WHERE finding_id = NEW.finding_id;

    IF NEW.sequence_number <> v_max_seq + 1 THEN
        RAISE EXCEPTION 'CAP_SEQUENCE_GAP_OR_OUT_OF_ORDER: Expected sequence %, received %.', v_max_seq + 1, NEW.sequence_number;
    END IF;

    -- 5. Determine current state and current assignee from projection if present
    SELECT current_action_state, assigned_to_user_id
      INTO v_current_state, v_current_assignee
      FROM public.audit_finding_action_projections
     WHERE finding_id = NEW.finding_id;

    IF NOT FOUND THEN
        v_current_state := 'NotAssigned';
        v_current_assignee := NULL;
    END IF;

    -- 6. Enforce shared state machine transitions and JSONB payload rules
    SELECT t.next_state, t.next_assignee
      INTO v_next_state, v_next_assignee
      FROM public.fn_validate_and_compute_cap_transition(
          v_current_state,
          v_current_assignee,
          NEW.event_type,
          NEW.payload,
          FALSE
      ) AS t;

    -- 7. Referential & lifecycle checks matching C# SubmitEventAsync
    IF NEW.event_type = 'ActionAssigned' THEN
        SELECT u.is_active INTO v_assignee_active
          FROM public.users u
         WHERE u.id = v_next_assignee;

        IF NOT FOUND OR NOT COALESCE(v_assignee_active, FALSE) THEN
            RAISE EXCEPTION 'CAP_INVALID_PAYLOAD: Assigned user % does not exist or is inactive.', v_next_assignee;
        END IF;
    ELSIF NEW.event_type = 'VerificationEvidenceSubmitted' THEN
        v_ev_uuid := (btrim(NEW.payload->>'evidenceVersionId'))::uuid;

        SELECT audit_id, lifecycle_status, superseded_by_version_id, technical_validation_status, file_security_scan_status
          INTO v_ev_audit_id, v_ev_lifecycle, v_ev_superseded_by, v_ev_tech_status, v_ev_scan_status
          FROM public.evidence_versions
         WHERE id = v_ev_uuid;

        IF NOT FOUND
           OR v_ev_audit_id IS DISTINCT FROM NEW.audit_id
           OR v_ev_lifecycle <> 'Active'
           OR v_ev_superseded_by IS NOT NULL
           OR v_ev_tech_status NOT IN ('Passed', 'Validated')
           OR v_ev_scan_status <> 'Passed' THEN
            RAISE EXCEPTION 'CAP_INVALID_PAYLOAD: Evidence version % is invalid, inactive, superseded, unscanned, or does not belong to audit %.', v_ev_uuid, NEW.audit_id;
        END IF;
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_enforce_cap_event_store_integrity ON public.audit_finding_action_events;
CREATE TRIGGER trg_enforce_cap_event_store_integrity
BEFORE INSERT OR UPDATE OR DELETE ON public.audit_finding_action_events
FOR EACH ROW
EXECUTE FUNCTION public.fn_enforce_cap_event_store_integrity();

-- =============================================================================
-- 6.4 Authoritative Database Trigger Enforcing Complete CAP Projection Integrity
--     Reconstructs the complete expected state, assignee, sequence, and last_event_id
--     from the ordered event stream using fn_validate_and_compute_cap_transition.
-- =============================================================================
CREATE OR REPLACE FUNCTION public.fn_enforce_cap_projection_integrity()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_finding_audit_id UUID;
    v_state VARCHAR(50) := 'NotAssigned';
    v_assignee UUID := NULL;
    v_expected_seq INT := 0;
    v_last_event_id UUID := NULL;
    v_prev_ts TIMESTAMPTZ := NULL;
    rec RECORD;
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'CAP_DIRECT_BYPASS_REJECTED: CAP projection records cannot be deleted directly.';
    END IF;

    SELECT audit_id INTO v_finding_audit_id
      FROM public.audit_findings
     WHERE id = NEW.finding_id;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'CAP_FINDING_NOT_FOUND: Finding % does not exist.', NEW.finding_id;
    END IF;

    IF v_finding_audit_id <> NEW.audit_id THEN
        RAISE EXCEPTION 'CAP_FINDING_AUDIT_MISMATCH: Finding % belongs to audit %, not %.', NEW.finding_id, v_finding_audit_id, NEW.audit_id;
    END IF;

    -- Reconstruct authoritative projection state from the complete ordered event stream (1..N)
    FOR rec IN
        SELECT id, audit_id, sequence_number, event_type, actor_user_id, occurred_at_utc, idempotency_key, payload
          FROM public.audit_finding_action_events
         WHERE finding_id = NEW.finding_id
         ORDER BY sequence_number ASC
    LOOP
        v_expected_seq := v_expected_seq + 1;
        IF rec.sequence_number <> v_expected_seq THEN
            RAISE EXCEPTION 'CAP_SEQUENCE_GAP_OR_OUT_OF_ORDER: Event stream sequence gap at %, expected %.', rec.sequence_number, v_expected_seq;
        END IF;

        IF rec.id IS NULL OR rec.id = '00000000-0000-0000-0000-000000000000'::uuid
           OR rec.audit_id <> NEW.audit_id
           OR rec.actor_user_id IS NULL OR rec.actor_user_id = '00000000-0000-0000-0000-000000000000'::uuid
           OR rec.idempotency_key IS NULL OR length(btrim(rec.idempotency_key)) = 0 THEN
            RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: Corrupted event metadata at sequence %.', rec.sequence_number;
        END IF;

        IF v_prev_ts IS NOT NULL AND rec.occurred_at_utc < v_prev_ts THEN
            RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: Non-monotonic timestamp at sequence %.', rec.sequence_number;
        END IF;
        v_prev_ts := rec.occurred_at_utc;

        SELECT t.next_state, t.next_assignee
          INTO v_state, v_assignee
          FROM public.fn_validate_and_compute_cap_transition(
              v_state,
              v_assignee,
              rec.event_type,
              rec.payload,
              TRUE
          ) AS t;

        v_last_event_id := rec.id;
    END LOOP;

    IF NEW.latest_sequence_number = 0 THEN
        IF v_expected_seq <> 0
           OR NEW.current_action_state <> 'NotAssigned'
           OR NEW.last_event_id IS NOT NULL
           OR NEW.assigned_to_user_id IS NOT NULL THEN
            RAISE EXCEPTION 'CAP_DIRECT_BYPASS_REJECTED: Zero-sequence projection state is inconsistent with the authoritative event stream.';
        END IF;
        RETURN NEW;
    END IF;

    IF NEW.latest_sequence_number <> v_expected_seq THEN
        RAISE EXCEPTION 'CAP_DIRECT_BYPASS_REJECTED: Projection sequence (%) does not match authoritative event store sequence (%).', NEW.latest_sequence_number, v_expected_seq;
    END IF;

    IF NEW.last_event_id IS DISTINCT FROM v_last_event_id THEN
        RAISE EXCEPTION 'CAP_DIRECT_BYPASS_REJECTED: Projection last_event_id (%) does not match authoritative event id (%) at sequence %.', NEW.last_event_id, v_last_event_id, v_expected_seq;
    END IF;

    IF NEW.current_action_state <> v_state THEN
        RAISE EXCEPTION 'CAP_DIRECT_BYPASS_REJECTED: Projection state (%) does not match authoritative reconstructed state (%).', NEW.current_action_state, v_state;
    END IF;

    IF NEW.assigned_to_user_id IS DISTINCT FROM v_assignee THEN
        RAISE EXCEPTION 'CAP_DIRECT_BYPASS_REJECTED: Projection assigned_to_user_id (%) does not match authoritative reconstructed assignee (%).', NEW.assigned_to_user_id, v_assignee;
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_enforce_cap_projection_integrity ON public.audit_finding_action_projections;
CREATE TRIGGER trg_enforce_cap_projection_integrity
BEFORE INSERT OR UPDATE OR DELETE ON public.audit_finding_action_projections
FOR EACH ROW
EXECUTE FUNCTION public.fn_enforce_cap_projection_integrity();

-- =============================================================================
-- 7. STAGE A & B — Controlled SECURITY DEFINER Stored Functions & Privilege Boundary
-- =============================================================================

CREATE OR REPLACE FUNCTION public.fn_submit_cap_event(
    p_finding_id UUID,
    p_audit_id UUID,
    p_event_type VARCHAR(100),
    p_actor_user_id UUID,
    p_idempotency_key VARCHAR(100),
    p_payload JSONB
)
RETURNS UUID
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_lock_key BIGINT;
    v_existing_id UUID;
    v_existing_finding_id UUID;
    v_existing_audit_id UUID;
    v_existing_event_type VARCHAR(100);
    v_existing_actor_id UUID;
    v_existing_payload JSONB;
    v_current_state VARCHAR(50) := 'NotAssigned';
    v_current_assignee UUID := NULL;
    v_latest_seq INT := 0;
    v_event_count INT := 0;
    v_next_seq INT;
    v_new_event_id UUID := gen_random_uuid();
    v_next_state VARCHAR(50);
    v_next_assignee UUID;
BEGIN
    IF p_finding_id IS NULL OR p_finding_id = '00000000-0000-0000-0000-000000000000'::uuid
       OR p_audit_id IS NULL OR p_audit_id = '00000000-0000-0000-0000-000000000000'::uuid THEN
        RAISE EXCEPTION 'CAP_INVALID_PAYLOAD: FindingId and AuditId are required.';
    END IF;

    IF p_actor_user_id IS NULL OR p_actor_user_id = '00000000-0000-0000-0000-000000000000'::uuid THEN
        RAISE EXCEPTION 'CAP_INVALID_ACTOR_IDENTITY: Authenticated ActorUserId is required.';
    END IF;

    IF p_idempotency_key IS NULL OR length(btrim(p_idempotency_key)) = 0 OR length(btrim(p_idempotency_key)) > 100 THEN
        RAISE EXCEPTION 'CAP_INVALID_IDEMPOTENCY_KEY: IdempotencyKey is required and must not exceed 100 characters.';
    END IF;

    -- Acquire deterministic transaction-scoped advisory lock per finding_id using shared SHA-256 algorithm (NamespaceCapFinding = 268500993 / 0x10010001)
    v_lock_key := public.fn_derive_int64_lock_key(268500993, p_finding_id);
    PERFORM pg_catalog.pg_advisory_xact_lock(v_lock_key);

    -- Check idempotent replay
    SELECT id, finding_id, audit_id, event_type, actor_user_id, payload
      INTO v_existing_id, v_existing_finding_id, v_existing_audit_id, v_existing_event_type, v_existing_actor_id, v_existing_payload
      FROM public.audit_finding_action_events
     WHERE idempotency_key = btrim(p_idempotency_key);

    IF FOUND THEN
        IF v_existing_finding_id = p_finding_id
           AND v_existing_audit_id = p_audit_id
           AND v_existing_event_type = p_event_type
           AND v_existing_actor_id = p_actor_user_id
           AND v_existing_payload = COALESCE(p_payload, '{}'::jsonb) THEN
            RETURN v_existing_id;
        END IF;

        RAISE EXCEPTION 'CAP_IDEMPOTENCY_CONFLICT: IdempotencyKey % already used with different parameters.', p_idempotency_key;
    END IF;

    SELECT COUNT(*) INTO v_event_count
      FROM public.audit_finding_action_events
     WHERE finding_id = p_finding_id;

    SELECT current_action_state, assigned_to_user_id, latest_sequence_number
      INTO v_current_state, v_current_assignee, v_latest_seq
      FROM public.audit_finding_action_projections
     WHERE finding_id = p_finding_id;

    IF NOT FOUND THEN
        v_current_state := 'NotAssigned';
        v_current_assignee := NULL;
        v_latest_seq := 0;
    END IF;

    IF v_event_count <> v_latest_seq THEN
        RAISE EXCEPTION 'CAP_DIRECT_BYPASS_REJECTED: Projection out of sync with Event Store (events=%, projection=%). Rebuild projection first.', v_event_count, v_latest_seq;
    END IF;

    SELECT t.next_state, t.next_assignee
      INTO v_next_state, v_next_assignee
      FROM public.fn_validate_and_compute_cap_transition(
          v_current_state,
          v_current_assignee,
          p_event_type,
          COALESCE(p_payload, '{}'::jsonb),
          FALSE
      ) AS t;

    v_next_seq := v_latest_seq + 1;

    INSERT INTO public.audit_finding_action_events (
        id, finding_id, audit_id, sequence_number, event_type, actor_user_id, occurred_at_utc, idempotency_key, payload
    ) VALUES (
        v_new_event_id, p_finding_id, p_audit_id, v_next_seq, p_event_type, p_actor_user_id, NOW(), btrim(p_idempotency_key), COALESCE(p_payload, '{}'::jsonb)
    );

    INSERT INTO public.audit_finding_action_projections (
        finding_id, audit_id, current_action_state, assigned_to_user_id, latest_sequence_number, last_event_id, updated_at_utc
    ) VALUES (
        p_finding_id, p_audit_id, v_next_state, v_next_assignee, v_next_seq, v_new_event_id, NOW()
    )
    ON CONFLICT (finding_id) DO UPDATE
       SET current_action_state = EXCLUDED.current_action_state,
           assigned_to_user_id = EXCLUDED.assigned_to_user_id,
           latest_sequence_number = EXCLUDED.latest_sequence_number,
           last_event_id = EXCLUDED.last_event_id,
           updated_at_utc = EXCLUDED.updated_at_utc;

    IF v_next_state = 'Closed' THEN
        UPDATE public.audit_findings
           SET status = 'Closed',
               closed_by_user_id = p_actor_user_id,
               closed_at_utc = NOW()
         WHERE id = p_finding_id;
    END IF;

    RETURN v_new_event_id;
END;
$$;

CREATE OR REPLACE FUNCTION public.fn_rebuild_finding_action_projection(
    p_finding_id UUID,
    p_audit_id UUID
)
RETURNS VOID
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_lock_key BIGINT;
    v_finding_audit_id UUID;
    v_unit_code VARCHAR(50);
    v_state VARCHAR(50) := 'NotAssigned';
    v_assignee UUID := NULL;
    v_latest_seq INT := 0;
    v_last_event_id UUID := NULL;
    v_expected_seq INT := 0;
    v_prev_ts TIMESTAMPTZ := NULL;
    rec RECORD;
BEGIN
    IF p_finding_id IS NULL OR p_finding_id = '00000000-0000-0000-0000-000000000000'::uuid
       OR p_audit_id IS NULL OR p_audit_id = '00000000-0000-0000-0000-000000000000'::uuid THEN
        RAISE EXCEPTION 'CAP_INVALID_PAYLOAD: FindingId and AuditId are required.';
    END IF;

    -- Acquire deterministic transaction-scoped advisory lock per finding_id using shared SHA-256 algorithm (NamespaceCapFinding = 268500993 / 0x10010001)
    v_lock_key := public.fn_derive_int64_lock_key(268500993, p_finding_id);
    PERFORM pg_catalog.pg_advisory_xact_lock(v_lock_key);

    SELECT audit_id INTO v_finding_audit_id
      FROM public.audit_findings
     WHERE id = p_finding_id
       FOR UPDATE;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'CAP_FINDING_NOT_FOUND: Finding % does not exist.', p_finding_id;
    END IF;

    IF v_finding_audit_id <> p_audit_id THEN
        RAISE EXCEPTION 'CAP_FINDING_AUDIT_MISMATCH: Finding % belongs to audit %, not %.', p_finding_id, v_finding_audit_id, p_audit_id;
    END IF;

    SELECT ou.code INTO v_unit_code
      FROM public.audits a
      JOIN public.organizational_units ou ON ou.id = a.organizational_unit_id
     WHERE a.id = p_audit_id;

    IF NOT FOUND OR upper(btrim(v_unit_code)) <> 'HEALTH_CENTER' THEN
        RAISE EXCEPTION 'CAP_ORGANIZATIONAL_SCOPE_VIOLATION: V1 CAP operations are restricted exclusively to HEALTH_CENTER.';
    END IF;

    FOR rec IN
        SELECT id, audit_id, sequence_number, event_type, actor_user_id, occurred_at_utc, idempotency_key, payload
          FROM public.audit_finding_action_events
         WHERE finding_id = p_finding_id
         ORDER BY sequence_number ASC
    LOOP
        v_expected_seq := v_expected_seq + 1;
        IF rec.sequence_number <> v_expected_seq THEN
            RAISE EXCEPTION 'CAP_SEQUENCE_GAP_OR_OUT_OF_ORDER: Expected sequence %, found %.', v_expected_seq, rec.sequence_number;
        END IF;

        IF rec.id IS NULL OR rec.id = '00000000-0000-0000-0000-000000000000'::uuid
           OR rec.audit_id <> p_audit_id
           OR rec.actor_user_id IS NULL OR rec.actor_user_id = '00000000-0000-0000-0000-000000000000'::uuid THEN
            RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: Corrupted identity fields at sequence %.', rec.sequence_number;
        END IF;

        IF rec.idempotency_key IS NULL OR length(btrim(rec.idempotency_key)) = 0 THEN
            RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: Missing idempotency_key at sequence %.', rec.sequence_number;
        END IF;

        IF v_prev_ts IS NOT NULL AND rec.occurred_at_utc < v_prev_ts THEN
            RAISE EXCEPTION 'CAP_CORRUPTED_HISTORICAL_EVENT: Non-monotonic timestamp at sequence %.', rec.sequence_number;
        END IF;
        v_prev_ts := rec.occurred_at_utc;

        SELECT t.next_state, t.next_assignee
          INTO v_state, v_assignee
          FROM public.fn_validate_and_compute_cap_transition(
              v_state,
              v_assignee,
              rec.event_type,
              rec.payload,
              TRUE
          ) AS t;

        v_latest_seq := rec.sequence_number;
        v_last_event_id := rec.id;
    END LOOP;

    INSERT INTO public.audit_finding_action_projections (
        finding_id, audit_id, current_action_state, assigned_to_user_id, latest_sequence_number, last_event_id, updated_at_utc
    ) VALUES (
        p_finding_id, p_audit_id, v_state, v_assignee, v_latest_seq, v_last_event_id, NOW()
    )
    ON CONFLICT (finding_id) DO UPDATE
       SET audit_id = EXCLUDED.audit_id,
           current_action_state = EXCLUDED.current_action_state,
           assigned_to_user_id = EXCLUDED.assigned_to_user_id,
           latest_sequence_number = EXCLUDED.latest_sequence_number,
           last_event_id = EXCLUDED.last_event_id,
           updated_at_utc = EXCLUDED.updated_at_utc;
END;
$$;

-- Hardened Schema, Table & Function Privilege Boundaries
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
REVOKE ALL ON TABLE public.audit_finding_action_events FROM PUBLIC;
REVOKE ALL ON TABLE public.audit_finding_action_projections FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_derive_int64_lock_key(INT, UUID) FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_validate_and_compute_cap_transition(VARCHAR, UUID, VARCHAR, JSONB, BOOLEAN) FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_enforce_cap_event_store_integrity() FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_enforce_cap_projection_integrity() FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_submit_cap_event(UUID, UUID, VARCHAR, UUID, VARCHAR, JSONB) FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_rebuild_finding_action_projection(UUID, UUID) FROM PUBLIC;

DO $$
DECLARE
    v_role TEXT;
    v_custom_role TEXT;
    v_roles TEXT[] := ARRAY['zu_iso_user', 'zu_iso_test_user'];
BEGIN
    v_custom_role := NULLIF(btrim(current_setting('zu.runtime_app_role', true)), '');
    IF v_custom_role IS NOT NULL AND NOT (v_custom_role = ANY(v_roles)) THEN
        IF NOT EXISTS (
            SELECT 1 FROM pg_catalog.pg_roles
            WHERE rolname = v_custom_role
              AND rolcanlogin IS TRUE
              AND rolsuper IS FALSE
        ) THEN
            RAISE EXCEPTION 'CAP_INVALID_RUNTIME_ROLE: Custom runtime role "%" must exist, allow LOGIN, and not be SUPERUSER.', v_custom_role;
        END IF;

        IF v_custom_role = 'zu_iso_scanner_service'
           OR (
               EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'zu_iso_scanner_service')
               AND (
                   pg_has_role(v_custom_role, 'zu_iso_scanner_service', 'MEMBER')
                   OR pg_has_role(v_custom_role, 'zu_iso_scanner_service', 'USAGE')
                   OR pg_has_role(v_custom_role, 'zu_iso_scanner_service', 'SET')
               )
           ) THEN
            RAISE EXCEPTION 'CAP_ROLE_SEPARATION_VIOLATION: Custom runtime role "%" must remain strictly separated from zu_iso_scanner_service.', v_custom_role;
        END IF;

        v_roles := array_append(v_roles, v_custom_role);
    END IF;

    FOREACH v_role IN ARRAY v_roles
    LOOP
        IF EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = v_role) THEN
            -- Event store is strictly append-only (SELECT, INSERT only; UPDATE, DELETE, TRUNCATE revoked)
            EXECUTE format('REVOKE UPDATE, DELETE, TRUNCATE ON TABLE public.audit_finding_action_events FROM %I', v_role);
            EXECUTE format('GRANT SELECT, INSERT ON TABLE public.audit_finding_action_events TO %I', v_role);

            -- Projection table allows controlled upsert (SELECT, INSERT, UPDATE only; DELETE, TRUNCATE revoked)
            EXECUTE format('REVOKE DELETE, TRUNCATE ON TABLE public.audit_finding_action_projections FROM %I', v_role);
            EXECUTE format('GRANT SELECT, INSERT, UPDATE ON TABLE public.audit_finding_action_projections TO %I', v_role);

            -- Deterministic lock helper & state validator functions
            EXECUTE format('GRANT EXECUTE ON FUNCTION public.fn_derive_int64_lock_key(INT, UUID) TO %I', v_role);
            EXECUTE format('GRANT EXECUTE ON FUNCTION public.fn_validate_and_compute_cap_transition(VARCHAR, UUID, VARCHAR, JSONB, BOOLEAN) TO %I', v_role);

            -- Controlled SECURITY DEFINER functions granted to verified application roles
            EXECUTE format('GRANT EXECUTE ON FUNCTION public.fn_submit_cap_event(UUID, UUID, VARCHAR, UUID, VARCHAR, JSONB) TO %I', v_role);
            EXECUTE format('GRANT EXECUTE ON FUNCTION public.fn_rebuild_finding_action_projection(UUID, UUID) TO %I', v_role);
        END IF;
    END LOOP;
END $$;

COMMIT;

