"""
Binjarra Falcon AI™ - Standalone Desktop Control Center
======================================================
Launches the Falcon AI Avian Telemetry System in an isolated native desktop
application window (zero address bars, no browser chrome, dedicated taskbar icon).
"""

import os
import sys
import time
import socket
import logging
import subprocess
import threading
from pathlib import Path
from typing import Optional, Dict, Any
from flask import Flask, request, jsonify, send_file, send_from_directory, Response

# Ensure project root is in sys.path
PROJECT_ROOT = Path(__file__).resolve().parent
if str(PROJECT_ROOT) not in sys.path:
    sys.path.insert(0, str(PROJECT_ROOT))

os.environ["PYTHONIOENCODING"] = "utf-8"
os.environ["PYTHONUTF8"] = "1"
if sys.platform == "win32":
    try:
        if sys.stdout is not None:
            sys.stdout.reconfigure(encoding='utf-8', errors='replace')
        if sys.stderr is not None:
            sys.stderr.reconfigure(encoding='utf-8', errors='replace')
    except Exception:
        pass

from modules.live_logger import install_live_logger, live_logger
install_live_logger()

from config import settings
from modules.settings_manager import get_current_settings, update_settings, restore_default_settings
from modules.monitoring_manager import monitoring_manager

# Lazy-loaded Offline Video Analysis Worker (zero PyTorch/CUDA overhead at startup)
_video_worker_instance = None
_video_worker_lock = threading.Lock()

def get_video_worker(create_if_needed: bool = True):
    """Initializes and returns the offline video worker on-demand only."""
    global _video_worker_instance
    if _video_worker_instance is None and create_if_needed:
        with _video_worker_lock:
            if _video_worker_instance is None:
                logger.info("Lazy-loading Offline Video Analysis Worker & AI models on demand...")
                from modules.video_analysis_worker import video_worker
                _video_worker_instance = video_worker
    return _video_worker_instance




# Setup logging
logging.basicConfig(level=logging.INFO, format='%(asctime)s - [%(name)s] - %(levelname)s - %(message)s')
logger = logging.getLogger("ControlCenterApp")

# Initialize Flask App
app = Flask(__name__, static_folder="ui", template_folder="ui")

# ── Static Branding Route ──────────────────────────────────────────────────────
@app.route('/static/branding/<path:filename>')
def serve_branding(filename):
    branding_dir = PROJECT_ROOT / "data" / "branding"
    return send_from_directory(str(branding_dir), filename)

# ── Main UI Route ─────────────────────────────────────────────────────────────
@app.route('/')
def index():
    ui_file = PROJECT_ROOT / "ui" / "index.html"
    return send_file(str(ui_file))

@app.route('/favicon.ico')
def favicon():
    return send_from_directory(str(PROJECT_ROOT / "ui"), "favicon.ico")

# ── Status & Telemetry Metrics ────────────────────────────────────────────────
@app.route('/api/status', methods=['GET'])
def get_status():
    status = monitoring_manager.get_status()
    return jsonify(status)

@app.route('/api/logs', methods=['GET'])
def get_logs():
    logs = monitoring_manager.get_recent_logs(limit=80)
    return jsonify(logs)

@app.route('/api/logs/clear', methods=['POST'])
def clear_logs():
    live_logger.clear()
    return jsonify({"success": True})

# ── Monitoring Actions ────────────────────────────────────────────────────────
@app.route('/api/monitoring/start_all', methods=['POST'])
def start_all_rooms():
    success = monitoring_manager.start_monitoring()
    return jsonify({"success": success})

@app.route('/api/monitoring/start_room', methods=['POST'])
def start_single_room():
    data = request.get_json(silent=True) or {}
    room = data.get("room", "01")
    try:
        room_str = str(room)
        success = monitoring_manager.start_monitoring([room_str])
        return jsonify({"success": success, "room": room_str})
    except Exception as e:
        return jsonify({"success": False, "error": str(e)}), 400

@app.route('/api/monitoring/stop', methods=['POST'])
def stop_monitoring():
    success = monitoring_manager.stop_monitoring()
    return jsonify({"success": success})

# ── 1-Click Folder Shortcuts ──────────────────────────────────────────────────
@app.route('/api/open_folder', methods=['POST'])
def open_folder():
    data = request.get_json(silent=True) or {}
    folder = data.get("folder", "detections")
    success = monitoring_manager.open_folder(folder)
    return jsonify({"success": success})

def resolve_video_file(path_or_name: str) -> Optional[str]:
    """
    Intelligently resolves a video path or filename to an existing file on disk.
    Handles absolute paths, quoted strings, relative names, and checks known test/upload directories.
    """
    if not path_or_name:
        return None
    clean = path_or_name.strip('\'" \t\r\n')
    if not clean:
        return None

    # 1. Direct path check
    if os.path.isfile(clean):
        return os.path.abspath(clean)

    fname = os.path.basename(clean)

    # 2. Prominent candidate directories
    candidates = [
        r"C:\Project\Falcon_Backend_Backup\Falcon_Backend_Backup\test_output\A",
        r"C:\Project\Falcon_Backend_Backup\Falcon_Backend_Backup\test_output",
        r"C:\Project\Falcon_Backend_Backup\Falcon_Backend_Backup - Dev\test_output\Uploaded_Videos",
        r"C:\Project\Falcon_Backend_Backup\Falcon_Backend_Backup - Dev\test_output\A",
        r"C:\Project\Falcon_Backend_Backup\Falcon_Backend_Backup - Dev\test_output",
        str(Path(settings.OUTPUT_DIR) / "Uploaded_Videos"),
        str(Path(settings.OUTPUT_DIR) / "All Room Detection Videos"),
        str(settings.OUTPUT_DIR),
        str(settings.PROJECT_ROOT),
        str(settings.DATA_DIR),
        str(Path(settings.PROJECT_ROOT).parent / "Falcon_Backend_Backup" / "test_output" / "A"),
        str(Path(settings.PROJECT_ROOT).parent / "Falcon_Backend_Backup" / "test_output")
    ]

    for cdir in candidates:
        candidate_path = os.path.join(cdir, fname)
        if os.path.isfile(candidate_path):
            return os.path.abspath(candidate_path)

    # 3. Recursive search in test_output folders
    for search_root in [str(settings.OUTPUT_DIR), r"C:\Project\Falcon_Backend_Backup\Falcon_Backend_Backup\test_output"]:
        if os.path.isdir(search_root):
            for root, dirs, files in os.walk(search_root):
                if fname in files:
                    found = os.path.join(root, fname)
                    if os.path.isfile(found):
                        return os.path.abspath(found)

    return None

# ── Native Windows File Picker ────────────────────────────────────────────────
@app.route('/api/browse_file', methods=['GET'])
def browse_file():
    selected_path = ""
    def _open_dialog():
        nonlocal selected_path
        try:
            import tkinter as tk
            from tkinter import filedialog
            root = tk.Tk()
            root.withdraw()
            root.attributes('-topmost', True)
            selected_path = filedialog.askopenfilename(
                title="Select Falcon Video Recording",
                filetypes=[
                    ("Video Files (*.mp4;*.avi;*.mov;*.mkv)", "*.mp4;*.avi;*.mov;*.mkv"),
                    ("All Files (*.*)", "*.*")
                ]
            )
            root.destroy()
        except Exception as ex:
            logger.error(f"Error opening file dialog: {ex}")

    try:
        t = threading.Thread(target=_open_dialog)
        t.start()
        t.join(timeout=8.0)
    except Exception as ex:
        logger.error(f"File dialog execution error: {ex}")

    if selected_path:
        selected_path = os.path.normpath(selected_path)
    return jsonify({"file_path": selected_path})

# ── Video File Detection & Live Footage Preview ───────────────────────────────
@app.route('/api/video/upload', methods=['POST'])
def upload_video_file():
    """Uploads a video file from the browser and stores it in the Uploaded_Videos directory."""
    if 'video' not in request.files and 'file' not in request.files:
        return jsonify({"success": False, "message": "No video file provided"}), 400

    file = request.files.get('video') or request.files.get('file')
    if not file or not file.filename:
        return jsonify({"success": False, "message": "No file selected"}), 400

    uploads_dir = Path(settings.OUTPUT_DIR) / "Uploaded_Videos"
    uploads_dir.mkdir(parents=True, exist_ok=True)

    safe_name = Path(file.filename).name.replace(" ", "_")
    save_path = uploads_dir / safe_name

    try:
        file.save(str(save_path))
        size_mb = os.path.getsize(str(save_path)) / (1024 * 1024)
        abs_path = str(save_path.resolve())
        monitoring_manager.add_log("Video Upload", "ok", f"Uploaded {safe_name} ({size_mb:.1f} MB) ready for detection")
        return jsonify({
            "success": True,
            "file_path": abs_path,
            "filename": safe_name,
            "size_mb": round(size_mb, 2),
            "message": f"Successfully uploaded {safe_name} ({size_mb:.1f} MB)"
        })
    except Exception as ex:
        logger.error(f"Failed to save uploaded video: {ex}", exc_info=True)
        return jsonify({"success": False, "message": f"Upload failed: {str(ex)}"}), 500

@app.route('/api/video/analyze', methods=['POST'])
def start_video_analyze():
    data = request.get_json(silent=True) or {}
    raw_path = data.get("video_path", "").strip()
    output_dir = data.get("output_dir", "").strip()
    room_number = str(data.get("room_number", "205"))
    behaviors = data.get("behaviors", {})
    extract_images = bool(data.get("extract_images", False))
    render_dashboard = bool(data.get("render_dashboard", True))

    resolved_path = resolve_video_file(raw_path)
    if not resolved_path or not os.path.isfile(resolved_path):
        return jsonify({
            "success": False,
            "message": f"File does not exist: '{raw_path}'. Please upload or select a valid video file."
        }), 400

    worker = get_video_worker(create_if_needed=True)
    success = worker.start_analysis(
        video_path=resolved_path,
        room_number=room_number,
        output_dir=output_dir if output_dir else None,
        detect_together=behaviors.get("together", False),
        detect_egg=behaviors.get("eggs", False),
        detect_mating=behaviors.get("mating", True),
        detect_eating=behaviors.get("eating", True),
        detect_moving=behaviors.get("moving", False),
        extract_images=extract_images,
        render_dashboard=render_dashboard
    )
    if success:
        dest_desc = f" -> {output_dir}" if output_dir else ""
        img_desc = " + Extracting Images (With & Without Dashboard)" if extract_images else ""
        monitoring_manager.add_log("Offline Video Detection", "ok", f"Analyzing {Path(resolved_path).name} for Room {room_number}{dest_desc}{img_desc}")
    return jsonify({"success": success, "resolved_path": resolved_path})

@app.route('/api/video/stop', methods=['POST'])
def stop_video_analyze():
    worker = get_video_worker(create_if_needed=False)
    if worker:
        worker.stop_analysis()
    return jsonify({"success": True})

@app.route('/api/video/status', methods=['GET'])
def get_video_status():
    default_dir = str((Path(settings.OUTPUT_DIR) / "All Room Detection Videos").resolve())
    worker = get_video_worker(create_if_needed=False)
    if worker is None:
        return jsonify({
            "is_running": False,
            "progress_pct": 0,
            "current_frame": 0,
            "total_frames": 0,
            "status_message": "Idle",
            "output_video_path": None,
            "output_images_dir": None,
            "dashboard_images_dir": None,
            "pure_images_dir": None,
            "extracted_images_count": 0,
            "error_message": None,
            "default_output_dir": default_dir,
            "detection_counts": {"Together": 0, "Eggs": 0, "Mating": 0, "Moving": 0, "Eating": 0}
        })
    st = worker.get_status()
    st["default_output_dir"] = default_dir
    return jsonify(st)

@app.route('/api/video/live_frame', methods=['GET'])
def get_live_frame():
    worker = get_video_worker(create_if_needed=False)
    if worker:
        jpg_bytes = worker.get_live_frame()
        if jpg_bytes:
            return Response(jpg_bytes, mimetype='image/jpeg')
    # 1x1 transparent JPEG fallback
    blank_jpg = b'\xff\xd8\xff\xe0\x00\x10JFIF\x00\x01\x01\x01\x00H\x00H\x00\x00\xff\xdb\x00C\x00\x08\x06\x06\x07\x06\x05\x08\x07\x07\x07\t\t\x08\n\x0c\x14\r\x0c\x0b\x0b\x0c\x19\x12\x13\x0f\x14\x1d\x1a\x1f\x1e\x1d\x1a\x1c\x1c $.\' \",#\x1c\x1c(7),01444\x1f\'9=82<.342\xff\xc0\x00\x0b\x08\x00\x01\x00\x01\x01\x01\x11\x00\xff\xc4\x00\x1f\x00\x00\x01\x05\x01\x01\x01\x01\x01\x01\x00\x00\x00\x00\x00\x00\x00\x00\x01\x02\x03\x04\x05\x06\x07\x08\t\n\x0b\xff\xda\x00\x08\x01\x01\x00\x00?\x00\xbf\x00\xff\xd9'
    return Response(blank_jpg, mimetype='image/jpeg')

@app.route('/api/video/stream_output', methods=['GET'])
def stream_output_video():
    worker = get_video_worker(create_if_needed=False)
    if worker:
        st = worker.get_status()
        path = st.get("output_video_path")
        if path and os.path.isfile(path):
            return send_file(path, mimetype="video/mp4", as_attachment=False)
    return jsonify({"error": "No output video available"}), 404

@app.route('/api/video/download', methods=['GET'])
def download_output_video():
    worker = get_video_worker(create_if_needed=False)
    if worker:
        st = worker.get_status()
        path = st.get("output_video_path")
        if path and os.path.isfile(path):
            fname = os.path.basename(path)
            return send_file(path, mimetype="video/mp4", as_attachment=True, download_name=fname)
    return jsonify({"error": "No output video available"}), 404

# ── Settings Management API ───────────────────────────────────────────────────
@app.route('/api/settings', methods=['GET'])
def get_settings():
    return jsonify(get_current_settings())

@app.route('/api/settings', methods=['POST'])
def save_settings():
    data = request.get_json(silent=True) or {}
    success = update_settings(data)
    if success:
        monitoring_manager.add_log("Configuration Saved", "ok", "Updated settings directly in config/settings.py")
    return jsonify({"success": success})

@app.route('/api/settings/restore_defaults', methods=['POST'])
def restore_defaults():
    success = restore_default_settings()
    if success:
        monitoring_manager.add_log("Configuration Restored", "ok", "Restored baseline default settings: Pure Images Only, Video Recording disabled.")
    return jsonify({"success": success, "settings": get_current_settings()})

# ── Optional Explicit Shutdown Endpoint ──────────────────────────────────────
@app.route('/api/shutdown', methods=['POST'])
def shutdown():
    logger.info("Shutdown signal received via API.")
    def do_exit():
        time.sleep(0.5)
        os._exit(0)
    threading.Thread(target=do_exit, daemon=True).start()
    return jsonify({"success": True, "message": "Server shutting down"})

# ── Port & Server Status Checks ──────────────────────────────────────────────
def is_port_in_use(port: int = 5055) -> bool:
    """Checks if port is in use safely via bind without making risky outbound connections."""
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
        try:
            s.bind(('127.0.0.1', port))
            return False
        except OSError:
            return True

def is_falcon_server_responding(port: int = 5055, timeout: float = 1.0) -> bool:
    """Checks if the port is actively serving Falcon Control Center API."""
    import urllib.request
    try:
        req = urllib.request.Request(f"http://127.0.0.1:{port}/api/status")
        with urllib.request.urlopen(req, timeout=timeout) as response:
            return response.status == 200
    except Exception:
        return False

def free_port(port: int = 5055):
    """Terminates any zombie/hung processes blocking the Falcon port."""
    try:
        out = subprocess.check_output(f'netstat -ano | findstr :{port}', shell=True, text=True, errors='ignore')
        pids = set()
        for line in out.strip().splitlines():
            parts = line.split()
            if len(parts) >= 5 and "LISTENING" in parts:
                pids.add(parts[-1])
        current_pid = str(os.getpid())
        for pid in pids:
            if pid != current_pid and pid != "0":
                logger.warning(f"Freeing port {port} by terminating dead process PID {pid}...")
                subprocess.run(f"taskkill /F /PID {pid}", shell=True, capture_output=True)
        time.sleep(0.5)
    except Exception as e:
        logger.debug(f"Could not free port {port}: {e}")

# ── Server Availability Verification ─────────────────────────────────────────
def wait_for_server(port: int, timeout: float = 15.0) -> bool:
    """Waits until the local server is actively bound and listening."""
    start = time.time()
    while time.time() - start < timeout:
        with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
            try:
                s.bind(('127.0.0.1', port))
                # Port is still free, server hasn't bound yet
            except OSError:
                # Port is occupied, server has successfully bound!
                return True
        time.sleep(0.15)
    return False

# ── Standalone Desktop Software Window Launcher ──────────────────────────────
def launch_desktop_window(port: int = 5055):
    """
    Spawns the app in a dedicated standalone desktop software window
    without any browser address bar, URL, or tabs.
    Uses the system browser app mode directly for zero profile collisions.
    """
    app_url = f"http://127.0.0.1:{port}"

    browser_candidates = [
        r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
        r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
        r"C:\Program Files\Google\Chrome\Application\chrome.exe",
        r"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe"
    ]

    chosen_browser = None
    for cand in browser_candidates:
        if os.path.isfile(cand):
            chosen_browser = cand
            break

    if chosen_browser:
        logger.info(f"Launching standalone software window via: {chosen_browser}")
        cmd = [
            chosen_browser,
            f"--app={app_url}",
            "--window-size=1420,890",
            "--no-first-run",
            "--no-default-browser-check"
        ]
        try:
            subprocess.Popen(cmd)
            logger.info("Software window launched successfully.")
            return
        except Exception as e:
            logger.error(f"Failed to launch standalone window via {chosen_browser}: {e}")

    logger.info("Falling back to default system browser.")
    import webbrowser
    webbrowser.open(app_url)

# ── Main Entrypoint ──────────────────────────────────────────────────────────
def main():
    port = 5055

    # Check if port 5055 is already occupied
    if is_port_in_use(port):
        if is_falcon_server_responding(port):
            logger.info(f"Falcon Control Center server is already running and healthy on port {port}.")
            logger.info("Opening standalone software window...")
            launch_desktop_window(port)
            return
        else:
            logger.warning(f"Port {port} is occupied by an unresponsive process. Reclaiming port...")
            free_port(port)

    logger.info("=================================================================")
    logger.info("   BINJARRA FALCON AI - CONTROL CENTER SOFTWARE LAUNCHER        ")
    logger.info("=================================================================")
    logger.info(f"Control Center Server starting on port {port}...")

    # Wait until server is fully initialized and listening before opening window
    def verified_launch():
        if wait_for_server(port, timeout=15.0):
            time.sleep(0.2)
            launch_desktop_window(port)
        else:
            logger.error(f"Server did not respond on port {port} within timeout.")

    threading.Thread(target=verified_launch, daemon=True).start()

    # Run Flask server directly (blocking, persistent, rock-solid)
    app.run(host="127.0.0.1", port=port, debug=False, use_reloader=False)

if __name__ == "__main__":
    main()

