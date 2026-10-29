# 🏢 Green Concrete CRM & Telephony Suite

The primary sales management, customer relationships, quotations, and conversational telephony platform.

---

## 📦 Projects Structure

* **`CRM.Web`** (Blazor Server): Interactive frontend on port `7200` (HTTPS) / `5200` (HTTP).
* **`CRM.Api`** (ASP.NET Core Web API): REST endpoints and Hangfire jobs on port `7100` (HTTPS) / `5100` (HTTP).
* **`CRM.Data`**: Entity Framework Core & Dapper repository layer connecting to `CRMLeads`.
* **`CRM.Jobs`**: Hangfire background recurring sync workers.
* **`CRM.Shared`**: Shared DTOs, Enums, and domain interfaces.
* **`telephony_daemon.py`**: Python WebRTC PBX VoIP dialer, DTMF detector, and Gemini AI voice agent on port `5300`.

---

## 🚀 Starting the Services
Double-click **`Start_Application.bat`** or launch manually:

1. **CRM.Api**:
   ```cmd
   dotnet run --project CRM.Api --launch-profile https
   ```
2. **CRM.Web**:
   ```cmd
   dotnet run --project CRM.Web --launch-profile https
   ```
3. **Telephony Daemon**:
   ```cmd
   python "CRM.Web\Modules\Telephony\telephony_daemon.py"
   ```
