"""
Professional OpenCV UI Overlay for Falcon Detection System
===========================================================

Provides non-intrusive, premium visual overlays:
  1. Corner-bracket bounding boxes (no full rectangles)
  2. Alpha-blended pill-style labels
  3. Targeting centroid dots (solid + hollow ring)
  4. Fading motion trails with decreasing thickness
  5. Semi-transparent bottom control bar with key hints
  6. Drop-shadow status panel text (bottom-right)
  7. Alpha-blended transparent PNG logo (top-left)

All functions operate on numpy/cv2 frames in-place or return
a modified copy.  Thread-safe (no shared mutable state outside
the TrailStore class, which is per-detector).
"""

import cv2
import numpy as np
import os
import logging
from collections import defaultdict

logger = logging.getLogger(__name__)

# ---------------------------------------------------------------------------
# 1.  Corner-Bracket Bounding Boxes
# ---------------------------------------------------------------------------

def draw_box(frame, x1, y1, x2, y2, color, thickness=2, bracket_ratio=0.21):
    """
    Draw corner-bracket bounding box (four L-shaped corners only).

    Args:
        frame:         BGR image (modified in-place)
        x1, y1:        top-left corner
        x2, y2:        bottom-right corner
        color:         BGR tuple
        thickness:     line thickness (default 2)
        bracket_ratio: bracket length as fraction of shortest side (≈20-22 %)
    """
    x1, y1, x2, y2 = int(x1), int(y1), int(x2), int(y2)
    w = x2 - x1
    h = y2 - y1
    blen = int(min(w, h) * bracket_ratio)
    blen = max(blen, 6)  # never shorter than 6 px

    corners = [
        # top-left
        [np.array([[x1, y1 + blen], [x1, y1], [x1 + blen, y1]], dtype=np.int32)],
        # top-right
        [np.array([[x2 - blen, y1], [x2, y1], [x2, y1 + blen]], dtype=np.int32)],
        # bottom-left
        [np.array([[x1, y2 - blen], [x1, y2], [x1 + blen, y2]], dtype=np.int32)],
        # bottom-right
        [np.array([[x2 - blen, y2], [x2, y2], [x2, y2 - blen]], dtype=np.int32)],
    ]

    for pts in corners:
        cv2.polylines(frame, pts, isClosed=False, color=color,
                      thickness=thickness, lineType=cv2.LINE_AA)


# ---------------------------------------------------------------------------
# 2.  Pill-Style Labels (alpha-blended background)
# ---------------------------------------------------------------------------

def draw_label(frame, text, x1, y1, color, font_scale=0.55,
               thickness=1, alpha=0.60, pad=5):
    """
    Draw a pill-style label slightly above the bounding box.

    The label background is alpha-blended so the camera feed remains
    partially visible beneath it.

    Args:
        frame:      BGR image (modified in-place)
        text:       label string
        x1, y1:     top-left of the bounding box
        color:      BGR tuple for the background pill
        font_scale: cv2 font scale
        thickness:  text thickness
        alpha:      background opacity  (0 = invisible, 1 = opaque)
        pad:        pixel padding around text
    """
    font = cv2.FONT_HERSHEY_SIMPLEX
    (tw, th), baseline = cv2.getTextSize(text, font, font_scale, thickness)

    # pill rectangle coordinates (slightly above the box)
    rx1 = int(x1)
    ry1 = int(y1) - th - 2 * pad
    rx2 = rx1 + tw + 2 * pad
    ry2 = int(y1)

    # Clamp to frame boundaries
    h, w = frame.shape[:2]
    rx1 = max(0, rx1)
    ry1 = max(0, ry1)
    rx2 = min(w, rx2)
    ry2 = min(h, ry2)

    # Alpha-blend the background pill
    roi = frame[ry1:ry2, rx1:rx2]
    if roi.size > 0:
        overlay = roi.copy()
        cv2.rectangle(overlay, (0, 0), (roi.shape[1], roi.shape[0]),
                      color, -1)
        cv2.addWeighted(overlay, alpha, roi, 1.0 - alpha, 0, roi)
        frame[ry1:ry2, rx1:rx2] = roi

    # White text centered inside the pill
    tx = rx1 + pad
    ty = ry2 - pad
    cv2.putText(frame, text, (tx, ty), font, font_scale,
                (255, 255, 255), thickness, cv2.LINE_AA)


# ---------------------------------------------------------------------------
# 3.  Targeting Centroid Dots
# ---------------------------------------------------------------------------

def draw_centroid(frame, cx, cy, color, inner_radius=4, outer_radius=8):
    """
    Draw a targeting centroid: solid inner dot + hollow outer ring.

    Args:
        frame:        BGR image (modified in-place)
        cx, cy:       centre coordinates
        color:        BGR tuple
        inner_radius: solid dot radius
        outer_radius: ring radius
    """
    cx, cy = int(cx), int(cy)
    cv2.circle(frame, (cx, cy), inner_radius, color, -1, cv2.LINE_AA)
    cv2.circle(frame, (cx, cy), outer_radius, color, 1,  cv2.LINE_AA)


# ---------------------------------------------------------------------------
# 4.  Fading Motion Trails
# ---------------------------------------------------------------------------

class TrailStore:
    """Per-detector store of centroid histories for fading trails."""

    def __init__(self, max_length=40):
        self.max_length = max_length
        # key = tracking id (int), value = list of (cx, cy) tuples
        self._trails = defaultdict(list)

    def update(self, track_id, cx, cy):
        """Add a new point for the given track_id."""
        trail = self._trails[track_id]
        trail.append((int(cx), int(cy)))
        if len(trail) > self.max_length:
            trail.pop(0)

    def get(self, track_id):
        return self._trails.get(track_id, [])

    def clear(self):
        self._trails.clear()


def draw_trail(frame, points, color, max_thickness=3):
    """
    Draw a fading motion trail connecting historical centroid points.

    Newer segments are thicker and fully saturated; older segments
    thin out and fade toward black.

    Args:
        frame:         BGR image (modified in-place)
        points:        list of (cx, cy) tuples, oldest first
        color:         BGR tuple (used for the newest segment)
        max_thickness: thickness of the newest segment
    """
    n = len(points)
    if n < 2:
        return

    for i in range(n - 1):
        # alpha fraction: 0.0 (oldest) → 1.0 (newest)
        frac = (i + 1) / n
        faded_color = tuple(int(c * frac) for c in color)
        thick = max(1, int(max_thickness * frac))
        cv2.line(frame, points[i], points[i + 1],
                 faded_color, thick, cv2.LINE_AA)


# ---------------------------------------------------------------------------
# 5.  Bottom Control Bar (key hints)
# ---------------------------------------------------------------------------

def draw_controls(frame, text="Q/ESC Quit  |  SPACE Pause  |  S Screenshot",
                  bar_height=28, alpha=0.65):
    """
    Draw a full-width semi-transparent bar at the very bottom of the
    frame with light-grey key-binding hints.

    Args:
        frame:      BGR image (modified in-place)
        text:       key hints string
        bar_height: pixel height of the bar
        alpha:      bar opacity (0 = invisible, 1 = fully dark)
    """
    h, w = frame.shape[:2]
    by1 = h - bar_height

    # Alpha-blended dark bar
    roi = frame[by1:h, 0:w]
    overlay = roi.copy()
    overlay[:] = (20, 20, 20)  # near-black
    cv2.addWeighted(overlay, alpha, roi, 1.0 - alpha, 0, roi)
    frame[by1:h, 0:w] = roi

    # Light grey text, vertically centred in the bar
    font = cv2.FONT_HERSHEY_SIMPLEX
    font_scale = 0.40
    (tw, th), _ = cv2.getTextSize(text, font, font_scale, 1)
    tx = (w - tw) // 2
    ty = by1 + (bar_height + th) // 2
    cv2.putText(frame, text, (tx, ty), font, font_scale,
                (190, 190, 190), 1, cv2.LINE_AA)


# ---------------------------------------------------------------------------
# 6.  Shadowed Status Panel (bottom-right, no background box)
# ---------------------------------------------------------------------------

def draw_status_panel(frame, lines, bar_height=28, color=(200, 200, 200),
                      shadow_color=(0, 0, 0), font_scale=0.45):
    """
    Render plain-text status readout above the bottom control bar,
    right-aligned, with a drop-shadow effect.

    Args:
        frame:        BGR image (modified in-place)
        lines:        list of strings (bottom line drawn lowest)
        bar_height:   height of the bottom control bar to stay above
        color:        text colour
        shadow_color: shadow colour (drawn at +1 px offset)
        font_scale:   cv2 font scale
    """
    h, w = frame.shape[:2]
    font = cv2.FONT_HERSHEY_SIMPLEX
    line_gap = 22
    margin_right = 12
    base_y = h - bar_height - 12  # start above the control bar

    for i, text in enumerate(reversed(lines)):
        (tw, th), _ = cv2.getTextSize(text, font, font_scale, 1)
        tx = w - tw - margin_right
        ty = base_y - i * line_gap

        # Shadow (+1 px offset)
        cv2.putText(frame, text, (tx + 1, ty + 1), font, font_scale,
                    shadow_color, 1, cv2.LINE_AA)
        # Foreground
        cv2.putText(frame, text, (tx, ty), font, font_scale,
                    color, 1, cv2.LINE_AA)


# ---------------------------------------------------------------------------
# 7.  Alpha-Blended Transparent PNG Logo (top-left)
# ---------------------------------------------------------------------------

_logo_cache = {}  # path → BGRA numpy array (cached once per path)


def _load_logo(logo_path, max_height=60):
    """Load and resize a 4-channel PNG, cache the result."""
    if logo_path in _logo_cache:
        return _logo_cache[logo_path]

    if not os.path.isfile(logo_path):
        logger.warning(f"Logo file not found: {logo_path}")
        _logo_cache[logo_path] = None
        return None

    img = cv2.imread(logo_path, cv2.IMREAD_UNCHANGED)
    if img is None:
        logger.warning(f"Failed to load logo: {logo_path}")
        _logo_cache[logo_path] = None
        return None

    # If the image has no alpha channel, add a fully opaque one
    if img.shape[2] == 3:
        alpha = np.full((*img.shape[:2], 1), 255, dtype=np.uint8)
        img = np.concatenate([img, alpha], axis=2)

    # Resize keeping aspect ratio
    lh, lw = img.shape[:2]
    if lh > max_height:
        scale = max_height / lh
        img = cv2.resize(img, (int(lw * scale), max_height),
                         interpolation=cv2.INTER_AREA)

    _logo_cache[logo_path] = img
    logger.info(f"Logo loaded and cached: {logo_path} "
                f"({img.shape[1]}x{img.shape[0]})")
    return img


def overlay_logo(frame, logo_path, margin=8, max_height=60):
    """
    Alpha-blend a transparent PNG logo onto the top-left corner.

    Args:
        frame:      BGR image (modified in-place)
        logo_path:  path to a 4-channel PNG
        margin:     pixel margin from top-left corner
        max_height: maximum logo height in pixels
    """
    logo = _load_logo(logo_path, max_height)
    if logo is None:
        return

    lh, lw = logo.shape[:2]
    fh, fw = frame.shape[:2]

    # Ensure logo fits
    if lh + margin > fh or lw + margin > fw:
        return

    # Region of interest in the frame
    y1, y2 = margin, margin + lh
    x1, x2 = margin, margin + lw
    roi = frame[y1:y2, x1:x2]

    # Split logo into BGR + alpha
    logo_bgr = logo[:, :, :3]
    logo_alpha = logo[:, :, 3].astype(np.float32) / 255.0

    # Alpha blending: out = logo * alpha + background * (1 - alpha)
    for c in range(3):
        roi[:, :, c] = (logo_alpha * logo_bgr[:, :, c] +
                        (1.0 - logo_alpha) * roi[:, :, c]).astype(np.uint8)

    frame[y1:y2, x1:x2] = roi


# ---------------------------------------------------------------------------
# 8.  Startup Logo Pre-Warm & Validation
# ---------------------------------------------------------------------------

def pre_warm_logo(logo_path, max_height=60):
    """
    Load and cache the logo at startup so the first frame is not delayed.
    Logs a clear error if the file is missing or corrupted.
    Call this once during system initialisation, NOT inside the detection loop.

    Args:
        logo_path:  absolute path to the PNG logo file
        max_height: maximum rendered height in pixels (default 60)

    Returns:
        True if the logo loaded successfully, False otherwise.
    """
    import os
    if not os.path.isfile(logo_path):
        logger.error(
            f"[LOGO] FileNotFoundError: logo not found at '{logo_path}'. "
            "Logo will be SKIPPED on all frames."
        )
        _logo_cache[logo_path] = None
        return False

    logo = _load_logo(logo_path, max_height)
    if logo is None:
        logger.error(
            f"[LOGO] Load failed (cv2.imread returned None) for '{logo_path}'. "
            "File may be corrupted. Logo will be SKIPPED."
        )
        return False

    logger.info(
        f"[LOGO] Pre-warmed OK: '{logo_path}' "
        f"-> {logo.shape[1]}w x {logo.shape[0]}h px, "
        f"{logo.shape[2]} channels"
    )
    return True


# ---------------------------------------------------------------------------
# Convenience: draw a full detection (box + label + centroid) in one call
# ---------------------------------------------------------------------------

def draw_detection(frame, x1, y1, x2, y2, label, color, conf=None):
    """
    Draw a complete professional detection annotation:
      - Corner-bracket box
      - Pill-style label
      - Centroid dot + ring

    Args:
        frame:  BGR image (modified in-place)
        x1–y2:  bounding box
        label:  detection category string
        color:  BGR colour tuple
        conf:   optional confidence score (appended to label if given)
    """
    draw_box(frame, x1, y1, x2, y2, color)

    display_text = f"{label} {conf:.2f}" if conf is not None else label
    draw_label(frame, display_text, x1, y1, color)

    cx = (x1 + x2) / 2.0
    cy = (y1 + y2) / 2.0
    draw_centroid(frame, cx, cy, color)
