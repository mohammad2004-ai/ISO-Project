# Health Center (`HEALTH_CENTER`) — Standards & Requirements Catalog Readiness

**Target Pilot Standard:** `ISO_21001_2025` (Educational Organizations Management System — ISO 21001:2025)  
**Target Pilot Unit:** `HEALTH_CENTER`  
**Audit Verdict on Catalog Readiness:** **NOT READY FOR REAL AUDIT SCOPE CLASSIFICATION (0 `ISO_21001_2025` CLAUSES/REQUIREMENTS SEEDED IN SQL)**

---

## 1. Authoritative SQL vs. UI vs. Synthetic Fixture Reconciliation

| Source Artifact | Standard Code | Clauses Seeded | Requirements Seeded | Authority / Governance Status |
|---|---|---|---|---|
| [add_iso_21001.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/scripts/add_iso_21001.sql#L1-L3) | `ISO_21001_2025` | **0** | **0** | Inserts parent standard header row only (`id = 'cccccccc-cccc-cccc-cccc-cccccccccccc'`, `name_ar = 'نظام إدارة المؤسسات التعليمية ISO 21001:2025'`). Zero normative clauses or requirements exist in SQL. |
| [init_schema_and_seed.sql](file:///C:/Users/moham/Desktop/ISO%20Frontend/scripts/init_schema_and_seed.sql#L257-L274) | `ISO_9001_2015` | **5** (`4.1`, `5.2`, `7.5`, `8.5`, `9.2`) | **5** (`REQ-9001-4.1-A`..`REQ-9001-9.2-A`) | Minimal baseline dev seed for ISO 9001:2015 only; insufficient for Zarqa University ISO 21001:2025 compliance auditing. |
| Backend Automated Tests (`Dev04`, `Dev06`, `UiCompletion`, `Evidence`) | Test-only `ISO 21001:2025` fixtures | Synthetic test trees | **`REQ-4.1.1`**, **`REQ-4.1.2`**, **`REQ-4.1.3`** | **Strictly synthetic test data** created inside EF InMemory / test fixtures. Must NEVER be confused with or imported as official ISO 21001:2025 normative content. |
| Reconciled `secrete/` Archive | Mixed docs & blank checklists | `TOP-1183`, `ARC-0469`, etc. | Unapproved draft checklist items | Archive external audit plans (`TOP-0505`, `TOP-0508`, `TOP-0509`, `TOP-0646`) even carry an `"ISO 21001:2015"` edition typo and omit Health Center. Archive templates cannot substitute for ratified DB requirements. |

---

## 2. Backend & Frontend Ratification Guards Verified

The system refuses to fabricate ISO clauses or ratify an empty standard catalog:

1. **Backend Empty-Catalog Block ([AuditService.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L1568-L1589)):**
   - `RatifyStandardCatalogAsync` checks `var reqs = await _db.IsoRequirements.AsNoTracking().Where(r => r.IsoClause.IsoStandardId == standardId).ToListAsync();`.
   - If `reqs.Count == 0`, it throws `TransitionValidationException(AuditTransitionErrorCodes.CatalogEmptyOrMissing, "كتالوج متطلبات المعيار فارغ ولا يمكن اعتماده.")`.
   - If `ApprovalDecreeRef` is blank or `"PENDING"`, it rejects ratification (`DecreeRefRequired`).
   - Only `ROLE_QUALITY_MANAGER` can ratify (`[Authorize(Roles = "ROLE_QUALITY_MANAGER")]` on [StandardsController.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Controllers/StandardsController.cs#L79)).
2. **Backend T-04 Gate ([AuditService.cs](file:///C:/Users/moham/Desktop/ISO%20Frontend/backend/ZU.IsoSystem.Api/Services/AuditService.cs#L906-L920)):**
   - T-04 (`Assessment -> QualityReview`) explicitly requires a ratified standard catalog and ratified audit scope (`ScopeSnapshot`), mapped requirements, and security-scanned/sufficient evidence or logged NCs.
3. **Frontend Honest Empty State ([StandardsCatalogView.tsx](file:///C:/Users/moham/Desktop/ISO%20Frontend/frontend/src/components/standards/StandardsCatalogView.tsx#L291-L334)):**
   - Disables approval decree input and ratify button whenever `catalog.requirementsCount === 0`.
   - Renders explicit bilingual notice: *"This Standard Catalog Has No Seeded Clauses or Requirements Yet — The system never fabricates unseeded ISO clauses. Official clauses and requirements must be imported into the database before ratification or audit scope classification."*

---

## 3. Mandatory Institutional Inputs Before `ISO_21001_2025` Pilot Execution

Before executing a live `HEALTH_CENTER` audit under `ISO_21001_2025` in `zu_iso_db`, Zarqa University must supply:

1. **Authoritative `ISO 21001:2025` Clause & Requirement Dataset (SQL Import / Admin Load):**
   - Official clause numbers (`4.x`–`10.x`), Arabic and English clause titles, mandatory/optional flags, requirement codes, bilingual requirement descriptions, and approved reference evidence guidance approved for Zarqa University.
   - Zero AI/model-generated clause placeholders are permitted.
2. **Health Center Applicability Baseline Guidance:**
   - Identification of which `ISO_21001_2025` clauses are expected `Applicable` vs. potentially `NotApplicable` / `Exempted` for the Health Center operational unit (e.g., learner admissions/curriculum design clauses that belong strictly to academic faculties vs. learner support/health/safety/satisfaction/documented-information clauses applicable to `HEALTH_CENTER`).
   - Any formal scope exemption for a requirement requires explicit Quality Manager approval and justification (`POST /api/v1/audits/{id}/scope/exemption`), hashed into an immutable `AuditScopeSnapshot` on ratification (`POST /api/v1/audits/{id}/scope/ratify`).
3. **Formal Institutional Ratification Decree Reference:**
   - Real university approval decree reference string and signer authority entered by `ROLE_QUALITY_MANAGER` in the Standards Catalog view (`PUT` / `POST /api/v1/standards/{id}/ratify`) to replace empty/`PENDING` state.
4. **Standard Edition Typo Remediation in Institutional Templates:**
   - Correct the external-visit planning typo `"ISO 21001:2015"` seen in `TOP-0505` / `TOP-0508` / `TOP-0509` / `TOP-0646` so institutional plans align with `ISO 21001:2025` and explicitly include `HEALTH_CENTER` when in audit scope.

