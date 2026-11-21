# UAT Area A — Quality Manager End-to-End Workflow Validation

**Primary Role Under Test:** `ROLE_QUALITY_MANAGER` (`41082`)
**Pilot Unit Scope:** `HEALTH_CENTER` (`66666666-6666-6666-6666-666666666666`)
**Verification Sources:** Playwright E2E specs [`01`](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/01-auth-and-governance.spec.ts), [`02`](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/02-standards-and-scope.spec.ts), [`03`](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/03-health-center-full-workflow-and-scanner.spec.ts), [`06`](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/06-official-checklist-and-report-alignment.spec.ts), [`08`](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/08-urgent-review-workflow.spec.ts), [`09`](file:///c:/Users/moham/Desktop/ISO%20Frontend/e2e/tests/09-ai-multi-agent-e2e.spec.ts); `.NET` suite (`623/623`); Vitest (`81/81`).

---

## A1. Access & Landing Experience

1. **Invalid Credentials Rejection:** Submitting unrecognized employee number `99999` with an invalid password returns HTTP `401`, keeps the login form active, and renders an explicit Arabic/English authentication error banner (`01-auth-and-governance.spec.ts:53-64`).
2. **QM Session Persistence & Sign Out:** Quality Manager (`41082`) signs in via `#employeeNumber` and `#password`, sees operational tabs (`Dashboard`, `Audits`, `HC Submissions`, `Standards`, `Policies`, `Health Center Submission Officer`, `Quality Officers`, `Units`) and role badge `مدير الجودة / Quality Manager`, retains authenticated state across `page.reload()`, and clears session cleanly via `Sign Out` (`01-auth-and-governance.spec.ts:66-79`).
3. **Non-QM Operational Exclusion:** Lead Auditor (`42015`) and IT Quality Officer (`43108`) receive `[data-testid="non-operational-landing"]` with zero audit scheduling, submission-officer, or quality-officer tabs in UI, and receive HTTP `403` on `/api/v1/dashboard/metrics`, `/api/v1/audits`, `POST /api/v1/audits`, `POST /api/v1/policies`, `/api/v1/quality-officers/candidates`, `POST /api/v1/quality-officers/appoint`, and `POST /api/v1/quality-officers/remove` (`01-auth-and-governance.spec.ts:81-158`, `08-urgent-review-workflow.spec.ts:128-146`).
4. **Restored QO Lifecycle Administration & Non-Pilot Unit Read-Only Protection:**
   - Quality Officer lifecycle administration (`مسؤولو الجودة والتكليف` / `Quality Officers`, [`QualityOfficerSection.tsx`](file:///c:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/officers/QualityOfficerSection.tsx)) is restored exclusively for `ROLE_QUALITY_MANAGER` as a dedicated tab (`data-testid="nav-quality-officers-tab"`), strictly separate from `HealthCenterRepSection`. QM appoints, replaces (`Superceded` + single `Active`), revokes (`Terminated` -> `Unassigned`), and inspects preserved appointment history across reload and genuine backend restart (`01-auth-and-governance.spec.ts:160-317`, `05-restart-persistence.spec.ts:121-132`), while obsolete `/lead-auditor` remains retired (`400 LEAD_AUDITOR_ASSIGNMENT_RETIRED`).
   - Selecting `FAC_IT` or `PRESIDENCY` displays V1 read-only governance notices in `ScheduleAuditModal`, and direct API writes to non-pilot units fail with HTTP `403`/`400`/`422` (`01-auth-and-governance.spec.ts:319-370`).
5. **QM Urgent Review Targeting (`08-urgent-review-workflow.spec.ts:68-126`):** Dashboard Urgent Review lists `HEALTH_CENTER` audits in `QualityReview` (`T-07`) and `ReadyForClosure` (`T-10`), excludes non-pilot `FAC_IT` urgent items, disables the clicked button with loading text during slow network responses to prevent duplicate requests, and clears stale state cleanly when switching urgent targets.

---

## A2. Audit Initiation & Scope

1. **Standards Catalog Honesty (`02-standards-and-scope.spec.ts:30-81`):**
   - `ISO_21001_2025` accurately shows `0` requirements without fabricating clauses and blocks ratification at both UI and API (`400`/`409`/`422`).
   - `ISO_9001_2015` rejects placeholder decree string `PENDING` (`400`).
2. **Audit Scheduling & Readiness Promotion:** Scheduling an audit for `HEALTH_CENTER` on ratified `E2E_SYNTH_2026` creates the record in `audits.json` (`201 Created`) without duplicating records on refresh; `PromoteAuditModal` promotes `Draft -> Ready` with mandatory transition rationale (`02-standards-and-scope.spec.ts:83-144`, `09-ai-multi-agent-e2e.spec.ts:76-110`).
3. **Scope Classification & Immutable SHA-256 Freeze (`02-standards-and-scope.spec.ts:146-202`):**
   - Attempting `Ratify & Freeze` before classifying all requirements (`NotClassified`) is disabled in UI and rejected by `POST /api/v1/audits/{id}/scope/ratify` (`400`/`422`).
   - Classifying `SYNTH-REQ-01` as `Applicable` and `SYNTH-REQ-02` as `NotApplicable` with justification enables `Ratify & Freeze`, writing a 64-character hex SHA-256 `audit_scope_snapshots` record containing every requirement code.

---

## A3. Requirements & Evidence Collection

1. **Transition to Evidence Collection (`T-02`):** `StartEvidenceCollectionModal` transitions `Ready -> EvidenceCollection` cleanly under QM-exclusive V1 governance without requiring a Lead Auditor (`03-health-center-full-workflow-and-scanner.spec.ts`, `09-ai-multi-agent-e2e.spec.ts:141-147`).
2. **File Type & Double-Extension Guards:** Attempting to upload dangerous double extension `.pdf.exe` is rejected cleanly in `EvidenceWorkspaceModal` (`03-health-center-full-workflow-and-scanner.spec.ts`). Allowed extensions are validated by `FileValidator` (`.pdf`, `.docx`, `.xlsx`, `.png`, `.jpg`, `.jpeg`) with magic-byte checks.
3. **Physical Storage, Metadata, Versioning & Security Scan Gate:**
   - Defining an evidence document and uploading PDF v1 and DOCX/v2 stores physical bytes as opaque `{versionId}.bin` files on disk (`storagePath` ending in `.bin`) with authoritative `sha256Hash` (`09-ai-multi-agent-e2e.spec.ts:154-195`).
   - Original sanitized filename (`hc-ai-evidence-*.pdf`), version number (`v1`, `v2`), and mapping to `SYNTH-REQ-01` render in UI and persist across browser reload.
   - `PendingScan` blocks sufficiency evaluation, `T-03` transition, and CAP verification until an authoritative scanner result marks the version `Passed`; direct spoof attempts by human QM accounts receive `403` (`03-health-center-full-workflow-and-scanner.spec.ts`).
4. **Policy & Submission Integration:** QM can create versioned unit policies (`v1.0`, `v2.0`), upload policy PDFs, link requirements and active audits before closure, and promote `Passed` Health Center submissions into official audit evidence (`03-health-center-full-workflow-and-scanner.spec.ts:432-490`, `07-health-center-submission-workflow.spec.ts:327-334`).

---

## A4. Evidence Review & Traceability

1. **Sufficiency Evaluation & Download Integrity (`03-health-center-full-workflow-and-scanner.spec.ts:265-289`):** QM evaluates `Passed`-scanned evidence mapping as `Sufficient` in `EvidenceWorkspaceModal`; authenticated download `GET /api/v1/evidence/versions/{v1Id}/download` streams exact `%PDF-` bytes (`200 OK`).
2. **Extraction Provenance & Non-Extractable Format Handling:**
   - Extractable `.pdf` and `.docx` uploads resolve from `.bin` via [`EvidenceVersionMetadataResolver`](file:///c:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/Validation/EvidenceVersionMetadataResolver.cs) and transmit via `Base64File` with SHA-256 verification and grounded locators (`09-ai-multi-agent-e2e.spec.ts:275-293, 437-457`).
   - Non-extractable accepted formats such as `.jpg` (`hc-photo-evidence-*.jpg`) transmit strictly as `MetadataOnly`, trigger an explicit extraction warning in UI (`تنبيهات استخراج الأدلة` naming `.jpg`), and produce zero fabricated citations (`09-ai-multi-agent-e2e.spec.ts:465-525`).
   - Corrupted/empty or mismatched-hash files fail closed with `METADATA_SHA256_MISMATCH` or extraction warnings rather than being presented as successful extractions (`PhysicalEvidenceAiIngestionTests.cs`).

---

## A5. Audit Review, CAP, Official Checklist, Report & Closure

1. **Assessment & 5-Step Sequential CAP Ledger (`03-health-center-full-workflow-and-scanner.spec.ts:293-406`):**
   - `T-03` advances `EvidenceCollection -> Assessment`.
   - QM logs `MinorNonConformance`, confirms illegal direct skip `Open -> ActionVerifiedAndClosed` fails (`400`/`409`/`422`), confirms unscanned `v2` is rejected on `VerificationEvidenceSubmitted`, executes sequential steps `#1 ActionAssigned -> #2 ActionPlanSubmitted -> #3 ActionPlanApproved -> #4 VerificationEvidenceSubmitted -> #5 ActionVerifiedAndClosed`, and rebuilds projection to `Closed`.
2. **Official 13-Domain / 31-Question Checklist & DEV-09 Authorization Gate (`06-official-checklist-and-report-alignment.spec.ts:79-137`):**
   - All `13` domains (`A01`–`A09` Shared + `H01`–`H04` `HEALTH_CENTER`) and `31` questions load cleanly; historical baseline accordion displays `TOP-0365` and `TOP-0563` read-only.
   - `TOP-0365` and un-attested codes without DEV-09 provenance are rejected; full provenance with `qmAttestationConfirmed=true` updates the gate to `AuthorizedByReference` (`QmAttestedWithSupportingDocument`).
   - Question `A01-Q01` saves assessment (`1 / 31` progress persisted).
3. **Official 10-Section Report, Finalization & Exports (`03-health-center-full-workflow-and-scanner.spec.ts:517-604`, `06-official-checklist-and-report-alignment.spec.ts:138-176`):**
   - Section 5 strictly excludes `Observation` findings (`0` NCs), Section 7 supports standalone recommendations, 5-tier rating (`مقبول`) previews and finalizes with `Finalized SHA-256`, and live `PDF` (`%PDF-`) and `DOCX` (`PK`) exports download cleanly.
4. **Closure (`T-10`) & Post-Closure Immutability:** `T-04 -> T-07 -> T-10` transitions audit to `Closed` (`Compliant` rating + summary); post-closure, Official Report finalization actions are removed, AI analysis and draft decision controls are locked read-only (`09-ai-multi-agent-e2e.spec.ts:640-651`), and AI cannot autonomously alter audit state (`audits.json` remains in pre-analysis status throughout AI runs).
