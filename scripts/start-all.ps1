# Opens the API and the site in two windows, then runs the diagnosis.
#   powershell -ExecutionPolicy Bypass -File scripts\start-all.ps1
$here = $PSScriptRoot
Start-Process powershell -ArgumentList '-NoExit','-ExecutionPolicy','Bypass','-File',"`"$here\start-api.ps1`""
Start-Process powershell -ArgumentList '-NoExit','-ExecutionPolicy','Bypass','-File',"`"$here\start-web.ps1`""
Write-Host 'Waiting 25 seconds for both servers to start, then checking...' -ForegroundColor Cyan
Start-Sleep -Seconds 25
& "$here\diagnose.ps1"
