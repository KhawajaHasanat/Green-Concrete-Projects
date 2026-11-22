"""
dashboard_overlay_v2.py
=======================
NEW "Create Dashboard" overlay — Phase 1 Static Mockup.

Layout (matches reference screenshot)
--------------------------------------
  ┌────────────────────────────────────────────────────────────────────────┐
  │               HEADER  –  AI ANALYTICS · FALCON AI MONITORING           │
  ├──────────────┬─────────────────────────────────────────┬───────────────┤
  │  LEFT SIDEBAR│          CENTER CAMERA REGION           │ RIGHT SIDEBAR │
  │  (Male ♂)    │  static placeholder image + bbox badge  │  (Female ♀)   │
  │              │                                         │               │
  ├              │─────────────────────────────────────────│               ┤
  │              │ MatingReadiness|AIInsight|MatingProgress│               │
  ├              │─────────────────────────────────────────│               ┤
  │              │ FOOTER – Monitoring Date| Time| Camera  │               │
  └────────────────────────────────────────────────────────────────────────┘

Rules
-----
- The existing `dashboard_overlay.py` is NOT imported or modified.
- `falcon_detector.py` is NOT modified.
- All data is static / hardcoded in STATIC_DATA below.
  In Phase 2, replace the values in STATIC_DATA with live-data calls
  without touching any drawing code.

Usage
-----
    from modules.dashboard_overlay_v2 import render_dashboard_v2, STATIC_DATA

    composite = render_dashboard_v2(camera_frame, STATIC_DATA)
    # 'composite' is a BGR numpy array ready for cv2.imwrite
"""

import os
import re
import cv2
import numpy as np
import math
import time
from pathlib import Path
from datetime import datetime
from typing import Dict, Any, List, Tuple, Optional

# ── Falcon Profile data module (Excel-backed, stdlib only) ────────────────────
try:
    from modules.falcon_profile_data import get_falcon_profile
except ImportError:
    try:
        from falcon_profile_data import get_falcon_profile
    except ImportError:
        def get_falcon_profile(ring_no: str) -> dict:  # type: ignore[misc]
            """Stub — falcon_profile_data module not found."""
            return {}

# ══════════════════════════════════════════════════════════════════════════════
# ROOM RING NUMBER MAPPINGS (Rooms 201 to 210)
# ══════════════════════════════════════════════════════════════════════════════

ROOM_RING_NUMBERS: Dict[str, Dict[str, str]] = {
    # ── Block A (Rooms 01 to 40) Verified from NOFA Dashboard ────────────────
    "01": {"female": "ZG 15 0 18 0275", "male": "15 WW JF AL FALCON"},
    "02": {"female": "2520 UAE GOV X", "male": "010 ECWP F24M1"},
    "03": {"female": "00153 ECWP F23M", "male": "A-088-MF-2022"},
    "04": {"female": "2520 UAE GOV X", "male": "NO RING GYR"},
    "05": {"female": "ZG 14. 019 0410", "male": "CENTURION 352 23"},
    "06": {"female": "12916 UAE G", "male": "A 24029 X"},
    "07": {"female": "00208 ECWP F22 M", "male": "HERITAGE 24 028"},
    "08": {"female": "2553 DESERT FALCONS", "male": "AL ANDULUS 22 A3 C4"},
    "09": {"female": "5722 UAEG", "male": "97 AD FALCON 23 W"},
    "10": {"female": "CA 23 512", "male": "8882 UAEG X"},
    "11": {"female": "CENTURION 455 22", "male": "DK 9830 055 23"},
    "12": {"female": "CENTURION 451 23", "male": "CENTURION 530 22"},
    "13": {"female": "A 8249 X", "male": "ZG14. 023 0153"},
    "14": {"female": "237 MAGNIUM", "male": "TARGA 100 SI 23 108"},
    "15": {"female": "BINJARRA 4093", "male": "FALCON CENTER 24 1380 FN11"},
    "16": {"female": "7812 UAEG X", "male": "B140 EG 20 0056"},
    "17": {"female": "YLS.UK 094X", "male": "YLS.UK 111W"},
    "18": {"female": "HERITAGE 22 01", "male": "A0054 HOUBARA FALCONS"},
    "19": {"female": "BOB CREESE 961", "male": "A0054 HOUBARA FALCONS"},
    "20": {"female": "CENTURION 32 4 22", "male": "VIP FALCONS 22 AIARA 02"},
    "21": {"female": "FALCONCENTER.COM 22 0314 AN2", "male": "12093 UAEG W"},
    "22": {"female": "73647 X", "male": "12976 UAEG X"},
    "23": {"female": "CENTURION 339 22", "male": "CENTURION 466 22"},
    "24": {"female": "A 8187 X", "male": "327 ECWP F24M"},
    "25": {"female": "NL 2449 BEC 13015043", "male": "3619 UAE GOV W"},
    "26": {"female": "9897 UAEG X", "male": "A 8293 X"},
    "27": {"female": "A 23007 X", "male": "8889 UAEG X"},
    "28": {"female": "278 UAE GOV Y", "male": "GP 100 SI 24 065"},
    "29": {"female": "15 WWJ FALCON", "male": "CENTURION 432 21"},
    "30": {"female": "CZB 13.19", "male": "RBJ 12 19"},
    "31": {"female": "RX 091672", "male": "RX 093288"},
    "32": {"female": "A 23054 X", "male": "29 MARRA 2024"},
    "33": {"female": "07 GORMAN FALCON 22 W", "male": "098 FALCON UK 23 W"},
    "34": {"female": "ZG 15.0 18 0279", "male": "18 AD FALCONS 23 W"},
    "35": {"female": "4947 UAEG", "male": "YLS UK 208 x"},
    "36": {"female": "578 NAD AL SHIBA W", "male": "101 NAD AL SHIBA W"},
    "37": {"female": "CGB 2001", "male": "CGB 121"},
    "38": {"female": "460 NAD AL SHIBA W", "male": "9 RWTU 09"},
    "39": {"female": "861 NAD AL SHIBA", "male": "814 UAE GOV V"},
    "40": {"female": "4048 UAE GOV W", "male": "117 NAD AL SHIBA"},
    # ── Legacy Rooms 201-210 Backup ───────────────────────────────────────────
    "201": {"female": "ZG 14.0 20 0390", "male": "ZG 14.0 19 0419"},
    "202": {"female": "12415 UAEG",      "male": "13508 UAE"},
    "203": {"female": "12409 UAEG",      "male": "None"},
    "204": {"female": "12411 UAEG",      "male": "FALCON CENTER 24 1814 WN2"},
    "205": {"female": "13441 UAEG",      "male": "12416 UAEG"},
    "206": {"female": "13466 UAEG",      "male": "12385 UAEG"},
    "207": {"female": "12402 UAEG",      "male": "12398 UAEG"},
    "208": {"female": "12382 UAEG",      "male": "12417 UAEG"},
    "209": {"female": "RX089186",        "male": "5731 UAEG"},
    "210": {"female": "RUPF 23 73",      "male": "RUPF 23 76"},
}

# Mirror single-digit keys ("1" .. "9") to zero-padded keys
for _i in range(1, 10):
    ROOM_RING_NUMBERS[str(_i)] = ROOM_RING_NUMBERS[f"{_i:02d}"]



# ══════════════════════════════════════════════════════════════════════════════
# ❶  STATIC PLACEHOLDER DATA
#     ─────────────────────────────────────────────────────────────────────────
#     Every value that will eventually come from a live source is declared here
#     with a clear, descriptive name.  Phase-2 integration = replace values
#     in this dict; no drawing code needs to change.
# ══════════════════════════════════════════════════════════════════════════════

STATIC_DATA: Dict[str, Any] = {
    "room": "205",  # Defines which room's folder to pull images from
    # ── Male (Left Sidebar) ────────────────────────────────────────────────
    "male": {
        "status":   "ACTIVE",
        "behavior": "Courtship Display",
        "confidence": 92,                          # integer 0-100
        "ring_number": "12416 UAEG",
        # Sparkline values (10 points), representing activity % over time
        "activity_levels": [40, 55, 70, 48, 62, 75, 68, 80, 72, 65],
        "detection_info": {
            # ── NEW fields (from Falcon Profile.xlsx via falcon_profile_data) ──
            # Profile fields are populated live by get_falcon_profile(ring_no).
            # TIME ACTIVE remains dynamic from the live detection stream.
            "TIME ACTIVE":  "06:41:36",
        },
        # ── BACKUP — original detection_info (kept for easy revert) ──────────
        # To revert: rename key below back to "detection_info" and remove
        # the new detection_info block above.
        "detection_info_v1_backup": {
            "WINGS SPREAD":    "No",
            "VOCALIZATION":    "No",
            "MOVEMENT":        "Low",
            "NEST ENGAGEMENT": "Low",
            "LOCATION":        "Nest Area",
            "TIME ACTIVE":     "06:41:36",
        },
        "health": 88,                              # integer 0-100
    },

    # ── Female (Right Sidebar) ────────────────────────────────────────────
    "female": {
        "status":   "ACTIVE",
        "behavior": "Receptive",
        "confidence": 89,
        "ring_number": "13441 UAEG",
        "activity_levels": [30, 42, 38, 50, 45, 55, 48, 52, 40, 35],
        "detection_info": {
            # ── NEW fields (from Falcon Profile.xlsx via falcon_profile_data) ──
            # Profile fields are populated live by get_falcon_profile(ring_no).
            # TIME ACTIVE remains dynamic from the live detection stream.
            "TIME ACTIVE":     "06:41:36",
        },
        # ── BACKUP — original detection_info (kept for easy revert) ──────────
        # To revert: rename key below back to "detection_info" and remove
        # the new detection_info block above.
        "detection_info_v1_backup": {
            "POSTURE":         "Low Posture",
            "MOVEMENT":        "Low",
            "NEST ENGAGEMENT": "High",
            "LOCATION":        "Nest Area",
            "TIME ACTIVE":     "06:41:36",
        },
        "health": 90,
    },

    # ── Center Camera Region ──────────────────────────────────────────────
    "event": {
        "label": "Falcon Together",
        # Bounding-box as fractions of camera area (x1, y1, x2, y2)
        "bbox":  (0.22, 0.07, 0.72, 0.88),
    },

    # ── Bottom Row: Mating Readiness ──────────────────────────────────────
    "mating_readiness": {
        "percent":     85,
        "grade":       "HIGH",
        "environment": "Optimal",
        "temperature": "24.6 C",
        "humidity":    "56%",
        "light_level": "Optimal",
    },

    # ── Bottom Row: AI Insight ────────────────────────────────────────────
    "ai_insight": {
        "text_lines": [
            "Male showing active",
            "courtship behavior.",
            "Female in nesting",
            "position. Mating",
            "likely in progress.",
        ],
    },

    # ── Bottom Row: Mating Progress ───────────────────────────────────────
    "mating_progress": {
        "percent":     82,
        # Named stages, each as integer 0-100
        "courtship":   95,
        "interaction": 85,
        "mating":      40,
        "completion":  0,
    },

    # ── Footer ────────────────────────────────────────────────────────────
    "footer": {
        "monitoring_date": "2023-05-15",
        "time":            "06:41:36",
        "camera":          "D11 (Room 205)",
    },
}


# ══════════════════════════════════════════════════════════════════════════════
# ❷  THEME / PALETTE
# ══════════════════════════════════════════════════════════════════════════════

# BGR colour constants (matching V1 palette for visual consistency)
BG           = (20,  14,  11)          # near-black background
PANEL_BG     = (38,  28,  22)          # glass panel fill
PANEL_BG2    = (30,  22,  17)          # slightly darker panel variant
PANEL_BORDER = (60,  48,  38)          # 1-px border
GOLD         = (115, 171, 205)         # #CDAB73 text heading accent
GOLD_LIGHT   = (40, 210, 240)          # lighter gold variant
GREEN        = (60,  98,  75)          # #4B623C dark green
BLUE         = (255, 161,  78)         # secondary / male
WHITE        = (240, 240, 240)
GRAY         = (130, 130, 130)
MUTED        = (80,   80,  80)
RED_C        = (0, 0, 255)             # sharp red
YELLOW_C     = (0, 255, 255)           # sharp yellow
GREEN_C      = (0, 255, 0)             # sharp green
DARK_GOLD    = (0,  140, 160)          # dimmer gold for outlines

FONT         = cv2.FONT_HERSHEY_SIMPLEX

HEADER_H     = 52                      # px
FOOTER_H     = 48                      # px
BOTTOM_H     = 160                     # px  (bottom 3-panel strip)
SIDEBAR_W    = 320                     # px  each sidebar


# ══════════════════════════════════════════════════════════════════════════════
# ❸  LOW-LEVEL DRAWING HELPERS  (all operate in-place on numpy arrays)
# ══════════════════════════════════════════════════════════════════════════════

def _rect(img: np.ndarray, x1, y1, x2, y2, color, alpha: float = 1.0):
    x1, y1, x2, y2 = int(x1), int(y1), int(x2), int(y2)
    if alpha < 1.0:
        ov = img.copy()
        cv2.rectangle(ov, (x1, y1), (x2, y2), color, -1)
        cv2.addWeighted(ov, alpha, img, 1 - alpha, 0, img)
    else:
        cv2.rectangle(img, (x1, y1), (x2, y2), color, -1)


def _border(img: np.ndarray, x1, y1, x2, y2, color=PANEL_BORDER, thick=1):
    cv2.rectangle(img, (int(x1), int(y1)), (int(x2), int(y2)), color, thick)


FONT_SCALE_FACTOR = 1.26  # +5% font size increase across dashboard overlay


def _get_scaled_font(scale: float) -> float:
    return scale * FONT_SCALE_FACTOR


def _text_size(txt: str, scale: float, thick: int = 1):
    return cv2.getTextSize(txt, FONT, _get_scaled_font(scale), thick)


def _text(img: np.ndarray, txt: str, x, y, color=WHITE, scale=0.42,
          thick=1, shadow=True):
    scaled_scale = _get_scaled_font(scale)
    x, y = int(x), int(y)
    if shadow:
        cv2.putText(img, txt, (x + 1, y + 1), FONT, scaled_scale,
                    (0, 0, 0), thick + 1, cv2.LINE_AA)
    cv2.putText(img, txt, (x, y), FONT, scaled_scale, color, thick, cv2.LINE_AA)


def _hline(img: np.ndarray, y, x1, x2, color=PANEL_BORDER, thick=1):
    cv2.line(img, (int(x1), int(y)), (int(x2), int(y)), color, thick)


def _vline(img: np.ndarray, x, y1, y2, color=PANEL_BORDER, thick=1):
    cv2.line(img, (int(x), int(y1)), (int(x), int(y2)), color, thick)


def _section_label(img: np.ndarray, text: str, x: int, y: int):
    """Small ALL-CAPS section header in gold."""
    _text(img, text.upper(), int(x), int(y), GOLD, scale=0.36,
          thick=1, shadow=False)


def _card(img: np.ndarray, x1, y1, x2, y2, alpha=0.85, radius=10, border_color=GOLD):
    x1, y1, x2, y2 = int(x1), int(y1), int(x2), int(y2)
    if alpha < 1.0:
        ov = img.copy()
        cv2.rectangle(ov, (x1, y1+radius), (x2, y2-radius), PANEL_BG, -1)
        cv2.rectangle(ov, (x1+radius, y1), (x2-radius, y2), PANEL_BG, -1)
        cv2.circle(ov, (x1+radius, y1+radius), radius, PANEL_BG, -1)
        cv2.circle(ov, (x2-radius, y1+radius), radius, PANEL_BG, -1)
        cv2.circle(ov, (x1+radius, y2-radius), radius, PANEL_BG, -1)
        cv2.circle(ov, (x2-radius, y2-radius), radius, PANEL_BG, -1)
        cv2.addWeighted(ov, alpha, img, 1 - alpha, 0, img)
    else:
        cv2.rectangle(img, (x1, y1+radius), (x2, y2-radius), PANEL_BG, -1)
        cv2.rectangle(img, (x1+radius, y1), (x2-radius, y2), PANEL_BG, -1)
        cv2.circle(img, (x1+radius, y1+radius), radius, PANEL_BG, -1, cv2.LINE_AA)
        cv2.circle(img, (x2-radius, y1+radius), radius, PANEL_BG, -1, cv2.LINE_AA)
        cv2.circle(img, (x1+radius, y2-radius), radius, PANEL_BG, -1, cv2.LINE_AA)
        cv2.circle(img, (x2-radius, y2-radius), radius, PANEL_BG, -1, cv2.LINE_AA)
    
    color = border_color
    thick = 1
    cv2.line(img, (x1+radius, y1), (x2-radius, y1), color, thick, cv2.LINE_AA)
    cv2.line(img, (x1+radius, y2), (x2-radius, y2), color, thick, cv2.LINE_AA)
    cv2.line(img, (x1, y1+radius), (x1, y2-radius), color, thick, cv2.LINE_AA)
    cv2.line(img, (x2, y1+radius), (x2, y2-radius), color, thick, cv2.LINE_AA)
    cv2.ellipse(img, (x1+radius, y1+radius), (radius, radius), 180, 0, 90, color, thick, cv2.LINE_AA)
    cv2.ellipse(img, (x2-radius, y1+radius), (radius, radius), 270, 0, 90, color, thick, cv2.LINE_AA)
    cv2.ellipse(img, (x1+radius, y2-radius), (radius, radius), 90, 0, 90, color, thick, cv2.LINE_AA)
    cv2.ellipse(img, (x2-radius, y2-radius), (radius, radius), 0, 0, 90, color, thick, cv2.LINE_AA)


def _paste_rounded_image(panel: np.ndarray, img_to_paste: np.ndarray, x1: int, y1: int, radius: int = 10, border_color=PANEL_BORDER, border_thick: int = 1):
    """Pastes an image with smooth anti-aliased rounded corners and outer border."""
    h, w = img_to_paste.shape[:2]
    x1, y1 = int(x1), int(y1)
    x2, y2 = x1 + w, y1 + h
    
    # 1. Create rounded alpha mask
    mask = np.zeros((h, w), dtype=np.uint8)
    cv2.rectangle(mask, (0, radius), (w, h - radius), 255, -1)
    cv2.rectangle(mask, (radius, 0), (w - radius, h), 255, -1)
    cv2.circle(mask, (radius, radius), radius, 255, -1, cv2.LINE_AA)
    cv2.circle(mask, (w - radius, radius), radius, 255, -1, cv2.LINE_AA)
    cv2.circle(mask, (radius, h - radius), radius, 255, -1, cv2.LINE_AA)
    cv2.circle(mask, (w - radius, h - radius), radius, 255, -1, cv2.LINE_AA)
    
    alpha = (mask.astype(np.float32) / 255.0)[:, :, None]
    
    # 2. Blend rounded image onto the destination panel area
    bg_roi = panel[y1:y2, x1:x2].astype(np.float32)
    fg_roi = img_to_paste.astype(np.float32)
    blended = (fg_roi * alpha + bg_roi * (1.0 - alpha)).astype(np.uint8)
    panel[y1:y2, x1:x2] = blended
    
    # 3. Draw matching rounded border on top
    if border_thick > 0:
        cv2.line(panel, (x1 + radius, y1), (x2 - radius, y1), border_color, border_thick, cv2.LINE_AA)
        cv2.line(panel, (x1 + radius, y2 - 1), (x2 - radius, y2 - 1), border_color, border_thick, cv2.LINE_AA)
        cv2.line(panel, (x1, y1 + radius), (x1, y2 - radius), border_color, border_thick, cv2.LINE_AA)
        cv2.line(panel, (x2 - 1, y1 + radius), (x2 - 1, y2 - radius), border_color, border_thick, cv2.LINE_AA)
        cv2.ellipse(panel, (x1 + radius, y1 + radius), (radius, radius), 180, 0, 90, border_color, border_thick, cv2.LINE_AA)
        cv2.ellipse(panel, (x2 - radius, y1 + radius), (radius, radius), 270, 0, 90, border_color, border_thick, cv2.LINE_AA)
        cv2.ellipse(panel, (x1 + radius, y2 - radius), (radius, radius), 90, 0, 90, border_color, border_thick, cv2.LINE_AA)
        cv2.ellipse(panel, (x2 - radius, y2 - radius), (radius, radius), 0, 0, 90, border_color, border_thick, cv2.LINE_AA)


def _progress_bar(img: np.ndarray, x, y, w, h, pct: float, color=GREEN):
    x, y, w, h = int(x), int(y), int(w), int(h)
    cv2.rectangle(img, (x, y), (x + w, y + h), (40, 32, 26), -1)
    filled = int(w * min(max(pct, 0.0), 100.0) / 100.0)
    if filled > 0:
        cv2.rectangle(img, (x, y), (x + filled, y + h), color, -1)
    _border(img, x, y, x + w, y + h, color=PANEL_BORDER, thick=1)


def _donut(img: np.ndarray, cx, cy, r_outer, r_inner, pct: float,
           color=GOLD, bg_color=MUTED):
    """Draw a donut / ring chart."""
    cx, cy = int(cx), int(cy)
    # Background ring
    cv2.circle(img, (cx, cy), r_outer, bg_color, r_outer - r_inner,
               cv2.LINE_AA)
    # Filled arc (sweep)
    sweep = int(360 * min(max(pct, 0.0), 100.0) / 100.0)
    if sweep > 0:
        # Draw filled arc using ellipse
        axes = (r_outer - (r_outer - r_inner) // 2,
                r_outer - (r_outer - r_inner) // 2)
        thickness = r_outer - r_inner
        cv2.ellipse(img, (cx, cy), (r_outer - thickness // 2,
                    r_outer - thickness // 2),
                    -90, 0, sweep, color, thickness, cv2.LINE_AA)


def _sparkline(img: np.ndarray, x, y, w, h, values: List[float],
               color=GOLD, fill_color=None):
    """Draw a mini sparkline chart."""
    if len(values) < 2:
        return
    lo = min(values)
    hi = max(values)
    rng = hi - lo if hi != lo else 1.0

    def _map(v):
        return int(x + (values.index(v) / (len(values) - 1)) * w), \
               int(y + h - ((v - lo) / rng) * h)

    pts = []
    for i, v in enumerate(values):
        px = int(x + (i / (len(values) - 1)) * w)
        py = int(y + h - ((v - lo) / rng) * h)
        pts.append((px, py))

    # Optional fill under the curve
    if fill_color is not None:
        fill_pts = [pts[0]] + pts + [(pts[-1][0], y + h), (pts[0][0], y + h)]
        cv2.fillPoly(img, [np.array(fill_pts, np.int32)], fill_color)

    for i in range(len(pts) - 1):
        cv2.line(img, pts[i], pts[i + 1], color, 1, cv2.LINE_AA)

    # Mark the last point
    cv2.circle(img, pts[-1], 3, color, -1, cv2.LINE_AA)


def _conf_color(conf: float):
    if conf >= 80:
        return GREEN_C
    elif conf >= 50:
        return YELLOW_C
    return RED_C


def _circle_pct(img: np.ndarray, cx, cy, r, pct: float, color=GOLD,
                label: str = "", grade: str = ""):
    """Large circular progress indicator with centred label."""
    cx, cy = int(cx), int(cy)
    # Background circle fill
    cv2.circle(img, (cx, cy), r, (32, 24, 18), -1, cv2.LINE_AA)
    # Outer ring track
    cv2.circle(img, (cx, cy), r, MUTED, 2, cv2.LINE_AA)
    # Sweep
    sweep = int(360 * min(max(pct, 0.0), 100.0) / 100.0)
    if sweep > 0:
        c1 = np.array(GOLD, dtype=np.float32)
        c2 = np.array(GREEN, dtype=np.float32)
        for i in range(sweep):
            alpha = i / max(1, sweep - 1)
            seg_color = tuple(int(c) for c in (c1 * (1.0 - alpha) + c2 * alpha))
            # Draw segment slightly overlapping the next to avoid gaps
            cv2.ellipse(img, (cx, cy), (r, r), -90, i, i + 1.5, seg_color, 3, cv2.LINE_AA)
    # Centre text: percentage
    pct_str = f"{int(pct)}%"
    (tw, th), _ = _text_size(pct_str, 0.55, 2)
    text_y = cy + th // 2 if not grade else cy + th // 2 - 5
    _text(img, pct_str, cx - tw // 2, text_y, color, scale=0.55,
          thick=2)
    # Grade label below
    if grade:
        (gw, _), _ = _text_size(grade, 0.30, 1)
        _text(img, grade, cx - gw // 2, cy + th // 2 + 16, GOLD,
              scale=0.30, thick=1, shadow=False)


def _circle_ai(img: np.ndarray, cx, cy, r=30, color=GOLD, label=""):
    """Circular AI badge matching the visual weight of the gauge circles."""
    cx, cy = int(cx), int(cy)
    # Background circle fill
    cv2.circle(img, (cx, cy), r, (32, 24, 18), -1, cv2.LINE_AA)
    # Outer ring track
    cv2.circle(img, (cx, cy), r, MUTED, 2, cv2.LINE_AA)
    # Decorative arc ring
    cv2.ellipse(img, (cx, cy), (r, r), -90, 0, 280, color, 3, cv2.LINE_AA)
    # Center text: AI
    (tw, th), _ = _text_size("AI", 0.60, 2)
    text_y = cy + th // 2 if not label else cy + th // 2 - 5
    _text(img, "AI", cx - tw // 2, text_y, color, scale=0.60, thick=2)
    # Label below
    if label:
        (gw, _), _ = _text_size(label, 0.30, 1)
        _text(img, label, cx - gw // 2, cy + th // 2 + 16, GOLD, scale=0.30, thick=1, shadow=False)


def _ai_icon(img: np.ndarray, cx, cy, size=22, color=GOLD):
    """Draw a stylised 'AI' hexagon icon."""
    cx, cy = int(cx), int(cy)
    pts = []
    for i in range(6):
        angle = math.radians(60 * i - 30)
        pts.append((int(cx + size * math.cos(angle)),
                    int(cy + size * math.sin(angle))))
    cv2.polylines(img, [np.array(pts, np.int32)], True, color, 1,
                  cv2.LINE_AA)
    # Inner circuit lines
    cv2.line(img, (cx - size // 3, cy - size // 4),
             (cx + size // 3, cy - size // 4), color, 1, cv2.LINE_AA)
    cv2.line(img, (cx - size // 3, cy + size // 4),
             (cx + size // 3, cy + size // 4), color, 1, cv2.LINE_AA)
    cv2.line(img, (cx, cy - size // 2 + 4), (cx, cy + size // 2 - 4),
             color, 1, cv2.LINE_AA)
    _text(img, "AI", cx - 7, cy + 5, color, scale=0.38, thick=1,
          shadow=False)


def _gender_icon(img: np.ndarray, cx, cy, gender: str, color, r=7, thick=1):
    """Draw ♂ or ♀ symbol."""
    cx, cy = int(cx), int(cy)
    if gender == "male":
        cv2.circle(img, (cx, cy), r, color, thick, cv2.LINE_AA)
        cv2.line(img, (cx + r - 2, cy - r + 2),
                 (cx + r + 4, cy - r - 4), color, thick, cv2.LINE_AA)
        cv2.line(img, (cx + r + 4, cy - r - 4),
                 (cx + r, cy - r - 4), color, thick, cv2.LINE_AA)
        cv2.line(img, (cx + r + 4, cy - r - 4),
                 (cx + r + 4, cy - r), color, thick, cv2.LINE_AA)
    else:  # female
        cv2.circle(img, (cx, cy - 3), r, color, thick, cv2.LINE_AA)
        cv2.line(img, (cx, cy + r - 3), (cx, cy + r + int(r*0.8)),
                 color, thick, cv2.LINE_AA)
        cv2.line(img, (cx - int(r*0.6), cy + r + 2), (cx + int(r*0.6), cy + r + 2),
                 color, thick, cv2.LINE_AA)


def _draw_calendar_icon(img: np.ndarray, cx: int, cy: int, w: int = 18, h: int = 18, color=GOLD):
    """Draw a clean unbolded vector calendar icon."""
    cx, cy = int(cx), int(cy)
    x1, y1 = cx - w // 2, cy - h // 2
    x2, y2 = x1 + w, y1 + h
    # Outer frame
    cv2.rectangle(img, (x1, y1), (x2, y2), color, 1, cv2.LINE_AA)
    # Header line
    cv2.line(img, (x1, y1 + 5), (x2, y1 + 5), color, 1, cv2.LINE_AA)
    # Top binder rings
    cv2.line(img, (x1 + 4, y1 - 3), (x1 + 4, y1), color, 1, cv2.LINE_AA)
    cv2.line(img, (x2 - 4, y1 - 3), (x2 - 4, y1), color, 1, cv2.LINE_AA)
    # Day dots
    for dy in [9, 13]:
        for dx in [4, 9, 14]:
            cv2.circle(img, (x1 + dx, y1 + dy), 1, color, -1, cv2.LINE_AA)


def _draw_clock_icon(img: np.ndarray, cx: int, cy: int, r: int = 9, color=GOLD):
    """Draw a clean unbolded vector clock icon."""
    cx, cy = int(cx), int(cy)
    # Outer ring
    cv2.circle(img, (cx, cy), r, color, 1, cv2.LINE_AA)
    # Hands
    cv2.line(img, (cx, cy), (cx, cy - r + 3), color, 1, cv2.LINE_AA)
    cv2.line(img, (cx, cy), (cx + r - 3, cy), color, 1, cv2.LINE_AA)
    # Center dot
    cv2.circle(img, (cx, cy), 1, color, -1, cv2.LINE_AA)


def _draw_camera_icon(img: np.ndarray, cx: int, cy: int, w: int = 20, h: int = 15, color=GOLD):
    """Draw a clean unbolded vector camera icon."""
    cx, cy = int(cx), int(cy)
    x1, y1 = cx - w // 2, cy - h // 2 + 2
    x2, y2 = x1 + w, y1 + h
    # Body
    cv2.rectangle(img, (x1, y1), (x2, y2), color, 1, cv2.LINE_AA)
    # Top flash / viewfinder bump
    cv2.rectangle(img, (cx - 4, y1 - 3), (cx + 4, y1), color, 1, cv2.LINE_AA)
    # Lens
    cv2.circle(img, (cx, cy + 2), 4, color, 1, cv2.LINE_AA)
    cv2.circle(img, (cx, cy + 2), 1, color, -1, cv2.LINE_AA)


def _pulsing_dot(img: np.ndarray, cx, cy, r=5, color=RED_C):
    pulse = abs(math.sin(time.time() * 3)) * 0.55 + 0.45
    col = tuple(int(c * pulse) for c in color)
    cv2.circle(img, (int(cx), int(cy)), r, col, -1, cv2.LINE_AA)


def _health_arc(img: np.ndarray, cx, cy, r, pct: float, color=GREEN):
    """Small semicircle health arc gauge."""
    cx, cy = int(cx), int(cy)
    sweep = int(180 * min(max(pct, 0.0), 100.0) / 100.0)
    cv2.ellipse(img, (cx, cy), (r, r), 180, 0, 180, MUTED, 2,
                cv2.LINE_AA)
    if sweep > 0:
        cv2.ellipse(img, (cx, cy), (r, r), 180, 0, sweep, color, 2,
                    cv2.LINE_AA)
    pct_str = f"{int(pct)}%"
    (tw, th), _ = _text_size(pct_str, 0.38, 1)
    _text(img, pct_str, cx - tw // 2, cy + 2, color, scale=0.38,
          thick=1)


def _corner_bracket(img: np.ndarray, x1, y1, x2, y2, color=GOLD,
                    thick=2, ratio=0.18):
    """Draw corner-bracket box (no full rectangle)."""
    x1, y1, x2, y2 = int(x1), int(y1), int(x2), int(y2)
    w, h = x2 - x1, y2 - y1
    blen = max(8, int(min(w, h) * ratio))
    corners = [
        [(x1, y1 + blen), (x1, y1), (x1 + blen, y1)],
        [(x2 - blen, y1), (x2, y1), (x2, y1 + blen)],
        [(x1, y2 - blen), (x1, y2), (x1 + blen, y2)],
        [(x2 - blen, y2), (x2, y2), (x2, y2 - blen)],
    ]
    for pts in corners:
        cv2.polylines(img, [np.array(pts, np.int32)], False, color,
                      thick, cv2.LINE_AA)


def _label_badge(img: np.ndarray, text: str, x, y, color=GOLD, alpha=0.80):
    """Filled pill badge (like the 'Falcon Mating' overlay in reference)."""
    (tw, th), _ = cv2.getTextSize(text, FONT, 0.60, 2)
    pad = 8
    x1, y1 = int(x), int(y - th - pad)
    x2, y2 = x1 + tw + pad * 2, y1 + th + pad * 2
    _rect(img, x1, y1, x2, y2, color, alpha=alpha)
    _text(img, text, x1 + pad, y2 - pad, (10, 10, 10), scale=0.60,
          thick=2, shadow=False)


# ══════════════════════════════════════════════════════════════════════════════
# ❹  SECTION BUILDERS
# ══════════════════════════════════════════════════════════════════════════════

# ─── 4a. HEADER BAR ──────────────────────────────────────────────────────────

_AI_CHIP_IMG = None
def _draw_ai_chip_logo(img: np.ndarray, cx: int, cy: int, size: int = 64):
    """Draws the transparent gold AI microchip logo centered at (cx, cy)."""
    global _AI_CHIP_IMG
    if _AI_CHIP_IMG is None:
        base_root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
        candidates = [
            os.path.join(base_root, "data", "branding", "ai_chip_logo.png"),
            os.path.join(base_root, "ai_chip_logo.png"),
            r"C:\Project\Falcon_Backend_Backup\Falcon_Backend_Backup\ai_chip_logo.png",
        ]
        for cand in candidates:
            if os.path.exists(cand):
                _AI_CHIP_IMG = cv2.imread(cand, cv2.IMREAD_UNCHANGED)
                break
    
    if _AI_CHIP_IMG is None or _AI_CHIP_IMG.shape[2] != 4:
        _circle_ai(img, cx, cy, r=28, color=GOLD, label="")
        return
        
    orig_h, orig_w = _AI_CHIP_IMG.shape[:2]
    scale = size / float(max(orig_h, orig_w))
    nw, nh = int(orig_w * scale), int(orig_h * scale)
    resized = cv2.resize(_AI_CHIP_IMG, (nw, nh), interpolation=cv2.INTER_AREA)
    
    x1 = cx - nw // 2
    y1 = cy - nh // 2
    x2 = x1 + nw
    y2 = y1 + nh
    
    ih, iw = img.shape[:2]
    if x1 < 0 or y1 < 0 or x2 > iw or y2 > ih:
        return
        
    alpha = (resized[:, :, 3] / 255.0)[:, :, None]
    fg = resized[:, :, :3].astype(np.float32)
    bg = img[y1:y2, x1:x2].astype(np.float32)
    img[y1:y2, x1:x2] = (fg * alpha + bg * (1.0 - alpha)).astype(np.uint8)


_LOGO_IMG = None
def _draw_logo(img: np.ndarray, max_w=200):
    global _LOGO_IMG
    if _LOGO_IMG is None:
        base_root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
        candidates = [
            os.path.join(base_root, "data", "branding", "Binjarra-Falcon-Logo.png"),
            os.path.join(base_root, "Binjarra-Falcon-Logo.png"),
            r"C:\Project\Falcon_Backend_Backup\Falcon_Backend_Backup\Binjarra-Falcon-Logo.png",
        ]
        for cand in candidates:
            if os.path.exists(cand):
                _LOGO_IMG = cv2.imread(cand, cv2.IMREAD_UNCHANGED)
                break
    
    if _LOGO_IMG is None or _LOGO_IMG.shape[2] != 4:
        return
        
    orig_h, orig_w = _LOGO_IMG.shape[:2]
    scale = max_w / float(orig_w)
    new_h = int(orig_h * scale)
    logo_resized = cv2.resize(_LOGO_IMG, (max_w, new_h), interpolation=cv2.INTER_AREA)
    
    alpha = logo_resized[:, :, 3] / 255.0
    bgr = logo_resized[:, :, :3]
    
    y, x = 15, 15
    y1, y2 = y, y + new_h
    x1, x2 = x, x + max_w
    
    if y2 <= img.shape[0] and x2 <= img.shape[1]:
        for c in range(3):
            img[y1:y2, x1:x2, c] = (alpha * bgr[:, :, c] + (1 - alpha) * img[y1:y2, x1:x2, c])

def center_crop_resize(img, target_w, target_h):
    h, w = img.shape[:2]
    target_aspect = target_w / float(target_h)
    img_aspect = w / float(h)
    
    if img_aspect > target_aspect:
        new_w = int(h * target_aspect)
        offset = (w - new_w) // 2
        img = img[:, offset:offset+new_w]
    elif img_aspect < target_aspect:
        new_h = int(w / target_aspect)
        offset = (h - new_h) // 2
        img = img[offset:offset+new_h, :]
        
    return cv2.resize(img, (target_w, target_h), interpolation=cv2.INTER_AREA)



def _build_header(total_width: int, data: Dict[str, Any]) -> np.ndarray:
    h = HEADER_H
    panel = np.full((h, total_width, 3), BG, dtype=np.uint8)

    # Gradient-ish fill: dark left → slightly lighter centre
    _rect(panel, 0, 0, total_width, h, PANEL_BG, alpha=1.0)

    # Title
    title = "AI ANALYTICS"
    sub   = "FALCON AI MONITORING"
    (tw, th), _ = cv2.getTextSize(title, FONT, 0.72, 2)
    cx = total_width // 2
    _text(panel, title, cx - tw // 2, 28, GOLD, scale=0.72, thick=2)
    (sw, _), _ = cv2.getTextSize(sub, FONT, 0.40, 1)
    _text(panel, sub, cx - sw // 2, 44, GOLD, scale=0.40, thick=1,
          shadow=False)

    # Pulsing live dot on the right
    state = data.get("activity", {}).get("state", "Idle")
    dot_color = RED_C if state == "Detected" else GREEN
    _pulsing_dot(panel, total_width - 28, h // 2, color=dot_color)
    _text(panel, "LIVE", total_width - 58, h // 2 + 5, GOLD,
          scale=0.35, thick=1, shadow=False)

    return panel


# ─── 4b. FOOTER BAR ──────────────────────────────────────────────────────────

def _build_footer(total_width: int, data: Dict[str, Any]) -> np.ndarray:
    footer = data.get("footer", {})
    mon_date = footer.get("monitoring_date", "---")
    ts       = footer.get("time",            "---")
    try:
        ts = datetime.strptime(ts, "%H:%M:%S").strftime("%I:%M:%S %p")
    except Exception:
        pass
    cam      = footer.get("camera",          "---")

    h = FOOTER_H
    panel = np.full((h, total_width, 3), BG, dtype=np.uint8)

    # 3 distinct floating MetaCards matching the StatCards above
    margin_x = 10
    margin_y = 3
    gap = 14
    available_w = total_width - 2 * margin_x - 2 * gap
    card_w = available_w // 3
    card_h = h - 2 * margin_y

    items = [
        ("MONITORING DATE", mon_date, "calendar"),
        ("TIME",            ts,       "clock"),
        ("CAMERA",          cam,      "camera"),
    ]
    
    cy = margin_y + card_h // 2
    icon_w = 20
    icon_gap = 12
    
    for i, (label, value, icon_type) in enumerate(items):
        x1 = margin_x + i * (card_w + gap)
        x2 = x1 + card_w
        y1 = margin_y
        y2 = y1 + card_h
        
        # 1. Self-contained floating card with 10px rounded corners
        _card(panel, x1, y1, x2, y2, alpha=1.0, radius=10)
        
        (lw, _), _ = _text_size(label, 0.40, 1)
        (vw, _), _ = _text_size(value, 0.40, 1)
        text_col_w = max(lw, vw)
        
        block_w = icon_w + icon_gap + text_col_w
        start_x = x1 + (card_w - block_w) // 2
        icon_cx = start_x + icon_w // 2
        text_x  = start_x + icon_w + icon_gap
        
        # 2. Vector icon
        if icon_type == "calendar":
            _draw_calendar_icon(panel, icon_cx, cy, w=18, h=18, color=GOLD)
        elif icon_type == "clock":
            _draw_clock_icon(panel, icon_cx, cy, r=9, color=GOLD)
        elif icon_type == "camera":
            _draw_camera_icon(panel, icon_cx, cy, w=20, h=15, color=GOLD)

        # 3. Stacked 2-line text block with balanced vertical spacing
        _text(panel, label.upper(), text_x, cy - 5, GOLD, scale=0.40, thick=1, shadow=False)
        _text(panel, value, text_x, cy + 12, GOLD, scale=0.40, thick=1)

    return panel


# ─── 4c. SIDEBAR (Male or Female) ────────────────────────────────────────────

def _build_sidebar(height: int, gender: str, data: Dict[str, Any]) -> np.ndarray:
    """
    Build one sidebar panel — fully adaptive/proportional.
    gender : "male" | "female"

    All section heights are computed as fractions of `height` so the panel
    is always 100% filled — zero blank space at the bottom.

    Proportional budget:
      header    7.5 %
      avatar   13.0 %   gap 1.3 %
      status   11.0 %   gap 1.3 %
      sparkline14.0 %   gap 1.3 %
      detection30.0 %   gap 1.3 %
      health   = remainder  (~18 %)
    """
    panel = np.full((height, SIDEBAR_W, 3), BG, dtype=np.uint8)
    gdata     = data.get(gender, {}).copy()
    
    # ── Dynamic Status and Behavior Generation ──
    event_label = data.get("event", {}).get("label", "").lower()
    
    # Detect together/mating from ALL possible label variants
    # "Pair Interaction" comes from falcon_detector's _beh_name map for "Falcons Together"
    # Also check the raw status already set by falcon_detector in live mode
    _passed_status = gdata.get("status", "").strip().upper()
    is_together = any(kw in event_label for kw in ["together", "pair", "pair interaction", "socializ"])
    is_mating   = any(kw in event_label for kw in ["mating", "copulation", "courtship"])
    is_detected = is_together or is_mating or _passed_status == "ACTIVE"
    
    conf = float(gdata.get("confidence", 0))
    if is_detected:
        gdata["status"] = "ACTIVE"
    else:
        gdata["status"] = "ACTIVE" if conf > 0 else "INACTIVE"

    # Behavior based on event — covers all label variants
    if gdata["status"] == "INACTIVE":
        gdata["behavior"] = "Not Detected"
    else:
        # Only override behavior if not already set meaningfully by live data
        existing_beh = gdata.get("behavior", "")
        if not existing_beh or existing_beh in ("Not Detected", "---", "Low Posture"):
            if "eggs" in event_label or "incubat" in event_label:
                gdata["behavior"] = "Guarding" if gender == "male" else "Incubating"
            elif "eating" in event_label or "feeding" in event_label:
                gdata["behavior"] = "Feeding" if gender == "male" else "Feeding"
            elif is_mating:
                gdata["behavior"] = "Courtship Display" if gender == "male" else "Receptive"
            elif is_together:
                gdata["behavior"] = "Socializing" if gender == "male" else "Bonding"
            elif "moving" in event_label or "flying" in event_label:
                gdata["behavior"] = "Moving"
            else:
                gdata["behavior"] = "Also Detected"
        # If live data already has a real behavior value (e.g. "Active"), keep it
            
    pad       = 14
    ind_color = BLUE if gender == "male" else GREEN
    g_label   = "MALE" if gender == "male" else "FEMALE"
    g_sym     = "male" if gender == "male" else "female"

    # Extract room from footer camera name first (e.g. "D11 (Room 210)")
    import re
    cam_name = data.get("footer", {}).get("camera", "")
    match = re.search(r'(?:Room|Nest)_?(\d+)', cam_name, re.IGNORECASE) or re.search(r'\d+', cam_name)
    if match:
        room = match.group(1) if match.lastindex else match.group(0)
    else:
        room = str(data.get("room", "01"))

    # Determine Ring Number for this bird
    # Prefer ROOM_RING_NUMBERS mapping if available for this room
    mapped_ring = ROOM_RING_NUMBERS.get(room, {}).get(gender)
    ring_val = mapped_ring if mapped_ring else gdata.get("ring_number", "---")
    
    ring_str = str(ring_val).strip()
    if not ring_str or ring_str.lower() in ("none", "*(none listed)*", "n/a", "---", ""):
        ring_display = "Ring No. None"
    elif ring_str.lower().startswith("ring no"):
        ring_display = ring_str
    else:
        ring_display = f"Ring No. {ring_str}"

    # ── Section heights (proportional with top/bottom margin) ────────────
    margin_top = 8
    margin_bottom = 8
    hdr_h = max(62,  int(height * 0.072))
    gap   = max(6,   int(height * 0.012))
    av_h  = max(60,  int(height * 0.190))
    st_h  = max(75,  int(height * 0.105))
    sp_h  = max(75,  int(height * 0.135))
    dt_h  = max(110, int(height * 0.280))
    used  = margin_top + hdr_h + gap + av_h + gap + st_h + gap + sp_h + gap + dt_h + gap
    he_h  = height - used - margin_bottom

    y = margin_top

    # ── Header card component (matching StatCard styling) ─────────────────
    _card(panel, pad, y, SIDEBAR_W - pad, y + hdr_h, alpha=1.0, radius=12)
    icon_cy = y + hdr_h // 2
    
    # 1. Title: "MALE" / "FEMALE"
    _text(panel, g_label, pad + 16, y + 27, GOLD, scale=0.60, thick=2)
    
    # 2. Subtitle: "Ring No. ..."
    # Auto-adjust scale if ring number is long so it fits neatly
    (rw, _), _ = _text_size(ring_display, 0.35, 1)
    max_text_w = (SIDEBAR_W - pad - 24) - (pad + 16) - 16
    ring_scale = 0.35 if rw <= max_text_w else max(0.26, 0.35 * (max_text_w / float(max(1, rw))))
    _text(panel, ring_display, pad + 16, y + 51, GOLD, scale=ring_scale, thick=1, shadow=False)
    
    # 3. Draw gender icon on the right
    icon_x = SIDEBAR_W - pad - 24
    _gender_icon(panel, icon_x, icon_cy - 2, g_sym, GOLD, r=12, thick=2)
    y += hdr_h + gap

    # ── Avatar placeholder ────────────────────────────────────────────────
    _card(panel, pad, y, SIDEBAR_W - pad, y + av_h, border_color=PANEL_BORDER)
    
    # Falcon Image Loading
    base_root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    digits = "".join(filter(str.isdigit, str(room)))
    r_int = int(digits) if digits else 1
    r_str_padded = f"{r_int:02d}"
    r_str_plain = str(r_int)

    pic_dir_candidates = [
        os.path.join(base_root, "NOFA Dashboard", f"Room {r_str_plain}"),
        os.path.join(base_root, "NOFA Dashboard", f"Room {r_str_padded}"),
        os.path.join(base_root, "NOFA Dashboard", f"Room_{r_str_plain}"),
        os.path.join(base_root, "NOFA Dashboard", f"Room_{r_str_padded}"),
        os.path.join(base_root, "NOFA Dashboard", "Dashboard layout", f"Room {r_str_plain}"),
        os.path.join(base_root, "data", "reference_photos", "Images by room", str(room)),
        os.path.join(base_root, "data", "reference_photos", "Images by room", r_str_plain),
        os.path.join(base_root, "data", "reference_photos", "Images by room", r_str_padded),
        os.path.join(base_root, "Images by room", str(room)),
        os.path.join(r"C:\Project\Falcon_Backend_Backup\Falcon_Backend_Backup\Images by room", str(room)),
        r"C:\Project\Falcon_Backend_Backup\Falcon_Backend_Backup\Falcon ERP Pics",
    ]
    pic_dir = next((d for d in pic_dir_candidates if os.path.isdir(d)), pic_dir_candidates[0])
    try:
        pics = sorted([f for f in os.listdir(pic_dir) if f.lower().endswith(('.jpg', '.png'))])
        if pics:
            if len(pics) == 1:
                pic_path = os.path.join(pic_dir, pics[0])
            else:
                m_ring = ROOM_RING_NUMBERS.get(room, {}).get("male", "")
                f_ring = ROOM_RING_NUMBERS.get(room, {}).get("female", "")
                clean_m = re.sub(r'[^A-Za-z0-9]', '', m_ring).lower() if m_ring else ""
                clean_f = re.sub(r'[^A-Za-z0-9]', '', f_ring).lower() if f_ring else ""

                male_pic = None
                female_pic = None

                # 1. Match by gender keyword in filename (e.g. Female.jpg / Male.jpg)
                for p in pics:
                    pl = p.lower()
                    if "female" in pl:
                        female_pic = p
                    elif "male" in pl and "female" not in pl:
                        male_pic = p

                # 2. Match by exact ring number (filename without extension)
                if not male_pic or not female_pic:
                    for p in pics:
                        cp = re.sub(r'[^A-Za-z0-9]', '', os.path.splitext(p)[0]).lower()
                        if clean_m and clean_m == cp and not male_pic:
                            male_pic = p
                        elif clean_f and clean_f == cp and not female_pic:
                            female_pic = p

                # 3. Match by ring number substring (if distinctive)
                if not male_pic or not female_pic:
                    for p in pics:
                        cp = re.sub(r'[^A-Za-z0-9]', '', os.path.splitext(p)[0]).lower()
                        m_match = (clean_m and len(clean_m) >= 3 and clean_m in cp)
                        f_match = (clean_f and len(clean_f) >= 3 and clean_f in cp)
                        if m_match and not f_match and not male_pic:
                            male_pic = p
                        elif f_match and not m_match and not female_pic:
                            female_pic = p

                # 4. Guarantee distinct allocation: if one gender is identified, the other gets the second image
                if male_pic and not female_pic:
                    rem = [p for p in pics if p != male_pic]
                    female_pic = rem[0] if rem else male_pic
                elif female_pic and not male_pic:
                    rem = [p for p in pics if p != female_pic]
                    male_pic = rem[0] if rem else female_pic
                elif not male_pic and not female_pic:
                    # Distinct fallback: male gets first image, female gets second image
                    male_pic = pics[0]
                    female_pic = pics[1]

                chosen_pic = male_pic if gender == "male" else female_pic
                pic_path = os.path.join(pic_dir, chosen_pic)

            img_raw = cv2.imread(pic_path)
            if img_raw is not None:
                box_w = SIDEBAR_W - 2 * pad
                img_res = center_crop_resize(img_raw, box_w, av_h)
                _paste_rounded_image(panel, img_res, pad, y, radius=10, border_color=PANEL_BORDER, border_thick=1)
            else:
                raise Exception()
        else:
            raise Exception()
    except Exception:
        _text(panel, f"[ {g_label} PHOTO ]",
              pad + 20, y + av_h // 2 + 6, GOLD, scale=0.38,
              thick=1, shadow=False)
    y += av_h + gap

    # ── Status / Behavior / Confidence ───────────────────────────────────
    status   = gdata.get("status",     "---")
    behavior = gdata.get("behavior",   "---")
    conf     = float(gdata.get("confidence", 0))

    row_step = st_h // 4
    _card(panel, pad, y, SIDEBAR_W - pad, y + st_h)
    
    # STATUS Row
    _text(panel, "STATUS", pad + 6, y + row_step, GOLD, scale=0.35, thick=1, shadow=False)
    status_w = _text_size(status, 0.40, 1)[0][0]
    st_upper = status.strip().upper()
    status_col = GREEN_C if ("ACTIVE" in st_upper and "NON" not in st_upper and "INACTIVE" not in st_upper) else GRAY
    _text(panel, status, SIDEBAR_W - pad - 6 - status_w, y + row_step, status_col, scale=0.40, thick=1)
    
    # BEHAVIOR Row (clean white color and exact right-alignment)
    _text(panel, "BEHAVIOR", pad + 6, y + row_step * 2, GOLD, scale=0.35, thick=1, shadow=False)
    beh_w = _text_size(behavior, 0.38, 1)[0][0]
    _text(panel, behavior, SIDEBAR_W - pad - 6 - beh_w, y + row_step * 2, WHITE, scale=0.38, thick=1)
    
    # CONFIDENCE Row
    _text(panel, "CONFIDENCE", pad + 6, y + row_step * 3, GOLD, scale=0.35, thick=1, shadow=False)
    conf_str = f"{int(conf)}%"
    conf_w = _text_size(conf_str, 0.42, 1)[0][0]
    _text(panel, conf_str, SIDEBAR_W - pad - 6 - conf_w, y + row_step * 3, GOLD, scale=0.42, thick=1)
    
    bar_y    = y + row_step * 3 + 10
    bar_h_px = max(8, st_h - row_step * 3 - 18)
    _progress_bar(panel, pad + 6, bar_y,
                  SIDEBAR_W - 2 * pad - 12, bar_h_px, conf, GOLD)
    y += st_h + gap

    # ── Activity Level sparkline ──────────────────────────────────────────
    act_vals = gdata.get("activity_levels", [50] * 10)
    inner_sp = sp_h - 30
    _card(panel, pad, y, SIDEBAR_W - pad, y + sp_h)
    _text(panel, "ACTIVITY LEVEL", pad + 6, y + 15, GOLD, scale=0.40,
          thick=1, shadow=False)
    lx = pad + 6
    _text(panel, "100%", lx, y + 26,                  GOLD, scale=0.30,
          thick=1, shadow=False)
    _text(panel, "50%",  lx, y + 26 + inner_sp // 2,  GOLD, scale=0.30,
          thick=1, shadow=False)
    _text(panel, "0%",   lx, y + 26 + inner_sp,       GOLD, scale=0.30,
          thick=1, shadow=False)
    fill_col = tuple(int(c * 0.25) for c in GOLD)
    _sparkline(panel, pad + 30, y + 20,
               SIDEBAR_W - 2 * pad - 36, inner_sp,
               act_vals, GOLD, fill_col)
    tick_labels  = ["00:00", "06:00", "12:00", "18:00", "24:00"]
    tick_x_start = pad + 30
    tick_x_end   = SIDEBAR_W - pad - 6
    tick_step_px = (tick_x_end - tick_x_start) // (len(tick_labels) - 1)
    for ti, tl in enumerate(tick_labels):
        tx = tick_x_start + ti * tick_step_px
        _text(panel, tl, tx - 12, y + sp_h - 4, GOLD, scale=0.27,
              thick=1, shadow=False)
    y += sp_h + gap

    # ── Detection Info (Profile Fields from Excel) ────────────────────────
    # Breed / Origin / Farm / Specie / Location come from Falcon Profile.xlsx
    # via get_falcon_profile(ring_no).  TIME ACTIVE stays live from detection.
    _time_active   = gdata.get("detection_info", {}).get("TIME ACTIVE", "---")
    _excel_profile = get_falcon_profile(ring_str)
    if _excel_profile:
        _farm = _excel_profile.get("farm", "---")
        if not _farm or _farm.upper() in ("NULL", ""):
            _farm = "\u2014"
        det_info = {
            "BREED":       _excel_profile.get("breed",    "---"),
            "ORIGIN":      _excel_profile.get("origin",   "---"),
            "FARM":        _farm,
            "SPECIE":      _excel_profile.get("specie",   "---"),
            "LOCATION":    _excel_profile.get("location", "---"),
            "TIME ACTIVE": _time_active,
        }
    else:
        # Fallback: no Excel match — show raw detection_info from data dict
        det_info = gdata.get("detection_info", {})

    n_rows = max(1, len(det_info))
    lbl_h  = 18
    row_h  = max(20, (dt_h - lbl_h - 8) // n_rows)
    # Max width available for right-aligned value text
    _max_val_w = SIDEBAR_W - pad - 6 - (pad + 6 + 70)

    _card(panel, pad, y, SIDEBAR_W - pad, y + dt_h)
    _text(panel, "DETECTION INFO", pad + 6, y + 15, GOLD, scale=0.40,
          thick=1, shadow=False)
    for ri, (k, v) in enumerate(det_info.items()):
        ry = y + lbl_h + 10 + ri * row_h
        _text(panel, k, pad + 6, ry + row_h - 6, GOLD,
              scale=0.40, thick=1, shadow=False)
        # Auto-scale value font — prevents long names (e.g. FALCO RUSTICOLUS) from clipping
        val_str   = str(v)
        val_scale = 0.40
        val_w     = _text_size(val_str, val_scale, 1)[0][0]
        if val_w > _max_val_w:
            val_scale = max(0.28, val_scale * (_max_val_w / float(max(1, val_w))))
            val_w     = _text_size(val_str, val_scale, 1)[0][0]
        _text(panel, val_str, SIDEBAR_W - pad - 6 - val_w,
              ry + row_h - 6, GOLD, scale=val_scale, thick=1)
    y += dt_h + gap

    # ── Health Indicator (Centred Group with bottom margin) ───────────────
    health    = float(gdata.get("health", 0))
    h_col     = _conf_color(health)
    arc_r     = max(18, min(25, (he_h - 22) // 2))
    grade_lbl = "GOOD" if health >= 70 else "FAIR" if health >= 50 else "LOW"
    _card(panel, pad, y, SIDEBAR_W - pad, y + he_h, alpha=1.0, radius=12)
    _section_label(panel, "HEALTH INDICATOR", pad + 10, y + 16)
    arc_cy = y + 18 + (he_h - 18) // 2
    
    # Calculate group width to center the entire component
    (gw, _), _ = _text_size(grade_lbl, 0.42, 1)
    gap1 = 12
    gap2 = 12
    ecg_w = 46
    total_group_w = (arc_r * 2) + gap1 + gw + gap2 + ecg_w
    
    card_w = SIDEBAR_W - 2 * pad
    group_start_x = pad + (card_w - total_group_w) // 2
    
    arc_cx = group_start_x + arc_r
    grade_x = group_start_x + (arc_r * 2) + gap1
    ex0 = grade_x + gw + gap2
    
    # 1. Health arc
    _health_arc(panel, arc_cx, arc_cy, arc_r, health, h_col)
    
    # 2. Grade text
    _text(panel, grade_lbl, grade_x, arc_cy + 4, h_col, scale=0.42, thick=1)
    
    # 3. Centered ECG squiggle
    ey0 = arc_cy + 2
    ecg = [
        (ex0, ey0),
        (ex0 + 8, ey0),
        (ex0 + 13, ey0 - 10),
        (ex0 + 18, ey0 + 12),
        (ex0 + 23, ey0 - 6),
        (ex0 + 28, ey0),
        (ex0 + 46, ey0)
    ]
    for i in range(len(ecg) - 1):
        cv2.line(panel, ecg[i], ecg[i + 1], h_col, 2, cv2.LINE_AA)

    return panel


# ─── 4d. CENTER CAMERA REGION ────────────────────────────────────────────────

def _build_center(camera_frame: np.ndarray,
                  data: Dict[str, Any]) -> np.ndarray:
    """
    Returns center camera panel with smooth rounded corners and overlaid Binjarra logo.
    """
    h, w = camera_frame.shape[:2]
    panel = np.full((h, w, 3), BG, dtype=np.uint8)
    
    # 1. Round corners of camera feed (matching male/female avatar style)
    _paste_rounded_image(panel, camera_frame, 0, 0, radius=12, border_color=PANEL_BORDER, border_thick=1)
    
    # 2. Draw Binjarra Falcon logo in top-left
    _draw_logo(panel, max_w=200)

    return panel


# ─── 4e. BOTTOM ROW  ─────────────────────────────────────────────────────────

# ─── 4e. STATCARD COMPONENTS & BOTTOM ROW ─────────────────────────────────────

def _draw_stat_card_frame(panel: np.ndarray, x1: int, y1: int, x2: int, y2: int, title: str, radius: int = 12):
    """Draws a distinct, self-contained card container with 12px rounded corners and top title."""
    _card(panel, x1, y1, x2, y2, alpha=1.0, radius=radius)
    _section_label(panel, title, x1 + 16, y1 + 18)


def _draw_readiness_card(panel: np.ndarray, x1: int, y1: int, x2: int, y2: int, mr_data: Dict[str, Any]):
    """Renders the Readiness card content: circular gauge (left) + 2x2 metric grid (right)."""
    _draw_stat_card_frame(panel, x1, y1, x2, y2, "READINESS", radius=12)
    card_w = x2 - x1
    card_h = y2 - y1
    cy = y1 + card_h // 2 + 8
    
    # Left gauge
    pct = float(mr_data.get("percent", 85))
    gauge_cx = x1 + 48
    _circle_pct(panel, gauge_cx, cy, 28, pct, GOLD, grade="")
    
    # 2x2 Grid (Props/data-driven with auto status coloring)
    metrics = [
        ("ENVIRONMENT", str(mr_data.get("environment", "Optimal")), mr_data.get("env_status", "optimal")),
        ("TEMPERATURE", str(mr_data.get("temperature", "24.6 C")), mr_data.get("temp_status", "normal")),
        ("HUMIDITY",    str(mr_data.get("humidity", "56%")),        mr_data.get("hum_status", "normal")),
        ("LIGHT LEVEL", str(mr_data.get("light_level", "Optimal")), mr_data.get("light_status", "optimal")),
    ]
    
    col1_x = x1 + 94
    col2_x = x1 + 94 + (card_w - 94 - 14) // 2 + 4
    
    row1_y = y1 + 46
    row2_y = y1 + 92
    
    for idx, (label, val, status) in enumerate(metrics):
        col_x = col1_x if (idx % 2 == 0) else col2_x
        label_y = row1_y if (idx < 2) else row2_y
        val_y = label_y + 18
        
        st_l = str(status).lower()
        if st_l in ("optimal", "good", "active", "high") or "optimal" in val.lower():
            v_col = GREEN_C
        elif st_l in ("warning", "uncertain"):
            v_col = YELLOW_C
        elif st_l in ("alert", "danger"):
            v_col = RED_C
        else:
            v_col = WHITE
            
        _text(panel, label, col_x, label_y, GOLD, scale=0.28, thick=1, shadow=False)
        _text(panel, val, col_x, val_y, v_col, scale=0.38, thick=2)


def _draw_ai_insight_card(panel: np.ndarray, x1: int, y1: int, x2: int, y2: int, ai_data: Dict[str, Any]):
    """Renders the AI Insight card content: circular AI badge (left) + centered paragraph text (right)."""
    _draw_stat_card_frame(panel, x1, y1, x2, y2, "AI INSIGHT", radius=12)
    card_w = x2 - x1
    card_h = y2 - y1
    cy = y1 + card_h // 2 + 8
    
    # Left AI microchip logo matching gauge size
    gauge_cx = x1 + 48
    _draw_ai_chip_logo(panel, gauge_cx, cy, size=64)
    
    # Horizontally centered text lines
    lines = ai_data.get("text_lines", [])
    y_start = y1 + 48
    line_h = 18
    text_cx = x1 + 94 + (card_w - 94 - 14) // 2
    for li, line in enumerate(lines[:5]):
        (tw, _), _ = _text_size(line, 0.35, 1)
        _text(panel, line, text_cx - tw // 2, y_start + li * line_h, WHITE, scale=0.35, thick=1, shadow=False)


def _draw_progress_card(panel: np.ndarray, x1: int, y1: int, x2: int, y2: int, mp_data: Dict[str, Any], title: str = "PROGRESS"):
    """Renders the Progress card content: circular gauge (left) + dynamic progress bars (right)."""
    _draw_stat_card_frame(panel, x1, y1, x2, y2, title, radius=12)
    card_w = x2 - x1
    card_h = y2 - y1
    cy = y1 + card_h // 2 + 8
    
    # Left gauge
    pct = float(mp_data.get("percent", 82))
    gauge_cx = x1 + 48
    _circle_pct(panel, gauge_cx, cy, 28, pct, GOLD, grade="")
    
    # Dynamic stages array
    stages = mp_data.get("stages", [
        {"label": "COURTSHIP",   "percent": int(mp_data.get("courtship", 95))},
        {"label": "INTERACTION", "percent": int(mp_data.get("interaction", 85))},
        {"label": "MATING",      "percent": int(mp_data.get("mating", 40))},
        {"label": "COMPLETION",  "percent": int(mp_data.get("completion", 0))},
    ])
    
    bar_ox = x1 + 94
    bar_right = x2 - 16
    bar_w = bar_right - bar_ox
    
    for si, stg in enumerate(stages[:4]):
        slbl = stg.get("label", "")
        spct = int(stg.get("percent", 0))
        scol = GOLD if spct > 0 else MUTED
        sy = y1 + 44 + si * 24
        
        # Label (left)
        _text(panel, slbl, bar_ox, sy, GOLD if spct > 0 else GRAY, scale=0.28, thick=1, shadow=False)
        # Percentage (right)
        pct_text = f"{spct}%"
        (pw, _), _ = _text_size(pct_text, 0.28, 1)
        _text(panel, pct_text, bar_right - pw, sy, WHITE if spct > 0 else GRAY, scale=0.28, thick=1)
        # 6px thick progress bar
        _progress_bar(panel, bar_ox, sy + 4, bar_w, 6, spct, scol)


def _build_bottom_row(total_width: int, data: Dict[str, Any]) -> np.ndarray:
    h = BOTTOM_H
    panel = np.full((h, total_width, 3), BG, dtype=np.uint8)

    # 3 distinct floating StatCards with 16px gap
    margin_x = 10
    margin_y = 6
    gap = 14
    available_w = total_width - 2 * margin_x - 2 * gap
    card_w = available_w // 3
    card_h = h - 2 * margin_y
    
    # ── Dynamic AI Insight Generation ──
    event_label = data.get("event", {}).get("label", "").lower()
    ai_insight_data = data.get("ai_insight", {}).copy()
    if "eggs" in event_label:
        ai_insight_data["text_lines"] = [
            "Eggs detected in",
            "the nest. Incubation",
            "period is active.",
            "Monitoring nest",
            "temperature closely."
        ]
    elif "moving" in event_label:
        ai_insight_data["text_lines"] = [
            "Falcon is currently",
            "moving. Activity",
            "level is moderate.",
            "No immediate",
            "threats detected."
        ]
    elif "eating" in event_label:
        ai_insight_data["text_lines"] = [
            "Falcon is eating.",
            "Feeding behavior",
            "is normal. Health",
            "metrics indicate",
            "optimal condition."
        ]
    elif "together" in event_label:
        ai_insight_data["text_lines"] = [
            "Male and female",
            "are together.",
            "Social interaction",
            "and bonding",
            "behaviors observed."
        ]
    elif "mating" in event_label:
        ai_insight_data["text_lines"] = [
            "Male showing active",
            "courtship behavior.",
            "Female in nesting",
            "position. Mating",
            "likely in progress."
        ]

    # ── Dynamic Progress Generation ──
    mating_progress_data = data.get("mating_progress", {}).copy()
    progress_title = "PROGRESS"
    
    if "eggs" in event_label:
        progress_title = "NESTING PROGRESS"
        mating_progress_data["percent"] = 95
        mating_progress_data["stages"] = [
            {"label": "INCUBATION",  "percent": 100},
            {"label": "TEMPERATURE", "percent": 95},
            {"label": "TURNING",     "percent": 90},
            {"label": "PROTECTION",  "percent": 100},
        ]
    elif "moving" in event_label:
        progress_title = "ACTIVITY PROGRESS"
        mating_progress_data["percent"] = 45
        mating_progress_data["stages"] = [
            {"label": "ALERTNESS", "percent": 80},
            {"label": "ACTIVITY",  "percent": 65},
            {"label": "FORAGING",  "percent": 30},
            {"label": "EXPLORING", "percent": 40},
        ]
    elif "eating" in event_label:
        progress_title = "FEEDING PROGRESS"
        mating_progress_data["percent"] = 60
        mating_progress_data["stages"] = [
            {"label": "PREPARATION", "percent": 100},
            {"label": "FEEDING",     "percent": 85},
            {"label": "DIGESTING",   "percent": 40},
            {"label": "RESTING",     "percent": 15},
        ]
    elif "together" in event_label:
        progress_title = "BONDING PROGRESS"
        mating_progress_data["percent"] = 72
        mating_progress_data["stages"] = [
            {"label": "PROXIMITY",   "percent": 100},
            {"label": "SOCIALIZING", "percent": 85},
            {"label": "BONDING",     "percent": 70},
            {"label": "RELAXING",    "percent": 50},
        ]
    elif "mating" in event_label:
        progress_title = "MATING PROGRESS"
        mating_progress_data["percent"] = 82
        mating_progress_data["stages"] = [
            {"label": "COURTSHIP",   "percent": 95},
            {"label": "INTERACTION", "percent": 85},
            {"label": "MATING",      "percent": 40},
            {"label": "COMPLETION",  "percent": 0},
        ]
    else:
        progress_title = "PROGRESS"

    # ── Card 1: Readiness ────────────────────────────────────────────────
    x1_0 = margin_x
    x2_0 = x1_0 + card_w
    _draw_readiness_card(panel, x1_0, margin_y, x2_0, margin_y + card_h, data.get("mating_readiness", {}))

    # ── Card 2: AI Insight ───────────────────────────────────────────────
    x1_1 = x2_0 + gap
    x2_1 = x1_1 + card_w
    _draw_ai_insight_card(panel, x1_1, margin_y, x2_1, margin_y + card_h, ai_insight_data)

    # ── Card 3: Progress ─────────────────────────────────────────────────
    x1_2 = x2_1 + gap
    x2_2 = x1_2 + card_w
    _draw_progress_card(panel, x1_2, margin_y, x2_2, margin_y + card_h, mating_progress_data, progress_title)

    return panel


# ══════════════════════════════════════════════════════════════════════════════
# ❺  PUBLIC ENTRY POINT
# ══════════════════════════════════════════════════════════════════════════════

def get_room_dashboard_template(room_identifier: Any) -> Optional[np.ndarray]:
    """
    Finds and loads the pre-rendered 1920x928 dashboard template image for a given room.
    Checks NOFA Dashboard/All Dashboard images/ and NOFA Dashboard/Dashboard layout/.
    """
    if not room_identifier:
        return None
    digits = "".join(filter(str.isdigit, str(room_identifier)))
    if not digits:
        return None
    r_int = int(digits)
    r_padded = f"{r_int:02d}"
    r_plain = str(r_int)

    base_root = Path(__file__).resolve().parent.parent
    candidates = [
        base_root / "NOFA Dashboard" / "All Dashboard images" / f"Room {r_padded} - Dashboard.jpg",
        base_root / "NOFA Dashboard" / "All Dashboard images" / f"Room {r_plain} - Dashboard.jpg",
        base_root / "NOFA Dashboard" / "Dashboard layout" / f"Room {r_plain} - Room{r_plain}.dashboard.jpg",
        base_root / "NOFA Dashboard" / "Dashboard layout" / f"Room {r_padded} - Room{r_padded}.dashboard.jpg",
        base_root / "NOFA Dashboard" / "All Dsahboard images" / f"Room {r_padded} - Dashboard.jpg",
    ]
    for c in candidates:
        if c.is_file():
            img = cv2.imread(str(c))
            if img is not None and img.shape[0] == 928 and img.shape[1] == 1920:
                return img
    return None


def render_dashboard_v2(camera_frame: np.ndarray,
                        data: Dict[str, Any]) -> np.ndarray:
    """
    Compose the full V2 dashboard around a camera frame.
    Uses the pre-designed room dashboard template (from NOFA Dashboard) if available,
    or programmatically renders the full dashboard dynamically as fallback.
    """
    # Normalize camera frame to standard HD (1280x720) so dashboard proportions remain uniform across all cameras
    STANDARD_CAM_W = 1280
    STANDARD_CAM_H = 720
    cam_h, cam_w = camera_frame.shape[:2]
    if cam_w != STANDARD_CAM_W or cam_h != STANDARD_CAM_H:
        interp = cv2.INTER_AREA if (cam_w > STANDARD_CAM_W or cam_h > STANDARD_CAM_H) else cv2.INTER_LINEAR
        camera_frame = cv2.resize(camera_frame, (STANDARD_CAM_W, STANDARD_CAM_H), interpolation=interp)
        cam_w, cam_h = STANDARD_CAM_W, STANDARD_CAM_H

    # ── Check for Pre-Rendered Room Template (from NOFA Dashboard) ────────────
    room_id = data.get("room")
    if not room_id:
        cam_str = data.get("footer", {}).get("camera", "")
        digits = "".join(filter(str.isdigit, cam_str))
        room_id = digits if digits else "01"

    template = get_room_dashboard_template(room_id)
    if template is not None:
        composite = template.copy()

        # 1. Stamp annotated camera frame into center viewport (Y: 0..720, X: 320..1600)
        center_cam = _build_center(camera_frame, data)
        composite[0:720, 320:1600] = center_cam

        # 2. Stamp live telemetry bottom strip (Y: 720..880, X: 320..1600)
        bottom_strip = _build_bottom_row(cam_w, data)
        composite[720:880, 320:1600] = bottom_strip

        # 3. Stamp live footer bar (Y: 880..928, X: 320..1600)
        footer_bar = _build_footer(cam_w, data)
        composite[880:928, 320:1600] = footer_bar

        return composite

    # ── Fallback: Full Dynamic Generation ─────────────────────────────────

    # ── 1. Build center column pieces ────────────────────────────────────
    #  Camera frame (annotated copy)
    center_cam = _build_center(camera_frame, data)

    #  Bottom 3-panel strip  (same width as camera)
    bottom_strip = _build_bottom_row(cam_w, data)

    #  Footer bar  (same width as camera)
    footer_bar = _build_footer(cam_w, data)

    #  Stack them into one center column
    center_col = np.vstack([center_cam, bottom_strip, footer_bar])
    center_h   = center_col.shape[0]   # cam_h + BOTTOM_H + FOOTER_H

    # ── 2. Sidebars spanning the full center height ───────────────────────
    def _fit(panel, target_h):
        ph = panel.shape[0]
        if ph == target_h:
            return panel
        if ph > target_h:
            return panel[:target_h]
        ext = np.full((target_h - ph, SIDEBAR_W, 3), BG, dtype=np.uint8)
        # Draw a thin gold bottom border on the extension so sidebar looks
        # cleanly terminated
        _hline(ext, target_h - ph - 1, 0, SIDEBAR_W, PANEL_BORDER)
        return np.vstack([panel, ext])

    left_sb  = _fit(_build_sidebar(center_h, "male",   data), center_h)
    right_sb = _fit(_build_sidebar(center_h, "female", data), center_h)

    # Gold divider lines between sidebar and center
    left_sb[:, -1]  = GOLD
    right_sb[:, 0]  = GOLD

    # ── 3. Total width ────────────────────────────────────────────────────
    total_w = SIDEBAR_W + cam_w + SIDEBAR_W

    # ── 4. Header (full width) ────────────────────────────────────────────
    header = _build_header(total_w, data)

    # ── 5. Middle row: [ Left | Center column | Right ] ───────────────────
    mid_strip = np.hstack([left_sb, center_col, right_sb])

    # ── 6. Final composite ────────────────────────────────────────────────
    composite = mid_strip
    return composite
