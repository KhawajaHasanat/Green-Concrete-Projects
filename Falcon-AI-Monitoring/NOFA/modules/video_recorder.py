"""
Unified All-Room Video Recording Engine (Enterprise Standard)
=============================================================
Centralizes all video event recordings into a single master directory:
    test_output/All Room Detection Videos/<Category>/
Clips from all rooms are stored in their respective category folder:
    - Together/
    - Mating/
    - Eating/
    - Moving/
    - Eggs/
Filename matches the exact image naming pattern:
    {room_number}-{YYYYMMDDHHMMSS}-{Category}.mp4
Visual AI tracking boxes, IDs, labels, and telemetry are burned into every frame.
Writes video once directly to disk with zero duplicate storage waste.
"""

import os
import time
import queue
import threading
from collections import deque
from datetime import datetime
from pathlib import Path
from typing import Optional, Dict, Tuple, Any
import cv2
import logging

logger = logging.getLogger("VideoRecorder")

_CAT_MAP = {
    "Falcon Moving":     "Moving",
    "Moving":            "Moving",
    "Falcon FLYING":     "Moving",
    "Falcons Together":  "Together",
    "Together":          "Together",
    "Falcon":            "Falcon",
    "Eggs":              "Eggs",
    "Falcon Mating":     "Mating",
    "Mating":            "Mating",
    "Falcon Eating":     "Eating",
    "Eating":            "Eating",
}

class CircularFrameBuffer:
    """Thread-safe circular in-memory buffer holding pre-event frames."""
    def __init__(self, max_seconds: float = 5.0, fps: float = 20.0):
        self.max_len = max(1, int(max_seconds * fps))
        self.buffer = deque(maxlen=self.max_len)
        self.lock = threading.Lock()

    def append(self, frame, timestamp: float = None):
        if frame is None:
            return
        ts = timestamp if timestamp is not None else time.time()
        with self.lock:
            self.buffer.append((ts, frame.copy()))

    def get_all(self):
        with self.lock:
            return list(self.buffer)

    def clear(self):
        with self.lock:
            self.buffer.clear()


class EventVideoRecorder:
    """
    Unified All-Room Event Video Recorder.
    Writes all event clips directly to test_output/All Room Detection Videos/<Category>/
    with full visual AI annotations burned into the video.
    """
    def __init__(
        self,
        camera_id: str,
        room_name: str,
        all_rooms_video_dir: str = None,
        camera_output_dir: str = None,
        centralized_dir: str = None,
        output_base_dir: str = None,
        fps: float = 20.0,
        pre_event_seconds: int = 5,
        post_event_seconds: int = 10,
        debounce_seconds: int = 15,
        target_width: int = 1280,
        target_height: int = 720,
        limit_per_category: int = 100
    ):
        self.camera_id = camera_id
        self.room_name = room_name

        # Resolve single unified video directory
        # Priority: explicit all_rooms_video_dir -> settings.ALL_ROOM_VIDEOS_FOLDER -> test_output/All Room Detection Videos
        if all_rooms_video_dir:
            self.all_rooms_video_dir = Path(all_rooms_video_dir)
        else:
            try:
                from config import settings
                base_dir = getattr(settings, 'ALL_ROOM_VIDEOS_FOLDER', None) or getattr(settings, 'OUTPUT_DIR', Path('test_output')) / "All Room Detection Videos"
                self.all_rooms_video_dir = Path(base_dir)
            except Exception:
                self.all_rooms_video_dir = Path("test_output/All Room Detection Videos")

        self.all_rooms_video_dir.mkdir(parents=True, exist_ok=True)

        self.fps = fps if fps > 0 else 20.0
        self.pre_event_seconds = pre_event_seconds
        self.post_event_seconds = post_event_seconds
        self.debounce_seconds = debounce_seconds
        self.target_width = target_width
        self.target_height = target_height
        self.limit_per_category = limit_per_category

        # Extract numerical room string (e.g. "Room_201" -> "201")
        self.room_number = "000"
        if self.room_name:
            for part in self.room_name.replace('_', ' ').split():
                if part.isdigit():
                    self.room_number = part
                    break

        # Rolling pre-event frame queue
        self.pre_buffer = CircularFrameBuffer(max_seconds=pre_event_seconds, fps=self.fps)

        # Asynchronous frame write queue & worker thread
        self.write_queue = queue.Queue(maxsize=300)
        self.active_writer = None
        self.current_event = None
        self.current_file_path: Optional[Path] = None
        self.last_event_time = 0.0
        self.post_event_deadline = 0.0
        self.is_recording = False

        self._stop_event = threading.Event()
        self.worker_thread = threading.Thread(
            target=self._writer_worker,
            name=f"RecWorker-{camera_id}",
            daemon=True
        )
        self.worker_thread.start()

    def update_frame(self, annotated_frame):
        """
        Pushes the current live annotated frame (with boxes, IDs, labels)
        into the pre-event buffer and active recording queue.
        """
        if annotated_frame is None:
            return

        now = time.time()
        # 1. Update rolling pre-event buffer
        self.pre_buffer.append(annotated_frame, now)

        # 2. If actively recording, route frame to writer queue
        if self.is_recording:
            if now > self.post_event_deadline:
                self._stop_recording_signal()
            else:
                try:
                    self.write_queue.put_nowait((annotated_frame.copy(), False))
                except queue.Full:
                    logger.warning(f"[{self.camera_id}] Video write queue full; dropped frame.")

    def trigger_event(self, event_name: str, frame_w: int = 1280, frame_h: int = 720):
        """
        Signals that a detection event occurred.
        Saves video into: test_output/All Room Detection Videos/<Category>/
        Filename format: {room_number}-{YYYYMMDDHHMMSS}-{Category}.mp4
        """
        now = time.time()
        self.last_event_time = now
        self.post_event_deadline = now + self.post_event_seconds

        if self.is_recording:
            # Continue recording the current clip
            return

        # Start new recording clip
        self.current_event = event_name
        self.is_recording = True

        # Generate exact image-matching filename format:
        # {room_number}-{YYYYMMDDHHMMSS}-{Category}.mp4
        category_clean = _CAT_MAP.get(event_name, event_name.replace(" ", ""))
        datetime_str = datetime.now().strftime("%Y%m%d%H%M%S")
        filename = f"{self.room_number}-{datetime_str}-{category_clean}.mp4"

        # Unified Destination: All Room Detection Videos/<Category>/
        target_category_dir = self.all_rooms_video_dir / category_clean
        target_category_dir.mkdir(parents=True, exist_ok=True)
        self.current_file_path = target_category_dir / filename

        # Enforce FIFO circular limit per category folder (100 clips max)
        self._enforce_limit(target_category_dir, self.limit_per_category)

        logger.info(f"[{self.camera_id}] Recording event video: {filename} in {target_category_dir}")

        # Flush pre-event buffer into the queue first
        pre_frames = self.pre_buffer.get_all()
        for _, f in pre_frames:
            try:
                self.write_queue.put_nowait((f, False))
            except queue.Full:
                break

    def _stop_recording_signal(self):
        """Signals background worker that the current clip has ended."""
        if self.is_recording:
            self.is_recording = False
            self.write_queue.put((None, True))  # Sentinel indicating clip end
            logger.info(f"[{self.camera_id}] Finalized event video clip: {self.current_file_path}")

    def _writer_worker(self):
        """Background worker consuming frames and writing compressed MP4."""
        writer = None
        fourcc = cv2.VideoWriter_fourcc(*'mp4v')

        while not self._stop_event.is_set():
            try:
                item = self.write_queue.get(timeout=0.5)
                frame, is_end_of_clip = item

                if is_end_of_clip:
                    if writer is not None:
                        writer.release()
                        writer = None
                    self.write_queue.task_done()
                    continue

                if frame is not None:
                    # Normalize to target resolution
                    h, w = frame.shape[:2]
                    if w != self.target_width or h != self.target_height:
                        frame = cv2.resize(frame, (self.target_width, self.target_height))

                    if writer is None and self.current_file_path is not None:
                        writer = cv2.VideoWriter(
                            str(self.current_file_path),
                            fourcc,
                            self.fps,
                            (self.target_width, self.target_height)
                        )

                    if writer is not None and writer.isOpened():
                        writer.write(frame)

                self.write_queue.task_done()
            except queue.Empty:
                pass
            except Exception as e:
                logger.error(f"Error in video writer worker: {e}")

        if writer is not None:
            writer.release()

    def _enforce_limit(self, directory: Path, limit: int):
        """Enforces FIFO circular limit in category folder."""
        try:
            files = sorted(directory.glob("*.mp4"), key=os.path.getmtime)
            if len(files) >= limit:
                for f in files[:len(files) - limit + 1]:
                    try:
                        f.unlink()
                    except Exception:
                        pass
        except Exception:
            pass

    def close(self):
        """Closes all recording resources gracefully."""
        self._stop_recording_signal()
        self._stop_event.set()
        if self.worker_thread.is_alive():
            self.worker_thread.join(timeout=2.0)
