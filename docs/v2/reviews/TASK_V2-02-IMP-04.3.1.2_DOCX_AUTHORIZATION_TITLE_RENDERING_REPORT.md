# TASK V2-02-IMP-04.3.1.2 — DOCX Authorization Document Title Rendering Fix Report

## 1. Executive Summary
This remediation fixes the verified omission of `Section1GeneralInfo.AuthorizationDocumentTitle` in `OfficialAuditReportDocxExporter` and completes all 7 positive and negative DOCX authorization field assertions in `Stage4FinalizedReportIntegrityTests.TestJ_NoChecklistAppendixFinalization_PopulatesSection1FromVerifiedGateAndReadsAcrossProviders`.

---

## 2. Changes Made
1. **DOCX Exporter (`backend/ZU.IsoSystem.Api/Services/Reporting/OfficialAuditReportDocxExporter.cs`):**
   - Added a bilingual row in Section 1 (`General Information`) using `BilingualLabel`:
     - Arabic: `عنوان وثيقة التفويض`
     - English: `Authorization Document Title`
   - Renders `report.Section1GeneralInfo.AuthorizationDocumentTitle` with a safe `"-"` fallback when null or whitespace, without altering or removing any existing authorization reference, source-document ID, or issuing-authority rows.
2. **Stage 4 Integrity Tests (`backend/ZU.IsoSystem.Api.Tests/Stage4FinalizedReportIntegrityTests.cs`):**
   - **`FileSystemJsonStore` DOCX (`docxXml`):** Added `Assert.Contains(gate.DocumentTitle!, docxXml, StringComparison.Ordinal)` and `Assert.DoesNotContain("Mutated Title", docxXml, StringComparison.Ordinal)` while retaining all existing assertions.
   - **`InMemoryIsoDbContext` DOCX (`memDocxXml`):** Added `Assert.Contains(gate.DocumentTitle!, memDocxXml, StringComparison.Ordinal)`, `Assert.DoesNotContain(AuditAuthorizationGatePolicy.StatusPending, memDocxXml, StringComparison.Ordinal)`, and `Assert.DoesNotContain("Mem Mutated Title", memDocxXml, StringComparison.Ordinal)` while retaining all existing assertions (establishing the presence of all 7 original frozen Section 1 authorization values and the absence of all 7 deliberately mutated live-gate values in the in-memory DOCX output).

---

## 3. Known PDF Limitation
- `OfficialAuditReportPdfExporter` still omits `Section1GeneralInfo.AuthorizationDocumentTitle` from Section 1; per task scope, the PDF exporter was not modified.
- PDF content-level text verification remains unproven without a third-party PDF parser dependency (only non-empty output and `%PDF-` header are verified).

---

## 4. Verification Results
- **Build:**
  - `dotnet build backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-restore`
  - Result: **Succeeded** (`0 Error(s)`, `1 Warning(s)` — pre-existing `SqlPayloadLexicalScannerTests.cs(180,54): warning CS8625`; 0 new warnings).
- **Focused Stage 4 & Stage 2.2–2.5 Suites:**
  - `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Stage4FinalizedReportIntegrityTests|FullyQualifiedName~Stage2_2FinalizedSnapshotAndFreezeTests|FullyQualifiedName~Stage2_3RemainingReportFreezeAndSnapshotTests|FullyQualifiedName~Stage2_4SnapshotAndLifecycleHardeningTests|FullyQualifiedName~Stage2_5InitialLifecycleAndRecursiveSnapshotTests"`
  - Result: **Passed! — Failed: 0, Passed: 54, Skipped: 0, Total: 54**.
- **10-Class Backend Regression Suite:**
  - `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Dev04|FullyQualifiedName~Dev07|FullyQualifiedName~Dev08|FullyQualifiedName~Dev09|FullyQualifiedName~Stage2_2|FullyQualifiedName~Stage2_3|FullyQualifiedName~Stage2_4|FullyQualifiedName~Stage2_5|FullyQualifiedName~Stage3|FullyQualifiedName~Stage4"`
  - Result: **Passed! — Failed: 0, Passed: 96, Skipped: 0, Total: 96**.

---

## 5. Git & Scope Confirmation
- **Target Branch:** `v2/planning`
- **Parent Commit SHA:** `b71696bbb3cd41bb54421786b2535e21f4a59129`
- **Frozen `main` / `origin/main` SHA:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Scope:** `AuditReportService.cs`, canonical SHA-256, authorization gate behavior, and finalization behavior untouched; Stages 5–7 remain unstarted.
