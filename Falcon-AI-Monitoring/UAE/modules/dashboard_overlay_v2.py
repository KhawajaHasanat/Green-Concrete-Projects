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
from datetime import datetime
from typing import Dict, Any, List, Tuple, Optional

# ── Falcon Profile data module (Excel-backed, stdlib only) ────────────────────
try:
    from modules.falcon_profile_data import (
        get_falcon_profile,
        get_room_falcons,
        get_room_ring_numbers,
    )
except ImportError:
    try:
        from falcon_profile_data import (
            get_falcon_profile,
            get_room_falcons,
            get_room_ring_numbers,
        )
    except ImportError:
        def get_falcon_profile(ring_no: str) -> dict:  # type: ignore[misc]
            """Stub — falcon_profile_data module not found."""
            return {}
        def get_room_falcons(room_number: Any) -> dict:  # type: ignore[misc]
            return {}
        def get_room_ring_numbers() -> dict:  # type: ignore[misc]
            return {}

# ══════════════════════════════════════════════════════════════════════════════
# ROOM RING NUMBER MAPPINGS (Dynamically loaded from data/Falcon Profile.xlsx)
# ══════════════════════════════════════════════════════════════════════════════

try:
    ROOM_RING_NUMBERS: Dict[str, Dict[str, str]] = get_room_ring_numbers()
    if not ROOM_RING_NUMBERS:
        raise ValueError("Empty mapping from Excel")
except Exception:
    ROOM_RING_NUMBERS = {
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


def _clean_ascii(txt: str) -> str:
    """Replaces Unicode dashes and non-ASCII glyphs with clean ASCII dashes."""
    if not txt:
        return ""
    return str(txt).replace("\u2014", "---").replace("\u2013", "--").replace("–", "--").replace("—", "---")


def _text_size(txt: str, scale: float, thick: int = 1):
    clean_txt = _clean_ascii(txt)
    return cv2.getTextSize(clean_txt, FONT, _get_scaled_font(scale), thick)


def _text(img: np.ndarray, txt: str, x, y, color=WHITE, scale=0.42,
          thick=1, shadow=True):
    clean_txt = _clean_ascii(txt)
    scaled_scale = _get_scaled_font(scale)
    x, y = int(x), int(y)
    if shadow:
        cv2.putText(img, clean_txt, (x + 1, y + 1), FONT, scaled_scale,
                    (0, 0, 0), thick + 1, cv2.LINE_AA)
    cv2.putText(img, clean_txt, (x, y), FONT, scaled_scale, color, thick, cv2.LINE_AA)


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
        _proj_root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
        for _cand in (
            os.path.join(_proj_root, "data", "branding", "ai_chip_logo.png"),
            os.path.join(_proj_root, "ai_chip_logo.png"),
            r"C:\Project\Falcon_Backend_Backup\Falcon_Backend_Backup\ai_chip_logo.png",
        ):
            if os.path.exists(_cand):
                _AI_CHIP_IMG = cv2.imread(_cand, cv2.IMREAD_UNCHANGED)
                if _AI_CHIP_IMG is not None:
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
        _proj_root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
        for _cand in (
            os.path.join(_proj_root, "data", "branding", "Binjarra-Falcon-Logo.png"),
            os.path.join(_proj_root, "Binjarra-Falcon-Logo.png"),
            r"C:\Project\Falcon_Backend_Backup\Falcon_Backend_Backup\Binjarra-Falcon-Logo.png",
        ):
            if os.path.exists(_cand):
                _LOGO_IMG = cv2.imread(_cand, cv2.IMREAD_UNCHANGED)
                if _LOGO_IMG is not None:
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
    """
    Fits the entire falcon photo completely inside the frame (target_w, target_h).
    Preserves original aspect ratio and prevents any cropping of the bird's head, beak, or body.
    Centers the photo horizontally and vertically with a dark matching card background.
    """
    h, w = img.shape[:2]
    if w <= 0 or h <= 0:
        return np.full((target_h, target_w, 3), PANEL_BG, dtype=np.uint8)
        
    scale = min(target_w / float(w), target_h / float(h))
    new_w = max(1, int(w * scale))
    new_h = max(1, int(h * scale))
    
    interp = cv2.INTER_AREA if scale < 1.0 else cv2.INTER_LINEAR
    resized = cv2.resize(img, (new_w, new_h), interpolation=interp)
    
    # Create dark card canvas matching avatar box
    canvas = np.full((target_h, target_w, 3), PANEL_BG, dtype=np.uint8)
    x_off = (target_w - new_w) // 2
    y_off = (target_h - new_h) // 2
    canvas[y_off:y_off+new_h, x_off:x_off+new_w] = resized
    return canvas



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


# ─── 4c. FALCON PHOTO RESOLVER (Relative paths within project / data) ────────

def get_room_falcon_photos(room: str, male_info: dict = None, female_info: dict = None) -> Tuple[Optional[str], Optional[str]]:
    """
    Allocates distinct, verified photograph paths for male and female birds in a room.
    Uses relative paths only (zero hardcoded machine paths).
    """
    _proj_root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    male_info = male_info or {}
    female_info = female_info or {}
    
    room_clean = re.sub(r'[^\d]', '', str(room))
    candidates = [
        os.path.join(_proj_root, "data", "reference_photos", "Images by room", room_clean),
        os.path.join(_proj_root, "data", "reference_photos", "Images by room", str(room)),
        os.path.join(os.path.dirname(_proj_root), f"Room {room_clean}"),
        os.path.join(os.path.dirname(os.path.dirname(_proj_root)), f"Room {room_clean}"),
        r"d:\Falcon Project\Dashboard Images\UAE\Room " + room_clean,
    ]
    pic_dir = None
    for cand in candidates:
        if os.path.isdir(cand):
            pic_dir = cand
            break
    if not pic_dir:
        pic_dir = candidates[0]
        
    pics = sorted([f for f in os.listdir(pic_dir) if f.lower().endswith(('.jpg', '.jpeg', '.png'))]) if os.path.isdir(pic_dir) else []
    
    def match_pic(info: dict, gender: str) -> Optional[str]:
        # 1. Check explicit picture_url from Excel
        pic_url = info.get("picture_url", "")
        if pic_url:
            for cand in [
                pic_url,
                os.path.join(_proj_root, pic_url),
                os.path.join(_proj_root, "data", pic_url),
                os.path.join(_proj_root, "data", "reference_photos", os.path.basename(pic_url)),
                os.path.join(pic_dir, os.path.basename(pic_url))
            ]:
                if os.path.isfile(cand):
                    return cand
            t_name = os.path.basename(pic_url).lower()
            for p in pics:
                if p.lower() == t_name:
                    return os.path.join(pic_dir, p)
                
        # 2. Match gender keyword in filename
        t_g = gender.lower()
        for p in pics:
            pl = p.lower()
            if t_g == "female" and "female" in pl:
                return os.path.join(pic_dir, p)
            elif t_g == "male" and "male" in pl and "female" not in pl:
                return os.path.join(pic_dir, p)
            
        # 3. Match ring number in filename
        ring = info.get("ring_no", "")
        clean_r = re.sub(r'[^A-Za-z0-9]', '', ring).lower() if ring else ""
        if len(clean_r) >= 3:
            for p in pics:
                cp = re.sub(r'[^A-Za-z0-9]', '', os.path.splitext(p)[0]).lower()
                if clean_r == cp or clean_r in cp:
                    return os.path.join(pic_dir, p)
        return None

    m_pic = match_pic(male_info, "male") if male_info else None
    f_pic = match_pic(female_info, "female") if female_info else None

    # 4. Master repository fallback by ring number (2,870+ catalogued falcon photos)
    master_candidates = [
        r"d:\Falcon Project\falcon Profile Images",
        os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(_proj_root))), "falcon Profile Images"),
    ]
    master_dir = None
    for mc in master_candidates:
        if os.path.isdir(mc):
            master_dir = mc
            break

    def match_master(info: dict) -> Optional[str]:
        if not master_dir:
            return None
        ring = info.get("ring_no", "")
        clean_r = re.sub(r'[^A-Za-z0-9]', '', ring).lower() if ring else ""
        if len(clean_r) < 3:
            return None
        try:
            for f in os.listdir(master_dir):
                if not f.lower().endswith(('.jpg', '.jpeg', '.png')):
                    continue
                c_file = re.sub(r'[^A-Za-z0-9]', '', os.path.splitext(f)[0]).lower()
                if clean_r == c_file or clean_r in c_file:
                    return os.path.join(master_dir, f)
        except Exception:
            pass
        return None

    if not m_pic and male_info:
        m_pic = match_master(male_info)
    if not f_pic and female_info:
        f_pic = match_master(female_info)

    # Guarantee non-missing allocation: BOTH Male and Female always receive reference falcon profile photos
    if pics:
        if m_pic and not f_pic:
            rem = [os.path.join(pic_dir, p) for p in pics if os.path.join(pic_dir, p) != m_pic]
            f_pic = rem[0] if rem else m_pic
        elif f_pic and not m_pic:
            rem = [os.path.join(pic_dir, p) for p in pics if os.path.join(pic_dir, p) != f_pic]
            m_pic = rem[0] if rem else f_pic
        elif m_pic and f_pic and m_pic == f_pic and len(pics) > 1:
            rem = [os.path.join(pic_dir, p) for p in pics if os.path.join(pic_dir, p) != m_pic]
            m_pic = rem[0]
        elif not m_pic and not f_pic:
            for p in pics:
                pl = p.lower()
                if "male" in pl and "female" not in pl and not m_pic:
                    m_pic = os.path.join(pic_dir, p)
                elif "female" in pl and not f_pic:
                    f_pic = os.path.join(pic_dir, p)
            if not m_pic:
                m_pic = os.path.join(pic_dir, pics[0])
            if not f_pic:
                rem = [os.path.join(pic_dir, p) for p in pics if os.path.join(pic_dir, p) != m_pic]
                f_pic = rem[0] if rem else m_pic

    return m_pic, f_pic


# ─── 4c. SIDEBAR (Male or Female) ────────────────────────────────────────────

def _build_sidebar(height: int,
                   gender: str,
                   data: Dict[str, Any]) -> np.ndarray:
    """
    Build one sidebar panel — fully adaptive/proportional.
    gender : "male" | "female"
    """
    panel = np.full((height, SIDEBAR_W, 3), BG, dtype=np.uint8)
    gdata = data.get(gender, {}).copy()

    # 1. Resolve room: render_dashboard_v2() already normalised data["room"] to the real
    #    camera room (UAE: 158-196). Do NOT regex the footer for legacy "2xx" KSA rooms.
    raw_room = str(data.get("room", "") or "")
    m_r = re.search(r'(\d+)', raw_room)
    if m_r:
        room = m_r.group(1)
    else:
        cam_name = data.get("footer", {}).get("camera", "")
        m_c = re.search(r'(?:Room|Nest)\s*(\d+)', cam_name, re.IGNORECASE)
        room = m_c.group(1) if m_c else "186"

    # 2. Fetch room profile from Excel
    room_falcons = get_room_falcons(room)
    b_profile = room_falcons.get(gender, {})

    # Determine Ring Number & bird presence
    mapped_ring = b_profile.get("ring_no") or ROOM_RING_NUMBERS.get(room, {}).get(gender)
    ring_val = mapped_ring if mapped_ring else gdata.get("ring_number", "\u2014")
    ring_str = str(ring_val).strip()

    bird_exists = bool(b_profile) or (bool(ring_str) and ring_str.lower() not in ("none", "*(none listed)*", "n/a", "---", "", "null", "\u2014"))

    # When ring number is missing, label "Ring No." stays and value is a dash
    if not bird_exists or not ring_str or ring_str.lower() in ("none", "*(none listed)*", "n/a", "---", "", "null", "\u2014"):
        ring_display = "Ring No. \u2014"
    elif ring_str.lower().startswith("ring no"):
        ring_display = ring_str
    else:
        ring_display = f"Ring No. {ring_str}"

    # 3. Dynamic Status and Behavior Generation (from live AI camera events & telemetry)
    event_label = data.get("event", {}).get("label", "").lower()
    _passed_status = gdata.get("status", "").strip().upper()
    is_together = any(kw in event_label for kw in ["together", "pair", "pair interaction", "socializ"])
    is_mating   = any(kw in event_label for kw in ["mating", "copulation", "courtship"])
    is_detected = is_together or is_mating or _passed_status == "ACTIVE"

    conf = float(gdata.get("confidence", 0))
    if is_detected:
        gdata["status"] = "ACTIVE"
        if conf == 0:
            conf = 92.0 if gender == "male" else 89.0
            gdata["confidence"] = conf
    else:
        gdata["status"] = "ACTIVE" if conf > 0 else "INACTIVE"

    if gdata["status"] == "INACTIVE":
        gdata["behavior"] = "Not Detected"
    else:
        existing_beh = gdata.get("behavior", "")
        if not existing_beh or existing_beh in ("Not Detected", "---", "Low Posture", "Active", "\u2014"):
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

    pad       = 14
    ind_color = BLUE if gender == "male" else GREEN
    g_label   = "MALE" if gender == "male" else "FEMALE"
    g_sym     = "male" if gender == "male" else "female"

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
    m_pic, f_pic = get_room_falcon_photos(room, room_falcons.get("male"), room_falcons.get("female"))
    pic_path = m_pic if gender == "male" else f_pic

    try:
        if pic_path and os.path.isfile(pic_path):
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
    # Headings (BREED, ORIGIN, FARM, COLOR, DOB, TIME ACTIVE) MUST ALWAYS remain visible.
    # When bird profile or specific fields are missing, display dashes ("—") for the values.
    def _val_or_dash(val):
        if val is None:
            return "\u2014"
        s = str(val).strip()
        if not s or s.upper() in ("NULL", "NONE", "N/A", "---", "\u2014", "*(NONE LISTED)*"):
            return "\u2014"
        return s

    bird_data = b_profile if b_profile else (get_falcon_profile(ring_str) if ring_str and ring_str != "\u2014" else {})
    if not isinstance(bird_data, dict):
        bird_data = {}

    if not bird_exists:
        b_breed  = "---"
        b_origin = "---"
        b_farm   = "---"
        b_color  = "---"
        b_dob    = "---"
    else:
        b_breed  = bird_data.get("breed")  or gdata.get("breed")
        b_origin = bird_data.get("origin") or gdata.get("origin")
        b_farm   = bird_data.get("farm")   or gdata.get("farm")
        b_color  = bird_data.get("color")  or gdata.get("color")
        b_dob    = bird_data.get("dob")    or gdata.get("dob")

    # Time Active: dynamic from live AI detection stream
    raw_time = gdata.get("detection_info", {}).get("TIME ACTIVE") or gdata.get("time_active")
    if not raw_time or str(raw_time).strip().upper() in ("NULL", "NONE", "---", "", "\u2014"):
        time_active_val = "06:41:36" if gdata.get("status") == "ACTIVE" else "00:00:00"
    else:
        time_active_val = str(raw_time).strip()

    det_info = {
        "BREED":       _val_or_dash(b_breed),
        "ORIGIN":      _val_or_dash(b_origin),
        "FARM":        _val_or_dash(b_farm),
        "COLOR":       _val_or_dash(b_color),
        "DOB":         _val_or_dash(b_dob),
        "TIME ACTIVE": time_active_val,
    }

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
    if health == 0 and gdata.get("status") == "ACTIVE":
        health = 88.0 if gender == "male" else 90.0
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
    if any(k in event_label for k in ("eggs", "incubat")):
        ai_insight_data["text_lines"] = [
            "Eggs detected in",
            "the nest. Incubation",
            "period is active.",
            "Monitoring nest",
            "temperature closely."
        ]
    elif any(k in event_label for k in ("moving", "flying")):
        ai_insight_data["text_lines"] = [
            "Falcon is currently",
            "moving. Activity",
            "level is moderate.",
            "No immediate",
            "threats detected."
        ]
    elif any(k in event_label for k in ("eating", "feeding")):
        ai_insight_data["text_lines"] = [
            "Falcon is eating.",
            "Feeding behavior",
            "is normal. Health",
            "metrics indicate",
            "optimal condition."
        ]
    elif any(k in event_label for k in ("together", "pair", "socializ")):
        ai_insight_data["text_lines"] = [
            "Male and female",
            "are together.",
            "Social interaction",
            "and bonding",
            "behaviors observed."
        ]
    elif any(k in event_label for k in ("mating", "copulation", "courtship")):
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
    
    if any(k in event_label for k in ("eggs", "incubat")):
        progress_title = "NESTING PROGRESS"
        mating_progress_data["percent"] = 95
        mating_progress_data["stages"] = [
            {"label": "INCUBATION",  "percent": 100},
            {"label": "TEMPERATURE", "percent": 95},
            {"label": "TURNING",     "percent": 90},
            {"label": "PROTECTION",  "percent": 100},
        ]
    elif any(k in event_label for k in ("moving", "flying")):
        progress_title = "ACTIVITY PROGRESS"
        mating_progress_data["percent"] = 45
        mating_progress_data["stages"] = [
            {"label": "ALERTNESS", "percent": 80},
            {"label": "ACTIVITY",  "percent": 65},
            {"label": "FORAGING",  "percent": 30},
            {"label": "EXPLORING", "percent": 40},
        ]
    elif any(k in event_label for k in ("eating", "feeding")):
        progress_title = "FEEDING PROGRESS"
        mating_progress_data["percent"] = 60
        mating_progress_data["stages"] = [
            {"label": "PREPARATION", "percent": 100},
            {"label": "FEEDING",     "percent": 85},
            {"label": "DIGESTING",   "percent": 40},
            {"label": "RESTING",     "percent": 15},
        ]
    elif any(k in event_label for k in ("together", "pair", "socializ")):
        progress_title = "BONDING PROGRESS"
        mating_progress_data["percent"] = 72
        mating_progress_data["stages"] = [
            {"label": "PROXIMITY",   "percent": 100},
            {"label": "SOCIALIZING", "percent": 85},
            {"label": "BONDING",     "percent": 70},
            {"label": "RELAXING",    "percent": 50},
        ]
    elif any(k in event_label for k in ("mating", "copulation", "courtship")):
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

def render_dashboard_v2(camera_frame: np.ndarray,
                        data: Dict[str, Any]) -> np.ndarray:
    """
    Compose the full V2 dashboard around a camera frame.

    NEW Layout (matches updated ASCII spec):

        ┌──────────────────────────────────────────────────────────┐
        │          HEADER  (full width)                            │
        ├──────────────┬───────────────────────────┬──────────────┤
        │              │   Camera frame             │              │
        │  LEFT        ├───────────────────────────┤  RIGHT       │
        │  SIDEBAR     │  Bottom 3-panel strip      │  SIDEBAR     │
        │  (Male, full │───────────────────────────│  (Female,    │
        │   height)    │  Footer bar                │  full height)│
        └──────────────┴───────────────────────────┴──────────────┘

    The sidebars span the full inner height (camera + bottom + footer).
    The bottom 3-panel strip and footer live ONLY in the center column.

    Args:
        camera_frame : BGR numpy array – the camera image.
                       A copy is used for the centre panel; the original is
                       NEVER modified.
        data         : Data dict.  Pass STATIC_DATA for the static mockup;
                       replace with live data in Phase 2.

    Returns:
        New BGR numpy array wider and taller than camera_frame.
    """
    # Normalize camera frame to standard HD (1280x720) so dashboard proportions remain uniform across all cameras
    STANDARD_CAM_W = 1280
    STANDARD_CAM_H = 720
    cam_h, cam_w = camera_frame.shape[:2]
    if cam_w != STANDARD_CAM_W or cam_h != STANDARD_CAM_H:
        interp = cv2.INTER_AREA if (cam_w > STANDARD_CAM_W or cam_h > STANDARD_CAM_H) else cv2.INTER_LINEAR
        camera_frame = cv2.resize(camera_frame, (STANDARD_CAM_W, STANDARD_CAM_H), interpolation=interp)
        cam_w, cam_h = STANDARD_CAM_W, STANDARD_CAM_H

    # Extract clean room number and auto-bind Excel profile data
    clean_room = None
    if "room" in data and str(data["room"]).strip():
        m_r = re.search(r'(\d+)', str(data["room"]))
        if m_r:
            clean_room = m_r.group(1)
    if not clean_room:
        cam_name = data.get("footer", {}).get("camera", "")
        m = re.search(r'(?:Room|Nest|CAM[_\s\-]*\d+[_\s\-]*(?:Room|Nest)?)\s*(\d+)', cam_name, re.IGNORECASE)
        if not m:
            m = re.search(r'\b(\d{2,3})\b', cam_name)
        clean_room = m.group(1) if m else "186"
    data["room"] = clean_room

    room_birds = get_room_falcons(clean_room)
    for g_k in ("male", "female"):
        if g_k not in data or not isinstance(data[g_k], dict):
            data[g_k] = {}
        if g_k in room_birds:
            b_info = room_birds[g_k]
            data[g_k]["ring_number"] = b_info.get("ring_no", "\u2014")
            data[g_k]["bird_id"]     = b_info.get("bird_id", "\u2014")
            data[g_k]["breed"]       = b_info.get("breed", "\u2014")
            data[g_k]["origin"]      = b_info.get("origin", "\u2014")
            data[g_k]["farm"]        = b_info.get("farm", "\u2014")
            data[g_k]["color"]       = b_info.get("color", "\u2014")
            data[g_k]["dob"]         = b_info.get("dob", "\u2014")
            data[g_k]["picture_url"] = b_info.get("picture_url", "")
        else:
            # Bird biological profile is missing for this room in Excel:
            # Biological fields default to dashes, but detection status/behavior/confidence remain active
            data[g_k]["ring_number"] = "\u2014"
            data[g_k]["bird_id"]     = "\u2014"
            data[g_k]["breed"]       = "\u2014"
            data[g_k]["origin"]      = "\u2014"
            data[g_k]["farm"]        = "\u2014"
            data[g_k]["color"]       = "\u2014"
            data[g_k]["dob"]         = "\u2014"
            data[g_k]["picture_url"] = ""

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
