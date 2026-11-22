"""
run_site.py — Site-Agnostic Camera Monitoring Launcher
═══════════════════════════════════════════════════════
Reads ALL cameras directly from modules/site_config.py (ACTIVE_SITE).
Does NOT use room_mapping.py — works for any site with zero changes.

To switch sites: change ACTIVE_SITE in modules/site_config.py only.
"""

import os
import sys
import time
import signal
import logging
import threading
import traceback
from pathlib import Path
from datetime import datetime

# ── Ensure we run from the project root ──────────────────────────────────
_PROJECT_ROOT = str(Path(__file__).resolve().parent)
os.chdir(_PROJECT_ROOT)
sys.path.insert(0, _PROJECT_ROOT)

from modules.site_config import (
    ACTIVE_SITE,
    build_rtsp_url,
    get_working_cameras,
    is_summary_enabled,
    get_site_name,
)
from modules.falcon_detector import FalconDetector
from modules.file_report_manager import FileReportManager

# ── Logging ───────────────────────────────────────────────────────────────
logging.basicConfig(
    level=logging.INFO,
    format="%(asctime)s - %(name)s - %(levelname)s - %(message)s",
    handlers=[
        logging.FileHandler("run_site.log", mode="a", encoding="utf-8"),
        logging.StreamHandler(sys.stdout),
    ],
)
logger = logging.getLogger("run_site")

# ── Global state ──────────────────────────────────────────────────────────
running = True


def signal_handler(sig, frame):
    global running
    logger.info(f"Received signal {sig} — shutting down gracefully...")
    running = False
    sys.exit(0)


def _safe_dir_name(label: str) -> str:
    """Convert a camera label to a safe directory name."""
    return label.strip().replace(" ", "_").replace("/", "_").replace("\\", "_")


def monitor_camera(cam: dict, models: dict, frm):
    """
    Monitor a single camera in its own thread.
    Runs forever (with reconnect) until the global `running` flag is False.

    Args:
        cam    : camera dict from ACTIVE_SITE["CAMERAS"]
        models : dict with keys falcon, egg, mating, eating (model paths)
        frm    : FileReportManager instance (or None if summaries off)
    """
    cam_id    = cam["id"]
    ip        = cam["ip"]
    label     = cam["label"]
    rtsp_full = build_rtsp_url(ip)          # rtsp://user:pass@ip:port/path
    creds     = ACTIVE_SITE["CREDENTIALS"]
    cam_pass  = cam.get("password", creds["password"])

    # Base URL (no embedded credentials — passed separately to OpenCV)
    base_url  = f"rtsp://{ip}:{ACTIVE_SITE['PORT']}{ACTIVE_SITE['STREAM_PATH']}"

    # Per-camera output folder: test_output/CAM_01_Nest_35/
    safe_name  = _safe_dir_name(label)
    output_dir = Path(_PROJECT_ROOT) / "test_output" / f"CAM_{cam_id:02d}_{safe_name}"
    output_dir.mkdir(parents=True, exist_ok=True)

    # Centralized folder shared by ALL cameras: test_output/All Room Detection/
    centralized_dir = Path(_PROJECT_ROOT) / "test_output" / "All Room Detection"

    logger.info(
        f"[CAM {cam_id:02d}] START  label='{label}'  ip={ip}  "
        f"output={output_dir.name}  centralized=All Room Detection"
    )

    while running:
        try:
            detector = FalconDetector(
                falcon_model_path          = models["falcon"],
                egg_model_path             = models["egg"],
                mating_model_path          = models["mating"],
                eating_model_path          = models["eating"],
                output_dir                 = str(output_dir),
                centralized_detections_dir = str(centralized_dir),  # ← explicit UAE centralized path
                rtsp_url                   = rtsp_full,              # used for room-info lookup
                use_category_folders       = True,
                file_report_manager        = frm if is_summary_enabled() else None,
            )
            detector.device_id = f"D{cam_id}"
            detector.room_name = label

            # ── Detection model toggles ─────────────────────────────────────
            # Set to True to enable, False to disable each behaviour model.
            # These override the class-level defaults defined in FalconDetector.
            detector.DETECT_FALCON_STANDALONE = False   # Single falcon (no pair, no movement)
            detector.DETECT_FALCON_MOVING     = False   # Moving falcon
            detector.DETECT_FALCONS_TOGETHER  = True    # Two falcons in proximity
            detector.DETECT_EGGS              = False    # Egg detection
            detector.DETECT_MATING            = True    # Mating behaviour
            detector.DETECT_EATING            = True    # Eating behaviour

            logger.info(f"[CAM {cam_id:02d}] Connecting → {base_url}")

            detector.process_stream(
                rtsp_url           = base_url,
                username           = creds["username"],
                password           = cam_pass,
                output_video_path  = None,
            )

        except Exception as exc:
            logger.error(
                f"[CAM {cam_id:02d}] Exception: {exc}\n"
                f"{traceback.format_exc()}"
            )

        if running:
            logger.info(f"[CAM {cam_id:02d}] Stream ended — reconnecting in 10 s...")
            time.sleep(10)

    logger.info(f"[CAM {cam_id:02d}] Thread exiting.")


def main():
    signal.signal(signal.SIGINT,  signal_handler)
    signal.signal(signal.SIGTERM, signal_handler)

    site_name = get_site_name()
    cameras   = get_working_cameras()

    # ── Startup banner ────────────────────────────────────────────────────
    logger.info("=" * 65)
    logger.info(f"  Falcon Detection System — Site-Agnostic Launcher")
    logger.info(f"  Started : {datetime.now().strftime('%Y-%m-%d %H:%M:%S')}")
    logger.info(f"  Site    : {site_name}")
    logger.info(f"  Cameras : {len(cameras)} working")
    logger.info(f"  Summary : {'ON' if is_summary_enabled() else 'OFF'}")
    logger.info("=" * 65)
    for cam in cameras:
        logger.info(
            f"  [{cam['id']:>2}] {cam['ip']:>15}  {cam['label']}"
        )
    logger.info("=" * 65)

    if not cameras:
        logger.error("No working cameras found in site config. Exiting.")
        return 1

    # ── Model paths (resolved from models/ via config.settings) ──────────
    from config import settings
    models = {
        "falcon"  : settings.resolve_model("yolo26n.pt"),
        "egg"     : settings.resolve_model("best100.pt"),
        "mating"  : settings.resolve_model("couple100best.pt"),
        "eating"  : settings.resolve_model("Eatingbest100.pt"),
    }
    for name, path in models.items():
        if not Path(path).exists():
            logger.error(f"Model file not found: {path}  (model={name})")
            return 1
    logger.info("All model files verified:")
    for name, path in models.items():
        logger.info(f"  {name:>7} -> {path}")

    # ── FileReportManager (only if summaries enabled) ─────────────────────
    frm = None
    if is_summary_enabled():
        room_ids = [str(cam["id"]) for cam in cameras]
        frm = FileReportManager(base_dir=_PROJECT_ROOT, room_ids=room_ids)
        frm.initialize_directories()
        logger.info(f"FileReportManager initialized for {len(room_ids)} cameras.")

    # ── Launch one thread per camera ──────────────────────────────────────
    threads = []
    for cam in cameras:
        t = threading.Thread(
            target  = monitor_camera,
            args    = (cam, models, frm),
            name    = f"CAM-{cam['id']:02d}-{_safe_dir_name(cam['label'])}",
            daemon  = True,
        )
        t.start()
        threads.append(t)
        logger.info(
            f"Thread started: CAM {cam['id']:02d} — {cam['label']}"
        )
        time.sleep(3)   # Stagger startup to avoid VRAM spike

    logger.info(f"All {len(threads)} camera threads running. Press Ctrl+C to stop.")

    # ── Keep-alive heartbeat ──────────────────────────────────────────────
    while running:
        time.sleep(60)
        alive = sum(1 for t in threads if t.is_alive())
        dead  = len(threads) - alive
        logger.info(
            f"Heartbeat — {alive}/{len(threads)} threads alive"
            + (f", {dead} dead (will auto-reconnect)" if dead else "")
        )

    return 0


if __name__ == "__main__":
    sys.exit(main())
