# Starts the React site on http://localhost:5173
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location (Join-Path $root 'frontend')

if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
  Write-Host 'Node.js was not found. Install the LTS version from https://nodejs.org and reopen this window.' -ForegroundColor Red; exit 1
}
if (-not (Test-Path '.env.local')) {
  Write-Host 'Missing frontend\.env.local (Supabase URL + key + API URL). See docs\LOCAL_SETUP.md step 3.' -ForegroundColor Red; exit 1
}
if (-not (Test-Path 'node_modules')) { Write-Host 'Installing packages (first run only)...' -ForegroundColor Cyan; npm install }
Write-Host 'Starting site on http://localhost:5173  (Ctrl+C to stop)' -ForegroundColor Cyan
npm run dev
