# TASK V2-05 — Backend Integration & Authorization Report

**Branch:** `v2/planning`

---

## 1. Authorization & Isolation Fixes Applied

1. **`ResourceAuthorizationService.GetCallerContextAsync`:** Populates `ActiveUnitIds` and `PrimaryUnitId` for both `ROLE_HEALTH_CENTER_REP` and `ROLE_UNIT_REPRESENTATIVE`.
2. **`ResourceAuthorizationService.GetAllowedUnitIdsAsync`:** Includes `caller.IsUnitRepresentative` so unit reps resolve their own assigned unit(s) for `GET /api/v1/checklist/entities/{unitCode}/guide` and `GET /api/v1/policies`, while keeping `OrganizationController.GetUnits` restricted to `HasAnyOperationalRole` (preserving V1 `P2BSubmissionWorkflowTests:320` `403` expectation for `ROLE_HEALTH_CENTER_REP`).
3. **`ResourceAuthorizationService.AuthorizeUnitSubmissionAsync`:** Enforces strict V1 `ROLE_HEALTH_CENTER_REP` -> `HEALTH_CENTER` binding while allowing `ROLE_UNIT_REPRESENTATIVE` strictly on their assigned operational unit.
4. **`AuthDtos.cs` / `AuthService.cs` / `AuthController.cs`:** Return `AssignedUnitCode`, `AssignedUnitNameAr`, and `AssignedUnitNameEn` on login and `/api/v1/auth/me` so unit representatives have their exact entity context without weakening `/api/v1/organization/units`.
5. **`InstitutionalChecklistController.GetEntityRequirementsGuide`:** Resolves `FAC_*` college codes via `EntityScopeResolver.ResolveCatalogueProfileCode` to `"COLLEGES"` (`13/32/36`) while enforcing per-college `AllowedUnitCodes` authorization.

---

## 2. Verified Backend Integration Coverage

`V2MultiEntityOperationalWorkflowTests` & `V2MultiEntityAndSyntheticUsersTests` verify through real HTTP + `TestWebApplicationFactory`:
- All **16 official Zarqa University colleges** (`13` domains / `32` questions each) + all **7 non-college operational entities** (`23` operational units total) execute: audit creation (`POST /api/v1/audits`), transitions (`Draft -> Ready -> EvidenceCollection`), entity-specific checklist retrieval, unit-scoped submission requests, finding logging, CAP event submission (`/api/v1/cap/events`), and official report generation.
- Cross-college isolation: `FAC_IT` `ROLE_UNIT_REPRESENTATIVE` receives `200 OK` on `/api/v1/checklist/entities/FAC_IT/guide` and `403 Forbidden` on `/api/v1/checklist/entities/FAC_NURSING/guide` and `FAC_NURSING` submissions.
- Unsupported structural units (`PRESIDENCY`, `DEAN_QUALITY`) continue to fail closed with `403 ScopeViolation`.
