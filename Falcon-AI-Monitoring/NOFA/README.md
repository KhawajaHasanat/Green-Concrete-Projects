# Falcon AI Aviary Monitoring System (VCL-1.2 KSA - NOFA Block A)

Enterprise-grade real-time computer vision and behavioral telemetry system for falcon aviary monitoring across **Block A (40 breeding rooms + 2 facility cameras, 82 RTSP IP cameras total)**.

---

## 🚀 Key Features

* **Real-Time Multi-Camera Tracking:** Monitors **82 concurrent IP camera feeds** (Main & Nest views for Rooms 01 to 40 + Catching Room & Hanger PTZ).
* **Network & Stream Specifications:**
  * **RTSP Credentials:** `admin` / `admin1234`
  * **Main Cameras (Rooms 01–40):** `192.168.11.41` to `192.168.11.80`
  * **Nest Cameras (Rooms 01–09):** `192.168.11.1` to `192.168.11.9`
  * **Nest Cameras (Rooms 10–40):** Subnet `192.168.1.x`
  * **Facility Cameras:** Catching Room (`192.168.1.252`), Hanger PTZ (`192.168.4.10`)
* **Specialized AI Model Ensemble:**
  * **Falcon Detection & Multi-Object Tracking:** `models/yolo26l.pt` (YOLO Large, 25.4M params) with **BoT-SORT** tracking.
  * **Egg Incubation Detection:** `models/best100.pt` (targeted to nest cameras).
  * **Mating & Courtship Behavior:** `models/couple100best.pt`.
  * **Feeding & Eating Behavior:** `models/Eatingbest100.pt` (with dynamic bounding-box expansion).
* **Live Telemetry Cards (Dashboard Overlay V2):**
  * Auto-generates full 1080p composite frames with live status, confidence scores, 24h activity sparklines, and biological records directly from `data/Falcon Profile.xlsx`.
* **GPU Hardware Acceleration:**
  * Fully accelerated with **NVIDIA CUDA** (~12 ms per frame on RTX GPU).
* **Zero-Lag Circular Storage Management:**
  * Category Folders: 50 images max
  * Camera Folders: 100 images max
  * Centralized Facility Folder: 400 images max
  * Automatically rotates out oldest images to prevent disk saturation.

---

## 🏛️ Project Directory Structure

```
Falcon_AI_Monitoring/
│
├── config/                         # Centralized configuration
│   ├── cameras.json                # Camera IPs, device IDs, and RTSP credentials
│   └── settings.py                 # System paths, model weights, and thresholds
│
├── models/                         # AI Model Weights
│   ├── yolo26l.pt                  # Primary Falcon Detection (Large model)
│   ├── yolo26n.pt                  # Fallback Falcon Detection (Nano model)
│   ├── best100.pt                  # Egg Detection
│   ├── couple100best.pt            # Mating Detection
│   └── Eatingbest100.pt            # Eating Detection
│
├── modules/                        # Core Python Vision & Tracking Modules
│   ├── falcon_detector.py          # AI Engine, stream processor, and tracking logic
│   ├── dashboard_overlay_v2.py     # Telemetry card & sidebar renderer
│   ├── falcon_profile_data.py      # Biological records reader (Ring numbers, breeds)
│   ├── room_mapping.py             # Room-to-camera association helpers
│   ├── file_report_manager.py      # Summary, hourly, and daily report generator
│   ├── camera_logger.py            # Per-camera structured logging
│   ├── centralized_logger.py       # Master facility-wide event logger
│   ├── static_detection_tracker.py # Anti-flood stationary object filter
│   └── gpu_utils.py                # CUDA 12.8 / RTX GPU hardware manager
│
├── data/                           # Verified Data & Branding Assets
│   ├── Falcon Profile.xlsx         # Master bird biological registry
│   ├── branding/                   # Official logo and graphic assets
│   └── reference_photos/           # Reference falcon images by room
│
├── scripts/                        # Maintenance & Diagnostic Utilities
│   ├── check_gpu.py                # CUDA / GPU diagnostic tool
│   ├── initialize_folder_structure.py # Output directory tree creator
│   └── setup_clean_environment.bat # Environment installer
│
├── logs/                           # Unified Logging Output (Auto-rotating)
│   ├── system/                     # Master runner logs (system.log)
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

## ⚡ Quick Start

### 1. Requirements & Prerequisites
* Windows 10/11 (64-bit)
* Python 3.10 – 3.12
* NVIDIA GPU (RTX series recommended for full 20-camera real-time processing)

### 2. Run the Full Monitoring System
To monitor all Block A rooms (82 cameras) simultaneously:
* **Double-click `run.bat`** (or `autoRoom01-40.bat` / `autoRoom01-40_simple.bat` / `Falcon_Control_Center.bat`)

Or from the command line:
```cmd
python main.py
```

### 3. Monitor a Specific Room
```cmd
python main.py --room 01
python main.py --room Catching_Room_Block_A
```

### 4. View Recent Camera Logs
```cmd
python autoRoom01-40.py --logs 01 --hours 24
python autoRoom01-40.py --logs all --hours 12
```

---

## 🛠️ Diagnostics & Maintenance

* **Check GPU Status & VRAM:**
  ```cmd
  python scripts/check_gpu.py
  ```
* **Verify / Rebuild Output Folders:**
  ```cmd
  python scripts/initialize_folder_structure.py
  ```
