# ZU-ISO-System

**Institutional Internal Audit & Quality Assurance Management System**

ZU-ISO-System is a university-oriented platform designed to support quality assurance and internal audit operations through dedicated organizational workspaces, controlled audit workflows, evidence management, governance, corrective actions, reporting, and optional AI-assisted review.

> **Current milestone:** `V2.0.0-rc2` — Release Candidate  
> **Release tag:** [v2.0.0-rc2](https://github.com/mohammad2004-ai/ISO-Project/tree/v2.0.0-rc2)

The V2 project-owned development and release-candidate validation scope is complete. This status does **not** mean that the system has been deployed to, or formally accepted for production operation by, the university.

---

## Overview

The V2 architecture is designed around **23 operational entities**:

- 16 colleges.
- 7 administrative and service entities.

Each entity has a dedicated workspace and scoped operational experience. The platform also provides a university-level Quality Manager workspace for centralized oversight.

The interface supports **Arabic (RTL)** and **English (LTR)**.

## Core capabilities

- Institutional workspaces and entity registry.
- Role-based access control and server-side authorization.
- Representative assignment, replacement, revocation, and assignment history.
- Audit planning, execution, lifecycle management, and review.
- Checklist and institutional catalogue management.
- Evidence submission, versioning, integrity tracking, and review.
- Findings, nonconformities, and Corrective Action Plans (CAP).
- Policies, procedures, and controlled quality records.
- Traceable audit events and reporting.
- Optional AI-assisted document and evidence analysis.

## Architecture and technology

| Layer | Technology |
|---|---|
| Frontend | React 19, TypeScript, Vite |
| Backend API | ASP.NET Core, .NET 10, C# |
| AI advisory service | Python, FastAPI, LangGraph |
| Local model runtime | Ollama (optional; model availability is environment-dependent) |
| Persistence in the RC2 project scope | Native JSON-based storage |
| Automated testing | xUnit, Vitest, pytest, Playwright |

The AI service is an **optional advisory component**. Its outputs are intended to support human review; it does not replace authorized human decisions regarding evidence acceptance, audit findings, or audit closure.

## Repository structure

```text
.
├── ai-service/       # Python AI advisory service and agent workflows
├── backend/          # ASP.NET Core API and automated tests
├── database/         # Project-owned database utilities and scripts
├── docs/             # Architecture, governance, verification, and release docs
├── e2e/              # Browser end-to-end tests
├── frontend/         # React and TypeScript application
├── scripts/          # Development and verification scripts
├── .env.example      # Example environment configuration
└── .gitignore        # Build, local, and university-source exclusions
```

Original university-provided source materials (including internal reports, questionnaires, checklists, policies, and working documents) are intentionally excluded from the public repository under the local `/secrete/` path. Project-authored architecture, implementation, and verification documentation remains in `docs/`.

## Local development

### Prerequisites

- .NET 10 SDK.
- Node.js and npm compatible with the frontend toolchain.
- Python 3.11 or later for the optional AI service.
- Ollama and a compatible local model only when exercising local model inference.

### Backend

From the repository root:

```bash
dotnet restore backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj
dotnet run --project backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj
```

### Frontend

```bash
cd frontend
npm ci
npm run dev
```

### AI advisory service (optional)

```bash
cd ai-service
python -m venv .venv
# Activate the virtual environment, then:
pip install -r requirements.txt
python -m src.api
```

Review the root and service-level `.env.example` files and the relevant application settings before running services together. Do not commit local credentials, university source records, uploaded evidence, or runtime data.

## Verification snapshot

The V2 Release Candidate verification record includes:

| Area | Recorded result |
|---|---:|
| Backend automated tests | 775 / 775 passed |
| Frontend Vitest tests | 106 / 106 passed |
| Python AI-service tests | 218 passed; 2 skipped; 2 deselected |
| Representative entity browser sessions | 23 / 23 verified |

Additional validation covered frontend build and linting, authorization and entity isolation, security/dependency checks, performance and concurrency, and backup/restore rehearsal.

**Documented limitation:** live Ollama-dependent AI browser tests were not executed during the final RC validation because the local inference runtime was unavailable. The verification record also documents the remaining environment and operational limitations of the Release Candidate.

Run the relevant suites in your own environment before modifying or deploying the system:

```bash
dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj

cd frontend
npm ci
npm run lint
npm test
npm run build

cd ../ai-service
python -m pytest
```

## Release and scope

- Version: `2.0.0-rc2`
- Status: Release Candidate.
- Main branch contains the V2 promotion and subsequent repository-maintenance commits.
- University-owned infrastructure, production deployment, and institutional go-live are not claimed by this repository.

See the `docs/` directory for architecture decisions, governance baselines, implementation records, verification evidence, and release documentation.

## Repository

[github.com/mohammad2004-ai/ISO-Project](https://github.com/mohammad2004-ai/ISO-Project)

## License

No open-source license is currently declared. All rights not expressly granted remain reserved; obtain permission before redistributing or reusing this project.
