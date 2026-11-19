# JSON Data Model & Collection Specification — ZU-ISO-System

## 1. JSON Envelope Contract (`ZU-ISO-JSON-V1`)

Every collection file under `state/<table>.json` uses a versioned envelope produced by `JsonEntitySerializer.SerializeEnvelopeBytes<T>`:

```json
{
  "schemaVersion": "1.0.0",
  "collectionName": "audits",
  "updatedAtUtc": "2026-11-16T20:33:45.3050848Z",
  "recordCount": 0,
  "recordsSha256": "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
  "records": []
}
```

### Envelope Integrity Rules (`JsonEntitySerializer.ParseAndValidateEnvelope<T>`)
1. `schemaVersion` must exactly equal `JsonStorageOptions.SchemaVersion` (`"1.0.0"`), else `JsonSchemaVersionMismatchException` is thrown.
2. `collectionName` must match the expected collection name (`JsonStorageCorruptionException` on mismatch).
3. `recordCount` must equal `records.Count` (`JsonStorageCorruptionException` on truncation or count drift).
4. Property names inside `records` use deterministic `camelCase`, `WriteIndented = true`, `JavaScriptEncoder.UnsafeRelaxedJsonEscaping`, UTC ISO-8601 `DateTime` serialization, string enum conversion, and automatic stripping of EF Core navigation/collection properties (`StripEntityNavigationsModifier`) to avoid circular object graphs.

---

## 2. Complete 52-Collection Inventory

| # | Collection Name | JSON File | Domain Area |
|---:|---|---|---|
| 1 | `organizational_units` | `state/organizational_units.json` | Identity & Hierarchy |
| 2 | `users` | `state/users.json` | Identity & Auth |
| 3 | `user_role_assignments` | `state/user_role_assignments.json` | Identity & Auth |
| 4 | `quality_officer_appointments` | `state/quality_officer_appointments.json` | Historical QO Ledger |
| 5 | `health_center_rep_assignments` | `state/health_center_rep_assignments.json` | P2B HC Rep Ledger |
| 6 | `iso_standards` | `state/iso_standards.json` | Standards Catalog |
| 7 | `iso_clauses` | `state/iso_clauses.json` | Standards Catalog |
| 8 | `iso_requirements` | `state/iso_requirements.json` | Standards Catalog |
| 9 | `catalog_ratifications` | `state/catalog_ratifications.json` | Standards Ratification |
| 10 | `audit_cycles` | `state/audit_cycles.json` | Audit Cycles |
| 11 | `audits` | `state/audits.json` | Core Audit Lifecycle |
| 12 | `workflow_transitions` | `state/workflow_transitions.json` | Audit Transition Audit Trail |
| 13 | `audit_scope_classifications` | `state/audit_scope_classifications.json` | Scope & Exclusions |
| 14 | `audit_scope_exemptions` | `state/audit_scope_exemptions.json` | Scope & Exclusions |
| 15 | `audit_scope_snapshots` | `state/audit_scope_snapshots.json` | Immutable Scope Snapshots |
| 16 | `evidence_documents` | `state/evidence_documents.json` | Evidence Repository |
| 17 | `evidence_versions` | `state/evidence_versions.json` | Evidence Repository |
| 18 | `evidence_requirement_mappings` | `state/evidence_requirement_mappings.json` | Evidence Mappings |
| 19 | `evidence_security_scan_events` | `state/evidence_security_scan_events.json` | V14.1 Scan Ledger (Append-Only) |
| 20 | `trusted_security_scanner_identities` | `state/trusted_security_scanner_identities.json` | Scanner Registry |
| 21 | `audit_findings` | `state/audit_findings.json` | Findings & Observations |
| 22 | `audit_finding_action_events` | `state/audit_finding_action_events.json` | CAP Event Ledger |
| 23 | `audit_finding_action_projections` | `state/audit_finding_action_projections.json` | CAP Materialized View |
| 24 | `quality_policies` | `state/quality_policies.json` | Policy Management |
| 25 | `quality_policy_versions` | `state/quality_policy_versions.json` | Policy Management |
| 26 | `quality_policy_requirement_links` | `state/quality_policy_requirement_links.json` | Policy Links |
| 27 | `quality_policy_audit_links` | `state/quality_policy_audit_links.json` | Policy Links |
| 28 | `official_audit_reports` | `state/official_audit_reports.json` | Official Reports |
| 29 | `official_audit_report_recommendations` | `state/official_audit_report_recommendations.json` | Report Recommendations |
| 30 | `ai_analysis_runs` | `state/ai_analysis_runs.json` | AI Advisory Analysis |
| 31 | `ai_analysis_run_evidence_versions` | `state/ai_analysis_run_evidence_versions.json` | AI Advisory Analysis |
| 32 | `ai_finding_drafts` | `state/ai_finding_drafts.json` | AI Advisory Drafts |
| 33 | `ai_agent_traces` | `state/ai_agent_traces.json` | AI Advisory Traces |
| 34 | `ai_draft_review_decisions` | `state/ai_draft_review_decisions.json` | AI Human Review |
| 35 | `institutional_checklists` | `state/institutional_checklists.json` | DEV-07 Checklist Catalog |
| 36 | `institutional_audit_domains` | `state/institutional_audit_domains.json` | DEV-07 Checklist Catalog |
| 37 | `institutional_checklist_questions` | `state/institutional_checklist_questions.json` | DEV-07 Checklist Catalog |
| 38 | `institutional_required_evidence_items` | `state/institutional_required_evidence_items.json` | DEV-07 Checklist Catalog |
| 39 | `institutional_question_required_evidence` | `state/institutional_question_required_evidence.json` | DEV-07 Checklist Catalog |
| 40 | `audit_checklist_assessments` | `state/audit_checklist_assessments.json` | Checklist Execution |
| 41 | `audit_checklist_evidence_slot_observations` | `state/audit_checklist_evidence_slot_observations.json` | Checklist Execution |
| 42 | `audit_checklist_evidence_links` | `state/audit_checklist_evidence_links.json` | Checklist Execution |
| 43 | `audit_checklist_finding_links` | `state/audit_checklist_finding_links.json` | Checklist Execution |
| 44 | `institutional_historical_records` | `state/institutional_historical_records.json` | Historical References (`TOP-0365`) |
| 45 | `audit_authorization_gates` | `state/audit_authorization_gates.json` | DEV-08/09 Authorization Gate |
| 46 | `audit_authorization_gate_events` | `state/audit_authorization_gate_events.json` | DEV-09 Gate Ledger (Append-Only) |
| 47 | `institutional_cycle_config` | `state/institutional_cycle_config.json` | Active Cycle Configuration |
| 48 | `unit_submission_requests` | `state/unit_submission_requests.json` | Phase 2B HC Submissions |
| 49 | `unit_submission_revisions` | `state/unit_submission_revisions.json` | Phase 2B Revisions |
| 50 | `unit_submission_attachments` | `state/unit_submission_attachments.json` | Phase 2B Attachments |
| 51 | `unit_submission_attachment_scan_events` | `state/unit_submission_attachment_scan_events.json` | Phase 2B Scan Ledger (Append-Only) |
| 52 | `unit_submission_events` | `state/unit_submission_events.json` | Phase 2B Events Ledger (Append-Only) |
