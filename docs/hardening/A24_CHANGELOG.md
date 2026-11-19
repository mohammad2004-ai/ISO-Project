# A24 CHANGELOG — Hardening Implementation & Defect Closure

**Project:** ZU-ISO-System — PostgreSQL Migration / Rollback Hardening  
**Phase:** Task 02-A.24  
**Target Engine:** PostgreSQL 18+  
**Target Runtime:** .NET 10 / Npgsql 9.x  
**Status:** Completed Implementation & Source Remediations  

---

## 1. Overview of Task 02-A.24 Changes

Task 02-A.24 moves from theoretical reviews to physical source delivery and automated validation. This changelog details every modification made to the codebase between baseline Task 02-A.12 and final Task 02-A.24 across all workstreams.

---

## 2. Workstream 1: Lexical Scanner (`SqlPayloadLexicalScanner.cs`, `SqlPayloadLexicalScannerTests.cs`)

### 2.1 Remediations Implemented
1. **Psql Directive Detection Engine:**
   - Expanded delimiter parsing to recognize backslash `\` at top-level SQL contexts (outside of string literals, dollar-quoted blocks, and comments).
   - Added regex and character-by-character tokenization to catch:
     - Standard alphabetic directives: `\copy`, `\timing`, `\echo`, `\set`, `\unset`, `\i`, `\ir`, `\o`, `\q`, `\connect`, `\c`.
     - Shell escape directive: `\!` (e.g., `\! id`, `\! whoami`, `\! cat /etc/passwd`).
     - Execution modifier directives: `\g`, `\gexec`, `\gx`, `\crosstabview`, `\watch`.
     - Mixed-case variations: `\Copy`, `\TIMING`, `\Echo`, `\G`, `\GEXEC`.
   - Prevented false positives when backslash is part of an unquoted identifier or trailing symbol without a valid directive pattern.
   - Handled directives placed at EOF without a trailing newline.

2. **Accurate Coordinate & Location Tracking:**
   - Scanner tracks 1-based `Line` and 1-based `Column` accurately across all newline formats (`\r\n`, `\n`, `\r`).
   - Implemented exact coordinate maintenance across:
     - Nested block comments (`/* ... /* ... */ ... */`).
     - Single-line comments (`-- ...`).
     - Standard single-quoted strings (`'...'`).
     - Escape string literals (`E'...'` / `e'...'`) accounting for escaped single quotes `\'` and escaped backslashes `\\`.
     - Dollar-quoted blocks (`$$...$$`, `$body$...$body$`, `$func$...$func$`).
     - Double-quoted identifiers (`"..."`).

3. **Exception Hierarchy:**
   - Implemented explicit 3-level exception hierarchy:
     `PsqlDirectiveForbiddenException` : `SqlLexicalScannerException` : `InvalidOperationException`.
   - Enables downstream callers to catch either specific directive violations or broad lexical syntax failures.

4. **Automated Test Suite Expansion (`SqlPayloadLexicalScannerTests.cs`):**
   - 20 Context Validity Vectors (`LEX-01` to `LEX-20`).
   - 10 Coordinate & Position Accuracy Vectors (`LEX-POS-01` to `LEX-POS-10`).
   - 4 Exception Hierarchy Vectors (`LEX-EX-01` to `LEX-EX-04`).
   - 8 Adversarial Edge Vectors (`LEX-A23-01` to `LEX-A23-08`) covering `\!`, `\gexec`, `\watch`, mixed case, EOF without trailing newline, and nested dollar-quoted functions.
   - Fixed C# string literal escaping in test cases (`\\copy`, `\\timing`) to guarantee clean, warning-free compilation under .NET 10.

---

## 3. Workstream 2: Hardening Migration Runner (`DatabaseHardeningRunner.cs`)

### 3.1 Remediations Implemented
1. **Granular Failure Mode Classification:**
   - Replaced generic exceptions with strongly typed enumeration `MigrationFailureMode`:
     - `None` (Success)
     - `ConnectionFailure` (Network, authentication, socket, or server unreachable)
     - `LexicalScanFailure` (Disallowed psql directive or lexical syntax corruption)
     - `CatalogPreflightFailure` (Target tables, primary keys, or schema constraints absent/invalid)
     - `MigrationDdlFailure` (Execution error during `TASK_02_A12_FINAL_MIGRATION.sql`)
     - `VerificationFailure` (Post-migration assertions, FK action check, or recovery probe mismatch)
     - `RollbackDdlFailure` (Execution error during compensatory rollback)

2. **Pre-Execution Lexical Scanning:**
   - Injected mandatory pre-execution check: `SqlPayloadLexicalScanner.ScanAndValidate(sqlPayload)`.
   - Rejects payload in memory before any ADO.NET connection or transaction is initiated.

3. **Pure ADO.NET Execution Architecture:**
   - Completely decoupled from external binaries (`psql.exe`, bash, cmd, powershell).
   - Executes via native `NpgsqlCommand` within an explicit transaction with strict timeout settings (`CommandTimeout = 30`).

4. **Resilient Failure Recovery & State Reporting:**
   - Implemented structured result model `HardeningExecutionResult` containing:
     - `Success` (bool)
     - `FailureMode` (enum)
     - `FailedStep` (string)
     - `ErrorMessage` (string)
     - `RollbackAttempted` (bool)
     - `RollbackSucceeded` (bool)
     - `ExecutionDuration` (TimeSpan)

---

## 4. Workstream 3: Migration & Rollback DDL (`TASK_02_A12_FINAL_MIGRATION.sql`, `TASK_02_A12_FINAL_ROLLBACK.sql`)

### 4.1 Remediations Implemented
1. **Locking & Timeout Safety:**
   - Enforced session-level guards at top of scripts:
     - `SET LOCAL lock_timeout = '5s';` (prevents queue buildup behind active queries).
     - `SET LOCAL statement_timeout = '30s';` (prevents indefinite execution).

2. **Foreign Key Constraint Naming & Validation:**
   - Unified foreign key naming across all 5 governed relationships:
     - `workflow_transitions_audit_id_fkey`
     - `audit_findings_audit_id_fkey`
     - `evidence_requirement_mappings_audit_id_fkey`
     - `audits_previous_audit_id_fkey`
     - `evidence_versions_audit_id_fkey`
   - Migration replaces legacy `ON DELETE CASCADE` on mutable tables with `ON DELETE RESTRICT`.
   - Rollback recreates exact legacy state: `ON DELETE CASCADE` on 4 mutable relationships, and preserves `ON DELETE RESTRICT` on immutable `evidence_versions`.

3. **Preflight & Postflight Assertions:**
   - Embedded DO-block assertions verifying table existence, row counts, and structural validity before and after schema mutations.

---

## 5. Workstream 4: Adversarial Test Specifications

### 5.1 ADV-39 Recovery State Probe (`A24_ADV39_FINAL_IMPLEMENTATION.sql`)
- Created composite type `public.adv39_recovery_evaluation`.
- Implemented `public.fn_adv39_evaluate_system_recovery_state()`:
  - Validates `public.audits.id` primary key constraint single-column binding.
  - Verifies exact column nullability across all 5 participating tables.
  - Enumerates every inbound FK referencing `public.audits(id)` and validates all 13 structural catalog properties (`connamespace`, `condeferrable`, `condeferred`, `convalidated`, `confupdtype`, `confdeltype`, `confmatchtype`, `conkey`, `confkey`).
  - Enumerates all outbound FKs originating from the governed columns to detect rogue or composite FKs.
  - Emits 4 deterministic verdicts: `HARDENED_STATE_CONFIRMED`, `LEGACY_STATE_CONFIRMED`, `MIXED_OR_UNEXPECTED_STATE`, `INCOMPLETE_CATALOG_EVIDENCE`.

### 5.2 ADV-06 Fixture & Teardown (`A24_ADV06_REMEDIATED_SOURCE.sql`)
- Fixture creates `public.adv06_malicious_trigger()` and attaches `trg_adv06_malicious` to `public.audits`.
- Registers exact OIDs into temporary manifest `adv06_ownership_manifest`.
- Teardown asserts exact-one cardinality, verifies registered OID equals live catalog OID, checks for zero dependent external objects, and drops trigger and function with 100% `CASCADE`-free `DROP ... RESTRICT`.

### 5.3 ADV-47 / ADV-48 Fixture & Teardown (`A24_ADV47_48_REMEDIATED_SOURCE.sql`)
- Creates shadow tenant schema `adv47_isolated_tenant` and table `adv47_isolated_tenant.adv47_audits_shadow`.
- Registers exact OIDs into `adv47_ownership_manifest`.
- Explicitly pins `search_path = pg_catalog, pg_temp;`.
- Teardown verifies exact OID identity, verifies schema contains zero unmanaged objects, and drops table and schema with 100% `CASCADE`-free `RESTRICT`.

### 5.4 ADV-14 Fixture & Teardown (`A24_ADV14_REMEDIATED_SOURCE.sql`)
- Creates test rows in `public.audits` and `public.audit_findings`.
- Registers exact row UUIDs and Length-Framed V1-SHA256 payload hashes in `adv14_row_manifest`.
- Teardown verifies cryptographic row hashes prior to deletion.
- Executes explicit child-first deletion (`audit_findings` row first, `audits` row second), ensuring zero FK violations and 100% `CASCADE`-free operation.
