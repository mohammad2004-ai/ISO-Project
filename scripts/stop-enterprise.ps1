<#
.SYNOPSIS
    Cleanly stops all ZU-ISO-System enterprise processes started by start-enterprise.ps1.
#>
$ErrorActionPreference = "SilentlyContinue"
$PidsFile = Join-Path $PSScriptRoot ".enterprise.pids.json"

if (-not (Test-Path $PidsFile)) {
    Write-Host "No active .enterprise.pids.json file found." -ForegroundColor Yellow
    exit 0
}

$state = Get-Content -Path $PidsFile -Raw | ConvertFrom-Json
foreach ($entry in $state.processes) {
    $procId = [int]$entry.pid
    if ($procId -gt 0) {
        $proc = Get-Process -Id $procId -ErrorAction SilentlyContinue
        if ($proc) {
            Write-Host "Stopping $($entry.name) (PID $procId)..." -ForegroundColor Cyan
            taskkill /PID $procId /T /F | Out-Null
        }
    }
}

Remove-Item -Force -Path $PidsFile -ErrorAction SilentlyContinue
Write-Host "All ZU-ISO-System enterprise services stopped." -ForegroundColor Green
