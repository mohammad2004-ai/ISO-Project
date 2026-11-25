# V2 Responsibility Boundaries — Project vs. Zarqa University

- **Status:** Project-owner-confirmed boundary.
- **Planning branch:** `v2/planning`
- **V1 baseline:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Prepared:** 2026-11-22

## 1. Purpose

This document prevents university infrastructure responsibilities from being treated as unfinished application-development work. The project team completes and tests the application; the university owns its institutional services and production environment.

## 2. Responsibility matrix

| Area | Project team | University |
|---|---|---|
| Product requirements and application workflows | Owns | Reviews/approves institutional policy |
| Entity-specific UX, questions, and evidence catalogue integration | Owns for approved entities and sources | Provides/approves official source material |
| ISO 21001:2025 catalogue ingestion | Owns after receiving approved readable source | Supplies authoritative approved source and approval record |
| Application role/scope enforcement | Owns | Approves institutional operating model |
| University IAM/SSO | Not implemented/operated by project | Owns service, configuration, and environment integration |
| University security-scanning service | Not implemented/operated by project | Owns scanner and its environment integration |
| Application file-security semantics | Owns secure validation and fail-closed behavior in application | Supplies the service result/contract in its environment |
| PostgreSQL 18 conversion | Explicitly excluded | Owns production DB platform and any platform migration/adaptation |
| Application storage behavior in project tests | Owns tests against current project runtime | Not applicable |
| Production database operations, backup, DR | Not owned by project | Owns |
| Project-controlled build/test/release verification | Owns | May review evidence |
| University live server provisioning and deployment | Not owned by project | Owns |
| University live production smoke tests and go-live | Not owned by project | Owns |
| 30 synthetic test identities | Owns isolated test fixtures only | Supplies real production identities through university processes |
| Optional local AI multi-agent subsystem (`ai-service` + Ollama) | Owns advisory-only LangGraph/FastAPI integration, provenance/critic verification, and degraded-mode resilience | Owns production GPU/CPU host provisioning and optional AI activation (`AiServiceSettings.Enabled: false` by default) |

## 3. Security boundaries that remain mandatory

External ownership does not justify weakening application security:
- Missing or untrusted scanner status must never be converted to a successful scan.
- The application must not fabricate an IAM identity or silently trust client-supplied roles.
- No synthetic people or fake business records are seeded into production.
- No project code may change production data or production database configuration.
- The project must document external service assumptions and fail safely when they are unavailable.

## 4. What "tested before handover" means

The project team must test the application and its exact release package in controlled environments:
- Full workflows and role/scope boundaries.
- Catalogue import and entity-specific UX.
- Evidence validation, versioning, integrity, and fail-closed scan states.
- Tests using contract stubs for university-managed services, clearly labelled as stubs.
- Production-like application configuration, startup/readiness behavior, performance, restart/recovery, and regression.

A contract stub is not a live university integration. A production-equivalent test is not a live university deployment.

## 5. University handover checklist

The handover package must explicitly identify:
1. IAM/SSO service configuration and validation.
2. Security-scanner service configuration and validation.
3. Production database platform choice, adaptation/migration, backup and recovery.
4. Production host provisioning, deployment, DNS/TLS/proxy/firewall/secrets.
5. Monitoring, incident response, and operational ownership.
6. Live production smoke tests and formal go-live approval.

## 6. Scope-change control

Any transfer of an item from university ownership to project implementation requires an explicit new decision from the project owner and a corresponding update to the V2 scope/backlog before work begins.
