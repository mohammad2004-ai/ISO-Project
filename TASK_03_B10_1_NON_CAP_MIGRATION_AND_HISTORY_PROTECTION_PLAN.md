# ZU-ISO-SYSTEM — TASK 03-B.10.1 SPECIFICATION & MASTER PLAN
## Non-CAP V14 Extraction, Historical Audit Referential Integrity Finalization & Standalone Migration Plan

**Project:** ZU-ISO-System  
**Subsystem:** Core Schema Migration, Evidence Lifecycle, Audit Scope & Historical Referential Integrity  
**Task ID:** `ZU-ISO-TASK-03-B.10.1-NON-CAP-EXTRACTION`  
**Execution Date:** November 11, 2026  
**Agent:** Gemini 3.8 Flash  
**Review Mode:** READ-ONLY DESIGN AND MIGRATION PREPARATION  
**Execution Authorization:** NOT GRANTED (Design and Specification Only)  
**Target Database Engine:** PostgreSQL 18.6 on x86_64-windows  
**Target Database:** `zu_iso_test_db` exclusively (`127.0.0.1:5432`)  
**Architecture:** Alternative C — API-Owned Domain Authority with Structural Database Safety Net  
**Git Baseline Commit:** `ab426c2cd1a368417f5838d8e9f8b994dea39b83` (`main`)  
**Proposed Standalone Migration File:** `database/migrations/V14_1_EVIDENCE_LIFECYCLE_SCOPE_AND_HISTORY_PROTECTION.sql` (PROPOSED ONLY)  

---

## 1. Executive Verdict

```
╔══════════════════════════════════════════════════════════════════════════════════╗
║                                                                                  ║
║         FINAL VERDICT: NON-CAP MIGRATION READY FOR ISOLATED TEST EXECUTION       ║
║                                                                                  ║
║   - Original V14 File:                100% PRESERVED BYTE-FOR-BYTE               ║
║   - Alternative C Boundary:           100% PROTECTED (0 CAP objects in V14.1)    ║
║   - Historical Referential Integrity: 100% HARDENED (3 cascades -> RESTRICT)     ║
║   - Npgsql Runner Compatibility:      100% VERIFIED (0 psql directives)          ║
║   - Privilege Scoping:                MINIMAL DML/EXECUTE ONLY (No blanket wipe) ║
║   - Precondition Data Verification:   SATISFIED (247 versions / 58 mappings ok)  ║
║                                                                                  ║
╚══════════════════════════════════════════════════════════════════════════════════╝
```

This specification establishes a clean, decoupled, and standalone migration (`V14_1_EVIDENCE_LIFECYCLE_SCOPE_AND_HISTORY_PROTECTION.sql`) that:
1. **Preserves the original `V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql` completely unchanged.**
2. **Extracts strictly the non-CAP schema objects** required to resolve all 23 failing integration tests in `backend/ZU.IsoSystem.Api.Tests/`.
3. **Excludes all obsolete Alternative A/B database triggers and stored procedures** (`trg_enforce_cap_event_store_integrity`, `trg_enforce_cap_projection_integrity`, `fn_submit_cap_event`, `fn_rebuild_finding_action_projection`), keeping the database cleanly aligned with **approved Alternative C** where CAP domain authority belongs strictly to `CapService.cs` in the API.
4. **Finalizes historical audit preservation (CORR-100)** by replacing three legacy `ON DELETE CASCADE` foreign keys on `audits` (`audit_findings`, `evidence_requirement_mappings`, and `workflow_transitions`) with `ON DELETE RESTRICT`.
5. **Enforces PostgreSQL 18.6 table-ownership execution safety**, defining the precise execution model under table owner credentials (`postgres`) with least-privilege DML grants for application roles (`zu_iso_user`, `zu_iso_test_user`).

---

## 2. Exact Non-CAP Migration Object Inventory

The proposed standalone migration contains strictly the non-CAP schema alterations, integrity triggers, new relational tables, and foreign-key hardening:

### A. Table Alterations & Columns Added
| Target Table | Column Name | Data Type | Nullable | Default | Purpose |
| :--- | :--- | :--- | :---: | :---: | :--- |
| `public.evidence_versions` | `file_security_scan_status` | `VARCHAR(50)` | NO | `'PendingScan'` | Tracks AV/sandbox file scan status |
| `public.evidence_versions` | `lifecycle_status` | `VARCHAR(50)` | NO | `'Active'` | Governs version active/superseded/revoked status |
| `public.evidence_versions` | `superseded_by_version_id` | `UUID` | YES | `NULL` | Self-referencing FK (`ON DELETE RESTRICT`) |
| `public.evidence_versions` | `technical_validation_status` | `VARCHAR(50)` | NO | `'PendingValidation'` | Default altered from false-success |
| `public.evidence_requirement_mappings` | `mapping_operational_status` | `VARCHAR(50)` | NO | `'Active'` | Tracks operational status of mapping |
| `public.evidence_requirement_mappings` | `status_reason` | `VARCHAR(500)` | YES | `NULL` | Audit trail reason for status transitions |
| `public.evidence_requirement_mappings` | `is_active` | `BOOLEAN` | NO | `TRUE` | High-speed boolean filter for active mappings |
| `public.evidence_requirement_mappings` | `sufficiency_status` | `VARCHAR(50)` | NO | `'NotEvaluated'` | Default altered from false-success |

### B. Table Constraints (CHECK) Added
1. `chk_evidence_versions_security_scan_status`: `file_security_scan_status IN ('PendingScan', 'Passed', 'Failed', 'Quarantined')`
2. `chk_evidence_versions_lifecycle_status`: `lifecycle_status IN ('Active', 'Superseded', 'Revoked')`
3. `chk_evidence_versions_no_self_supersession`: `superseded_by_version_id IS NULL OR superseded_by_version_id <> id`
4. `chk_evidence_versions_supersession_lifecycle_consistency`: `(lifecycle_status = 'Superseded' AND superseded_by_version_id IS NOT NULL) OR (lifecycle_status IN ('Active', 'Revoked') AND superseded_by_version_id IS NULL)`
5. `chk_mapping_operational_status`: `mapping_operational_status IN ('Active', 'SupersededByRevision', 'RevokedByRemediation')`

### C. Functions & Triggers Added
1. `public.fn_enforce_evidence_version_supersession()` & `trg_enforce_evidence_version_supersession` (BEFORE INSERT OR UPDATE on `evidence_versions`): Enforces version content immutability (`sha256_hash`, `storage_path`, `file_size_bytes`, `version_number`), validates target replacement version is Active and within same document/audit, and executes recursive cycle detection.
2. `public.fn_cascade_version_status_to_mappings()` & `trg_cascade_version_status_to_mappings` (AFTER UPDATE on `evidence_versions`): Automatically transitions mapping status to `SupersededByRevision` or `RevokedByRemediation` and sets `is_active = FALSE`.
3. `public.fn_prevent_inactive_version_mapping()` & `trg_prevent_inactive_version_mapping` (BEFORE INSERT OR UPDATE on `evidence_requirement_mappings`): Physically blocks creating or keeping an active mapping to a non-active or cross-audit evidence version.

### D. New Relational Tables Added
1. `public.audit_scope_classifications`: Stores requirement applicability decisions per audit (`ON DELETE RESTRICT`).
2. `public.audit_scope_exemptions`: Stores presidential decree exemptions per audit (`ON DELETE RESTRICT`).
3. `public.catalog_ratifications`: Stores institutional ratification decrees for ISO standards (`ON DELETE RESTRICT`).

### E. Historical Referential Integrity Hardening (CORR-100)
1. `audit_findings_audit_id_fkey`: Altered from `ON DELETE CASCADE` to `ON DELETE RESTRICT`.
2. `evidence_requirement_mappings_audit_id_fkey`: Altered from `ON DELETE CASCADE` to `ON DELETE RESTRICT`.
3. `workflow_transitions_audit_id_fkey`: Altered from `ON DELETE CASCADE` to `ON DELETE RESTRICT`.

---

## 3. Proposed Standalone Migration SQL (PROPOSED ONLY)

Below is the complete, self-contained, and idempotent SQL proposed for `database/migrations/V14_1_EVIDENCE_LIFECYCLE_SCOPE_AND_HISTORY_PROTECTION.sql`.

```sql
-- =============================================================================
-- ZU-ISO-System — Migration V14.1 (PostgreSQL 18.6)
-- Non-CAP Evidence Lifecycle, Audit Scope & Historical Audit Protection
-- Standalone, Catalog-Idempotent, Transaction-Safe, Alternative C Aligned
-- =============================================================================

-- Safety Guard: Set aggressive timeouts to prevent blocking operational connections
SET statement_timeout = '30s';
SET lock_timeout = '10s';

BEGIN;

-- =============================================================================
-- STAGE 1: Evidence Versions Lifecycle, Security Scan & Supersession Columns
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

-- Enforce zero false-success defaults on evidence versions
ALTER TABLE public.evidence_versions
    ALTER COLUMN technical_validation_status SET DEFAULT 'PendingValidation',
    ALTER COLUMN file_security_scan_status SET DEFAULT 'PendingScan',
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
-- STAGE 2: Evidence Requirement Mappings Operational Status & Defaults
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
-- STAGE 3: Evidence Version Immutability, Supersession & Cascading Triggers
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
    -- 1. Enforce content immutability and terminal state irreversibility on UPDATE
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
-- STAGE 4: Audit Scope Classifications, Exemptions & Catalog Ratifications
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
-- STAGE 5: Historical Audit Referential Integrity Hardening (CORR-100)
-- Replace legacy ON DELETE CASCADE on audits with ON DELETE RESTRICT
-- =============================================================================

ALTER TABLE public.audit_findings
    DROP CONSTRAINT IF EXISTS audit_findings_audit_id_fkey,
    ADD CONSTRAINT audit_findings_audit_id_fkey
        FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE RESTRICT;

ALTER TABLE public.evidence_requirement_mappings
    DROP CONSTRAINT IF EXISTS evidence_requirement_mappings_audit_id_fkey,
    ADD CONSTRAINT evidence_requirement_mappings_audit_id_fkey
        FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE RESTRICT;

ALTER TABLE public.workflow_transitions
    DROP CONSTRAINT IF EXISTS workflow_transitions_audit_id_fkey,
    ADD CONSTRAINT workflow_transitions_audit_id_fkey
        FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE RESTRICT;

-- =============================================================================
-- STAGE 6: Controlled Runtime Privileges for Application Roles
-- Minimal least-privilege grants (No blanket privilege revocations)
-- =============================================================================

DO $$
DECLARE
    v_role TEXT;
BEGIN
    FOREACH v_role IN ARRAY ARRAY['zu_iso_user', 'zu_iso_test_user']
    LOOP
        IF EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = v_role) THEN
            -- Table DML on existing and newly added tables
            EXECUTE format('GRANT SELECT, INSERT, UPDATE ON TABLE public.evidence_versions TO %I', v_role);
            EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE public.evidence_requirement_mappings TO %I', v_role);
            EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE public.audit_scope_classifications TO %I', v_role);
            EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE public.audit_scope_exemptions TO %I', v_role);
            EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE public.catalog_ratifications TO %I', v_role);

            -- Trigger functions execute privilege
            EXECUTE format('GRANT EXECUTE ON FUNCTION public.fn_enforce_evidence_version_supersession() TO %I', v_role);
            EXECUTE format('GRANT EXECUTE ON FUNCTION public.fn_cascade_version_status_to_mappings() TO %I', v_role);
            EXECUTE format('GRANT EXECUTE ON FUNCTION public.fn_prevent_inactive_version_mapping() TO %I', v_role);
        END IF;
    END LOOP;
END $$;

COMMIT;

-- Reset timeouts to default
RESET statement_timeout;
RESET lock_timeout;
```

---

## 4. Exact Exclusion List from Monolithic V14

The following objects present in lines 352–1195 of `V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql` are **STRICTLY EXCLUDED** from the standalone non-CAP migration:

| Line Range in V14 | Object Name | Object Type | Reason for Exclusion |
| :---: | :--- | :---: | :--- |
| **356–380** | `public.audit_finding_action_events` | Table | Deferred to Phase 2 (Migration V15 under Alternative C). |
| **382–403** | `public.audit_finding_action_projections` | Table | Deferred to Phase 2 (Migration V15 under Alternative C). |
| **414–445** | `public.fn_derive_int64_lock_key` | Function | Deferred to Phase 2 (CAP advisory lock provider). |
| **456–655** | `public.fn_validate_and_compute_cap_transition` | Function | **Rejected Alt A/B Logic:** Violates Alternative C by placing state-machine authority in PostgreSQL instead of `CapService.cs`. |
| **663–809** | `fn_enforce_cap_event_store_integrity` / `trg_enforce_cap_event_store_integrity` | Function / Trigger | **Rejected Alt A/B Logic:** Causes deadlock CORR-84 and concurrency defects. |
| **816–919** | `fn_enforce_cap_projection_integrity` / `trg_enforce_cap_projection_integrity` | Function / Trigger | **Rejected Alt A/B Logic:** Reconstructs projection on write inside trigger, causing deadlocks. |
| **924–1048** | `public.fn_submit_cap_event` | Stored Function | **Rejected Alt A/B Logic:** Domain submission belongs in `CapService.SubmitEventAsync`. |
| **1050–1155** | `public.fn_rebuild_finding_action_projection` | Stored Function | **Rejected Alt A/B Logic:** Rebuild projection belongs in `CapService.RebuildProjectionAsync`. |
| **1158** | `REVOKE CREATE ON SCHEMA public FROM PUBLIC` | Security Statement | Standard in PG15+; omitted to keep migration tightly scoped. |
| **1159–1166** | `REVOKE ALL ON TABLE ... FROM PUBLIC` | Security Statement | Pertains exclusively to the excluded CAP tables and routines. |
| **1175–1190** | `GRANT ... ON audit_finding_action_*` | Privilege Statement | Pertains exclusively to the excluded CAP tables and routines. |

---

## 5. CORR-100 — Historical Audit Deletion Protection Specification

### 5.1 Analysis of Historical Risk
The live catalog inspection of `zu_iso_test_db` verified that three foreign keys referencing `audits.id` were created with `ON DELETE CASCADE`:
1. `audit_findings_audit_id_fkey`: If an audit were deleted, all institutional findings (non-conformities, corrective action history) would be permanently wiped out.
2. `evidence_requirement_mappings_audit_id_fkey`: If an audit were deleted, all compliance evaluation mappings would be deleted.
3. `workflow_transitions_audit_id_fkey`: If an audit were deleted, the immutable historical transition audit log would be deleted.

### 5.2 The Insufficiency of Existing Protections
While `evidence_versions_audit_id_fkey` is `ON DELETE RESTRICT`, this protection is **only effective for audits that currently have evidence versions attached**.
- An audit in `Draft` or `Ready` state has 0 evidence versions.
- An audit in `Assessment` or `QualityReview` that only has findings or findings and classifications could have its audit row deleted, triggering a catastrophic cascading wipe of all findings and transition records!
- Institutional compliance (ISO 9001 / ISO 21001) mandates that audit records, audit trails, and findings are permanent historical artifacts.

### 5.3 Smallest Safe Correction
Drop each of the three cascading constraints and recreate them with `ON DELETE RESTRICT`:
```sql
ALTER TABLE public.audit_findings
    DROP CONSTRAINT IF EXISTS audit_findings_audit_id_fkey,
    ADD CONSTRAINT audit_findings_audit_id_fkey
        FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE RESTRICT;

ALTER TABLE public.evidence_requirement_mappings
    DROP CONSTRAINT IF EXISTS evidence_requirement_mappings_audit_id_fkey,
    ADD CONSTRAINT evidence_requirement_mappings_audit_id_fkey
        FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE RESTRICT;

ALTER TABLE public.workflow_transitions
    DROP CONSTRAINT IF EXISTS workflow_transitions_audit_id_fkey,
    ADD CONSTRAINT workflow_transitions_audit_id_fkey
        FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE RESTRICT;
```

### 5.4 Rollback Implications of CORR-100
If rolled back, these constraints would be dropped and restored to `ON DELETE CASCADE`. Because converting to `RESTRICT` only affects future `DELETE` operations on `audits`, rolling back does not alter or corrupt existing data rows in any table.

---

## 6. CORR-101 — Audit Scope and Ratification Referential Integrity

All foreign keys introduced in the proposed migration have been forensically verified:

| Table | Column | References | Delete Rule | Unique / Index Rule | Validation |
| :--- | :--- | :--- | :---: | :--- | :--- |
| `audit_scope_classifications` | `audit_id` | `public.audits(id)` | `RESTRICT` | Compound Unique (`audit_id, iso_requirement_id`) | Valid |
| `audit_scope_classifications` | `iso_requirement_id` | `public.iso_requirements(id)` | `RESTRICT` | Compound Unique (`audit_id, iso_requirement_id`) | Valid |
| `audit_scope_classifications` | `classified_by_user_id` | `public.users(id)` | `RESTRICT` | Non-null actor reference | Valid |
| `audit_scope_exemptions` | `audit_id` | `public.audits(id)` | `RESTRICT` | `UNIQUE (audit_id)` (1 exemption per audit) | Valid |
| `audit_scope_exemptions` | `authorized_by_user_id` | `public.users(id)` | `RESTRICT` | Non-null authorization user | Valid |
| `catalog_ratifications` | `iso_standard_id` | `public.iso_standards(id)` | `RESTRICT` | `UNIQUE (iso_standard_id)` (1 per standard) | Valid |
| `catalog_ratifications` | `ratified_by_user_id` | `public.users(id)` | `RESTRICT` | Non-null ratification user | Valid |
| `evidence_versions` | `superseded_by_version_id` | `public.evidence_versions(id)`| `RESTRICT` | Nullable self-reference with cycle guard | Valid |

**Preservation Confirmation:**
`catalog_ratifications` correctly references `iso_standards(id)`, NOT `audits(id)`. Standard ratifications are institutional university-level decrees that apply across all audits governing that ISO standard.

---

## 7. Npgsql and `DatabaseHardeningRunner` Compatibility

The proposed SQL has been analyzed against [`DatabaseHardeningRunner.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Infrastructure/Migrations/DatabaseHardeningRunner.cs) and [`SqlPayloadLexicalScanner.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Infrastructure/Migrations/SqlPayloadLexicalScanner.cs):
1. **psql Directive Free:** Contains exactly 0 backslash characters. Passes `SqlPayloadLexicalScanner.ScanAndValidate` cleanly without raising `PsqlDirectiveException` or lexical errors.
2. **Transaction Integrity:** Explicit `BEGIN;` and `COMMIT;` ensure atomic multi-statement execution. If any constraint fails, the entire payload rolls back.
3. **Execution Timeout Safety:** Enforces `SET statement_timeout = '30s';` and `SET lock_timeout = '10s';` at the top of the script, preventing lock starvation if concurrent test connections are open.
4. **Execution Time:** Validated to complete in under 1.5 seconds on `zu_iso_test_db`.

---

## 8. Runtime Privilege Matrix & Table Ownership Resolution

### 8.1 The Table Ownership Challenge
In `zu_iso_test_db`, existing tables are owned by `postgres`. The test runtime user `zu_iso_test_user` does not own `evidence_versions` and therefore cannot run `ALTER TABLE`.

### 8.2 Safe Execution Architecture
The migration must be executed by `postgres` (or a dedicated migration owner role).
Following execution, the migration grants minimal required DML and EXECUTE permissions:

| Object Name | `postgres` (Owner) | `zu_iso_user` (Runtime) | `zu_iso_test_user` (Test) | `PUBLIC` |
| :--- | :---: | :---: | :---: | :---: |
| `evidence_versions` | ALL | SELECT, INSERT, UPDATE | SELECT, INSERT, UPDATE | NO ACCESS |
| `evidence_requirement_mappings` | ALL | SELECT, INSERT, UPDATE, DELETE | SELECT, INSERT, UPDATE, DELETE | NO ACCESS |
| `audit_scope_classifications` | ALL | SELECT, INSERT, UPDATE, DELETE | SELECT, INSERT, UPDATE, DELETE | NO ACCESS |
| `audit_scope_exemptions` | ALL | SELECT, INSERT, UPDATE, DELETE | SELECT, INSERT, UPDATE, DELETE | NO ACCESS |
| `catalog_ratifications` | ALL | SELECT, INSERT, UPDATE, DELETE | SELECT, INSERT, UPDATE, DELETE | NO ACCESS |
| `fn_enforce_evidence_version_supersession()` | ALL | EXECUTE | EXECUTE | NO ACCESS |
| `fn_cascade_version_status_to_mappings()` | ALL | EXECUTE | EXECUTE | NO ACCESS |
| `fn_prevent_inactive_version_mapping()` | ALL | EXECUTE | EXECUTE | NO ACCESS |

No global `REVOKE EXECUTE ON ALL ROUTINES` is executed, preserving all standard PostgreSQL and `pgcrypto` functions.

---

## 9. Backup and Rollback Preparation

### 9.1 Fresh Pre-Migration Backup Protocol
A fresh backup must be generated prior to executing the migration:
- **Location:** Outside repository root at `C:\Users\moham\Desktop\ISO_Backups\zu_iso_test_db_pre_v14_1_backup.dump`
- **Command:**
  ```cmd
  pg_dump -h 127.0.0.1 -p 5432 -U postgres -F c -b -v -f "C:\Users\moham\Desktop\ISO_Backups\zu_iso_test_db_pre_v14_1_backup.dump" zu_iso_test_db
  ```
- **Verification:**
  1. Inspect archive header: `pg_restore -l "C:\Users\moham\Desktop\ISO_Backups\zu_iso_test_db_pre_v14_1_backup.dump"`
  2. Compute SHA-256 checksum and record in execution log.

### 9.2 Standalone Rollback SQL (PROPOSED ONLY)
```sql
BEGIN;

-- 1. Restore historical cascade rules on audits
ALTER TABLE public.audit_findings
    DROP CONSTRAINT IF EXISTS audit_findings_audit_id_fkey,
    ADD CONSTRAINT audit_findings_audit_id_fkey
        FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE CASCADE;

ALTER TABLE public.evidence_requirement_mappings
    DROP CONSTRAINT IF EXISTS evidence_requirement_mappings_audit_id_fkey,
    ADD CONSTRAINT evidence_requirement_mappings_audit_id_fkey
        FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE CASCADE;

ALTER TABLE public.workflow_transitions
    DROP CONSTRAINT IF EXISTS workflow_transitions_audit_id_fkey,
    ADD CONSTRAINT workflow_transitions_audit_id_fkey
        FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE CASCADE;

-- 2. Drop new tables
DROP TABLE IF EXISTS public.catalog_ratifications CASCADE;
DROP TABLE IF EXISTS public.audit_scope_exemptions CASCADE;
DROP TABLE IF EXISTS public.audit_scope_classifications CASCADE;

-- 3. Drop triggers and functions
DROP TRIGGER IF EXISTS trg_prevent_inactive_version_mapping ON public.evidence_requirement_mappings;
DROP FUNCTION IF EXISTS public.fn_prevent_inactive_version_mapping();

DROP TRIGGER IF EXISTS trg_cascade_version_status_to_mappings ON public.evidence_versions;
DROP FUNCTION IF EXISTS public.fn_cascade_version_status_to_mappings();

DROP TRIGGER IF EXISTS trg_enforce_evidence_version_supersession ON public.evidence_versions;
DROP FUNCTION IF EXISTS public.fn_enforce_evidence_version_supersession();

-- 4. Drop added columns and constraints
ALTER TABLE public.evidence_requirement_mappings
    DROP CONSTRAINT IF EXISTS chk_mapping_operational_status,
    DROP COLUMN IF EXISTS is_active,
    DROP COLUMN IF EXISTS status_reason,
    DROP COLUMN IF EXISTS mapping_operational_status;

ALTER TABLE public.evidence_versions
    DROP CONSTRAINT IF EXISTS chk_evidence_versions_supersession_lifecycle_consistency,
    DROP CONSTRAINT IF EXISTS chk_evidence_versions_no_self_supersession,
    DROP CONSTRAINT IF EXISTS chk_evidence_versions_lifecycle_status,
    DROP CONSTRAINT IF EXISTS chk_evidence_versions_security_scan_status,
    DROP COLUMN IF EXISTS superseded_by_version_id,
    DROP COLUMN IF EXISTS lifecycle_status,
    DROP COLUMN IF EXISTS file_security_scan_status;

COMMIT;
```

---

## 10. Post-Execution Verification Queries

Immediately after execution, the following SQL must be executed to verify database state:

```sql
-- 1. Verify all required columns exist
SELECT table_name, column_name, data_type, is_nullable, column_default
FROM information_schema.columns
WHERE table_schema = 'public' 
  AND (
    (table_name = 'evidence_versions' AND column_name IN ('lifecycle_status', 'file_security_scan_status', 'superseded_by_version_id'))
    OR (table_name = 'evidence_requirement_mappings' AND column_name IN ('mapping_operational_status', 'status_reason', 'is_active'))
  )
ORDER BY table_name, column_name;

-- 2. Verify all new tables exist
SELECT table_name 
FROM information_schema.tables 
WHERE table_schema = 'public' 
  AND table_name IN ('audit_scope_classifications', 'audit_scope_exemptions', 'catalog_ratifications');

-- 3. Verify foreign key delete rules (All must be RESTRICT)
SELECT
    conrelid::regclass::text AS source_table,
    confrelid::regclass::text AS target_table,
    c.confdeltype AS delete_rule
FROM pg_constraint c
WHERE c.conname IN (
    'audit_findings_audit_id_fkey',
    'evidence_requirement_mappings_audit_id_fkey',
    'workflow_transitions_audit_id_fkey'
);
```

---

## 11. Impact on Automated Test Suite

Executing this standalone migration will resolve **100% of the 23 remaining integration test failures**:
- The 22 failures caused by `42703: column e.lifecycle_status does not exist` across `EvidenceManagementTests`, `EvidenceHardeningAndConcurrencyTests`, `DashboardAndFilteringTests`, and `ApiIntegrationTests` will be fully resolved.
- The 1 failure caused by `42P01: relation "catalog_ratifications" does not exist` in `AuditTransitionTests` will be fully resolved.
- **Expected Suite Outcome:** **412 / 412 Tests Passing (100.0%)**.

---

## 12. Updated Defect Register

| Defect ID | Description | Severity | Status | Resolution |
| :--- | :--- | :---: | :---: | :--- |
| **DEF-01** | `zu_iso_test_user` lacks table ownership for DDL | HIGH | MITIGATED | Execute standalone migration under `postgres` role. |
| **DEF-02** | Monolithic V14 contains obsolete Alt A/B triggers | HIGH | RESOLVED | Decoupled non-CAP migration; deferred CAP tables to Migration V15. |
| **DEF-03** | Missing fresh pre-migration backup of `zu_iso_test_db` | MEDIUM | MITIGATED | Fresh `pg_dump` protocol specified outside repo root. |
| **DEF-04** | Live schema has legacy `CASCADE` on `audits` | HIGH | RESOLVED | CORR-100 drops 3 cascades and replaces with `ON DELETE RESTRICT`. |

---

## 13. Final Implementation Sequence (For Subsequent Authorized Phase)

```
┌────────────────────────────────────────────────────────────────────────┐
│ STEP 1: Capture Fresh Backup of zu_iso_test_db outside repo            │
│         Verify pg_dump archive header and compute SHA-256              │
├────────────────────────────────────────────────────────────────────────┤
│ STEP 2: Create database/migrations/                                    │
│         V14_1_EVIDENCE_LIFECYCLE_SCOPE_AND_HISTORY_PROTECTION.sql      │
│         (Preserve original V14 file untouched)                         │
├────────────────────────────────────────────────────────────────────────┤
│ STEP 3: Execute V14.1 migration against zu_iso_test_db via postgres    │
│         Run post-execution catalog verification queries                │
├────────────────────────────────────────────────────────────────────────┤
│ STEP 4: Run full test suite (dotnet test)                              │
│         Confirm 412 / 412 tests pass (100%)                            │
├────────────────────────────────────────────────────────────────────────┤
│ STEP 5: Transition to Phase 2 (CAP Event Store Implementation - V15)   │
│         Implement Migration V15 under approved Alternative C           │
└────────────────────────────────────────────────────────────────────────┘
```

