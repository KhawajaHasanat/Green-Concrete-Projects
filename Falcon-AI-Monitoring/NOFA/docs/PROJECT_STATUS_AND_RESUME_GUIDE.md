# 🦅 Falcon AI Aviary Monitoring System
## Comprehensive System Status, Technical Audit & Resume Guide
**Date Logged:** August 30, 2026  
**Workspace:** `f:\Mini Server - Falcon\Falcon_Backend_Backup`  
**Current Production State:** Online / Detection-ready

---

## 📌 Executive Summary & Context

This document captures the complete architectural state, recent code changes, identified issues, and prioritized upgrade roadmap for the **Falcon AI Multi-Room Aviary Monitoring & Telemetry System**.

When resuming work tomorrow or in future sessions, refer to the **[Quick Resume Instructions](#-quick-resume-instructions)** at the bottom of this file.

---

## 1. 🔄 Last Major Update (August 28, 2026)

### Key Modifications
1. **New Module Created:** [`modules/falcon_profile_data.py`](file:///f:/Mini%20Server%20-%20Falcon/Falcon_Backend_Backup/modules/falcon_profile_data.py)
   - Ingests bird profiles directly from `Falcon Profile.xlsx` using standard library XML parsing (no external dependencies required).
   - Provides `get_falcon_profile(ring_no)` with hardcoded fallbacks for all 10 rooms (201–210) so the dashboard never breaks if the Excel file is missing or locked.
2. **Dashboard Overlay V2 Updated:** [`modules/dashboard_overlay_v2.py:966-1010`](file:///f:/Mini%20Server%20-%20Falcon/Falcon_Backend_Backup/modules/dashboard_overlay_v2.py#L966-L1010)
   - Replaced old telemetry fields (*Wings Spread, Vocalization, Movement, Nest Engagement*) with **6 verified profile & telemetry fields**:
     - `BREED` (e.g. Saker, Peregrine, Gyr)
     - `ORIGIN` (e.g. UAE, GERMANY, USA, RUSSIA)
     - `FARM` (e.g. FALCON CENTER, BINJARRA FALCONS, etc.)
     - `SPECIE` (e.g. FALCO CHERRUG, FALCO RUSTICOLUS — auto-scaled font so no text truncation occurs)
     - `LOCATION` (e.g. Alamaria, UAE)
     - `TIME ACTIVE` (dynamic timer kept live from detection)
3. **Safety Backup Created:** [`modules/dashboard_overlay_v2_BACKUP_20260828.py`](file:///f:/Mini%20Server%20-%20Falcon/Falcon_Backend_Backup/modules/dashboard_overlay_v2_BACKUP_20260828.py).

---

## 2. 🏛️ System Architecture

```
   ┌────────────────────────────────────────────────────────────────────────┐
   │                         RTSP Camera Streams                            │
   │               (20 Cameras across Rooms 201 to 210)                     │
   └──────────────────────────────────┬─────────────────────────────────────┘
                                      │
                                      ▼
   ┌────────────────────────────────────────────────────────────────────────┐
   │                     Multi-Model YOLO AI Engine                         │
   │  - Falcon Detection & Tracking (yolo26n.pt / BoT-SORT)                 │
   │  - Egg Detection (best100.pt)                                          │
   │  - Mating / Coupling Detection (couple100best.pt)                      │
   │  - Eating Detection (Eatingbest100.pt)                                 │
   └──────────────────────────────────┬─────────────────────────────────────┘
                                      │
                                      ▼
   ┌────────────────────────────────────────────────────────────────────────┐
   │                      Falcon Profile & Analytics                        │
   │  - Falcon Profile Registry (Falcon Profile.xlsx via stdlib xml parser) │
   │  - Activity Classifier (Resting, Moving, Flying Gating >=70% / >=2s)   │
   │  - Proximity / Falcons Together Merger                                 │
   │  - Static Detection Tracker (anti-duplication buffer)                  │
   └──────────────────────────────────┬─────────────────────────────────────┘
                                      │
                                      ▼
   ┌────────────────────────────────────────────────────────────────────────┐
   │                  Output & Visualization Subsystems                     │
   │  - Dashboard Overlay V2 (Full 1920x1080 telemetry card & sidebars)     │
   │  - Category-based File Exporter (test_output/Room_XXX/...)             │
   │  - Logging & Report Engine (Hourly / Daily / Centralized logs)         │
   │  - Optional Web API Service (falcon_service.py / Flask + Waitress)     │
   └────────────────────────────────────────────────────────────────────────┘
```

---

## 3. 🔍 Deep Technical Audit & Issues Identified

### 🔴 Priority 1: Critical Stability & Real-Time Issues

#### 1. RTSP Buffer Latency / Video Stream Drift
- **File:** [`modules/falcon_detector.py:1737`](file:///f:/Mini%20Server%20-%20Falcon/Falcon_Backend_Backup/modules/falcon_detector.py#L1737) (`process_stream`)
- **Problem:** `FalconDetector.process_stream` calls `cap.read()` synchronously on the same thread running YOLO inference and overlay drawing (50–100ms/frame). Because cameras push frames at 25–30 fps, OpenCV's internal socket buffer accumulates unprocessed frames. Over hours of continuous operation, detections will lag minutes or hours behind live time.
- **Solution:** Implement a dedicated non-blocking frame buffer thread (`LiveCameraThread` with `cv2.CAP_PROP_BUFFERSIZE = 1`) that always serves the latest live frame.

#### 2. Fragile `input()` Monkeypatching in Multi-Room Runner
- **File:** [`autoRoom201-210.py:345-406`](file:///f:/Mini%20Server%20-%20Falcon/Falcon_Backend_Backup/autoRoom201-210.py#L345-L406)
- **Problem:** Spawns 10 threads running `exec(open("test_dual_models.py").read())` while overriding `__builtins__.input` globally. Once the initial 10-room loop finishes, `input` is restored and `sys.stdin` is redirected to `os.devnull`. Any thread asking for input after startup or on reconnect throws an `EOFError` or silently crashes.
- **Solution:** Refactor `test_dual_models.py` to accept structured CLI arguments or programmatic function calls (e.g. `start_room_monitoring(room_num=205)`), eliminating all `input()` prompt dependencies.

#### 3. Missing UTF-8 Encoding in Script Execution
- **File:** [`autoRoom201-210.py:376`](file:///f:/Mini%20Server%20-%20Falcon/Falcon_Backend_Backup/autoRoom201-210.py#L376)
- **Problem:** `open(target_script).read()` uses default Windows ANSI (`CP1252`). Any UTF-8 symbols (em-dashes `—`, degree signs `°`, Arabic text) in downstream files will cause a fatal `UnicodeDecodeError`.
- **Solution:** Explicitly open files with `encoding='utf-8'`.

#### 4. GPU Memory (VRAM) Duplication Across Concurrent Streams
- **File:** [`modules/falcon_detector.py:212-258`](file:///f:/Mini%20Server%20-%20Falcon/Falcon_Backend_Backup/modules/falcon_detector.py#L212-L258)
- **Problem:** Each camera instance loads its own 4 YOLO models in VRAM. With 20 cameras, this attempts to load 80 model instances, leading to CUDA Out-of-Memory (`CUDA OOM`) or extreme GPU context switching overhead.
- **Solution:** Create a shared **Model Pool / Singleton Registry** where model weights are loaded once in VRAM and shared safely across all worker threads.

---

### 🟡 Priority 2: Code Quality & Logging

#### 5. Unbounded Log File Growth (No Automatic Rotation)
- **File:** `autoRoom201-210.log` (already **~33 MB**)
- **Problem:** Plain `logging.FileHandler` in append mode records heartbeat lines every 30s per camera across 20 cameras (~40 entries/min). Without log rotation, this will cause disk bloat and slow file reads.
- **Solution:** Upgrade to `logging.handlers.RotatingFileHandler(log_file, maxBytes=10*1024*1024, backupCount=5, encoding='utf-8')`.

#### 6. Dead Code in Data Mapping
- **File:** [`modules/falcon_detector.py:888-891`](file:///f:/Mini%20Server%20-%20Falcon/Falcon_Backend_Backup/modules/falcon_detector.py#L888-L891)
- **Problem:** `v2_data["male"]["detection_info"]["POSTURE"]` is set, but `dashboard_overlay_v2.py` replaces `det_info` with the 6 Excel profile fields (`BREED`, `ORIGIN`, `FARM`, `SPECIE`, `LOCATION`, `TIME ACTIVE`). The `POSTURE` assignment is unused.
- **Solution:** Remove the redundant posture keys to keep data structures clean.

#### 7. Hardcoded User Paths
- **Files:**
  - [`test_dual_models.py:85`](file:///f:/Mini%20Server%20-%20Falcon/Falcon_Backend_Backup/test_dual_models.py#L85): `"C:\\Users\\GCKL0294\\Videos\\Screen Recordings\\handbrake\\Egg-3.mp4"`
  - [`modules/falcon_detector.py:40`](file:///f:/Mini%20Server%20-%20Falcon/Falcon_Backend_Backup/modules/falcon_detector.py#L40): `"D:\\Ai Bot\\Binjarra-Falcon-Logo.png"`
- **Solution:** Use relative paths based on `Path(__file__).resolve().parent`.

---

### 🟢 Priority 3: Storage & Workspace Cleanup

#### 8. Large Wheel Files & Stray Files in Project Root
- **Heavy Files:**
  - `torch-2.15.0.dev20260819+cu126-cp311-cp311-win_amd64.whl` (**2.60 GB**)
  - `torch_nightly.whl` (**295 MB**)
  - `test_output/` (**2.05 GB**)
- **Stray Output Redirections:**
  - `1.0.1`, `1.24.0`, `10.0.0`, `4.8.0` (accidental pip install redirection artifacts).
- **Legacy Files:**
  - `modules/patch.py`, `modules/patch2.py`, `modules/patch_crop_room.py`, `modules/patch_rooms.py`, `modules/test.py`.

---

## 4. 🗺️ Actionable Upgrade Roadmap

| Phase | Task | Impact | Estimated Complexity |
|---|---|---|---|
| **Phase 1** | **RTSP Non-Blocking Capture** | Eliminates live frame lag & delay across 20 cameras | Low–Medium |
| **Phase 2** | **Multi-Room Runner Refactor** | Eliminates fragile `input()` monkeypatch & prevents startup crashes | Low–Medium |
| **Phase 3** | **Log Rotation Integration** | Prevents log file bloating (`autoRoom201-210.log`) | Low |
| **Phase 4** | **Shared Model Registry (GPU)** | Drastically cuts VRAM usage and prevents CUDA OOM | Medium |
| **Phase 5** | **Cleanup & Path Sanitization** | Removes 2.9GB of `.whl` files & cleans legacy scripts | Low |

---

## 5. 🚀 Quick Resume Instructions

When you return and want to resume work, prompt with:

> *"Let's resume from `PROJECT_STATUS_AND_RESUME_GUIDE.md`. Please proceed with Phase 1 (RTSP Non-Blocking Capture) and Phase 2 (Runner Refactor)."*
*(Or specify any particular task/phase you want to prioritize).*
