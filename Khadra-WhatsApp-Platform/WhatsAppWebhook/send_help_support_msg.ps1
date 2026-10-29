$ErrorActionPreference = "Stop"
$config = Get-Content "appsettings.json" | ConvertFrom-Json
$token = $config.WhatsApp.AccessToken
$phoneId = $config.WhatsApp.PhoneNumberId
$url = "https://graph.facebook.com/v21.0/$phoneId/messages"

# Note: Ensure you have created a template named 'help_and_support' in Meta Business Manager
# and attached your Flow to a button in that template!

$payload = @"
{
    "messaging_product": "whatsapp",
    "to": "966558664650",
    
    "type": "template",
    "template": {
        "name": "help_and_support",
        "language": {
            "code": "en"
        },
        "components": [
            {
                "type": "button",
                "sub_type": "flow",
                "index": "0",
                "parameters": [
                    {
                        "type": "action",
                        "action": {
                            "flow_token": "help_support_token_123"
                        }
                    }
                ]
            }
        ]
    }
}
"@

Write-Host "Sending Template Message to $url"
try {
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($payload)
    $response = Invoke-RestMethod -Uri $url -Method Post -Body $bytes -ContentType "application/json; charset=utf-8" -Headers @{ "Authorization" = "Bearer $token" }
    Write-Host "Success! Meta API Response:" -ForegroundColor Green
    $response | ConvertTo-Json -Depth 5
} catch {
    Write-Host "Failed! Error details:" -ForegroundColor Red
    $_.ErrorDetails.Message
}
