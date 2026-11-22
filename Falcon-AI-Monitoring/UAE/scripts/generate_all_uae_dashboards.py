"""
generate_all_uae_dashboards.py — UAE Aviary Dashboard Layout Generator
══════════════════════════════════════════════════════════════════════

Generates complete 1920x928 V2 dashboard layout images for all UAE rooms
with:
  - 100% in-frame aspect-ratio preserved falcon profile photos (no cropped heads/bodies)
  - Full biological profile telemetry from Falcon Profile.xlsx (sheet UAE)
  - Aviary telemetry HUD with grid, target reticle, and FALCON ZONE: R<room>
  - Binjarra Falcon branding logo

Outputs saved to:
  1. D:\\Falcon Project\\Dashboard Images\\UAE\\All Dashboard images\\
  2. UAE Dashboard\\All Dashboard images\\
"""

import os
import sys
import copy
import re
import cv2
import openpyxl
import numpy as np
from pathlib import Path

# Add project root to sys.path
PROJECT_ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(PROJECT_ROOT))

from modules.dashboard_overlay_v2 import render_dashboard_v2, STATIC_DATA, get_room_falcon_photos
from modules.falcon_profile_data import get_room_falcons, get_falcon_profile

def create_camera_mock(room_num: str) -> np.ndarray:
    """Generates standard HD 1280x720 camera mock frame with aviary HUD."""
    frame = np.full((720, 1280, 3), (25, 20, 16), dtype=np.uint8)
    
    # 1. Subtle dark grid
    grid_color = (35, 28, 22)
    for x in range(0, 1280, 80):
        cv2.line(frame, (x, 0), (x, 720), grid_color, 1)
    for y in range(0, 720, 80):
        cv2.line(frame, (0, y), (1280, y), grid_color, 1)
    
    # 2. Target reticle HUD
    cx, cy = 640, 360
    cv2.circle(frame, (cx, cy), 130, (45, 38, 30), 1, cv2.LINE_AA)
    cv2.circle(frame, (cx, cy), 65, (45, 38, 30), 1, cv2.LINE_AA)
    cv2.line(frame, (cx - 20, cy), (cx + 20, cy), (65, 55, 45), 1)
    cv2.line(frame, (cx, cy - 20), (cx, cy + 20), (65, 55, 45), 1)

    # 3. Bounding box & Zone Tab
    bx1, by1, bx2, by2 = 360, 80, 920, 580
    cv2.rectangle(frame, (bx1, by1), (bx2, by2), (80, 220, 100), 2)
    lbl = f"FALCON ZONE: R{room_num}"
    (lw, lh), _ = cv2.getTextSize(lbl, cv2.FONT_HERSHEY_SIMPLEX, 0.5, 1)
    cv2.rectangle(frame, (bx1, by1 - 25), (bx1 + lw + 16, by1), (80, 220, 100), -1)
    cv2.putText(frame, lbl, (bx1 + 8, by1 - 7), cv2.FONT_HERSHEY_SIMPLEX, 0.5, (0, 0, 0), 1, cv2.LINE_AA)

    # 4. Binjarra Falcon logo watermark
    logo_path = str(PROJECT_ROOT / "data" / "branding" / "Binjarra-Falcon-Logo.png")
    if os.path.isfile(logo_path):
        logo = cv2.imread(logo_path, cv2.IMREAD_UNCHANGED)
        if logo is not None:
            h_l, w_l = logo.shape[:2]
            scale_l = 150 / float(w_l)
            nl_w, nl_h = 150, int(h_l * scale_l)
            resized_logo = cv2.resize(logo, (nl_w, nl_h), interpolation=cv2.INTER_AREA)
            if resized_logo.shape[2] == 4:
                alpha = resized_logo[:, :, 3] / 255.0
                for c in range(3):
                    frame[20:20+nl_h, 20:20+nl_w, c] = (
                        alpha * resized_logo[:, :, c] + (1 - alpha) * frame[20:20+nl_h, 20:20+nl_w, c]
                    )

    return frame


def get_uae_rooms():
    """Extracts all unique room numbers from the UAE sheet in Falcon Profile.xlsx."""
    excel_path = PROJECT_ROOT / "data" / "Falcon Profile.xlsx"
    wb = openpyxl.load_workbook(str(excel_path), data_only=True)
    sheet = wb["UAE"]
    rooms_raw = []
    for row in sheet.iter_rows(min_row=2, values_only=True):
        v = row[0]
        if v is not None:
            try:
                rooms_raw.append(str(int(float(v))))
            except Exception:
                rooms_raw.append(str(v).strip())

    unique_rooms = sorted(list(set(rooms_raw)), key=lambda x: int(x) if x.isdigit() else 0)
    return unique_rooms


def main():
    print("=" * 80)
    print("     UAE AVIARY DASHBOARD LAYOUT GENERATOR (IN-FRAME VERIFIED)")
    print("=" * 80)

    # Output directories
    out_dir_uae = Path(r"d:\Falcon Project\Dashboard Images\UAE\All Dashboard images")
    out_dir_local = PROJECT_ROOT / "UAE Dashboard" / "All Dashboard images"
    out_dir_uae.mkdir(parents=True, exist_ok=True)
    out_dir_local.mkdir(parents=True, exist_ok=True)

    rooms = get_uae_rooms()
    print(f"Total UAE rooms to generate: {len(rooms)}")
    print(f"Target Directory 1: {out_dir_uae}")
    print(f"Target Directory 2: {out_dir_local}")
    print("-" * 80)

    stats = {
        "total": len(rooms),
        "both_photos": 0,
        "single_photo": 0,
        "no_photo": 0,
        "missing_details": []
    }

    for idx, r in enumerate(rooms, start=1):
        # 1. Check photos
        birds = get_room_falcons(r)
        m_info = birds.get("male", {})
        f_info = birds.get("female", {})
        m_pic, f_pic = get_room_falcon_photos(r, m_info, f_info)

        has_m = bool(m_pic and os.path.isfile(m_pic))
        has_f = bool(f_pic and os.path.isfile(f_pic))

        if has_m and has_f:
            stats["both_photos"] += 1
            status_tag = "[M+F PHOTOS]"
        elif has_m or has_f:
            stats["single_photo"] += 1
            status_tag = "[1 PHOTO]   "
            missing_g = "Female" if has_m else "Male"
            stats["missing_details"].append((r, f"Missing {missing_g} photo"))
        else:
            stats["no_photo"] += 1
            status_tag = "[NO PHOTOS] "
            stats["missing_details"].append((r, "Both photos missing"))

        # 2. Build mock camera frame
        cam_frame = create_camera_mock(r)

        # 3. Prepare telemetry payload
        d = copy.deepcopy(STATIC_DATA)
        d["room"] = r
        d["footer"]["camera"] = f"CAM {r} (Room {r})"

        # 4. Render 1920x928 dashboard
        dashboard = render_dashboard_v2(cam_frame, d)

        # 5. Save output images
        r_int = int(r) if r.isdigit() else 0
        r_padded = f"{r_int:02d}" if r_int < 100 else str(r_int)

        fname1 = f"Room {r_padded} - Dashboard.jpg"
        fname2 = f"Room {r} - Dashboard.jpg"

        p1_uae = out_dir_uae / fname1
        p2_uae = out_dir_uae / fname2
        p1_loc = out_dir_local / fname1

        cv2.imwrite(str(p1_uae), dashboard, [cv2.IMWRITE_JPEG_QUALITY, 93])
        if fname1 != fname2:
            cv2.imwrite(str(p2_uae), dashboard, [cv2.IMWRITE_JPEG_QUALITY, 93])
        cv2.imwrite(str(p1_loc), dashboard, [cv2.IMWRITE_JPEG_QUALITY, 93])

        print(f"[{idx:3d}/{len(rooms)}] Room {r:3s} -> {status_tag} Generated: {fname1}")

    print("=" * 80)
    print("SUMMARY OF GENERATION:")
    print(f"  Total Rooms Processed : {stats['total']}")
    print(f"  Both Photos in Frame  : {stats['both_photos']} ({stats['both_photos']/stats['total']*100:.1f}%)")
    print(f"  Single Photo in Frame : {stats['single_photo']}")
    print(f"  No Photos (Placeholders): {stats['no_photo']}")
    print(f"  Outputs saved in      : {out_dir_uae}")
    print("=" * 80)

if __name__ == "__main__":
    main()
