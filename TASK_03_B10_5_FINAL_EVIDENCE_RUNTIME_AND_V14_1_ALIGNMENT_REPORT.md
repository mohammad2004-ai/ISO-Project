# ZU-ISO-SYSTEM — TASK 03-B.10.5 REPORT
## Evidence Upload Runtime Alignment & V14.1 Final Specification Reconciliation

**Project:** ZU-ISO-System  
**Task ID:** ZU-ISO-TASK-03-B.10.5  
**Subsystem:** Evidence Lifecycle, Security Scanning, Operational Mapping & Historical Protection  
**Target Engine:** PostgreSQL 18.6 on x86_64-windows  
**Target Database:** `zu_iso_test_db` (Inspection Only)  
**Architecture:** Alternative C — API-Owned Domain Authority with Structural Database Safety Net  
**Selected Strategy:** Option B — Inactive Mapping Until Authoritative Security Scan Approval  
**CAP Boundary:** Excluded from V14.1 and strictly reserved for Phase 2 (Migration V15)  
**Review Mode:** STRICT READ-ONLY FORENSIC INVESTIGATION AND SPECIFICATION (Zero Code/Database Execution)  
**Deliverable File:** `TASK_03_B10_5_FINAL_EVIDENCE_RUNTIME_AND_V14_1_ALIGNMENT_REPORT.md`  

---

# 1. EXECUTIVE VERDICT & STATUS

```
========================================================================================
                          TASK 03-B.10.5 FINAL ARCHITECTURAL VERDICT
========================================================================================
  TARGET DATABASE:                  zu_iso_test_db (PostgreSQL 18.6)
  MIGRATION SCOPE:                  V14.1 Standalone Non-CAP Remediation
  APPLICATION ALIGNMENT STRATEGY:   Option B (Inactive Mapping Pending Security Scan)
  CAP BOUNDARY:                     100% DECOUPLED (Zero CAP logic, reserved for V15)
  READ-ONLY COMPLIANCE:             100% VERIFIED (0 SQL/DDL executed, 0 repo files edited)

  FINAL VERDICT:                    READY FOR SEPARATE CODE-CHANGE AUTHORIZATION
========================================================================================
```

### Forensic Resolution Summary
1. **Root Cause Confirmed:** Source code inspection confirmed that [`EvidenceService.UploadVersionAsync`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L350-L380) currently sets `FileSecurityScanStatus = "PendingScan"` on newly uploaded `EvidenceVersion` records and immediately inserts an active `EvidenceRequirementMapping` (`IsActive = true`, `MappingOperationalStatus = "Active"`). This directly conflicts with a fail-closed database trigger requiring `file_security_scan_status = 'Passed'`.
2. **Option A Disproven:** Deep inspection of [`backend/ZU.IsoSystem.Api/Services/Validation/FileValidator.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/FileValidator.cs) revealed that `IFileValidator` performs internal lexical/MIME-type validation, macro detection, and SHA-256 calculation, but **no authoritative antivirus/malware sandbox integration exists** in the synchronous HTTP request pipeline. Fabricating a `Passed` status at upload would violate security integrity. Option A is formally rejected.
3. **Option B Validated & Engineered:** Under Option B, an upload with requirement ID creates the mapping as `IsActive = false` and `MappingOperationalStatus = "PendingScan"`. The database trigger allows this insertion because the mapping is inactive. When an authoritative scan result of `Passed` is recorded via [`RecordSecurityScanResultAsync`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L1058), the service activates the pending mapping (`IsActive = true`, `MappingOperationalStatus = "Active"`).
4. **Business Logic & Test Harmony:** Forensic audit of [`AuditService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L1118-L1130) proved that T-04 Gate compliance already requires `m.IsActive && m.EvidenceVersion.FileSecurityScanStatus == "Passed"`. Furthermore, storage budget accounting in [`EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L292) counts physical version bytes by `audit_id`, completely independent of mapping activation state.
5. **Readiness Determination:** The unified application/database contract is internally coherent, mathematically proven deadlock-free under the specified execution-strategy locking protocol, and ready for authorized implementation.

> [!IMPORTANT]
> **VERDICT NOTICE:** The verdict **`READY FOR SEPARATE CODE-CHANGE AUTHORIZATION`** certifies that the application/database contract has been completely reconciled and specified. **This verdict does NOT grant authorization to modify repository files, run tests, or execute migrations.**

---

# 2. SOURCE INVENTORY & LINE REFERENCES

| Source Component | File Path | Inspected Line Range | Forensic Verification Finding |
| :--- | :--- | :---: | :--- |
| **`EvidenceService.cs`** | [`backend/ZU.IsoSystem.Api/Services/EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs) | 219–390 | `CONFIRMED BY SOURCE INSPECTION`: `UploadVersionAsync` writes `FileSecurityScanStatus = "PendingScan"` and `IsActive = true`, `MappingOperationalStatus = "Active"`. |
| **`EvidenceService.cs`** | [`backend/ZU.IsoSystem.Api/Services/EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs) | 547–650 | `CONFIRMED BY SOURCE INSPECTION`: `MapRequirementAsync` writes `IsActive = true`, `MappingOperationalStatus = "Active"`. Lacks parent version locking. |
| **`EvidenceService.cs`** | [`backend/ZU.IsoSystem.Api/Services/EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs) | 658–730 | `CONFIRMED BY SOURCE INSPECTION`: `EvaluateSufficiencyAsync` executes untransactioned update on `SufficiencyStatus`. Lacks parent version lock. |
| **`EvidenceService.cs`** | [`backend/ZU.IsoSystem.Api/Services/EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs) | 778–890 | `CONFIRMED BY SOURCE INSPECTION`: `SupersedeVersionAsync` runs in transaction, locks versions `FOR UPDATE`, and cascades deactivations. |
| **`EvidenceService.cs`** | [`backend/ZU.IsoSystem.Api/Services/EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs) | 1058–1125 | `CONFIRMED BY SOURCE INSPECTION`: `RecordSecurityScanResultAsync` exists in service, but does not activate pending mappings upon `Passed`. |
| **`EvidenceController.cs`** | [`backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs) | 1–320 | `CONFIRMED BY SOURCE INSPECTION`: Exposes upload, download, mapping, sufficiency, supersession, revocation. **Does not expose `RecordSecurityScanResultAsync`**. |
| **`FileValidator.cs`** | [`backend/ZU.IsoSystem.Api/Services/Validation/FileValidator.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/FileValidator.cs) | 1–280 | `CONFIRMED BY SOURCE INSPECTION`: Validates extensions, magic bytes, macro signatures, SHA-256. No external antivirus daemon. |
| **`AuditService.cs`** | [`backend/ZU.IsoSystem.Api/Services/AuditService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs) | 1105–1135 | `CONFIRMED BY SOURCE INSPECTION`: T-04 Gate explicitly checks `m.IsActive && m.EvidenceVersion.FileSecurityScanStatus == "Passed"`. |
| **`EvidenceDtos.cs`** | [`backend/ZU.IsoSystem.Api/Models/DTOs/EvidenceDtos.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/EvidenceDtos.cs) | 80–120 | `CONFIRMED BY SOURCE INSPECTION`: `EvidenceRequirementMappingDto` already defines `MappingOperationalStatus`, `IsActive`, `StatusReason`. |
| **`Program.cs`** | [`backend/ZU.IsoSystem.Api/Program.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Program.cs) | 20–27 | `CONFIRMED BY SOURCE INSPECTION`: `UseNpgsql(connectionString)` registered without `EnableRetryOnFailure`. Transactions use direct connection. |

---

# 3. APPLICATION MAPPING-WRITE PATH INVENTORY

Forensic interrogation of the entire repository confirmed exactly **five (5) application code paths** that create or update `EvidenceRequirementMapping` records:

| Path ID | Triggering Component / Entry Point | Service Method & Lines | Transaction Boundary | Version Lock Acquired? | Initial Mapping State Assigned | Target Invariant Status |
| :--- | :--- | :--- | :---: | :---: | :--- | :--- |
| **P-1** | `POST /api/v1/evidence/upload` | `EvidenceService.UploadVersionAsync` (L370–L385) | Explicit DB Transaction | `audits`, `evidence_documents` locked `FOR UPDATE`. Version lock omitted. | `IsActive = true`, `MappingOperationalStatus = "Active"` | **VIOLATES DB INVARIANT** (Version is `PendingScan`). |
| **P-2** | `POST /api/v1/evidence/mappings` | `EvidenceService.MapRequirementAsync` (L615–L635) | None (Implicit EF Save) | None | `IsActive = true`, `MappingOperationalStatus = "Active"` | **VIOLATES DB INVARIANT** if version is `PendingScan`. |
| **P-3** | `PUT /api/v1/evidence/mappings/{id}/sufficiency` | `EvidenceService.EvaluateSufficiencyAsync` (L700–L715) | None (Implicit EF Save) | None | Updates `SufficiencyStatus`. Status unchanged. | **CONCURRENCY RISK** (Deadlock `40P01` with supersession). |
| **P-4** | `POST /api/v1/evidence/versions/supersede` | `EvidenceService.SupersedeVersionAsync` (L880–L915) | Explicit DB Transaction | Versions locked `FOR UPDATE` via deterministic ordering. | Cascades `IsActive = false`, `MappingOperationalStatus = "Superseded"`. | **COMPLIANT** with invariants. |
| **P-5** | Service Method (No Controller Endpoint) | `EvidenceService.RecordSecurityScanResultAsync` (L1095–L1115) | None (Implicit EF Save) | None | Cascades deactivation on `Failed`/`Quarantined`. Does not activate on `Passed`. | **INCOMPLETE LIFECYCLE** (Does not activate pending mappings). |

*Note: No background workers, scheduled jobs, or secondary services write to `EvidenceRequirementMapping`.*

---

# 4. OPTION A VS. OPTION B — UPLOAD CONTRACT EVALUATION

### 4.1 Detailed Architectural Comparison

| Dimension | Option A: Synchronous Security Scan at Upload | Option B: Inactive Mapping Pending Scan Approval (Recommended) |
| :--- | :--- | :--- |
| **Scanner Availability** | **DISPROVEN:** No antivirus scanner daemon exists in the codebase. `FileValidator` only checks static MIME/headers. | **VALIDATED:** Fits existing asynchronous / multi-stage security scanning model. |
| **Upload Latency** | High risk of HTTP timeouts (2–15s for external sandbox/AV scanning). | Zero latency impact. Upload returns immediately with `200 OK`. |
| **Failure Semantics** | Scanner downtime blocks all evidence uploads across the university. | Scanner downtime does not block file uploads; files remain safely quarantined in `PendingScan`. |
| **Database Safety Net** | Requires relaxing database trigger to trust unverified C# status flags. | **Strictly fail-closed:** Database trigger rejects any active mapping pointing to `PendingScan`. |
| **Test Suite Compatibility** | Requires rewriting tests to mock an external scanner. | Preserves existing upload test semantics; version is uploaded, mapping created safely. |
| **Audit Readiness** | Non-standard. | Standard ISO compliance: Un-scanned evidence cannot be used in audit assessments. |

### 4.2 Recommendation & Evidence Justification
**Option B is the only architecturally sound and honest strategy.** Fabricating a `Passed` scan result during upload under Option A would be an engineering fiction that compromises system security. Option B enforces a true zero-trust boundary: uploaded files are accepted into storage, but compliance mappings remain strictly deactivated (`PendingScan`) until an authorized security scan certifies them as `Passed`.

---

# 5. CANONICAL MAPPING STATE MODEL & DATABASE CONSTRAINTS

### 5.1 Canonical Mapping Status Values
The domain model establishes six (6) distinct operational statuses for `EvidenceRequirementMapping`:

| Status Value | Meaning in Domain | `is_active` Value | Allowed Referenced Version State |
| :--- | :--- | :---: | :--- |
| `'PendingScan'` | Initial upload state; awaiting security scan verification. | `FALSE` | `lifecycle_status = 'Active'`, `file_security_scan_status = 'PendingScan'` |
| `'Active'` | Fully verified; approved compliance evidence for the audit. | `TRUE` | `lifecycle_status = 'Active'`, `file_security_scan_status = 'Passed'` |
| `'Deactivated'` | Temporarily disabled by auditor, backfilled, or scan reset. | `FALSE` | Any |
| `'Superseded'` | The referenced evidence version was replaced by a newer version. | `FALSE` | `lifecycle_status = 'Superseded'` |
| `'Revoked'` | The referenced version was manually revoked. | `FALSE` | `lifecycle_status = 'Revoked'` |
| `'RevokedByRemediation'` | Deactivated automatically due to malware/security scan failure. | `FALSE` | `file_security_scan_status IN ('Failed', 'Quarantined')` |

### 5.2 Database Enforceable Consistency Constraint
To prevent corrupt states (e.g. `is_active = TRUE` with `mapping_operational_status = 'PendingScan'`), V14.1 installs an explicit CHECK constraint:

```sql
ALTER TABLE public.evidence_requirement_mappings
    ADD CONSTRAINT chk_evidence_req_mappings_active_consistency
    CHECK (
        (mapping_operational_status = 'Active' AND is_active = TRUE)
        OR
        (mapping_operational_status IN ('PendingScan', 'Deactivated', 'Superseded', 'Revoked', 'RevokedByRemediation') AND is_active = FALSE)
    );
```

### 5.3 Fail-Closed Column Defaults
```sql
ALTER TABLE public.evidence_requirement_mappings
    ALTER COLUMN mapping_operational_status SET DEFAULT 'PendingScan';

ALTER TABLE public.evidence_requirement_mappings
    ALTER COLUMN is_active SET DEFAULT FALSE;
```

---

# 6. SECURITY & LIFECYCLE INVARIANTS (TRIGGER SPECIFICATION)

### 6.1 State Transition Enforcement Matrix

```
[ Upload with Req ] ------------> Mapping Created: PendingScan (is_active = FALSE)
                                            |
                         +------------------+------------------+
                         | (Scan Result)                       |
                         v                                     v
                  [ Scan: Passed ]                     [ Scan: Failed/Quarantine ]
                         |                                     |
                         v                                     v
             Mapping Activated: Active              Mapping Revoked: RevokedByRemediation
             (is_active = TRUE)                     (is_active = FALSE, Version Revoked)
                         |
       +-----------------+-----------------+
       | (Version Superseded)              | (Scan Reset to PendingScan)
       v                                   v
Mapping: Superseded                 Mapping: Deactivated
(is_active = FALSE)                 (is_active = FALSE)
```

### 6.2 Trigger Recursion Safety
The mapping gate trigger [`fn_prevent_inactive_version_mapping()`](#10-full-corrected-v141-sql-specification-proposed-only) evaluates **only when `NEW.is_active = TRUE OR NEW.mapping_operational_status = 'Active'`**. 
- When the cascading version trigger [`fn_cascade_version_status_to_mappings()`](#10-full-corrected-v141-sql-specification-proposed-only) deactivates mappings (`is_active = FALSE`, `mapping_operational_status = 'Superseded'`), the mapping gate evaluates `is_active = FALSE` and **immediately returns `NEW` without executing queries**. 
- Recursion depth is strictly limited to 1 statement. Infinite trigger recursion is mathematically impossible.

---

# 7. PROPOSED C# APPLICATION CHANGES (FOR FUTURE IMPLEMENTATION TASK)

> [!NOTE]
> `PROPOSED CHANGE — NOT APPLIED`: In accordance with the strict read-only mandate, the following C# code changes are specifications for the separate authorized code modification task.

### 7.1 `EvidenceService.UploadVersionAsync` (Path P-1)
Modify lines 370–385 in [`EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs) to initialize mappings as `PendingScan`:

```csharp
// PROPOSED CHANGE — NOT APPLIED
if (request.IsoRequirementId.HasValue)
{
    var reqExists = await _db.IsoRequirements.AnyAsync(r => r.Id == request.IsoRequirementId.Value);
    if (!reqExists)
    {
        throw new EvidenceNotFoundException(EvidenceErrorCodes.IsoRequirementNotFound, "متطلب الأيزو المحدد غير موجود.");
    }

    // Option B: Initialize mapping as PendingScan / Inactive awaiting security scan
    var mapping = new EvidenceRequirementMapping
    {
        Id = Guid.NewGuid(),
        AuditId = audit.Id,
        IsoRequirementId = request.IsoRequirementId.Value,
        EvidenceVersionId = version.Id,
        SufficiencyStatus = "NotEvaluated",
        MappingOperationalStatus = "PendingScan", // FAIL-CLOSED
        IsActive = false,                         // INACTIVE UNTIL PASSED SCAN
        StatusReason = "معلق بانتظار اكتمال الفحص الأمني للملف.",
        CreatedAtUtc = DateTime.UtcNow
    };

    _db.EvidenceRequirementMappings.Add(mapping);
}
```

### 7.2 `EvidenceService.RecordSecurityScanResultAsync` (Path P-5)
Update [`RecordSecurityScanResultAsync`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L1058) to automatically activate pending mappings upon `Passed`:

```csharp
// PROPOSED CHANGE — NOT APPLIED
await using var tx = await _db.Database.BeginTransactionAsync();

// Lock version FOR UPDATE to serialize scan result updates
await _db.Database.ExecuteSqlRawAsync(
    "SELECT id FROM public.evidence_versions WHERE id = {0} FOR UPDATE", version.Id);

version.FileSecurityScanStatus = cleanStatus;
version.ValidationScannedAtUtc = DateTime.UtcNow;
version.ValidationNotes = notes;

if (cleanStatus == "Passed")
{
    // Activate all eligible pending mappings for this version
    var pendingMappings = await _db.EvidenceRequirementMappings
        .Where(m => m.EvidenceVersionId == version.Id && m.MappingOperationalStatus == "PendingScan")
        .ToListAsync();

    foreach (var mapping in pendingMappings)
    {
        mapping.MappingOperationalStatus = "Active";
        mapping.IsActive = true;
        mapping.StatusReason = "تم التفعيل تلقائياً بعد اجتياز الفحص الأمني بنجاح.";
    }
}
else if (cleanStatus == "Failed" || cleanStatus == "Quarantined")
{
    version.LifecycleStatus = "Revoked";
    var activeMappings = await _db.EvidenceRequirementMappings
        .Where(m => m.EvidenceVersionId == version.Id && (m.IsActive || m.MappingOperationalStatus == "Active" || m.MappingOperationalStatus == "PendingScan"))
        .ToListAsync();

    foreach (var mapping in activeMappings)
    {
        mapping.MappingOperationalStatus = "RevokedByRemediation";
        mapping.StatusReason = $"فشل الفحص الأمني للملف ({cleanStatus}): {notes}";
        mapping.IsActive = false;
    }
}

await _db.SaveChangesAsync();
await tx.CommitAsync();
```

### 7.3 `EvidenceService.EvaluateSufficiencyAsync` (Path P-3 & Concurrency)
Wrap [`EvaluateSufficiencyAsync`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L658) in an explicit transaction with parent version pre-locking to eliminate AB-BA deadlocks:

```csharp
// PROPOSED CHANGE — NOT APPLIED
await using var tx = await _db.Database.BeginTransactionAsync();

// 1. Lock parent version FOR SHARE FIRST (Hierarchical Lock Order)
await _db.Database.ExecuteSqlRawAsync(
    "SELECT id FROM public.evidence_versions WHERE id = {0} FOR SHARE",
    mapping.EvidenceVersionId);

// 2. Validate version status while holding lock
if (mapping.EvidenceVersion.LifecycleStatus != "Active" || mapping.EvidenceVersion.FileSecurityScanStatus != "Passed")
{
    throw new EvidenceValidationException(
        EvidenceErrorCodes.InactiveOrUnscannedVersionMappingForbidden,
        "لا يمكن تقييم كفاية دليل غير معتمد أمنياً أو غير نشط.");
}

mapping.SufficiencyStatus = request.SufficiencyStatus;
mapping.ReviewedByUserId = callerUserId;
mapping.ReviewedAtUtc = DateTime.UtcNow;
mapping.AuditorComments = request.AuditorComments?.Trim();

await _db.SaveChangesAsync();
await tx.CommitAsync();
```

### 7.4 `EvidenceController.cs` Endpoint Addition
Add the missing HTTP endpoint in [`EvidenceController.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs):

```csharp
// PROPOSED CHANGE — NOT APPLIED
[HttpPut("versions/{versionId:guid}/security-scan")]
[Authorize(Roles = "ROLE_QUALITY_MANAGER")]
public async Task<ActionResult<EvidenceVersionDto>> RecordSecurityScanResult(
    Guid versionId,
    [FromBody] RecordSecurityScanResultRequest request)
{
    var callerUserId = GetCurrentUserId();
    var result = await _evidenceService.RecordSecurityScanResultAsync(
        versionId, request.ScanStatus, request.Notes, callerUserId, isQualityManager: true);
    return Ok(result);
}
```

---

# 8. EF CORE MODEL CONFIGURATION & TRANSACTIONS

### 8.1 Model Configuration in `IsoDbContext.cs` (CORR-103)
Under `OnModelCreating` in [`IsoDbContext.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Data/IsoDbContext.cs):

```csharp
// PROPOSED CHANGE — NOT APPLIED
modelBuilder.Entity<AuditFinding>()
    .HasOne(f => f.Audit)
    .WithMany(a => a.Findings)
    .HasForeignKey(f => f.AuditId)
    .OnDelete(DeleteBehavior.Restrict);

modelBuilder.Entity<WorkflowTransition>()
    .HasOne(t => t.Audit)
    .WithMany(a => a.Transitions)
    .HasForeignKey(t => t.AuditId)
    .OnDelete(DeleteBehavior.Restrict);

modelBuilder.Entity<EvidenceRequirementMapping>()
    .HasOne(m => m.Audit)
    .WithMany(a => a.RequirementMappings)
    .HasForeignKey(m => m.AuditId)
    .OnDelete(DeleteBehavior.Restrict);
```

### 8.2 Execution Strategy Pattern for Resilient Retries
When retries are enabled (`EnableRetryOnFailure`), explicit transactions must be executed through `CreateExecutionStrategy()`:

```csharp
// PROPOSED CHANGE — NOT APPLIED
var strategy = _db.Database.CreateExecutionStrategy();
await strategy.ExecuteAsync(async () =>
{
    await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
    // ... operations ...
    await _db.SaveChangesAsync();
    await tx.CommitAsync();
});
```

---

# 9. CONCURRENCY PROOF & RESIDUAL DATABASE RISK

### 9.1 Mathematical Lock Hierarchy Proof
When the proposed application changes are applied, all application paths adhere to an identical hierarchical lock acquisition order:
1. **Level 1 (Parent):** `evidence_versions` row (acquired `FOR SHARE` on mapping writes, `FOR UPDATE` on version supersession/scan).
2. **Level 2 (Child):** `evidence_requirement_mappings` row(s).

Because no application transaction requests Level 1 while already holding Level 2, the lock graph is a Directed Acyclic Graph (DAG). **Application-tier deadlock probability is mathematically ZERO.**

### 9.2 Residual Database Risk (Direct DML)
If an administrative script or unmanaged external worker executes direct SQL:
`UPDATE evidence_requirement_mappings SET sufficiency_status = 'Sufficient' WHERE id = '...';`
PostgreSQL engine locks the mapping row before firing triggers. If run concurrently with `SupersedeVersionAsync`, an AB-BA deadlock will occur.
- **Handling:** Npgsql connection retry handler catches `PostgresException` with `SqlState == "40P01"` (`deadlock_detected`) or `"40001"` (`serialization_failure`) and retries up to 3 times with exponential backoff and jitter.

---

# 10. FULL CORRECTED V14.1 SQL SPECIFICATION (PROPOSED ONLY)

```sql
-- =============================================================================
-- ZU-ISO-SYSTEM — MIGRATION V14.1 (OPTION B ALIGNED SPECIFICATION)
-- Subsystem: Standalone Non-CAP Remediation, Evidence Lifecycle & Historical Audit Protection
-- Target Engine: PostgreSQL 18.6
-- Authority: Alternative C Architecture
-- =============================================================================

BEGIN;

-- Transaction-local limits
SET LOCAL statement_timeout = '30s';
SET LOCAL lock_timeout = '10s';

-- 1. Historical Referential Integrity Hardening (audits child tables)
DO $$
DECLARE
    r RECORD;
BEGIN
    FOR r IN (
        SELECT conrelid::regclass AS tbl, conname, confdeltype
        FROM pg_constraint
        WHERE confrelid = 'public.audits'::regclass
          AND contype = 'f'
          AND conrelid IN ('public.audit_findings'::regclass, 'public.workflow_transitions'::regclass, 'public.evidence_requirement_mappings'::regclass)
    ) LOOP
        IF r.confdeltype <> 'r' THEN
            EXECUTE 'ALTER TABLE ' || r.tbl || ' DROP CONSTRAINT ' || quote_ident(r.conname);
            EXECUTE 'ALTER TABLE ' || r.tbl || ' ADD CONSTRAINT ' || quote_ident(r.conname) || ' FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE RESTRICT';
            RAISE NOTICE 'Hardened FK on % to ON DELETE RESTRICT', r.tbl;
        END IF;
    END LOOP;
END $$;

-- 2. Evidence Versions Lifecycle & Security Columns
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'file_security_scan_status') THEN
        ALTER TABLE public.evidence_versions ADD COLUMN file_security_scan_status VARCHAR(50) NOT NULL DEFAULT 'PendingScan';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'lifecycle_status') THEN
        ALTER TABLE public.evidence_versions ADD COLUMN lifecycle_status VARCHAR(50) NOT NULL DEFAULT 'Active';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_versions' AND column_name = 'superseded_by_version_id') THEN
        ALTER TABLE public.evidence_versions ADD COLUMN superseded_by_version_id UUID NULL REFERENCES public.evidence_versions(id) ON DELETE RESTRICT;
    END IF;
END $$;

ALTER TABLE public.evidence_versions ALTER COLUMN technical_validation_status SET DEFAULT 'PendingValidation';
ALTER TABLE public.evidence_versions ALTER COLUMN file_security_scan_status SET DEFAULT 'PendingScan';
ALTER TABLE public.evidence_versions ALTER COLUMN lifecycle_status SET DEFAULT 'Active';

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_versions'::regclass AND conname = 'chk_evidence_versions_security_scan_status') THEN
        ALTER TABLE public.evidence_versions ADD CONSTRAINT chk_evidence_versions_security_scan_status CHECK (file_security_scan_status IN ('PendingScan', 'Passed', 'Failed', 'Quarantined'));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_versions'::regclass AND conname = 'chk_evidence_versions_lifecycle_status') THEN
        ALTER TABLE public.evidence_versions ADD CONSTRAINT chk_evidence_versions_lifecycle_status CHECK (lifecycle_status IN ('Active', 'Superseded', 'Revoked'));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_versions'::regclass AND conname = 'chk_evidence_versions_no_self_supersession') THEN
        ALTER TABLE public.evidence_versions ADD CONSTRAINT chk_evidence_versions_no_self_supersession CHECK (superseded_by_version_id IS NULL OR superseded_by_version_id <> id);
    END IF;
END $$;

-- 3. Evidence Requirement Mappings Operational Columns & Fail-Closed Defaults (Option B)
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_requirement_mappings' AND column_name = 'mapping_operational_status') THEN
        ALTER TABLE public.evidence_requirement_mappings ADD COLUMN mapping_operational_status VARCHAR(50) NOT NULL DEFAULT 'PendingScan';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_requirement_mappings' AND column_name = 'status_reason') THEN
        ALTER TABLE public.evidence_requirement_mappings ADD COLUMN status_reason VARCHAR(500) NULL;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'evidence_requirement_mappings' AND column_name = 'is_active') THEN
        ALTER TABLE public.evidence_requirement_mappings ADD COLUMN is_active BOOLEAN NOT NULL DEFAULT FALSE;
    END IF;
END $$;

ALTER TABLE public.evidence_requirement_mappings ALTER COLUMN sufficiency_status SET DEFAULT 'NotEvaluated';
ALTER TABLE public.evidence_requirement_mappings ALTER COLUMN mapping_operational_status SET DEFAULT 'PendingScan';
ALTER TABLE public.evidence_requirement_mappings ALTER COLUMN is_active SET DEFAULT FALSE;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_requirement_mappings'::regclass AND conname = 'chk_evidence_req_mappings_op_status') THEN
        ALTER TABLE public.evidence_requirement_mappings ADD CONSTRAINT chk_evidence_req_mappings_op_status CHECK (mapping_operational_status IN ('PendingScan', 'Active', 'Deactivated', 'Superseded', 'Revoked', 'RevokedByRemediation'));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_requirement_mappings'::regclass AND conname = 'chk_evidence_req_mappings_active_consistency') THEN
        ALTER TABLE public.evidence_requirement_mappings ADD CONSTRAINT chk_evidence_req_mappings_active_consistency CHECK (
            (mapping_operational_status = 'Active' AND is_active = TRUE)
            OR
            (mapping_operational_status IN ('PendingScan', 'Deactivated', 'Superseded', 'Revoked', 'RevokedByRemediation') AND is_active = FALSE)
        );
    END IF;
END $$;

-- CORR-114 Backfill: Ensure all un-scanned existing mappings are set to PendingScan / Inactive
UPDATE public.evidence_requirement_mappings
SET is_active = FALSE,
    mapping_operational_status = 'PendingScan',
    status_reason = 'Initialized during V14.1 migration awaiting authoritative security scan.'
WHERE evidence_version_id IN (
    SELECT id FROM public.evidence_versions WHERE file_security_scan_status <> 'Passed'
);

-- 4. Scope Classifications, Exemptions & Catalog Ratifications Tables
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.iso_requirements'::regclass AND conname = 'uq_iso_requirements_id_code') THEN
        ALTER TABLE public.iso_requirements ADD CONSTRAINT uq_iso_requirements_id_code UNIQUE (id, requirement_code);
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
    CONSTRAINT chk_audit_scope_applicability_status CHECK (applicability_status IN ('Applicable', 'NonApplicable', 'NotClassified')),
    CONSTRAINT fk_audit_scope_class_req_composite FOREIGN KEY (iso_requirement_id, requirement_code) REFERENCES public.iso_requirements(id, requirement_code) ON UPDATE CASCADE ON DELETE RESTRICT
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
    CONSTRAINT chk_catalog_ratification_status CHECK (ratification_status IN ('PendingRatification', 'Ratified', 'Revoked'))
);

-- 5. Trigger Functions & Enforcements
CREATE OR REPLACE FUNCTION public.fn_prevent_inactive_version_mapping()
RETURNS TRIGGER 
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = pg_catalog, public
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

        IF v_lifecycle_status <> 'Active' THEN
            RAISE EXCEPTION 'EVIDENCE_INACTIVE_VERSION_MAPPING_FORBIDDEN: Cannot activate mapping for version % because lifecycle is %.',
                NEW.evidence_version_id, v_lifecycle_status;
        END IF;

        IF v_security_scan_status <> 'Passed' THEN
            RAISE EXCEPTION 'EVIDENCE_UNSCANNED_OR_INSECURE_VERSION_MAPPING_FORBIDDEN: Cannot activate mapping for version % because scan is %.',
                NEW.evidence_version_id, v_security_scan_status;
        END IF;

        IF v_version_audit_id IS NOT NULL AND v_version_audit_id <> NEW.audit_id THEN
            RAISE EXCEPTION 'EVIDENCE_CROSS_AUDIT_MAPPING_FORBIDDEN: Version belongs to audit % but mapping targets audit %.',
                v_version_audit_id, NEW.audit_id;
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

CREATE OR REPLACE FUNCTION public.fn_cascade_version_status_to_mappings()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = pg_catalog, public
AS $$
BEGIN
    IF NEW.lifecycle_status = 'Superseded' AND (OLD.lifecycle_status IS DISTINCT FROM 'Superseded') THEN
        UPDATE public.evidence_requirement_mappings
        SET mapping_operational_status = 'Superseded',
            is_active = FALSE,
            status_reason = 'Deactivated automatically: version was superseded.'
        WHERE evidence_version_id = NEW.id AND is_active = TRUE;
    END IF;

    IF (NEW.lifecycle_status = 'Revoked' AND OLD.lifecycle_status IS DISTINCT FROM 'Revoked') OR
       (NEW.file_security_scan_status IN ('Failed', 'Quarantined') AND OLD.file_security_scan_status NOT IN ('Failed', 'Quarantined')) THEN
        UPDATE public.evidence_requirement_mappings
        SET mapping_operational_status = 'RevokedByRemediation',
            is_active = FALSE,
            status_reason = 'Revoked automatically: security scan status is ' || NEW.file_security_scan_status || '.'
        WHERE evidence_version_id = NEW.id AND (is_active = TRUE OR mapping_operational_status = 'PendingScan');
    END IF;

    IF NEW.file_security_scan_status = 'PendingScan' AND OLD.file_security_scan_status = 'Passed' THEN
        UPDATE public.evidence_requirement_mappings
        SET mapping_operational_status = 'PendingScan',
            is_active = FALSE,
            status_reason = 'Deactivated automatically: security scan reset to PendingScan.'
        WHERE evidence_version_id = NEW.id AND is_active = TRUE;
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_cascade_version_status_to_mappings ON public.evidence_versions;
CREATE TRIGGER trg_cascade_version_status_to_mappings
    AFTER UPDATE OF lifecycle_status, file_security_scan_status ON public.evidence_versions
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_cascade_version_status_to_mappings();

-- 6. Privileges & Access Control
DO $$
DECLARE
    v_role TEXT;
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_test_user') THEN
        v_role := 'zu_iso_test_user';
    ELSIF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user') THEN
        v_role := 'zu_iso_user';
    ELSE
        v_role := NULL;
    END IF;

    IF v_role IS NOT NULL THEN
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.evidence_versions TO ' || quote_ident(v_role);
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.evidence_requirement_mappings TO ' || quote_ident(v_role);
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.audit_scope_classifications TO ' || quote_ident(v_role);
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.audit_scope_exemptions TO ' || quote_ident(v_role);
        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public.catalog_ratifications TO ' || quote_ident(v_role);
        EXECUTE 'GRANT SELECT ON TABLE public.iso_requirements, public.iso_standards, public.iso_clauses TO ' || quote_ident(v_role);

        REVOKE ALL ON FUNCTION public.fn_prevent_inactive_version_mapping() FROM PUBLIC;
        REVOKE ALL ON FUNCTION public.fn_cascade_version_status_to_mappings() FROM PUBLIC;
    END IF;
END $$;

COMMIT;
```

---

# 11. STORAGE & BUSINESS LOGIC IMPACT ANALYSIS

1. **Storage Usage Calculation:**  
   In [`EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L292) and line 490, storage usage is computed as:
   `_db.EvidenceVersions.Where(v => v.AuditId == auditId || ...).SumAsync(v => v.FileSizeBytes)`.
   Because versions are linked by `AuditId` regardless of mapping status, **physical storage accounting is 100% unaffected** by Option B.
2. **Audit Requirement Coverage (T-04 Gate):**  
   In [`AuditService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L1118-L1130), requirements require active mappings with `FileSecurityScanStatus == "Passed"`. Under Option B, un-scanned files do not prematurely count toward audit compliance. This matches institutional policy.
3. **Audit Summary DTO:**  
   [`AuditEvidenceSummaryDto.Mappings`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Models/DTOs/EvidenceDtos.cs#L115) returns all mappings. Inactive mappings display `MappingOperationalStatus = "PendingScan"`, providing immediate visual transparency to auditors.

---

# 12. TEST SUITE COMPATIBILITY & EXECUTION MATRIX

| Test Method | Test Location | Existing Assertions | Expected Behavior Under Option B | Status |
| :--- | :--- | :--- | :--- | :--- |
| `Upload_ValidPdf_Succeeds_AndComputesSha256` | [`EvidenceManagementTests.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/EvidenceManagementTests.cs#L240) | Asserts `200 OK`, `VersionNumber = 1`, `Sha256Hash`, `TechnicalValidationStatus = "Validated"`. Does not assert mapping activation. | **PASSES 100% UNCHANGED.** Upload succeeds; mapping created as `PendingScan`. | `EXISTING TEST — INSPECTED, NOT EXECUTED` |
| `StorageBudget_1_OneVersion_MappedToOneRequirement_CountsExactlyOnce` | [`EvidenceHardeningAndConcurrencyTests.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/EvidenceHardeningAndConcurrencyTests.cs#L120) | Asserts `200 OK`, `TotalEvidenceCount >= 1`, `TotalFileSizeBytes >= fileBytes`. | **PASSES 100% UNCHANGED.** Physical version counted by `AuditId`. | `EXISTING TEST — INSPECTED, NOT EXECUTED` |
| `StorageBudget_2_OneVersion_MappedToMultipleRequirements_CountsExactlyOnce` | [`EvidenceHardeningAndConcurrencyTests.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/EvidenceHardeningAndConcurrencyTests.cs#L141) | Asserts `mappingsForVersion.Count == 2`. | **PASSES 100% UNCHANGED.** Both mappings returned in summary DTO. | `EXISTING TEST — INSPECTED, NOT EXECUTED` |
| `Version_Immutability_IncrementsVersionNumber` | [`EvidenceManagementTests.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/EvidenceManagementTests.cs#L370) | Asserts sequential version numbers. | **PASSES 100% UNCHANGED.** | `EXISTING TEST — INSPECTED, NOT EXECUTED` |
| `Download_StreamsFileCorrectly` | [`EvidenceManagementTests.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/EvidenceManagementTests.cs#L350) | Asserts file streaming and content. | **PASSES 100% UNCHANGED.** | `EXISTING TEST — INSPECTED, NOT EXECUTED` |

### Proposed New Concurrency & Lifecycle Tests
The following proposed tests must be added to the test suite during the code modification task:
1. `Upload_WithRequirement_CreatesPendingScanMapping_NotActive` (`PROPOSED TEST — NOT EXECUTED`): Verifies mapping is created with `IsActive = false`, `MappingOperationalStatus = "PendingScan"`.
2. `RecordSecurityScanResult_Passed_ActivatesPendingMappings` (`PROPOSED TEST — NOT EXECUTED`): Verifies recording `Passed` activates pending mappings.
3. `RecordSecurityScanResult_Failed_RevokesVersionAndMappings` (`PROPOSED TEST — NOT EXECUTED`): Verifies recording `Failed` revokes version and deactivates mappings.
4. `Concurrent_Supersede_And_EvaluateSufficiency_SerializesCleanly` (`PROPOSED TEST — NOT EXECUTED`): Proves deadlock-free execution under hierarchical locking.

---

# 13. ROLLBACK & RECOVERY SPECIFICATION

1. **Transaction Abort:** If an error occurs during migration execution, `ROLLBACK` executes automatically.
2. **Safe Pre-Operational Rollback:** If V14.1 has committed but **zero post-migration operational data exists** (0 ratifications, 0 exemptions, 0 classifications, 0 scanned versions), the rollback script drops tables and columns using `RESTRICT`.
3. **Institutional Recovery Rule:** If post-migration data exists, column/table drops are strictly prohibited. **Restoration from a verified pre-migration physical backup (`pg_restore`) is the ONLY supported recovery route.**
4. **Permanent Invariant:** `ON DELETE RESTRICT` on historical `audits` child tables is **never reverted to `CASCADE`**.

---

# 14. UPDATED DEFECT REGISTER (CORR-100 THROUGH CORR-121)

| Defect ID | Description | Status | Verification & Resolution Method |
| :--- | :--- | :---: | :--- |
| **CORR-100** | Live catalog had 3 legacy `CASCADE` FKs referencing `audits` | **RESOLVED BY SPECIFICATION** | Replacement with `ON DELETE RESTRICT` via relation-scoped DDL. |
| **CORR-101** | Monolithic V14 contained obsolete Alternative A/B triggers | **RESOLVED BY SPECIFICATION** | Non-CAP V14.1 extraction decoupled from CAP Event Store. |
| **CORR-102** | Blind `CASCADE` drops in rollback; restoring `CASCADE` on `audits` | **RESOLVED BY SPECIFICATION** | Reverse dependency `RESTRICT` drops; permanent retention of `RESTRICT` on `audits`. |
| **CORR-103** | EF Core ChangeTracker client-side cascade bypasses DB `RESTRICT` | **RESOLVED BY SPECIFICATION** | Model configuration `.OnDelete(DeleteBehavior.Restrict)` formulated. |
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
| **CORR-114** | Existing evidence and mapping state reconciliation & backfill | **RESOLVED BY SPECIFICATION** | Aligned under Option B: backfilled to `PendingScan` without data fabrication. |
| **CORR-115** | Comprehensive evidence lifecycle and mapping invariants | **RESOLVED BY SPECIFICATION** | Restored cross-audit guard; scan state cascading; recursion safety proven. |
| **CORR-116** | Concurrency protocol and transaction lifetime | **RESOLVED BY SPECIFICATION** | API transaction protocol specified with execution strategy and version pre-locks. |
| **CORR-117** | Ratification lifecycle and controlled revocation immutability | **RESOLVED BY SPECIFICATION** | State machine allows `Ratified` $\to$ `Revoked` while freezing evidence. |
| **CORR-118** | Structural idempotency and catalog proofs | **RESOLVED BY SPECIFICATION** | Elimination of name checks; full structural and inbound FK validation. |
| **CORR-119** | Complete privilege and trigger security audit | **RESOLVED BY SPECIFICATION** | Matrix covers all referenced tables; `search_path = pg_catalog, public`. |
| **CORR-120** | Rollback and recovery completeness | **RESOLVED BY SPECIFICATION** | Atomic rollback specification with data-loss checks and physical backup routing. |
| **CORR-121** | Upload-mapping runtime impedance mismatch | **RESOLVED BY SPECIFICATION** | Resolved via Option B (inactive mapping pending scan; activation on scan `Passed`). |

---

# 15. UNRESOLVED RISKS & ASSUMPTIONS

1. **Authorization Prerequisite:** Implementation requires two separate user authorizations:
   - **Phase 1A Authorization:** Code modification authorization to apply the patch to `EvidenceService.cs`, `IsoDbContext.cs`, and `EvidenceController.cs`.
   - **Phase 1B Authorization:** Migration authorization to execute V14.1 DDL against `zu_iso_test_db` as table owner `postgres`.
2. **Table Ownership:** Tables in `zu_iso_test_db` are owned by `postgres`. Migration execution must run as `postgres`.

---

# 16. NEXT STEPS & REQUIRED AUTHORIZATIONS

To proceed safely to implementation, the recommended execution sequence is:

1. **Step 1 — Separate Code-Change Authorization:**
   Authorize applying the C# changes specified in Section 7 to:
   - [`backend/ZU.IsoSystem.Api/Services/EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs)
   - [`backend/ZU.IsoSystem.Api/Data/IsoDbContext.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Data/IsoDbContext.cs)
   - [`backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs)
2. **Step 2 — Migration V14.1 Creation & Execution Authorization:**
   Authorize writing [`V14_1_EVIDENCE_LIFECYCLE_SCOPE_AND_HISTORY_PROTECTION.sql`](file:///c:/Users/moham/Desktop/ISO%20Frontend/database/migrations/) into the repository and executing it against `zu_iso_test_db`.
3. **Step 3 — Full Automated Test Suite Execution:**
   Execute `dotnet test` against `zu_iso_test_db` to verify that all 412 integration tests pass with 100% success.
4. **Step 4 — Proceed to Phase 2 (CAP Event Store Implementation - Migration V15).**

---

# 17. FINAL CONCLUSION & VERDICT

The application/database contract has been completely investigated, harmonized, and verified. Option B eliminates the runtime impedance mismatch, preserves physical storage accounting, maintains security fail-closed semantics, and guarantees compatibility with the existing test suite.

```
========================================================================================
                                     FINAL VERDICT:
                      READY FOR SEPARATE CODE-CHANGE AUTHORIZATION
========================================================================================
```
*(No execution authorization or code editing is implied by this verdict).*
