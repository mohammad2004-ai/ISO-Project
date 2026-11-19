$ErrorActionPreference = 'Stop'
$pgBin = 'C:\Program Files\PostgreSQL\18\bin'
$tmpRoot = Join-Path $env:TEMP 'zu_iso_rem053_verify'
$dataDir = Join-Path $tmpRoot 'data'
$logFile = Join-Path $tmpRoot 'pg.log'
$pwFile = Join-Path $tmpRoot 'dba.pw'
$port = 55434

Write-Output "=== 1. PREPARING ISOLATED CLUSTER DIRECTORY ==="
if (Test-Path $tmpRoot) {
    if (Test-Path (Join-Path $dataDir 'postmaster.pid')) {
        Write-Output "Stopping running PostgreSQL daemon..."
        & "$pgBin\pg_ctl.exe" -D $dataDir stop -m immediate | Out-Null
        Start-Sleep -Seconds 1
    }
    Remove-Item -Recurse -Force $tmpRoot
}
New-Item -ItemType Directory -Path $tmpRoot -Force | Out-Null
Set-Content -Path $pwFile -Value 'ZuIsoTestDba#2026' -NoNewline -Encoding ASCII

Write-Output "=== 2. RUNNING INITDB ==="
& "$pgBin\initdb.exe" -D $dataDir -U verify_dba --encoding=UTF8 --locale=C --auth=scram-sha-256 --pwfile=$pwFile
if ($LASTEXITCODE -ne 0) { throw "initdb failed with exit code $LASTEXITCODE" }
Remove-Item -Force $pwFile

Add-Content -Path (Join-Path $dataDir 'postgresql.conf') -Value @"
listen_addresses = '127.0.0.1'
port = $port
max_connections = 100
log_destination = 'stderr'
logging_collector = off
"@

Write-Output "=== 3. STARTING ISOLATED POSTGRESQL ON PORT $port ==="
& "$pgBin\pg_ctl.exe" -D $dataDir -l $logFile -o "-p $port" start
if ($LASTEXITCODE -ne 0) { throw "pg_ctl start failed with exit code $LASTEXITCODE" }
Start-Sleep -Seconds 2

$env:PGPASSWORD = 'ZuIsoTestDba#2026'
$env:PGCLIENTENCODING = 'UTF8'

Write-Output "=== 4. VERIFYING CLUSTER IDENTITY ==="
& "$pgBin\psql.exe" -h 127.0.0.1 -p $port -U verify_dba -d postgres -v ON_ERROR_STOP=1 -c "SELECT inet_server_addr() AS server_addr, inet_server_port() AS server_port, current_database() AS db, version();"
if ($LASTEXITCODE -ne 0) { throw "identity check failed" }

Write-Output "=== 5. CREATING TEST ROLES & DATABASE ==="
$initRolesSql = @"
CREATE ROLE zu_iso_test_user LOGIN PASSWORD 'ZuIsoTestApp#2026' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
CREATE ROLE zu_iso_scanner_worker LOGIN PASSWORD 'ZuIsoTestScan#2026' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
CREATE DATABASE zu_iso_test_db OWNER verify_dba ENCODING 'UTF8';
"@
$initRolesSql | & "$pgBin\psql.exe" -h 127.0.0.1 -p $port -U verify_dba -d postgres -v ON_ERROR_STOP=1
if ($LASTEXITCODE -ne 0) { throw "role/database creation failed" }

$runSql = {
    param([string]$file)
    Write-Output "--- Applying $file ---"
    & "$pgBin\psql.exe" -h 127.0.0.1 -p $port -U verify_dba -d zu_iso_test_db -v ON_ERROR_STOP=1 -f $file
    if ($LASTEXITCODE -ne 0) { throw "Migration failed on $file (exit $LASTEXITCODE)" }
}

Write-Output "=== 6. APPLYING BASELINE SCHEMAS & MIGRATIONS ==="
& $runSql "scripts/init_schema_and_seed.sql"
& $runSql "scripts/remediation_phase_1_6.sql"
& $runSql "scripts/seed_synthetic_test_users.sql"
& $runSql "scripts/add_employee_number_and_auth.sql"
& $runSql "scripts/add_termination_reason_to_appointments.sql"
& $runSql "scripts/add_iso_21001.sql"
& $runSql "database/migrations/PRE_A12_EVIDENCE_VERSIONS_AUDIT_ID_MIGRATION.sql"

@"
GRANT USAGE ON SCHEMA public TO zu_iso_test_user;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO zu_iso_test_user;
GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA public TO zu_iso_test_user;
"@ | & "$pgBin\psql.exe" -h 127.0.0.1 -p $port -U verify_dba -d zu_iso_test_db -v ON_ERROR_STOP=1
if ($LASTEXITCODE -ne 0) { throw "baseline grants failed" }

& $runSql "database/migrations/TASK_02_A12_FINAL_MIGRATION.sql"
& $runSql "database/migrations/V14_1_DBA_CLUSTER_ROLE_PROVISIONING.sql"

"GRANT zu_iso_scanner_service TO zu_iso_scanner_worker;" | & "$pgBin\psql.exe" -h 127.0.0.1 -p $port -U verify_dba -d zu_iso_test_db -v ON_ERROR_STOP=1
if ($LASTEXITCODE -ne 0) { throw "scanner service grant failed" }

& $runSql "database/migrations/V14_1_EXECUTABLE_PREFLIGHT_ASSERTIONS.sql"
& $runSql "database/migrations/V14_1_NON_CAP_EVIDENCE_AND_HISTORY_MIGRATION.sql"

@"
INSERT INTO public.trusted_security_scanner_identities (scanner_identity, bound_db_role, approved_scanner_name, is_active)
VALUES ('zu-clamav-daemon', 'zu_iso_scanner_worker', 'ClamAV', TRUE)
ON CONFLICT (scanner_identity) DO NOTHING;
"@ | & "$pgBin\psql.exe" -h 127.0.0.1 -p $port -U verify_dba -d zu_iso_test_db -v ON_ERROR_STOP=1
if ($LASTEXITCODE -ne 0) { throw "scanner registration failed" }

& $runSql "database/migrations/V14_1_EXECUTABLE_POSTFLIGHT_ASSERTIONS.sql"
& $runSql "database/migrations/V14_CAP_STAGE_AB_POST_V14_1_MIGRATION.sql"
& $runSql "database/migrations/DEV04_V1_SCOPE_POLICY_AND_REPORT_MIGRATION.sql"
& $runSql "database/migrations/DEV06_V1_AI_ADVISORY_TRACEABILITY_MIGRATION.sql"
& $runSql "database/migrations/DEV07_OFFICIAL_CHECKLIST_AND_REPORT_ALIGNMENT_MIGRATION.sql"
& $runSql "database/migrations/DEV08_OPERATIONAL_READINESS_AND_GATE_MIGRATION.sql"
& $runSql "database/migrations/DEV09_AUTHORIZATION_PROVENANCE_AND_CYCLE_MIGRATION.sql"
& $runSql "database/migrations/DEV09_1_PROVENANCE_BOUNDARY_HARDENING_MIGRATION.sql"
& $runSql "database/migrations/P2A_P0_SECURITY_REMEDIATION_MIGRATION.sql"
& $runSql "database/migrations/P2B_HEALTH_CENTER_SUBMISSION_MIGRATION.sql"
& $runSql "database/migrations/P2B_ADDENDUM_HC_REP_MANAGEMENT_MIGRATION.sql"

Write-Output "=== 7. GRANTING FULL RUNTIME PERMISSIONS TO TEST ROLES ==="
@"
GRANT USAGE ON SCHEMA public TO zu_iso_test_user;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO zu_iso_test_user;
GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA public TO zu_iso_test_user;
GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA public TO zu_iso_test_user;

GRANT SELECT, INSERT ON TABLE public.unit_submission_attachments TO zu_iso_test_user;
GRANT UPDATE (description, is_removed, removed_at_utc, removed_by_user_id, promoted_evidence_document_id, promoted_evidence_version_id, promoted_by_user_id, promoted_at_utc) ON TABLE public.unit_submission_attachments TO zu_iso_test_user;
GRANT SELECT ON TABLE public.unit_submission_attachment_scan_events TO zu_iso_test_user;
"@ | & "$pgBin\psql.exe" -h 127.0.0.1 -p $port -U verify_dba -d zu_iso_test_db -v ON_ERROR_STOP=1
if ($LASTEXITCODE -ne 0) { throw "runtime grants failed" }

Write-Output "=== 8. DISPOSABLE TEST DB READY ON PORT $port ==="
Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
Remove-Item Env:PGCLIENTENCODING -ErrorAction SilentlyContinue

