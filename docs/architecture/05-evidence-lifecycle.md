# ZU-ISO-System — Evidence Document Lifecycle & Versioning Architecture

> **Document ID:** `ARCH-DOC-05`  
> **Status:** Draft Proposal for Phase 1 Review  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)  
> **Skill Authorities:** `files-and-media-engineering`, `full-stack-security-engineer`, `database-schema-design`

---

## 1. Evidence Governance Principles

Evidence documents (syllabi, committee meeting minutes, student evaluations, calibration logs, safety certificates) constitute the institutional proof of compliance for Zarqa University. The system treats evidence under strict legal and forensic standards:

1. **Immutable Versioning:** Uploaded evidence files are strictly immutable. Modifying an evidence submission never overwrites or deletes the previous file; it registers a new sequential version (`v1`, `v2`, `v3`).
2. **Cryptographic Fingerprinting:** Every file version is hashed using **SHA-256** during streaming ingestion before persistence. The checksum is permanently stored and verified to guarantee tamper-evidence.
3. **Mandatory Technical Validation Pipeline:** An uploaded file is **untrusted and quarantined** upon receipt. It cannot be viewed by auditors or processed by the AI service until it successfully passes technical integrity and malware validation.
4. **Many-to-Many Requirement Mapping:** A single institutional document (e.g., *University Quality Policy Manual 2026*) frequently satisfies multiple ISO clauses across multiple audits. The data model decouples the physical evidence version from the audit requirement mappings.
5. **Traceable Attribution:** Every version retains the physical user ID of the uploader, precise UTC timestamp, and a mandatory institutional reason for revision.

---

## 2. End-to-End Evidence Ingestion Pipeline

```mermaid
sequenceDiagram
    autonumber
    actor QO as Quality Officer
    participant SPA as React Frontend
    participant API as C# Web API (Ingestion Controller)
    participant Pipe as Technical Validation Pipeline
    participant Hash as SHA-256 Stream Hasher
    participant Storage as IStorageProvider (Quarantine)
    participant DB as PostgreSQL Database
    participant AI as Python AI Worker (Post-Validation)

    QO->>SPA: Selects Document & Enters Metadata / Revision Note
    SPA->>API: POST /api/v1/evidence/upload (Multipart Stream)
    API->>Hash: Pipe Request Stream Through SHA-256 Stream Calculator
    Hash->>Storage: Stream Raw Bytes to Quarantine Storage Path
    Hash-->>API: Calculated SHA-256 Hash
    API->>DB: Insert EvidenceVersion Record (Status: 'PendingValidation', Hash, UploaderId)
    API-->>SPA: 202 Accepted {evidenceId, versionId, status: 'PendingValidation'}

    Note over API,Pipe: Async Technical Validation Triggered
    API->>Pipe: Execute File Sniffing & Virus Scan
    alt Validation FAILS (Corrupt or Malware Detected)
        Pipe->>DB: Update EvidenceVersion Status = 'Quarantined' / 'Failed'
        Pipe->>Storage: Move File to Isolation Quarantine Bucket
        Note over Pipe,SPA: File is blocked from Auditors & AI
    else Validation SUCCEEDS (Clean & Format Verified)
        Pipe->>DB: Update EvidenceVersion Status = 'PassedValidation'
        Pipe->>Storage: Promote File to Active Verified Storage Path
        API->>AI: Dispatch Async Background Job (Extract Text & Run Clause Match)
    end
```

---

## 3. Detailed Lifecycle Stages

### Stage 1: Upload & Quarantine
- The file stream is accepted via chunked or buffered multipart streaming to prevent memory exhaustion (`files-and-media-engineering`).
- The stream passes through a streaming cryptographic hasher (`System.Security.Cryptography.SHA256`) that calculates the checksum in a single pass without loading the entire payload into RAM.
- The file is saved with a GUID-based filename in an isolated, non-executable quarantine directory.
- An `EvidenceVersion` entity is created with:
  - `status = ValidationStatus.PendingValidation`
  - `sha256_hash = calculatedHash`
  - `uploaded_by_id = authenticatedUserId`
  - `uploaded_at_utc = DateTime.UtcNow`
  - `revision_reason = clientProvidedReason`

### Stage 2: Technical File Validation (Gatekeeper)
The technical validation service performs three automated checks before any file can be marked `PassedValidation`:
1. **Magic-Byte Sniffing:** Verifies that the internal file signature matches the declared MIME type and extension (e.g., verifying `%PDF-` for PDFs, `PK\x03\x04` for DOCX/XLSX), rejecting spoofed extensions.
2. **Structural Integrity:** Verifies that the document parser can read the file structure without throwing EOF or corruption errors.
3. **Malware & Macro Inspection:** Evaluates the file against malware detection rules (abstracted behind an `IVirusScanner` interface).
- **Hard Rule:** If a file fails technical validation, it is marked `Quarantined`. It is **never served to human users** and **never forwarded to the Python AI service**.

### Stage 3: Audit Requirement Association (Many-to-Many Mapping)
Once technically verified, the evidence version is linked to one or more audit requirements via the `evidence_requirement_mappings` table:

```mermaid
erDiagram
    AUDIT_REQUIREMENT ||--o{ EVIDENCE_REQUIREMENT_MAPPING : "fulfills"
    EVIDENCE_VERSION ||--o{ EVIDENCE_REQUIREMENT_MAPPING : "referenced_in"
    EVIDENCE_DOCUMENT ||--o{ EVIDENCE_VERSION : "has_versions"

    EVIDENCE_DOCUMENT {
        uuid id PK
        uuid organizational_unit_id FK
        string title
        string document_code
        datetime created_at
    }

    EVIDENCE_VERSION {
        uuid id PK
        uuid evidence_document_id FK
        int version_number
        string sha256_hash
        string storage_path
        int64 file_size_bytes
        string mime_type
        uuid uploaded_by_user_id FK
        datetime uploaded_at_utc
        string revision_reason
        string technical_validation_status
    }

    EVIDENCE_REQUIREMENT_MAPPING {
        uuid id PK
        uuid audit_id FK
        uuid audit_requirement_id FK
        uuid evidence_version_id FK
        string sufficiency_status
        uuid reviewed_by_user_id FK
        datetime reviewed_at_utc
        string auditor_notes
    }
```

### Stage 4: AI Pre-Processing & Semantic Extraction
- For `PassedValidation` documents, the C# background dispatcher creates an AI job ticket and sends it to the local Python AI service.
- The Python service extracts text (using pdfplumber/pytesseract/python-docx), identifies institutional headers, and generates semantic embeddings.
- It compares the text against the linked ISO clause requirements and returns a structured JSON recommendation:
  - Identified clause matches with page/paragraph citations.
  - Missing mandatory requirements (e.g., missing Dean signature, missing date, missing revision table).
  - Confidence rating and model limitations.
- The result is stored as an advisory snapshot in `ai_assessment_results`.

### Stage 5: Human Auditor Review & Sufficiency Assessment
- The assigned Internal Auditor reviews the evidence file through the secure streaming viewer.
- The auditor views the document alongside the advisory AI notes.
- The auditor sets the formal **Evidence Sufficiency Status**:
  - `Sufficient`: Evidence fully satisfies the clause criteria.
  - `PartiallySufficient`: Evidence demonstrates compliance in part, but minor clarifications are needed.
  - `Insufficient`: Evidence does not satisfy the requirement; non-conformance logged.
  - `NotApplicable`: Clause formally excluded from unit scope with justification.
- **Rule:** The human review decision is distinct from final audit compliance; an audit with several `Sufficient` items may still have overall non-conformances.

### Stage 6: Controlled Access & Secure Streaming
- **No Direct Static URL Access:** Files are never exposed via a public web server folder or direct static link.
- **Authorized Streaming Endpoint:** File downloads must route through:
  `GET /api/v1/evidence/{documentId}/versions/{versionNumber}/download`
- The endpoint:
  1. Validates the caller's JWT/session token.
  2. Verifies that the caller has access to the associated organizational unit or assigned audit.
  3. Verifies that the file is in `PassedValidation` status (or allows Quality Manager override for quarantined forensics).
  4. Streams the binary payload with security headers: `Content-Disposition: attachment; filename="..."`, `X-Content-Type-Options: nosniff`.

---

## 4. Evidence Versioning & Replacement Rules

When an updated document is uploaded for an existing requirement:
1. The system creates a new `EvidenceVersion` record with `version_number = previous_version + 1`.
2. The previous version record remains **fully intact, linked, and queryable**.
3. All prior auditor review comments and sufficiency determinations associated with older versions remain historical artifacts in the audit trail.
4. When auditors view the requirement, the UI displays the **latest approved version by default**, with an explicit, accessible version selector to inspect historical versions and diffs.
5. The `revision_reason` field is mandatory for any version $N > 1$.

