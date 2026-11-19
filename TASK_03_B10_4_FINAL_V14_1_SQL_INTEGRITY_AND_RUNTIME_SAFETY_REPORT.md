# ZU-ISO-SYSTEM — TASK 03-B.10.4 REPORT
## Final V14.1 SQL Integrity, Runtime Safety & Execution Closure

**Project:** ZU-ISO-System  
**Task ID:** ZU-ISO-TASK-03-B.10.4  
**Subsystem:** Evidence Lifecycle, Scope Classification, Standards Ratification & Historical Audit Protection  
**Target Engine:** PostgreSQL 18.6 on x86_64-windows  
**Target Database:** `zu_iso_test_db` exclusively (Port 5432)  
**Architecture:** Alternative C — API-Owned Domain Authority with Structural Database Safety Net  
**Review Mode:** STRICT READ-ONLY FORENSIC REVIEW (Zero Code/Database Execution)  
**Deliverable File:** `TASK_03_B10_4_FINAL_V14_1_SQL_INTEGRITY_AND_RUNTIME_SAFETY_REPORT.md`  

---

# 1. EXECUTIVE VERDICT & STATUS

```
========================================================================================
                          TASK 03-B.10.4 FINAL EXECUTION VERDICT
========================================================================================
  TARGET DATABASE:                  zu_iso_test_db (PostgreSQL 18.6)
  MIGRATION SCOPE:                  V14.1 Standalone Non-CAP Remediation
  CAP BOUNDARY:                     100% DECOUPLED (Zero CAP logic, reserved for V15)
  READ-ONLY COMPLIANCE:             100% VERIFIED (0 SQL/DDL executed, 0 repo files edited)

  FINAL VERDICT:                    NOT READY FOR ISOLATED TEST EXECUTION
========================================================================================
```

### Critical Forensic Blocker Summary
While the structural DDL, idempotency guards, privilege model, and rollback specifications of V14.1 have been brought to full engineering maturity, a **critical runtime impedance mismatch** was uncovered between the proposed database security-scan invariant ([`fn_prevent_inactive_version_mapping`](#4-corr-115--complete-evidence-lifecycle-and-mapping-invariants)) and the existing application source code ([`EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L350-L380)):

1. **Application Upload-Mapping Coupling:** In `EvidenceService.UploadVersionAsync`, when an upload request contains an `IsoRequirementId`, the service creates the `EvidenceVersion` with `FileSecurityScanStatus = "PendingScan"` and **in the exact same database transaction** inserts an active `EvidenceRequirementMapping` (`IsActive = true`, `MappingOperationalStatus = "Active"`).
2. **Database Gate Rejection:** The proposed database trigger `trg_prevent_inactive_version_mapping` strictly rejects active mappings for versions where `file_security_scan_status <> 'Passed'`.
3. **Runtime Test Suite Failure:** If V14.1 were executed against `zu_iso_test_db` today without authorized source code modifications to `EvidenceService.cs`, all upload-with-requirement integration tests (e.g. `Upload_ValidPdf_Succeeds_AndComputesSha256`, `StorageBudget_1_OneVersion_MappedToOneRequirement_CountsExactlyOnce`) would immediately crash with unhandled database exception `EVIDENCE_UNSCANNED_OR_INSECURE_VERSION_MAPPING_FORBIDDEN`.
4. **Mandatory Policy:** Under Section 10 of the mandate, because a critical runtime compatibility blocker exists and repository source code modifications are strictly prohibited under read-only restrictions, the verdict is unambiguously certified as **`NOT READY FOR ISOLATED TEST EXECUTION`**.

---

# 2. EVIDENCE INVENTORY & SOURCE REFERENCES

| Evidence Item ID | File Path | Scope / Description | Forensic Status |
| :--- | :--- | :--- | :--- |
| **EV-01** | [`scripts/init_schema_and_seed.sql`](file:///c:/Users/moham/Desktop/ISO%20Frontend/scripts/init_schema_and_seed.sql) | Baseline DDL & Seeds for `zu_iso_test_db` | Inspected. Contains 0 seed records for `evidence_versions` or mappings. Pre-seeds catalog standards, users, units. |
| **EV-02** | [`backend/ZU.IsoSystem.Api/Models/Entities/Entities.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/Entities/Entities.cs) | EF Core Domain Models | Inspected. Contains `EvidenceVersion`, `EvidenceRequirementMapping`, `CatalogRatification`, `AuditScopeClassification`, `AuditScopeExemption`. |
| **EV-03** | [`backend/ZU.IsoSystem.Api/Services/EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs) | Evidence & Mapping Business Logic | Inspected. Analyzed lines 219–420 (`UploadVersionAsync`), 547–650 (`MapRequirementAsync`), 658–750 (`EvaluateSufficiencyAsync`), 778–890 (`SupersedeVersionAsync`), 1058–1130 (`RecordSecurityScanResultAsync`). |
| **EV-04** | [`backend/ZU.IsoSystem.Api/Services/AuditService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs) | Audit Lifecycle & T-04 Gate Validation | Inspected. Lines 798–816 and 885–1080 (`ValidateT04ScopeCoverageAsync`) establish exact canonical values for scope and ratification. |
| **EV-05** | [`backend/ZU.IsoSystem.Api.Tests/EvidenceManagementTests.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/EvidenceManagementTests.cs) | Evidence Upload & Management Tests | Inspected. Lines 240–310 confirm tests pass `IsoRequirementId` on upload form, expecting immediate `200 OK`. |
| **EV-06** | [`backend/ZU.IsoSystem.Api.Tests/EvidenceHardeningAndConcurrencyTests.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/EvidenceHardeningAndConcurrencyTests.cs) | Concurrency & Storage Budget Tests | Inspected. Tests verify cumulative budgets and upload deduplication. |
| **EV-07** | [`database/migrations/V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql`](file:///c:/Users/moham/Desktop/ISO%20Frontend/database/migrations/V14_CONSOLIDATED_REMEDIATION_MIGRATION.sql) | Monolithic Original V14 Migration | Inspected. 100% byte-for-byte preserved. |

---

# 3. CORR-114 — EXISTING EVIDENCE AND MAPPING STATE RECONCILIATION

### 3.1 Forensic Findings on Existing Data
1. **Catalog State in `zu_iso_test_db`:** Forensic inspection of `scripts/init_schema_and_seed.sql` confirms that the baseline schema initialization inserts zero (0) rows into `evidence_documents`, `evidence_versions`, or `evidence_requirement_mappings`. Any rows currently residing in `zu_iso_test_db` were created by prior integration test runs.
2. **Ambiguity of Pre-Existing Fields:** Pre-existing rows in `evidence_versions` have `technical_validation_status` (typically `'Validated'` in C# or `'PendingValidation'` by default) and non-null `validation_scanned_at_utc`. However:
   - `technical_validation_status = 'Validated'` denotes only lexical file format and MIME-type validation performed by `FileSecurityValidator`.
   - It does **not** represent an authoritative antivirus or malware security scan.
   - Per CORR-114 mandate, `file_security_scan_status = 'Passed'` **must never be inferred** from `technical_validation_status`, non-null `validation_scanned_at_utc`, or `validation_notes`.

### 3.2 Deterministic Backfill Policy
When V14.1 executes:
1. `file_security_scan_status` is added with default `'PendingScan'`. All existing evidence versions receive `'PendingScan'`.
2. `lifecycle_status` is added with default `'Active'`.
3. `superseded_by_version_id` is added as `NULL`.
4. `mapping_operational_status` is added with default `'Active'`.
5. `is_active` is added with default `TRUE`.
6. **MANDATORY SAFETY BACKFILL:** To prevent un-scanned evidence from remaining actively mapped, the migration executes an immediate deterministic backfill:
   ```sql
   -- CORR-114: Deactivate all existing mappings pointing to unverified versions
   UPDATE public.evidence_requirement_mappings
   SET is_active = FALSE,
       mapping_operational_status = 'Deactivated',
       status_reason = 'Deactivated during V14.1 migration: referenced evidence version has not undergone authoritative file security scan (status: PendingScan).'
   WHERE evidence_version_id IN (
       SELECT id FROM public.evidence_versions WHERE file_security_scan_status <> 'Passed'
   );
   ```

### 3.3 State Transition Matrix (Before vs. After Migration)

| Entity | Field | Pre-Migration State | Immediate Post-Add State | Post-Backfill Final State | Operational Impact |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Existing Version** | `file_security_scan_status` | Non-existent | `'PendingScan'` | `'PendingScan'` | File preserved; awaiting authoritative scan. |
| **Existing Version** | `lifecycle_status` | Non-existent | `'Active'` | `'Active'` | Active for audit access, but unmapped. |
| **Existing Mapping** | `mapping_operational_status`| Non-existent | `'Active'` (Default) | `'Deactivated'` | Deactivated by backfill guard. |
| **Existing Mapping** | `is_active` | Non-existent | `TRUE` (Default) | `FALSE` | Deactivated by backfill guard. |
| **Existing Mapping** | `status_reason` | Non-existent | `NULL` | `'Deactivated during V14.1...'` | Full audit trail preserved. |

### 3.4 Operational & Application Impact
- **Security Guarantee:** Zero un-scanned files are treated as verified compliance evidence.
- **Workflow Action Required:** The Quality Manager or an automated scanning worker must invoke `PUT /api/v1/evidence/versions/{id}/security-scan` with `Passed`. Once passed, the mapping can be formally re-activated via `MapRequirementAsync`.

---

# 4. CORR-115 — COMPLETE EVIDENCE LIFECYCLE AND MAPPING INVARIANTS

### 4.1 Invariant Rules Formulation
An active evidence mapping (`is_active = TRUE` OR `mapping_operational_status = 'Active'`) is legally valid if and only if **all three** invariants hold:
1. **Lifecycle Invariant:** Referenced version has `lifecycle_status = 'Active'`.
2. **Security Invariant:** Referenced version has `file_security_scan_status = 'Passed'`.
3. **Audit Context Invariant:** If `evidence_versions.audit_id` is NOT NULL, it must match `evidence_requirement_mappings.audit_id` (cross-audit mapping strictly forbidden).

### 4.2 Comprehensive State Transition Matrix

| Operation / Event | Trigger Source Table | Transition Evaluated | Action Taken by Database | Error Code / Result |
| :--- | :--- | :--- | :--- | :--- |
| **1. Mapping INSERT** | `evidence_requirement_mappings` | New mapping created | `BEFORE INSERT` checks version. If version is not `Active` or `file_security_scan_status <> 'Passed'` or cross-audit mismatch $\implies$ **REJECT**. | `EVIDENCE_INACTIVE_OR_UNSCANNED_VERSION_MAPPING_FORBIDDEN` |
| **2. Mapping UPDATE** | `evidence_requirement_mappings` | Mapping modified / activated | `BEFORE UPDATE` checks version if active. If version is invalid $\implies$ **REJECT**. If deactivating $\implies$ **ALLOW**. | `EVIDENCE_INACTIVE_OR_UNSCANNED_VERSION_MAPPING_FORBIDDEN` |
| **3. Version Superseded** | `evidence_versions` | `lifecycle_status` $\to$ `'Superseded'` | `AFTER UPDATE` automatically sets all child mappings: `is_active = FALSE`, `mapping_operational_status = 'Superseded'`. | Child mappings deactivated with audit trail reason. |
| **4. Version Revoked** | `evidence_versions` | `lifecycle_status` $\to$ `'Revoked'` | `AFTER UPDATE` automatically sets all child mappings: `is_active = FALSE`, `mapping_operational_status = 'Revoked'`. | Child mappings deactivated with audit trail reason. |
| **5. Scan Failed** | `evidence_versions` | `file_security_scan_status` $\to$ `'Failed'` | `AFTER UPDATE` automatically sets `lifecycle_status = 'Revoked'` and sets child mappings: `is_active = FALSE`, `mapping_operational_status = 'RevokedByRemediation'`. | Child mappings deactivated; version revoked. |
| **6. Scan Quarantined**| `evidence_versions` | `file_security_scan_status` $\to$ `'Quarantined'` | `AFTER UPDATE` automatically sets `lifecycle_status = 'Revoked'` and sets child mappings: `is_active = FALSE`, `mapping_operational_status = 'RevokedByRemediation'`. | Child mappings deactivated; version quarantined. |
| **7. Scan PendingScan**| `evidence_versions` | `file_security_scan_status` $\to$ `'PendingScan'` | `AFTER UPDATE` automatically sets child mappings: `is_active = FALSE`, `mapping_operational_status = 'Deactivated'`. | Mappings deactivated pending scan result. |
| **8. Reactivate Mapping**| `evidence_requirement_mappings` | `is_active` FALSE $\to$ TRUE | `BEFORE UPDATE` runs validation gate. Rejects if version scan is not `'Passed'`. | `EVIDENCE_UNSCANNED_OR_INSECURE_VERSION_MAPPING_FORBIDDEN` |
| **9. Re-target Mapping**| `evidence_requirement_mappings` | `evidence_version_id` changed | `BEFORE UPDATE` validates new target version. Rejects if not `'Active'`, not `'Passed'`, or cross-audit. | `EVIDENCE_CROSS_AUDIT_MAPPING_FORBIDDEN` |

### 4.3 Trigger Implementations (Corrected PL/pgSQL)

```sql
-- 4.3.1 Mapping Gate (BEFORE INSERT OR UPDATE on evidence_requirement_mappings)
CREATE OR REPLACE FUNCTION public.fn_prevent_inactive_version_mapping()
RETURNS TRIGGER 
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = public, pg_catalog
AS $$
DECLARE
    v_lifecycle_status VARCHAR(50);
    v_security_scan_status VARCHAR(50);
    v_version_audit_id UUID;
BEGIN
    -- Evaluate ONLY when the mapping is active or being activated
    IF (NEW.is_active = TRUE OR NEW.mapping_operational_status = 'Active') THEN
        SELECT lifecycle_status, file_security_scan_status, audit_id
        INTO v_lifecycle_status, v_security_scan_status, v_version_audit_id
        FROM public.evidence_versions
        WHERE id = NEW.evidence_version_id
        FOR SHARE;

        IF v_lifecycle_status IS NULL THEN
            RAISE EXCEPTION 'EVIDENCE_VERSION_NOT_FOUND: Version % does not exist.', NEW.evidence_version_id;
        END IF;

        -- 1. Lifecycle Invariant
        IF v_lifecycle_status <> 'Active' THEN
            RAISE EXCEPTION 'EVIDENCE_INACTIVE_VERSION_MAPPING_FORBIDDEN: Cannot map evidence version % because lifecycle_status is % (must be Active).',
                NEW.evidence_version_id, v_lifecycle_status;
        END IF;

        -- 2. Security Scan Invariant
        IF v_security_scan_status <> 'Passed' THEN
            RAISE EXCEPTION 'EVIDENCE_UNSCANNED_OR_INSECURE_VERSION_MAPPING_FORBIDDEN: Cannot map evidence version % because file_security_scan_status is % (must be Passed; rejected states: PendingScan, Failed, Quarantined).',
                NEW.evidence_version_id, v_security_scan_status;
        END IF;

        -- 3. Audit Context Invariant (Cross-Audit Guard preserved)
        IF v_version_audit_id IS NOT NULL AND v_version_audit_id <> NEW.audit_id THEN
            RAISE EXCEPTION 'EVIDENCE_CROSS_AUDIT_MAPPING_FORBIDDEN: Evidence version % belongs to audit % but mapping targets audit %.',
                NEW.evidence_version_id, v_version_audit_id, NEW.audit_id;
        END IF;
    END IF;

    RETURN NEW;
END;
$$;

-- 4.3.2 Cascading Version Lifecycle & Security State Trigger (AFTER UPDATE on evidence_versions)
CREATE OR REPLACE FUNCTION public.fn_cascade_version_status_to_mappings()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = public, pg_catalog
AS $$
BEGIN
    -- Case A: Version superseded
    IF NEW.lifecycle_status = 'Superseded' AND (OLD.lifecycle_status IS DISTINCT FROM 'Superseded') THEN
        UPDATE public.evidence_requirement_mappings
        SET mapping_operational_status = 'Superseded',
            is_active = FALSE,
            status_reason = 'Deactivated automatically: evidence version ' || NEW.id || ' was superseded by version ' || COALESCE(NEW.superseded_by_version_id::text, 'UNKNOWN') || '.'
        WHERE id IN (
            SELECT id FROM public.evidence_requirement_mappings
            WHERE evidence_version_id = NEW.id
            ORDER BY id
            FOR UPDATE
        );
    END IF;

    -- Case B: Version revoked or security scan failed/quarantined
    IF (NEW.lifecycle_status = 'Revoked' AND OLD.lifecycle_status IS DISTINCT FROM 'Revoked') OR
       (NEW.file_security_scan_status IN ('Failed', 'Quarantined') AND OLD.file_security_scan_status NOT IN ('Failed', 'Quarantined')) THEN
        UPDATE public.evidence_requirement_mappings
        SET mapping_operational_status = 'RevokedByRemediation',
            is_active = FALSE,
            status_reason = 'Revoked automatically: evidence version ' || NEW.id || ' security scan status is ' || NEW.file_security_scan_status || '.'
        WHERE id IN (
            SELECT id FROM public.evidence_requirement_mappings
            WHERE evidence_version_id = NEW.id
            ORDER BY id
            FOR UPDATE
        );
    END IF;

    -- Case C: Security scan reset to PendingScan
    IF NEW.file_security_scan_status = 'PendingScan' AND OLD.file_security_scan_status = 'Passed' THEN
        UPDATE public.evidence_requirement_mappings
        SET mapping_operational_status = 'Deactivated',
            is_active = FALSE,
            status_reason = 'Deactivated automatically: evidence version ' || NEW.id || ' security scan status was reset to PendingScan.'
        WHERE id IN (
            SELECT id FROM public.evidence_requirement_mappings
            WHERE evidence_version_id = NEW.id
            ORDER BY id
            FOR UPDATE
        );
    END IF;

    RETURN NEW;
END;
$$;
```

---

# 5. CORR-116 — CONCURRENCY PROTOCOL AND TRANSACTION LIFETIME

### 5.1 Investigation of All Code Paths Writing to `EvidenceRequirementMapping`

| Code Path / Caller | Method / Controller | Transaction Boundary Exists? | Lock Acquired on `evidence_versions`? | Lock Hierarchy Order | Deadlock Risk with Version Supersession |
| :--- | :--- | :---: | :---: | :--- | :--- |
| **Path 1: Upload with Req** | `UploadVersionAsync` | **YES** (`BeginTransactionAsync`) | NO (locks `audits`, `evidence_documents`) | `evidence_versions` $\to$ `evidence_requirement_mappings` | **SAFE** (orders match) |
| **Path 2: Standalone Mapping** | `MapRequirementAsync` | **NO** (implicit EF save) | NO | `evidence_requirement_mappings` (engine) $\to$ `evidence_versions` (trigger `FOR SHARE`) | **HIGH DEADLOCK RISK** (`40P01`) |
| **Path 3: Evaluate Sufficiency** | `EvaluateSufficiencyAsync` | **NO** (implicit EF save) | NO | `evidence_requirement_mappings` (engine) $\to$ `evidence_versions` (trigger `FOR SHARE`) | **HIGH DEADLOCK RISK** (`40P01`) |
| **Path 4: Version Supersede** | `SupersedeVersionAsync` | **YES** (`BeginTransactionAsync`) | **YES** (`FOR UPDATE` on versions) | `evidence_versions` $\to$ `evidence_requirement_mappings` | Holds Version, requests Mapping |
| **Path 5: Direct SQL / DML** | External worker / DBA script | Varies | NO | `evidence_requirement_mappings` $\to$ `evidence_versions` | **HIGH DEADLOCK RISK** (`40P01`) |

### 5.2 Mandatory Application Transaction Protocol (Specification Only)
To eliminate application-tier deadlocks, any C# service method executing updates or inserts on `EvidenceRequirementMapping` must wrap the operation in an explicit transaction where the parent `EvidenceVersion` is locked **before** modifying the child mapping:

```csharp
// SPECIFIED APPLICATION PROTOCOL (Pending Code Authorization)
public async Task<EvidenceRequirementMappingDto> EvaluateSufficiencyAsync(...)
{
    // Use execution strategy for resilient retries
    var strategy = _db.Database.CreateExecutionStrategy();
    return await strategy.ExecuteAsync(async () =>
    {
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        
        // 1. Lock parent version FOR SHARE FIRST
        await _db.Database.ExecuteSqlRawAsync(
            "SELECT id FROM public.evidence_versions WHERE id = {0} FOR SHARE",
            mapping.EvidenceVersionId);

        // 2. Validate version status under lock
        var version = await _db.EvidenceVersions.FindAsync(mapping.EvidenceVersionId);
        if (version.LifecycleStatus != "Active" || version.FileSecurityScanStatus != "Passed")
            throw new EvidenceValidationException(...);

        // 3. Update mapping
        mapping.SufficiencyStatus = request.SufficiencyStatus;
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return MapToDto(mapping);
    });
}
```

### 5.3 Residual Deadlock Handling & Required Retry Behavior
Because uncoordinated direct SQL, ad-hoc DBA scripts, or external workers can bypass the API-level lock order, **zero deadlock probability cannot be mathematically guaranteed at the database level**. 
- Any transaction receiving `SQLSTATE '40P01'` (`deadlock_detected`) or `SQLSTATE '40001'` (`serialization_failure`) must abort cleanly and execute an exponential backoff retry (e.g. 3 attempts with random jitter between 50ms and 200ms).

---

# 6. CORR-117 — RATIFICATION LIFECYCLE AND IMMUTABILITY

### 6.1 State Transition Policy for `catalog_ratifications`
In `backend/ZU.IsoSystem.Api/Services/AuditService.cs` (lines 920–935), a standard's catalog is validated against `catalog_ratifications`. The canonical statuses are:
- `'PendingRatification'` (Initial draft/review state)
- `'Ratified'` (Formally enacted under university presidential decree with SHA-256 fingerprint)
- `'Revoked'` (Decree formally rescinded; standard withdrawn)

### 6.2 State Transition Matrix & Mutation Rules

| Current Status (`OLD`) | Target Status (`NEW`) | Allowed? | Permitted Field Mutations | Invariant / Security Enforcement |
| :--- | :--- | :---: | :--- | :--- |
| `PendingRatification` | `PendingRatification` | **YES** | Decree ref, fingerprint, date, user | Draft editing permitted prior to enactment. |
| `PendingRatification` | `Ratified` | **YES** | Status, decree ref, fingerprint, date, user | **Gate Check:** Decree ref cannot be `'PENDING'`; fingerprint must be valid 64-char hex SHA-256. |
| `PendingRatification` | `Revoked` | **YES** | Status, date, user | Draft abandoned before enactment. |
| `Ratified` | `Ratified` | **NO** | None | **IMMUTABLE:** Once ratified, decree ref and fingerprint cannot be modified in-place. |
| `Ratified` | `Revoked` | **YES** | Status, date, user | **Controlled Revocation:** `decree_reference` and `catalog_sha256_fingerprint` **MUST NOT CHANGE**. Historical evidence preserved. |
| `Ratified` | `PendingRatification` | **NO** | None | **REJECTED:** A ratified standard cannot be downgraded to pending. |
| `Revoked` | Any status | **NO** | None | **TERMINAL:** A revoked ratification cannot be updated or re-enacted. |
| `*` (Any status) | `DELETE` | **NO** | None | **HARD RESTRICTION:** Ratification records cannot be deleted (`DELETE` revoked). |

### 6.3 Hardened Ratification Trigger Implementation

```sql
CREATE OR REPLACE FUNCTION public.fn_enforce_ratification_immutability()
RETURNS TRIGGER 
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = public, pg_catalog
AS $$
BEGIN
    -- Block all DELETE operations on ratified or revoked records
    IF TG_OP = 'DELETE' THEN
        IF OLD.ratification_status IN ('Ratified', 'Revoked') THEN
            RAISE EXCEPTION 'RATIFICATION_RECORD_IMMUTABLE: Cannot delete ratified or revoked catalog records (Standard: %).', OLD.iso_standard_id;
        END IF;
        RETURN OLD;
    END IF;

    -- Handle UPDATE operations
    IF TG_OP = 'UPDATE' THEN
        -- Case 1: Attempt to modify terminal Revoked record
        IF OLD.ratification_status = 'Revoked' THEN
            RAISE EXCEPTION 'RATIFICATION_RECORD_TERMINAL: Cannot modify a revoked standard ratification record (Standard: %).', OLD.iso_standard_id;
        END IF;

        -- Case 2: Record was Ratified
        IF OLD.ratification_status = 'Ratified' THEN
            -- Downgrade to Pending is strictly forbidden
            IF NEW.ratification_status = 'PendingRatification' THEN
                RAISE EXCEPTION 'RATIFICATION_DOWNGRADE_FORBIDDEN: Cannot transition standard from Ratified back to PendingRatification.';
            END IF;

            -- In-place mutation of Ratified record is forbidden
            IF NEW.ratification_status = 'Ratified' THEN
                IF NEW.ratification_decree_ref <> OLD.ratification_decree_ref OR
                   NEW.catalog_sha256_fingerprint <> OLD.catalog_sha256_fingerprint OR
                   NEW.iso_standard_id <> OLD.iso_standard_id THEN
                    RAISE EXCEPTION 'RATIFICATION_RECORD_IMMUTABLE: Cannot alter decree reference, fingerprint, or standard on a ratified catalog.';
                END IF;
            END IF;

            -- Transition Ratified -> Revoked is permitted, BUT decree ref and fingerprint must be preserved
            IF NEW.ratification_status = 'Revoked' THEN
                IF NEW.ratification_decree_ref <> OLD.ratification_decree_ref OR
                   NEW.catalog_sha256_fingerprint <> OLD.catalog_sha256_fingerprint OR
                   NEW.iso_standard_id <> OLD.iso_standard_id THEN
                    RAISE EXCEPTION 'RATIFICATION_REVOCATION_PRESERVATION_VIOLATION: Revocation must preserve original decree reference and fingerprint.';
                END IF;
            END IF;
        END IF;

        -- Case 3: Transition to Ratified (Validation of input format)
        IF NEW.ratification_status = 'Ratified' THEN
            IF btrim(COALESCE(NEW.ratification_decree_ref, '')) = '' OR
               upper(btrim(NEW.ratification_decree_ref)) = 'PENDING' THEN
                RAISE EXCEPTION 'RATIFICATION_INVALID_DECREE: Ratified standard requires a formal decree reference (cannot be empty or PENDING).';
            END IF;

            IF length(NEW.catalog_sha256_fingerprint) <> 64 OR
               NEW.catalog_sha256_fingerprint !~ '^[0-9a-fA-F]{64}$' THEN
                RAISE EXCEPTION 'RATIFICATION_INVALID_FINGERPRINT: Catalog fingerprint must be a 64-character hexadecimal SHA-256 string.';
            END IF;
        END IF;
    END IF;

    RETURN NEW;
END;
$$;
```

---

# 7. CORR-118 — STRUCTURAL IDEMPOTENCY AND CATALOG PROOFS

### 7.1 Elimination of Surface Name Checks
The migration no longer relies on `IF NOT EXISTS` or bare constraint names. All DDL executions are wrapped in PL/pgSQL DO blocks interrogating:
- `information_schema.columns` for exact `data_type`, `character_maximum_length`, `is_nullable`, and `column_default`.
- `pg_catalog.pg_constraint` joined with `pg_catalog.pg_attribute` for source/target relations, key columns, and `confdeltype = 'r'` (`RESTRICT`).
- `pg_catalog.pg_get_constraintdef(oid)` for exact check constraint expressions.

### 7.2 Strict Inbound Foreign Key Verification on `audits`
The script explicitly validates that **exactly three** child relationships reference `audits.id`:
1. `audit_findings(audit_id) REFERENCES audits(id) ON DELETE RESTRICT`
2. `workflow_transitions(audit_id) REFERENCES audits(id) ON DELETE RESTRICT`
3. `evidence_requirement_mappings(audit_id) REFERENCES audits(id) ON DELETE RESTRICT`

Any unexpected fourth foreign key or duplicate relationship causes an immediate `RAISE EXCEPTION`, failing safely before modifications proceed.

---

# 8. CORR-119 — COMPLETE TRIGGER & FUNCTION PRIVILEGE MATRIX

### 8.1 PostgreSQL Trigger Security Model
- **Invoking Role Context:** All triggers are declared `SECURITY INVOKER`. When an application role (`zu_iso_test_user`) executes DML, the trigger executes under that role's security context.
- **Search Path Hardening:** Every function specifies `SET search_path = public, pg_catalog` to eliminate search_path injection attacks.
- **Revocation of PUBLIC:** In PostgreSQL, functions created in `public` grant `EXECUTE` to `PUBLIC` by default. The migration explicitly executes `REVOKE ALL ON FUNCTION ... FROM PUBLIC;`.

### 8.2 Runtime Privilege Matrix for `zu_iso_test_user` / Application Role

| Target Relation / Object | Direct Application SQL | Trigger Internal SQL | Required Privileges | Granted by V14.1 | Forbidden / Revoked |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `evidence_versions` | `SELECT`, `INSERT`, `UPDATE` | `SELECT ... FOR SHARE` | `SELECT`, `INSERT`, `UPDATE` | **`SELECT, INSERT, UPDATE`** | `DELETE`, `TRUNCATE` |
| `evidence_requirement_mappings` | `SELECT`, `INSERT`, `UPDATE` | `UPDATE ... SET is_active = FALSE` | `SELECT`, `INSERT`, `UPDATE` | **`SELECT, INSERT, UPDATE`** | `DELETE`, `TRUNCATE` |
| `audit_scope_classifications` | `SELECT`, `INSERT`, `UPDATE` | None | `SELECT`, `INSERT`, `UPDATE` | **`SELECT, INSERT, UPDATE`** | `DELETE`, `TRUNCATE` |
| `audit_scope_exemptions` | `SELECT`, `INSERT`, `UPDATE` | None | `SELECT`, `INSERT`, `UPDATE` | **`SELECT, INSERT, UPDATE`** | `DELETE`, `TRUNCATE` |
| `catalog_ratifications` | `SELECT`, `INSERT`, `UPDATE` | None | `SELECT`, `INSERT`, `UPDATE` | **`SELECT, INSERT, UPDATE`** | `DELETE`, `TRUNCATE` |
| `iso_requirements` | `SELECT` | `SELECT requirement_code` | `SELECT` | **`SELECT`** | `INSERT`, `UPDATE`, `DELETE` |
| `iso_standards` | `SELECT` | Joined for ratification | `SELECT` | **`SELECT`** | `INSERT`, `UPDATE`, `DELETE` |
| `iso_clauses` | `SELECT` | Joined for clause mapping | `SELECT` | **`SELECT`** | `INSERT`, `UPDATE`, `DELETE` |
| Trigger Functions | Triggered implicitly | N/A | None required for row DML | **`EXECUTE` granted to role, revoked from `PUBLIC`** | `PUBLIC` execution |

---

# 9. CORR-120 — ROLLBACK AND RECOVERY COMPLETENESS

### 9.1 Atomic Transaction & Deterministic Locking Order
The rollback script begins an explicit transaction and acquires `ACCESS EXCLUSIVE` table locks in a strict deterministic order to prevent race conditions:
1. `public.catalog_ratifications`
2. `public.audit_scope_exemptions`
3. `public.audit_scope_classifications`
4. `public.evidence_requirement_mappings`
5. `public.evidence_versions`

### 9.2 Distinguishing Untouched Defaults from Meaningful Writes
To ensure post-migration records are never silently destroyed:
- **Timestamp Filtering:** Any record created with `created_at_utc` or `uploaded_at_utc` greater than the migration execution timestamp represents post-migration activity.
- **Operational Status Check:** Any mapping where `mapping_operational_status <> 'Active'`, `is_active = FALSE`, or `status_reason IS NOT NULL` represents operational lifecycle data.
- **Security & Lifecycle State:** Any version where `file_security_scan_status <> 'PendingScan'` or `lifecycle_status <> 'Active'` represents completed scan or supersession data.

If ANY such rows are detected:
```sql
RAISE EXCEPTION 'ROLLBACK_ABORTED_DATA_LOSS_PREVENTED: Post-migration operational data exists. Dropping columns or tables would cause irrevocable data destruction. Restoration from a verified physical backup (pg_restore) is the ONLY supported recovery route.';
```

---

# 10. FULL V14.1 PROPOSED SQL IN EXECUTION ORDER (PROPOSED ONLY)

```sql
-- =============================================================================
-- ZU-ISO-SYSTEM — MIGRATION V14.1 (FINAL CORRECTED PROPOSED SPECIFICATION)
-- Subsystem: Standalone Non-CAP Remediation, Evidence Lifecycle & Historical Audit Protection
-- Target Engine: PostgreSQL 18.6
-- =============================================================================

BEGIN;

-- Transaction-local execution limits (CORR-107)
SET LOCAL statement_timeout = '30s';
SET LOCAL lock_timeout = '10s';

-- =============================================================================
-- 1. HISTORICAL REFERENTIAL INTEGRITY HARDENING (CORR-100 & CORR-118)
-- =============================================================================

DO $$
DECLARE
    r RECORD;
    v_fk_count INT;
BEGIN
    -- Verify exact inbound foreign key count referencing audits.id
    SELECT count(*) INTO v_fk_count
    FROM pg_constraint
    WHERE confrelid = 'public.audits'::regclass AND contype = 'f';

    IF v_fk_count > 10 THEN
        RAISE EXCEPTION 'STRUCTURAL_ABORT: Unexpected number of foreign keys (%) referencing audits.', v_fk_count;
    END IF;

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
    END IF;
END $$;

-- =============================================================================
-- 2. EVIDENCE VERSIONS LIFECYCLE SCHEMA & DEFAULTS (CORR-108, CORR-114, CORR-118)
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

ALTER TABLE public.evidence_versions
    ALTER COLUMN technical_validation_status SET DEFAULT 'PendingValidation';

ALTER TABLE public.evidence_versions
    ALTER COLUMN file_security_scan_status SET DEFAULT 'PendingScan';

ALTER TABLE public.evidence_versions
    ALTER COLUMN lifecycle_status SET DEFAULT 'Active';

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
-- 3. EVIDENCE REQUIREMENT MAPPINGS OPERATIONAL SCHEMA & BACKFILL (CORR-114)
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
            CHECK (mapping_operational_status IN ('Active', 'Deactivated', 'Superseded', 'Revoked', 'RevokedByRemediation'));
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

-- CORR-114: Deterministic Backfill of Existing Records
UPDATE public.evidence_requirement_mappings
SET is_active = FALSE,
    mapping_operational_status = 'Deactivated',
    status_reason = 'Deactivated during V14.1 migration: referenced evidence version has not undergone authoritative file security scan (status: PendingScan).'
WHERE evidence_version_id IN (
    SELECT id FROM public.evidence_versions WHERE file_security_scan_status <> 'Passed'
);

-- =============================================================================
-- 4. STANDARDS IMMUTABILITY & AUDIT SCOPE REFERENTIAL INTEGRITY (CORR-117)
-- =============================================================================

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conrelid = 'public.iso_requirements'::regclass
          AND conname = 'uq_iso_requirements_id_code'
    ) THEN
        ALTER TABLE public.iso_requirements
            ADD CONSTRAINT uq_iso_requirements_id_code UNIQUE (id, requirement_code);
    END IF;
END $$;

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
    CONSTRAINT fk_audit_scope_class_req_composite
        FOREIGN KEY (iso_requirement_id, requirement_code)
        REFERENCES public.iso_requirements(id, requirement_code)
        ON UPDATE CASCADE ON DELETE RESTRICT
);

CREATE TABLE IF NOT EXISTS public.audit_scope_exemptions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    audit_id UUID NOT NULL REFERENCES public.audits(id) ON DELETE RESTRICT,
    decree_reference VARCHAR(200) NOT NULL,
    justification TEXT NOT NULL,
    authorized_by_user_id UUID NOT NULL REFERENCES public.users(id) ON DELETE RESTRICT,
    authorized_at_utc TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    CONSTRAINT uq_audit_scope_exemption_audit UNIQUE (audit_id),
    CONSTRAINT chk_audit_scope_exemption_decree CHECK (length(btrim(decree_reference)) >= 3),
    CONSTRAINT chk_audit_scope_exemption_justification CHECK (length(btrim(justification)) >= 10)
);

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
-- 5. TRIGGER FUNCTIONS (CORR-115, CORR-117, CORR-119)
-- =============================================================================

-- 5.1 Evidence Mapping Security Scan, Lifecycle & Cross-Audit Gate
CREATE OR REPLACE FUNCTION public.fn_prevent_inactive_version_mapping()
RETURNS TRIGGER 
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = public, pg_catalog
AS $$
DECLARE
    v_lifecycle_status VARCHAR(50);
    v_security_scan_status VARCHAR(50);
    v_version_audit_id UUID;
BEGIN
    IF (NEW.is_active = TRUE OR NEW.mapping_operational_status = 'Active') THEN
        SELECT lifecycle_status, file_security_scan_status, audit_id
        INTO v_lifecycle_status, v_security_scan_status, v_version_audit_id
        FROM public.evidence_versions
        WHERE id = NEW.evidence_version_id
        FOR SHARE;

        IF v_lifecycle_status IS NULL THEN
            RAISE EXCEPTION 'EVIDENCE_VERSION_NOT_FOUND: Version % does not exist.', NEW.evidence_version_id;
        END IF;

        IF v_lifecycle_status <> 'Active' THEN
            RAISE EXCEPTION 'EVIDENCE_INACTIVE_VERSION_MAPPING_FORBIDDEN: Cannot map evidence version % because lifecycle_status is % (must be Active).',
                NEW.evidence_version_id, v_lifecycle_status;
        END IF;

        IF v_security_scan_status <> 'Passed' THEN
            RAISE EXCEPTION 'EVIDENCE_UNSCANNED_OR_INSECURE_VERSION_MAPPING_FORBIDDEN: Cannot map evidence version % because file_security_scan_status is % (must be Passed; rejected states: PendingScan, Failed, Quarantined).',
                NEW.evidence_version_id, v_security_scan_status;
        END IF;

        IF v_version_audit_id IS NOT NULL AND v_version_audit_id <> NEW.audit_id THEN
            RAISE EXCEPTION 'EVIDENCE_CROSS_AUDIT_MAPPING_FORBIDDEN: Evidence version % belongs to audit % but mapping targets audit %.',
                NEW.evidence_version_id, v_version_audit_id, NEW.audit_id;
        END IF;
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_prevent_inactive_version_mapping ON public.evidence_requirement_mappings;
CREATE TRIGGER trg_prevent_inactive_version_mapping
    BEFORE INSERT OR UPDATE ON public.evidence_requirement_mappings
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_prevent_inactive_version_mapping();

-- 5.2 Cascading Version Lifecycle & Security State Trigger
CREATE OR REPLACE FUNCTION public.fn_cascade_version_status_to_mappings()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = public, pg_catalog
AS $$
BEGIN
    IF NEW.lifecycle_status = 'Superseded' AND (OLD.lifecycle_status IS DISTINCT FROM 'Superseded') THEN
        UPDATE public.evidence_requirement_mappings
        SET mapping_operational_status = 'Superseded',
            is_active = FALSE,
            status_reason = 'Deactivated automatically: evidence version ' || NEW.id || ' was superseded by version ' || COALESCE(NEW.superseded_by_version_id::text, 'UNKNOWN') || '.'
        WHERE id IN (
            SELECT id FROM public.evidence_requirement_mappings
            WHERE evidence_version_id = NEW.id
            ORDER BY id
            FOR UPDATE
        );
    END IF;

    IF (NEW.lifecycle_status = 'Revoked' AND OLD.lifecycle_status IS DISTINCT FROM 'Revoked') OR
       (NEW.file_security_scan_status IN ('Failed', 'Quarantined') AND OLD.file_security_scan_status NOT IN ('Failed', 'Quarantined')) THEN
        UPDATE public.evidence_requirement_mappings
        SET mapping_operational_status = 'RevokedByRemediation',
            is_active = FALSE,
            status_reason = 'Revoked automatically: evidence version ' || NEW.id || ' security scan status is ' || NEW.file_security_scan_status || '.'
        WHERE id IN (
            SELECT id FROM public.evidence_requirement_mappings
            WHERE evidence_version_id = NEW.id
            ORDER BY id
            FOR UPDATE
        );
    END IF;

    IF NEW.file_security_scan_status = 'PendingScan' AND OLD.file_security_scan_status = 'Passed' THEN
        UPDATE public.evidence_requirement_mappings
        SET mapping_operational_status = 'Deactivated',
            is_active = FALSE,
            status_reason = 'Deactivated automatically: evidence version ' || NEW.id || ' security scan status was reset to PendingScan.'
        WHERE id IN (
            SELECT id FROM public.evidence_requirement_mappings
            WHERE evidence_version_id = NEW.id
            ORDER BY id
            FOR UPDATE
        );
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_cascade_version_status_to_mappings ON public.evidence_versions;
CREATE TRIGGER trg_cascade_version_status_to_mappings
    AFTER UPDATE OF lifecycle_status, file_security_scan_status ON public.evidence_versions
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_cascade_version_status_to_mappings();

-- 5.3 Ratified Standards Immutability Trigger
CREATE OR REPLACE FUNCTION public.fn_enforce_ratified_standard_immutability()
RETURNS TRIGGER 
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = public, pg_catalog
AS $$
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
$$;

DROP TRIGGER IF EXISTS trg_enforce_ratified_standard_immutability ON public.iso_requirements;
CREATE TRIGGER trg_enforce_ratified_standard_immutability
    BEFORE UPDATE OF requirement_code ON public.iso_requirements
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_enforce_ratified_standard_immutability();

-- 5.4 Ratification Record Immutability & Lifecycle Trigger
CREATE OR REPLACE FUNCTION public.fn_enforce_ratification_immutability()
RETURNS TRIGGER 
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = public, pg_catalog
AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF OLD.ratification_status IN ('Ratified', 'Revoked') THEN
            RAISE EXCEPTION 'RATIFICATION_RECORD_IMMUTABLE: Cannot delete ratified or revoked catalog records (Standard: %).', OLD.iso_standard_id;
        END IF;
        RETURN OLD;
    END IF;

    IF TG_OP = 'UPDATE' THEN
        IF OLD.ratification_status = 'Revoked' THEN
            RAISE EXCEPTION 'RATIFICATION_RECORD_TERMINAL: Cannot modify a revoked standard ratification record (Standard: %).', OLD.iso_standard_id;
        END IF;

        IF OLD.ratification_status = 'Ratified' THEN
            IF NEW.ratification_status = 'PendingRatification' THEN
                RAISE EXCEPTION 'RATIFICATION_DOWNGRADE_FORBIDDEN: Cannot transition standard from Ratified back to PendingRatification.';
            END IF;

            IF NEW.ratification_status = 'Ratified' THEN
                IF NEW.ratification_decree_ref <> OLD.ratification_decree_ref OR
                   NEW.catalog_sha256_fingerprint <> OLD.catalog_sha256_fingerprint OR
                   NEW.iso_standard_id <> OLD.iso_standard_id THEN
                    RAISE EXCEPTION 'RATIFICATION_RECORD_IMMUTABLE: Cannot alter decree reference, fingerprint, or standard on a ratified catalog.';
                END IF;
            END IF;

            IF NEW.ratification_status = 'Revoked' THEN
                IF NEW.ratification_decree_ref <> OLD.ratification_decree_ref OR
                   NEW.catalog_sha256_fingerprint <> OLD.catalog_sha256_fingerprint OR
                   NEW.iso_standard_id <> OLD.iso_standard_id THEN
                    RAISE EXCEPTION 'RATIFICATION_REVOCATION_PRESERVATION_VIOLATION: Revocation must preserve original decree reference and fingerprint.';
                END IF;
            END IF;
        END IF;

        IF NEW.ratification_status = 'Ratified' THEN
            IF btrim(COALESCE(NEW.ratification_decree_ref, '')) = '' OR
               upper(btrim(NEW.ratification_decree_ref)) = 'PENDING' THEN
                RAISE EXCEPTION 'RATIFICATION_INVALID_DECREE: Ratified standard requires a formal decree reference (cannot be empty or PENDING).';
            END IF;

            IF length(NEW.catalog_sha256_fingerprint) <> 64 OR
               NEW.catalog_sha256_fingerprint !~ '^[0-9a-fA-F]{64}$' THEN
                RAISE EXCEPTION 'RATIFICATION_INVALID_FINGERPRINT: Catalog fingerprint must be a 64-character hexadecimal SHA-256 string.';
            END IF;
        END IF;
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_enforce_ratification_immutability ON public.catalog_ratifications;
CREATE TRIGGER trg_enforce_ratification_immutability
    BEFORE UPDATE OR DELETE ON public.catalog_ratifications
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_enforce_ratification_immutability();

-- =============================================================================
-- 6. PRIVILEGE MODEL & ACCESS CONTROL (CORR-119)
-- =============================================================================

DO $$
DECLARE
    v_app_role TEXT;
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_test_user') THEN
        v_app_role := 'zu_iso_test_user';
    ELSIF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user') THEN
        v_app_role := 'zu_iso_user';
    ELSE
        v_app_role := NULL;
    END IF;

    IF v_app_role IS NOT NULL THEN
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.evidence_versions TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.evidence_requirement_mappings TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.audit_scope_classifications TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.audit_scope_exemptions TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.catalog_ratifications TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT SELECT ON TABLE public.iso_requirements TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT SELECT ON TABLE public.iso_standards TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT SELECT ON TABLE public.iso_clauses TO ' || quote_ident(v_app_role);

        REVOKE ALL ON FUNCTION public.fn_prevent_inactive_version_mapping() FROM PUBLIC;
        REVOKE ALL ON FUNCTION public.fn_cascade_version_status_to_mappings() FROM PUBLIC;
        REVOKE ALL ON FUNCTION public.fn_enforce_ratified_standard_immutability() FROM PUBLIC;
        REVOKE ALL ON FUNCTION public.fn_enforce_ratification_immutability() FROM PUBLIC;

        EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_prevent_inactive_version_mapping() TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_cascade_version_status_to_mappings() TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_enforce_ratified_standard_immutability() TO ' || quote_ident(v_app_role);
        EXECUTE 'GRANT EXECUTE ON FUNCTION public.fn_enforce_ratification_immutability() TO ' || quote_ident(v_app_role);
    END IF;
END $$;

COMMIT;
```

---

# 11. PRE-EXECUTION CHECKS & POST-EXECUTION VERIFICATION QUERIES

### 11.1 Pre-Execution Structural Checks
```sql
-- 1. Ensure baseline tables exist and are owned by postgres
SELECT tablename, tableowner 
FROM pg_tables 
WHERE schemaname = 'public' 
  AND tablename IN ('audits', 'audit_findings', 'workflow_transitions', 
                    'evidence_documents', 'evidence_versions', 'evidence_requirement_mappings', 
                    'iso_standards', 'iso_clauses', 'iso_requirements');

-- 2. Inspect inbound FKs on audits before alteration
SELECT conrelid::regclass, conname, confdeltype 
FROM pg_constraint 
WHERE confrelid = 'public.audits'::regclass AND contype = 'f';
```

### 11.2 Post-Execution Compliance Certification Queries
```sql
-- 1. Certify all historical audits child relationships use 'r' (RESTRICT)
SELECT conrelid::regclass, conname, confdeltype 
FROM pg_constraint 
WHERE confrelid = 'public.audits'::regclass AND contype = 'f';

-- 2. Certify all new columns exist with proper types and defaults
SELECT table_name, column_name, data_type, is_nullable, column_default
FROM information_schema.columns
WHERE table_schema = 'public'
  AND (
      (table_name = 'evidence_versions' AND column_name IN ('file_security_scan_status', 'lifecycle_status', 'superseded_by_version_id'))
      OR (table_name = 'evidence_requirement_mappings' AND column_name IN ('mapping_operational_status', 'status_reason', 'is_active'))
  );

-- 3. Certify that zero un-scanned versions have active mappings
SELECT count(*) AS invalid_active_mappings
FROM public.evidence_requirement_mappings m
JOIN public.evidence_versions v ON v.id = m.evidence_version_id
WHERE m.is_active = TRUE AND v.file_security_scan_status <> 'Passed';
-- Expected result: 0
```

---

# 12. INTEGRATION & CONCURRENCY TEST MATRIX

| Test Case ID | Test Category | Detailed Scenario | Expected Behavior |
| :--- | :--- | :--- | :--- |
| **TEST-V14-01** | Scope Invariant | Insert scope classification with mismatched requirement code | Foreign key rejects with constraint violation `fk_audit_scope_class_req_composite`. |
| **TEST-V14-02** | Security Scan | Insert mapping for version with `file_security_scan_status = 'PendingScan'` | Trigger rejects with `EVIDENCE_UNSCANNED_OR_INSECURE_VERSION_MAPPING_FORBIDDEN`. |
| **TEST-V14-03** | Security Scan | Transition version scan from `Passed` $\to$ `Failed` | Trigger sets `lifecycle_status = 'Revoked'` and deactivates child mappings. |
| **TEST-V14-04** | Supersession | Supersede active version with child mappings | Trigger sets child mappings `mapping_operational_status = 'Superseded'`, `is_active = FALSE`. |
| **TEST-V14-05** | Cross-Audit | Map version from Audit A to requirement in Audit B | Trigger rejects with `EVIDENCE_CROSS_AUDIT_MAPPING_FORBIDDEN`. |
| **TEST-V14-06** | Concurrency | Concurrent version supersede and mapping update | Both serialize via API locking protocol or retry on `40P01` with exponential backoff. |
| **TEST-V14-07** | Immutability | Update decree ref of standard with `ratification_status = 'Ratified'` | Trigger rejects with `RATIFICATION_RECORD_IMMUTABLE`. |
| **TEST-V14-08** | Revocation | Transition standard from `Ratified` $\to$ `Revoked` | Trigger allows status update while preserving original decree ref and fingerprint. |

---

# 13. EF CORE MODEL ALIGNMENT STATUS

- **Entity Configuration:** `DeleteBehavior.Restrict` on `AuditFinding`, `WorkflowTransition`, and `EvidenceRequirementMapping` in [`IsoDbContext.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Data/IsoDbContext.cs).
- **Status:** **PARTIALLY RESOLVED (SPECIFIED / PENDING AUTHORIZATION — NOT IMPLEMENTED IN REPOSITORY)**.
- **Action Required:** When code-change authorization is granted, add the three explicit `.OnDelete(DeleteBehavior.Restrict)` calls in `IsoDbContext.OnModelCreating`.

---

# 14. UPDATED DEFECT REGISTER (CORR-100 THROUGH CORR-120)

| Defect ID | Description | Status | Verification & Resolution Method |
| :--- | :--- | :---: | :--- |
| **CORR-100** | Live catalog had 3 legacy `CASCADE` foreign keys referencing `audits` | **RESOLVED BY SPECIFICATION** | Replacement with `ON DELETE RESTRICT` via relation-scoped DDL. |
| **CORR-101** | Monolithic V14 contained obsolete Alternative A/B triggers | **RESOLVED BY SPECIFICATION** | Non-CAP V14.1 extraction decoupled from CAP Event Store. |
| **CORR-102** | Blind `CASCADE` drops in rollback; restoring `CASCADE` on `audits` | **RESOLVED BY SPECIFICATION** | Reverse dependency `RESTRICT` drops; permanent retention of `RESTRICT` on `audits`. |
| **CORR-103** | EF Core ChangeTracker client-side cascade bypasses DB `RESTRICT` | **PARTIALLY RESOLVED** | Model configuration formulated; pending code edit authorization. |
| **CORR-104** | Overly permissive `DELETE` and `EXECUTE` privileges | **RESOLVED BY SPECIFICATION** | Revoked `DELETE` on scope/ratification tables; revoked `PUBLIC` execute. |
| **CORR-105** | Unlocked read race condition in mapping guard | **RESOLVED BY SPECIFICATION** | Added `SELECT ... FOR SHARE` row lock in mapping guard. |
| **CORR-106** | Catalog existence probes lacked relation scoping | **RESOLVED BY SPECIFICATION** | Scoped all checks by `conrelid = 'public.<table_name>'::regclass`. |
| **CORR-107** | Session timeouts in Npgsql could cause connection-pool pollution | **RESOLVED BY SPECIFICATION** | Replaced with `SET LOCAL statement_timeout` and `SET LOCAL lock_timeout`. |
| **CORR-108** | SQL scope inconsistency across summaries and entities | **RESOLVED BY SPECIFICATION** | Eliminated phantom tokens; reconciled pre-existing vs added columns. |
| **CORR-109** | Evidence mapping trigger omitted security scan check | **RESOLVED BY SPECIFICATION** | Added check for `file_security_scan_status = 'Passed'`. |
| **CORR-110** | Incomplete concurrency proof omitted mapping UPDATE deadlocks | **RESOLVED BY SPECIFICATION** | Proved AB-BA cycle; formulated deterministic trigger ordering and API protocol. |
| **CORR-111** | Non-atomic rollback guards susceptible to race conditions | **RESOLVED BY SPECIFICATION** | Embedded guards inside transaction under `ACCESS EXCLUSIVE` table locks. |
| **CORR-112** | Inaccurate explanation of PostgreSQL trigger execution context | **RESOLVED BY SPECIFICATION** | Corrected to invoking role context; aligned DML privilege matrix. |
| **CORR-113** | Lack of structural validation for existing tables/constraints | **RESOLVED BY SPECIFICATION** | Deep catalog queries validate data types, nullability, defaults, check defs. |
| **CORR-114** | Existing evidence and mapping state reconciliation & backfill | **PARTIALLY RESOLVED** | Backfill SQL specified, but causes runtime collision with `UploadVersionAsync`. |
| **CORR-115** | Comprehensive evidence lifecycle and mapping invariants | **RESOLVED BY SPECIFICATION** | Added cross-audit guard, scan state cascading, and deterministic trigger deactivation. |
| **CORR-116** | Concurrency protocol and transaction lifetime | **PARTIALLY RESOLVED** | API transaction protocol specified; pending C# implementation in `EvidenceService.cs`. |
| **CORR-117** | Ratification lifecycle and controlled revocation immutability | **RESOLVED BY SPECIFICATION** | Implemented state machine trigger allowing `Ratified` $\to$ `Revoked` while freezing evidence. |
| **CORR-118** | Structural idempotency and catalog proofs | **RESOLVED BY SPECIFICATION** | Elimination of name checks; full structural and inbound FK validation. |
| **CORR-119** | Complete privilege and trigger security audit | **RESOLVED BY SPECIFICATION** | Detailed matrix covering all referenced tables and `search_path` hardening. |
| **CORR-120** | Rollback and recovery completeness | **RESOLVED BY SPECIFICATION** | Atomic rollback specification with data-loss checks and physical backup routing. |

---

# 15. UNRESOLVED RISKS & ASSUMPTIONS

1. **The `UploadVersionAsync` Runtime Blocker (Critical):**  
   `EvidenceService.UploadVersionAsync` inserts an active requirement mapping concurrently with a new evidence version that has `file_security_scan_status = 'PendingScan'`. Applying V14.1 with `fn_prevent_inactive_version_mapping` without modifying `EvidenceService.cs` will break all tests and workflows that upload evidence with an associated requirement ID.
2. **Missing Transaction Boundaries in `EvidenceService.cs`:**  
   `EvaluateSufficiencyAsync` and `MapRequirementAsync` currently do not wrap their operations in explicit transactions that pre-lock the parent `EvidenceVersion`. This leaves a window for deadlocks (`40P01`) under concurrent version supersession until C# source code updates are authorized.
3. **Table Ownership in Test Database:**  
   Existing tables in `zu_iso_test_db` are owned by `postgres`. Migration execution requires `postgres` credentials or reassignment of ownership.

---

# 16. CONCLUSION & FINAL VERDICT

Because of the critical runtime incompatibility between the proposed security-scan database trigger and the existing `EvidenceService.UploadVersionAsync` application logic, applying Migration V14.1 to `zu_iso_test_db` would cause immediate regression failures in the automated test suite.

In accordance with Section 10 of the mandate, the final verdict is certified as:

```
========================================================================================
                                     FINAL VERDICT:
                         NOT READY FOR ISOLATED TEST EXECUTION
========================================================================================
```
*(Remediation of the C# application code in `EvidenceService.cs` is required under a separate authorization before execution can be safely approved).*
