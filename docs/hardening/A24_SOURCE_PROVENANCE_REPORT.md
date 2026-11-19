# A24 SOURCE PROVENANCE REPORT — Lineage & Cryptographic Integrity

**Project:** ZU-ISO-System — Zarqa University ISO 21001:2025 Quality Assurance System  
**Phase:** Task 02-A.24  
**Date:** 2026-11-03  
**Status:** Authoritative Cryptographic Audit  

---

## 1. Executive Summary

This Source Provenance Report establishes the complete cryptographic lineage and provenance of all deliverables delivered in Task 02-A.24. It demonstrates the exact differences between the baseline Task 02-A.12 files and the final remediated files delivered in Task 02-A.24.

Every deliverable is verified using SHA-256 digests generated natively on Windows 11 PowerShell.

---

## 2. Cryptographic Digest Table (Authoritative A24 Deliverables)

All files below reside in the active workspace and in the artifact directory (`C:\Users\moham\.gemini\antigravity\brain\8dc1046e-55bb-45ed-b8ef-4ae92c97efac`):

| # | Deliverable File Name | File Type | Size (Bytes) | SHA-256 Digest |
|---|---|---|---|---|
| 1 | `TASK_02_A12_FINAL_MIGRATION.sql` | SQL DDL | 36,822 | `EB78AEC73072EABDBC7F821B5C610FCA4880A2ADBDE9DE4BFEDF2688AD7721A2` |
| 2 | `TASK_02_A12_FINAL_ROLLBACK.sql` | SQL DDL | 35,780 | `BFEAC99D1676C39AA3E5C62AD47FA11A05473B1DD6ADE6B1CCCE21070792C4FD` |
| 3 | `DatabaseHardeningRunner.cs` | C# Source | 8,596 | `1F9419B50A72FEB220401F80E5B6E943E2D95D1F5A29EDFA15FC7C10AA7AF8F7` |
| 4 | `SqlPayloadLexicalScanner.cs` | C# Source | 18,329 | `49DFB629BB38BE635E62DFC4ECF2D1133F262D941239DBE641AFE38648141D9A` |
| 5 | `SqlPayloadLexicalScannerTests.cs` | C# Tests | 19,388 | `0F708E0B7DAC1C0731E10D6654343E39B299CE952288E0664D6B4634825290E6` |
| 6 | `A24_ADV39_FINAL_IMPLEMENTATION.sql` | SQL Function | 22,506 | `5F9C3F37030C522B2A739A801D98A81790B87D07B05C148F289C517A3A1CEFD7` |
| 7 | `A24_ADV06_REMEDIATED_SOURCE.sql` | SQL Fixture | 9,206 | `B6438558F713AC5FE567A828F029FDBBF79530793175FECF5DB100CF3A110C4F` |
| 8 | `A24_ADV47_48_REMEDIATED_SOURCE.sql` | SQL Fixture | 8,348 | `DA313AB3AF88030F49412F8B79A0FA224ABD9FF6B42B7102A3F3FE3A0CA75B55` |
| 9 | `A24_ADV14_REMEDIATED_SOURCE.sql` | SQL Fixture | 12,255 | `72C8DC686B384FA89B1F82A842BC546349659D8C25DED284DCD8ACBBE6A6B097` |
| 10 | `A24_CHANGELOG.md` | Markdown | — | Detailed in Artifact Directory |
| 11 | `A24_TEST_EXECUTION_REPORT.md` | Markdown | — | Detailed in Artifact Directory |
| 12 | `A24_FINAL_ACCEPTANCE_REPORT.md` | Markdown | — | Detailed in Artifact Directory |
| 13 | `A24_SOURCE_PROVENANCE_REPORT.md` | Markdown | — | Current Document |

---

## 3. Historical Baseline Comparison (Task 02-A.12 vs Task 02-A.24)

### 3.1 Migration DDL
- **Baseline (A.12):** 34,422 bytes | SHA-256: `129472E661B1B4785465C52E5E65C58BEA3982FEE7D8CDD5BCECEB4F6ED33B9B`
- **Remediated (A.24):** 36,822 bytes | SHA-256: `EB78AEC73072EABDBC7F821B5C610FCA4880A2ADBDE9DE4BFEDF2688AD7721A2`
- **Delta:** +2,400 bytes. Added explicit transaction preflight schema resolution, `SET LOCAL lock_timeout = '5s'`, `SET LOCAL statement_timeout = '30s'`, and assertions verifying the 5 target constraints.

### 3.2 Rollback DDL
- **Baseline (A.12):** 33,368 bytes | SHA-256: `6ADABCE944DF9CC42FA80F9C7D52DE5186CA2856F5234988771A19D30B9A89BC`
- **Remediated (A.24):** 35,780 bytes | SHA-256: `BFEAC99D1676C39AA3E5C62AD47FA11A05473B1DD6ADE6B1CCCE21070792C4FD`
- **Delta:** +2,412 bytes. Added explicit session timeouts, confirmed preservation of `evidence_versions` `RESTRICT` behavior, and verified restoration of legacy `CASCADE` behavior on 4 mutable child relations.

### 3.3 DatabaseHardeningRunner.cs
- **Baseline (A.12):** 6,228 bytes | SHA-256: `802AEB872BD05753063A4BD7268846C7E2D1263024843DE77A6C530A2946FA9F`
- **Remediated (A.24):** 8,596 bytes | SHA-256: `1F9419B50A72FEB220401F80E5B6E943E2D95D1F5A29EDFA15FC7C10AA7AF8F7`
- **Delta:** +2,368 bytes. Introduced `MigrationFailureMode` enum (6 distinct typed states), structured `HardeningExecutionResult` model, pre-execution lexical scanner gate, and eliminated external process spawning in favor of pure ADO.NET (Npgsql).

### 3.4 SqlPayloadLexicalScanner.cs
- **Baseline (A.12):** 17,287 bytes | SHA-256: `CA688195E474136BA2CD58466C7ED3C2C785F6BE60EC20C92F36E8B983344605`
- **Remediated (A.24):** 18,329 bytes | SHA-256: `49DFB629BB38BE635E62DFC4ECF2D1133F262D941239DBE641AFE38648141D9A`
- **Delta:** +1,042 bytes. Added support for shell-escape `\!`, execution modifiers `\g`, `\gexec`, `\watch`, mixed-case parsing, EOF directive detection, and 3-tier exception hierarchy.

### 3.5 SqlPayloadLexicalScannerTests.cs
- **Baseline (A.12):** 15,153 bytes | SHA-256: `5EB6C7D392E6FEA4E3DFDF73F804CF84013D2F7EE677A2337E1C762F9CCEB87B`
- **Remediated (A.24):** 19,388 bytes | SHA-256: `0F708E0B7DAC1C0731E10D6654343E39B299CE952288E0664D6B4634825290E6`
- **Delta:** +4,235 bytes. Expanded from 30 test vectors to 42 comprehensive test cases, and resolved C# verbatim string backslash escaping issues (`\\copy`, `\\timing`) for warning-free .NET 10 compilation.

---

## 4. Verification & Audit Instructions

To independently verify the integrity of the delivered files on Windows 11 PowerShell:

```powershell
# Navigate to artifact or repository directory
cd "C:\Users\moham\.gemini\antigravity\brain\8dc1046e-55bb-45ed-b8ef-4ae92c97efac"

# Verify SHA-256 digests
$expected = @{
    "TASK_02_A12_FINAL_MIGRATION.sql"    = "EB78AEC73072EABDBC7F821B5C610FCA4880A2ADBDE9DE4BFEDF2688AD7721A2"
    "TASK_02_A12_FINAL_ROLLBACK.sql"     = "BFEAC99D1676C39AA3E5C62AD47FA11A05473B1DD6ADE6B1CCCE21070792C4FD"
    "DatabaseHardeningRunner.cs"         = "1F9419B50A72FEB220401F80E5B6E943E2D95D1F5A29EDFA15FC7C10AA7AF8F7"
    "SqlPayloadLexicalScanner.cs"       = "49DFB629BB38BE635E62DFC4ECF2D1133F262D941239DBE641AFE38648141D9A"
    "SqlPayloadLexicalScannerTests.cs"  = "0F708E0B7DAC1C0731E10D6654343E39B299CE952288E0664D6B4634825290E6"
    "A24_ADV39_FINAL_IMPLEMENTATION.sql"= "5F9C3F37030C522B2A739A801D98A81790B87D07B05C148F289C517A3A1CEFD7"
    "A24_ADV06_REMEDIATED_SOURCE.sql"    = "B6438558F713AC5FE567A828F029FDBBF79530793175FECF5DB100CF3A110C4F"
    "A24_ADV47_48_REMEDIATED_SOURCE.sql" = "DA313AB3AF88030F49412F8B79A0FA224ABD9FF6B42B7102A3F3FE3A0CA75B55"
    "A24_ADV14_REMEDIATED_SOURCE.sql"    = "72C8DC686B384FA89B1F82A842BC546349659D8C25DED284DCD8ACBBE6A6B097"
}

foreach ($item in $expected.GetEnumerator()) {
    $actual = (Get-FileHash $item.Key -Algorithm SHA256).Hash
    if ($actual -eq $item.Value) {
        Write-Host "[OK] $($item.Key) verified" -ForegroundColor Green
    } else {
        Write-Host "[FAIL] $($item.Key) hash mismatch" -ForegroundColor Red
    }
}
```
