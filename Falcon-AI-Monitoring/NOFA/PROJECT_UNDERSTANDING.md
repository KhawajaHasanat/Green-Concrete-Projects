# Falcon Video Capture & AI Monitoring System - Complete Technical Overview

## 📋 Executive Summary

This is an **industrial real-time avian computer-vision and telemetry monitoring system** operating across **Block A (Rooms 01 to 40 + Facility Areas)** with **82 concurrent RTSP camera feeds**. The system deploys specialized deep-learning models (YOLO Large & specialized behavioral detectors) with BoT-SORT multi-object tracking to detect falcons, calculate proximity, monitor egg incubation, detect courtship/mating and feeding, and generate full 1080p telemetry cards integrated with biological registry records from Excel.

* **Version:** VCL-1.2 KSA (Standard Enterprise Alignment - NOFA Block A)
* **Status:** Production-ready with native NVIDIA CUDA GPU acceleration

---

## 🎯 Core Capabilities

* **Persistent Tracking & Logical ID Mapping:** Distinguishes Male (Logical ID 1) and Female (Logical ID 2) falcons across time using BoT-SORT.
* **Behavior Classification:** Real-time determination of `RESTING`, `MOVING`, and `FLYING` states (with $\ge 70\%$ confidence and $\ge 2\text{s}$ duration gating).
* **Proximity Interaction:** Real-time Euclidean distance calculation for pair engagement (`Falcons Together`).
* **Nest & Behavior Specialization:** Dedicated models for Egg detection, Mating/Copulation, and Eating/Feeding.
* **Anti-Flood Filtering:** Stationary detection tracker suppresses duplicate images if an object stays stationary $\ge 1\text{ hour}$, writing an "unattended" event log instead.
* **Telemetry Dashboard V2:** Composites live camera feed with sidebars showing Ring Numbers, Breeds, Origins, Farms, 24h Activity Sparklines, and Confidence Scores.

---

## 🏗️ System Architecture

```
RTSP Camera Streams (20 Cameras across Rooms 201-210)
        ↓
   Video Normalization (Standard HD 1280x720)
        ↓
   Multi-Model AI Inference Pipeline:
     ├── models/yolo26l.pt (Falcon Tracking & ID Persistence)
     ├── models/best100.pt (Egg Detection on Nest Cams)
     ├── models/couple100best.pt (Mating Behavior)
     └── models/Eatingbest100.pt (Eating Behavior)
        ↓
   Behavioral & Proximity Analytics:
     ├── Activity Classifier (Resting vs Moving vs Flying)
     ├── Centroid Distance Merger (Falcons Together)
     └── Static Detection Tracker (Unattended filter)
        ↓
   Falcon Profile Integration (data/Falcon Profile.xlsx)
        ↓
   Dashboard Overlay V2 (1080p Telemetry Composite)
        ↓
   Three-Tier Circular Storage Buffer:
     ├── Category Folder (50 images max)
     ├── Camera Folder (100 images max)
     └── Centralized Facility Folder (400 images max)
        ↓
   Auto-Rotating Logging (logs/system/ & logs/camera_logs/)
```

---

## 📁 Professional Directory Layout

```
Falcon_AI_Monitoring/
│
├── config/                         # Centralized configuration
│   ├── cameras.json                # All 20 camera IPs, device IDs, and RTSP credentials
│   └── settings.py                 # Master configuration (paths, models, limits)
│
├── models/                         # AI Model Weights
│   ├── yolo26l.pt                  # Primary Falcon Detection (YOLO Large, 25.4M params)
│   ├── yolo26n.pt                  # Fallback Falcon Detection (Nano, 3.2M params)
│   ├── best100.pt                  # Egg Detection Model (Nest cams)
│   ├── couple100best.pt            # Mating & Courtship Model
│   └── Eatingbest100.pt            # Eating & Feeding Model
│
├── modules/                        # Core Python Computer Vision Modules
│   ├── falcon_detector.py          # AI Engine, stream processor, and tracking logic
│   ├── dashboard_overlay_v2.py     # 1080p Telemetry card & sidebar visual renderer
│   ├── falcon_profile_data.py      # Biological records reader (Ring numbers, breeds, farms)
│   ├── room_mapping.py             # Room-to-camera association helpers
│   ├── file_report_manager.py      # Summary, hourly, and daily report generator
│   ├── camera_logger.py            # Per-camera structured logging
│   ├── centralized_logger.py       # Master facility-wide event logger
│   ├── static_detection_tracker.py # Anti-flood stationary object filter
│   └── gpu_utils.py                # CUDA 12.8 / RTX GPU hardware manager
│
├── data/                           # Data Files and Biological Reference Assets
│   ├── Falcon Profile.xlsx         # Master bird biological registry (1,400+ records)
│   ├── branding/                   # Official logo and graphic assets
│   └── reference_photos/           # Reference falcon images by room
│
├── scripts/                        # Maintenance & Diagnostic Utilities
│   ├── check_gpu.py                # CUDA / GPU diagnostic tool
│   ├── initialize_folder_structure.py # Output directory tree creator
│   └── setup_clean_environment.bat # Environment installer
│
├── logs/                           # Unified Logging Output (Auto-rotating)
│   ├── system/                     # Master runner logs (system.log, test_dual_models.log)
│   └── camera_logs/                # Individual per-camera connection logs
│
├── docs/                           # Documentation and technical audit guides
├── test_output/                    # Detection output images and telemetry logs
│
├── main.py                         # Single unified Python entry point
├── run.bat                         # Modern 1-click Windows launcher
├── requirements.txt                # Python dependencies
└── README.md                       # Main project documentation
```

---

## 🔧 Camera & Room Mapping (Block A Overview)

* **Facility Scope:** Block A (Rooms 01 to 40 + Catching Room + Hanger PTZ)
* **Total Active Cameras:** 82 RTSP Streams
* **RTSP Credentials:** `admin` / `admin1234`
* **Network Topology:**
  * **Catching Room Block A:** `192.168.1.252` (Device ID: `D1`)
  * **Hanger PTZ Camera Block A:** `192.168.4.10` (Device ID: `D2`)
  * **Main Cameras (Rooms 01–40):** `192.168.11.41` to `192.168.11.80` (Device IDs: `D3, D5, ..., D81`)
  * **Nest Cameras (Rooms 01–09):** `192.168.11.1` to `192.168.11.9` (Device IDs: `D4, D6, ..., D20`)
  * **Nest Cameras (Rooms 10–20):** `192.168.1.70` to `.90` (Device IDs: `D22, D24, ..., D42`)
  * **Nest Cameras (Rooms 21–30):** `192.168.1.32` to `.50` (Device IDs: `D44, D46, ..., D62`)
  * **Nest Cameras (Rooms 31–40):** `192.168.1.12` to `.30` (Device IDs: `D64, D66, ..., D82`)

---

## ⚡ How to Run

### Production Execution (Block A)
Double-click:
* **`run.bat`** *(or `autoRoom01-40.bat` / `autoRoom01-40_simple.bat` / `Falcon_Control_Center.bat`)*

Or from command line:
```bash
python main.py
```

### Single Room Testing
```bash
python main.py --room 01
python main.py --room Catching_Room_Block_A
```

### Log Inspection
```bash
python autoRoom01-40.py --logs 01 --hours 24
python autoRoom01-40.py --logs all --hours 12
```
