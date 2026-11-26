# ZU-ISO-System V2 Planning Pack

This directory contains the V2 planning baseline. These documents define project-owned application work and explicitly separate it from university-owned infrastructure and integrations.

**Repository:** `mohammad2004-ai/ISO-Project`  
**Planning branch:** `v2/planning`  
**V1 baseline:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`

## Documents

| Document | Purpose |
|---|---|
| [V2 Master Specification](V2_MASTER_SPECIFICATION.md) | Final application release intent, approved direction, project scope, and responsibility boundary |
| [V1 Deferred Backlog](V1_DEFERRED_BACKLOG.md) | Project-owned V1 deferrals separated from university-owned responsibilities |
| [V2 Architecture Decision Register](V2_ARCHITECTURE_DECISION_REGISTER.md) | Confirmed decisions, recommendations, and university-owned services |
| [Entity-Specific Experience Architecture](V2_ENTITY_SPECIFIC_EXPERIENCE_ARCHITECTURE.md) | Distinct experience, questions, evidence, and workflows per supported entity |
| [University Catalogue Source Register](V2_CATALOGUE_SOURCE_REGISTER.md) | Selected 10-page source, SHA-256, common/entity checklist inventory, counts and source caveats |
| [Structured Catalogue Data](source-data/zu_university_internal_audit_catalogue_iso21001_2025.json) | Machine-readable transcription of the selected guide; validated counts; pending source-to-data review before runtime import |
| [University Catalogue Import Plan](V2_ISO21001_CATALOGUE_IMPORT_PLAN.md) | Authorized import process, source requirements, traceability and validation |
| [Implementation Roadmap](V2_IMPLEMENTATION_ROADMAP.md) | Project delivery phases and entry/exit criteria |
| [Application Acceptance & Handover Gates](V2_PRODUCTION_ACCEPTANCE_GATES.md) | Application testing and release handover acceptance; university post-handover work is separate |
| [Responsibility Boundaries](V2_RESPONSIBILITY_BOUNDARIES.md) | Clear split between project-team and university-owned work |

## Confirmed boundaries

1. The selected University Internal Audit Instructions PDF is the V2 source for institutional questions/evidence. It is distinct from the full normative ISO clause/requirement text.
2. Each supported non-college entity gets its own designed experience.
3. College/faculty UI remains deferred pending the project owner's university consultation.
4. Project does not implement university IAM/SSO, university security-scanner integration, live university server deployment, or PostgreSQL 18 conversion.
5. University owns production database platform adaptation, production hosting, external services, and live operational verification.
6. The project team tests the complete application and release package in isolated development/test and production-equivalent environments before handover.
7. No synthetic identities, fake institutional approvals, invented catalogue items, or fabricated scan results enter production.
