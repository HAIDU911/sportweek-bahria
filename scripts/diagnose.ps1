# Explains WHY the site shows "Temporarily offline". Safe to run any time:  powershell -ExecutionPolicy Bypass -File scripts\diagnose.ps1
$api = 'http://localhost:5000'; $web = 'http://localhost:5173'; $ref = 'pgimmdvfvcbldmfevdfi'; $dbHost = "db.$ref.supabase.co"
function Show($ok, $msg, $hint) { if ($ok) { Write-Host "  [ OK ] $msg" -ForegroundColor Green } else { Write-Host "  [FAIL] $msg" -ForegroundColor Red; if ($hint) { Write-Host "         -> $hint" -ForegroundColor Yellow } } }
function Get-Safe($url, $headers) {
  try { $r = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 10 -Headers $headers; return @{ Code = [int]$r.StatusCode; Body = $r.Content } }
  catch {
    $code = 0; $body = ''
    if ($_.Exception.Response) { $code = [int]$_.Exception.Response.StatusCode; if ($_.ErrorDetails -and $_.ErrorDetails.Message) { $body = $_.ErrorDetails.Message } else { try { $body = (New-Object IO.StreamReader($_.Exception.Response.GetResponseStream())).ReadToEnd() } catch {} } }
    return @{ Code = $code; Body = $body }
  }
}
Write-Host "`n== Tools" -ForegroundColor Cyan
$dn = Get-Command dotnet -ErrorAction SilentlyContinue; Show ($null -ne $dn) ('.NET SDK: ' + $(if ($dn) { (& dotnet --version) } else { 'not found' })) 'Install .NET 8 SDK'
$nd = Get-Command node -ErrorAction SilentlyContinue; Show ($null -ne $nd) ('Node.js: ' + $(if ($nd) { (& node --version) } else { 'not found' })) 'Install Node LTS'

Write-Host "`n== Database host (what the API connects to)" -ForegroundColor Cyan
$aaaa = $null; $a = $null
try { $a = Resolve-DnsName $dbHost -Type A -ErrorAction Stop | Where-Object { $_.IPAddress } } catch {}
try { $aaaa = Resolve-DnsName $dbHost -Type AAAA -ErrorAction Stop | Where-Object { $_.IPAddress } } catch {}
Show ($null -ne $a -or $null -ne $aaaa) "DNS for $dbHost resolves (IPv4: $([bool]$a), IPv6: $([bool]$aaaa))" 'Check your internet connection'
if ($aaaa -and -not $a) {
  $t = Test-NetConnection -ComputerName $dbHost -Port 5432 -WarningAction SilentlyContinue
  Show $t.TcpTestSucceeded 'TCP 5432 reachable over IPv6' 'Your network has no IPv6 route. In Supabase: Connect -> Session pooler -> copy the host, then set Host=<that host> and Username=sportsweek_api.pgimmdvfvcbldmfevdfi in backend\Api\appsettings.Development.json'
}

Write-Host "`n== API  $api" -ForegroundColor Cyan
$h = Get-Safe "$api/health" $null
Show ($h.Code -eq 200) "GET /health -> $($h.Code)" 'The API is not running. Start it:  scripts\start-api.ps1  (watch that window for errors such as a missing setting)'
if ($h.Code -eq 200) {
  $r = Get-Safe "$api/health/ready" $null
  Show ($r.Code -eq 200) "GET /health/ready -> $($r.Code)  $($r.Body)" 'Read the "detail" above: "schema not migrated" = run supabase\setup\setup_all.sql in the Supabase SQL Editor; "unreachable" = connection string / IPv6 (see above) / password'
  $s = Get-Safe "$api/api/public/sports" $null
  Show ($s.Code -eq 200) "GET /api/public/sports -> $($s.Code)" 'Fix /health/ready first'
  $c = Get-Safe "$api/api/public/sports" @{ Origin = $web }
  Show ($c.Code -eq 200) 'CORS request from the site origin accepted' "Cors:Origins in appsettings.Development.json must contain $web"
}
Write-Host "`n== Site  $web" -ForegroundColor Cyan
$w = Get-Safe $web $null; Show ($w.Code -eq 200) "GET / -> $($w.Code)" 'Start the site:  scripts\start-web.ps1'
Write-Host "`nNote: the site shows 'Temporarily offline' whenever any check above fails. After fixing, reload the page.`n"
