<#
.SYNOPSIS
    Initializes the Production Native JSON Storage database for ZU-ISO-System with all 25 organizational units,
    ISO standards, official V2 audit catalogue, and complete university employee directory.
#>
param(
    [string]$StorageRoot = $(if ($env:ZU_JSON_STORAGE_ROOT) { $env:ZU_JSON_STORAGE_ROOT } else { Join-Path $env:LOCALAPPDATA "ZU-ISO-System\production-json-storage" }),
    [string]$InitialPassword = $(if ($env:ZU_PROD_BOOTSTRAP_PASSWORD) { $env:ZU_PROD_BOOTSTRAP_PASSWORD } else { "Zu@2026!IsoProd" }),
    [switch]$Reset
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$SecretsDir = Join-Path $env:LOCALAPPDATA "ZU-ISO-System"
$SecretsFile = Join-Path $SecretsDir "production-secrets.json"

New-Item -ItemType Directory -Force -Path $SecretsDir | Out-Null

if ($Reset -and (Test-Path $StorageRoot)) {
    Write-Host "Resetting existing Production Native JSON Storage at: $StorageRoot" -ForegroundColor Yellow
    Remove-Item -Path $StorageRoot -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $StorageRoot | Out-Null

function New-RandomBase64 {
    param([int]$ByteCount)
    $bytes = New-Object byte[] $ByteCount
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($bytes)
    $rng.Dispose()
    return [Convert]::ToBase64String($bytes)
}

if (-not (Test-Path $SecretsFile)) {
    $secrets = [ordered]@{
        generatedAtUtc = (Get-Date).ToUniversalTime().ToString("o")
        jwtSecretKey   = New-RandomBase64 -ByteCount 48
        aiServiceToken = New-RandomBase64 -ByteCount 32
    }
    $secrets | ConvertTo-Json -Depth 4 | Set-Content -Path $SecretsFile -Encoding UTF8
    Write-Host "Provisioned local Production secrets at: $SecretsFile" -ForegroundColor Green
} else {
    $secrets = Get-Content -Path $SecretsFile -Raw | ConvertFrom-Json
}

$env:ASPNETCORE_ENVIRONMENT = "Production"
$env:ZU_JSON_STORAGE_ROOT = $StorageRoot
$env:JWT_SECRET_KEY = if ($env:JWT_SECRET_KEY) { $env:JWT_SECRET_KEY } else { $secrets.jwtSecretKey }
$env:ZU_PROD_BOOTSTRAP_PASSWORD = $InitialPassword

Write-Host "Initializing Production Native JSON Storage at: $StorageRoot ..." -ForegroundColor Cyan
Push-Location (Join-Path $RepoRoot "backend")
try {
    & dotnet run --project "ZU.IsoSystem.Api\ZU.IsoSystem.Api.csproj" --no-launch-profile -- --init-production-db
    if ($LASTEXITCODE -ne 0) {
        throw "Production DB bootstrap failed with exit code $LASTEXITCODE"
    }
} finally {
    Pop-Location
}

Write-Host "Production Native JSON DB is ready at: $StorageRoot" -ForegroundColor Green
