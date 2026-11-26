# TASK V2-02-IMP-04.3.1.3 — PDF Authorization Document Title Rendering Fix Report

## 1. Executive Summary
This remediation completes the missing `Section1GeneralInfo.AuthorizationDocumentTitle` rendering in `OfficialAuditReportPdfExporter` and adds a regression test proving that changing only `AuthorizationDocumentTitle` changes the generated PDF output, while leaving `AuditReportService.cs`, canonical SHA-256, finalization, authorization gate behavior, and the DOCX exporter unchanged.

---

## 2. Changes Made
1. **PDF Exporter (`backend/ZU.IsoSystem.Api/Services/Reporting/OfficialAuditReportPdfExporter.cs`):**
   - In `BuildSection1`, added an unconditional `b.AddKeyValue(...)` entry using `Pick(lang, "عنوان وثيقة التفويض", "Authorization Document Title")` and `string.IsNullOrWhiteSpace(s1.AuthorizationDocumentTitle) ? "-" : s1.AuthorizationDocumentTitle` (independent of `AuthorizationSourceDocumentId` / `AuthorizationIssuingAuthority` presence).
   - Preserved all existing authorization, provenance, source-document ID, and issuing-authority output.
2. **Stage 4 Integrity Tests (`backend/ZU.IsoSystem.Api.Tests/Stage4FinalizedReportIntegrityTests.cs`):**
   - Added `TestK_PdfExport_ChangesOutputWhenOnlyAuthorizationDocumentTitleChanges`, verifying that:
     - All exported PDFs are non-empty and begin with `%PDF-`.
     - Changing only `Section1GeneralInfo.AuthorizationDocumentTitle` on otherwise identical report data changes the generated PDF byte output for both `ReportExportLanguage.Ar` and `ReportExportLanguage.En`.
     - Rendering is independent of `AuthorizationSourceDocumentId` and `AuthorizationIssuingAuthority` (testing `null` vs non-null title when both are `null`).
   - Retained all existing snapshot, hash, live-gate mutation, and DOCX assertions.

---

## 3. PDF Verification Limitation
- Because `OfficialAuditReportPdfExporter` emits embedded TrueType glyph-ID hex streams with `FlateDecode` compression and no third-party PDF parser dependency was added, plain-text extraction from PDF bytes remains unproven. `TestK` proves byte-level sensitivity to `AuthorizationDocumentTitle` changes, not text-level PDF extraction.

---

## 4. Verification Results
- **Build:**
  - `dotnet build backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-restore`
  - Result: **Succeeded** (`0 Error(s)`, `1 Warning(s)` — pre-existing `SqlPayloadLexicalScannerTests.cs(180,54): warning CS8625`; 0 new warnings).
- **Focused Stage 4 & Stage 2.2–2.5 Suites:**
  - `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Stage4FinalizedReportIntegrityTests|FullyQualifiedName~Stage2_2FinalizedSnapshotAndFreezeTests|FullyQualifiedName~Stage2_3RemainingReportFreezeAndSnapshotTests|FullyQualifiedName~Stage2_4SnapshotAndLifecycleHardeningTests|FullyQualifiedName~Stage2_5InitialLifecycleAndRecursiveSnapshotTests"`
  - Result: **Passed! — Failed: 0, Passed: 55, Skipped: 0, Total: 55**.
- **10-Class Backend Regression Suite:**
  - `dotnet test backend/ZU.IsoSystem.Api.Tests/ZU.IsoSystem.Api.Tests.csproj --no-build --filter "FullyQualifiedName~Dev04|FullyQualifiedName~Dev07|FullyQualifiedName~Dev08|FullyQualifiedName~Dev09|FullyQualifiedName~Stage2_2|FullyQualifiedName~Stage2_3|FullyQualifiedName~Stage2_4|FullyQualifiedName~Stage2_5|FullyQualifiedName~Stage3|FullyQualifiedName~Stage4"`
  - Result: **Passed! — Failed: 0, Passed: 97, Skipped: 0, Total: 97**.

---

## 5. Git & Scope Confirmation
- **Target Branch:** `v2/planning`
- **Parent Commit SHA:** `15f626f2f3b2c4525a0d8fe17b4631be1eb70617`
- **Frozen `main` / `origin/main` SHA:** `61b0b1df647dea195ccdc3a51e3d673f5f39eedc`
- **Scope:** `AuditReportService.cs`, `OfficialAuditReportDocxExporter.cs`, canonical SHA-256, finalization, and authorization gate behavior untouched; Stages 5–7 remain unstarted.
