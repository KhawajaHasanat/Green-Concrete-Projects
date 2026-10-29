@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command ^
"& { ^
$ErrorActionPreference = 'SilentlyContinue'; ^
$host.UI.RawUI.WindowTitle = 'Green Concrete - System Health Check'; ^
^
Write-Host ''; ^
Write-Host '══════════════════════════════════════════════════════' -ForegroundColor Cyan; ^
Write-Host '   GREEN CONCRETE  -  WhatsApp System Health Check' -ForegroundColor Cyan; ^
Write-Host '══════════════════════════════════════════════════════' -ForegroundColor Cyan; ^
Write-Host ''; ^
^
$issues = @(); ^
$ok = @(); ^
^
# ── Read appsettings.json ──────────────────────────────────────────────── ^
$settingsPath = '%~dp0appsettings.json'; ^
if (-not (Test-Path $settingsPath)) { ^
    Write-Host '[FATAL] appsettings.json not found at: ' $settingsPath -ForegroundColor Red; ^
    pause; exit 1; ^
} ^
$cfg = Get-Content $settingsPath -Raw | ConvertFrom-Json; ^
$connStr    = $cfg.ConnectionStrings.DefaultConnection; ^
$appId      = $cfg.WhatsApp.AppId; ^
$phoneNumId = $cfg.WhatsApp.PhoneNumberId; ^
$bizAccId   = $cfg.WhatsApp.BusinessAccountId; ^
$phoneNum   = $cfg.WhatsApp.PhoneNumber; ^
$token      = $cfg.WhatsApp.AccessToken; ^
$apiVersion = $cfg.WhatsApp.ApiVersion; ^
$webhookUrl = $cfg.WhatsApp.WebhookUrl; ^
$apiPort    = 5050; ^
^
Write-Host '[INFO] Settings loaded from appsettings.json' -ForegroundColor DarkGray; ^
Write-Host ''; ^
^
# ══════════════════════════════════════════════════════ ^
# CHECK 1 — SQL Server / LocalDB Connection ^
# ══════════════════════════════════════════════════════ ^
Write-Host '[1/5] SQL Server Connection ...' -ForegroundColor Yellow; ^
try { ^
    $conn = New-Object System.Data.SqlClient.SqlConnection($connStr); ^
    $conn.Open(); ^
    $cmd = $conn.CreateCommand(); ^
    $cmd.CommandText = 'SELECT DB_NAME()'; ^
    $dbName = $cmd.ExecuteScalar(); ^
    $conn.Close(); ^
    Write-Host '      OK  Connected to database: ' $dbName -ForegroundColor Green; ^
    $ok += 'SQL Server connected (DB: ' + $dbName + ')'; ^
} catch { ^
    $msg = $_.Exception.Message -replace \"`r`n\",\" \"; ^
    Write-Host '      FAIL  Cannot connect to SQL Server' -ForegroundColor Red; ^
    Write-Host '            ' $msg -ForegroundColor DarkRed; ^
    $issues += 'SQL Server: ' + $msg; ^
} ^
Write-Host ''; ^
^
# ══════════════════════════════════════════════════════ ^
# CHECK 2 — .NET API Running on Port 5050 ^
# ══════════════════════════════════════════════════════ ^
Write-Host '[2/5] .NET API on port' $apiPort '...' -ForegroundColor Yellow; ^
try { ^
    $r = Invoke-WebRequest -Uri \"http://localhost:$apiPort/swagger/v1/swagger.json\" -UseBasicParsing -TimeoutSec 5 -ErrorAction Stop; ^
    $swagger = $r.Content | ConvertFrom-Json; ^
    $apiTitle = $swagger.info.title; ^
    Write-Host '      OK  API is running -' $apiTitle -ForegroundColor Green; ^
    $ok += '.NET API running on port ' + $apiPort; ^
} catch { ^
    Write-Host '      FAIL  API not reachable on http://localhost:' $apiPort -ForegroundColor Red; ^
    Write-Host '            Is dotnet run running? Check if the process is started.' -ForegroundColor DarkRed; ^
    $issues += '.NET API not running on port ' + $apiPort + ' - start with: dotnet run --project WhatsAppWebhook.csproj'; ^
} ^
Write-Host ''; ^
^
# ══════════════════════════════════════════════════════ ^
# CHECK 3 — Meta Access Token + App ID ^
# ══════════════════════════════════════════════════════ ^
Write-Host '[3/5] Meta Access Token and App ID ...' -ForegroundColor Yellow; ^
Add-Type -AssemblyName System.Net.Http; ^
$client = New-Object System.Net.Http.HttpClient; ^
$client.Timeout = [TimeSpan]::FromSeconds(15); ^
$client.DefaultRequestHeaders.Add('Authorization', 'Bearer ' + $token); ^
try { ^
    $res = $client.GetAsync('https://graph.facebook.com/v21.0/me').Result; ^
    $body = $res.Content.ReadAsStringAsync().Result | ConvertFrom-Json; ^
    if ($res.IsSuccessStatusCode) { ^
        Write-Host '      OK  Token valid. Authenticated as:' $body.name -ForegroundColor Green; ^
        $ok += 'Meta Access Token is valid (user: ' + $body.name + ')'; ^
        # Verify App ID ^
        if ($body.id -ne $null) { ^
            Write-Host '      INFO App ID in config:' $appId -ForegroundColor DarkGray; ^
        } ^
    } else { ^
        $errMsg = $body.error.message; ^
        Write-Host '      FAIL  Token invalid or expired' -ForegroundColor Red; ^
        Write-Host '            ' $errMsg -ForegroundColor DarkRed; ^
        $issues += 'Meta Token: ' + $errMsg + ' - generate new token from Meta Developer Console'; ^
    } ^
} catch { ^
    $msg = $_.Exception.Message; ^
    Write-Host '      FAIL  Could not reach Meta API (network/internet issue?)' -ForegroundColor Red; ^
    $issues += 'Meta API unreachable: ' + $msg; ^
} ^
Write-Host ''; ^
^
# ══════════════════════════════════════════════════════ ^
# CHECK 4 — Phone Number ID + Phone Number + WABA ^
# ══════════════════════════════════════════════════════ ^
Write-Host '[4/5] Phone Number ID, Phone Number, WhatsApp Status ...' -ForegroundColor Yellow; ^
try { ^
    $url = 'https://graph.facebook.com/' + $apiVersion + '/' + $phoneNumId + '?fields=display_phone_number,verified_name,quality_rating,status,name_status'; ^
    $res2 = $client.GetAsync($url).Result; ^
    $body2 = $res2.Content.ReadAsStringAsync().Result | ConvertFrom-Json; ^
    if ($res2.IsSuccessStatusCode) { ^
        $dispPhone  = $body2.display_phone_number; ^
        $verName    = $body2.verified_name; ^
        $status     = $body2.status; ^
        $quality    = $body2.quality_rating; ^
        Write-Host '      OK  Phone Number ID:' $phoneNumId -ForegroundColor Green; ^
        Write-Host '          Display Number  :' $dispPhone -ForegroundColor Green; ^
        Write-Host '          Verified Name   :' $verName -ForegroundColor Green; ^
        Write-Host '          Status          :' $status -ForegroundColor $(if ($status -eq 'CONNECTED') { 'Green' } else { 'Red' }); ^
        Write-Host '          Quality Rating  :' $quality -ForegroundColor $(if ($quality -eq 'GREEN') { 'Green' } else { 'Yellow' }); ^
        $ok += 'Phone Number ID valid (' + $dispPhone + ' | ' + $status + ')'; ^
        if ($status -ne 'CONNECTED') { ^
            $issues += 'Phone Number status is ' + $status + ' (expected CONNECTED) - check Meta Business Suite'; ^
        } ^
        if ($quality -ne 'GREEN') { ^
            $issues += 'Phone quality rating is ' + $quality + ' - avoid sending too many messages too fast'; ^
        } ^
    } else { ^
        $errMsg2 = $body2.error.message; ^
        Write-Host '      FAIL  Phone Number ID is wrong or not found' -ForegroundColor Red; ^
        Write-Host '            ' $errMsg2 -ForegroundColor DarkRed; ^
        $issues += 'Phone Number ID (' + $phoneNumId + '): ' + $errMsg2; ^
    } ^
} catch { ^
    Write-Host '      FAIL  Could not check Phone Number ID' -ForegroundColor Red; ^
    $issues += 'Phone Number ID check failed: ' + $_.Exception.Message; ^
} ^
Write-Host ''; ^
^
# ══════════════════════════════════════════════════════ ^
# CHECK 5 — Webhook / ngrok URL reachable ^
# ══════════════════════════════════════════════════════ ^
Write-Host '[5/5] Webhook URL (ngrok) reachable ...' -ForegroundColor Yellow; ^
$baseWebhook = $webhookUrl -replace '/webhook',''; ^
try { ^
    $res3 = $client.GetAsync($baseWebhook).Result; ^
    if ($res3.StatusCode -le 404) { ^
        Write-Host '      OK  ngrok tunnel is UP:' $webhookUrl -ForegroundColor Green; ^
        $ok += 'ngrok tunnel reachable: ' + $webhookUrl; ^
    } else { ^
        Write-Host '      WARN  ngrok responded with HTTP' ([int]$res3.StatusCode) -ForegroundColor Yellow; ^
        $issues += 'ngrok URL returned HTTP ' + [int]$res3.StatusCode + ' - check ngrok is running'; ^
    } ^
} catch { ^
    Write-Host '      FAIL  ngrok not reachable:' $webhookUrl -ForegroundColor Red; ^
    Write-Host '            Start ngrok with: ngrok http --domain=pineal-gennie-unmilitaristically.ngrok-free.dev 5050' -ForegroundColor DarkRed; ^
    $issues += 'ngrok tunnel DOWN (' + $webhookUrl + ') - run: ngrok http --domain=pineal-gennie-unmilitaristically.ngrok-free.dev 5050'; ^
} ^
^
$client.Dispose(); ^
Write-Host ''; ^
^
# ══════════════════════════════════════════════════════ ^
# FINAL SUMMARY ^
# ══════════════════════════════════════════════════════ ^
Write-Host '══════════════════════════════════════════════════════' -ForegroundColor Cyan; ^
Write-Host '   SUMMARY' -ForegroundColor Cyan; ^
Write-Host '══════════════════════════════════════════════════════' -ForegroundColor Cyan; ^
Write-Host ''; ^
Write-Host ('{0}/{1} checks passed' -f $ok.Count, ($ok.Count + $issues.Count)) -ForegroundColor $(if ($issues.Count -eq 0) { 'Green' } else { 'Yellow' }); ^
Write-Host ''; ^
^
if ($ok.Count -gt 0) { ^
    Write-Host 'PASSED:' -ForegroundColor Green; ^
    foreach ($item in $ok) { Write-Host '  + ' $item -ForegroundColor Green } ^
    Write-Host ''; ^
} ^
^
if ($issues.Count -eq 0) { ^
    Write-Host '  No issues found. Everything is connected and working!' -ForegroundColor Green; ^
} else { ^
    Write-Host 'ISSUES FOUND:' -ForegroundColor Red; ^
    $i = 1; ^
    foreach ($issue in $issues) { ^
        Write-Host ('  [{0}] {1}' -f $i, $issue) -ForegroundColor Red; ^
        $i++; ^
    } ^
} ^
^
Write-Host ''; ^
Write-Host '══════════════════════════════════════════════════════' -ForegroundColor Cyan; ^
Write-Host ''; ^
}"
pause
