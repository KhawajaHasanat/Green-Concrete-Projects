# 🦅 Falcon AI Aviary Monitoring Ecosystem

This directory houses the complete multi-site **Falcon AI Aviary Monitoring Systems**, integrating deep learning computer vision, real-time RTSP camera telemetry, multi-object tracking, and automated aviary control centers.

---

## 🏛️ Deployment Sites

| Site | Location Directory | Capabilities & Details |
| :--- | :--- | :--- |
| **Alamaria** | [`./Alamaria`](./Alamaria) | Full Aviary monitoring deployment with dual YOLO ONNX models, room tracking (Rooms 201–210), automated worker daemons, and Flask service API. |
| **UAE** | [`./UAE`](./UAE) | UAE regional deployment with specialized UAE Dashboard, RTSP multi-channel live stream ingestion, and telemetry logging. |
| **NOFA** | [`./NOFA`](./NOFA) | NOFA sanctuary deployment featuring NOFA Dashboard, high-capacity models (`yolo11l`/`yolo26l`), multi-room coverage (Rooms 01–40), and control center scripts. |

---

## 🧠 Core Architecture

* **Computer Vision Engine**: Ultralytics YOLO & custom-trained ONNX models (`couple100best.onnx`, `Eatingbest100.onnx`, `best100.onnx`, `yolo11l`, `yolo26l`).
* **Multi-Object Tracking**: Custom tracker (`bird_tracker.py`) tracking individual birds across room perches, feeding boxes, and zones.
* **Control Center**: Operator dashboards for live room streams, detection counts, and health status in real time.
* **Microservices**: Background workers (`monitoring_worker.py`), Flask API (`falcon_service.py`), and health validation utilities.

---

## 🚀 Quick Start (Any Site)

To run any site (e.g. Alamaria, UAE, or NOFA):
```bash
cd Alamaria
# or cd UAE
# or cd NOFA

# Run Control Center
Falcon_Control_Center.bat

# Or run monitoring directly:
python app.py
```
