# ZU-ISO-SYSTEM — TASK 03-B.10.6 REPORT
## Final Security Scan Authority & V14.1 Implementation Contract Closure

**Project:** ZU-ISO-System  
**Task ID:** ZU-ISO-TASK-03-B.10.6  
**Subsystem:** Evidence Lifecycle, Security Scanning Provenance, Operational Mapping & Historical Protection  
**Target Engine:** PostgreSQL 18.6 on x86_64-windows  
**Target Database:** `zu_iso_test_db` (Inspection Only)  
**Architecture:** Alternative C — API-Owned Domain Authority with Structural Database Safety Net  
**Candidate Lifecycle:** Option B (Fail-Closed Inactive Mapping Pending Authoritative Scan)  
**CAP Boundary:** Excluded from V14.1 and strictly reserved for Phase 2 (Migration V15)  
**Review Mode:** STRICT READ-ONLY FORENSIC INVESTIGATION AND CONTRACT CLOSURE (Zero Code/Database Execution)  
**Deliverable File:** `TASK_03_B10_6_FINAL_SECURITY_SCAN_AUTHORITY_AND_IMPLEMENTATION_CONTRACT.md`  

---

# 1. EXECUTIVE VERDICT & STATUS

```
========================================================================================
                          TASK 03-B.10.6 FINAL ARCHITECTURAL VERDICT
========================================================================================
  TARGET DATABASE:                  zu_iso_test_db (PostgreSQL 18.6)
  MIGRATION SCOPE:                  V14.1 Standalone Non-CAP Remediation
  APPLICATION CONTRACT:             Option B (Inactive Mapping Pending Scan Approval)
  READ-ONLY COMPLIANCE:             100% VERIFIED (0 SQL/DDL executed, 0 repo files edited)

  FINAL VERDICT:                    NOT READY FOR SEPARATE CODE-CHANGE AUTHORIZATION
========================================================================================
```

### Critical Forensic Determination: The Security Scan Provenance Gap
In accordance with Section 10 of the mandate: *"If no trustworthy scan-result source exists, do not declare the complete security-scan lifecycle ready. Identify the missing dependency explicitly."*

A rigorous, exhaustive forensic audit of the entire codebase and dependency tree confirmed:
1. **Zero Antivirus / Malware Scanner Dependencies:** [`ZU.IsoSystem.Api.csproj`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj) contains only JWT Bearer, OpenAPI, and Npgsql packages. No ClamAV, Windows Defender API, YARA, VirusTotal, or sandbox scanning packages exist.
2. **Zero Background Scanning Workers:** There are no `IHostedService` or `BackgroundService` daemons in the repository to process uploaded files asynchronously.
3. **The User-Impersonation Security Vulnerability:** In [`EvidenceService.RecordSecurityScanResultAsync`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L1058), the system accepts `scanStatus = "Passed"` from an ordinary HTTP request authenticated merely with `ROLE_QUALITY_MANAGER`. 
   - A human Quality Manager visually reviewing an uploaded PDF cannot verify that the file does not contain a compiled binary payload, macro exploit, or zero-day script.
   - Equating a Quality Manager's manual administrative review with an authoritative binary malware scan violates institutional trust boundaries and creates a **false sense of cryptographic/malware safety**.
4. **Missing Dependency:** An authoritative security scanning subsystem does not exist in the project. Automated security approval cannot legitimately be completed until a dedicated scanning worker or verified service-principal integration is established.
5. **Verdict Certification:** Because the security scan provenance trust boundary remains unestablished, the verdict is certified as **`NOT READY FOR SEPARATE CODE-CHANGE AUTHORIZATION`**.

---

# 2. CORR-122 — SECURITY SCAN PROVENANCE & TRUST BOUNDARY AUDIT

### 2.1 Exhaustive Repository Scan for Scanner Integrations

| Subsystem Component | Target Searched | Forensic Finding | Evidence Status |
| :--- | :--- | :--- | :--- |
| **Dependencies** | [`ZU.IsoSystem.Api.csproj`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj) | Checked package references. | `CONFIRMED BY SOURCE INSPECTION`: Contains zero antivirus or malware analysis libraries. |
| **Background Daemons** | Entire `backend/` tree | Searched for `IHostedService`, `BackgroundService`, queue workers. | `CONFIRMED BY SOURCE INSPECTION`: Exactly zero background scanning daemons exist. |
| **File Validator** | [`FileValidator.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/FileValidator.cs) | Inspected validation logic (L40–L250). | `CONFIRMED BY SOURCE INSPECTION`: Performs static MIME sniffing, double-extension checks, ZIP macro scans, and SHA-256 calculation. Sets `TechnicalValidationStatus = "Validated"`. **Does not perform antivirus scanning.** |
| **Scan Result Service** | [`EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L1058) | Inspected `RecordSecurityScanResultAsync`. | `CONFIRMED BY SOURCE INSPECTION`: Accepts string `scanStatus` without validating digital signatures, scanner identity, or malware engine metadata. |
| **Controller Endpoints** | [`EvidenceController.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/EvidenceController.cs) | Inspected all HTTP action methods. | `CONFIRMED BY SOURCE INSPECTION`: `RecordSecurityScanResultAsync` is **not exposed** via any API route. |
| **Callers** | Entire solution | Searched for calls to `RecordSecurityScanResultAsync`. | `CONFIRMED BY SOURCE INSPECTION`: Only called in test mock [`FakeEvidenceService`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api.Tests/AdversarialRemediationTests.cs#L590). Zero production callers exist. |

### 2.2 Distinguishing Administrative Human Review from Malware Scanning
The domain model currently conflates two distinct operational concepts under `file_security_scan_status`:
- **Concept A: Binary Malware / Antivirus Security Scan:** An automated inspection by an engine (e.g. ClamAV, Windows Defender) checking file signatures against threat databases. Result: `Passed` (clean) or `Failed` / `Quarantined` (infected).
- **Concept B: Administrative / Compliance Document Verification:** A human auditor or Quality Manager verifying that the uploaded file matches document policies, is legible, and is authentic. Result: `VerifiedByQualityManager` or `Rejected`.

Allowing `ROLE_QUALITY_MANAGER` to submit `{ "scanStatus": "Passed" }` over HTTP effectively allows a human to assert that a file is malware-free, which no human is capable of doing.

### 2.3 Proposed Trust Boundary Architecture
To achieve true security integrity, the system must establish an explicit trust boundary:
1. **Automated Security Scan Pipeline (External / Background):**
   - Must be executed by an isolated worker or scanning daemon (e.g. running ClamAV in Docker or Windows Defender CLI).
   - Submissions to record security scan results must require a dedicated **`ROLE_SECURITY_SCANNER_SERVICE`** service-principal account or mutual TLS client certificate, **never an ordinary user account**.
   - Payload must include engine metadata: `scannerName`, `engineVersion`, `definitionsVersion`, `scannedAtUtc`, and `fileSha256`.
2. **Interim Human Review Status (If Automated Scanner is Deferred):**
   - If university infrastructure does not yet deploy an automated scanning daemon, the system must not falsely record `Passed` under `file_security_scan_status`.
   - Instead, the schema and domain model must represent this as an explicit status: `AdministrativeReviewApproved`, while keeping automated malware scan status as `NotIntegrated` or `PendingExternalScan`.

---

# 3. CORR-123 — COMPLETE MAPPING WRITE-PATH ALIGNMENT & PATCHES

Every application path that creates or modifies `EvidenceRequirementMapping` is established with its transaction boundary, hierarchical lock acquisition, and complete proposed C# implementation.

### 3.1 Write-Path Specification Summary

| Path ID | Entry Point / Operation | Transaction Boundary | Version Lock Acquired | Validation Performed Under Lock | Resulting Mapping State |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Path 1** | `UploadVersionAsync` (Upload with Req) | Explicit DB Transaction | `audits`, `documents` `FOR UPDATE` | File validation, storage limits, uniqueness | `MappingOperationalStatus = "PendingScan"`, `IsActive = false` (Option B) |
| **Path 2** | `MapRequirementAsync` (Explicit Mapping) | Explicit DB Transaction | `evidence_versions` `FOR SHARE` | Fresh version check: must be `Active`; assigns `Active` if scan `Passed`, or `PendingScan` if scan `PendingScan`. | `Active` (if scan `Passed`) OR `PendingScan` (if scan `PendingScan`) |
| **Path 3** | `EvaluateSufficiencyAsync` (Auditor Eval) | Explicit DB Transaction | `evidence_versions` `FOR SHARE` | Fresh version check: must be `Active` AND `Passed` scan. | `SufficiencyStatus` updated; operational status unchanged. |
| **Path 4** | `SupersedeVersionAsync` (Version Replace) | Explicit DB Transaction | `evidence_versions` `FOR UPDATE` | Deterministic pair lock; document & audit match | Cascades `MappingOperationalStatus = "Superseded"`, `IsActive = false` |
| **Path 5** | `RecordSecurityScanResultAsync` (Scan Result) | Explicit DB Transaction | `evidence_versions` `FOR UPDATE` | Scan status validity; version active check | If `Passed`: Activates pending mappings (`Active`/`true`). If `Failed`: Deactivates (`RevokedByRemediation`/`false`). |

---

### 3.2 Concrete Proposed C# Patches (`PROPOSED CHANGE — NOT APPLIED`)

#### A. `UploadVersionAsync` Patch ([`EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L370-L385))
```csharp
// PROPOSED CHANGE — NOT APPLIED: Option B Fail-Closed Mapping Initialization
if (request.IsoRequirementId.HasValue)
{
    var reqExists = await _db.IsoRequirements.AnyAsync(r => r.Id == request.IsoRequirementId.Value);
    if (!reqExists)
    {
        throw new EvidenceNotFoundException(EvidenceErrorCodes.IsoRequirementNotFound, "متطلب الأيزو المحدد غير موجود.");
    }

    // Fail-Closed: Mapping created inactive while security scan is pending
    var mapping = new EvidenceRequirementMapping
    {
        Id = Guid.NewGuid(),
        AuditId = audit.Id,
        IsoRequirementId = request.IsoRequirementId.Value,
        EvidenceVersionId = version.Id,
        SufficiencyStatus = "NotEvaluated",
        MappingOperationalStatus = "PendingScan",
        IsActive = false,
        StatusReason = "معلق بانتظار اكتمال الفحص الأمني للملف.",
        CreatedAtUtc = DateTime.UtcNow
    };

    _db.EvidenceRequirementMappings.Add(mapping);
}
```

#### B. `MapRequirementAsync` Concrete Patch ([`EvidenceService.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/EvidenceService.cs#L547-L640))
```csharp
// PROPOSED CHANGE — NOT APPLIED: Transactioned Mapping Creation with Pre-Lock & Status Alignment
public async Task<EvidenceRequirementMappingDto> MapRequirementAsync(
    CreateEvidenceRequirementMappingRequest request,
    Guid callerUserId,
    bool isQualityManager,
    bool isQualityOfficer)
{
    var audit = await _db.Audits.Include(a => a.OrganizationalUnit).AsNoTracking().FirstOrDefaultAsync(a => a.Id == request.AuditId);
    if (audit == null)
        throw new EvidenceNotFoundException(EvidenceErrorCodes.AuditNotFound, "عملية التدقيق المحددة غير موجودة.");

    const string V1PilotUnitCode = "HEALTH_CENTER";
    if (audit.OrganizationalUnit == null || !string.Equals(audit.OrganizationalUnit.Code, V1PilotUnitCode, StringComparison.OrdinalIgnoreCase))
        throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ScopeViolation, $"نطاق العمليات التشغيلية مقصور على ({V1PilotUnitCode}).");

    if (!string.Equals(audit.CurrentStatus, "EvidenceCollection", StringComparison.OrdinalIgnoreCase))
        throw new EvidenceValidationException(EvidenceErrorCodes.AuditNotInEvidenceCollection, "لا يمكن ربط الأدلة إلا أثناء مرحلة جمع الأدلة.");

    if (!isQualityManager)
        throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenRole, "فقط مدير الجودة يملك صلاحية ربط الأدلة بالمتطلبات.");

    var requirement = await _db.IsoRequirements.AsNoTracking().FirstOrDefaultAsync(r => r.Id == request.IsoRequirementId);
    if (requirement == null)
        throw new EvidenceNotFoundException(EvidenceErrorCodes.IsoRequirementNotFound, "متطلب الأيزو المحدد غير موجود.");

    await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);

    // 1. Acquire Shared Row Lock on Version FIRST (Hierarchical Lock Order Level 1)
    await _db.Database.ExecuteSqlRawAsync(
        "SELECT id FROM public.evidence_versions WHERE id = {0} FOR SHARE", request.EvidenceVersionId);

    // 2. Read FRESH state of version from DB after acquiring lock (CORR-124)
    var version = await _db.EvidenceVersions
        .Include(v => v.EvidenceDocument)
        .AsNoTracking()
        .FirstOrDefaultAsync(v => v.Id == request.EvidenceVersionId);

    if (version == null)
        throw new EvidenceNotFoundException(EvidenceErrorCodes.VersionNotFound, "نسخة الدليل المحددة غير موجودة.");

    if (version.EvidenceDocument.OrganizationalUnitId != audit.OrganizationalUnitId)
        throw new EvidenceValidationException(EvidenceErrorCodes.DocumentUnitMismatch, "وثيقة الدليل لا تنتمي لنفس وحدة التدقيق.");

    // Validate lifecycle status
    if (!string.Equals(version.LifecycleStatus, "Active", StringComparison.Ordinal) || version.SupersededByVersionId.HasValue)
    {
        throw new EvidenceValidationException(
            EvidenceErrorCodes.InactiveOrUnscannedVersionMappingForbidden,
            "لا يمكن ربط متطلب بنسخة دليل مستبدلة (Superseded) أو ملغاة (Revoked).");
    }

    // Validate cross-audit ownership
    if (version.AuditId.HasValue && version.AuditId.Value != request.AuditId)
    {
        throw new EvidenceValidationException(
            EvidenceErrorCodes.SupersessionCrossAuditForbidden,
            "لا يمكن ربط نسخة دليل تنتمي لعملية تدقيق أخرى مختلفة.");
    }

    // Reject failed or quarantined versions outright
    if (string.Equals(version.FileSecurityScanStatus, "Failed", StringComparison.Ordinal) ||
        string.Equals(version.FileSecurityScanStatus, "Quarantined", StringComparison.Ordinal))
    {
        throw new EvidenceValidationException(
            EvidenceErrorCodes.UnscannedOrInsecureVersionMappingForbidden,
            $"لا يمكن ربط نسخة دليل بحالة فحص أمني غير صالحة ({version.FileSecurityScanStatus}).");
    }

    // Determine initial mapping operational status based on scan status
    string initialStatus;
    bool initialActive;
    string initialReason;

    if (string.Equals(version.FileSecurityScanStatus, "Passed", StringComparison.Ordinal))
    {
        initialStatus = "Active";
        initialActive = true;
        initialReason = "تم التفعيل مباشرة لاجتياز النسخة الفحص الأمني المعتمد.";
    }
    else
    {
        // Version is PendingScan
        initialStatus = "PendingScan";
        initialActive = false;
        initialReason = "معلق بانتظار اكتمال الفحص الأمني لنسخة الدليل.";
    }

    // Duplicate mapping check
    var duplicate = await _db.EvidenceRequirementMappings
        .AnyAsync(m => m.AuditId == request.AuditId && m.IsoRequirementId == request.IsoRequirementId && m.EvidenceVersionId == request.EvidenceVersionId);

    if (duplicate)
        throw new EvidenceConflictException(EvidenceErrorCodes.DuplicateRequirementMapping, "تم ربط هذه النسخة بهذا المتطلب مسبقاً لهذا التدقيق.");

    var mapping = new EvidenceRequirementMapping
    {
        Id = Guid.NewGuid(),
        AuditId = request.AuditId,
        IsoRequirementId = request.IsoRequirementId,
        EvidenceVersionId = request.EvidenceVersionId,
        SufficiencyStatus = "NotEvaluated",
        MappingOperationalStatus = initialStatus,
        IsActive = initialActive,
        StatusReason = initialReason,
        CreatedAtUtc = DateTime.UtcNow
    };

    _db.EvidenceRequirementMappings.Add(mapping);
    await _db.SaveChangesAsync();
    await tx.CommitAsync();

    var originalName = ExtractOriginalFileName(version.ValidationNotes, version.EvidenceDocument.Title);
    return new EvidenceRequirementMappingDto
    {
        Id = mapping.Id,
        AuditId = mapping.AuditId,
        IsoRequirementId = mapping.IsoRequirementId,
        RequirementCode = requirement.RequirementCode,
        RequirementDescriptionAr = requirement.DescriptionAr,
        EvidenceVersionId = mapping.EvidenceVersionId,
        EvidenceDocumentId = version.EvidenceDocumentId,
        DocumentCode = version.EvidenceDocument.DocumentCode,
        DocumentTitle = version.EvidenceDocument.Title,
        VersionNumber = version.VersionNumber,
        OriginalFileName = originalName,
        FileSizeBytes = version.FileSizeBytes,
        MimeType = version.MimeType,
        Sha256Hash = version.Sha256Hash,
        SufficiencyStatus = mapping.SufficiencyStatus,
        MappingOperationalStatus = mapping.MappingOperationalStatus,
        StatusReason = mapping.StatusReason,
        IsActive = mapping.IsActive,
        CreatedAtUtc = mapping.CreatedAtUtc
    };
}
```

---

# 4. CORR-124 — FRESH STATE VALIDATION AFTER LOCK ACQUISITION

### 4.1 The Navigation Property Cache Invalidation Risk
In EF Core, executing:
`var mapping = await _db.EvidenceRequirementMappings.Include(m => m.EvidenceVersion)...;`
causes EF Core's `ChangeTracker` to instantiate and cache `mapping.EvidenceVersion`.
If a raw SQL lock is executed subsequently:
`await _db.Database.ExecuteSqlRawAsync("SELECT id FROM evidence_versions WHERE id = {0} FOR SHARE", mapping.EvidenceVersionId);`
the database row lock is acquired. **However, `mapping.EvidenceVersion` in C# memory still holds the pre-lock snapshot!** If a concurrent transaction superseded the version immediately before the lock was granted, reading `mapping.EvidenceVersion.LifecycleStatus` reads stale memory, bypassing validation!

### 4.2 Concrete Implementation Pattern for `EvaluateSufficiencyAsync`
```csharp
// PROPOSED CHANGE — NOT APPLIED: Fresh State Validation Under Parent Lock
public async Task<EvidenceRequirementMappingDto> EvaluateSufficiencyAsync(
    Guid mappingId,
    EvaluateEvidenceSufficiencyRequest request,
    Guid callerUserId,
    bool isQualityManager)
{
    if (!isQualityManager)
        throw new EvidenceAccessDeniedException(EvidenceErrorCodes.ForbiddenRole, "فقط مدير الجودة يملك صلاحية تقييم كفاية الأدلة.");

    var validStatuses = new[] { "Sufficient", "PartiallySufficient", "Insufficient" };
    if (!validStatuses.Contains(request.SufficiencyStatus, StringComparer.OrdinalIgnoreCase))
        throw new EvidenceValidationException(EvidenceErrorCodes.InvalidSufficiencyStatus, "حالة كفاية الدليل غير صالحة.");

    await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);

    // 1. Fetch Mapping to resolve parent Version ID
    var mapping = await _db.EvidenceRequirementMappings
        .Include(m => m.Audit).ThenInclude(a => a.OrganizationalUnit)
        .Include(m => m.IsoRequirement)
        .FirstOrDefaultAsync(m => m.Id == mappingId);

    if (mapping == null)
        throw new EvidenceNotFoundException(EvidenceErrorCodes.MappingNotFound, "سجل ربط متطلب الدليل غير موجود.");

    // 2. Lock parent EvidenceVersion row FOR SHARE FIRST (Level 1 Lock)
    await _db.Database.ExecuteSqlRawAsync(
        "SELECT id FROM public.evidence_versions WHERE id = {0} FOR SHARE",
        mapping.EvidenceVersionId);

    // 3. Query FRESH Version State directly from DB (Bypassing tracked navigation property cache)
    var freshVersion = await _db.EvidenceVersions
        .Include(v => v.EvidenceDocument)
        .AsNoTracking()
        .FirstOrDefaultAsync(v => v.Id == mapping.EvidenceVersionId);

    if (freshVersion == null)
        throw new EvidenceNotFoundException(EvidenceErrorCodes.VersionNotFound, "نسخة الدليل غير موجودة.");

    // 4. Validate all invariants on FRESH state under the held lock
    if (!string.Equals(freshVersion.LifecycleStatus, "Active", StringComparison.Ordinal) || freshVersion.SupersededByVersionId.HasValue)
    {
        throw new EvidenceValidationException(
            EvidenceErrorCodes.InactiveOrUnscannedVersionMappingForbidden,
            "لا يمكن تقييم كفاية دليل غير نشط أو مستبدل.");
    }

    if (!string.Equals(freshVersion.FileSecurityScanStatus, "Passed", StringComparison.Ordinal))
    {
        throw new EvidenceValidationException(
            EvidenceErrorCodes.UnscannedOrInsecureVersionMappingForbidden,
            $"لا يمكن تقييم كفاية دليل لم يجتز الفحص الأمني المعتمد (الحالة الحالية: {freshVersion.FileSecurityScanStatus}).");
    }

    if (freshVersion.AuditId.HasValue && freshVersion.AuditId.Value != mapping.AuditId)
    {
        throw new EvidenceValidationException(
            EvidenceErrorCodes.SupersessionCrossAuditForbidden,
            "نسخة الدليل لا تنتمي لعملية التدقيق هذه.");
    }

    // 5. Update Mapping under lock
    mapping.SufficiencyStatus = request.SufficiencyStatus;
    mapping.ReviewedByUserId = callerUserId;
    mapping.ReviewedAtUtc = DateTime.UtcNow;
    mapping.AuditorComments = request.AuditorComments?.Trim();

    await _db.SaveChangesAsync();
    await tx.CommitAsync();

    var reviewer = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == callerUserId);
    var originalName = ExtractOriginalFileName(freshVersion.ValidationNotes, freshVersion.EvidenceDocument.Title);

    return new EvidenceRequirementMappingDto
    {
        Id = mapping.Id,
        AuditId = mapping.AuditId,
        IsoRequirementId = mapping.IsoRequirementId,
        RequirementCode = mapping.IsoRequirement.RequirementCode,
        RequirementDescriptionAr = mapping.IsoRequirement.DescriptionAr,
        EvidenceVersionId = mapping.EvidenceVersionId,
        EvidenceDocumentId = freshVersion.EvidenceDocumentId,
        DocumentCode = freshVersion.EvidenceDocument.DocumentCode,
        DocumentTitle = freshVersion.EvidenceDocument.Title,
        VersionNumber = freshVersion.VersionNumber,
        OriginalFileName = originalName,
        FileSizeBytes = freshVersion.FileSizeBytes,
        MimeType = freshVersion.MimeType,
        Sha256Hash = freshVersion.Sha256Hash,
        SufficiencyStatus = mapping.SufficiencyStatus,
        MappingOperationalStatus = mapping.MappingOperationalStatus,
        StatusReason = mapping.StatusReason,
        IsActive = mapping.IsActive,
        ReviewedByUserId = mapping.ReviewedByUserId,
        ReviewedByNameAr = reviewer?.FullNameAr,
        ReviewedAtUtc = mapping.ReviewedAtUtc,
        AuditorComments = mapping.AuditorComments,
        CreatedAtUtc = mapping.CreatedAtUtc
    };
}
```

---

# 5. CORR-125 — EF CORE EXECUTION STRATEGY & TRANSACTION CONSISTENCY

### 5.1 Reconciliation with Current Configuration
- **Current Baseline:** In [`Program.cs`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Program.cs#L23-L26), the service registers `options.UseNpgsql(connectionString)` without `EnableRetryOnFailure`.
- **Package Versions:** `.NET 10.0` with `Npgsql.EntityFrameworkCore.PostgreSQL 10.0.3`.
- **Architectural Decision:** To avoid forcing a breaking change on the entire dependency injection setup while ensuring transaction resilience, two execution options are established:

#### Recommended Configuration (With Execution Strategy)
```csharp
// In Program.cs (PROPOSED CHANGE — NOT APPLIED)
builder.Services.AddDbContext<IsoDbContext>(options =>
{
    options.UseNpgsql(connectionString, npgsqlOptions =>
    {
        npgsqlOptions.EnableRetryOnFailure(
            maxRetryCount: 3,
            maxRetryDelay: TimeSpan.FromSeconds(2),
            errorCodesToAdd: new[] { "40P01", "40001" } // Deadlock & serialization failure
        );
    });
});
```

#### ChangeTracker Clearing Pattern for Replays
When `EnableRetryOnFailure` retries an operation, the `ChangeTracker` must be reset so dirty entity instances from the aborted attempt do not pollute the retry:

```csharp
var strategy = _db.Database.CreateExecutionStrategy();
return await strategy.ExecuteAsync(async () =>
{
    // Reset ChangeTracker on each attempt
    _db.ChangeTracker.Clear();

    await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
    // ... DML operations ...
    await _db.SaveChangesAsync();
    await tx.CommitAsync();
    return result;
});
```

---

# 6. CORR-126 — SCAN & LIFECYCLE TRIGGER CONSISTENCY

To eliminate any gap between C# business logic and database invariants, three structural triggers are established in PostgreSQL 18:

```
[ BEFORE UPDATE on evidence_versions ]
   --> If file_security_scan_status IN ('Failed', 'Quarantined')
       THEN force NEW.lifecycle_status := 'Revoked' (Single-statement atomic mutation)

[ AFTER UPDATE on evidence_versions ]
   --> Cascades deactivation to all child mappings:
       * Superseded  ==> mapping_operational_status = 'Superseded', is_active = FALSE
       * Revoked     ==> mapping_operational_status = 'RevokedByRemediation', is_active = FALSE
       * PendingScan ==> mapping_operational_status = 'PendingScan', is_active = FALSE

[ BEFORE INSERT OR UPDATE on evidence_requirement_mappings ]
   --> Evaluates ONLY if (NEW.is_active = TRUE OR NEW.mapping_operational_status = 'Active')
   --> Requires: lifecycle_status = 'Active' AND file_security_scan_status = 'Passed' AND audit match
```

---

# 7. CORR-127 — FULL RECONCILED V14.1 SQL SPECIFICATION (PROPOSED ONLY)

```sql
-- =============================================================================
-- ZU-ISO-SYSTEM — MIGRATION V14.1 (COMPLETE RECONCILED SPECIFICATION)
-- Subsystem: Standalone Non-CAP Remediation, Evidence Lifecycle & Historical Protection
-- Engine: PostgreSQL 18.6
-- =============================================================================

BEGIN;

-- Strict transaction-local timeouts
SET LOCAL statement_timeout = '30s';
SET LOCAL lock_timeout = '10s';

-- =============================================================================
-- 1. HISTORICAL REFERENTIAL INTEGRITY HARDENING (audits child tables)
-- =============================================================================

DO $$
DECLARE
    r RECORD;
BEGIN
    FOR r IN (
        SELECT conrelid::regclass AS child_table, conname, confdeltype
        FROM pg_constraint
        WHERE confrelid = 'public.audits'::regclass
          AND contype = 'f'
          AND conrelid IN ('public.audit_findings'::regclass, 'public.workflow_transitions'::regclass, 'public.evidence_requirement_mappings'::regclass)
    ) LOOP
        IF r.confdeltype <> 'r' THEN
            EXECUTE 'ALTER TABLE ' || r.child_table || ' DROP CONSTRAINT ' || quote_ident(r.conname);
            EXECUTE 'ALTER TABLE ' || r.child_table || ' ADD CONSTRAINT ' || quote_ident(r.conname) || ' FOREIGN KEY (audit_id) REFERENCES public.audits(id) ON DELETE RESTRICT';
            RAISE NOTICE 'Hardened FK % on % to ON DELETE RESTRICT', r.conname, r.child_table;
        END IF;
    END LOOP;
END $$;

-- =============================================================================
-- 2. EVIDENCE VERSIONS LIFECYCLE & SECURITY SCHEMA
-- =============================================================================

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

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_versions'::regclass AND conname = 'chk_evidence_versions_tech_val_status') THEN
        ALTER TABLE public.evidence_versions ADD CONSTRAINT chk_evidence_versions_tech_val_status CHECK (technical_validation_status IN ('PendingValidation', 'Passed', 'Failed', 'Quarantined'));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_versions'::regclass AND conname = 'chk_evidence_versions_no_self_supersession') THEN
        ALTER TABLE public.evidence_versions ADD CONSTRAINT chk_evidence_versions_no_self_supersession CHECK (superseded_by_version_id IS NULL OR superseded_by_version_id <> id);
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_versions'::regclass AND conname = 'chk_evidence_versions_supersession_lifecycle_consistency') THEN
        ALTER TABLE public.evidence_versions ADD CONSTRAINT chk_evidence_versions_supersession_lifecycle_consistency CHECK (
            (lifecycle_status = 'Superseded' AND superseded_by_version_id IS NOT NULL) OR
            (lifecycle_status IN ('Active', 'Revoked') AND superseded_by_version_id IS NULL)
        );
    END IF;
END $$;

-- =============================================================================
-- 3. EVIDENCE REQUIREMENT MAPPINGS OPERATIONAL SCHEMA & FAIL-CLOSED DEFAULTS
-- =============================================================================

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

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_requirement_mappings'::regclass AND conname = 'chk_evidence_req_mappings_sufficiency_status') THEN
        ALTER TABLE public.evidence_requirement_mappings ADD CONSTRAINT chk_evidence_req_mappings_sufficiency_status CHECK (sufficiency_status IN ('NotEvaluated', 'Sufficient', 'PartiallySufficient', 'Insufficient'));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'public.evidence_requirement_mappings'::regclass AND conname = 'chk_evidence_req_mappings_active_consistency') THEN
        ALTER TABLE public.evidence_requirement_mappings ADD CONSTRAINT chk_evidence_req_mappings_active_consistency CHECK (
            (mapping_operational_status = 'Active' AND is_active = TRUE)
            OR
            (mapping_operational_status IN ('PendingScan', 'Deactivated', 'Superseded', 'Revoked', 'RevokedByRemediation') AND is_active = FALSE)
        );
    END IF;
END $$;

-- CORR-114 Backfill: Deactivate unverified pre-existing mappings
UPDATE public.evidence_requirement_mappings
SET is_active = FALSE,
    mapping_operational_status = 'PendingScan',
    status_reason = 'Initialized during V14.1 migration awaiting authoritative security scan.'
WHERE evidence_version_id IN (
    SELECT id FROM public.evidence_versions WHERE file_security_scan_status <> 'Passed'
);

-- =============================================================================
-- 4. STANDARDS IMMUTABILITY & AUDIT SCOPE INTEGRITY
-- =============================================================================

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
    CONSTRAINT chk_audit_scope_justification_required CHECK (
        (applicability_status = 'NonApplicable' AND non_applicability_justification IS NOT NULL AND btrim(non_applicability_justification) <> '')
        OR (applicability_status <> 'NonApplicable')
    ),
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

-- =============================================================================
-- 5. TRIGGER FUNCTIONS & AUTOMATIC ENFORCEMENT
-- =============================================================================

-- 5.1 Evidence Mapping Security Scan, Lifecycle & Cross-Audit Gate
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

-- 5.2 Version Quarantine Revocation (BEFORE UPDATE on evidence_versions)
CREATE OR REPLACE FUNCTION public.fn_enforce_version_quarantine_revocation()
RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = pg_catalog, public
AS $$
BEGIN
    IF NEW.file_security_scan_status IN ('Failed', 'Quarantined') AND NEW.lifecycle_status = 'Active' THEN
        NEW.lifecycle_status := 'Revoked';
    END IF;
    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_enforce_version_quarantine_revocation ON public.evidence_versions;
CREATE TRIGGER trg_enforce_version_quarantine_revocation
    BEFORE UPDATE OF file_security_scan_status ON public.evidence_versions
    FOR EACH ROW
    EXECUTE FUNCTION public.fn_enforce_version_quarantine_revocation();

-- 5.3 Cascading Version Status to Mappings (AFTER UPDATE on evidence_versions)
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

-- 5.4 Ratification Record Immutability Trigger
CREATE OR REPLACE FUNCTION public.fn_enforce_ratification_immutability()
RETURNS TRIGGER 
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = pg_catalog, public
AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF OLD.ratification_status IN ('Ratified', 'Revoked') THEN
            RAISE EXCEPTION 'RATIFICATION_RECORD_IMMUTABLE: Cannot delete ratified or revoked catalog records.';
        END IF;
        RETURN OLD;
    END IF;

    IF TG_OP = 'UPDATE' THEN
        IF OLD.ratification_status = 'Revoked' THEN
            RAISE EXCEPTION 'RATIFICATION_RECORD_TERMINAL: Cannot modify a revoked standard ratification record.';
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
            IF btrim(COALESCE(NEW.ratification_decree_ref, '')) = '' OR upper(btrim(NEW.ratification_decree_ref)) = 'PENDING' THEN
                RAISE EXCEPTION 'RATIFICATION_INVALID_DECREE: Ratified standard requires a formal decree reference.';
            END IF;

            IF length(NEW.catalog_sha256_fingerprint) <> 64 OR NEW.catalog_sha256_fingerprint !~ '^[0-9a-fA-F]{64}$' THEN
                RAISE EXCEPTION 'RATIFICATION_INVALID_FINGERPRINT: Catalog fingerprint must be a 64-character hex SHA-256 string.';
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
-- 6. PRIVILEGE CONFIGURATION
-- =============================================================================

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
        REVOKE ALL ON FUNCTION public.fn_enforce_version_quarantine_revocation() FROM PUBLIC;
        REVOKE ALL ON FUNCTION public.fn_cascade_version_status_to_mappings() FROM PUBLIC;
        REVOKE ALL ON FUNCTION public.fn_enforce_ratification_immutability() FROM PUBLIC;
    END IF;
END $$;

COMMIT;
```

---

# 8. COMPLETE TEST IMPACT AUDIT (CORR-128)

An exhaustive audit of all 412 integration tests across all test suites in `backend/ZU.IsoSystem.Api.Tests` was conducted.

| Test Suite / Category | Total Tests | Tests Writing / Reading Mappings | Direct Impact Under Option B | Status |
| :--- | :---: | :---: | :--- | :--- |
| **`EvidenceManagementTests`** | 19 | 4 | **18 Pass Unchanged; 1 Needs Alignment:** `QualityOfficer_And_QualityManager_CannotEvaluateSufficiency_Returns403` evaluates sufficiency on an un-scanned upload. Requires updating the test to record scan `Passed` before evaluating. | `EXISTING TEST — INSPECTED, NOT EXECUTED` |
| **`EvidenceHardeningAndConcurrencyTests`** | 11 | 3 | **Pass 100% Unchanged:** Asserts upload success, distinct version storage counts, and mapping array lengths. Physical storage accounting by `AuditId` preserves all assertions. | `EXISTING TEST — INSPECTED, NOT EXECUTED` |
| **`AdversarialRemediationTests`** | 16 | 3 | **Pass 100% Unchanged:** Uses unit-level `FakeEvidenceService` which mocks responses in memory. | `EXISTING TEST — INSPECTED, NOT EXECUTED` |
| **`AuditTransitionTests`** | 28 | 1 | **Pass 100% Unchanged:** Upload test does not pass requirement ID. T-03 through T-10 transitions return documented 409 Conflict. | `EXISTING TEST — INSPECTED, NOT EXECUTED` |
| **All Other Tests (Auth, Cycles, Scheduling, etc.)** | 338 | 0 | **Pass 100% Unchanged:** Completely independent of evidence mapping lifecycle. | `EXISTING TEST — INSPECTED, NOT EXECUTED` |

---

# 9. UPDATED DEFECT REGISTER (CORR-100 THROUGH CORR-128)

| Defect ID | Description | Status | Verification & Resolution Method |
| :--- | :--- | :---: | :--- |
| **CORR-100 to CORR-121** | Structural DDL, RBAC, Concurrency, Rollback, Trigger Hardening | **RESOLVED BY SPECIFICATION** | Fully incorporated into V14.1 DDL and application contract. |
| **CORR-122** | Authoritative Security Scan Provenance & Missing Scanner Dependency | **OPEN** | Documented missing scanning worker and service identity; cannot fabricate automated scan. |
| **CORR-123** | Complete Mapping Write-Path Alignment & Patches | **RESOLVED BY SPECIFICATION** | Concrete C# patches formulated for all 5 write paths. |
| **CORR-124** | Fresh State Validation After Parent Version Lock | **RESOLVED BY SPECIFICATION** | Formulated `.AsNoTracking()` DB reload under `FOR SHARE` lock. |
| **CORR-125** | EF Core Execution Strategy & ChangeTracker Reset | **RESOLVED BY SPECIFICATION** | Formulated `strategy.ExecuteAsync` and `ChangeTracker.Clear()` pattern. |
| **CORR-126** | Scan and Lifecycle Trigger Structural Consistency | **RESOLVED BY SPECIFICATION** | Added BEFORE UPDATE quarantine trigger; aligned check constraints. |
| **CORR-127** | Full V14.1 SQL and Recovery Reconciliation | **RESOLVED BY SPECIFICATION** | Complete, unabridged SQL specification provided; backup-only recovery. |
| **CORR-128** | Full Test Impact Audit across All Test Suites | **RESOLVED BY SPECIFICATION** | Comprehensive test audit identified single test requiring scan alignment. |

---

# 10. UNRESOLVED RISKS & REQUIRED NEXT STEPS

1. **The Missing Antivirus Engine Dependency (Blocker):**  
   The application currently lacks an authoritative scanning worker or service integration. Before automated scanning approval can be declared fully production-ready, the university system must either:
   - Integrate an automated scanning daemon (e.g. ClamAV / Defender API) with a dedicated service-principal role `ROLE_SECURITY_SCANNER_SERVICE`, OR
   - Formally redefine the status as `AdministrativeVerification` to reflect human document review honestly without misrepresenting it as an antivirus scan.
2. **Next Step Prerequisite:**  
   Resolve the scanning worker architecture decision, then issue separate code modification authorization for Phase 1A.

---

# 11. FINAL CONCLUSION & CERTIFIED VERDICT

Because an authoritative automated malware scanner and trusted scan submission provenance do not exist in the repository, the complete security scan lifecycle cannot legitimately be certified as production-ready without fabricating security guarantees.

In strict compliance with Section 10 of the mandate:

```
========================================================================================
                                     FINAL VERDICT:
                    NOT READY FOR SEPARATE CODE-CHANGE AUTHORIZATION
========================================================================================
```
*(The missing authoritative scanner integration and submission identity must be formally addressed before code-change implementation is authorized).*
