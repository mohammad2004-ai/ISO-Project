<#
.SYNOPSIS
    Unified enterprise launcher for ZU-ISO-System (Native JSON Storage + .NET 10 API + React Frontend + Local AI Service).
.DESCRIPTION
    Starts all ZU-ISO-System components with fail-closed configuration, Native JSON Storage isolation,
    and optional local Ollama + FastAPI AI Multi-Agent Service.
#>
param(
    [ValidateSet("Development", "Production")]
    [string]$Environment = "Production",
    [string]$StorageRoot = $(if ($env:ZU_JSON_STORAGE_ROOT) { $env:ZU_JSON_STORAGE_ROOT } elseif ($Environment -eq "Production") { Join-Path $env:LOCALAPPDATA "ZU-ISO-System\production-json-storage" } else { Join-Path $env:LOCALAPPDATA "ZU-ISO-System\json-storage" }),
    [string]$LocalModel = $(if ($env:ZU_LOCAL_MODEL) { $env:ZU_LOCAL_MODEL } else { "qwen3:4b-instruct" }),
    [switch]$SkipAi,
    [switch]$AllowDevSeed
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$PidsFile = Join-Path $PSScriptRoot ".enterprise.pids.json"
$LogsDir = Join-Path $RepoRoot "logs\enterprise"
$ProdSecretsFile = Join-Path $env:LOCALAPPDATA "ZU-ISO-System\production-secrets.json"
New-Item -ItemType Directory -Force -Path $LogsDir | Out-Null
New-Item -ItemType Directory -Force -Path $StorageRoot | Out-Null

$prodSecrets = $null
if ($Environment -eq "Production" -and (Test-Path $ProdSecretsFile)) {
    $prodSecrets = Get-Content -Path $ProdSecretsFile -Raw | ConvertFrom-Json
}

# 1. Resolve or generate ephemeral internal service token & JWT secret
$aiToken = $env:ZU_AI_SERVICE_TOKEN
if ([string]::IsNullOrWhiteSpace($aiToken) -and $prodSecrets -and $prodSecrets.aiServiceToken) {
    $aiToken = $prodSecrets.aiServiceToken
}
if ([string]::IsNullOrWhiteSpace($aiToken)) {
    if ($Environment -eq "Production") {
        throw "FATAL: ZU_AI_SERVICE_TOKEN must be provisioned explicitly in Production (or run .\scripts\init-production-db.ps1 first)."
    }
    $bytes = New-Object byte[] 24
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($bytes)
    $rng.Dispose()
    $aiToken = [Convert]::ToBase64String($bytes)
}

$jwtSecret = $env:JWT_SECRET_KEY
if ([string]::IsNullOrWhiteSpace($jwtSecret) -and $prodSecrets -and $prodSecrets.jwtSecretKey) {
    $jwtSecret = $prodSecrets.jwtSecretKey
}
if ([string]::IsNullOrWhiteSpace($jwtSecret)) {
    if ($Environment -eq "Production") {
        throw "FATAL: JWT_SECRET_KEY (min 32 bytes) must be provisioned explicitly in Production (or run .\scripts\init-production-db.ps1 first)."
    }
    $bytes = New-Object byte[] 32
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($bytes)
    $rng.Dispose()
    $jwtSecret = [Convert]::ToBase64String($bytes)
}

$startedPids = [ordered]@{
    startedAtUtc = (Get-Date).ToUniversalTime().ToString("o")
    environment  = $Environment
    storageRoot  = $StorageRoot
    processes    = @()
}

function Wait-HttpOk {
    param([string]$Url, [int]$TimeoutSeconds = 45, [hashtable]$Headers = @{})
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        try {
            $resp = Invoke-WebRequest -Uri $Url -Headers $Headers -TimeoutSec 3 -UseBasicParsing
            if ($resp.StatusCode -ge 200 -and $resp.StatusCode -lt 300) {
                return $true
            }
        } catch {}
        Start-Sleep -Milliseconds 800
    }
    return $false
}

# 2. Optional AI Service + Ollama
$aiEnabled = $false
if (-not $SkipAi) {
    $aiPython = Join-Path $RepoRoot "ai-service\.venv\Scripts\python.exe"
    $ollamaExe = Join-Path $env:LOCALAPPDATA "Programs\Ollama\ollama.exe"
    if (-not (Test-Path $ollamaExe)) {
        $cmd = Get-Command ollama -ErrorAction SilentlyContinue
        if ($cmd) { $ollamaExe = $cmd.Source } else { $ollamaExe = $null }
    }

    if ($ollamaExe -and -not (Wait-HttpOk -Url "http://127.0.0.1:11434/api/tags" -TimeoutSeconds 2)) {
        Write-Host "[1/4] Starting headless Ollama server on 127.0.0.1:11434..." -ForegroundColor Cyan
        $env:OLLAMA_HOST = "127.0.0.1:11434"
        $ollamaProc = Start-Process -FilePath $ollamaExe -ArgumentList "serve" `
            -RedirectStandardOutput (Join-Path $LogsDir "ollama.out.log") `
            -RedirectStandardError (Join-Path $LogsDir "ollama.err.log") `
            -PassThru -WindowStyle Hidden
        $startedPids.processes += @{ name = "ollama"; pid = $ollamaProc.Id }
        if (-not (Wait-HttpOk -Url "http://127.0.0.1:11434/api/tags" -TimeoutSeconds 20)) {
            Write-Warning "Ollama did not become ready within 20s; continuing without live LLM inference."
        }
    }

    if (Test-Path $aiPython) {
        Write-Host "[2/4] Starting ZU-AuditIntel AI Service on 127.0.0.1:8001 (model: $LocalModel)..." -ForegroundColor Cyan
        $env:ZU_API_HOST = "127.0.0.1"
        $env:ZU_API_PORT = "8001"
        $env:ZU_OLLAMA_HOST = "http://127.0.0.1:11434"
        $env:ZU_LOCAL_MODEL = $LocalModel
        $env:ZU_LLM_TIMEOUT = "90"
        $env:ZU_ANALYSIS_TIMEOUT_SECONDS = "240"
        $env:ZU_ENABLE_CLOUD_API = "false"
        $env:ZU_AI_SERVICE_TOKEN = $aiToken

        $aiProc = Start-Process -FilePath $aiPython -ArgumentList "-m", "src.api", "--host", "127.0.0.1", "--port", "8001" `
            -WorkingDirectory (Join-Path $RepoRoot "ai-service") `
            -RedirectStandardOutput (Join-Path $LogsDir "ai-service.out.log") `
            -RedirectStandardError (Join-Path $LogsDir "ai-service.err.log") `
            -PassThru -WindowStyle Hidden
        $startedPids.processes += @{ name = "ai-service"; pid = $aiProc.Id }

        if (Wait-HttpOk -Url "http://127.0.0.1:8001/health" -TimeoutSeconds 30 -Headers @{ "X-ZU-AI-Service-Token" = $aiToken }) {
            $aiEnabled = $true
            Write-Host "    AI Service healthy on http://127.0.0.1:8001" -ForegroundColor Green
        } else {
            Write-Warning "AI Service did not respond on /health; Backend will run with AI advisory disabled."
        }
    }
}

# 3. .NET 10 Backend API (Native JSON Storage)
Write-Host "[3/4] Starting ZU.IsoSystem.Api (.NET 10 + Native JSON Storage) on http://127.0.0.1:5299..." -ForegroundColor Cyan
$env:ASPNETCORE_ENVIRONMENT = $Environment
$env:ASPNETCORE_URLS = "http://127.0.0.1:5299"
$env:ZU_JSON_STORAGE_ROOT = $StorageRoot
$env:JWT_SECRET_KEY = $jwtSecret
$env:AiServiceSettings__Enabled = $(if ($aiEnabled) { "true" } else { "false" })
$env:AiServiceSettings__BaseUrl = $(if ($aiEnabled) { "http://127.0.0.1:8001" } else { "" })
$env:AiServiceSettings__ServiceToken = $aiToken
if ($Environment -eq "Production") {
    $env:AllowedHosts = "iso.zu.edu.jo;localhost;127.0.0.1"
    $env:HostingSecurity__EnforceHttpsRedirection = "false"
    $env:CorsSettings__AllowedOrigins__0 = "http://127.0.0.1:5173"
    $env:CorsSettings__AllowedOrigins__1 = "http://localhost:5173"
} elseif ($Environment -eq "Development" -and ($AllowDevSeed -or $true)) {
    $env:ZU_ALLOW_DEV_USER_SEED = "true"
}

$backendProc = Start-Process -FilePath "dotnet" `
    -ArgumentList "run", "--project", "ZU.IsoSystem.Api\ZU.IsoSystem.Api.csproj", "--no-launch-profile" `
    -WorkingDirectory (Join-Path $RepoRoot "backend") `
    -RedirectStandardOutput (Join-Path $LogsDir "backend.out.log") `
    -RedirectStandardError (Join-Path $LogsDir "backend.err.log") `
    -PassThru -WindowStyle Hidden
$startedPids.processes += @{ name = "backend"; pid = $backendProc.Id }

if (-not (Wait-HttpOk -Url "http://127.0.0.1:5299/api/v1/health" -TimeoutSeconds 60)) {
    $startedPids | ConvertTo-Json -Depth 4 | Set-Content -Path $PidsFile -Encoding UTF8
    throw "Backend failed to pass /api/v1/health within 60s. Check $LogsDir\backend.err.log"
}
Write-Host "    Backend API healthy on http://127.0.0.1:5299" -ForegroundColor Green

# 4. React Frontend
Write-Host "[4/4] Starting ZU-ISO-System Frontend on http://127.0.0.1:5173..." -ForegroundColor Cyan
$env:VITE_API_PROXY_TARGET = "http://127.0.0.1:5299"
if ($Environment -eq "Production" -and -not (Test-Path (Join-Path $RepoRoot "frontend\dist\index.html"))) {
    Write-Host "    Building production frontend bundle (frontend/dist)..." -ForegroundColor Yellow
    Push-Location (Join-Path $RepoRoot "frontend")
    try {
        & npm run build
        if ($LASTEXITCODE -ne 0) { throw "Frontend production build failed." }
    } finally {
        Pop-Location
    }
}
$feCmd = if ($Environment -eq "Production") { "npx vite preview --host 127.0.0.1 --port 5173 --strictPort" } else { "npx vite --host 127.0.0.1 --port 5173 --strictPort" }
$feProc = Start-Process -FilePath "powershell.exe" -ArgumentList "-NoProfile", "-Command", $feCmd `
    -WorkingDirectory (Join-Path $RepoRoot "frontend") `
    -RedirectStandardOutput (Join-Path $LogsDir "frontend.out.log") `
    -RedirectStandardError (Join-Path $LogsDir "frontend.err.log") `
    -PassThru -WindowStyle Hidden
$startedPids.processes += @{ name = "frontend"; pid = $feProc.Id }

if (-not (Wait-HttpOk -Url "http://127.0.0.1:5173" -TimeoutSeconds 30)) {
    $startedPids | ConvertTo-Json -Depth 4 | Set-Content -Path $PidsFile -Encoding UTF8
    throw "Frontend failed to respond on http://127.0.0.1:5173"
}

$startedPids | ConvertTo-Json -Depth 4 | Set-Content -Path $PidsFile -Encoding UTF8
Write-Host "`nZU-ISO-System Enterprise Stack is READY:" -ForegroundColor Green
Write-Host "  Frontend : http://127.0.0.1:5173"
Write-Host "  Backend  : http://127.0.0.1:5299/api/v1/health"
Write-Host "  AI API   : $(if ($aiEnabled) { 'http://127.0.0.1:8001/health' } else { 'Disabled' })"
Write-Host "  Storage  : $StorageRoot"
Write-Host "  Stop cmd : .\scripts\stop-enterprise.ps1"
