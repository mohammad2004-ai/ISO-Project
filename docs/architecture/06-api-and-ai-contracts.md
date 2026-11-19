# ZU-ISO-System — API Boundaries & AI Integration Contracts

> **Document ID:** `ARCH-DOC-06`  
> **Status:** Draft Proposal for Phase 1 Review  
> **Date:** October 29, 2026  
> **Target System:** Zarqa University ISO Audit & Evidence Management System (ZU-ISO-System)  
> **Skill Authorities:** `openapi-engineering`, `fastapi-pro`, `idempotency`, `dotnet-backend-patterns`

---

## 1. API Architecture & Versioning Strategy

All public and internal HTTP interfaces in the ZU-ISO-System follow strict RESTful conventions under the versioned prefix `/api/v1/`.

### Standards & Conventions:
- **Protocol:** HTTPS (TLS 1.3 enforced in production).
- **Format:** `application/json; charset=utf-8` for all requests and responses (except multipart file streams).
- **Header Standards:**
  - `X-Correlation-ID`: Client-provided or gateway-generated GUID for distributed request tracing.
  - `X-Contract-Version`: Explicit schema contract version (e.g., `1.0`).
  - `Idempotency-Key`: Mandatory UUID for non-idempotent mutating `POST` actions.
- **Error Standard:** RFC 7807 (`application/problem+json`) with standard fields: `type`, `title`, `status`, `detail`, `instance`, `traceId`, and domain-specific `errors` collection.

---

## 2. Core REST API Module Boundaries

```mermaid
flowchart LR
    subgraph Client["Client (React SPA)"]
        SPA["Browser Client"]
    end

    subgraph API["C# ASP.NET Core Web API (/api/v1)"]
        AUTH["/api/v1/auth/*\n(Sessions, Current User, Claims)"]
        ORG["/api/v1/organization/*\n(Units, Quality Officers Appoint/Replace)"]
        AUDIT["/api/v1/audits/*\n(Cycles, State Transitions, Scope)"]
        EVIDENCE["/api/v1/evidence/*\n(Upload, Versions, Sufficiency)"]
        STANDARDS["/api/v1/standards/*\n(ISO 9001/21001, Clauses, Criteria)"]
        FINDINGS["/api/v1/findings/*\n(CARs, Non-Conformances, Replies)"]
        AI_GATEWAY["/api/v1/ai-analysis/*\n(Job Dispatch, Advisory Results)"]
    end

    SPA <--> AUTH
    SPA <--> ORG
    SPA <--> AUDIT
    SPA <--> EVIDENCE
    SPA <--> STANDARDS
    SPA <--> FINDINGS
    SPA <--> AI_GATEWAY
```

### High-Level Endpoint Inventory

| Module | HTTP Method & Route Pattern | Purpose & Security Scope |
| :--- | :--- | :--- |
| **Auth** | `POST /api/v1/auth/login` | Authenticate credentials; establish secure session/token. |
| **Auth** | `GET /api/v1/auth/me` | Fetch active profile, institutional role, and scoped OUs. |
| **Organization** | `GET /api/v1/organization/units` | List university organizational hierarchy (Colleges, Deanships). |
| **Organization** | `POST /api/v1/organization/units/{id}/officers` | **Exclusive Quality Manager:** Appoint or replace Quality Officer. |
| **Organization** | `GET /api/v1/organization/units/{id}/officer-history` | View historical officer appointment log for auditing. |
| **Standards** | `GET /api/v1/standards` | List supported ISO standards (ISO 9001, ISO 21001) & clauses. |
| **Audits** | `POST /api/v1/audits` | Quality Manager creates new audit engagement. |
| **Audits** | `GET /api/v1/audits/{id}` | Retrieve audit details, status, schedule, and assignments. |
| **Audits** | `POST /api/v1/audits/{id}/transitions` | **State Machine Transition:** Execute state change with Idempotency Key. |
| **Audits** | `GET /api/v1/audits/{id}/history` | Retrieve full immutable state transition history. |
| **Evidence** | `POST /api/v1/evidence/upload` | Multipart upload for new document version; triggers SHA-256 & quarantine. |
| **Evidence** | `GET /api/v1/evidence/{docId}/versions` | List all historical versions, uploaders, and validation statuses. |
| **Evidence** | `GET /api/v1/evidence/{docId}/versions/{ver}/download`| Secure streaming of validated evidence file. |
| **Evidence** | `POST /api/v1/evidence/mappings` | Associate an evidence version with an audit clause requirement. |
| **Evidence** | `POST /api/v1/evidence/mappings/{id}/review` | Auditor logs sufficiency evaluation (Sufficient, Insufficient). |
| **Findings** | `POST /api/v1/audits/{id}/findings` | Auditor logs non-conformance finding (CAR). |
| **Findings** | `POST /api/v1/findings/{id}/responses` | Quality Officer submits corrective action plan & revision proof. |
| **AI Gateway** | `POST /api/v1/ai-analysis/jobs` | Trigger async AI document assessment for a validated evidence version. |
| **AI Gateway** | `GET /api/v1/ai-analysis/jobs/{jobId}` | Poll or check status of AI assessment job ticket. |

---

## 3. C# ↔ Python AI Service Integration Contract

The communication between the C# Backend and the local Python FastAPI service is mediated by an explicit, versioned internal REST contract.

### Invariants:
1. **Loopback/Private Network Only:** Python service listens strictly on `127.0.0.1:8008` (or isolated internal Docker network). It has zero direct route to external clients.
2. **Asynchronous Job Ticket Pattern:** NLP extraction and embedding can take 5 to 45 seconds per document. The interaction is asynchronous: C# posts an analysis job ticket, receives `202 Accepted` with a `jobId`, and either polls or listens for internal callback.
3. **Idempotent Job Dispatch:** The `jobId` is derived deterministically from `evidenceVersionId + clauseId + contractVersion` to prevent duplicate processing.
4. **Bounded Retries:** C# implements exponential backoff with jitter (max 3 retries) using Polly (`dotnet-backend-patterns`).
5. **Circuit Breaker:** If the Python worker exhausts GPU/CPU memory or crashes, the circuit breaker opens to prevent queuing cascading failures. C# reports `AI_WORKER_UNAVAILABLE` while core audit workflows continue unaffected.

```mermaid
sequenceDiagram
    autonumber
    participant CSharp as C# Web API (AI Client)
    participant Python as Python AI Service (FastAPI)
    participant Storage as Local Verified Storage

    CSharp->>Python: POST /internal/v1/analyze-evidence<br>Headers: X-Correlation-ID, X-Contract-Version: 1.0<br>Payload: {jobId, fileLocalPath, sha256, targetClauses[]}
    Python-->>CSharp: 202 Accepted {jobId, status: "Queued", estimatedWaitSec: 10}

    Note over Python: Worker thread pulls job from queue
    Python->>Storage: Read file bytes & verify SHA-256
    Python->>Python: Extract Text (OCR/PyPDF)
    Python->>Python: Semantic Embedding & Clause Matching
    Python->>Python: Structure Findings & Flag Missing Mandatory Items

    CSharp->>Python: GET /internal/v1/jobs/{jobId}
    alt Job Still In Progress
        Python-->>CSharp: 200 OK {jobId, status: "Processing", progressPercent: 65}
    else Job Completed
        Python-->>CSharp: 200 OK {jobId, status: "Completed", result: { ...StructuredAnalysis... }}
    end
```

---

## 4. Formal JSON Schemas (Pydantic & C# DTOs)

### 4.1. Analysis Job Request (`POST /internal/v1/analyze-evidence`)

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "title": "EvidenceAnalysisJobRequest",
  "type": "object",
  "required": ["jobId", "evidenceVersionId", "fileStoragePath", "sha256Hash", "targetRequirements"],
  "properties": {
    "jobId": {
      "type": "string",
      "format": "uuid",
      "description": "Unique deterministic job identifier"
    },
    "evidenceVersionId": {
      "type": "string",
      "format": "uuid",
      "description": "Identifier of the verified evidence version"
    },
    "fileStoragePath": {
      "type": "string",
      "description": "Absolute internal filesystem path to the verified file"
    },
    "sha256Hash": {
      "type": "string",
      "pattern": "^[a-fA-F0-9]{64}$",
      "description": "Expected SHA-256 hash to verify prior to parsing"
    },
    "documentLanguage": {
      "type": "string",
      "enum": ["ar", "en", "auto"],
      "default": "auto"
    },
    "targetRequirements": {
      "type": "array",
      "items": {
        "type": "object",
        "required": ["requirementId", "standardCode", "clauseNumber", "clauseTitle", "clauseDescription"],
        "properties": {
          "requirementId": { "type": "string", "format": "uuid" },
          "standardCode": { "type": "string", "example": "ISO 9001:2015" },
          "clauseNumber": { "type": "string", "example": "8.5.1" },
          "clauseTitle": { "type": "string", "example": "Control of production and service provision" },
          "clauseDescription": { "type": "string" },
          "mandatoryKeywords": {
            "type": "array",
            "items": { "type": "string" }
          }
        }
      }
    }
  }
}
```

### 4.2. Analysis Job Response (`GET /internal/v1/jobs/{jobId}`)

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "title": "EvidenceAnalysisJobResponse",
  "type": "object",
  "required": ["jobId", "status", "contractVersion", "completedAtUtc"],
  "properties": {
    "jobId": { "type": "string", "format": "uuid" },
    "status": {
      "type": "string",
      "enum": ["Queued", "Processing", "Completed", "Failed"]
    },
    "contractVersion": { "type": "string", "example": "1.0" },
    "processingTimeSeconds": { "type": "number", "example": 14.2 },
    "completedAtUtc": { "type": "string", "format": "date-time" },
    "documentSummary": {
      "type": "object",
      "properties": {
        "pageCount": { "type": "integer" },
        "wordCount": { "type": "integer" },
        "detectedLanguage": { "type": "string", "enum": ["ar", "en", "mixed"] },
        "documentType": { "type": "string", "example": "CurriculumCommitteeMinutes" },
        "institutionalDateFound": { "type": "string", "nullable": true, "example": "2026-03-15" },
        "authorizedSignaturesDetected": { "type": "boolean", "example": true }
      }
    },
    "requirementEvaluations": {
      "type": "array",
      "items": {
        "type": "object",
        "required": ["requirementId", "clauseNumber", "advisoryMatchScore", "confidence", "advisoryStatus", "findings"],
        "properties": {
          "requirementId": { "type": "string", "format": "uuid" },
          "clauseNumber": { "type": "string", "example": "8.5.1" },
          "advisoryMatchScore": {
            "type": "number",
            "minimum": 0.0,
            "maximum": 1.0,
            "description": "Semantic similarity and keyword alignment score"
          },
          "confidence": {
            "type": "string",
            "enum": ["High", "Medium", "Low", "Uncertain"]
          },
          "advisoryStatus": {
            "type": "string",
            "enum": ["RecommendedSufficient", "RecommendedPartial", "RecommendedInsufficient", "ReviewRequired"],
            "description": "STRICTLY ADVISORY recommendation for the human auditor"
          },
          "matchedExcerpts": {
            "type": "array",
            "items": {
              "type": "object",
              "properties": {
                "pageNumber": { "type": "integer" },
                "textSnippet": { "type": "string" },
                "relevanceScore": { "type": "number" }
              }
            }
          },
          "potentialGaps": {
            "type": "array",
            "items": { "type": "string" },
            "example": ["Document is missing the mandatory annual review date.", "No sign-off by Faculty Dean detected."]
          },
          "modelLimitationsNote": {
            "type": "string",
            "example": "OCR confidence on handwritten Dean signature on page 4 was 62%. Auditor visual verification recommended."
          }
        }
      }
    },
    "disclaimer": {
      "type": "string",
      "default": "This analysis is generated by local machine intelligence for advisory purposes only. It does not constitute formal ISO compliance determination or audit closure. Official approval requires independent human auditor evaluation."
    }
  }
}
```

---

## 5. Error Contract and Fault Tolerance

When an error occurs during API execution, both C# and Python services return standard RFC 7807 responses:

```json
{
  "type": "https://iso.zu.edu.jo/errors/ERR_EVIDENCE_VALIDATION_FAILED",
  "title": "Evidence Technical Validation Error",
  "status": 422,
  "detail": "File header magic-bytes do not match the declared MIME type application/pdf.",
  "instance": "/api/v1/evidence/upload",
  "traceId": "00-847291a92e104192b00-a7d91e84-00",
  "errors": {
    "file": ["Magic byte signature identifies file as application/x-dosexec, not PDF."]
  }
}
```

### Domain Error Codes:
- `ERR_EXCLUSIVE_QM_ONLY`: Attempted Quality Officer appointment/replacement by non-QM role.
- `ERR_STATE_TRANSITION_INVALID`: Requested audit status change violates state machine preconditions.
- `ERR_FILE_QUARANTINED`: Attempted access or AI processing on a quarantined file.
- `ERR_AI_WORKER_TIMEOUT`: Local Python AI service failed to complete analysis within bounded window (60s).
- `ERR_IDEMPOTENCY_CONFLICT`: Concurrent mutation in flight with the same `Idempotency-Key`.

