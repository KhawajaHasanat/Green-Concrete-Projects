# 🏢 Green Concrete Projects — Master Enterprise Monorepo

Welcome to the **Green Concrete Company** unified engineering monorepo. This repository provides a complete, self-contained suite of the enterprise's software systems, designed to be cloned and deployed cleanly on any development machine, staging environment, or production server.

---

## 🏛️ Ecosystem Overview

```
Green-Concrete-Projects/
├── 🗄️ Database/                     # Zero-Data SQL Schemas (CRMLeads, WhatsAppDb, MeedRunner)
├── 🏢 GreenConcrete-CRM/            # Core CRM Web & API + WebRTC Telephony & Voice Bot
├── 🔍 Meed-Scraper-Intelligence/    # Automated MEED Project Scraper & Ingestion Pipeline
├── 💬 Khadra-WhatsApp-Platform/     # Meta Cloud API Webhook & Operations Support Hub
└── 🦅 Falcon-AI-Monitoring/         # Multi-Site Aviary AI Computer Vision (Alamaria, UAE, NOFA)
```

---

## 🚀 Sub-Projects Summary

### 1. [GreenConcrete-CRM](./GreenConcrete-CRM/README.md)
* **`CRM.Web`** (.NET 8 Blazor Server UI): Full sales CRM, Lead tracking, Quotations, Sales Orders, Company profiles, Audit logs, and Email Module.
* **`CRM.Api`** (.NET 8 Web API): REST endpoints and Hangfire background processing engine.
* **`Telephony Micro-Daemon`** (Python AsyncIO): WebRTC VoIP PBX dialer, interactive IVR, and Google Gemini AI conversational sales bot.
* **Default Ports**: `7200` (Web HTTPS) / `7100` (API HTTPS) / `5300` (Telephony HTTP).

### 2. [Meed-Scraper-Intelligence](./Meed-Scraper-Intelligence/README.md)
* **`MeedScraper`** (.NET 8 CLI & Service): Automated Chrome CDP crawler that extracts projects, stakeholders, tenders, and scopes from MEED Projects.
* **Dual-Write Architecture**: Automatically mirrors captured intelligence into `MeedRunner` and `CRMLeads` databases.
* **Execution Options**: Single-worker daily scrape (`--today`), multi-worker parallel crawls (`--workers 3`), and autonomous scheduled daemon.

### 3. [Khadra-WhatsApp-Platform](./Khadra-WhatsApp-Platform/README.md)
* **`WhatsAppWebhook`** (ASP.NET Core Webhook): Official Meta Cloud API webhook handler on port `8010` receiving incoming customer interactions, interactive list menus, and order requests.
* **`Khadra.Dashboard`** (Blazor Operations Hub): Production operations dashboard on port `8022` with real-time customer chat, **24-hour Meta billing safeguard**, and **intelligent department & agent chat transfer**.

### 4. [Database Schemas](./Database/README.md)
* Zero-data DDL SQL scripts for SQL Server (LocalDB, SQL Express, or Enterprise).
* Instantly creates all tables, primary keys, foreign keys, indexes, and default admin accounts with zero customer records.

### 5. [Falcon-AI-Monitoring](./Falcon-AI-Monitoring/README.md)
* Multi-site deep learning AI computer vision monitoring aviary health, couple/eating behaviors, and room occupancy.
* **Sites Included**: **Alamaria** (Rooms 201–210), **UAE** (UAE regional aviary & dashboard), and **NOFA** (Rooms 01–40 & NOFA dashboard).
* **Models**: Ultralytics YOLO & custom ONNX models (`couple100best`, `Eatingbest100`, `best100`, `yolo11l`, `yolo26l`).

---

## ⚡ 1-Click Quick Start Guide

### Step 1: Database Setup
Execute the master script in SQL Server Management Studio (SSMS) or SQLCMD:
```sql
-- Located in Database/00_Setup_All_Databases.sql
-- Creates: CRMLeads, WhatsAppDb, and MeedRunner
```

### Step 2: Running Green Concrete CRM Triad
```cmd
cd GreenConcrete-CRM
Start_Application.bat
```
*(Starts CRM.Api on 7100, CRM.Web on 7200, and Telephony Daemon on 5300 simultaneously).*

### Step 3: Running MEED Scraper
```cmd
cd Meed-Scraper-Intelligence
Start_MeedScraper_TodayOnly.bat
```

### Step 4: Running Khadra WhatsApp Operations Hub
```cmd
cd Khadra-WhatsApp-Platform\Khadra.Dashboard
dotnet run --launch-profile http
```
Navigate to: `http://localhost:5350/Khadra/login` (Default Login: `admin` / `Admin@123`).

---

## 🔒 Security & Privacy Notice
* This repository contains **ZERO confidential customer records, telephone numbers, or client quotation data**.
* Production API secrets and Meta access tokens should be configured inside your environment variables or local `appsettings.json` files.
