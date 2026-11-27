<#
.SYNOPSIS
    Creates a timestamped ZIP backup of the Native JSON Storage directory outside the Git repository.
#>
param(
    [string]$StorageRoot = $(if ($env:ZU_JSON_STORAGE_ROOT) { $env:ZU_JSON_STORAGE_ROOT } else { Join-Path $env:LOCALAPPDATA "ZU-ISO-System\json-storage" }),
    [string]$BackupDir = $(Join-Path $env:LOCALAPPDATA "ZU-ISO-System\backups")
)

$ErrorActionPreference = "Stop"
if (-not (Test-Path $StorageRoot)) {
    throw "Native JSON storage directory not found: $StorageRoot"
}

New-Item -ItemType Directory -Force -Path $BackupDir | Out-Null
$timestamp = (Get-Date).ToUniversalTime().ToString("yyyyMMddTHHmmssZ")
$archivePath = Join-Path $BackupDir "zu-iso-json-backup-$timestamp.zip"

Compress-Archive -Path (Join-Path $StorageRoot "*") -DestinationPath $archivePath -CompressionLevel Optimal
Write-Host "Backup created: $archivePath" -ForegroundColor Green
