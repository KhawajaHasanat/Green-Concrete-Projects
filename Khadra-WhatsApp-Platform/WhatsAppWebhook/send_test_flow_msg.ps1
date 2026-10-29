$ErrorActionPreference = "Stop"
$config = Get-Content "appsettings.json" | ConvertFrom-Json
$token = $config.WhatsApp.AccessToken
$phoneId = $config.WhatsApp.PhoneNumberId
$url = "https://graph.facebook.com/v21.0/$phoneId/messages"

$payload = @"
{
  "messaging_product": "whatsapp",
  "recipient_type": "individual",
  "to": "966558664650",
  "type": "interactive",
  "interactive": {
    "type": "list",
    "header": {
      "type": "text",
      "text": "Get Help"
    },
    "body": {
      "text": "Hi! We're here to help. Please choose a topic below to get started."
    },
    "footer": {
      "text": "Green Concrete Company CJSC"
    },
    "action": {
      "button": "Choose a topic",
      "sections": [
        {
          "title": "Support Topics",
          "rows": [
            {
              "id": "topic_orders_payments",
              "title": "Orders and payments",
              "description": "Questions about your order or invoice"
            },
            {
              "id": "topic_delivery",
              "title": "Delivery",
              "description": "Delivery timing or issues"
            },
            {
              "id": "topic_product_quality",
              "title": "Product quality",
              "description": "Concrete quality or specification concerns"
            },
            {
              "id": "topic_invoicing",
              "title": "Invoicing",
              "description": "Billing or documentation questions"
            },
            {
              "id": "topic_other",
              "title": "Other",
              "description": "Anything else we can help with"
            }
          ]
        }
      ]
    }
  }
}
"@

Write-Host "Sending Interactive List Message to $url"
try {
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($payload)
    $response = Invoke-RestMethod -Uri $url -Method Post -Body $bytes -ContentType "application/json; charset=utf-8" -Headers @{ "Authorization" = "Bearer $token" }
    Write-Host "Success! Meta API Response:" -ForegroundColor Green
    $response | ConvertTo-Json -Depth 5
} catch {
    Write-Host "Failed! Error details:" -ForegroundColor Red
    $_.ErrorDetails.Message
}
