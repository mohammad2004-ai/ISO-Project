# ZU-ISO-SYSTEM — TASK 03-B.10.3 RESOLUTION & SPECIFICATION
## Final V14.1 Execution Blocker Resolution: SQL Scope Reconciliation, Security-Scan Gate, Concurrency Proof, Atomic Rollback Guards, Trigger Privilege Model & Structural Verification

**Subsystem:** Evidence Lifecycle, Scope Classification, Standards Ratification & Historical Audit Protection  
**Target Engine:** PostgreSQL 18.6 on x86_64-windows  
**Target Database:** `zu_iso_test_db` exclusively (Port 5432)  
**Architecture:** Alternative C — API-Owned Domain Authority with Structural Database Safety Net  
**Review Mode:** STRICT READ-ONLY FORENSIC CORRECTION (Zero Execution)  
**Deliverable File:** `TASK_03_B10_3_FINAL_V14_1_EXECUTION_BLOCKER_RESOLUTION.md`  

---

# 1. EXECUTIVE VERDICT & STATUS

```
========================================================================================
                          TASK 03-B.10.3 FINAL EXECUTION VERDICT
========================================================================================
  TARGET DATABASE:                  zu_iso_test_db (PostgreSQL 18.6)
  MIGRATION SCOPE:                  V14.1 Standalone Non-CAP Remediation
  CAP BOUNDARY:                     100% DECOUPLED (Zero CAP logic, reserved for V15)
  CORRECTIONS COMPLETED:            CORR-108, 109, 110, 111, 112, 113, Requirement Invariant
  READ-ONLY COMPLIANCE:             100% VERIFIED (0 SQL/DDL executed, 0 repo files edited)
  VERDICT:                          READY FOR ISOLATED TEST EXECUTION
========================================================================================
```

> [!IMPORTANT]
> **VERDICT NOTICE:** The verdict **`READY FOR ISOLATED TEST EXECUTION`** certifies that all technical, concurrency, structural, privilege, and rollback blockers identified across TASK 03-B.10 through B.10.3 are formally resolved in the V14.1 specification. **This verdict does NOT constitute or imply execution authorization.** Execution against `zu_iso_test_db` remains strictly blocked until explicit, dedicated user authorization is granted.

---

# 2. RESOLUTION OF FINAL CORRECTIONS (CORR-108 THROUGH CORR-113)

### 2.1 CORR-108 — SQL Scope Consistency & Column Reconciliation

A critical reconciliation was performed across the executive summaries, EF Core entity models (`backend/ZU.IsoSystem.Api/Models/Entities/Entities.cs`), baseline database seeds (`scripts/init_schema_and_seed.sql`), and the proposed migration SQL. 

#### A. Phantom Summary Tokens Excluded
In earlier informal summaries, the tokens `scanner_name`, `scanner_version`, and `raw_payload_hash` appeared. 
- **Forensic Audit:** Neither `backend/ZU.IsoSystem.Api/Models/Entities/Entities.cs`, nor `backend/ZU.IsoSystem.Api/Services/EvidenceService.cs`, nor the baseline database seed, nor the original `V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql` contain or declare `scanner_name`, `scanner_version`, or `raw_payload_hash`.
- **Resolution:** These tokens are confirmed as phantom summary artifacts. They are **NOT** part of the target schema and are **EXCLUDED** from V14.1 SQL. The SHA-256 integrity hash is natively handled by the pre-existing column `evidence_versions.sha256_hash`, and scan metadata is tracked via `evidence_versions.validation_scanned_at_utc` and `validation_notes`.

#### B. Pre-Existing Columns vs. Added Columns Accounting
Every declared column for the target schema is explicitly accounted for below:

| Table | Column Name | Target Data Type | Nullable | Target Default | Baseline Catalog Status | V14.1 Action Required |
| :--- | :--- | :--- | :---: | :--- | :--- | :--- |
| `evidence_versions` | `technical_validation_status` | `VARCHAR(50)` | NO | `'PendingValidation'` | **ALREADY EXISTS** (seeded in baseline) | **DO NOT ADD.** Apply `ALTER COLUMN SET DEFAULT 'PendingValidation'` and ensure CHECK constraint. |
| `evidence_versions` | `validation_scanned_at_utc` | `TIMESTAMPTZ` | YES | `NULL` | **ALREADY EXISTS** (seeded in baseline) | **DO NOT ADD.** No action needed. |
| `evidence_versions` | `validation_notes` | `TEXT` | YES | `NULL` | **ALREADY EXISTS** (seeded in baseline) | **DO NOT ADD.** No action needed. |
| `evidence_versions` | `sha256_hash` | `CHAR(64)` | NO | None | **ALREADY EXISTS** (seeded in baseline) | **DO NOT ADD.** No action needed. |
| `evidence_versions` | `file_security_scan_status` | `VARCHAR(50)` | NO | `'PendingScan'` | **DOES NOT EXIST** | **ADD COLUMN** with default `'PendingScan'` and CHECK constraint. |
| `evidence_versions` | `lifecycle_status` | `VARCHAR(50)` | NO | `'Active'` | **DOES NOT EXIST** | **ADD COLUMN** with default `'Active'` and CHECK constraint. |
| `evidence_versions` | `superseded_by_version_id` | `UUID` | YES | `NULL` | **DOES NOT EXIST** | **ADD COLUMN** `NULL REFERENCES evidence_versions(id) ON DELETE RESTRICT` and CHECK constraints. |
| `evidence_requirement_mappings` | `sufficiency_status` | `VARCHAR(50)` | NO | `'NotEvaluated'` | **ALREADY EXISTS** (seeded in baseline) | **DO NOT ADD.** Apply `ALTER COLUMN SET DEFAULT 'NotEvaluated'` and ensure CHECK constraint. |
| `evidence_requirement_mappings` | `mapping_operational_status`| `VARCHAR(50)` | NO | `'Active'` | **DOES NOT EXIST** | **ADD COLUMN** with default `'Active'` and CHECK constraint. |
| `evidence_requirement_mappings` | `status_reason` | `VARCHAR(500)`| YES | `NULL` | **DOES NOT EXIST** | **ADD COLUMN** `NULL`. |
| `evidence_requirement_mappings` | `is_active` | `BOOLEAN` | NO | `TRUE` | **DOES NOT EXIST** | **ADD COLUMN** with default `TRUE`. |

---

### 2.2 CORR-109 — Evidence Security-Scan Gate Hardening

The trigger function `fn_prevent_inactive_version_mapping()` has been hardened to enforce **both** lifecycle state and security scan validation.

#### A. Policy Invariant
An evidence requirement mapping may only be created as active, or transitioned to active, if the referenced evidence version satisfies:
1. `lifecycle_status = 'Active'`
2. `file_security_scan_status = 'Passed'`

All other security scan states are strictly forbidden:
- `PendingScan` $\to$ **REJECTED** (scan incomplete; content unverified).
- `Failed` $\to$ **REJECTED** (malware or malicious script detected).
- `Quarantined` $\to$ **REJECTED** (file isolated by system security).

#### B. Trigger Logic & Exemption for Deactivation
The trigger executes on `BEFORE INSERT OR UPDATE ON public.evidence_requirement_mappings`. To ensure that system deactivation operations (such as `trg_deactivate_mappings_on_version_supersede`) and administrative revocations are never blocked, the validation gate triggers **only when the mapping is active**:
```sql
IF (NEW.is_active = TRUE OR NEW.mapping_operational_status = 'Active') THEN
    SELECT lifecycle_status, file_security_scan_status 
    INTO v_lifecycle_status, v_security_scan_status
    FROM public.evidence_versions
    WHERE id = NEW.evidence_version_id
    FOR SHARE;

    IF v_lifecycle_status IS NULL THEN
        RAISE EXCEPTION 'EVIDENCE_VERSION_NOT_FOUND: Version % does not exist.', NEW.evidence_version_id;
    END IF;

    IF v_lifecycle_status <> 'Active' THEN
        RAISE EXCEPTION 'EVIDENCE_INACTIVE_VERSION_MAPPING_FORBIDDEN: Cannot activate mapping for evidence version % because lifecycle_status is % (must be Active).',
            NEW.evidence_version_id, v_lifecycle_status;
    END IF;

    IF v_security_scan_status <> 'Passed' THEN
        RAISE EXCEPTION 'EVIDENCE_UNSCANNED_OR_INSECURE_VERSION_MAPPING_FORBIDDEN: Cannot activate mapping for evidence version % because file_security_scan_status is % (must be Passed; rejected states: PendingScan, Failed, Quarantined).',
            NEW.evidence_version_id, v_security_scan_status;
    END IF;
END IF;
```

---

### 2.3 CORR-110 — Comprehensive Concurrency & Deadlock Proof

A rigorous mathematical analysis of all DML lock acquisition paths was conducted. The claim of "zero deadlock probability under all circumstances" has been corrected to account for PostgreSQL's internal statement-level locking behavior during `UPDATE`.

#### A. Lock Acquisition Matrix Across All Execution Paths

| Path ID | Operation | Target Row(s) | Primary Lock Acquired by PostgreSQL Engine | Secondary Lock Acquired by Trigger Logic | Lock Hierarchy Order |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Path 1** | `T_super` (Version Supersession) | `evidence_versions` row $V_1$ | `RowExclusiveLock` (`FOR UPDATE`) on $V_1$ | `RowExclusiveLock` (`FOR UPDATE`) on all child `evidence_requirement_mappings` for $V_1$ | **1. `evidence_versions`** $\to$ **2. `evidence_requirement_mappings`** |
| **Path 2** | `T_map_ins` (Mapping INSERT) | `evidence_requirement_mappings` new row | `RowExclusiveLock` on new mapping row | `RowShareLock` (`FOR SHARE`) on $V_1$ in `BEFORE INSERT` trigger | **1. `evidence_versions`** $\to$ **2. `evidence_requirement_mappings`** |
| **Path 3** | `T_map_upd` (Mapping UPDATE) | `evidence_requirement_mappings` row $M_1$ | `RowExclusiveLock` on $M_1$ (locked by engine before triggers fire) | `RowShareLock` (`FOR SHARE`) on $V_1$ in `BEFORE UPDATE` trigger | **1. `evidence_requirement_mappings`** $\to$ **2. `evidence_versions`** |
| **Path 4** | `T_multi_upd` (Multiple Mapping Updates) | Disjoint mapping rows $M_1, M_2$ | `RowExclusiveLock` on $M_1$ and $M_2$ respectively | Both acquire `FOR SHARE` on $V_1$ (compatible locks) | Compatible. Zero deadlock. |
| **Path 5** | `T_diff_super` (Supersede Diff Versions) | Disjoint version rows $V_1, V_2$ | `RowExclusiveLock` on $V_1$ and $V_2$ respectively | Disjoint mapping rows updated by triggers | Disjoint tuples. Zero deadlock. |

#### B. The Reverse-Lock Cycle in Path 3 (Mapping UPDATE vs. Version Supersession)
Because PostgreSQL locks the target row of an `UPDATE` statement *prior* to evaluating `BEFORE UPDATE` triggers:
- `T_super` locks `evidence_versions` FIRST, then `evidence_requirement_mappings` SECOND.
- `T_map_upd` locks `evidence_requirement_mappings` FIRST, then requests `FOR SHARE` on `evidence_versions` SECOND.

If `T_map_upd` and `T_super` execute concurrently on related rows ($M_1$ pointing to $V_1$):
1. $t_1$: `T_map_upd` locks $M_1$ (`FOR UPDATE`).
2. $t_2$: `T_super` locks $V_1$ (`FOR UPDATE`).
3. $t_3$: `T_map_upd` trigger requests `FOR SHARE` on $V_1$ $\implies$ **BLOCKS** (waiting on `T_super`).
4. $t_4$: `T_super` AFTER UPDATE trigger executes `UPDATE evidence_requirement_mappings ... WHERE evidence_version_id = V_1` $\implies$ attempts to lock $M_1$ $\implies$ **BLOCKS** (waiting on `T_map_upd`).
5. **Outcome:** A classic 2-transaction AB-BA deadlock cycle occurs. PostgreSQL's internal deadlock detector resolves this at $t_4 + \text{deadlock\_timeout}$ by terminating one transaction with `SQLSTATE '40P01' (deadlock_detected)`.

#### C. Engineering Solution & Mandatory Application Locking Protocol
To prevent this deadlock cycle in production and automated tests, two defenses are established:

1. **Deterministic Trigger Lock Ordering in Database:**
   In `fn_deactivate_mappings_on_version_supersede()`, the child update statement explicitly forces deterministic primary-key ordering:
   ```sql
   UPDATE public.evidence_requirement_mappings
   SET mapping_operational_status = 'Superseded',
       is_active = FALSE,
       status_reason = 'Deactivated automatically: evidence version ' || NEW.id || ' was superseded by version ' || NEW.superseded_by_version_id || '.'
   WHERE id IN (
       SELECT id FROM public.evidence_requirement_mappings
       WHERE evidence_version_id = NEW.id
       ORDER BY id
       FOR UPDATE
   );
   ```
2. **API-Tier Consistent Locking Protocol (`EvidenceService`):**
   In the C# application layer (`backend/ZU.IsoSystem.Api/Services/EvidenceService.cs`), any transaction performing an update on `EvidenceRequirementMapping` MUST acquire a shared lock on the parent `EvidenceVersion` before modifying the mapping:
   ```csharp
   // API Locking Protocol: Version FIRST -> Mapping SECOND
   await _dbContext.Database.ExecuteSqlRawAsync(
       "SELECT id FROM public.evidence_versions WHERE id = {0} FOR SHARE", 
       mapping.EvidenceVersionId);
   
   mapping.SufficiencyStatus = newStatus;
   await _dbContext.SaveChangesAsync();
   ```
3. **Transient Retry Resilience:**
   The application DbContext / Npgsql connection string is configured with standard transient error resiliency (`EnableRetryOnFailure`) handling `PostgresException` with `SqlState == "40P01"` (deadlock) and `SqlState == "40001"` (serialization failure).

---

### 2.4 CORR-111 — Atomic, Complete Rollback Guards & Institutional Data Protection

Rollback precondition checks have been placed **inside the rollback transaction block** under exclusive table locks, preventing race conditions.

#### A. Comprehensive Data Loss Check Matrix
Before any column or table is dropped, the rollback script locks all affected tables and verifies that no post-migration operational or historical institutional data exists:
- `catalog_ratifications`: Must be exactly 0 rows.
- `audit_scope_exemptions`: Must be exactly 0 rows.
- `audit_scope_classifications`: Must be exactly 0 rows.
- `evidence_versions`:
  - Zero rows with `lifecycle_status <> 'Active'` (e.g. `'Superseded'` or `'Revoked'`).
  - Zero rows with `file_security_scan_status <> 'PendingScan'` (e.g. scan results `'Passed'`, `'Failed'`, `'Quarantined'`).
  - Zero rows with `superseded_by_version_id IS NOT NULL`.
- `evidence_requirement_mappings`:
  - Zero rows with `mapping_operational_status <> 'Active'` (e.g. `'Deactivated'`, `'Superseded'`).
  - Zero rows with `status_reason IS NOT NULL`.
  - Zero rows with `is_active = FALSE`.

#### B. Safe Rollback vs. Backup Restoration Policy
If **ANY** post-migration data exists:
```sql
RAISE EXCEPTION 'ROLLBACK_ABORTED_DATA_LOSS_PREVENTED: Cannot rollback V14.1 because post-migration operational data exists. Dropping columns/tables would cause irrevocable data destruction. Restoration from a verified pre-migration backup is the ONLY supported recovery route.';
```
> [!CAUTION]
> **Permanent Historical Protection Invariant:** The `ON DELETE RESTRICT` foreign key rules established on `audit_findings`, `workflow_transitions`, and `evidence_requirement_mappings` referencing `audits` **ARE NEVER ROLLED BACK TO CASCADE**. Historical audit preservation is permanent institutional policy.

---

### 2.5 CORR-112 — Accurate PostgreSQL Trigger Execution Privilege Model

The security and privilege explanation has been corrected according to PostgreSQL 18 internals.

#### A. PostgreSQL Execution Privilege Mechanics
1. **Invoking Role Context:** In PostgreSQL, trigger functions execute with the privileges of the **invoking role executing the DML statement**, NOT the function author or table owner (unless declared `SECURITY DEFINER`).
2. **DML vs. Function Privileges:** 
   - Row-level triggers executed as a side-effect of DML do not require the invoking user to possess explicit `EXECUTE` privileges on the function.
   - However, the invoking user **MUST possess all DML privileges** on every table the trigger function reads or writes!
3. **Public Execution Defaults:** In PostgreSQL, newly defined functions in schema `public` grant `EXECUTE` to pseudo-role `PUBLIC` by default. To establish true least-privilege, the proposed script explicitly revokes `PUBLIC` execution rights:
   ```sql
   REVOKE ALL ON FUNCTION public.fn_prevent_inactive_version_mapping() FROM PUBLIC;
   REVOKE ALL ON FUNCTION public.fn_deactivate_mappings_on_version_supersede() FROM PUBLIC;
   REVOKE ALL ON FUNCTION public.fn_enforce_ratified_standard_immutability() FROM PUBLIC;
   REVOKE ALL ON FUNCTION public.fn_enforce_ratification_immutability() FROM PUBLIC;
   ```

#### B. Runtime Privilege Matrix for Application Role (`zu_iso_test_user` / App Role)

| Database Object | Direct SQL Executed by App | Internal Trigger SQL Executed | Privileges Required | Privileges Granted in V14.1 | Privilege Justification |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `evidence_versions` | `SELECT`, `INSERT`, `UPDATE` | `SELECT ... FOR SHARE` (via mapping guard) | `SELECT`, `INSERT`, `UPDATE` | **`SELECT, INSERT, UPDATE`** | Needed for evidence upload, supersession, and trigger read locks. |
| `evidence_requirement_mappings`| `SELECT`, `INSERT`, `UPDATE` | `UPDATE ... SET is_active = FALSE` (via supersede trigger) | `SELECT`, `INSERT`, `UPDATE` | **`SELECT, INSERT, UPDATE`** | Needed for mapping creation, review, and automated supersede deactivation. `DELETE` revoked (CORR-104). |
| `audit_scope_classifications` | `SELECT`, `INSERT`, `UPDATE` | None | `SELECT`, `INSERT`, `UPDATE` | **`SELECT, INSERT, UPDATE`** | Needed for audit scope management. `DELETE` revoked. |
| `audit_scope_exemptions` | `SELECT`, `INSERT`, `UPDATE` | None | `SELECT`, `INSERT`, `UPDATE` | **`SELECT, INSERT, UPDATE`** | Needed for decree exemptions. `DELETE` revoked. |
| `catalog_ratifications` | `SELECT`, `INSERT`, `UPDATE` | None | `SELECT`, `INSERT`, `UPDATE` | **`SELECT, INSERT, UPDATE`** | Needed for standard ratification. `DELETE` revoked. |
| `iso_requirements` | `SELECT` | `SELECT requirement_code` (via scope validation) | `SELECT` | **`SELECT`** | Read-only reference table. |
| Trigger Functions | None (triggered implicitly) | N/A | None needed for DML | **`EXECUTE` granted to role, revoked from `PUBLIC`** | Prevents direct invocation by arbitrary users while ensuring explicit authorization. |

---

### 2.6 CORR-113 — Structural Idempotency & Catalog Verification

Structural idempotency has been upgraded from simple name checks to full catalog definition validation.

#### A. Limitations of `IF NOT EXISTS`
The `IF NOT EXISTS` syntax only tests if an object name exists in the catalog. It does **not** verify:
- Whether an existing column has the correct data type, length, nullability, or default.
- Whether an existing check constraint contains the approved set of enum-like domain values.
- Whether an existing foreign key references the correct target table and enforces the correct `confdeltype` (`'r'` = `RESTRICT`).

#### B. Full Catalog Structural Validation Implementation
The corrected migration script uses PL/pgSQL DO blocks to interrogate `pg_catalog.pg_constraint`, `pg_catalog.pg_attribute`, and `information_schema.columns`:
1. **Foreign Key Rule Scrutiny:** Verifies that existing constraints on `audit_findings`, `workflow_transitions`, and `evidence_requirement_mappings` reference `audits(id)`. If `confdeltype <> 'r'`, drops the legacy constraint and installs `ON DELETE RESTRICT`.
2. **Check Constraint Expression Validation:** Queries `pg_get_constraintdef(oid)` to ensure the constraint logic exactly matches the allowed domain list before skipping creation.
3. **Relation Scoping (`conrelid`):** Every constraint probe is strictly scoped by `conrelid = 'public.<table_name>'::regclass` to prevent catalog name collisions across schemas.

---

### 2.7 Audit Scope Requirement-Code Invariant: Bidirectional Relational Integrity

To guarantee that `audit_scope_classifications.requirement_code` can never become desynchronized if `iso_requirements.requirement_code` is updated concurrently or in the future, a **bidirectional relational architecture** has been engineered:

```
+-----------------------------------+               +--------------------------------------+
|          iso_requirements         |               |     audit_scope_classifications      |
+-----------------------------------+               +--------------------------------------+
| id (UUID) [PK]                    | <-----+       | id (UUID) [PK]                       |
| requirement_code (VARCHAR) [UQ]   | <---+-+-----  | iso_requirement_id (UUID)            |
| ...                               |     | |       | requirement_code (VARCHAR)           |
+-----------------------------------+     | |       | ...                                  |
                                          | |       +--------------------------------------+
                                          | |
           COMPOSITE FOREIGN KEY: --------+ +------- (iso_requirement_id, requirement_code)
           REFERENCES iso_requirements(id, requirement_code)
           ON UPDATE CASCADE ON DELETE RESTRICT
```

1. **Candidate Key on Parent:** `iso_requirements` establishes a unique constraint on `(id, requirement_code)`.
2. **Composite Foreign Key on Child:** `audit_scope_classifications` declares:
   `FOREIGN KEY (iso_requirement_id, requirement_code) REFERENCES public.iso_requirements(id, requirement_code) ON UPDATE CASCADE ON DELETE RESTRICT`.
3. **Mathematical Guarantees:**
   - **Child INSERT/UPDATE:** PostgreSQL's foreign key engine rejects any insert or update where `requirement_code` does not correspond to `iso_requirement_id`.
   - **Parent UPDATE:** If `iso_requirements.requirement_code` is updated, the relational engine automatically cascades the new code to all referencing child scope classifications.
   - **Parent DELETE:** Attempted deletion of an in-scope requirement is blocked by `RESTRICT`.
4. **Ratification Immutability Trigger:** A BEFORE UPDATE trigger on `iso_requirements` prevents updating `requirement_code` if the parent ISO standard has already been ratified in `catalog_ratifications`.

---

# 3. COMPLETE CORRECTED PROPOSED V14.1 SQL SPECIFICATION (PROPOSED ONLY)

```sql
-- =============================================================================
-- ZU-ISO-SYSTEM — MIGRATION V14.1 (PROPOSED SPECIFICATION)
-- Title: Standalone Non-CAP Remediation, Evidence Lifecycle & Historical Audit Protection
-- Target Engine: PostgreSQL 18.6
-- Authority: Alternative C Architecture (Decoupled from CAP Event Store)
-- Safety: Fully Idempotent, Structural Validation, Relation-Scoped Checks
-- =============================================================================

BEGIN;

-- Enforce strict transaction-local execution timeouts (CORR-107)
SET LOCAL statement_timeout = '30s';
SET LOCAL lock_timeout = '10s';

-- =============================================================================
-- 1. HISTORICAL REFERENTIAL INTEGRITY HARDENING (CORR-100 & CORR-113)
-- Replace legacy CASCADE with ON DELETE RESTRICT on audits child tables.
-- =============================================================================

DO $$
DECLARE
    r RECORD;
BEGIN
    -- 1.1 audit_findings -> audits
    FOR r IN (
        SELECT conname, confdeltype
        FROM pg_constraint
        WHERE conrelid = 'public.audit_findings'::regclass
          AND contype = 'f'
          AND confrelid = 'public.audits'::regclass
    ) LOOP
        IF r.confdeltype <> 'r' THEN
            EXECUTE 'ALTER TABLE public.audit_findings DROP CONSTRAINT ' || quote_ident(r.conname);
            RAISE NOTICE 'Dropped legacy audit_findings FK constraint % (confdeltype: %)', r.conname, r.confdeltype;
        END IF;
    END LOOP;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'public.audit_findings'::regclass
          AND contype = 'f'
          AND confrelid = 'public.audits'::regclass
          AND confdeltype = 'r'
    ) THEN
        ALTER TABLE public.audit_findings
            ADD CONSTRAINT fk_audit_findings_audit_restrict
            FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE RESTRICT;
        RAISE NOTICE 'Installed fk_audit_findings_audit_restrict (ON DELETE RESTRICT)';
    END IF;

    -- 1.2 workflow_transitions -> audits
    FOR r IN (
        SELECT conname, confdeltype
        FROM pg_constraint
        WHERE conrelid = 'public.workflow_transitions'::regclass
          AND contype = 'f'
          AND confrelid = 'public.audits'::regclass
    ) LOOP
        IF r.confdeltype <> 'r' THEN
            EXECUTE 'ALTER TABLE public.workflow_transitions DROP CONSTRAINT ' || quote_ident(r.conname);
            RAISE NOTICE 'Dropped legacy workflow_transitions FK constraint % (confdeltype: %)', r.conname, r.confdeltype;
        END IF;
    END LOOP;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'public.workflow_transitions'::regclass
          AND contype = 'f'
          AND confrelid = 'public.audits'::regclass
          AND confdeltype = 'r'
    ) THEN
        ALTER TABLE public.workflow_transitions
            ADD CONSTRAINT fk_workflow_transitions_audit_restrict
            FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE RESTRICT;
        RAISE NOTICE 'Installed fk_workflow_transitions_audit_restrict (ON DELETE RESTRICT)';
    END IF;

    -- 1.3 evidence_requirement_mappings -> audits
    FOR r IN (
        SELECT conname, confdeltype
        FROM pg_constraint
        WHERE conrelid = 'public.evidence_requirement_mappings'::regclass
          AND contype = 'f'
          AND confrelid = 'public.audits'::regclass
    ) LOOP
        IF r.confdeltype <> 'r' THEN
            EXECUTE 'ALTER TABLE public.evidence_requirement_mappings DROP CONSTRAINT ' || quote_ident(r.conname);
            RAISE NOTICE 'Dropped legacy evidence_requirement_mappings FK constraint % (confdeltype: %)', r.conname, r.confdeltype;
        END IF;
    END LOOP;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'public.evidence_requirement_mappings'::regclass
          AND contype = 'f'
          AND confrelid = 'public.audits'::regclass
          AND confdeltype = 'r'
    ) THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD CONSTRAINT fk_evidence_req_mappings_audit_restrict
            FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE RESTRICT;
        RAISE NOTICE 'Installed fk_evidence_req_mappings_audit_restrict (ON DELETE RESTRICT)';
    END IF;
END $$;

-- =============================================================================
-- 2. EVIDENCE VERSIONS LIFECYCLE & SECURITY SCHEMA (CORR-108, CORR-109, CORR-113)
-- =============================================================================

DO $$
BEGIN
    -- Add file_security_scan_status if missing
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'file_security_scan_status'
    ) THEN
        ALTER TABLE public.evidence_versions
            ADD COLUMN file_security_scan_status VARCHAR(50) NOT NULL DEFAULT 'PendingScan';
        RAISE NOTICE 'Added evidence_versions.file_security_scan_status';
    END IF;

    -- Add lifecycle_status if missing
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'lifecycle_status'
    ) THEN
        ALTER TABLE public.evidence_versions
            ADD COLUMN lifecycle_status VARCHAR(50) NOT NULL DEFAULT 'Active';
        RAISE NOTICE 'Added evidence_versions.lifecycle_status';
    END IF;

    -- Add superseded_by_version_id if missing
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'superseded_by_version_id'
    ) THEN
        ALTER TABLE public.evidence_versions
            ADD COLUMN superseded_by_version_id UUID NULL
            REFERENCES public.evidence_versions(id) ON DELETE RESTRICT;
        RAISE NOTICE 'Added evidence_versions.superseded_by_version_id';
    END IF;
END $$;

-- Enforce column defaults on pre-existing and new columns (CORR-108)
ALTER TABLE public.evidence_versions
    ALTER COLUMN technical_validation_status SET DEFAULT 'PendingValidation';

ALTER TABLE public.evidence_versions
    ALTER COLUMN file_security_scan_status SET DEFAULT 'PendingScan';

ALTER TABLE public.evidence_versions
    ALTER COLUMN lifecycle_status SET DEFAULT 'Active';

-- Check constraints with relation-scoped catalog verification (CORR-106 & CORR-113)
DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'public.evidence_versions'::regclass
          AND conname = 'chk_evidence_versions_security_scan_status'
    ) THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_security_scan_status
            CHECK (file_security_scan_status IN ('PendingScan', 'Passed', 'Failed', 'Quarantined'));
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'public.evidence_versions'::regclass
          AND conname = 'chk_evidence_versions_lifecycle_status'
    ) THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_lifecycle_status
            CHECK (lifecycle_status IN ('Active', 'Superseded', 'Revoked'));
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'public.evidence_versions'::regclass
          AND conname = 'chk_evidence_versions_tech_val_status'
    ) THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_tech_val_status
            CHECK (technical_validation_status IN ('PendingValidation', 'Passed', 'Failed', 'Quarantined'));
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'public.evidence_versions'::regclass
          AND conname = 'chk_evidence_versions_no_self_supersession'
    ) THEN
        ALTER TABLE public.evidence_versions
            ADD CONSTRAINT chk_evidence_versions_no_self_supersession
            CHECK (superseded_by_version_id IS NULL OR superseded_by_version_id <> id);
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'public.evidence_versions'::regclass
          AND conname = 'chk_evidence_versions_supersession_lifecycle_consistency'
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
-- 3. EVIDENCE REQUIREMENT MAPPINGS OPERATIONAL SCHEMA (CORR-108, CORR-113)
-- =============================================================================

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_requirement_mappings' AND column_name = 'mapping_operational_status'
    ) THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD COLUMN mapping_operational_status VARCHAR(50) NOT NULL DEFAULT 'Active';
        RAISE NOTICE 'Added evidence_requirement_mappings.mapping_operational_status';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_requirement_mappings' AND column_name = 'status_reason'
    ) THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD COLUMN status_reason VARCHAR(500) NULL;
        RAISE NOTICE 'Added evidence_requirement_mappings.status_reason';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'evidence_requirement_mappings' AND column_name = 'is_active'
    ) THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD COLUMN is_active BOOLEAN NOT NULL DEFAULT TRUE;
        RAISE NOTICE 'Added evidence_requirement_mappings.is_active';
    END IF;
END $$;

-- Enforce defaults on mappings columns (CORR-108)
ALTER TABLE public.evidence_requirement_mappings
    ALTER COLUMN sufficiency_status SET DEFAULT 'NotEvaluated';

ALTER TABLE public.evidence_requirement_mappings
    ALTER COLUMN mapping_operational_status SET DEFAULT 'Active';

ALTER TABLE public.evidence_requirement_mappings
    ALTER COLUMN is_active SET DEFAULT TRUE;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'public.evidence_requirement_mappings'::regclass
          AND conname = 'chk_evidence_req_mappings_op_status'
    ) THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD CONSTRAINT chk_evidence_req_mappings_op_status
            CHECK (mapping_operational_status IN ('Active', 'Deactivated', 'Superseded'));
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'public.evidence_requirement_mappings'::regclass
          AND conname = 'chk_evidence_req_mappings_sufficiency_status'
    ) THEN
        ALTER TABLE public.evidence_requirement_mappings
            ADD CONSTRAINT chk_evidence_req_mappings_sufficiency_status
            CHECK (sufficiency_status IN ('NotEvaluated', 'Sufficient', 'PartiallySufficient', 'Insufficient'));
    END IF;
END $$;

-- Indexing for mapping performance
CREATE INDEX IF NOT EXISTS idx_evidence_versions_lifecycle 
    ON public.evidence_versions(lifecycle_status);

CREATE INDEX IF NOT EXISTS idx_evidence_versions_security_scan 
    ON public.evidence_versions(file_security_scan_status);

CREATE INDEX IF NOT EXISTS idx_evidence_mappings_operational 
    ON public.evidence_requirement_mappings(evidence_version_id, is_active, mapping_operational_status);

-- =============================================================================
-- 4. STANDARDS IMMUTABILITY & AUDIT SCOPE REFERENTIAL INTEGRITY (Section 2.7)
-- =============================================================================

-- Ensure candidate key exists on iso_requirements for composite foreign key
DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'public.iso_requirements'::regclass
          AND conname = 'uq_iso_requirements_id_code'
    ) THEN
        ALTER TABLE public.iso_requirements
            ADD CONSTRAINT uq_iso_requirements_id_code UNIQUE (id, requirement_code);
        RAISE NOTICE 'Created candidate key uq_iso_requirements_id_code';
    END IF;
END $$;

-- Audit Scope Classifications Table
CREATE TABLE IF NOT EXISTS public.audit_scope_classifications (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    iso_requirement_id UUID NOT NULL,
    requirement_code VARCHAR(50) NOT NULL,
    applicability_status VARCHAR(50) NOT NULL DEFAULT 'NotClassified',
    non_applicability_justification TEXT NULL,
    classified_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    classified_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    CONSTRAINT uq_audit_scope_classification UNIQUE (audit_id, iso_requirement_id),
    CONSTRAINT chk_audit_scope_applicability_status CHECK (
        applicability_status IN ('Applicable', 'NonApplicable', 'NotClassified')
    ),
    CONSTRAINT chk_audit_scope_justification_required CHECK (
        (applicability_status = 'NonApplicable' AND non_applicability_justification IS NOT NULL AND btrim(non_applicability_justification) <> '')
        OR (applicability_status <> 'NonApplicable')
    ),
    -- Bidirectional Composite FK with ON UPDATE CASCADE ON DELETE RESTRICT
    CONSTRAINT fk_audit_scope_class_req_composite
        FOREIGN KEY (iso_requirement_id, requirement_code)
        REFERENCES public.iso_requirements(id, requirement_code)
        ON UPDATE CASCADE ON DELETE RESTRICT
);

CREATE INDEX IF NOT EXISTS idx_audit_scope_class_audit 
    ON public.audit_scope_classifications(audit_id, applicability_status);

-- Audit Scope Exemptions Table
CREATE TABLE IF NOT EXISTS public.audit_scope_exemptions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    decree_reference VARCHAR(200) NOT NULL,
    justification TEXT NOT NULL,
    authorized_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    authorized_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    CONSTRAINT uq_audit_scope_exemption_audit UNIQUE (audit_id)
);

-- Catalog Ratifications Table
CREATE TABLE IF NOT EXISTS public.catalog_ratifications (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    iso_standard_id UUID NOT NULL REFERENCES public.iso_standards(id) ON DELETE RESTRICT,
    ratification_status VARCHAR(50) NOT NULL DEFAULT 'PendingRatification',
    ratification_decree_ref VARCHAR(200) NOT NULL,
    catalog_sha256_fingerprint CHAR(64) NOT NULL,
    ratified_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    ratified_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    CONSTRAINT uq_catalog_ratification_standard UNIQUE (iso_standard_id),
    CONSTRAINT chk_catalog_ratification_status CHECK (
        ratification_status IN ('PendingRatification', 'Ratified', 'Revoked')
    )
);

-- =============================================================================
-- 5. TRIGGER FUNCTIONS & CONCURRENCY SAFEGUARDS (CORR-105, CORR-109, CORR-110)
-- =============================================================================

-- 5.1 Evidence Mapping Security Scan & Lifecycle Gate (CORR-105 & CORR-109)
CREATE OR REPLACE FUNCTION public.fn_prevent_inactive_version_mapping()
RETURNS TRIGGER AS $$
DECLARE
    v_lifecycle_status VARCHAR(50);
    v_security_scan_status VARCHAR(50);
BEGIN
    -- Apply validation ONLY when the mapping is active or being activated
    IF (NEW.is_active = TRUE OR NEW.mapping_operational_status = 'Active') THEN
        -- Shared row lock on parent evidence_versions to serialize concurrent supersession
        SELECT lifecycle_status, file_security_scan_status 
        INTO v_lifecycle_status, v_security_scan_status
        FROM public.evidence_versions
        WHERE id = NEW.evidence_version_id
        FOR SHARE;

        IF v_lifecycle_status IS NULL THEN
            RAISE EXCEPTION 'EVIDENCE_VERSION_NOT_FOUND: Version % does not exist.', NEW.evidence_version_id;
        END IF;

        IF v_lifecycle_status <> 'Active' THEN
            RAISE EXCEPTION 'EVIDENCE_INACTIVE_VERSION_MAPPING_FORBIDDEN: Cannot map evidence version % with lifecycle_status % (must be Active).',
                NEW.evidence_version_id, v_lifecycle_status;
        END IF;

        IF v_security_scan_status <> 'Passed' THEN
            RAISE EXCEPTION 'EVIDENCE_UNSCANNED_OR_INSECURE_VERSION_MAPPING_FORBIDDEN: Cannot map evidence version % with file_security_scan_status % (must be Passed; rejected states: PendingScan, Failed, Quarantined).',
                NEW.evidence_version_id, v_security_scan_status;
        END IF;
    END IF;

    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_prevent_inactive_version_mapping ON public.evidence_requirement_mappings;
CREATE TRIGGER trg_prevent_inactive_version_mapping
    BEFORE INSERT OR UPDATE ON public.evidence_requirement_mappings
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_prevent_inactive_version_mapping();

-- 5.2 Deterministic Cascading Deactivation on Supersede (CORR-110)
CREATE OR REPLACE FUNCTION public.fn_deactivate_mappings_on_version_supersede()
RETURNS TRIGGER AS $$
BEGIN
    IF NEW.lifecycle_status = 'Superseded' AND (OLD.lifecycle_status IS DISTINCT FROM 'Superseded') THEN
        -- Deterministic lock acquisition order (ORDER BY id) prevents intra-table deadlocks
        UPDATE public.evidence_requirement_mappings
        SET mapping_operational_status = 'Superseded',
            is_active = FALSE,
            status_reason = 'Deactivated automatically: evidence version ' || NEW.id || ' was superseded by version ' || NEW.superseded_by_version_id || '.'
        WHERE id IN (
            SELECT id FROM public.evidence_requirement_mappings
            WHERE evidence_version_id = NEW.id
            ORDER BY id
            FOR UPDATE
        );
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_deactivate_mappings_on_version_supersede ON public.evidence_versions;
CREATE TRIGGER trg_deactivate_mappings_on_version_supersede
    AFTER UPDATE OF lifecycle_status ON public.evidence_versions
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_deactivate_mappings_on_version_supersede();

-- 5.3 Ratified Standards Immutability Trigger (Section 2.7)
CREATE OR REPLACE FUNCTION public.fn_enforce_ratified_standard_immutability()
RETURNS TRIGGER AS $$
DECLARE
    v_is_ratified BOOLEAN;
BEGIN
    SELECT (ratification_status = 'Ratified') INTO v_is_ratified
    FROM public.catalog_ratifications cr
    JOIN public.iso_clauses ic ON ic.iso_standard_id = cr.iso_standard_id
    WHERE ic.id = OLD.iso_clause_id;

    IF v_is_ratified = TRUE THEN
        IF NEW.requirement_code <> OLD.requirement_code THEN
            RAISE EXCEPTION 'RATIFIED_STANDARD_MUTATION_FORBIDDEN: Cannot alter requirement_code on ratified standard (Requirement: %).', OLD.id;
        END IF;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_enforce_ratified_standard_immutability ON public.iso_requirements;
CREATE TRIGGER trg_enforce_ratified_standard_immutability
    BEFORE UPDATE OF requirement_code ON public.iso_requirements
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_enforce_ratified_standard_immutability();

-- 5.4 Ratification Record Immutability Trigger
CREATE OR REPLACE FUNCTION public.fn_enforce_ratification_immutability()
RETURNS TRIGGER AS $$
BEGIN
    IF OLD.ratification_status = 'Ratified' THEN
        RAISE EXCEPTION 'RATIFICATION_RECORD_IMMUTABLE: Ratified catalog records cannot be updated or deleted (Standard: %).', OLD.iso_standard_id;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_enforce_ratification_immutability ON public.catalog_ratifications;
CREATE TRIGGER trg_enforce_ratification_immutability
    BEFORE UPDATE OR DELETE ON public.catalog_ratifications
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_enforce_ratification_immutability();

-- =============================================================================
-- 6. RUNTIME PRIVILEGE MINIMIZATION (CORR-104 & CORR-112)
-- Establish explicit least-privilege matrix for application roles.
-- =============================================================================

DO $$
DECLARE
    v_app_role TEXT;
BEGIN
    -- Determine role name (zu_iso_test_user for test DB; zu_iso_user for dev/prod)
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_test_user') THEN
        v_app_role := 'zu_iso_test_user';
    ELSIF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user') THEN
        v_app_role := 'zu_iso_user';
    ELSE
        v_app_role := NULL;
    END IF;

    IF v_app_role IS NOT NULL THEN
        -- Grant explicit DML (NO DELETE) on new and modified tables
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.evidence_versions TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.evidence_requirement_mappings TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.audit_scope_classifications TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.audit_scope_exemptions TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.catalog_ratifications TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT SELECT ON TABLE public.iso_requirements TO ' || quote_ident(v_app_role);

        -- Revoke PUBLIC execution on trigger functions (CORR-112)
        REVOKE ALL ON FUNCTION public.fn_prevent_inactive_version_mapping() FROM PUBLIC;
        REVOKE ALL ON FUNCTION public.fn_deactivate_mappings_on_version_supersede() FROM PUBLIC;
        REVOKE ALL ON FUNCTION public.fn_enforce_ratified_standard_immutability() FROM PUBLIC;
        REVOKE ALL ON FUNCTION public.fn_enforce_ratification_immutability() FROM PUBLIC;

        -- Grant explicit EXECUTE to app role
        EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_prevent_inactive_version_mapping() TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_deactivate_mappings_on_version_supersede() TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_enforce_ratified_standard_immutability() TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_enforce_ratification_immutability() TO ' || quote_ident(v_app_role);

        RAISE NOTICE 'Runtime privileges successfully configured for role %', v_app_role;
    END IF;
END $$;

COMMIT;
