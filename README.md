# Zarqa University ISO Management System (ZU-ISO-System)

**Institutional Quality Management & Audit Automation System — Zarqa University**  
Built for ISO 21001 / ISO 9001 compliance governance, evidence management, audit cycles, and quality operations.

---

## 1. System Overview & V1 Operational Scope

ZU-ISO-System provides an institutional governance and quality assurance platform for Zarqa University.

### Authoritative V1 Scope
- **Primary Operational Actor**: University-Level Quality Manager (`ROLE_QUALITY_MANAGER`).
- **First Operational Pilot Unit**: Zarqa University Health Center (`HEALTH_CENTER`).
- **Core Operational Capabilities**:
  1. Health Center quality operations management and monitoring.
  2. Audit cycle management, scheduling, and lifecycle state transitions.
  3. Evidence repository management (uploading, versioning, SHA-256 fingerprinting, requirement mapping).
  4. ISO 21001 requirements monitoring and compliance tracking.
  5. Receiving and reviewing internal audit reports.
  6. Nonconformities, CARs, and corrective actions tracking.
  7. Quality policies, document control, and institutional records management.

---

## 2. Architecture & Tech Stack

| Layer | Technology | Key Components |
|---|---|---|
| **Backend API** | .NET 10 (C# 13) | ASP.NET Core Web API, Entity Framework Core 10, Npgsql |
| **Frontend** | React 19, TypeScript 5.7+ | Vite 8, Tailwind CSS 4, Lucide Icons |
| **Database** | PostgreSQL 18+ | Strict relational constraints, audit trail, pgcrypto |
| **Security** | JWT (HMAC-SHA256, 256-bit min) | PBKDF2 password hashing, lexical SQL scanner, anti-tamper evidence store |

---

## 3. Directory Layout

```text
ZU-ISO-System/
├── backend/
│   ├── ZU.IsoSystem.Api/             # ASP.NET Core .NET 10 Web API
│   │   ├── Controllers/             # RESTful API Controllers
│   │   ├── Data/                    # DbContext & EF Core mappings
│   │   ├── Infrastructure/          # Database hardening & lexical scanners
│   │   ├── Models/                  # Entities, DTOs, Configuration
│   │   └── Services/                # Application & Domain Services
│   └── ZU.IsoSystem.Api.Tests/       # xUnit integration & unit test suite
├── database/
│   ├── backups/                     # Preserved PostgreSQL database dumps (.dump)
│   ├── migrations/                  # Approved production migrations and rollbacks
│   └── scripts/                     # Adversarial verification test suites
├── docs/
│   ├── analysis/                    # Manual analysis & regulatory cross-references
│   ├── architecture/                # System architecture, ADRs, and workflows
│   ├── frontend-design/             # UI specifications, design guidelines, mockups
│   ├── hardening/                   # Hardening reports and provenance audits
│   ├── historical-reports/          # Preserved historical milestone reports (Stages 1–6)
│   └── reference/                   # University audit manual PDF & regulatory materials
├── frontend/
│   ├── public/                      # Static assets & SVG icons (favicon.svg)
│   └── src/
│       ├── components/              # React components (audits, auth, evidence, modals)
│       ├── services/                # Axios/Fetch API client layer
│       ├── types/                   # TypeScript domain contracts
│       ├── App.tsx                  # Main Quality Manager workspace
│       └── main.tsx                 # Application entry point
├── scratch/                         # Scratch utilities and test scripts
├── scripts/                         # Database bootstrap & setup scripts
└── .gitignore                       # Repository-level ignore definitions
```

---

## 4. Running the Application

### Backend Prerequisites & Configuration
- **Prerequisites**: .NET 10 SDK, PostgreSQL 14+ (or Docker).
- **Configuration**:
  Set the following environment variables (or configure via User Secrets):
  ```bash
  export ISO_DATABASE_CONNECTION_STRING="Host=localhost;Port=5432;Database=zu_iso_db;Username=zu_iso_user;Password=YOUR_SECURE_PASSWORD;Ssl Mode=Prefer;"
  export JWT_SECRET_KEY="YOUR_MINIMUM_32_CHAR_SECURE_JWT_SECRET_KEY_HERE"
  ```
- **Run the API**:
  ```bash
  dotnet run --project backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj
  ```

### Frontend Prerequisites & Run
- **Prerequisites**: Node.js 20+, npm 10+.
- **Install & Run**:
  ```bash
  cd frontend
  npm install
  npm run dev
  ```
  The application will be available at `http://localhost:5173`.

---

## 5. Automated Validation & Testing

### Frontend Tests & Quality Checks
```bash
cd frontend
npm run lint      # Runs oxlint static analysis (0 errors)
npm test          # Runs vitest test suite (46 passed tests)
npm run build     # Compiles production TypeScript build
```

### Backend Tests
```bash
# Unit & Hardening Tests (Lexical Scanner, Hardening Runner, JWT Configuration)
dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --filter "FullyQualifiedName~SqlPayloadLexicalScanner|FullyQualifiedName~DatabaseHardeningRunner|FullyQualifiedName~JwtConfiguration"
```

---

## 6. Forensic Reports

Comprehensive cleanup deliverables generated during repository forensics:
- [`FORENSIC_FILE_INVENTORY.md`](file:///c:/Users/moham/Desktop/ISO%20Frontend/FORENSIC_FILE_INVENTORY.md)
- [`UNUSED_FILES_AND_DEPENDENCY_REPORT.md`](file:///c:/Users/moham/Desktop/ISO%20Frontend/UNUSED_FILES_AND_DEPENDENCY_REPORT.md)
- [`SECURITY_CLEANUP_REPORT.md`](file:///c:/Users/moham/Desktop/ISO%20Frontend/SECURITY_CLEANUP_REPORT.md)
- [`V1_SCOPE_ALIGNMENT_REPORT.md`](file:///c:/Users/moham/Desktop/ISO%20Frontend/V1_SCOPE_ALIGNMENT_REPORT.md)
- [`CLEANUP_CHANGELOG.md`](file:///c:/Users/moham/Desktop/ISO%20Frontend/CLEANUP_CHANGELOG.md)
- [`FINAL_CLEANUP_ACCEPTANCE_REPORT.md`](file:///c:/Users/moham/Desktop/ISO%20Frontend/FINAL_CLEANUP_ACCEPTANCE_REPORT.md)
