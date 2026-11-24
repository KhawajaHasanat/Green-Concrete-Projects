# Falcon Image Sync (Centralized Image Synchronization System)

A zero-database, high-speed, automated image synchronization pipeline for Falcon AI Monitoring detection cameras across 3 remote Windows servers (**NOFA**, **Alamaria**, **UAE**) syncing to your central HP Laptop.

---

## Architecture Overview

```
[ Remote Server: NOFA ]     ──┐
[ Remote Server: ALAMARIA ] ──┼──► [ Cloud Object Storage (R2/S3) ] ──► [ Your HP Laptop ]
[ Remote Server: UAE ]      ──┘      (Zero egress fee buffer)           │
                                                                         ├── D:\CentralImageStorage\NOFA\
                                                                         ├── D:\CentralImageStorage\ALAMARIA\
                                                                         ├── D:\CentralImageStorage\UAE\
                                                                         └── D:\CentralImageStorage\sync_master.log
```

---

## Project Structure

* **`FalconSync.Core`**: Shared cloud storage connector (AWS S3 & Cloudflare R2 compatible), local manifest tracker, and single-file thread-safe logger.
* **`FalconSync.Uploader`**: Standalone background worker for the 3 remote servers.
  * Recursively scans image folder (`.jpg`, `.png`, `.webp`, etc.).
  * Avoids files still being written by YOLO/cameras.
  * Preserves exact folder hierarchy (`{ServerCode}/{Date}/{Filename}`).
  * Tracks uploaded files in `.sync_manifest_{server}.txt` (Zero database!).
* **`FalconSync.Downloader`**: Central downloader service on your HP Laptop.
  * Automatically detects new images in cloud storage.
  * Saves images into `D:\CentralImageStorage\{ServerCode}\`.
  * Logs all activity into **one single master log file** (`sync_master.log`).
* **`View_Sync_Logs.bat`**: Live real-time log viewer for your laptop.
* **`Run_Laptop_Downloader.bat`**: One-click launcher for the sync downloader.
* **`Publish_Uploader_For_Servers.bat`**: Generates a self-contained single-file `.exe` for remote servers (runs without needing .NET installed on remote servers).

---

## Configuration (`appsettings.json`)

Both Uploader and Downloader use a clean `appsettings.json`:

```json
{
  "ServiceUrl": "https://<account-id>.r2.cloudflarestorage.com",
  "BucketName": "falcon-aviary-images",
  "AccessKeyId": "YOUR_ACCESS_KEY_ID",
  "SecretAccessKey": "YOUR_SECRET_ACCESS_KEY",
  "ServerCode": "NOFA",
  "SourceDirectory": "D:\\Falcon Project\\Dashboard Images\\NOFA",
  "TargetDirectory": "D:\\CentralImageStorage",
  "LogFilePath": "D:\\CentralImageStorage\\sync_master.log",
  "ScanIntervalSeconds": 30,
  "DeleteFromCloudAfterDownload": false
}
```

---

## Cloudflare R2 Free Setup (5 Minutes)

1. Sign up at [Cloudflare](https://dash.cloudflare.com) and click **R2 Object Storage**.
2. Create a bucket named `falcon-aviary-images`.
3. Click **Manage R2 API Tokens** -> **Create API Token** (Permissions: Object Read & Write).
4. Copy:
   * **Endpoint URL** (`https://<account-id>.r2.cloudflarestorage.com`)
   * **Access Key ID**
   * **Secret Access Key**
5. Paste them into `appsettings.json`.

---

## Running

1. **On your laptop:**
   * Double-click `Run_Laptop_Downloader.bat`.
   * Double-click `View_Sync_Logs.bat` to see live transfers.

2. **On remote servers:**
   * Run `Publish_Uploader_For_Servers.bat` to generate the standalone deployment folder.
   * Copy the folder to the server, configure `appsettings.json` with `ServerCode` (`NOFA`, `ALAMARIA`, or `UAE`), and run `FalconSync.Uploader.exe`.
