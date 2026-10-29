# 💬 Khadra WhatsApp & Meta Cloud API Platform

Enterprise WhatsApp operations, Meta Cloud API webhook processor, AI chatbot, and support operations hub.

---

## 📦 Projects Structure
* **`WhatsAppWebhook`**: ASP.NET Core Webhook receiver on port `8010`. Handles Meta verification (`hub.verify_token`), incoming messages, status callbacks, interactive menus, and delivery updates.
* **`Khadra.Dashboard`**: Blazor Server management hub on port `8022` / `5350`. Features real-time live chat dialogue, 24-hour Meta billing window safeguard, and intelligent agent routing.

---

## ⚙️ Meta Cloud API Setup
Configure `WhatsAppWebhook\appsettings.json`:
```json
{
  "WhatsApp": {
    "VerifyToken": "YourVerifyToken",
    "AccessToken": "YourMetaCloudApiAccessToken",
    "PhoneNumberId": "YourPhoneNumberId",
    "BusinessAccountId": "YourBusinessAccountId"
  }
}
```

---

## 🚀 Running the Platform
1. **WhatsApp Webhook**:
   ```cmd
   cd WhatsAppWebhook
   dotnet run --launch-profile https
   ```
2. **Khadra Operations Dashboard**:
   ```cmd
   cd Khadra.Dashboard
   dotnet run --launch-profile http
   ```
   Navigate to: `http://localhost:5350/Khadra/login`
