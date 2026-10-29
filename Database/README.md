# 🗄️ Green Concrete Enterprise Database Schemas

This folder contains **zero-data, production-identical SQL scripts** to create and initialize the three SQL Server databases used across the Green Concrete software ecosystem.

---

## 📂 Included Scripts

| Script | Target Database | Description |
|---|---|---|
| **`00_Setup_All_Databases.sql`** | `All 3 Databases` | **Master 1-Click Script**: Creates all 3 databases and all tables in sequence. |
| **`01_CRMLeads_Schema.sql`** | `CRMLeads` | Leads, Companies, Contacts, Quotations, Sales Orders, Email Logs, WhatsApp Tickets, Hangfire. |
| **`02_WhatsAppDb_Schema.sql`** | `WhatsAppDb` | Contacts, Messages, Tickets, and DashboardUsers (with 24h Meta billing rules & Admin seed). |
| **`03_MeedRunner_Schema.sql`** | `MeedRunner` | MEED Projects, Stakeholders, Capacities, Tenders, and Scraper State. |

---

## 🚀 How to Run

### Option A: SQL Server Management Studio (SSMS)
1. Open SSMS and connect to your SQL Server instance (e.g. `localhost`, `(localdb)\MSSQLLocalDB`, or server IP).
2. Open `00_Setup_All_Databases.sql`.
3. Click **Execute (F5)**.

### Option B: Command Line (SQLCMD)
```cmd
sqlcmd -S localhost -U sa -P YourPassword -i 00_Setup_All_Databases.sql
```

---

## 👤 Default System Admin Seed
When `02_WhatsAppDb_Schema.sql` runs, it automatically seeds the default administrator account:
* **Username**: `admin`
* **Password**: `Admin@123`
* **Role**: `Admin`
* **24h Bypass**: `1 (Enabled)`
