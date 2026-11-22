# Force OpenCV to use TCP for RTSP (avoids UDP packet loss)
import os
os.environ["OPENCV_FFMPEG_CAPTURE_OPTIONS"] = "rtsp_transport;tcp|stimeout;5000000"
"""
╔══════════════════════════════════════════════════════════════════╗
║   BIRD DETECTION & TRACKING  —  YOLOv8n + BoT-SORT              ║
║      Dual-Camera • Independent Windows • Room 208                ║
╚══════════════════════════════════════════════════════════════════╝

 Requirements:
   pip install ultralytics opencv-python numpy

 Usage:
   python bird_tracker.py                   # dual-camera RTSP (default)
   python bird_tracker.py --cam1 <url>      # override Camera 1 URL
   python bird_tracker.py --cam2 <url>      # override Camera 2 URL

 Controls (apply to both windows):
   Q / ESC  – quit
   SPACE    – pause / resume
   S        – save screenshot (both cameras)
   T        – toggle track trails
   B        – toggle bounding boxes
   I        – toggle info panel
"""

import argparse
import sys
import time
import threading
import os
import json
import subprocess
from collections import defaultdict
from datetime import datetime

import cv2
import numpy as np

# ─── graceful import ──────────────────────────────────────────────────────────
try:
    from ultralytics import YOLO
except ImportError:
    print("\n[ERROR] ultralytics not found.\n  Run:  pip install ultralytics\n")
    sys.exit(1)

# ─── STARTUP VALIDATION ──────────────────────────────────────────────────────
def _check_folders():
    """Ensure required folders exist."""
    print("  [1/7] Checking folders …")
    folders = ["models", "data", "data/logs", "data/screenshots"]

    # Add Binjarra Falcon AI detection folders
    base_dir = r"D:\Ai Bot\Binjarra_Falcon_Ai\Detection"
    folders.append(base_dir)

    # Create room folders
    for room_name in ROOM_CONFIG.keys():
        room_folder = os.path.join(base_dir, room_name)
        folders.append(room_folder)
        # Each room has subfolders for different detection categories
        categories = ["Falcon Moving", "Falcon Together", "Falcon Eating", "Eggs", "Falcon Mating"]
        for category in categories:
            cat_folder = os.path.join(room_folder, category)
            folders.append(cat_folder)

    for folder in folders:
        if not os.path.exists(folder):
            os.makedirs(folder, exist_ok=True)
            print(f"         Created: {folder.replace('D:\\Ai Bot\\', '')}/")
    print("         All folders ready ✓")

def _check_logs():
    """Create log files if needed."""
    print("  [2/6] Checking log files …")
    log_file = f"data/logs/tracking_{datetime.now().strftime('%Y-%m-%d')}.json"
    if not os.path.exists(log_file):
        with open(log_file, 'w') as f:
            json.dump([], f)
    print(f"         Log file: {log_file} ✓")

def _check_dependencies():
    """Verify required packages are installed."""
    print("  [3/6] Checking dependencies …")
    # Map package names to their actual import names
    required = {
        "ultralytics": "ultralytics",
        "opencv-python": "cv2",
        "numpy": "numpy"
    }
    missing = []
    for pkg_name, import_name in required.items():
        try:
            __import__(import_name)
            print(f"         ✓ {pkg_name}")
        except ImportError:
            missing.append(pkg_name)

    if missing:
        print(f"         Missing: {', '.join(missing)}")
        print("         Run: pip install " + " ".join(missing))
        sys.exit(1)
    print("         All dependencies ready ✓")

def _check_hardware():
    """Check for GPU/CPU availability."""
    print("  [4/6] Checking hardware …")
    try:
        import torch
        if torch.cuda.is_available():
            gpu_name = torch.cuda.get_device_name(0)
            print(f"         GPU: {gpu_name} (~8-15 FPS per camera)")
        else:
            print("         No CUDA GPU — using CPU (~2-5 FPS per camera)")
    except ImportError:
        print("         No CUDA GPU — using CPU (~2-5 FPS per camera)")
    print("         Hardware ready ✓")

def _check_models():
    """Verify AI models are available."""
    print("  [5/6] Checking models …")
    for model_path in MODEL_PATHS:
        if not os.path.exists(model_path):
            print(f"         Downloading/Locating {model_path} …")
            try:
                model = YOLO(model_path)  # This will auto-download if not present
                print(f"         ✓ {model_path} ready")
            except Exception as e:
                print(f"         [WARNING] Could not load {model_path}: {e}")
        else:
            model_size = os.path.getsize(model_path) / (1024 * 1024)
            print(f"         ✓ {model_path} ({model_size:.1f} MB)")
    print("         All models checked ✓")

def _test_camera(url, timeout=10):
    """Test if camera URL is accessible."""
    cap = cv2.VideoCapture(url, cv2.CAP_FFMPEG)
    cap.set(cv2.CAP_PROP_OPEN_TIMEOUT_MSEC, timeout * 1000)
    cap.set(cv2.CAP_PROP_READ_TIMEOUT_MSEC, timeout * 1000)
    success = cap.isOpened()
    cap.release()
    return success

def _validate_cameras(mode, selected_room):
    """Test camera connectivity for selected rooms."""
    print("  [6/6] Testing cameras …")
    total_cameras = 0
    online_cameras = 0

    rooms_to_test = ROOM_CONFIG.items() if mode == 'all_rooms' else {selected_room: ROOM_CONFIG[selected_room]}.items()

    for room_name, cameras in rooms_to_test:
        print(f"         {room_name}:")
        for cam_id, rtsp_url in cameras.items():
            total_cameras += 1
            cam_ok = _test_camera(rtsp_url)
            status = "ONLINE" if cam_ok else "OFFLINE"
            if cam_ok:
                online_cameras += 1
            ip = rtsp_url.split('@')[1].split('/')[0]  # Extract IP from RTSP URL
            print(f"           {cam_id:>3} ({ip}): {status}")

    if online_cameras == 0:
        print("         ERROR: No cameras accessible. Check network/RTSP URLs.")
        sys.exit(1)
    elif online_cameras < total_cameras:
        print(f"         WARNING: {total_cameras - online_cameras} cameras offline — reduced coverage.")

    print(f"         Cameras ready: {online_cameras}/{total_cameras} online ✓")

def run_startup_validation(mode, selected_room):
    """Complete pre-flight validation sequence."""
    print("\n" + "="*60)
    print("  FALCON TRACKER STARTUP VALIDATION")
    print("="*60)

    _check_folders()
    _check_logs()
    _check_dependencies()
    _check_hardware()
    _check_models()
    _validate_cameras(mode, selected_room)

    print("\n" + "-"*60)
    print("  PRE-FLIGHT COMPLETE — READY TO TRACK")
    print("-"*60)

# ─── CONFIG ───────────────────────────────────────────────────────────────────

# Mode configuration
MODE = 'all_rooms'  # 'single_room' or 'all_rooms'
SELECTED_ROOM = 'Room_205'  # used only if MODE == 'single_room'

# Model toggles
ENABLE_BIRD_MODEL = True
ENABLE_EGG_MODEL = True
MODEL_PATHS = [
    "FalconVCS/models/yolo26n.pt",          # Primary tracker
    "FalconVCS/models/couple100best.pt",    # Behavior
    "FalconVCS/models/Eatingbest100.pt",    # Behavior
    "FalconVCS/models/Egg100.pt"            # Eggs
]
TRACKER_CFG        = "botsort.yaml"      # BoT-SORT
BIRD_CLASS_ID      = 14                  # COCO: "bird"
CONF_THRESH        = 0.35                # General detection threshold
IOU_THRESH         = 0.45
FLYING_CONF_THRESH = 0.70   # FLYING is only displayed when confidence >= 70%
TRAIL_LEN          = 40
PROXIMITY_ALERT_PX = 150    # Pixel distance below which falcons are "CLOSE"
FONT               = cv2.FONT_HERSHEY_DUPLEX
ROOM_LABEL         = "Room 208"

# ─── MULTI-ROOM CAMERA CONFIGURATION ──────────────────────────────────────
ROOM_CONFIG = {
    "Room_201": {
        "D10": "rtsp://admin:Majlis@12@192.168.15.29/0Streaming/Channels/1",
        "D29": "rtsp://admin:Majlis@12@192.168.15.12/0Streaming/Channels/1"
    },
    "Room_202": {
        "D12": "rtsp://admin:Majlis@12@192.168.15.10/0Streaming/Channels/1",
        "D19": "rtsp://admin:Majlis@12@192.168.15.31/0Streaming/Channels/1"
    },
    "Room_203": {
        "D23": "rtsp://admin:Majlis@12@192.168.15.16/0Streaming/Channels/1",
        "D14": "rtsp://admin:Majlis@12@192.168.15.18/0Streaming/Channels/1"
    },
    "Room_204": {
        "D4":  "rtsp://admin:Majlis@12@192.168.15.34/0Streaming/Channels/1",
        "D18": "rtsp://admin:Majlis@12@192.168.15.32/0Streaming/Channels/1"
    },
    "Room_205": {
        "D6":  "rtsp://admin:Majlis@12@192.168.15.26/0Streaming/Channels/1",
        "D13": "rtsp://admin:Majlis@12@192.168.15.5/0Streaming/Channels/1"
    },
    "Room_206": {
        "D28": "rtsp://admin:Majlis@12@192.168.15.23/0Streaming/Channels/1",
        "D31": "rtsp://admin:Majlis@12@192.168.15.27/0Streaming/Channels/1"
    },
    "Room_207": {
        "D2":  "rtsp://admin:Majlis@12@192.168.15.25/0Streaming/Channels/1",
        "D16": "rtsp://admin:Majlis@12@192.168.15.2/0Streaming/Channels/1"
    },
    "Room_208": {
        "D8":  "rtsp://admin:Majlis@12@192.168.15.4/0Streaming/Channels/1",
        "D30": "rtsp://admin:Majlis@12@192.168.15.15/0Streaming/Channels/1"
    },
    "Room_209": {
        "D15": "rtsp://admin:Majlis@12@192.168.15.33/0Streaming/Channels/1",
        "D21": "rtsp://admin:Majlis@12@192.168.15.14/0Streaming/Channels/1"
    },
    "Room_210": {
        "D11": "rtsp://admin:Majlis@12@192.168.15.17/0Streaming/Channels/1",
        "D32": "rtsp://admin:Majlis@12@192.168.15.30/0Streaming/Channels/1"
    }
}

# Window positions: CAM-1 on the left, CAM-2 on the right
WIN_W, WIN_H = 800, 450           # Each window size (px)
WIN_POS_CAM1 = (0,    30)         # (x, y) on screen
WIN_POS_CAM2 = (WIN_W + 10, 30)  # right of CAM-1 with small gap

# ─── ACTIVITY THRESHOLDS ─────────────────────────────────────────────────────
SPEED_MOVE_PX = 4.0
SPEED_FLY_PX  = 18.0
ASPECT_FLY    = 2.2
SMOOTH_WIN    = 10

ACTIVITY_META = {
    #  state       BGR colour
    'RESTING': (80,  200,  80),
    'MOVING':  (0,   200, 255),
    'FLYING':  (255, 180,   0),
}

# ─── GENDER MAP ──────────────────────────────────────────────────────────────
# Logical ID 1 → Male  |  Logical ID 2 → Female
GENDER_MAP = {
    1: ('Male',   (120, 180, 255)),   # soft blue
    2: ('Female', (255, 130, 200)),   # soft pink
}

# ─── COLOUR PALETTE ──────────────────────────────────────────────────────────
PALETTE = [
    (0, 200, 255), (255, 80, 180), (80, 255, 140), (255, 210, 0),
    (180, 80, 255), (0, 255, 200), (255, 120, 0),  (0, 140, 255),
]

def id_color(track_id: int):
    return PALETTE[track_id % len(PALETTE)]


# ─── LOGO ─────────────────────────────────────────────────────────────────────
_LOGO_PATH   = r"D:\Ai Bot\Binjarra-Falcon-Logo.png"
_logo_rgba   = None
_logo_loaded = False

def _load_logo():
    global _logo_rgba, _logo_loaded
    if _logo_loaded:
        return
    _logo_loaded = True
    try:
        logo = cv2.imread(_LOGO_PATH, cv2.IMREAD_UNCHANGED)
        if logo is not None:
            if logo.shape[2] == 3:
                logo = cv2.cvtColor(logo, cv2.COLOR_BGR2BGRA)
            _logo_rgba = logo
    except Exception:
        pass

def overlay_logo(img, target_h=55, margin=30):
    """Alpha-blend the company logo onto the top-left of img."""
    _load_logo()
    if _logo_rgba is None:
        return
    try:
        h, w     = img.shape[:2]
        lh, lw   = _logo_rgba.shape[:2]
        new_w    = max(1, int(lw * target_h / lh))
        logo_s   = cv2.resize(_logo_rgba, (new_w, target_h), interpolation=cv2.INTER_AREA)
        y1, x1   = margin, margin
        y2, x2   = min(y1 + target_h, h), min(x1 + new_w, w)
        rh, rw   = y2 - y1, x2 - x1
        if rh > 0 and rw > 0:
            crop    = logo_s[:rh, :rw]
            alpha   = crop[:, :, 3:4].astype(np.float32) / 255.0
            roi_f   = img[y1:y2, x1:x2].astype(np.float32)
            blended = (crop[:, :, :3].astype(np.float32) * alpha +
                       roi_f * (1.0 - alpha)).astype(np.uint8)
            img[y1:y2, x1:x2] = blended
    except Exception:
        pass


# ─── DRAWING HELPERS ─────────────────────────────────────────────────────────
def draw_box(img, x1, y1, x2, y2, color, thickness=2):
    """Corner-bracket bounding box (no full rectangle)."""
    L = int(min(x2 - x1, y2 - y1) * 0.22)
    pts = [
        ((x1, y1 + L), (x1, y1), (x1 + L, y1)),
        ((x2 - L, y1), (x2, y1), (x2, y1 + L)),
        ((x2, y2 - L), (x2, y2), (x2 - L, y2)),
        ((x1 + L, y2), (x1, y2), (x1, y2 - L)),
    ]
    for p in pts:
        cv2.polylines(img, [np.array(p, np.int32)], False, color, thickness, cv2.LINE_AA)


def draw_label(img, text, x, y, color, bg_alpha=0.6):
    """Pill-style label above the bounding box — plain text, no unicode."""
    (tw, th), _ = cv2.getTextSize(text, FONT, 0.50, 1)
    pad = 5
    x1b, y1b = x, y - th - 2 * pad
    x2b, y2b = x + tw + 2 * pad, y
    ov = img.copy()
    cv2.rectangle(ov, (x1b, y1b), (x2b, y2b), color, -1, cv2.LINE_AA)
    cv2.addWeighted(ov, bg_alpha, img, 1 - bg_alpha, 0, img)
    cv2.putText(img, text, (x1b + pad, y2b - pad), FONT, 0.50, (255, 255, 255), 1, cv2.LINE_AA)


def draw_trail(img, trail, color):
    pts = list(trail)
    for i in range(1, len(pts)):
        alpha = i / len(pts)
        thick = max(1, int(3 * alpha))
        fade  = tuple(int(c * alpha) for c in color)
        # cv2.line(img, pts[i - 1], pts[i], fade, thick, cv2.LINE_AA)


def draw_controls(img):
    """Bottom key-hint bar."""
    h, w = img.shape[:2]
    keys = "Q/ESC Quit  |  SPACE Pause  |  S Screenshot  |  T Trails  |  B Boxes  |  I Info"
    ov = img.copy()
    cv2.rectangle(ov, (0, h - 24), (w, h), (10, 10, 20), -1)
    cv2.addWeighted(ov, 0.65, img, 0.35, 0, img)
    cv2.putText(img, keys, (10, h - 7), FONT, 0.38, (140, 140, 140), 1, cv2.LINE_AA)


# ─── ACTIVITY CLASSIFIER ─────────────────────────────────────────────────────
def classify_activity(state, cx, cy, bw, bh):
    """Smooth-speed + aspect-ratio activity classifier."""
    state['positions'].append((cx, cy))
    if len(state['positions']) > SMOOTH_WIN + 1:
        state['positions'].pop(0)

    if len(state['positions']) >= 2:
        px, py = state['positions'][-2]
        speed  = ((cx - px) ** 2 + (cy - py) ** 2) ** 0.5
    else:
        speed = 0.0

    state['speeds'].append(speed)
    if len(state['speeds']) > SMOOTH_WIN:
        state['speeds'].pop(0)

    aspect = bw / max(bh, 1)
    state['aspects'].append(aspect)
    if len(state['aspects']) > SMOOTH_WIN:
        state['aspects'].pop(0)

    avg_speed  = sum(state['speeds'])  / max(len(state['speeds']),  1)
    avg_aspect = sum(state['aspects']) / max(len(state['aspects']), 1)

    if avg_speed >= SPEED_FLY_PX or avg_aspect >= ASPECT_FLY:
        activity = 'FLYING'
    elif avg_speed >= SPEED_MOVE_PX:
        activity = 'MOVING'
    else:
        activity = 'RESTING'

    state['activity'] = activity
    return activity


# ─── DISTANCE MODULE ─────────────────────────────────────────────────────────
def falcon_distance(centroids: dict):
    """
    Euclidean pixel distance between Male (ID 1) and Female (ID 2).
    Returns float or None if both are not detected in this camera.
    """
    if 1 not in centroids or 2 not in centroids:
        return None
    cx1, cy1 = centroids[1]
    cx2, cy2 = centroids[2]
    return float(np.sqrt((cx1 - cx2) ** 2 + (cy1 - cy2) ** 2))


# ─── PER-CAMERA STATUS PANEL ─────────────────────────────────────────────────
def draw_status_panel(img, falcon_states: dict, distance):
    """
    Draw a clean plain-text status panel in the bottom-right corner.

    Shows for each detected falcon:
        Male    RESTING
        Female  FLYING        (only if conf >= 70%, handled upstream)

    Below that, if both are detected:
        Distance: 342 px
        CLOSE  (if < PROXIMITY_ALERT_PX)
        BOTH PARENTS PRESENT

    No background box, no borders — plain text only.
    """
    h, w = img.shape[:2]
    x0   = w - 285
    y0   = h - 115   # start above the controls strip

    # ── Gender / Activity lines ───────────────────────────────────────────────
    for i, (fid, st) in enumerate(sorted(falcon_states.items())):
        activity    = st.get('activity', 'RESTING')
        act_col     = ACTIVITY_META.get(activity, (200, 200, 200))
        gender_name, _ = GENDER_MAP.get(fid, (f'Falcon #{fid}', None))
        text = f"{gender_name}  {activity}"
        # shadow
        cv2.putText(img, text, (x0 + 1, y0 + i * 26 + 1), FONT, 0.60, (0, 0, 0),   2, cv2.LINE_AA)
        cv2.putText(img, text, (x0,     y0 + i * 26),     FONT, 0.60, act_col,       1, cv2.LINE_AA)

    # ── Distance readout ─────────────────────────────────────────────────────
    dist_y = y0 + len(falcon_states) * 26 + 10
    if distance is not None:
        is_close   = distance < PROXIMITY_ALERT_PX
        dist_col   = (0, 140, 255) if is_close else (200, 200, 200)
        dist_text  = f"Distance: {distance:.0f} px"
        cv2.putText(img, dist_text, (x0 + 1, dist_y + 1), FONT, 0.55, (0, 0, 0), 2, cv2.LINE_AA)
        cv2.putText(img, dist_text, (x0,     dist_y),     FONT, 0.55, dist_col,   1, cv2.LINE_AA)
        if is_close:
            cv2.putText(img, "CLOSE",
                        (x0, dist_y + 22), FONT, 0.55, (0, 140, 255), 1, cv2.LINE_AA)
            dist_y += 22

    # ── Both parents indicator ────────────────────────────────────────────────
    if len(falcon_states) >= 2:
        cv2.putText(img, "BOTH PARENTS PRESENT",
                    (x0, dist_y + 22), FONT, 0.48, (80, 255, 80), 1, cv2.LINE_AA)


# ─── PER-CAMERA FRAME PROCESSOR ──────────────────────────────────────────────
def new_state():
    return {'positions': [], 'speeds': [], 'aspects': [], 'activity': 'RESTING'}


def process_frame(frame, models, id_map, falcon_states, trails,
                  show_trails, show_boxes, show_info):
    """
    Run YOLO tracking on one camera frame using primary model,
    and run detections using auxiliary models.

    Flying detections:
      - Activity classifier always runs (tracker keeps state).
      - Visuals (box, trail, dot, label) are only drawn when conf >= FLYING_CONF_THRESH (70%).

    Returns:
        frame_disp  : annotated frame
        bird_count  : number of falcons shown this frame
        centroids   : {logical_id: (cx, cy)} for distance calculation
    """
    if not models:
        return frame.copy(), 0, {}

    main_model = models[0]
    results = main_model.track(
        frame,
        persist=True,
        tracker=TRACKER_CFG,
        classes=[BIRD_CLASS_ID],
        conf=CONF_THRESH,
        iou=IOU_THRESH,
        verbose=False,
    )

    frame_disp  = frame.copy()
    bird_count  = 0
    centroids   = {}   # {logical_id: (cx, cy)}
    result      = results[0]

    if result.boxes is not None and len(result.boxes):
        boxes = result.boxes.xyxy.cpu().numpy().astype(int)
        confs = result.boxes.conf.cpu().numpy()
        ids   = (result.boxes.id.cpu().numpy().astype(int)
                 if result.boxes.id is not None
                 else [-(i + 1) for i in range(len(boxes))])

        # Keep top-2 by confidence
        detections   = sorted(zip(boxes, confs, ids), key=lambda x: x[1], reverse=True)[:2]
        bird_count   = len(detections)
        used_logical = {id_map[t] for _, _, t in detections if t in id_map}

        for (x1, y1, x2, y2), conf, tid in detections:
            # Assign logical ID (1=Male, 2=Female)
            if tid not in id_map:
                if 1 not in used_logical:
                    id_map[tid] = 1
                else:
                    id_map[tid] = 2
                used_logical.add(id_map[tid])
                trails[id_map[tid]].clear()

            logical_id = id_map[tid]
            color      = id_color(logical_id)
            cx, cy     = (x1 + x2) // 2, (y1 + y2) // 2
            bw, bh     = x2 - x1, y2 - y1

            # Always update activity state (keeps tracker running smoothly)
            activity = classify_activity(falcon_states[logical_id], cx, cy, bw, bh)
            act_col  = ACTIVITY_META.get(activity, (200, 200, 200))

            # Record centroid for distance calculation (always, regardless of display gate)
            centroids[logical_id] = (cx, cy)

            # ── FLYING CONFIDENCE GATE ────────────────────────────────────────
            # FLYING is only displayed when confidence >= 70%.
            # RESTING and MOVING are always displayed.
            flying_display_ok = (activity != 'FLYING') or (conf >= FLYING_CONF_THRESH)

            if not flying_display_ok:
                continue   # skip all drawing for this low-conf FLYING detection

            # Trail
            trail_col = act_col if activity == 'FLYING' else color
            trail     = trails[logical_id]
            trail.append((cx, cy))
            if len(trail) > TRAIL_LEN:
                trail.pop(0)
            if show_trails and len(trail) > 1:
                draw_trail(frame_disp, trail, trail_col)

            # Centroid dot
            cv2.circle(frame_disp, (cx, cy), 4, act_col, -1, cv2.LINE_AA)
            cv2.circle(frame_disp, (cx, cy), 8, act_col,  1, cv2.LINE_AA)

            # Bounding box
            if show_boxes:
                if activity == 'FLYING':
                    cv2.rectangle(frame_disp, (x1, y1), (x2, y2), act_col, 2)
                else:
                    draw_box(frame_disp, x1, y1, x2, y2, color, thickness=2)

            # Label: only gender + confidence (distance is in the status panel)
            if show_info:
                gender_name, _ = GENDER_MAP.get(logical_id, (f'Falcon #{logical_id}', None))
                label = f"{gender_name}  {conf:.0%}"
                draw_label(frame_disp, label, x1, y1, act_col)

    # ── AUXILIARY MODELS ──────────────────────────────────────────────────────
    if len(models) > 1:
        for aux_model in models[1:]:
            aux_results = aux_model.predict(
                frame,
                conf=CONF_THRESH,
                iou=IOU_THRESH,
                verbose=False
            )
            aux_res = aux_results[0]
            if aux_res.boxes is not None and len(aux_res.boxes):
                aux_boxes = aux_res.boxes.xyxy.cpu().numpy().astype(int)
                aux_confs = aux_res.boxes.conf.cpu().numpy()
                aux_cls   = aux_res.boxes.cls.cpu().numpy().astype(int)
                
                for (x1, y1, x2, y2), conf, cls_id in zip(aux_boxes, aux_confs, aux_cls):
                    name = aux_res.names[cls_id] if hasattr(aux_res, 'names') else f"Class {cls_id}"
                    aux_col = (0, 165, 255) # Orange for aux detections
                    if show_boxes:
                        cv2.rectangle(frame_disp, (x1, y1), (x2, y2), aux_col, 2)
                    if show_info:
                        label = f"{name} {conf:.0%}"
                        cv2.putText(frame_disp, label, (x1, max(y1 - 10, 0)),
                                  FONT, 0.6, aux_col, 2, cv2.LINE_AA)

    return frame_disp, bird_count, centroids


# ─── THREADED CAMERA READER ───────────────────────────────────────────────────
class CameraThread(threading.Thread):
    """
    Daemon thread that continuously reads frames from one RTSP source.
    The latest frame is always available via .read() (thread-safe).
    """
    MAX_FAILS = 10

    def __init__(self, src, name="Camera"):
        super().__init__(daemon=True)
        self.src       = src
        self.name      = name
        self.frame     = None
        self.lock      = threading.Lock()
        self.running   = True
        self.connected = False
        self._fails    = 0

    def _open(self):
        cap = cv2.VideoCapture(self.src, cv2.CAP_FFMPEG)
        cap.set(cv2.CAP_PROP_BUFFERSIZE,        1)
        cap.set(cv2.CAP_PROP_OPEN_TIMEOUT_MSEC, 8000)
        cap.set(cv2.CAP_PROP_READ_TIMEOUT_MSEC, 8000)
        return cap

    def run(self):
        cap = self._open()
        self.connected = cap.isOpened()
        if self.connected:
            print(f"  [{self.name}] Stream opened  "
                  f"({int(cap.get(cv2.CAP_PROP_FRAME_WIDTH))}x"
                  f"{int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT))} "
                  f"@ {cap.get(cv2.CAP_PROP_FPS):.0f} fps)")
        else:
            print(f"  [{self.name}] WARNING: Could not open stream.")

        while self.running:
            if not cap.isOpened():
                time.sleep(1.0)
                cap = self._open()
                self.connected = cap.isOpened()
                continue

            ret, frame = cap.read()
            if not ret:
                self._fails += 1
                if self._fails >= self.MAX_FAILS:
                    print(f"  [{self.name}] Reconnecting ...")
                    cap.release()
                    cap = self._open()
                    self._fails = 0
                    self.connected = cap.isOpened()
                time.sleep(0.05)
                continue

            self._fails = 0
            with self.lock:
                self.frame = frame

        cap.release()

    def read(self):
        with self.lock:
            return None if self.frame is None else self.frame.copy()

    def stop(self):
        self.running = False


# ─── MAIN ─────────────────────────────────────────────────────────────────────
def run(mode, selected_room, show_trails, show_boxes, show_info):
    # ── Startup validation ─────────────────────────────────────────────────────
    run_startup_validation(mode, selected_room)

    print("  System : Binjarra Falcon AI (Multi-Room)")
    print(f"  Models : {', '.join(MODEL_PATHS)}")
    print(f"  Rooms  : {len(ROOM_CONFIG)} (20 cameras total)")
    print(f"  Conf   : {CONF_THRESH}   IoU: {IOU_THRESH}")
    print(f"  Flying shown when conf >= {FLYING_CONF_THRESH:.0%}")
    print("  Loading models ...")

    # Load all models
    loaded_models = []
    for m_path in MODEL_PATHS:
        try:
            print(f"  Loading {m_path}...")
            loaded_models.append(YOLO(m_path))
            print(f"  ✓ {m_path} loaded successfully")
        except Exception as e:
            print(f"  [WARNING] Failed to load {m_path}: {e}")
    print("  All models loaded ✓")

    # Determine rooms to process and display
    if mode == 'single_room':
        rooms_to_process = [selected_room] if selected_room in ROOM_CONFIG else []
        display_rooms = rooms_to_process
    else:
        rooms_to_process = list(ROOM_CONFIG.keys())
        display_rooms = []  # No UI in All Rooms mode

    print("  Camera threads started ✓")
    print("  Models ready\n  Press Q / ESC to quit.\n")

    # ── Setup logging ─────────────────────────────────────────────────────────
    log_file = f"data/logs/tracking_{datetime.now().strftime('%Y-%m-%d')}.json"

    # ── Initialize camera threads for selected rooms ──────────────────────────────
    camera_threads = {}
    for room_name in rooms_to_process:
        cameras = ROOM_CONFIG[room_name]
        camera_threads[room_name] = {}
        for cam_id, rtsp_url in cameras.items():
            thread_name = f"{room_name}_{cam_id}"
            camera_threads[room_name][cam_id] = CameraThread(rtsp_url, name=thread_name)

    # Start all camera threads
    for room_name, cameras in camera_threads.items():
        for cam_id, thread in cameras.items():
            thread.start()
    time.sleep(3.0)  # Allow time for all cameras to connect

    # ── Per-room state management ─────────────────────────────────────────────
    room_states = {}
    for room_name in rooms_to_process:
        room_states[room_name] = {
            'id_maps': {cam_id: {} for cam_id in ROOM_CONFIG[room_name].keys()},
            'falcon_states': {cam_id: defaultdict(new_state) for cam_id in ROOM_CONFIG[room_name].keys()},
            'trails': {cam_id: defaultdict(list) for cam_id in ROOM_CONFIG[room_name].keys()},
            'windows': {},
            'frames': {}
        }

    # ── Create UI windows for display rooms ───────────────────────────────────
    if display_rooms:
        WIN_W = 640
        WIN_H = 480
        window_positions = {}  # room -> cam_id -> (x, y)
        x_offset = 0
        y_offset = 30
        max_windows_per_row = 5  # Limit windows per row for readability

        for room_name in display_rooms:
            cameras = ROOM_CONFIG[room_name]
            for cam_id in cameras.keys():
                win_name = f"{room_name} | {cam_id} — Q to quit"
                room_states[room_name]['windows'][cam_id] = win_name

                cv2.namedWindow(win_name, cv2.WINDOW_NORMAL)
                cv2.resizeWindow(win_name, WIN_W, WIN_H)
                cv2.moveWindow(win_name, x_offset, y_offset)

                x_offset += WIN_W + 10
                if x_offset > (WIN_W + 10) * max_windows_per_row:
                    x_offset = 0
                    y_offset += WIN_H + 50
        print("  Windows created ✓")
    else:
        print("  Running in background mode — no windows ✓")

    # ── Shared UI toggles ─────────────────────────────────────────────────────
    paused = False
    fps = 0.0
    t_prev = time.perf_counter()

    print("  Starting multi-room detection pipeline...")
    print("  Use Q/ESC to quit, SPACE to pause, S for screenshots")

    while True:
        # ── Key handling ──────────────────────────────────────────────────────
        key = cv2.waitKey(1) & 0xFF
        if key in (ord('q'), ord('Q'), 27):
            break
        if key == ord(' '):
            paused = not paused
        if key in (ord('s'), ord('S')):
            ts = datetime.now().strftime('%Y%m%d_%H%M%S')
            screenshots_taken = 0
            for room_name, room_state in room_states.items():
                for cam_id, frame in room_state['frames'].items():
                    if frame is not None:
                        fname = f"{room_name}_{cam_id}_{ts}.jpg"
                        cv2.imwrite(f"data/screenshots/{fname}", frame)
                        screenshots_taken += 1
            if screenshots_taken > 0:
                print(f"  Screenshots saved: {screenshots_taken} files")

        if key in (ord('t'), ord('T')):
            show_trails = not show_trails
        if key in (ord('b'), ord('B')):
            show_boxes = not show_boxes
        if key in (ord('i'), ord('I')):
            show_info = not show_info

        # ── Pause handling ────────────────────────────────────────────────────
        if paused:
            for room_name, room_state in room_states.items():
                for cam_id, frame in room_state['frames'].items():
                    if frame is not None:
                        frame_p = frame.copy()
                        cv2.putText(frame_p, "[PAUSED]", (20, 40),
                                  FONT, 0.9, (0, 80, 255), 2, cv2.LINE_AA)
                        if cam_id in room_state['windows']:
                            cv2.imshow(room_state['windows'][cam_id],
                                     cv2.resize(frame_p, (WIN_W, WIN_H)))
            continue

        # ── Event logging ──────────────────────────────────────────────────────
        current_time = datetime.now()
        events = []

        for room_name, room_state in room_states.items():
            for cam_id, falcon_st in room_state['falcon_states'].items():
                for fid, st in falcon_st.items():
                    if st.get('activity'):
                        events.append({
                            "timestamp": current_time.isoformat(),
                            "room": room_name,
                            "camera": cam_id,
                            "falcon_id": fid,
                            "gender": "Male" if fid == 1 else "Female",
                            "activity": st['activity'],
                            "confidence": 0.0
                        })

        # Write events to log file
        if events:
            try:
                with open(log_file, 'r') as f:
                    existing_events = json.load(f)
            except (FileNotFoundError, json.JSONDecodeError):
                existing_events = []

            existing_events.extend(events)
            with open(log_file, 'w') as f:
                json.dump(existing_events, f, indent=2)

        # ── Process frames for selected rooms/cameras ──────────────────────────────
        for room_name in rooms_to_process:
            cameras = ROOM_CONFIG[room_name]
            room_state = room_states[room_name]
            for cam_id, rtsp_url in cameras.items():
                camera_thread = camera_threads[room_name][cam_id]
                raw_frame = camera_thread.read()

                if raw_frame is not None:
                    frame_disp, bird_count, centroids = process_frame(
                        raw_frame, loaded_models,
                        room_state['id_maps'][cam_id],
                        room_state['falcon_states'][cam_id],
                        room_state['trails'][cam_id],
                        show_trails, show_boxes, show_info
                    )

                    # Room/camera info overlay removed as per user request

                    dist = falcon_distance(centroids)
                    draw_status_panel(frame_disp, dict(room_state['falcon_states'][cam_id]), dist)
                    overlay_logo(frame_disp)
                    draw_controls(frame_disp)

                    room_state['frames'][cam_id] = frame_disp
                    if cam_id in room_state['windows']:
                        cv2.imshow(room_state['windows'][cam_id],
                                 cv2.resize(frame_disp, (WIN_W, WIN_H)))

        # ── FPS calculation ───────────────────────────────────────────────────
        t_now = time.perf_counter()
        fps = 0.9 * fps + 0.1 * (1.0 / max(t_now - t_prev, 1e-6))
        t_prev = t_now

    # ── Cleanup ──────────────────────────────────────────────────────────────
    for room_name, cameras in camera_threads.items():
        for cam_id, thread in cameras.items():
            thread.stop()
            thread.join(timeout=3)

    cv2.destroyAllWindows()
    print("\n  Done. Goodbye\n")


# ─── ENTRY POINT ──────────────────────────────────────────────────────────────
def show_menu():
    """Display selection menu and return user's choice."""
    print("\n" + "="*60)
    print("  BINJARRA FALCON AI — STARTUP MENU")
    print("="*60)
    print("\nPlease choose a mode:")
    print("  1. Single Room (Live UI feed)")
    print("  2. All Rooms (Background Mode - No UI, logs only)")
    
    while True:
        try:
            mode_choice = int(input("\nEnter mode (1 or 2): ").strip())
            if mode_choice == 1:
                print("\nAvailable Rooms:")
                rooms = list(ROOM_CONFIG.keys())
                for i, room in enumerate(rooms, 1):
                    cameras = list(ROOM_CONFIG[room].keys())
                    print(f"  {i}. {room} (Cameras: {', '.join(cameras)})")
                
                while True:
                    try:
                        room_choice = int(input("\nEnter room number: ").strip())
                        if 1 <= room_choice <= len(rooms):
                            return 'single_room', rooms[room_choice-1]
                        else:
                            print("Invalid choice. Please enter a valid number.")
                    except ValueError:
                        print("Invalid input. Please enter a number.")
            
            elif mode_choice == 2:
                return 'all_rooms', None
            else:
                print("Invalid choice. Please enter 1 or 2.")
        except ValueError:
            print("Invalid input. Please enter a number.")

if __name__ == "__main__":
    parser = argparse.ArgumentParser(
        description="Multi-room falcon tracker — YOLOv8n + BoT-SORT"
    )
    parser.add_argument("--no-trails", action="store_true",
                        help="Start with trails disabled")
    parser.add_argument("--no-boxes",  action="store_true",
                        help="Start with bounding boxes disabled")
    parser.add_argument("--no-info",   action="store_true",
                        help="Start with labels disabled")
    args = parser.parse_args()

    # Show menu and get user choice
    mode, selected_room = show_menu()
    
    # We must set these globally so run() uses them
    MODE = mode
    SELECTED_ROOM = selected_room
    
    if MODE == 'single_room':
        print(f"\nStarting {selected_room} with UI...")
    else:
        print("\nStarting all rooms in background mode (no UI)...")

    run(
        mode=MODE,
        selected_room=SELECTED_ROOM,
        show_trails=not args.no_trails,
        show_boxes=not args.no_boxes,
        show_info=not args.no_info,
    )
