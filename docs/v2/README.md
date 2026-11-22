# ZU-ISO-System V2 Planning Pack

This directory contains the V2 planning baseline. Documents here are planning artefacts, not authorization to change production configuration, databases, or operational behavior.

**Repository:** `mohammad2004-ai/ISO-Project`  
**Planning branch:** `v2/planning`  
**V1 baseline:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`

## Documents

| Document | Purpose |
|---|---|
| [V2 Master Specification](V2_MASTER_SPECIFICATION.md) | Final-release intent, confirmed decisions, scope, constraints and quality principles |
| [V1 Deferred Backlog](V1_DEFERRED_BACKLOG.md) | Repository-backed register of V1 deferrals, external dependencies and known capability gaps |
| [V2 Architecture Decision Register](V2_ARCHITECTURE_DECISION_REGISTER.md) | Decisions, recommendations, unresolved questions and university inputs |
| [Entity-Specific Experience Architecture](V2_ENTITY_SPECIFIC_EXPERIENCE_ARCHITECTURE.md) | How each supported entity gets a distinct experience, questions, evidence and workflow |
| [Implementation Roadmap](V2_IMPLEMENTATION_ROADMAP.md) | Phased plan, entry/exit criteria, dependencies and handover |
| [Production Acceptance Gates](V2_PRODUCTION_ACCEPTANCE_GATES.md) | Mandatory production readiness, actual host verification, security, resilience and handover checks |

## Planning rules

1. Keep the V1 baseline intact; all V2 planning and implementation work starts from a dedicated V2 branch.
2. No production database/configuration changes during development.
3. No synthetic data, invented university content, or fake integration outcomes in production.
4. College/faculty interface design remains deferred pending university consultation.
5. Entity-specific UX is mandatory; sharing components does not justify cloning or renaming another entity's UI.
6. Production handover requires actual production verification, not only local or production-equivalent testing.
7. Every recommendation remains pending until formally approved and supported by evidence.
