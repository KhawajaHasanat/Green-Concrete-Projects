"""
Falcon Aviary AI Monitoring System - Test-Dev Unified Entry Point
=================================================================
Includes Universal System Diagnostic, Hardware-Aware Model Selection,
Non-Blocking Event Recording, and Decoupled Image Export.
"""

import os
import sys
import time
import signal
import logging
import logging.handlers
import argparse
from pathlib import Path
from datetime import datetime, timedelta

# Ensure Test-Dev is in sys.path
TEST_DEV_ROOT = Path(__file__).resolve().parent
if str(TEST_DEV_ROOT) not in sys.path:
    sys.path.insert(0, str(TEST_DEV_ROOT))

from config import settings
from modules.system_inspector import (
    get_system_hardware_info,
    check_dependencies,
    print_system_startup_report
)
from modules.model_selector import select_optimal_yolo_model
from modules.camera_logger import CameraLogger
from modules.room_mapping import ROOM_TO_CAMERAS, get_cameras_for_room
from modules.folder_structure_manager import initialize_folder_structure
from test_dual_models import start_room_monitoring

# ── Global State ──────────────────────────────────────────────────────────────
running = True
active_camera_threads = []
camera_loggers = {}

# ── Configure Logging into logs/system/ ─────────────────────────────────────────
log_dir = settings.LOGS_DIR / "system"
log_dir.mkdir(parents=True, exist_ok=True)
main_log_file = log_dir / "system.log"

logging.basicConfig(
    level=logging.INFO,
    format='%(asctime)s - %(name)s - %(levelname)s - %(message)s',
    handlers=[
        logging.handlers.RotatingFileHandler(
            str(main_log_file),
            mode='a',
            maxBytes=10 * 1024 * 1024,
            backupCount=5,
            encoding='utf-8'
        ),
        logging.StreamHandler(sys.stdout)
    ]
)
logger = logging.getLogger("FalconMain")
master_logger = CameraLogger("master", base_dir=str(settings.LOGS_DIR / "camera_logs"))

def signal_handler(sig, frame):
    """Handle termination signals gracefully."""
    global running
    logger.info(f"Received termination signal ({sig}), shutting down cleanly...")
    running = False
    
    for device_id, logger_instance in camera_loggers.items():
        try:
            logger_instance.log_disconnected()
        except Exception:
            pass
            
    master_logger.log_error("System shut down gracefully.")
    sys.exit(0)

def main():
    global running
    parser = argparse.ArgumentParser(description="Falcon AI Aviary Monitoring System (Test-Dev)")
    parser.add_argument("--room", type=str, help="Specify single room to monitor (e.g. 01, 1, or 25), default is all rooms")
    parser.add_argument("--skip-diagnostics", action="store_true", help="Skip startup hardware diagnostics banner")
    args = parser.parse_args()

    signal.signal(signal.SIGINT, signal_handler)
    signal.signal(signal.SIGTERM, signal_handler)

    # 1. Pre-Flight Hardware Inspection & Dependency Check
    hw_info = get_system_hardware_info()
    deps = check_dependencies()

    # 2. Hardware-Aware Model Selection
    selected_model_path, model_label, selection_reason = select_optimal_yolo_model(
        mode=getattr(settings, "YOLO_MODEL_MODE", "AUTO"),
        large_model_path=settings.YOLO_LARGE_MODEL,
        nano_model_path=settings.YOLO_NANO_MODEL,
        allow_fallback=getattr(settings, "ALLOW_MODEL_FALLBACK", True)
    )
    # Inject dynamically selected model into settings
    settings.FALCON_MODEL_PATH = selected_model_path

    # 3. Print Comprehensive Startup Report
    if not args.skip_diagnostics:
        feature_flags = {
            "LIVE_VIDEO_ENABLED": getattr(settings, "LIVE_VIDEO_ENABLED", False),
            "VIDEO_RECORDING_ENABLED": getattr(settings, "VIDEO_RECORDING_ENABLED", True),
            "EVENT_BASED_RECORDING": getattr(settings, "EVENT_BASED_RECORDING", True),
            "SAVE_DETECTION_IMAGES": getattr(settings, "SAVE_DETECTION_IMAGES", True)
        }
        print_system_startup_report(
            hw=hw_info,
            deps=deps,
            model_mode=getattr(settings, "YOLO_MODEL_MODE", "AUTO"),
            selected_model_name=model_label,
            selection_reason=selection_reason,
            feature_flags=feature_flags
        )

    # 4. Initialize output folder structures
    logger.info("Verifying folder hierarchy...")
    initialize_folder_structure(
        base_output_dir=str(settings.OUTPUT_DIR),
        room_numbers=settings.ACTIVE_ROOMS,
        room_to_cameras=ROOM_TO_CAMERAS
    )

    # 5. Determine rooms to run
    rooms_to_monitor = [args.room] if args.room else settings.ACTIVE_ROOMS
    logger.info(f"Target Rooms: {rooms_to_monitor}")

    # 6. Launch room monitoring threads directly
    all_camera_threads = []
    for room_num in rooms_to_monitor:
        room_name = f"Room_{room_num}"
        logger.info(f"Initializing monitoring for {room_name}...")
        
        threads = start_room_monitoring(
            room_identifier=room_num,
            output_dir=settings.OUTPUT_DIR,
            falcon_model_path=settings.FALCON_MODEL_PATH,
            egg_model_path=settings.EGG_MODEL_PATH,
            mating_model_path=settings.MATING_MODEL_PATH,
            eating_model_path=settings.EATING_MODEL_PATH
        )
        all_camera_threads.extend(threads)
        
        # Stagger startup to balance network and GPU initialization
        if len(rooms_to_monitor) > 1:
            time.sleep(3)

    logger.info(f"All {len(rooms_to_monitor)} rooms ({len(all_camera_threads)} cameras) launched successfully.")
    print("=" * 68)
    print(f"Monitoring LIVE: {len(all_camera_threads)} cameras active across {len(rooms_to_monitor)} rooms.")
    print("Press Ctrl+C to terminate.")
    print("=" * 68)

    # 7. Main keep-alive & heartbeat loop
    last_heartbeat = time.time()
    while running:
        time.sleep(10)
        now = time.time()
        if now - last_heartbeat >= 60:
            last_heartbeat = now
            alive_count = sum(1 for _, t in all_camera_threads if t.is_alive())
            logger.info(f"[Heartbeat] Active cameras streaming: {alive_count}/{len(all_camera_threads)}")

    return 0

if __name__ == "__main__":
    sys.exit(main())
