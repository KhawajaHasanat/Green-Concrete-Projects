# 🌿 Green Concrete – Khadra AI WhatsApp Chatbot
**Official Enterprise Customer Service & Operations WhatsApp Bot**
Green Concrete Company CJSC (شركة جرين للخرسانة الجاهزة)

---

## 📌 Project Overview
This project contains the complete production implementation of the **Green Concrete – Khadra AI WhatsApp Chatbot** based on the official 28-page master flow specification.

### 🌟 Key Capabilities
1. **Interactive Language Switching (English & العربية)**:
   - Dedicated service menu option: `Switch to العربية 🌐` / `التبديل إلى English 🌐`.
   - Direct 1-tap transition with zero intermediate message clutter.
   - Global triggers: `english`, `arabic`, `عربي`, `انجليزي`, `language`, `تغيير اللغة`.
2. **Master Services Menu (5 Core Services)**:
   - **Quote / New Order (عرض سعر / طلب جديد)**: Copy-fill quotation intake template, delivery booking, step-by-step assistant, direct sales escalation.
   - **Orders & Deliveries (الطلبات والتوريد)**: Live delivery tracking (`GC-ORD-*`), order change requests, order cancellation requests, and 24/7 urgent pour support.
   - **Customer Support (خدمة العملاء)**: Quality lab reports, slump concerns, invoice/delivery notes, complaints/feedback, and CSAT star ratings (1–5).
   - **Company Profile (الملف التعريفي)**: Instant delivery of official company profile PDF (Media ID: `963849266281013`) directly via Meta CDN.
   - **Talk to Our Team (تحدثوا مع فريقنا)**: Live agent transfer (`Sales`, `Operations`, `QC`, `Accounts`), contact hotline, and automated callback requests.
3. **Automated Ticket System**:
   - Integrated with `WhatsAppDb.dbo.Tickets` on SQL Server `192.168.42.227`.
   - Standard ticket numbers: `GC-QT-*`, `GC-ORD-*`, `GC-URG-*`, `GC-QC-*`, `GC-SUP-*`.
4. **24/7 Urgent Pour Escalation**:
   - High-priority hotline alerts to Operations Shift Lead with direct hotline: `800 100 0162`.
5. **HD Mascot Branding**:
   - Permanent Khadra 3D Avatar Media ID: `1088241327243467` with fallback to local `wwwroot/images/khadra_welcome_hd.png`.

---

## 🚀 How to Run Locally

### Option 1: Quick Batch Script
Double-click `run.bat` in this directory, or run in terminal:
```cmd
run.bat
```
The API will start locally on:
- `http://0.0.0.0:5050`
- `http://0.0.0.0:5000`

### Option 2: .NET CLI
```bash
dotnet run --configuration Release
```

---

## 🌐 Production Server & Webhook Details

| Item | Production Value |
| :--- | :--- |
| **Server Host** | `erp.greenconcrete.sa:8010` / `192.168.42.227` |
| **Server Directory** | `D:\KhawajaHasnatProject\ChatbotWhatsappApi` |
| **Live Webhook Endpoint** | `https://erp.greenconcrete.sa:8010/ChatbotWhatsappApi/webhook` |
| **Meta Verify Token** | `GreenConcrete@786` |
| **WABA Account ID** | `1580455403465264` |
| **Phone Number ID** | `1244362872095428` |
| **Official Sender Number** | `+966 800 100 0162` (`9668001000162`) |
| **SQL Server Database** | `Server=192.168.42.227;Database=WhatsAppDb;User ID=sa;Password=GCC@PP$@786` |

---

## 📁 Directory Structure
- `Controllers/WebhookController.cs`: Core webhook state machine, interactive lists, buttons, and routing.
- `Services/`:
  - `ConversationStateService.cs`: In-memory thread-safe state store per phone number.
  - `TicketService.cs`: Generates and manages official tickets in SQL Server.
  - `WhatsAppService.cs`: Meta Cloud API client (text, images, documents, interactive buttons, interactive lists).
  - `InactivityTimerService.cs`: Session management and timeout tracker.
  - `GreenConcreteApiService.cs`: ERP customer and project verification client.
- `Models/`: Data models for `Ticket`, `Contact`, `Message`, and Meta incoming webhooks.
- `Data/AppDbContext.cs`: Entity Framework Core DB context for `WhatsAppDb`.
- `Publish/`: Ready-to-deploy pre-compiled Release build.
- `SQL/CreateTables.sql`: Database initialization script for SQL Server.
- `wwwroot/`: Static assets (HD images, company profile PDF).
- `appsettings.json`: Production configuration.
