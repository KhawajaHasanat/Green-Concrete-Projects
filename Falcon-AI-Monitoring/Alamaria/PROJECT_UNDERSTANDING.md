# Falcon Video Capture & AI Monitoring System - Complete Technical Overview

## 📋 Executive Summary

This is an **industrial real-time avian computer-vision and telemetry monitoring system** operating across 10 breeding chambers (Rooms 201 to 210) with 20 concurrent RTSP camera feeds. The system deploys specialized deep-learning models (YOLO Large & specialized behavioral detectors) with BoT-SORT multi-object tracking to detect falcons, calculate proximity, monitor egg incubation, detect courtship/mating and feeding, and generate full 1080p telemetry cards integrated with biological registry records from Excel.

* **Version:** VCL-1.2 KSA (Standard Enterprise Alignment)
* **Status:** Production-ready with native NVIDIA CUDA 12.8 GPU acceleration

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

## 🔧 Camera & Room Mapping

| Room | Cameras | Device IDs | IP Addresses | Female Ring No | Male Ring No |
| :--- | :---: | :--- | :--- | :--- | :--- |
| **Room 201** | 2 | D10 (Room), D29 (Nest) | 192.168.15.29, .12 | ZG 14.0 20 0390 | ZG 14.0 19 0419 |
| **Room 202** | 2 | D19 (Room), D12 (Nest) | 192.168.15.31, .10 | 12415 UAEG | 13508 UAE |
| **Room 203** | 2 | D23 (Room), D14 (Nest) | 192.168.15.16, .18 | 12409 UAEG | None |
| **Room 204** | 2 | D4 (Room), D18 (Nest) | 192.168.15.34, .32 | 12411 UAEG | FALCON CENTER 24 1814 WN2 |
| **Room 205** | 2 | D13 (Room), D6 (Nest) | 192.168.15.5, .26 | 13441 UAEG | 12416 UAEG |
| **Room 206** | 2 | D28 (Room), D31 (Nest) | 192.168.15.23, .27 | 13466 UAEG | 12385 UAEG |
| **Room 207** | 2 | D2 (Room), D16 (Nest) | 192.168.15.25, .2 | 12402 UAEG | 12398 UAEG |
| **Room 208** | 2 | D8 (Room), D30 (Nest) | 192.168.15.4, .15 | 12382 UAEG | 12417 UAEG |
| **Room 209** | 2 | D15 (Room), D21 (Nest) | 192.168.15.33, .14 | RX089186 | 5731 UAEG |
| **Room 210** | 2 | D32 (Room), D11 (Nest) | 192.168.15.30, .17 | RUPF 23 73 | RUPF 23 76 |

---

## ⚡ How to Run

### Production Execution (All 10 Rooms)
Double-click:
* **`run.bat`** *(or `autoRoom201-210_simple.bat`)*

Or from command line:
```bash
python main.py
```

### Single Room Testing
```bash
python main.py --room 205
```

### Log Inspection
```bash
python main.py --logs 205 --hours 24
python main.py --logs all --hours 12
```
