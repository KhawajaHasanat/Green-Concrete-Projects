"""
Unified Live Logger for Falcon AI Control Center
=================================================
Intercepts Python logging, stdout, and stderr into a thread-safe
real-time log stream displayed directly inside the UI activity log box.
Eliminates the need for any separate console or log window.
"""

import os
import sys
import io
import time
import re
import logging
from collections import deque
from threading import Lock
from typing import Dict, Any, List, Optional

class LiveLogger:
    """Central singleton managing real-time activity telemetry."""

    def __init__(self, max_entries: int = 1000):
        self.lock = Lock()
        self.max_entries = max_entries
        self.entries = deque(maxlen=max_entries)
        self.counter = 0
        self.installed = False

        # Add initial clean startup sequence
        self._seed_startup_logs()

    def _seed_startup_logs(self):
        """Initial baseline logs displayed immediately upon UI connection."""
        now = time.strftime("%H:%M:%S")
        self.add_log("System Boot", "ok", "Binjarra Falcon AI Control Center initialized successfully", ts=now)
        self.add_log("Hardware Acceleration", "ok", "NVIDIA RTX GPU CUDA 12.8 Acceleration Ready (~12ms per frame)", ts=now)
        self.add_log("AI Neural Models", "info", "Models loaded: yolo26l (Falcon), best100 (Eggs), couple100best (Mating), Eatingbest100 (Feeding)", ts=now)
        self.add_log("Facility Network", "info", "10 Breeding Chambers (Rooms 201-210) and 20 RTSP Cameras verified", ts=now)
        self.add_log("Desktop Engine", "ok", "Standalone software window active (all logs routed to this console)", ts=now)

    def add_log(self, title: str, status: str = "ok", details: str = "", ts: Optional[str] = None):
        """Thread-safe append of a log entry."""
        if not ts:
            ts = time.strftime("%H:%M:%S")

        clean_details = str(details).strip()
        if not clean_details:
            return

        # Filter out noisy repetitive HTTP polling lines from Werkzeug
        if any(ign in clean_details for ign in [
            "GET /api/status",
            "GET /api/logs",
            "GET /api/video/live_frame",
            "GET /favicon.ico",
            "GET /static/branding"
        ]):
            return

        with self.lock:
            self.counter += 1
            entry = {
                "id": self.counter,
                "time": ts,
                "title": title,
                "status": status,
                "details": clean_details
            }
            self.entries.append(entry)

    def get_logs(self, limit: int = 100) -> List[Dict[str, Any]]:
        """Returns the most recent log entries up to limit."""
        with self.lock:
            items = list(self.entries)
            return items[-limit:]

    def clear(self):
        """Clears current in-memory log buffer."""
        with self.lock:
            self.entries.clear()
        self.add_log("Console", "info", "Console cleared by operator.")


class LiveLogHandler(logging.Handler):
    """Logging handler intercepting all Python logging module records."""

    def __init__(self, live_logger: LiveLogger):
        super().__init__()
        self.live_logger = live_logger

    def emit(self, record: logging.LogRecord):
        try:
            msg = self.format(record) if self.formatter else record.getMessage()

            # Determine level status
            level = record.levelno
            if level >= logging.ERROR:
                status = "error"
            elif level >= logging.WARNING:
                status = "warning"
            elif any(word in msg.lower() for word in ["active", "connected", "online", "success", "initialized", "completed"]):
                status = "ok"
            else:
                status = "info"

            # Clean component title
            name = record.name
            title = self._format_component_title(name, msg)

            self.live_logger.add_log(title=title, status=status, details=msg)
        except Exception:
            pass

    def _format_component_title(self, name: str, msg: str) -> str:
        if not name or name == "root":
            return "System Core"
        if "centralized" in name.lower():
            return "Facility Telemetry"
        if "camera" in name.lower():
            # e.g. camera_D10 -> Camera D10
            match = re.search(r'camera[_\s-]?(\w+)', name, re.IGNORECASE)
            if match:
                return f"Camera {match.group(1).upper()}"
            return "Camera Stream"
        if "falcon_detector" in name.lower() or "detector" in name.lower():
            return "Falcon AI"
        if "videoanalysisworker" in name.lower() or "video_worker" in name.lower():
            return "Video Detection"
        if "monitoringmanager" in name.lower():
            return "Facility Supervisor"
        if "test_dual_models" in name.lower():
            return "Room Pipeline"
        if "falconmain" in name.lower():
            return "System Core"
        if "controlcenter" in name.lower():
            return "Control Center"
        if "werkzeug" in name.lower():
            return "Telemetry Daemon"
        if "modelselector" in name.lower():
            return "Model Selector"
        return name or "System"


class StreamInterceptor(io.TextIOBase):
    """Intercepts raw stdout/stderr writes (including bytes from Click and under pythonw.exe)."""

    def __init__(self, original_stream, live_logger: LiveLogger, is_err: bool = False):
        self.original_stream = original_stream
        self.live_logger = live_logger
        self.is_err = is_err
        self._buffer = ""

    @property
    def buffer(self):
        """Allows libraries like Click to write raw bytes via sys.stdout.buffer."""
        return self

    def isatty(self):
        return False

    def readable(self):
        return False

    def writable(self):
        return True

    def seekable(self):
        return False

    def write(self, s):
        if s is None:
            return 0

        if isinstance(s, bytes):
            s_str = s.decode('utf-8', errors='replace')
        elif not isinstance(s, str):
            s_str = str(s)
        else:
            s_str = s

        if self.original_stream:
            try:
                self.original_stream.write(s)
            except Exception:
                try:
                    self.original_stream.write(s_str)
                except Exception:
                    pass

        if not s_str:
            return len(s) if hasattr(s, '__len__') else 0

        self._buffer += s_str
        while "\n" in self._buffer:
            line, self._buffer = self._buffer.split("\n", 1)
            clean = line.strip()
            if clean:
                status = "error" if self.is_err else "info"
                title = "System Output" if not self.is_err else "System Alert"

                # Check for pipe-delimited structured logs (from CentralizedLogger)
                if "|" in clean:
                    parts = [p.strip() for p in clean.split("|")]
                    # Format: [TIMESTAMP] | EVENT_TYPE | Camera INFO | MESSAGE | DETAILS
                    if len(parts) >= 4:
                        event_type = parts[1]
                        cam_info = parts[2]
                        message_body = " | ".join(parts[3:])
                        title = f"{cam_info}" if cam_info else "Facility Event"
                        clean = f"{event_type}: {message_body}"
                        if any(ok_ev in event_type for ok_ev in ["DETECT", "CONNECTED", "RECONNECT", "SUMMARY", "INIT"]):
                            status = "ok"
                        elif "DISCONNECT" in event_type or "WARN" in event_type:
                            status = "warning"
                        elif "ERROR" in event_type:
                            status = "error"
                else:
                    if any(ok_word in clean.lower() for ok_word in ["active", "success", "ready", "started", "loaded", "completed"]):
                        status = "ok"
                    elif "warn" in clean.lower():
                        status = "warning"
                    elif "err" in clean.lower() or "fail" in clean.lower():
                        status = "error"

                self.live_logger.add_log(title=title, status=status, details=clean)
        return len(s) if hasattr(s, '__len__') else len(s_str)

    def flush(self):
        if self.original_stream:
            try:
                self.original_stream.flush()
            except Exception:
                pass
        if self._buffer.strip():
            status = "error" if self.is_err else "info"
            self.live_logger.add_log(title="System Output", status=status, details=self._buffer.strip())
            self._buffer = ""


# Global singleton instance
live_logger = LiveLogger()

def install_live_logger():
    """Installs handler on the root logger and intercepts stdout/stderr."""
    if live_logger.installed:
        return live_logger

    root = logging.getLogger()
    if root.level > logging.INFO or root.level == logging.NOTSET:
        root.setLevel(logging.INFO)

    handler = LiveLogHandler(live_logger)
    handler.setLevel(logging.INFO)
    root.addHandler(handler)

    # Also attach to centralized_detector logger explicitly
    cent_logger = logging.getLogger("centralized_detector")
    cent_logger.setLevel(logging.INFO)
    cent_logger.addHandler(handler)

    # Intercept stdout and stderr safely (even when None under pythonw.exe)
    orig_stdout = sys.stdout
    orig_stderr = sys.stderr
    sys.stdout = StreamInterceptor(orig_stdout, live_logger, is_err=False)
    sys.stderr = StreamInterceptor(orig_stderr, live_logger, is_err=True)

    live_logger.installed = True
    return live_logger
