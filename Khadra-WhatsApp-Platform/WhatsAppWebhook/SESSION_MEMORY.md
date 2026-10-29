# 📋 SESSION MEMORY — WhatsApp Webhook API Project
> Last Updated: 2026-08-05 | 10:45 AM (UTC+3, Riyadh)
> Project Path: `d:\ERP\AI Whatsapp\AI Whatsapp`

---

## ✅ WHAT WAS BUILT (Complete Project Overview)

### Project Name: `WhatsAppWebhook`
- **Type**: ASP.NET Core 8 Web API
- **Purpose**: WhatsApp Business messaging backend using Meta (Facebook) Cloud API
- **Port**: `http://localhost:5050`
- **Swagger UI**: `http://localhost:5050/swagger`
- **Public Webhook (via ngrok)**: `https://pineal-gennie-unmilitaristically.ngrok-free.dev/webhook`

---

## 📁 Project Structure

```
d:\ERP\AI Whatsapp\AI Whatsapp\
│
├── Controllers\
│   ├── WebhookController.cs       ← Receives incoming WhatsApp messages from Meta
│   └── SendMessageController.cs   ← API to send text/template messages
│
├── Services\
│   ├── IWhatsAppService.cs        ← Interface definition
│   └── WhatsAppService.cs         ← HTTP client calling graph.facebook.com
│
├── Models\
│   ├── Contact.cs                 ← Contact entity
│   ├── Message.cs                 ← Message entity
│   └── WebhookPayload.cs          ← Deserialize incoming Meta webhook JSON
│
├── Data\
│   └── AppDbContext.cs            ← EF Core DB context (Contacts + Messages tables)
│
├── SQL\
│   └── CreateTables.sql           ← Run this MANUALLY in SSMS to create DB tables
│
├── docs\
│   ├── index.html                 ← Meta App homepage (compliance)
│   ├── privacy-policy.html        ← Required by Meta
│   ├── terms.html                 ← Required by Meta
│   └── data-deletion.html         ← Required by Meta
│
├── Program.cs                     ← App startup + DI configuration
├── appsettings.json               ← All credentials & config (see below)
├── WhatsAppWebhook.csproj         ← .NET 8 project file
├── run.bat                        ← Simple launcher (API only)
├── start-all.bat                  ← NEW: launches API + ngrok together
└── SESSION_MEMORY.md              ← This file (in project root)
```

---

## ⚙️ Configuration (appsettings.json)

| Key | Value |
|-----|-------|
| `WhatsApp:AppId` | `800960492990408` |
| `WhatsApp:PhoneNumberId` | `1166557676549329` |
| `WhatsApp:BusinessAccountId` | `9747648289316753` |
| `WhatsApp:PhoneNumber` | `966115062541` (Saudi Arabia) |
| `WhatsApp:AccessToken` | *(long token — stored in appsettings.json)* |
| `WhatsApp:VerifyToken` | `GreenConcrete@786` |
| `WhatsApp:ApiVersion` | `v21.0` |
| `AutoReply:Enabled` | `true` |
| `AutoReply:TemplateName` | `language` ← **current active auto-reply template** |
| `AutoReply:TemplateLanguage` | `en_US` |
| `DB ConnectionString` | `Server=(localdb)\mssqllocaldb;Database=WhatsAppDb` |

---

## 🔌 API Endpoints

| Method | URL | Description |
|--------|-----|-------------|
| `GET` | `/webhook` | Meta verification handshake |
| `POST` | `/webhook` | Receive incoming WhatsApp messages |
| `POST` | `/send-message` | Send text to one number |
| `POST` | `/send-message/bulk` | Send text to many numbers |
| `POST` | `/send-message/template` | Send approved template to one number |
| `POST` | `/send-message/template/bulk` | Bulk template send |
| `GET` | `/send-message/contacts` | List all contacts in DB |
| `GET` | `/send-message/history/{phoneNumber}` | Message history for a contact |

---

## 🗄️ Database Setup

- **DB Engine**: SQL Server LocalDB (no separate SQL Server install needed)
- **Database Name**: `WhatsAppDb`
- **Tables**: `Contacts`, `Messages`
- **No EF Migrations** — tables created manually via SQL script

### ⚠️ TO CREATE THE DATABASE (MUST DO BEFORE FIRST RUN):
```
1. Open SSMS (SQL Server Management Studio)
2. Connect to: (localdb)\mssqllocaldb
3. Open file: d:\ERP\AI Whatsapp\AI Whatsapp\SQL\CreateTables.sql
4. Press F5 to Execute
5. You should see: ✅ WhatsApp Database setup complete!
```

---

## 🚀 How to Run the API

### Option A — Simple (API only):
```
Double-click: run.bat
```

### Option B — Full (API + ngrok tunnel):
```
Double-click: start-all.bat
```

### Option C — PowerShell:
```powershell
cd "d:\ERP\AI Whatsapp\AI Whatsapp"
dotnet run
```

---

## ❌ KNOWN ERROR ENCOUNTERED (2026-07-29)

**Error**: SQL Server connection failure when receiving a webhook message.

```
Error Number:-1983577846, State:0, Class:20
ClientConnectionId: 00000000-0000-0000-0000-000000000000
```

**Root Cause**: The SQL LocalDB database (WhatsAppDb) does NOT exist yet.
The tables (Contacts, Messages) have not been created.

**Fix (TODO for next session)**:
```
→ Run the SQL script: SQL\CreateTables.sql in SSMS
→ Connect to: (localdb)\mssqllocaldb
→ Execute the script
→ Then restart the API
```

**Alternative Fix**: If LocalDB is not installed, change the connection string in
appsettings.json to point to a full SQL Server instance.

---

## 📋 META APPROVED TEMPLATES (Saved 2026-07-29)

| Template Name | Category | Language | Status | Notes |
|---------------|----------|----------|--------|-------|
| `language` | Marketing | English (US) | ✅ Active | **Current auto-reply template** |
| `welcome_01` | Marketing | English | ✅ Active | 3 msgs sent, 100% read rate |
| `feedback_survey_form_1` | Utility | English (US) | ✅ Active | Survey/feedback form |
| `hello_world` | Utility | English (US) | ✅ Active | Meta default template, 1 msg |

> ⚠️ **Only use templates listed above** — do not invent template names.
> To switch auto-reply template: update `AutoReply:TemplateName` in `appsettings.json` and restart API.

---

## 📅 SESSION LOG

### Session 1 — 2026-07-26 (Saturday)
- ✅ Explored and understood the full project structure
- ✅ Explained all controllers, services, models, DB context
- ✅ Documented all API endpoints and their purpose
- ✅ Created start-all.bat — launches API + ngrok together in 2 windows
- ✅ Provided all run commands (bat files + PowerShell)
- ✅ Provided example JSON request bodies for Postman/curl

### Session 2 — 2026-07-29 (Tuesday) — Morning
- ✅ Created this SESSION_MEMORY.md file
- ⚠️ Identified DB error: LocalDB tables not yet created
- 🔜 Next action: Run SQL\CreateTables.sql in SSMS to fix the DB issue

### Session 4 — 2026-08-02 (Sunday) — Interactive Routing & Timer Updates
- ✅ Added robust Error Logging to `WebhookController.cs` (captures Meta webhook fail states to `error_log.txt`).
- ✅ Upgraded Conversation Timer from 1-min to 5-min.
- ✅ Separated Conversation Timer into `SendThanksText` and `SendFeedbackTemplate` toggles in `appsettings.json`.
- ✅ Built full Interactive Message Support in `WhatsAppService.cs` (`SendInteractiveButtonMessageAsync`, `SendInteractiveListMessageAsync`).
- ✅ Fully replaced static welcome template with a dynamic bilingual Interactive Flow (English/Arabic Buttons → Service Lists).
- ✅ Added stateless interactive routing logic in `WebhookController.cs` to intercept button taps and list item selections.
- ✅ Created full project ZIP BACKUP (excluding bin/obj) at: `d:\ERP\AI Whatsapp\AI_Whatsapp_Backup.zip`

### Session 5 — 2026-08-05 (Wednesday)
- ✅ Integrated the `IGreenConcreteApiService` for real-world business logic.
- ✅ Added multi-step verification (Step 1: Verify Username, Step 2: Verify Password) to the flow.
- ✅ Added fetching customer project data (`GetCustomerProjectAsync`).
- ✅ Created a lightweight backup of the updated project at: `d:\ERP\AI Whatsapp\Backup_2026-08-05_1036`
- ✅ Created a central tracking log `backups_log.txt` to keep track of major backup milestones.

---

## 🔜 NEXT STEPS / TODO

- [x] FIX DB: Run SQL\CreateTables.sql in SSMS — DONE
- [x] Added sticker/image mascot support — DONE
- [x] Switched auto-reply to Meta template approach — DONE
- [x] Implement Bilingual Interactive Menu Routing — DONE
- [ ] Add actual business logic to service selection stubs (display_shipments, track_shipment, branches, share_location).
- [ ] Future Idea: Add AI response (GPT/Gemini) for smart freeform replies.

---

## 🗄️ BACKUP INFO

| Item | Value |
|------|-------|
| Backup Location 1 | `d:\ERP\AI Whatsapp\Backup_2026-07-29_1429\` (July 29th State) |
| Backup Location 2 | `d:\ERP\AI Whatsapp\AI_Whatsapp_Backup.zip` (August 2nd State) |
| Backup Location 3 | `d:\ERP\AI Whatsapp\Backup_2026-08-05_1036` (August 5th State - Current) |
| Restore Method | Extract the ZIP file or copy the contents over the current directory to revert all changes |

---

## 💡 QUICK REMINDER — Webhook Flow

```
User sends WhatsApp message
    ↓
Meta sends POST to: https://xxxx.ngrok.app/webhook
    ↓
WebhookController.Receive() → returns 200 immediately
    ↓ (background task)
Save Contact to DB
Save Message to DB
Send auto-reply template "language" (Marketing, en_US)
Save auto-reply to DB
```
