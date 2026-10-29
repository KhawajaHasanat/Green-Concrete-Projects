$ErrorActionPreference = "Stop"
$config = Get-Content "appsettings.json" | ConvertFrom-Json
$token = $config.WhatsApp.AccessToken
$phoneId = $config.WhatsApp.PhoneNumberId
$url = "https://graph.facebook.com/v21.0/$phoneId/messages"
$jsonPayload = [System.IO.File]::ReadAllText((Resolve-Path "test_welcome_payload.json").Path, [System.Text.Encoding]::UTF8)

Write-Host "Sending JSON to Meta API..." -ForegroundColor Cyan

try {
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($jsonPayload)
    $response = Invoke-RestMethod -Uri $url -Method Post -Body $bytes -ContentType "application/json; charset=utf-8" -Headers @{ "Authorization" = "Bearer $token" }
    Write-Host "Success! Meta API Response:" -ForegroundColor Green
    $response | ConvertTo-Json -Depth 5
} catch {
    Write-Host "Failed! Error details:" -ForegroundColor Red
    $_.ErrorDetails.Message
}
