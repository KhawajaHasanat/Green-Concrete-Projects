$config = Get-Content "appsettings.json" | ConvertFrom-Json
$token = $config.WhatsApp.AccessToken
$wabaId = $config.WhatsApp.BusinessAccountId
$url = "https://graph.facebook.com/v21.0/$wabaId/message_templates?name=greenconcrete_welcome"

try {
    $response = Invoke-RestMethod -Uri $url -Method Get -Headers @{ "Authorization" = "Bearer $token" }
    $response | ConvertTo-Json -Depth 10
} catch {
    Write-Host "Failed!"
    $_.ErrorDetails.Message
}
