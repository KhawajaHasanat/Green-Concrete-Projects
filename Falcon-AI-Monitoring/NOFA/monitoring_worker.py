"""
Falcon Control Center - Isolated Camera Monitoring Worker
==========================================================
Runs ALL camera/RTSP/AI threads inside its own OS process, launched by the
Control Center backend (modules/monitoring_manager.py).

Why a separate process?
    RTSP reads (cv2.VideoCapture / cap.read) are blocking C calls that can hang
    for up to ~30 s on a slow or unreachable camera. A cooperative "stop flag"
    cannot interrupt them, so stopping took a very long time.
    With a dedicated process, Stop simply terminates it - exactly like pressing
    Ctrl+C in the console - and the OS tears everything down instantly.

Usage (started automatically by the Control Center):
    python monitoring_worker.py --rooms 201 202 203
"""

import os
import sys
import time
import argparse
from pathlib import Path

ROOT = Path(__file__).resolve().parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))
os.chdir(ROOT)

os.environ.setdefault("PYTHONIOENCODING", "utf-8")
os.environ.setdefault("PYTHONUTF8", "1")
for _stream in (sys.stdout, sys.stderr):
    try:
        _stream.reconfigure(encoding="utf-8", errors="replace", line_buffering=True)
    except Exception:
        pass


def _exit_when_parent_dies(parent_pid: int):
    """Terminate this worker as soon as the Control Center process disappears (Windows)."""
    import threading
    import ctypes

    def _watch():
        SYNCHRONIZE = 0x00100000
        kernel32 = ctypes.windll.kernel32
        handle = kernel32.OpenProcess(SYNCHRONIZE, False, parent_pid)
        if not handle:
            os._exit(0)  # parent already gone
        kernel32.WaitForSingleObject(handle, 0xFFFFFFFF)
        os._exit(0)

    threading.Thread(target=_watch, daemon=True).start()


def main() -> int:
    parser = argparse.ArgumentParser(description="Falcon camera monitoring worker")
    parser.add_argument("--rooms", type=int, nargs="*", default=None,
                        help="Room numbers to monitor (default: settings.ACTIVE_ROOMS)")
    parser.add_argument("--parent-pid", type=int, default=0,
                        help="Exit automatically when this process ends")
    args = parser.parse_args()

    if args.parent_pid and os.name == "nt":
        _exit_when_parent_dies(args.parent_pid)

    from config import settings
    from modules.room_mapping import ROOM_TO_CAMERAS
    from modules.folder_structure_manager import initialize_folder_structure

    rooms = args.rooms or list(settings.ACTIVE_ROOMS)

    # Importing test_dual_models also configures logging (file + stdout)
    import test_dual_models
    from test_dual_models import start_room_monitoring

    initialize_folder_structure(
        base_output_dir=str(settings.OUTPUT_DIR),
        room_numbers=rooms,
        room_to_cameras=ROOM_TO_CAMERAS,
    )

    all_threads = []
    for room_num in rooms:
        print(f"Room {room_num}: launching camera streams...", flush=True)
        try:
            threads = start_room_monitoring(
                room_identifier=room_num,
                output_dir=settings.OUTPUT_DIR,
                falcon_model_path=settings.FALCON_MODEL_PATH,
                egg_model_path=settings.EGG_MODEL_PATH,
                mating_model_path=settings.MATING_MODEL_PATH,
                eating_model_path=settings.EATING_MODEL_PATH,
            )
            all_threads.extend(threads)
            print(f"Room {room_num}: {len(threads)} cameras online", flush=True)
        except Exception as exc:
            print(f"Room {room_num}: failed to start - {exc}", file=sys.stderr, flush=True)
        time.sleep(0.05)  # tiny stagger only; no artificial multi-second delay

    print(f"Facility online: {len(rooms)} rooms, {len(all_threads)} cameras. Telemetry active.", flush=True)

    # Heartbeat for the Control Center status panel (parsed by the parent, not shown in logs)
    while True:
        alive = sum(1 for _, t in all_threads if t.is_alive())
        print(f"@@STATUS {alive} {len(all_threads)}", flush=True)
        time.sleep(3)


if __name__ == "__main__":
    try:
        sys.exit(main())
    except KeyboardInterrupt:
        sys.exit(0)
