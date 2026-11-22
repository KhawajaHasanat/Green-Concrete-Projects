"""
Facility Monitoring Supervisor for Falcon AI Control Center
============================================================
Controls multi-room and single-room RTSP streaming threads,
monitors thread health, counts telemetry events, and aggregates logs.
"""

import os
import re
import sys
import time
import subprocess
import threading
from pathlib import Path
from typing import Dict, Any, List, Optional
import logging

PROJECT_ROOT = Path(__file__).resolve().parent.parent
if str(PROJECT_ROOT) not in sys.path:
    sys.path.insert(0, str(PROJECT_ROOT))

from config import settings
from modules.room_mapping import ROOM_TO_CAMERAS
from modules.folder_structure_manager import initialize_folder_structure
from modules.live_logger import live_logger

logger = logging.getLogger("MonitoringManager")

_LOG_LINE_RE = re.compile(
    r"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2},\d+ - (?P<name>.+?) - (?P<level>[A-Z]+) - (?P<msg>.*)$"
)
_CREATE_NO_WINDOW = 0x08000000  # Windows: never flash a console window for the worker


class MonitoringManager:
    """Manages facility camera monitoring (in an isolated worker process) and telemetry counters."""

    def __init__(self):
        self._lock = threading.Lock()
        self.is_monitoring: bool = False
        self.active_rooms: List[int] = []
        self.start_timestamp: Optional[float] = None
        self._proc: Optional[subprocess.Popen] = None
        self._worker_alive: int = 0
        self._worker_total: int = 0
        self.cached_counts: Dict[str, int] = {
            "together": 0, "eggs": 0, "mating": 0, "moving": 0, "eating": 0
        }
        self.last_count_time: float = 0.0
        self._counting: bool = False
        self._log_handler = None  # lazily built LiveLogHandler used only for title formatting

    def add_log(self, title: str, status: str = "ok", details: str = ""):
        """Appends a timestamped log to live logger."""
        live_logger.add_log(title=title, status=status, details=details)

    def get_status(self) -> Dict[str, Any]:
        """Returns live monitoring status and camera thread stats (never blocks on disk scans)."""
        now = time.time()
        if (now - self.last_count_time > 5.0 or self.last_count_time == 0.0) and not self._counting:
            # Refresh counts in the background so slow folder scans can never stall the UI or Stop.
            self._counting = True
            self.last_count_time = now
            threading.Thread(target=self._refresh_counts, daemon=True).start()

        with self._lock:
            proc_alive = self._proc is not None and self._proc.poll() is None
            return {
                "is_monitoring": self.is_monitoring and proc_alive,
                "active_rooms": list(self.active_rooms),
                "alive_cameras": self._worker_alive if proc_alive else 0,
                "total_cameras": self._worker_total if proc_alive else 0,
                "start_time": self.start_time_str,
                "counts": self.cached_counts.copy()
            }

    def _refresh_counts(self):
        try:
            counts = self._count_detection_files()
            with self._lock:
                self.cached_counts = counts
        finally:
            self._counting = False

    @property
    def start_time_str(self) -> str:
        if self.start_timestamp:
            return time.strftime("%Y-%m-%d %H:%M:%S", time.localtime(self.start_timestamp))
        return "Not Started"

    def _count_detection_files(self) -> Dict[str, int]:
        """Scans test_output directory to count real saved detection events."""
        counts = {"together": 0, "eggs": 0, "mating": 0, "moving": 0, "eating": 0}
        base = Path(settings.OUTPUT_DIR)
        if not base.exists():
            return counts

        try:
            for p in base.rglob('*'):
                if p.is_file() and p.suffix.lower() in ['.jpg', '.jpeg', '.png', '.mp4']:
                    parent_name = p.parent.name.lower()
                    if 'together' in parent_name:
                        counts['together'] += 1
                    elif 'egg' in parent_name:
                        counts['eggs'] += 1
                    elif 'mating' in parent_name:
                        counts['mating'] += 1
                    elif 'moving' in parent_name:
                        counts['moving'] += 1
                    elif 'eating' in parent_name:
                        counts['eating'] += 1
        except Exception as e:
            logger.error(f"Error counting detection files: {e}")

        return counts

    # ── Worker process log forwarding ─────────────────────────────────────────
    def _forward_worker_line(self, line: str):
        """Routes one line of worker output into the UI live log (and the status heartbeat)."""
        line = line.rstrip("\r\n")
        if not line.strip():
            return

        if line.startswith("@@STATUS "):
            try:
                _, alive, total = line.split()
                with self._lock:
                    self._worker_alive, self._worker_total = int(alive), int(total)
            except ValueError:
                pass
            return

        m = _LOG_LINE_RE.match(line)
        if m:
            level = m.group("level")
            msg = m.group("msg")
            if self._log_handler is None:
                from modules.live_logger import LiveLogHandler
                self._log_handler = LiveLogHandler(live_logger)
            title = self._log_handler._format_component_title(m.group("name"), msg)
            if level in ("ERROR", "CRITICAL"):
                status = "error"
            elif level == "WARNING":
                status = "warning"
            elif any(w in msg.lower() for w in ("active", "connected", "online", "success", "initialized", "completed")):
                status = "ok"
            else:
                status = "info"
            live_logger.add_log(title, status, msg)
            return

        # Structured pipe-delimited facility events and anything else: reuse the stdout parser
        from modules.live_logger import StreamInterceptor
        StreamInterceptor(None, live_logger).write(line + "\n")

    def _read_worker_output(self, proc: subprocess.Popen):
        """Reader thread: pumps worker stdout into the UI, then reports if the worker died on its own."""
        try:
            for raw in iter(proc.stdout.readline, b""):
                try:
                    self._forward_worker_line(raw.decode("utf-8", errors="replace"))
                except Exception:
                    pass
        except Exception:
            pass

        code = proc.poll()
        if code is None:
            try:
                code = proc.wait(timeout=2)
            except Exception:
                code = None

        with self._lock:
            unexpected = self._proc is proc and self.is_monitoring
            if unexpected:
                self.is_monitoring = False
                self.active_rooms = []
                self.start_timestamp = None
                self._proc = None
        if unexpected:
            self.add_log("Monitoring Stopped", "error", f"Monitoring worker exited unexpectedly (code {code}).")

    def start_monitoring(self, rooms: Optional[List[int]] = None) -> bool:
        """Starts camera monitoring via autoRoom01-40_simple.bat in a dedicated high-speed console window."""
        with self._lock:
            if self.is_monitoring and self._proc is not None and self._proc.poll() is None:
                return False

            if not rooms:
                rooms = list(settings.ACTIVE_ROOMS)

            bat_path = PROJECT_ROOT / "autoRoom01-40_simple.bat"
            if not bat_path.exists():
                bat_path = PROJECT_ROOT / "autoRoom201-210_simple.bat"
            cmd = ["cmd.exe", "/c", str(bat_path)]
            if rooms and len(rooms) == 1:
                cmd.extend(["--room", str(rooms[0])])

            try:
                proc = subprocess.Popen(
                    cmd,
                    cwd=str(PROJECT_ROOT),
                    creationflags=subprocess.CREATE_NEW_CONSOLE if os.name == "nt" else 0
                )
            except Exception as e:
                logger.error(f"Could not launch monitoring batch: {e}", exc_info=True)
                return False

            self._proc = proc
            self._worker_alive = len(rooms) * 2
            self._worker_total = len(rooms) * 2
            self.is_monitoring = True
            self.active_rooms = list(rooms)
            self.start_timestamp = time.time()

        # Watcher thread to update state when console is closed
        def _watch_proc(p):
            p.wait()
            with self._lock:
                if self._proc is p:
                    self.is_monitoring = False
                    self.active_rooms = []
                    self.start_timestamp = None
                    self._proc = None
                    self._worker_alive = 0
                    self._worker_total = 0

        threading.Thread(target=_watch_proc, args=(proc,), daemon=True).start()
        return True

    def stop_monitoring(self) -> bool:
        """
        Emergency stop - immediately terminates the cmd / python process tree.
        Same effect as pressing Ctrl+C in the console, but immediate.
        """
        with self._lock:
            proc = self._proc
            self._proc = None
            self.is_monitoring = False
            self.active_rooms = []
            self.start_timestamp = None
            self._worker_alive = 0
            self._worker_total = 0

        if proc is not None and proc.poll() is None:
            try:
                subprocess.run(
                    ["taskkill", "/F", "/T", "/PID", str(proc.pid)],
                    capture_output=True, timeout=5,
                    creationflags=_CREATE_NO_WINDOW if os.name == "nt" else 0
                )
            except Exception as e:
                logger.error(f"Error terminating monitoring process tree: {e}")
                try:
                    proc.kill()
                except Exception:
                    pass

        # Also cancel any running offline video analysis without blocking
        def _cancel_video_analysis():
            try:
                from modules.video_analysis_worker import video_worker
                video_worker.stop_analysis()
            except Exception:
                pass
        threading.Thread(target=_cancel_video_analysis, daemon=True).start()
        return True

    def get_recent_logs(self, limit: int = 60) -> List[Dict[str, Any]]:
        """Returns live in-memory logs directly from live_logger."""
        return live_logger.get_logs(limit=limit)

    def open_folder(self, folder_type: str) -> bool:
        """Opens native Windows Explorer for requested folder."""
        folder_clean = (folder_type or "").strip('\'" \t\r\n')
        folder_map = {
            "detections": str(settings.OUTPUT_DIR),
            "videos": str(settings.OUTPUT_DIR / "All Room Detection Videos"),
            "reports": str(PROJECT_ROOT / "summary") if (PROJECT_ROOT / "summary").exists() else str(settings.OUTPUT_DIR),
            "logs": str(settings.LOGS_DIR / "camera_logs")
        }
        if os.path.isabs(folder_clean) or os.path.isdir(folder_clean):
            target = folder_clean
        else:
            target = folder_map.get(folder_clean.lower(), str(settings.OUTPUT_DIR))

        try:
            os.makedirs(target, exist_ok=True)
            subprocess.Popen(["explorer", os.path.normpath(target)])
            return True
        except Exception as e:
            logger.error(f"Could not open {target}: {e}")
            return False

# Global singleton
monitoring_manager = MonitoringManager()
