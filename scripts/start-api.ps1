# Starts the ASP.NET Core 8 API on http://localhost:5000  (run from anywhere)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location (Join-Path $root 'backend')

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
  Write-Host 'The .NET 8 SDK was not found. Install it from https://dotnet.microsoft.com/download/dotnet/8.0 and reopen this window.' -ForegroundColor Red; exit 1
}
if (-not (Test-Path 'Api\appsettings.Development.json')) {
  Write-Host 'Missing backend\Api\appsettings.Development.json (your Supabase + role settings). See docs\LOCAL_SETUP.md step 3.' -ForegroundColor Red; exit 1
}
Write-Host 'Restoring packages...' -ForegroundColor Cyan
dotnet restore
Write-Host 'Starting API on http://localhost:5000  (Ctrl+C to stop). Check http://localhost:5000/health/ready' -ForegroundColor Cyan
dotnet run --project Api
