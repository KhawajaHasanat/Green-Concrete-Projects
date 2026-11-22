"""
dashboard_overlay.py
====================
Renders a premium 3-column AI Analytics Dashboard directly onto the
detection-saved image using pure NumPy + OpenCV.

Layout
------
  [ LEFT SIDEBAR – AI Insights ][ CENTER – Camera Image ][ RIGHT SIDEBAR – Live Analytics ]

The center camera image is NEVER cropped, distorted, or overlaid.
Both sidebars are drawn beside it as separate panels, then all three
columns are hstack'd into a single wide frame.

Usage
-----
    from modules.dashboard_overlay import render_dashboard

    composite = render_dashboard(camera_frame, data)
    # 'composite' is a new BGR numpy array ready for cv2.imwrite / cv2.imencode
"""

import cv2
import numpy as np
import math
import time
from datetime import datetime
from typing import Optional, Dict, Any, List, Tuple

# ──────────────────────────────────────────────────────────────────────────────
# Theme constants  (dark-mode palette)
# ──────────────────────────────────────────────────────────────────────────────
BG           = (20, 14, 11)           # #0B0E14  – near-black background (BGR)
PANEL_BG     = (38, 28, 22)           # slightly lighter – glass panel fill
PANEL_BORDER = (60, 48, 38)           # subtle 1-px border colour
GREEN        = (152, 213, 62)         # #3ED598  – status-positive / female
BLUE         = (255, 161, 78)         # #4EA1FF  – secondary data / male
WHITE        = (240, 240, 240)
GRAY         = (130, 130, 130)
MUTED        = (90,  90,  90)
RED_C        = (60,  60,  200)        # confidence < 50 % (BGR)
YELLOW_C     = (40, 190, 220)         # confidence 50-80 % (BGR)
GREEN_C      = GREEN                  # confidence > 80 %

SIDEBAR_W    = 420                    # px - each sidebar column width
FONT         = cv2.FONT_HERSHEY_SIMPLEX

# Individual colour map  (shared constant – female=green, male=blue)
IND_COLOR    = {"female": GREEN, "male": BLUE}

# ──────────────────────────────────────────────────────────────────────────────
# Low-level drawing helpers
# ──────────────────────────────────────────────────────────────────────────────

def _rect(img, x1, y1, x2, y2, color, alpha=1.0, radius=0):
    x1, y1, x2, y2 = int(x1), int(y1), int(x2), int(y2)
    if alpha < 1.0:
        overlay = img.copy()
        cv2.rectangle(overlay, (x1, y1), (x2, y2), color, -1)
        cv2.addWeighted(overlay, alpha, img, 1 - alpha, 0, img)
    else:
        cv2.rectangle(img, (x1, y1), (x2, y2), color, -1)


def _text(img, txt, x, y, color=WHITE, scale=0.45, thick=1, shadow=True):
    if shadow:
        cv2.putText(img, txt, (x + 1, y + 1), FONT, scale, (0, 0, 0), thick + 1, cv2.LINE_AA)
    cv2.putText(img, txt, (x, y), FONT, scale, color, thick, cv2.LINE_AA)


def _vline(img, x, y1, y2, color=PANEL_BORDER):
    cv2.line(img, (int(x), int(y1)), (int(x), int(y2)), color, 1)


def _hline(img, y, x1, x2, color=PANEL_BORDER):
    cv2.line(img, (int(x1), int(y)), (int(x2), int(y)), color, 1)


def _section_label(img, text, x, y, width):
    spaced = "  ".join(text.upper())
    _text(img, spaced, x, y, MUTED, scale=0.45, thick=1, shadow=False)


def _card(img, x1, y1, x2, y2, alpha=0.82):
    _rect(img, x1, y1, x2, y2, PANEL_BG, alpha=alpha)
    cv2.rectangle(img, (int(x1), int(y1)), (int(x2), int(y2)), PANEL_BORDER, 1)


def _progress_bar(img, x, y, w, h, pct: float, color=GREEN):
    cv2.rectangle(img, (x, y), (x + w, y + h), MUTED, -1)
    filled = int(w * min(max(pct, 0), 100) / 100)
    if filled > 0:
        cv2.rectangle(img, (x, y), (x + filled, y + h), color, -1)
    cv2.rectangle(img, (x, y), (x + w, y + h), PANEL_BORDER, 1)


def _circle_dot(img, cx, cy, r, color, filled=True):
    cv2.circle(img, (int(cx), int(cy)), r, color, -1 if filled else 1, cv2.LINE_AA)


def _pulsing_dot(img, cx, cy, frame_ts, r=5):
    pulse = abs(math.sin(frame_ts * 3)) * 0.6 + 0.4
    pulse_r = max(3, int(r * pulse))
    color = tuple(int(c * pulse) for c in GREEN)
    _circle_dot(img, cx, cy, pulse_r, color)


def _draw_posture_icon(img, cx, cy, pose, color):
    # Draw a custom geometric icon based on the pose
    # 'wings_spread', 'low', 'active'
    cx, cy = int(cx), int(cy)
    if pose == "wings_spread":
        # Draw a V shape for wings
        pts = np.array([[cx - 5, cy - 3], [cx, cy + 3], [cx + 5, cy - 3]], np.int32)
        cv2.polylines(img, [pts], False, color, 2, cv2.LINE_AA)
    elif pose == "low":
        # Draw a flat crouch line with a small dot for head
        cv2.line(img, (cx - 4, cy + 2), (cx + 4, cy + 2), color, 2, cv2.LINE_AA)
        cv2.circle(img, (cx - 2, cy - 1), 1, color, -1, cv2.LINE_AA)
    else: # 'active' or unknown
        # Stand tall (vertical-ish line + head)
        cv2.line(img, (cx, cy - 2), (cx, cy + 3), color, 2, cv2.LINE_AA)
        cv2.circle(img, (cx, cy - 4), 1, color, -1, cv2.LINE_AA)


def _draw_clock_icon(img, cx, cy, r, color):
    cv2.circle(img, (cx, cy), r, color, 1, cv2.LINE_AA)
    cv2.line(img, (cx, cy), (cx, cy - r + 3), color, 1, cv2.LINE_AA)
    cv2.line(img, (cx, cy), (cx + r - 3, cy + 1), color, 1, cv2.LINE_AA)


def _draw_heart_icon(img, cx, cy, color):
    # Hollow heart approximation using OpenCV
    cv2.ellipse(img, (cx - 4, cy - 3), (4, 4), 0, 135, 360, color, 2, cv2.LINE_AA)
    cv2.ellipse(img, (cx + 4, cy - 3), (4, 4), 0, 180, 405, color, 2, cv2.LINE_AA)
    cv2.line(img, (cx - 7, cy - 1), (cx, cy + 8), color, 2, cv2.LINE_AA)
    cv2.line(img, (cx + 7, cy - 1), (cx, cy + 8), color, 2, cv2.LINE_AA)


def _draw_activity_logo(img, cx, cy, act_type, fallback_color):
    import os
    logo_map = {
        "eating": "Falcon_Eating.png",
        "mating": "Falcon_Mating.png",
        "falcon together": "Falcon_together.png",
        "flying": "Falcon_Flying.png",
        "falcon moving": "Falcon_Flying.png", 
        "eggs": "eggs.png"
    }
    filename = logo_map.get(act_type.lower())
    if not filename:
        _draw_heart_icon(img, cx, cy, fallback_color)
        return
        
    path = os.path.join(r"F:\Mini Server - Falcon\Falcon ERP Pics\Logos", filename)
    if not os.path.exists(path):
        _draw_heart_icon(img, cx, cy, fallback_color)
        return
        
    icon = cv2.imread(path, cv2.IMREAD_UNCHANGED)
    if icon is None:
        _draw_heart_icon(img, cx, cy, fallback_color)
        return
        
    r = 17 if "eating" in filename.lower() else 15
    icon = cv2.resize(icon, (r*2, r*2))
    
    y1, y2 = max(0, cy-r), min(img.shape[0], cy+r)
    x1, x2 = max(0, cx-r), min(img.shape[1], cx+r)
    roi = img[y1:y2, x1:x2]
    
    # Fast alpha blending with forced white color
    if icon.shape[2] == 4:
        alpha = icon[:,:,3] / 255.0
        alpha = np.dstack([alpha]*3)
        # Replace original black pixels with white (255)
        fg = np.full_like(icon[:,:,:3], 255)
        roi[:] = (fg * alpha + roi * (1 - alpha)).astype(np.uint8)
    else:
        # Fallback if no alpha channel
        roi[:] = cv2.bitwise_not(icon[:,:,:3])


def _draw_avatar(img, img_path, cx, cy, r):
    import os
    if not os.path.exists(img_path):
        cv2.circle(img, (cx, cy), r, (80, 80, 80), -1, cv2.LINE_AA)
        return
    avatar = cv2.imread(img_path)
    if avatar is None:
        cv2.circle(img, (cx, cy), r, (80, 80, 80), -1, cv2.LINE_AA)
        return
    avatar = cv2.resize(avatar, (r*2, r*2))
    mask = np.zeros((r*2, r*2), dtype=np.uint8)
    cv2.circle(mask, (r, r), r, 255, -1, cv2.LINE_AA)
    
    y1, y2 = max(0, cy-r), min(img.shape[0], cy+r)
    x1, x2 = max(0, cx-r), min(img.shape[1], cx+r)
    # Adjust for boundaries if needed, though they shouldn't clip in normal sidebar
    roi = img[y1:y2, x1:x2]
    idx = mask == 255
    roi[idx] = avatar[idx]


# ──────────────────────────────────────────────────────────────────────────────
# Data helpers
# ──────────────────────────────────────────────────────────────────────────────

def _conf_color(conf: float):
    if conf >= 80:
        return GREEN_C
    elif conf >= 50:
        return YELLOW_C
    return RED_C


def _fmt_duration(seconds: int) -> str:
    h = seconds // 3600
    m = (seconds % 3600) // 60
    s = seconds % 60
    return f"{h:02d}:{m:02d}:{s:02d}"


def _truncate(text: str, max_chars: int) -> str:
    return text if len(text) <= max_chars else text[:max_chars - 1] + "..."


# ──────────────────────────────────────────────────────────────────────────────
# RIGHT SIDEBAR
# ──────────────────────────────────────────────────────────────────────────────

def _build_right_sidebar(height: int, data: Dict[str, Any]) -> np.ndarray:
    panel = np.full((height, SIDEBAR_W, 3), BG, dtype=np.uint8)
    y = 0
    pad = 20

    # Header
    _rect(panel, 0, 0, SIDEBAR_W, 90, PANEL_BG)
    _hline(panel, 90, 0, SIDEBAR_W)
    _text(panel, "FALCON NEST CAM", pad, 36, WHITE, scale=0.75, thick=2)
    _text(panel, "LIVE  ANALYTICS", pad, 64, BLUE, scale=0.55, thick=1, shadow=False)
    _pulsing_dot(panel, SIDEBAR_W - 26, 45, time.time(), r=6)
    y = 110

    # Time & Date
    _card(panel, pad, y, SIDEBAR_W - pad, y + 120)
    _section_label(panel, "time & date", pad + 10, y + 24, SIDEBAR_W - 2 * pad)
    ts_raw = data.get("detection", {}).get("timestamp", "")
    try:
        if "T" in ts_raw and ("AM" in ts_raw or "PM" in ts_raw):
            dt = datetime.strptime(ts_raw, "%Y-%m-%dT%I:%M:%S %p")
        else:
            dt = datetime.fromisoformat(ts_raw.replace("Z", "+00:00"))
        time_str = dt.strftime("%I:%M:%S %p")
        date_str = dt.strftime("%b %d, %Y")
    except Exception:
        now = datetime.now()
        time_str = now.strftime("%I:%M:%S %p")
        date_str = now.strftime("%b %d, %Y")
        
    _draw_clock_icon(panel, pad + 28, y + 74, 16, GRAY)
    _text(panel, time_str, pad + 58, y + 66, WHITE, scale=0.95, thick=2)
    _text(panel, date_str, pad + 58, y + 96, GRAY, scale=0.55, thick=1, shadow=False)
    y += 140

    # Activity Status
    activity = data.get("activity", {})
    act_type = activity.get("type", "unknown")
    act_label = act_type.title() if act_type != "unknown" else "Monitoring..."
    act_state = activity.get("state", "Idle")
    state_color = {
        "Detected": GREEN, "detected": GREEN,
        "Uncertain": YELLOW_C, "uncertain": YELLOW_C,
    }.get(act_state, GRAY)

    _card(panel, pad, y, SIDEBAR_W - pad, y + 120)
    _section_label(panel, "activity status", pad + 10, y + 24, SIDEBAR_W - 2 * pad)
    
    # Draw activity sub-box with icon
    _rect(panel, pad + 10, y + 42, pad + 64, y + 96, PANEL_BG, alpha=0.5)
    cv2.rectangle(panel, (pad + 10, y + 42), (pad + 64, y + 96), PANEL_BORDER, 1)
    _draw_activity_logo(panel, pad + 37, y + 69, act_type, state_color)
    
    _text(panel, _truncate(act_label, 20), pad + 80, y + 66, WHITE, scale=0.65, thick=2)
    _text(panel, act_state, pad + 80, y + 94, state_color, scale=0.55, thick=1, shadow=False)
    y += 140

    # Behavior Detection
    behavior = data.get("behavior", {})
    beh_name = behavior.get("name", "---")
    beh_conf = float(behavior.get("confidence", 0))
    beh_color = _conf_color(beh_conf)

    _card(panel, pad, y, SIDEBAR_W - pad, y + 130)
    _section_label(panel, "behavior detection", pad + 10, y + 24, SIDEBAR_W - 2 * pad)
    _text(panel, _truncate(beh_name, 26), pad + 10, y + 54, WHITE, scale=0.65, thick=1)
    _text(panel, f"Confidence: {int(beh_conf)}%", pad + 10, y + 84, GRAY, scale=0.55, thick=1, shadow=False)
    
    bar_x = pad + 10
    bar_y = y + 98
    bar_w = SIDEBAR_W - 2 * pad - 20
    _progress_bar(panel, bar_x, bar_y, bar_w, 14, beh_conf, beh_color)
    y += 150

    # Pair Identification (static)
    pair = data.get("pair", {})
    female_id = pair.get("female", {}).get("id", "F-2025-01")
    female_role = pair.get("female", {}).get("role")
    male_id = pair.get("male", {}).get("id", "M-2025-01")
    male_role = pair.get("male", {}).get("role")

    _card(panel, pad, y, SIDEBAR_W - pad, y + 190)
    _section_label(panel, "pair identification", pad + 10, y + 24, SIDEBAR_W - 2 * pad)
    
    _draw_avatar(panel, r"f:\Mini Server - Falcon\Falcon ERP Pics\1.jpg", pad + 36, y + 70, 28)
    _text(panel, f"Female ({female_role})", pad + 76, y + 60, WHITE, scale=0.60, thick=1, shadow=False)
    _text(panel, f"ID: {female_id}", pad + 76, y + 86, GRAY, scale=0.50, thick=1, shadow=False)
    
    _draw_avatar(panel, r"f:\Mini Server - Falcon\Falcon ERP Pics\2.jpg", pad + 36, y + 142, 28)
    _text(panel, f"Male ({male_role})", pad + 76, y + 132, WHITE, scale=0.60, thick=1, shadow=False)
    _text(panel, f"ID: {male_id}", pad + 76, y + 158, GRAY, scale=0.50, thick=1, shadow=False)
    y += 210

    # Posture Tracking
    posture = data.get("posture", {})
    f_pose = posture.get("female", {})
    m_pose = posture.get("male",   {})

    _card(panel, pad, y, SIDEBAR_W - pad, y + 130)
    _section_label(panel, "posture tracking", pad + 10, y + 24, SIDEBAR_W - 2 * pad)

    for row_i, (label, pdata, ind_color) in enumerate([
        ("Female", f_pose, GREEN),
        ("Male",   m_pose, BLUE),
    ]):
        ry = y + 44 + row_i * 38
        track_ok = pdata.get("trackingStatus", "lost") == "active"
        dot_col  = GREEN if track_ok else GRAY
        pose_lbl = pdata.get("label", "Unknown")
        pose_type = pdata.get("pose", "active")
        _draw_posture_icon(panel, pad + 18, ry + 6, pose_type, ind_color)
        _text(panel, label, pad + 38, ry + 12, WHITE, scale=0.55, thick=1, shadow=False)
        _text(panel, _truncate(pose_lbl, 18), pad + 116, ry + 12, GRAY, scale=0.55, thick=1, shadow=False)
        _circle_dot(panel, SIDEBAR_W - pad - 16, ry + 8, 7, dot_col)
    y += 150

    # Location
    cam_data = data.get("camera", {})
    room_lbl = f"Room {cam_data.get('room', '---')}"
    cam_lbl  = f"Camera {cam_data.get('cameraId', '---')}"

    _card(panel, pad, y, SIDEBAR_W - pad, y + 110)
    _section_label(panel, "location", pad + 10, y + 24, SIDEBAR_W - 2 * pad)
    _text(panel, room_lbl, pad + 10, y + 54, WHITE,  scale=0.70, thick=2)
    _text(panel, cam_lbl,  pad + 10, y + 84, GRAY, scale=0.55, thick=1, shadow=False)
    y += 130

    return panel


# ──────────────────────────────────────────────────────────────────────────────
# LEFT SIDEBAR
# ──────────────────────────────────────────────────────────────────────────────

def _draw_movement_paths(panel, mx, my, mw, mh, movement: Dict):
    cv2.rectangle(panel, (mx, my), (mx + mw, my + mh), (15, 12, 10), -1)
    cv2.rectangle(panel, (mx, my), (mx + mw, my + mh), PANEL_BORDER, 1)

    for role, color in [("female", GREEN), ("male", BLUE)]:
        path_pts = movement.get(role, {}).get("path", [])
        if not path_pts:
            continue
        raw_pts = [(p.get("x", 0), p.get("y", 0)) for p in path_pts]
        if len(raw_pts) < 2:
            continue
        xs = [p[0] for p in raw_pts]
        ys = [p[1] for p in raw_pts]
        x_min, x_max = min(xs), max(xs)
        y_min, y_max = min(ys), max(ys)
        def norm(v, lo, hi, out_lo, out_hi):
            if hi == lo: return (out_lo + out_hi) // 2
            return int(out_lo + (v - lo) / (hi - lo) * (out_hi - out_lo))
        pts_mapped = [
            (norm(p[0], x_min, x_max, mx + 4, mx + mw - 4),
             norm(p[1], y_min, y_max, my + 4, my + mh - 4))
            for p in raw_pts
        ]
        n = len(pts_mapped)
        for i in range(n - 1):
            frac = (i + 1) / n
            faded = tuple(int(c * frac) for c in color)
            cv2.line(panel, pts_mapped[i], pts_mapped[i + 1], faded, 1, cv2.LINE_AA)
        cv2.circle(panel, pts_mapped[-1], 3, color, -1, cv2.LINE_AA)


def _draw_heatmap(panel, hx, hy, hw, hh, heatmap_data: Dict, camera_frame: np.ndarray):
    if camera_frame is not None:
        bg_canvas = cv2.resize(camera_frame, (hw, hh))
        bg_canvas = cv2.addWeighted(bg_canvas, 0.4, np.zeros_like(bg_canvas), 0.6, 0)
    else:
        bg_canvas = np.zeros((hh, hw, 3), dtype=np.uint8)
        
    canvas = np.zeros((hh, hw, 3), dtype=np.uint8)
    pts = heatmap_data.get("points", [])
    if pts:
        for pt in pts:
            raw_x = pt.get("x", 0)
            raw_y = pt.get("y", 0)
            px = int(raw_x / 1920 * hw) if raw_x > 1 else int(raw_x * hw)
            py = int(raw_y / 1080 * hh) if raw_y > 1 else int(raw_y * hh)
            w = max(1, int(pt.get("weight", 0.5) * 30))
            cv2.circle(canvas, (px, py), w, (255, 255, 255), -1)
        canvas = cv2.GaussianBlur(canvas, (21, 21), 0)
        gray = canvas[:, :, 0]
        colored = cv2.applyColorMap(gray, cv2.COLORMAP_JET)
        
        # Overlay heatmap using alpha mask based on gray density
        mask = (gray > 0).astype(np.float32) / 255.0
        mask = np.dstack([mask] * 3)
        final = (colored * mask + bg_canvas * (1 - mask)).astype(np.uint8)
        panel[hy:hy + hh, hx:hx + hw] = final
    else:
        panel[hy:hy + hh, hx:hx + hw] = bg_canvas

    cv2.rectangle(panel, (hx, hy), (hx + hw, hy + hh), PANEL_BORDER, 1)

    legend_x = hx + hw + 4
    legend_w = 10
    for row in range(hh):
        frac = 1 - row / max(hh - 1, 1)
        color_val = int(frac * 255)
        c_img = np.array([[[color_val, 0, 255 - color_val]]], dtype=np.uint8)
        mapped = cv2.applyColorMap(c_img, cv2.COLORMAP_JET)[0, 0]
        cv2.line(panel, (legend_x, hy + row), (legend_x + legend_w, hy + row),
                 (int(mapped[0]), int(mapped[1]), int(mapped[2])), 1)
    _text(panel, "Hi", legend_x, hy + 12, WHITE, scale=0.35, thick=1, shadow=False)
    _text(panel, "Lo", legend_x, hy + hh - 2, GRAY, scale=0.35, thick=1, shadow=False)


def _build_left_sidebar(height: int, data: Dict[str, Any], camera_frame: np.ndarray = None) -> np.ndarray:
    panel = np.full((height, SIDEBAR_W, 3), BG, dtype=np.uint8)
    y = 0
    pad = 20

    # Header
    _rect(panel, 0, 0, SIDEBAR_W, 90, PANEL_BG)
    _hline(panel, 90, 0, SIDEBAR_W)
    _text(panel, "AI  INSIGHTS", pad, 56, WHITE, scale=0.78, thick=2)
    y = 110

    # Interaction Heatmap
    heatmap = data.get("heatmap", {})
    win_sec = heatmap.get("windowSeconds", 90)

    _card(panel, pad, y, SIDEBAR_W - pad, y + 240)
    _section_label(panel, f"heatmap  ({win_sec}s)", pad + 10, y + 24, SIDEBAR_W - 2 * pad)
    hm_h = 186
    hm_w = SIDEBAR_W - 2 * pad - 32
    _draw_heatmap(panel, pad + 10, y + 36, hm_w, hm_h, heatmap, camera_frame)
    y += 260

    # Movement Tracking
    movement = data.get("movement", {})
    _card(panel, pad, y, SIDEBAR_W - pad, y + 250)
    _section_label(panel, "movement tracking", pad + 10, y + 24, SIDEBAR_W - 2 * pad)
    _circle_dot(panel, pad + 18, y + 50, 6, GREEN)
    _text(panel, "Female", pad + 32, y + 56, GREEN, scale=0.55, thick=1, shadow=False)
    _circle_dot(panel, pad + 114, y + 50, 6, BLUE)
    _text(panel, "Male", pad + 128, y + 56, BLUE, scale=0.55, thick=1, shadow=False)
    mv_h = 170
    mv_w = SIDEBAR_W - 2 * pad - 20
    _draw_movement_paths(panel, pad + 10, y + 66, mv_w, mv_h, movement)
    y += 270

    # Behavior Timeline
    tl = data.get("timeline", {})
    tl_label  = tl.get("eventLabel", "No active event")
    tl_status = tl.get("status", "---")
    tl_pct    = float(tl.get("progressPercent", 0))
    tl_start  = tl.get("startTime", "")
    tl_status_color = GREEN if tl_status.lower() == "ongoing" else GRAY

    _card(panel, pad, y, SIDEBAR_W - pad, y + 170)
    _section_label(panel, "behavior timeline", pad + 10, y + 24, SIDEBAR_W - 2 * pad)
    _text(panel, _truncate(tl_label, 24), pad + 10, y + 56, WHITE, scale=0.65, thick=1)
    try:
        dt_start = datetime.fromisoformat(tl_start.replace("Z", "+00:00"))
        start_lbl = dt_start.strftime("%H:%M")
    except Exception:
        start_lbl = "---"

    bar_x = pad + 10
    bar_y = y + 84
    bar_w = SIDEBAR_W - 2 * pad - 20
    _progress_bar(panel, bar_x, bar_y, bar_w, 14, tl_pct, tl_status_color)
    _text(panel, start_lbl, bar_x, bar_y + 30, MUTED, scale=0.50, thick=1, shadow=False)
    _text(panel, "Now", bar_x + bar_w - 38, bar_y + 30, MUTED, scale=0.50, thick=1, shadow=False)
    
    _circle_dot(panel, pad + 18, y + 140, 6, tl_status_color)
    _text(panel, tl_status, pad + 36, y + 146, tl_status_color, scale=0.58, thick=1, shadow=False)
    y += 190

    # Key Metrics
    metrics = data.get("metrics", {})
    dur_s  = int(metrics.get("durationSeconds", 0))
    wing_f = float(metrics.get("wingSpreadFemalePct", 0))
    stat_m = float(metrics.get("stationaryMalePct", 0))
    conf_g = float(metrics.get("behaviorConfidencePct", 0))

    rows = [
        ("Duration",         _fmt_duration(dur_s), GRAY),
        ("Wing Spread (F)",  f"{wing_f:.0f}%",     GREEN),
        ("Stationary (M)",   f"{stat_m:.0f}%",     BLUE),
        ("Confidence",       f"{conf_g:.0f}%",     _conf_color(conf_g)),
    ]

    card_h = 30 + len(rows) * 38 + 16
    _card(panel, pad, y, SIDEBAR_W - pad, y + card_h)
    _section_label(panel, "key metrics", pad + 10, y + 24, SIDEBAR_W - 2 * pad)
    for i, (lbl, val, col) in enumerate(rows):
        ry = y + 54 + i * 38
        _text(panel, lbl, pad + 10, ry + 12, MUTED, scale=0.55, thick=1, shadow=False)
        _text(panel, val, SIDEBAR_W - 110, ry + 12, col,  scale=0.65, thick=1, shadow=False)

    return panel


# ──────────────────────────────────────────────────────────────────────────────
# Public entry-point
# ──────────────────────────────────────────────────────────────────────────────

def render_dashboard(camera_frame: np.ndarray, data: Dict[str, Any]) -> np.ndarray:
    """
    Compose a 3-column dashboard image:
      [ Left Sidebar | Camera Frame (unchanged) | Right Sidebar ]

    Args:
        camera_frame : The original BGR detection frame – NEVER modified.
        data         : Analytics data dict matching the JSON contract in the spec.

    Returns:
        BGR numpy array (new allocation, wider than camera_frame).
    """
    cam_h, cam_w = camera_frame.shape[:2]

    left_panel  = _build_left_sidebar(cam_h, data, camera_frame)
    right_panel = _build_right_sidebar(cam_h, data)

    def _fit_height(panel, target_h):
        ph = panel.shape[0]
        if ph == target_h:
            return panel
        if ph > target_h:
            return panel[:target_h]
        pad_img = np.full((target_h - ph, SIDEBAR_W, 3), BG, dtype=np.uint8)
        return np.vstack([panel, pad_img])

    left_panel  = _fit_height(left_panel,  cam_h)
    right_panel = _fit_height(right_panel, cam_h)

    left_panel[:, -1]  = PANEL_BORDER
    right_panel[:, 0]  = PANEL_BORDER

    # Swap sidebars as requested: Right panel goes to the left, Left panel goes to the right
    # (The variable names 'left_panel'/'right_panel' reflect their original design, but we map them inverted)
    composite = np.hstack([right_panel, camera_frame, left_panel])
    return composite
