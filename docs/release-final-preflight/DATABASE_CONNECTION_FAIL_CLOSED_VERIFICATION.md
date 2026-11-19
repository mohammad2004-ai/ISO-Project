# Release Final Preflight — Production Database Connection Fail-Closed Verification

**Components Audited & Updated:**
- `backend/ZU.IsoSystem.Api/Program.cs` (L27–33, L161–208)
- `backend/ZU.IsoSystem.Api/appsettings.json` (L9–11 — preserved placeholder `Password=YOUR_DATABASE_PASSWORD;Ssl Mode=Prefer;`)
- `backend/ZU.IsoSystem.Api/appsettings.Production.json` (zero embedded DB password)
- `backend/ZU.IsoSystem.Api.Tests/Dev101ProductionHardeningTests.cs` (`ProductionEnvironment_FailsClosedOnMissingOrPlaceholderOrPreferSslDatabaseConnection`)

---

## 1. Vulnerability Discovered Before Fix

Inspecting `Program.cs` prior to this preflight showed:
- If `ISO_DATABASE_CONNECTION_STRING` was absent in `Production`, `Program.cs` fell silently back to `appsettings.json` (`Host=localhost;Port=5432;Database=zu_iso_db;Username=zu_iso_user;Password=YOUR_DATABASE_PASSWORD;Ssl Mode=Prefer;`) without failing closed.
- No startup validation checked for `YOUR_DATABASE_PASSWORD`, missing `Host`/`Database`/`Username`/`Password`, or insecure `SslMode` (`Disable`, `Allow`, `Prefer`) in non-`Development` environments.

---

## 2. Fail-Closed Safeguard Implemented in `Program.cs`

When `!builder.Environment.IsDevelopment()`, `Program.cs` validates the resolved `IsoDatabase` connection string **before `builder.Build()`**:
1. Treats whitespace-only `ISO_DATABASE_CONNECTION_STRING` as unset (falls back cleanly to `ConnectionStrings:IsoDatabase`, which in unconfigured environments still carries `YOUR_DATABASE_PASSWORD`).
2. Throws `InvalidOperationException` if empty/whitespace or syntactically invalid per `NpgsqlConnectionStringBuilder`.
3. Throws `InvalidOperationException` if `YOUR_DATABASE_PASSWORD` is present anywhere in the connection string, or if `Host`, `Database`, `Username`, or `Password` is empty.
4. Throws `InvalidOperationException` unless `NpgsqlConnectionStringBuilder.SslMode` is strictly `SslMode.Require`, `SslMode.VerifyCA`, or `SslMode.VerifyFull` (explicitly blocking `Disable`, `Allow`, and `Prefer`).
5. **Preserves `Development` behavior cleanly:** Development startups (`dotnet run`, Vite dev workflow, `TestWebApplicationFactory`) continue accepting local loopback `Ssl Mode=Disable`/`Prefer` without error.

*(Validation runs after JWT/CORS startup guards so existing negative JWT tests continue raising their exact JWT fatal configuration errors first; positive `Production` unit tests in `JwtConfigurationTests`, `EvidenceOptionBAndScannerTests`, and `Dev101ProductionHardeningTests` were updated cleanly to supply offline `Ssl Mode=Require` test connection strings rather than weakening `Program.cs`.)*

---

## 3. Verification Matrix Across All 5 Required Startup Cases

Verified via `WebApplicationFactory<Program>` in `Dev101ProductionHardeningTests.ProductionEnvironment_FailsClosedOnMissingOrPlaceholderOrPreferSslDatabaseConnection` (all offline — zero live database contacted):

| Test Case | Configuration Applied in `Production` | Observed Behavior | Status |
|---|---|---|---|
| **1. `ISO_DATABASE_CONNECTION_STRING` missing** | Env var `null`, base `appsettings.json` active (`Password=YOUR_DATABASE_PASSWORD;Ssl Mode=Prefer;`) | Throws `InvalidOperationException` (`FATAL CONFIGURATION ERROR` / placeholder password) prior to Kestrel start | **PASS (Fail-Closed)** |
| **2. Placeholder password present** | `ISO_DATABASE_CONNECTION_STRING="...Password=YOUR_DATABASE_PASSWORD;Ssl Mode=Require;"` | Throws `InvalidOperationException` (`still contains the placeholder password`) | **PASS (Fail-Closed)** |
| **3. Non-TLS / downgradeable `Ssl Mode=Prefer`** | Real test password + `Ssl Mode=Prefer;` | Throws `InvalidOperationException` (`must require SSL/TLS ... Rejected SslMode: 'Prefer'`) | **PASS (Fail-Closed)** |
| **4. Production `Ssl Mode=Require`** | Real test password + `Ssl Mode=Require;` | Application starts cleanly and accepts HTTPS client requests | **PASS** |
| **5. Production `Ssl Mode=VerifyFull`** | Real test password + `Ssl Mode=VerifyFull;` | Application starts cleanly and accepts HTTPS client requests | **PASS** |

