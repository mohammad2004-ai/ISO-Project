-- =============================================================================
-- ZU-ISO-System — Phase 2B Addendum Migration
-- Scope:
--   Quality Manager Governance & Lifecycle Management for Health Center Representative
--   (ROLE_HEALTH_CENTER_REP bound strictly to HEALTH_CENTER):
--     1. public.health_center_rep_assignments (preserved lifecycle & history ledger)
--     2. Single-active ROLE_HEALTH_CENTER_REP partial unique indexes
--     3. Strict HEALTH_CENTER unit binding & history immutability triggers
--     4. Backfill any pre-existing active ROLE_HEALTH_CENTER_REP assignment
--     5. Least-privilege runtime grants (no DELETE)
-- =============================================================================

BEGIN;

-- -----------------------------------------------------------------------------
-- 1. Health Center Representative Assignments & Preserved History Ledger
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.health_center_rep_assignments (
    id UUID PRIMARY KEY,
    organizational_unit_id UUID NOT NULL REFERENCES public.organizational_units(id) ON DELETE RESTRICT,
    unit_code VARCHAR(50) NOT NULL DEFAULT 'HEALTH_CENTER'
        CHECK (unit_code = 'HEALTH_CENTER'),
    user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    previous_rep_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    assigned_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    revoked_by_user_id UUID NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    user_role_assignment_id UUID NULL REFERENCES public.user_role_assignments(id) ON DELETE RESTRICT,
    assignment_status VARCHAR(20) NOT NULL DEFAULT 'Active'
        CHECK (assignment_status IN ('Active', 'Revoked', 'Replaced')),
    reason TEXT NOT NULL
        CHECK (char_length(btrim(reason)) >= 5),
    termination_reason TEXT NULL,
    effective_from_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    effective_to_utc TIMESTAMPTZ NULL,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_hc_rep_assignments_status_dates CHECK (
        (assignment_status = 'Active' AND effective_to_utc IS NULL AND revoked_by_user_id IS NULL)
        OR (
            assignment_status IN ('Revoked', 'Replaced')
            AND effective_to_utc IS NOT NULL
            AND revoked_by_user_id IS NOT NULL
            AND char_length(btrim(COALESCE(termination_reason, ''))) >= 5
        )
    ),
    CONSTRAINT chk_hc_rep_assignments_previous_distinct CHECK (
        previous_rep_user_id IS NULL OR previous_rep_user_id <> user_id
    )
);

DROP INDEX IF EXISTS public.uq_hc_rep_assignments_single_active;
CREATE UNIQUE INDEX uq_hc_rep_assignments_single_active
    ON public.health_center_rep_assignments (unit_code)
    WHERE assignment_status = 'Active' AND effective_to_utc IS NULL;

CREATE INDEX IF NOT EXISTS idx_hc_rep_assignments_user_id
    ON public.health_center_rep_assignments (user_id, effective_from_utc DESC);

CREATE INDEX IF NOT EXISTS idx_hc_rep_assignments_history
    ON public.health_center_rep_assignments (organizational_unit_id, effective_from_utc DESC, created_at_utc DESC);

-- -----------------------------------------------------------------------------
-- 2. Single-Active ROLE_HEALTH_CENTER_REP Enforcement on user_role_assignments
-- -----------------------------------------------------------------------------
DO $$
DECLARE
    v_active_hc_rep_count BIGINT;
BEGIN
    SELECT COUNT(*)
    INTO v_active_hc_rep_count
    FROM public.user_role_assignments
    WHERE role_name = 'ROLE_HEALTH_CENTER_REP'
      AND revoked_at_utc IS NULL;

    IF COALESCE(v_active_hc_rep_count, 0) > 1 THEN
        RAISE EXCEPTION 'P2B_ADDENDUM_DUPLICATE_ACTIVE_HC_REP: Found % active ROLE_HEALTH_CENTER_REP rows in user_role_assignments; at most 1 active representative is permitted.',
            v_active_hc_rep_count
            USING ERRCODE = '23505';
    END IF;
END $$;

DROP INDEX IF EXISTS public.uq_user_role_assignments_single_active_hc_rep;
CREATE UNIQUE INDEX uq_user_role_assignments_single_active_hc_rep
    ON public.user_role_assignments (role_name)
    WHERE role_name = 'ROLE_HEALTH_CENTER_REP' AND revoked_at_utc IS NULL;

-- -----------------------------------------------------------------------------
-- 3. Trigger: Enforce Strict HEALTH_CENTER Binding & History Preservation on Role
-- -----------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.fn_p2b_addendum_enforce_hc_rep_role_unit()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_hc_unit_id UUID;
    v_user_active BOOLEAN;
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF OLD.role_name = 'ROLE_HEALTH_CENTER_REP' THEN
            RAISE EXCEPTION 'P2B_ADDENDUM_HC_REP_ROLE_HISTORY_IMMUTABLE: Deletion of ROLE_HEALTH_CENTER_REP assignment history is prohibited; revoke with revoked_at_utc instead.'
                USING ERRCODE = '23514';
        END IF;
        RETURN OLD;
    END IF;

    IF NEW.role_name = 'ROLE_HEALTH_CENTER_REP' THEN
        SELECT id
        INTO v_hc_unit_id
        FROM public.organizational_units
        WHERE code = 'HEALTH_CENTER'
        LIMIT 1;

        IF v_hc_unit_id IS NULL THEN
            RAISE EXCEPTION 'P2B_ADDENDUM_HEALTH_CENTER_UNIT_REQUIRED: HEALTH_CENTER organizational unit is missing.'
                USING ERRCODE = '23514';
        END IF;

        IF NEW.organizational_unit_id IS DISTINCT FROM v_hc_unit_id THEN
            RAISE EXCEPTION 'P2B_ADDENDUM_HC_REP_UNIT_MUST_BE_HEALTH_CENTER: ROLE_HEALTH_CENTER_REP must be bound strictly to HEALTH_CENTER (expected unit %, got %).',
                v_hc_unit_id, NEW.organizational_unit_id
                USING ERRCODE = '23514';
        END IF;

        IF NEW.revoked_at_utc IS NULL THEN
            SELECT is_active INTO v_user_active
            FROM public.users
            WHERE id = NEW.user_id;

            IF v_user_active IS DISTINCT FROM TRUE THEN
                RAISE EXCEPTION 'P2B_ADDENDUM_HC_REP_USER_INACTIVE: Active ROLE_HEALTH_CENTER_REP assignment requires an active user.'
                    USING ERRCODE = '23514';
            END IF;
        END IF;

        IF TG_OP = 'UPDATE' THEN
            IF OLD.revoked_at_utc IS NOT NULL AND NEW.revoked_at_utc IS NULL THEN
                RAISE EXCEPTION 'P2B_ADDENDUM_HC_REP_REVOKED_IMMUTABLE: Revoked ROLE_HEALTH_CENTER_REP rows cannot be reactivated; create a new assignment row.'
                    USING ERRCODE = '23514';
            END IF;

            IF OLD.user_id IS DISTINCT FROM NEW.user_id
                OR OLD.role_name IS DISTINCT FROM NEW.role_name
                OR OLD.organizational_unit_id IS DISTINCT FROM NEW.organizational_unit_id THEN
                RAISE EXCEPTION 'P2B_ADDENDUM_HC_REP_IDENTITY_IMMUTABLE: Cannot mutate user, role, or unit on an existing ROLE_HEALTH_CENTER_REP assignment.'
                    USING ERRCODE = '23514';
            END IF;
        END IF;
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_p2b_addendum_enforce_hc_rep_role_unit ON public.user_role_assignments;
CREATE TRIGGER trg_p2b_addendum_enforce_hc_rep_role_unit
    BEFORE INSERT OR UPDATE OR DELETE ON public.user_role_assignments
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_p2b_addendum_enforce_hc_rep_role_unit();

-- -----------------------------------------------------------------------------
-- 4. Trigger: Enforce Immutable Ledger & Valid Transitions on History Table
-- -----------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.fn_p2b_addendum_enforce_hc_rep_history()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    v_hc_unit_id UUID;
    v_user_active BOOLEAN;
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'P2B_ADDENDUM_HC_REP_HISTORY_IMMUTABLE: Deletion of Health Center representative assignment history is prohibited.'
            USING ERRCODE = '23514';
    END IF;

    SELECT id
    INTO v_hc_unit_id
    FROM public.organizational_units
    WHERE code = 'HEALTH_CENTER'
    LIMIT 1;

    IF v_hc_unit_id IS NULL THEN
        RAISE EXCEPTION 'P2B_ADDENDUM_HEALTH_CENTER_UNIT_REQUIRED: HEALTH_CENTER organizational unit is missing.'
            USING ERRCODE = '23514';
    END IF;

    IF NEW.organizational_unit_id IS DISTINCT FROM v_hc_unit_id OR NEW.unit_code IS DISTINCT FROM 'HEALTH_CENTER' THEN
        RAISE EXCEPTION 'P2B_ADDENDUM_HC_REP_UNIT_MUST_BE_HEALTH_CENTER: Health Center representative assignment must bind strictly to HEALTH_CENTER.'
            USING ERRCODE = '23514';
    END IF;

    IF TG_OP = 'INSERT' THEN
        IF NEW.assignment_status = 'Active' THEN
            SELECT is_active INTO v_user_active
            FROM public.users
            WHERE id = NEW.user_id;

            IF v_user_active IS DISTINCT FROM TRUE THEN
                RAISE EXCEPTION 'P2B_ADDENDUM_HC_REP_USER_INACTIVE: Assigned Health Center representative must be an active user.'
                    USING ERRCODE = '23514';
            END IF;
        END IF;

        RETURN NEW;
    END IF;

    -- UPDATE path
    IF OLD.assignment_status <> 'Active' THEN
        RAISE EXCEPTION 'P2B_ADDENDUM_HC_REP_TERMINATED_IMMUTABLE: Completed Health Center representative history records (%) are immutable.',
            OLD.assignment_status
            USING ERRCODE = '23514';
    END IF;

    IF NEW.assignment_status NOT IN ('Revoked', 'Replaced') THEN
        RAISE EXCEPTION 'P2B_ADDENDUM_HC_REP_INVALID_TRANSITION: Active assignment can only transition to Revoked or Replaced.'
            USING ERRCODE = '23514';
    END IF;

    IF NEW.id IS DISTINCT FROM OLD.id
        OR NEW.organizational_unit_id IS DISTINCT FROM OLD.organizational_unit_id
        OR NEW.unit_code IS DISTINCT FROM OLD.unit_code
        OR NEW.user_id IS DISTINCT FROM OLD.user_id
        OR NEW.previous_rep_user_id IS DISTINCT FROM OLD.previous_rep_user_id
        OR NEW.assigned_by_user_id IS DISTINCT FROM OLD.assigned_by_user_id
        OR NEW.user_role_assignment_id IS DISTINCT FROM OLD.user_role_assignment_id
        OR NEW.reason IS DISTINCT FROM OLD.reason
        OR NEW.effective_from_utc IS DISTINCT FROM OLD.effective_from_utc
        OR NEW.created_at_utc IS DISTINCT FROM OLD.created_at_utc THEN
        RAISE EXCEPTION 'P2B_ADDENDUM_HC_REP_HISTORY_IMMUTABLE: Historical assignment fields cannot be altered during termination.'
            USING ERRCODE = '23514';
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_p2b_addendum_enforce_hc_rep_history ON public.health_center_rep_assignments;
CREATE TRIGGER trg_p2b_addendum_enforce_hc_rep_history
    BEFORE INSERT OR UPDATE OR DELETE ON public.health_center_rep_assignments
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_p2b_addendum_enforce_hc_rep_history();

-- -----------------------------------------------------------------------------
-- 5. Least-Privilege Privilege Isolation
-- -----------------------------------------------------------------------------
REVOKE ALL ON FUNCTION public.fn_p2b_addendum_enforce_hc_rep_role_unit() FROM PUBLIC;
REVOKE ALL ON FUNCTION public.fn_p2b_addendum_enforce_hc_rep_history() FROM PUBLIC;

DO $$
DECLARE
    v_role TEXT;
BEGIN
    FOREACH v_role IN ARRAY ARRAY['zu_iso_user', 'zu_iso_test_user']
    LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_role) THEN
            EXECUTE 'REVOKE ALL ON TABLE public.health_center_rep_assignments FROM ' || quote_ident(v_role);
            EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.health_center_rep_assignments TO ' || quote_ident(v_role);
        END IF;
    END LOOP;

    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_scanner_service') THEN
        REVOKE ALL ON TABLE public.health_center_rep_assignments FROM zu_iso_scanner_service;
    END IF;
END $$;

COMMIT;

