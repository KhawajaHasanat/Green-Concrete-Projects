# 🟢 Khadra WhatsApp Chatbot — Standalone Dashboard

A standalone Blazor Server application separated from the CRM, providing complete oversight and live agent support for the Green Concrete WhatsApp Chatbot (Khadra).

## 🚀 Quick Start
- **Local URL**: [http://localhost:5350](http://localhost:5350)
- **Launch Script**: Double-click `run_dashboard.bat` or run:
  ```bash
  dotnet run --launch-profile http
  ```

## 🔐 Default Admin Credentials
- **Username**: `admin`
- **Password**: `Admin@123`

## 📑 The 3 Core Pages
1. **Dashboard** (`/dashboard` or `/`):
   - Key Telemetry: Active Contacts, Messages Today (In vs Out), Open Queues, Resolved Tickets, All-Time Messages.
   - Department Queues: Order Booking 📋, Operation Support 🏗️, Helpdesk ☎️, General Inquiries 💬.
   - 7-Day Message Throughput Chart + Department Distribution Donut Chart.
   - Recent inquiries stream table with 1-click jump to chat.

2. **Queries** (`/queries`):
   - Department KPI ribbon & 3s live polling toggle.
   - 3-Pane workspace:
     - **Left**: Inquiries queue with filters (Open Queue, Resolved, All) and live text search.
     - **Center**: Real-time WhatsApp chat dialogue, rich interactive flow previews, quick reply chips, and message composer.
     - **Right**: Customer profile card, department re-routing dropdown, ticket ID & status.

3. **Users & Access** (`/users`):
   - User account management table with status toggle and role badges.
   - Granular page access control (`dashboard`, `queries`, `users`).
   - "Add New User" and "Edit User" modals with SHA256 password hashing.

## 🗄️ Database
- Directly connects to `WhatsAppDb` (`Server=192.168.42.227;Database=WhatsAppDb`).
- Uses `Contacts`, `Messages`, `Tickets`, and `DashboardUsers` tables.
