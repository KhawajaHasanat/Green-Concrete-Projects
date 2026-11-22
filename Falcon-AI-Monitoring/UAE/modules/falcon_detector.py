import cv2
import numpy as np
import os
import atexit
import signal
import threading
from datetime import datetime
from pathlib import Path
import logging
from ultralytics import YOLO
import time
import shutil
import io
from PIL import Image
from modules.room_mapping import get_room_info_from_rtsp
from modules.falcon_detector_extension import process_mating_eating
from modules.camera_logger import CameraLogger
from modules.centralized_logger import CentralizedLogger
from modules.gpu_utils import (
    GPUManager,
    get_device,
    log_device_info,
    optimize_model_for_gpu,
    get_shared_yolo_model,
    GPU_INFERENCE_LOCK,
)
from modules import ui_overlay
from modules import dashboard_overlay
from modules import dashboard_overlay_v2
from modules.static_detection_tracker import StaticDetectionTracker
from modules.file_report_manager import (
    FileReportManager,
    TrackerData,
    BirdBehavior,
    DetectionEvent as ReportDetectionEvent,
)

# Configure logging
logger = logging.getLogger(__name__)

# ── Resolve logo path relative to this file so it works from any CWD ─────────
# Primary:  <project_root>/data/branding/Binjarra-Falcon-Logo.png
# Fallback: <project_root>/Binjarra-Falcon-Logo.png
_LOGO_CANDIDATES = [
    Path(__file__).resolve().parent.parent / "data" / "branding" / "Binjarra-Falcon-Logo.png",
    Path(__file__).resolve().parent.parent / "Binjarra-Falcon-Logo.png",
    Path(__file__).resolve().parent.parent.parent / "Binjarra-Falcon-Logo.png",
]
_LOGO_PATH = str(_LOGO_CANDIDATES[0])
for _cand in _LOGO_CANDIDATES:
    if _cand.is_file():
        _LOGO_PATH = str(_cand)
        break
else:
    logger.warning(f"[LOGO] File not found in {[str(c) for c in _LOGO_CANDIDATES]}. "
                   "Logo will be skipped until the file is placed at one of those locations.")


# Global registry of active video writers for cleanup
active_video_writers = []

# Global Emergency Stop Mechanism
EMERGENCY_STOP_EVENT = threading.Event()
active_video_captures = []
active_captures_lock = threading.Lock()

def register_video_capture(cap):
    with active_captures_lock:
        if cap not in active_video_captures:
            active_video_captures.append(cap)

def unregister_video_capture(cap):
    with active_captures_lock:
        if cap in active_video_captures:
            active_video_captures.remove(cap)

def emergency_stop_all():
    """Immediately signals all detector loops to stop and releases all active captures."""
    logger.warning("[EMERGENCY STOP] Signaling all FalconDetector threads to terminate immediately!")
    EMERGENCY_STOP_EVENT.set()
    with active_captures_lock:
        for cap in list(active_video_captures):
            try:
                if cap is not None and cap.isOpened():
                    cap.release()
            except Exception as e:
                logger.debug(f"Error releasing capture during emergency stop: {e}")
        active_video_captures.clear()
    cleanup_video_writers()
    try:
        cv2.destroyAllWindows()
    except Exception:
        pass

def reset_emergency_stop():
    """Resets the emergency stop event so new detection runs can start."""
    EMERGENCY_STOP_EVENT.clear()

# Default video compression settings
VIDEO_COMPRESSION_ENABLED = True  # Enable/disable video compression
VIDEO_COMPRESSION_WIDTH = 640     # Width for compressed video files
VIDEO_COMPRESSION_HEIGHT = 480    # Height for compressed video files

# Function to clean up video writers on exit
def cleanup_video_writers():
    """Ensure all active video writers are properly closed"""
    logger.info("Cleaning up video writers...")
    for writer, path in active_video_writers.copy():
        try:
            if writer is not None:
                writer.release()
                # Ensure the video file is properly finalized
                time.sleep(1)  # Give the OS time to finish writing
                logger.info(f"Released video writer for: {path}")
            active_video_writers.remove((writer, path))
        except Exception as e:
            logger.error(f"Error releasing video writer: {e}")

# Register cleanup function
atexit.register(cleanup_video_writers)

# Handle termination signals
def signal_handler(sig, frame):
    """Handle termination signals"""
    # Avoid using logger here to prevent reentrant calls
    print(f"\nReceived termination signal, cleaning up resources...")
    cleanup_video_writers()
    # Force exit after cleanup
    os._exit(0)

# Register signal handlers only if not explicitly disabled
# This allows the module to be used in threads where signal handlers don't work
DISABLE_SIGNAL_HANDLERS = globals().get('DISABLE_SIGNAL_HANDLERS', False)

if not DISABLE_SIGNAL_HANDLERS:
    try:
        signal.signal(signal.SIGINT, signal_handler)
        signal.signal(signal.SIGTERM, signal_handler)
    except ValueError as e:
        # This will happen if we're not in the main thread
        logger.warning(f"Could not register signal handlers: {e}")
        logger.warning("Signal handling disabled - running in a thread")
    except Exception as e:
        logger.warning(f"Unexpected error registering signal handlers: {e}")
        logger.warning("Signal handling disabled due to error")

class FalconDetector:
    """
    Class to detect falcons and eggs in video frames using YOLOv8
    """
    @classmethod
    def emergency_stop_all(cls):
        emergency_stop_all()

    @classmethod
    def reset_emergency_stop(cls):
        reset_emergency_stop()

    # Falcon-related class IDs for falcon model (yolo26l.pt - standard COCO 80-class model)
    # Class 14 = 'bird' is the ONLY correct class for falcons in this model.
    FALCON_CLASS_IDS = [14]           # 14 = 'bird' (the correct class for falcons)
    EGG_ORANGE_CLASS_IDS = [46, 47]   # 46='banana', 47='apple' as orange-like fallback (or keep empty)
    
    # Class IDs for egg detection model (best100.pt)
    EGG_MODEL_CLASS_IDS = [0]  # Egg class in the dedicated egg model
    
    # Class IDs for mating detection model (couple100best.pt)
    MATING_MODEL_CLASS_IDS = [0]  # Mating class in the dedicated mating model
    
    # Class IDs for eating detection model (Eatingbest100.pt)
    EATING_MODEL_CLASS_IDS = [0]  # Eating class in the dedicated eating model

    # Detection colors (BGR format)
    FALCON_COLOR_SEPARATE = (0, 255, 0)     # Green
    FALCON_COLOR_TOGETHER = (0, 255, 0)     # Green
    FALCON_COLOR_MOVING = (0, 255, 0)       # Green
    FALCON_COLOR_FLYING = (0, 255, 0)       # Green
    EGGS_COLOR = (0, 255, 0)                # Green
    MATING_COLOR = (0, 255, 0)              # Green
    EATING_COLOR = (0, 255, 0)              # Green

    # Detection thresholds
    FALCONS_TOGETHER_DISTANCE = 250  # Pixels (for "together" detection)
    MOTION_THRESHOLD = 50            # Pixels (for movement detection)

    # Position tracking parameters
    POSITION_HISTORY_SIZE = 5        # Number of past positions to track for each falcon
    
    # Flying detection thresholds
    FLYING_VELOCITY_THRESHOLD = 30.0 # Minimum velocity to consider as flying (pixels/frame)
    FLYING_CONSECUTIVE_FRAMES = 3    # Number of consecutive frames with high velocity required
    FLYING_DISPLACEMENT_MIN = 60     # Minimum total displacement required (pixels)
    
    DETECT_FALCON_STANDALONE = False # Single/Dual falcons (not moving, not paired) - Turned OFF
    DETECT_FALCON_MOVING = False     # Moving falcons
    DETECT_FALCONS_TOGETHER = True   # Falcons together (paired)
    DETECT_EGGS = False              # Eggs detection (Turned OFF)
    DETECT_MATING = True             # Mating detection
    DETECT_EATING = False            # Eating detection
    
    # Maximum number of images to keep per category (circular buffer)
    MAX_IMAGES_PER_CATEGORY = 15
    
    # Interval for saving images (in frames)
    IMAGE_SAVE_INTERVAL = 5
    
    def __init__(self, falcon_model_path='models/yolo26l.pt', egg_model_path=None, mating_model_path=None, eating_model_path=None, output_dir='output', rtsp_url=None, use_category_folders=False, centralized_detections_dir=None, file_report_manager=None):
        """
        Initialize the falcon detector with multiple models (using the shared GPU model pool)
        """
        self.output_dir = Path(output_dir)

        def _resolve_model_path(mpath):
            if not mpath:
                return None
            p = Path(mpath)
            if p.is_file():
                return str(p)
            _models_dir = Path(__file__).resolve().parent.parent / "models"
            candidate = _models_dir / p.name
            if candidate.is_file():
                return str(candidate)
            return str(p)

        # Prefer yolo26l.pt if default yolo26n.pt was passed and yolo26l.pt exists
        if falcon_model_path in ('yolo26n.pt', 'models/yolo26n.pt'):
            _l = Path(__file__).resolve().parent.parent / "models" / "yolo26l.pt"
            if _l.is_file() or os.path.exists('yolo26l.pt'):
                falcon_model_path = str(_l) if _l.is_file() else 'yolo26l.pt'

        self.falcon_model_path = _resolve_model_path(falcon_model_path)
        self.egg_model_path = _resolve_model_path(egg_model_path)
        self.mating_model_path = _resolve_model_path(mating_model_path)
        self.eating_model_path = _resolve_model_path(eating_model_path)
        falcon_model_path = self.falcon_model_path
        egg_model_path = self.egg_model_path
        mating_model_path = self.mating_model_path
        eating_model_path = self.eating_model_path
        self.rtsp_url = rtsp_url
        self.use_category_folders = use_category_folders
        self._explicit_centralized_dir = Path(centralized_detections_dir) if centralized_detections_dir else None
        self.centralized_detections_dir = self._explicit_centralized_dir  # May be updated in _create_output_dirs()
        
        # Get room information if RTSP URL is provided
        if rtsp_url:
            self.device_id, self.room_name = get_room_info_from_rtsp(rtsp_url)
            logger.info(f"Camera identified as {self.device_id} in {self.room_name}")
        else:
            self.device_id, self.room_name = None, "Unknown Location"
            
        # Initialize camera logger
        camera_id = self.device_id if self.device_id else "unknown"
        # Extract room number for camera ID if available
        if self.room_name and "Room" in self.room_name:
            for part in self.room_name.split():
                if part.isdigit():
                    camera_id = part
                    break
        self.camera_logger = CameraLogger(camera_id, base_dir=output_dir)
        
        # Initialize centralized logger for all room detections
        base_output_dir = Path(output_dir)
        while base_output_dir.name.startswith("Room_") or base_output_dir.name.startswith("D"):
            base_output_dir = base_output_dir.parent
        self.centralized_logger = CentralizedLogger(base_dir=str(base_output_dir))
        
        # Create output directories
        self._create_output_dirs()

        # Initialize Event Video Recorder and Decoupled Image Exporter
        try:
            from config import settings
            from modules.video_recorder import EventVideoRecorder
            from modules.image_exporter import DetectionImageExporter

            all_vid_dir = getattr(settings, "ALL_ROOM_VIDEOS_FOLDER", None)
            self.video_recorder = EventVideoRecorder(
                camera_id=self.device_id or "cam",
                room_name=self.room_name or "room",
                all_rooms_video_dir=all_vid_dir,
                camera_output_dir=self.output_dir,
                centralized_dir=self.centralized_detections_dir,
                fps=getattr(self, "fps", 20.0) or 20.0,
                pre_event_seconds=getattr(settings, "PRE_EVENT_SECONDS", 5),
                post_event_seconds=getattr(settings, "POST_EVENT_SECONDS", 10),
                debounce_seconds=getattr(settings, "EVENT_DEBOUNCE_SECONDS", 15),
                limit_per_category=getattr(settings, "LIMIT_PER_CATEGORY", 100),
            ) if getattr(settings, "VIDEO_RECORDING_ENABLED", True) else None

            img_folder = getattr(settings, "IMAGE_OUTPUT_FOLDER", "detections/images")
            self.image_exporter = DetectionImageExporter(
                base_output_folder=img_folder,
                save_images=getattr(settings, "SAVE_DETECTION_IMAGES", True),
                save_metadata=getattr(settings, "EXTERNAL_IMAGE_ACCESS", True),
                max_images_per_category=getattr(settings, "LIMIT_PER_CATEGORY", 50),
            )
        except Exception as _e_init:
            logger.warning(f"Could not initialize video recorder or image exporter: {_e_init}")
            self.video_recorder = None
            self.image_exporter = None
        
        # Initialize GPU manager and log device info
        self.gpu_manager = GPUManager()
        self.device = self.gpu_manager.device
        log_device_info()

        # Per-camera isolated BoT-SORT tracker instance (so all cameras can share 1 GPU model)
        self._botsort_tracker = None
        
        # Load falcon detection model from shared GPU pool
        try:
            logger.info(f"Loading falcon detection model from {falcon_model_path}")
            self.falcon_model = get_shared_yolo_model(falcon_model_path)
            logger.info(f"Falcon detection model ready on {self.gpu_manager.get_device_name()}")
        except Exception as e:
            logger.error(f"Error loading falcon model: {e}")
            self.falcon_model = None
            
        # Load egg detection model if provided
        self.egg_model = None
        if egg_model_path:
            try:
                logger.info(f"Loading egg detection model from {egg_model_path}")
                self.egg_model = get_shared_yolo_model(egg_model_path)
                logger.info(f"Egg detection model ready on {self.gpu_manager.get_device_name()}")
            except Exception as e:
                logger.error(f"Error loading egg model: {e}")
                logger.warning("Will use falcon model for egg detection as fallback")
                
        # Load mating detection model if provided
        self.mating_model = None
        if mating_model_path:
            try:
                logger.info(f"Loading mating detection model from {mating_model_path}")
                self.mating_model = get_shared_yolo_model(mating_model_path)
                logger.info(f"Mating detection model ready on {self.gpu_manager.get_device_name()}")
            except Exception as e:
                logger.error(f"Error loading mating model: {e}")
                logger.warning("Mating detection will be disabled")
                
        # Load eating detection model if provided
        self.eating_model = None
        if eating_model_path:
            try:
                logger.info(f"Loading eating detection model from {eating_model_path}")
                self.eating_model = get_shared_yolo_model(eating_model_path)
                logger.info(f"Eating detection model ready on {self.gpu_manager.get_device_name()}")
            except Exception as e:
                logger.error(f"Error loading eating model: {e}")
                logger.warning("Eating detection will be disabled")
                
        # Initialize tracking variables (BoT-SORT & Logical ID mapping)
        self.id_map = {}            # {botsort_id: logical_id (1=Male, 2=Female)}
        self.falcon_states = {}     # {logical_id: activity-state dict}
        self.trails = {}            # {logical_id: list of (cx, cy)}
        
        # Activity classifier thresholds from bird_tracker.py
        self.SMOOTH_WIN = 10
        self.SPEED_MOVE_PX = 4.0
        self.SPEED_FLY_PX = 18.0
        self.ASPECT_FLY = 1.6
        
        # Flying-detection history (used by detect_flying() method)
        self.falcon_position_history = {}   # {falcon_id: [(frame_idx, (cx, cy)), ...]}
        self.falcon_velocity_history = {}   # {falcon_id: [velocity, ...]}
        self.falcon_high_velocity_count = {}  # {falcon_id: int}
        
        # Capture cooldown to prevent spamming frames for the same tracked object
        self.last_capture = {}  # { (logical_id, activity): frame_count }
        self.CAPTURE_COOLDOWN = 30  # Wait 30 frames before capturing again
        
        # Flying event validation: require >=70% confidence and >=2s continuous
        self.FLYING_CONF_THRESH = 0.70
        self.FLYING_MIN_DURATION = 2.0  # seconds of continuous flying required
        self._flying_start_time = {}    # {logical_id: time.time() when FLYING started}
        self._confirmed_flying = {}     # {logical_id: bool}
        self._current_flying_duration = {}  # {logical_id: float seconds}
        
        self.prev_falcon_centers = []
        self.frame_count = 0
        
        # UI motion trails store
        self.trail_store = ui_overlay.TrailStore(max_length=40)
        
        # Static-position deduplication tracker
        self.static_tracker = StaticDetectionTracker()

        # ─── File Report Manager ──────────────────────────────────────────────
        self.file_report_manager = file_report_manager  # Optional[FileReportManager]
        # Accumulated active time (seconds) per logical bird ID per activity
        self._act_time: dict = {
            1: {'RESTING': 0.0, 'MOVING': 0.0, 'FLYING': 0.0},
            2: {'RESTING': 0.0, 'MOVING': 0.0, 'FLYING': 0.0},
        }
        self._act_last_ts: dict = {1: None, 2: None}   # datetime of last classify call
        # Session-level event timestamp lists
        self._session_eating_times: list = []   # shared (model does not distinguish gender)
        self._session_mating_times: list = []
        self._current_parent_presence: str = "None"
        self._tracker_last_push: float = 0.0   # time.time() of last tracker-only push
        self.TRACKER_PUSH_INTERVAL: float = 30.0  # push tracker file every 30 s

        # ── Pre-warm logo once at startup (validates file & caches BGRA array) ─
        ui_overlay.pre_warm_logo(_LOGO_PATH, max_height=55)

    def _track_falcons(self, frame):
        """
        Run BoT-SORT tracking on the shared GPU falcon_model while keeping
        this camera's tracker state (self._botsort_tracker) completely isolated.
        """
        with GPU_INFERENCE_LOCK:
            predictor = getattr(self.falcon_model, "predictor", None)
            if self._botsort_tracker is not None and predictor is not None:
                predictor.trackers = [self._botsort_tracker]
                results = self.falcon_model.track(
                    frame,
                    device=str(self.device),
                    persist=True,
                    tracker="botsort.yaml",
                    classes=self.FALCON_CLASS_IDS,
                    conf=0.35,
                    verbose=False,
                )
            else:
                # First frame for this camera: let Ultralytics create a fresh BOTSORT instance
                results = self.falcon_model.track(
                    frame,
                    device=str(self.device),
                    persist=False,
                    tracker="botsort.yaml",
                    classes=self.FALCON_CLASS_IDS,
                    conf=0.35,
                    verbose=False,
                )
                predictor = getattr(self.falcon_model, "predictor", None)
                if predictor is not None and hasattr(predictor, "trackers") and predictor.trackers:
                    self._botsort_tracker = predictor.trackers[0]
            return results[0]
        
    def _create_output_dirs(self):
        """
        Initialize output directory structure
        - Main camera directory (output_dir) must exist
        - Category folders will be created ON-DEMAND when detections occur
        - All Detection folder will be created ON-DEMAND when first detection happens
        """
        # Create main output directory if it doesn't exist
        if not self.output_dir.exists():
            try:
                self.output_dir.mkdir(parents=True, exist_ok=True)
                logger.info(f"Created camera directory for {self.device_id} in {self.room_name}: {self.output_dir}")
            except Exception as e:
                logger.error(f"Failed to create output directory {self.output_dir}: {e}")
        else:
            logger.info(f"Using camera directory for {self.device_id} in {self.room_name}: {self.output_dir}")
        
        # Store the device ID and room name for reference
        if self.room_name and self.device_id:
            self.device_dir = self.output_dir
            self.room_dir = self.output_dir.parent
            
            room_number = self.room_name.split("_")[-1] if "_" in self.room_name else "Unknown"
            all_detection_camera_name = f"All Detection {room_number}_{self.device_id}"
            self.all_detections_dir = self.output_dir / all_detection_camera_name
            
            logger.info(f"All detections folder will be created on first detection: {self.all_detections_dir}")
            
            self.centralized_detections_dir = self._explicit_centralized_dir or (self.room_dir.parent / "All Room Detection")
            logger.debug(f"Centralized detections folder will be used: {self.centralized_detections_dir}")
        else:
            self.all_detections_dir = None
            self.room_dir = None
            self.device_dir = None
            self.centralized_detections_dir = self._explicit_centralized_dir
        
        # Store category directories in a dictionary for lazy creation
        self.category_dirs = {
            "Falcon": None,
            "Falcon Moving": None,
            "Falcons Together": None,
            "Eggs": None,
            "Falcon Mating": None,
            "Falcon Eating": None
        }
        
    def _new_state(self):
        """Create a new state dict for a tracked falcon."""
        return {'positions': [], 'speeds': [], 'aspects': [], 'activity': 'RESTING'}

    def _classify_activity(self, state, cx, cy, bw, bh):
        """Smooth-speed + aspect-ratio activity classifier from bird_tracker.py."""
        state['positions'].append((cx, cy))
        if len(state['positions']) > self.SMOOTH_WIN + 1:
            state['positions'].pop(0)

        if len(state['positions']) >= 2:
            px, py = state['positions'][-2]
            speed  = ((cx - px) ** 2 + (cy - py) ** 2) ** 0.5
        else:
            speed = 0.0

        state['speeds'].append(speed)
        if len(state['speeds']) > self.SMOOTH_WIN:
            state['speeds'].pop(0)

        aspect = bw / max(bh, 1)
        state['aspects'].append(aspect)
        if len(state['aspects']) > self.SMOOTH_WIN:
            state['aspects'].pop(0)

        avg_speed  = sum(state['speeds'])  / max(len(state['speeds']),  1)
        avg_aspect = sum(state['aspects']) / max(len(state['aspects']), 1)

        if avg_speed >= self.SPEED_FLY_PX or avg_aspect >= self.ASPECT_FLY:
            activity = 'FLYING'
        elif avg_speed >= self.SPEED_MOVE_PX:
            activity = 'MOVING'
        else:
            activity = 'RESTING'

        state['activity'] = activity
        return activity

    def _classify_and_track(self, logical_id: int, state: dict, cx, cy, bw, bh) -> str:
        """Classify activity and accumulate time for the File Report Manager."""
        activity = self._classify_activity(state, cx, cy, bw, bh)
        if self.file_report_manager is not None:
            now = datetime.now()
            prev = self._act_last_ts.get(logical_id)
            if prev is not None:
                elapsed = (now - prev).total_seconds()
                bucket  = self._act_time.setdefault(
                    logical_id, {'RESTING': 0.0, 'MOVING': 0.0, 'FLYING': 0.0}
                )
                bucket[activity] = bucket.get(activity, 0.0) + elapsed
            self._act_last_ts[logical_id] = now
        return activity

    def _gate_flying_event(self, logical_id, activity, conf):
        """
        Gate flying events: requires confidence >= 70% AND continuous duration >= 2 seconds.
        Short or low-confidence flying detections are downgraded to MOVING.

        Returns:
            (gated_activity, flying_duration_seconds_or_None)
        """
        now = time.time()

        if activity == 'FLYING' and conf >= self.FLYING_CONF_THRESH:
            if logical_id not in self._flying_start_time:
                self._flying_start_time[logical_id] = now

            elapsed = now - self._flying_start_time[logical_id]

            if elapsed >= self.FLYING_MIN_DURATION:
                self._confirmed_flying[logical_id] = True
                self._current_flying_duration[logical_id] = elapsed
                return 'FLYING', elapsed
            else:
                self._current_flying_duration[logical_id] = None
                return 'MOVING', None
        else:
            self._flying_start_time.pop(logical_id, None)
            self._confirmed_flying[logical_id] = False
            self._current_flying_duration[logical_id] = None
            return activity, None

    def _build_tracker_data(self) -> TrackerData:
        """Build a TrackerData snapshot from current session accumulators."""
        def _bird(logical_id: int) -> BirdBehavior:
            times = self._act_time.get(logical_id, {})
            total = sum(times.values()) or 1.0

            def pct(k: str) -> float:
                return (times.get(k, 0.0) / total) * 100.0

            def dur(k: str) -> tuple:
                s = int(times.get(k, 0.0))
                return (s // 60, s % 60)

            return BirdBehavior(
                resting_pct=pct('RESTING'), resting_duration=dur('RESTING'),
                moving_pct=pct('MOVING'),   moving_duration=dur('MOVING'),
                flying_pct=pct('FLYING'),   flying_duration=dur('FLYING'),
                eating_times=list(self._session_eating_times),
                water_times=[],
            )

        return TrackerData(
            male=_bird(1),
            female=_bird(2),
            mating_times=list(self._session_mating_times),
            parent_presence=self._current_parent_presence,
        )

    # ── Gender / colour palette matching bird_tracker.py ──────────────────────
    _GENDER_MAP = {
        1: ('Male',   (120, 180, 255)),   # soft blue
        2: ('Female', (255, 130, 200)),   # soft pink
    }
    _ACTIVITY_COLORS = {
        'RESTING': (80,  200,  80),
        'MOVING':  (0,   200, 255),
        'FLYING':  (255, 180,   0),
    }

    def _draw_tracked_falcons(self, annotated_frame, falcon_data):
        """
        Draw gender-labelled, activity-coloured bounding boxes with tracking IDs
        for every detected falcon, using the premium ui_overlay helpers.
        """
        for entry in falcon_data:
            if len(entry) == 6:
                box, center, moving, logical_id, activity, conf = entry
            else:
                box, center, moving, logical_id, activity = entry
                conf = None

            x1, y1, x2, y2 = box
            cx, cy = center

            gender_name, gender_color = self._GENDER_MAP.get(
                logical_id, (f'Falcon #{logical_id}', (200, 200, 200))
            )
            act_col = self._ACTIVITY_COLORS.get(activity, gender_color)

            # Corner-bracket bounding box (gender colour)
            ui_overlay.draw_box(annotated_frame, x1, y1, x2, y2, gender_color, thickness=2)

            # Pill label: "Male RESTING 92%" or "Female MOVING"
            label_parts = [f"{gender_name}  {activity}"]
            if conf is not None:
                label_parts.append(f"{conf:.0%}")
            label = '  '.join(label_parts)
            ui_overlay.draw_label(annotated_frame, label, x1, y1, act_col)

            # Centroid targeting dot (activity colour)
            ui_overlay.draw_centroid(annotated_frame, cx, cy, act_col)

            # Motion trail
            self.trail_store.update(logical_id, cx, cy)
            trail_pts = self.trail_store.get(logical_id)
            if len(trail_pts) > 1:
                ui_overlay.draw_trail(annotated_frame, trail_pts, act_col)

    def compress_image(self, image, target_size_kb=200, quality=90, min_quality=70):
        """
        Compress an image to a target size while maintaining quality
        """
        image_rgb = cv2.cvtColor(image, cv2.COLOR_BGR2RGB)
        pil_image = Image.fromarray(image_rgb)
        
        current_quality = quality
        buffer = io.BytesIO()
        
        while current_quality >= min_quality:
            buffer.seek(0)
            buffer.truncate(0)
            pil_image.save(buffer, format="JPEG", quality=current_quality, optimize=True)
            size_kb = buffer.tell() / 1024
            
            if size_kb <= target_size_kb:
                logger.debug(f"Compressed image to {size_kb:.1f}KB with quality {current_quality}")
                break
                
            current_quality -= 5
        
        return buffer.getvalue()
    
    def _manage_image_limit(self, directory, max_images):
        """
        Manage the number of images in a directory, removing oldest ones if limit is exceeded
        """
        image_files = list(directory.glob("*.jpg"))
        
        if len(image_files) < max_images:
            return False
            
        image_files.sort(key=lambda x: x.stat().st_mtime)
        
        files_to_remove = len(image_files) - max_images + 1
        for i in range(files_to_remove):
            try:
                image_files[i].unlink()
                logger.debug(f"Removed old image: {image_files[i]}")  
            except Exception as e:
                logger.error(f"Error removing old image {image_files[i]}: {e}")
                
        return True
    
    def _get_category_dir(self, category):
        """
        Get or create category directory ON-DEMAND when detection occurs
        """
        if category not in self.category_dirs:
            logger.warning(f"Unknown category: {category}")
            self.category_dirs[category] = None
            
        if self.category_dirs[category] is None:
            category_dir = self.output_dir / category
            
            if not category_dir.exists():
                try:
                    category_dir.mkdir(parents=True, exist_ok=True)
                    logger.info(f"Created category directory on detection: {category_dir}")
                except Exception as e:
                    logger.error(f"Failed to create category directory {category_dir}: {e}")
                    return None
            
            self.category_dirs[category] = category_dir
            logger.debug(f"Using category directory: {category_dir}")
            
        return self.category_dirs[category]
        
    def save_annotated_image(self, frame, category, frame_idx, detection_info=None, cx=None, cy=None):
        """
        Save annotated frame – but ONLY when the detected object has moved.
        """
        # ── Determine centroid ────────────────────────────────────────────────
        if cx is None or cy is None:
            h, w = frame.shape[:2]
            cx, cy = w / 2.0, h / 2.0
            if detection_info:
                loc = detection_info.get("Location", "")
                try:
                    parts = {p.split("=")[0].strip(): float(p.split("=")[1].strip())
                             for p in loc.split(",") if "=" in p}
                    if all(k in parts for k in ("x1", "y1", "x2", "y2")):
                        cx = (parts["x1"] + parts["x2"]) / 2.0
                        cy = (parts["y1"] + parts["y2"]) / 2.0
                except Exception:
                    pass

        # ── Ask the static tracker what to do ────────────────────────────────
        action = self.static_tracker.evaluate(category, cx, cy)

        timestamp = datetime.now().strftime("%Y-%m-%d %H:%M:%S")

        if action == "UNATTENDED":
            unattended_msg = self.static_tracker.get_unattended_message(category)
            logger.info(f"[StaticTracker] {unattended_msg} | Room: {self.room_name} | Device: {self.device_id}")

            log_file_path = self.output_dir / "all_detections.log"
            unattended_text = (
                f"\n{'='*50}\n"
                f"Unattended Detection - {timestamp}\n"
                f"{'='*50}\n"
                f"Category: {category}\n"
                f"Room: {self.room_name}\n"
                f"Device ID: {self.device_id}\n"
                f"Status: {unattended_msg}\n"
                f"Position: cx={cx:.0f}, cy={cy:.0f}\n"
            )
            with open(log_file_path, "a") as f:
                f.write(unattended_text)

            if hasattr(self, "centralized_logger") and self.centralized_logger:
                self.centralized_logger.log_detection(
                    room_name=self.room_name,
                    device_id=self.device_id,
                    category=category,
                    filename="(no image — unattended)",
                    detection_info={"Status": unattended_msg, "cx": cx, "cy": cy},
                )
            return

        if action == "SKIP":
            return

        # ── Trigger Event Video Recorder & Decoupled Image Exporter ───────────
        try:
            from config import settings
            rec_switch_map = {
                "Falcon Eating": getattr(settings, "RECORD_EATING", False),
                "Eating": getattr(settings, "RECORD_EATING", False),
                "Falcon Mating": getattr(settings, "RECORD_MATING", False),
                "Mating": getattr(settings, "RECORD_MATING", False),
                "Falcons Together": getattr(settings, "RECORD_TOGETHER", False),
                "Together": getattr(settings, "RECORD_TOGETHER", False),
                "Eggs": getattr(settings, "RECORD_EGGS", False),
                "Moving": getattr(settings, "RECORD_MOVING", False),
                "Falcon Moving": getattr(settings, "RECORD_MOVING", False),
                "Falcon FLYING": getattr(settings, "RECORD_MOVING", False),
            }
            should_record_event = (
                getattr(settings, "VIDEO_RECORDING_ENABLED", False)
                and getattr(settings, "EVENT_BASED_RECORDING", False)
                and rec_switch_map.get(category, False)
            )
            if should_record_event and hasattr(self, "video_recorder") and self.video_recorder is not None:
                self.video_recorder.trigger_event(frame, category)
        except Exception as _trig_err:
            logger.debug(f"Video recorder trigger skipped: {_trig_err}")

        # ── action == "SAVE" — normal image-save path ─────────────────────────
        date_only = datetime.now().strftime("%Y-%m-%d")
        time_only = datetime.now().strftime("%H:%M:%S")
        
        # ── Build dashboard analytics data dict ───────────────────────────────
        now_iso = datetime.now().strftime("%Y-%m-%dT%I:%M:%S %p")
        _cat_state = "Detected" if category else "Idle"
        
        _raw_conf = (detection_info or {}).get("Confidence", 0)
        if isinstance(_raw_conf, str):
            _raw_conf_str = _raw_conf.replace('%', '').strip()
            _conf = float(_raw_conf_str) if _raw_conf_str.replace('.','',1).isdigit() else 0.0
        else:
            _conf = float(_raw_conf)
            if _conf <= 1.0:
                _conf *= 100.0
        _beh_name = {
            "Falcon Eating":    "Feeding / Eating",
            "Falcon Mating":    "Mating / Copulation",
            "Falcons Together": "Pair Interaction",
            "Eggs":             "Egg Incubation",
            "Moving":           "Flying / Moving",
            "Falcon Moving":    "Falcon Moving",
            "Falcon":           "Falcon Detected",
        }.get(category, category or "Unknown")
        _act_type = {
            "Falcon Eating":    "eating",
            "Falcon Mating":    "mating",
            "Falcons Together": "falcon together",
            "Eggs":             "eggs",
            "Moving":           "flying",
            "Falcon Moving":    "falcon moving",
            "Falcon":           "roosting",
        }.get(category, "unknown")
        _is_together = (category in ["Falcons Together", "Falcon Mating"] or _act_type in ["falcon together", "mating"] or "together" in str(category).lower())
        _states = getattr(self, "falcon_states", {})
        def _get_posture(logical_id):
            st = _states.get(logical_id, {})
            act = st.get("activity", "RESTING")
            if _is_together:
                act = "MOVING"
            label_map = {"RESTING": "Low Posture", "MOVING": "Active", "FLYING": "Wings Spread"}
            pose_map  = {"RESTING": "low", "MOVING": "active", "FLYING": "wings_spread"}
            tracking_status = "active" if (_is_together or logical_id in _states) else "lost"
            return {
                "pose": pose_map.get(act, "active" if _is_together else "low"),
                "label": label_map.get(act, "Active" if _is_together else act.title()),
                "trackingStatus": tracking_status
            }
        _act_time = getattr(self, "_act_time", {})
        def _pct(logical_id, key):
            bucket = _act_time.get(logical_id, {})
            total  = sum(bucket.values()) or 1
            return round(bucket.get(key, 0.0) / total * 100, 1)
        _session_start = getattr(self, "_session_start_time", None)
        if _session_start is None:
            self._session_start_time = time.time()
            _session_start = self._session_start_time
        _dur_s = int(time.time() - _session_start)
        _start_time_iso = datetime.fromtimestamp(_session_start).strftime("%Y-%m-%dT%I:%M:%S %p")
        _trails = getattr(self, "trails", {})
        def _path_list(logical_id):
            pts = _trails.get(logical_id, [])
            return [{"x": p[0], "y": p[1], "t": i} for i, p in enumerate(pts[-30:])]
        _room_num = ""
        if self.room_name:
            for _p in self.room_name.replace("_", " ").split():
                if _p.isdigit():
                    _room_num = _p
                    break
        _cam_id = getattr(self, "device_id", "CAM-???") or "CAM-???"
        _dashboard_data = {
            "camera":    {"room": _room_num, "cameraId": _cam_id},
            "detection": {"timestamp": now_iso},
            "activity":  {"type": _act_type, "label": _beh_name, "state": _cat_state},
            "behavior":  {"name": _beh_name, "confidence": _conf},
            "pair": {
                "female": {"id": "F-2025-01", "role": "Above"},
                "male":   {"id": "M-2025-01", "role": "Below"},
            },
            "posture": {
                "female": _get_posture(2),
                "male":   _get_posture(1),
            },
            "heatmap":  {
                "points": [{"x": pt[0], "y": pt[1], "t": 0, "weight": 1.0} for trail in _trails.values() for pt in trail],
                "windowSeconds": 90
            },
            "movement": {
                "female": {"color": "#3ED598", "path": _path_list(2)},
                "male":   {"color": "#4EA1FF", "path": _path_list(1)},
            },
            "timeline": {
                "eventLabel":      _beh_name,
                "startTime":       _start_time_iso,
                "status":          "Ongoing",
                "progressPercent": min(100, int(_dur_s / 3600 * 100)),
            },
            "metrics": {
                "durationSeconds":       _dur_s,
                "wingSpreadFemalePct":   _pct(2, "FLYING") if _act_type not in ["feeding", "incubating"] else 0,
                "stationaryMalePct":     _pct(1, "RESTING") if _act_type not in ["feeding", "incubating"] else 0,
                "behaviorConfidencePct": _conf,
            },
        }
        # ── Map Live Data to V2 Dashboard Format ──────────────────────────────
        import copy
        import random
        v2_data = copy.deepcopy(dashboard_overlay_v2.STATIC_DATA)
        
        def _generate_random_activity_levels(is_active, is_together_state):
            if is_together_state:
                base = random.randint(70, 85)
            elif is_active:
                base = random.randint(55, 75)
            else:
                base = random.randint(25, 45)
            
            levels = []
            cur = base
            for _ in range(10):
                cur = max(15, min(95, cur + random.randint(-8, 8)))
                levels.append(cur)
            return levels

        v2_data["event"]["label"] = _dashboard_data["activity"]["label"]
        
        _det = detection_info or {}
        _male_conf_pct   = _det.get("Confidence Male",   None)
        _female_conf_pct = _det.get("Confidence Female", None)
        if _male_conf_pct is None:
            _male_conf_pct = _conf
        if _female_conf_pct is None:
            _female_conf_pct = _conf
        
        male_is_active = (_is_together or _dashboard_data["posture"]["male"]["trackingStatus"] == "active")
        v2_data["male"]["status"] = "ACTIVE" if male_is_active else "LOST"
        v2_data["male"]["behavior"] = "Active" if _is_together else _dashboard_data["posture"]["male"]["label"]
        v2_data["male"]["confidence"] = round(float(_male_conf_pct), 1)
        v2_data["male"]["activity_levels"] = _generate_random_activity_levels(male_is_active, _is_together)
        
        female_is_active = (_is_together or _dashboard_data["posture"]["female"]["trackingStatus"] == "active")
        v2_data["female"]["status"] = "ACTIVE" if female_is_active else "LOST"
        v2_data["female"]["behavior"] = "Active" if _is_together else _dashboard_data["posture"]["female"]["label"]
        v2_data["female"]["confidence"] = round(float(_female_conf_pct), 1)
        v2_data["female"]["activity_levels"] = _generate_random_activity_levels(female_is_active, _is_together)
            
        time_split = _dashboard_data["timeline"]["startTime"].split('T')
        time_active = time_split[1] if len(time_split) > 1 else time_split[0]
        
        v2_data["male"]["detection_info"]["POSTURE"] = _dashboard_data["posture"]["male"]["pose"].title()
        v2_data["male"]["detection_info"]["TIME ACTIVE"] = time_active
        v2_data["female"]["detection_info"]["POSTURE"] = _dashboard_data["posture"]["female"]["pose"].title()
        v2_data["female"]["detection_info"]["TIME ACTIVE"] = time_active
        
        v2_data["mating_progress"]["percent"] = _dashboard_data["timeline"]["progressPercent"]
        v2_data["mating_progress"]["courtship"] = min(100, _dashboard_data["timeline"]["progressPercent"] + 20)
        v2_data["mating_progress"]["interaction"] = min(100, _dashboard_data["timeline"]["progressPercent"])
        v2_data["mating_progress"]["mating"] = max(0, _dashboard_data["timeline"]["progressPercent"] - 20)
        v2_data["mating_progress"]["completion"] = max(0, _dashboard_data["timeline"]["progressPercent"] - 40)
        
        v2_data["ai_insight"]["text_lines"] = [
            f"Event: {_dashboard_data['activity']['label']}",
            f"Duration: {_dashboard_data['metrics']['durationSeconds']}s",
            f"Status: {_dashboard_data['timeline']['status']}",
            f"Male Pose: {_dashboard_data['posture']['male']['label']}"
        ]
        
        v2_data["room"] = _room_num if _room_num else ""  # no legacy default room (was "205")
        v2_data["footer"] = {
            "monitoring_date": datetime.now().strftime("%Y-%m-%d"),
            "time": datetime.now().strftime("%H:%M:%S"),
            "camera": f"{_dashboard_data['camera']['cameraId']} (Room {_dashboard_data['camera']['room']})"
        }

        if frame.shape[1] != 1280 or frame.shape[0] != 720:
            interp = cv2.INTER_AREA if (frame.shape[1] > 1280 or frame.shape[0] > 720) else cv2.INTER_LINEAR
            frame = cv2.resize(frame, (1280, 720), interpolation=interp)

        annotated_frame = dashboard_overlay_v2.render_dashboard_v2(frame, v2_data)

        try:
            if hasattr(self, "image_exporter") and self.image_exporter is not None:
                self.image_exporter.export(
                    frame=annotated_frame,
                    category=category,
                    room_name=self.room_name or "Unknown",
                    camera_id=self.device_id or "Unknown",
                    detection_info=detection_info,
                )
        except Exception as _exp_err:
            logger.debug(f"Image exporter trigger skipped: {_exp_err}")

        room_number = _room_num if _room_num else "000"

        _cat_map = {
            "Falcon Moving":     "Moving",
            "Falcons Together":  "Together",
            "Falcon":            "Falcon",
            "Eggs":              "Eggs",
            "Falcon Mating":     "Mating",
            "Falcon Eating":     "Eating",
        }
        category_filename = _cat_map.get(category, category.replace(" ", ""))

        datetime_str = datetime.now().strftime("%Y%m%d%H%M%S")
        filename = f"{room_number}-{datetime_str}-{category_filename}.jpg"

        compressed_image_data = self.compress_image(annotated_frame, target_size_kb=500)
        
        category_image_path = None
        all_detection_camera_path = None
        centralized_detections_path = None
        
        # SAVE 1: Category-specific folder (50 images max per category)
        category_dir = self._get_category_dir(category)
        self._manage_image_limit(category_dir, 50)
        category_image_path = category_dir / filename
        with open(str(category_image_path), "wb") as f:
            f.write(compressed_image_data)
        logger.info(f"Saved to category folder: {category_image_path}")
        
        # SAVE 2: All Detection XXX_DeviceID folder (100 images max)
        if self.all_detections_dir:
            if not self.all_detections_dir.exists():
                try:
                    self.all_detections_dir.mkdir(parents=True, exist_ok=True)
                    logger.info(f"Created all detections folder: {self.all_detections_dir}")
                except Exception as e:
                    logger.error(f"Failed to create all detections folder: {e}")
            self._manage_image_limit(self.all_detections_dir, 100)
            all_detection_camera_path = self.all_detections_dir / filename
            with open(str(all_detection_camera_path), "wb") as f:
                f.write(compressed_image_data)
            logger.info(f"Saved to all detections folder: {all_detection_camera_path}")
        
        # SAVE 3: Centralized All Room Detection folder (400 images max)
        if self.centralized_detections_dir:
            if not self.centralized_detections_dir.exists():
                try:
                    self.centralized_detections_dir.mkdir(parents=True, exist_ok=True)
                    logger.info(f"Created centralized detections folder: {self.centralized_detections_dir}")
                except Exception as e:
                    logger.error(f"Failed to create centralized detections folder: {e}")
            self._manage_image_limit(self.centralized_detections_dir, 400)
            centralized_detections_path = self.centralized_detections_dir / filename
            with open(str(centralized_detections_path), "wb") as f:
                f.write(compressed_image_data)
            logger.info(f"Saved to centralized detections folder: {centralized_detections_path}")
        
        confidence = None
        if detection_info and "confidence" in detection_info:
            confidence = detection_info["confidence"]
        log_path = str(category_image_path) if category_image_path else f"Category/{category}/{filename}"
        self.camera_logger.log_detection(category_filename, log_path, confidence)
        
        if hasattr(self, "centralized_logger") and self.centralized_logger:
            self.centralized_logger.log_detection(
                room_name=self.room_name,
                device_id=self.device_id,
                category=category,
                filename=filename,
                detection_info=detection_info,
            )
            logger.info(f"Logged detection to centralized logger: {filename}")
        
        log_file_path = self.output_dir / "all_detections.log"
        detection_text = (
            f"\n{'='*50}\n"
            f"Detection Information - {timestamp}\n"
            f"{'='*50}\n"
            f"Category: {category}\n"
            f"Room: {self.room_name}\n"
            f"Device ID: {self.device_id}\n"
            f"Image Filename: {filename}\n"
        )
        if detection_info:
            detection_text += "\nDetection Details:\n"
            detection_text += f"{'-'*30}\n"
            for key, value in detection_info.items():
                detection_text += f"{key}: {value}\n"
        with open(log_file_path, "a") as f:
            f.write(detection_text)
        logger.info(f"Logged detection info to {log_file_path}")

        # ─── File Report Manager: push detection event ────────────────────────
        if self.file_report_manager is not None and room_number and room_number != "000":
            _cat_evt_map = {
                "Falcon Eating":    "EATING",
                "Falcon Mating":    "MATING",
                "Falcons Together": "TOGETHER",
                "Eggs":             "EGG",
                "Moving":           "FLYING",
            }
            evt_type = _cat_evt_map.get(category)
            if evt_type:
                evt_ts     = datetime.now().strftime("%I:%M:%S %p")
                short_ts   = datetime.now().strftime("%I:%M %p")
                if category == "Falcon Eating":
                    self._session_eating_times.append(short_ts)
                elif category == "Falcon Mating":
                    self._session_mating_times.append(short_ts)
                det_event = ReportDetectionEvent(
                    event_type=evt_type,
                    timestamp=evt_ts,
                    image_path=str(category_image_path) if category_image_path else "",
                )
                try:
                    self.file_report_manager.push_update(
                        room_id=room_number,
                        tracker_data=self._build_tracker_data(),
                        detection_event=det_event,
                    )
                except Exception as _frm_exc:
                    logger.error(f"[ERROR] FileReportManager push_update failed: {_frm_exc}")

    def _enforce_image_limit(self, directory):
        """
        Enforce maximum number of images in a directory (circular buffer)
        """
        try:
            files = list(directory.glob("*.jpg"))
            if len(files) > self.MAX_IMAGES_PER_CATEGORY:
                files.sort(key=lambda x: x.stat().st_mtime)
                for i in range(len(files) - self.MAX_IMAGES_PER_CATEGORY):
                    try:
                        image_path = files[i]
                        image_path.unlink()
                        logger.debug(f"Deleted old image: {image_path}")
                    except Exception as e:
                        logger.error(f"Error deleting old image {files[i]}: {e}")
        except Exception as e:
            logger.error(f"Error enforcing image limit: {e}")
    
    def get_box_center(self, box):
        """
        Get the center point of a bounding box
        """
        try:
            if hasattr(box, 'xyxy'):
                coords = box.xyxy[0].cpu().numpy()
            else:
                coords = np.asarray(box)
            x_min, y_min, x_max, y_max = coords.astype(float)
            center_x = (x_min + x_max) / 2.0
            center_y = (y_min + y_max) / 2.0
            return center_x, center_y
        except Exception as e:
            logger.error(f"get_box_center: failed to parse box {box}: {e}")
            return 0.0, 0.0
    
    def euclidean_distance(self, point1, point2):
        """
        Calculate Euclidean distance between two points
        """
        return np.sqrt((point1[0] - point2[0])**2 + (point1[1] - point2[1])**2)
        
    def detect_flying(self, falcon_id, current_center, frame_idx):
        """
        Detect if a falcon is flying based on velocity, displacement, and sustained movement
        """
        if falcon_id not in self.falcon_position_history:
            self.falcon_position_history[falcon_id] = [(frame_idx, current_center)]
            self.falcon_velocity_history[falcon_id] = []
            self.falcon_high_velocity_count[falcon_id] = 0
            return False, {}
            
        history = self.falcon_position_history[falcon_id]
        history.append((frame_idx, current_center))
        
        if len(history) > self.POSITION_HISTORY_SIZE:
            history.pop(0)
            
        if len(history) < 2:
            return False, {}
            
        prev_frame_idx, prev_center = history[-2]
        frame_diff = frame_idx - prev_frame_idx
        
        if frame_diff == 0:
            frame_diff = 1
            
        dist = self.euclidean_distance(prev_center, current_center)
        velocity = dist / frame_diff
        
        self.falcon_velocity_history[falcon_id].append(velocity)
        if len(self.falcon_velocity_history[falcon_id]) > self.POSITION_HISTORY_SIZE:
            self.falcon_velocity_history[falcon_id].pop(0)
        
        avg_velocity = sum(self.falcon_velocity_history[falcon_id]) / len(self.falcon_velocity_history[falcon_id])
        
        first_frame_idx, first_center = history[0]
        total_displacement = self.euclidean_distance(first_center, current_center)
        
        if velocity > self.FLYING_VELOCITY_THRESHOLD:
            self.falcon_high_velocity_count[falcon_id] += 1
        else:
            self.falcon_high_velocity_count[falcon_id] = 0
            
        is_flying = (self.falcon_high_velocity_count[falcon_id] >= self.FLYING_CONSECUTIVE_FRAMES and 
                    total_displacement >= self.FLYING_DISPLACEMENT_MIN)
        
        flying_info = {
            "velocity": velocity,
            "avg_velocity": avg_velocity,
            "total_displacement": total_displacement,
            "high_velocity_frames": self.falcon_high_velocity_count[falcon_id]
        }
        
        return is_flying, flying_info
    
    def merge_boxes(self, box1, box2):
        """
        Merge two bounding boxes into one
        """
        x_min = min(box1[0][0], box2[0][0])
        y_min = min(box1[0][1], box2[0][1])
        x_max = max(box1[0][2], box2[0][2])
        y_max = max(box1[0][3], box2[0][3])
        return [x_min, y_min, x_max, y_max]
        
    def process_video(self, video_file_path, output_video_path=None):
        """
        Process a local video file to detect falcons and eggs using both models
        """
        if output_video_path is None:
            room_number = ""
            if self.room_name and ("Room" in self.room_name or "Nest" in self.room_name):
                parts = self.room_name.split()
                for part in parts:
                    if part.isdigit():
                        room_number = part
                        break
            
            if not room_number:
                room_number = "000"
                
            datetime_str = datetime.now().strftime('%Y%m%d%H%M%S')
            video_filename = f"{room_number}-{datetime_str}-Detection.mp4"
            output_video_path = str(self.videos_dir / video_filename)
        if self.falcon_model is None:
            logger.error("Falcon detection model not loaded, cannot process video")
            return None
            
        if self.egg_model is None:
            logger.warning("Egg detection model not loaded, will use falcon model for egg detection")
            
        if not os.path.exists(video_file_path):
            logger.error(f"Video file not found: {video_file_path}")
            self.camera_logger.log_error(f"Video file not found: {video_file_path}")
            return None
            
        cap = cv2.VideoCapture(video_file_path)
        register_video_capture(cap)
        if not cap.isOpened():
            unregister_video_capture(cap)
            logger.error(f"Failed to open video file: {video_file_path}")
            self.camera_logger.log_error(f"Failed to open video file: {video_file_path}")
            return None
            
        width = int(cap.get(cv2.CAP_PROP_FRAME_WIDTH))
        height = int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT))
        fps = cap.get(cv2.CAP_PROP_FPS)
        total_frames = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
        
        logger.info(f"Video properties: {width}x{height}, {fps} fps, {total_frames} frames")
        
        out = None
        if output_video_path:
            os.makedirs(os.path.dirname(output_video_path), exist_ok=True)
            if VIDEO_COMPRESSION_ENABLED:
                out = cv2.VideoWriter(
                    str(output_video_path),
                    cv2.VideoWriter_fourcc(*'mp4v'),
                    int(fps) if fps > 0 else 30,
                    (VIDEO_COMPRESSION_WIDTH, VIDEO_COMPRESSION_HEIGHT)
                )
            else:
                out = cv2.VideoWriter(
                    str(output_video_path),
                    cv2.VideoWriter_fourcc(*'mp4v'),
                    int(fps) if fps > 0 else 30,
                    (width, height)
                )
            if not out.isOpened():
                logger.error(f"Failed to create video writer with mp4v codec")
                return None
                
            active_video_writers.append((out, str(output_video_path)))
            logger.info(f"Recording detection results to: {output_video_path}")
        
        self.prev_falcon_centers = []
        self.frame_count = 0
        self._botsort_tracker = None
        
        try:
            logger.info("Starting falcon and egg detection on video file...")
            frame_count = 0
            
            while not EMERGENCY_STOP_EVENT.is_set():
                ret, frame = cap.read()
                if not ret:
                    logger.info("Reached end of video file")
                    break
                    
                if frame.shape[1] != 1280 or frame.shape[0] != 720:
                    interp = cv2.INTER_AREA if (frame.shape[1] > 1280 or frame.shape[0] > 720) else cv2.INTER_LINEAR
                    frame = cv2.resize(frame, (1280, 720), interpolation=interp)
                    
                if frame_count % 100 == 0 and total_frames > 0:
                    progress = (frame_count / total_frames) * 100
                    logger.info(f"Processing video: {progress:.1f}% complete ({frame_count}/{total_frames} frames)")
                
                # Process frame with shared GPU falcon model & isolated per-camera tracker
                falcon_result = self._track_falcons(frame)
                
                falcon_boxes_result = falcon_result.boxes
                current_centers = []
                falcon_data = []  # (box, center, moving, logical_id, activity, conf)
                falcon_boxes = []  # For the Falcons Together logic
                
                if falcon_boxes_result is not None and len(falcon_boxes_result):
                    boxes = falcon_boxes_result.xyxy.cpu().numpy().astype(int)
                    confs = falcon_boxes_result.conf.cpu().numpy()
                    ids   = (falcon_boxes_result.id.cpu().numpy().astype(int)
                             if falcon_boxes_result.id is not None
                             else [-1] * len(boxes))
                    
                    detections = sorted(zip(boxes, confs, ids, falcon_boxes_result), key=lambda x: x[1], reverse=True)[:2]
                    used_logical = {self.id_map[t] for _, _, t, _ in detections if t in self.id_map}
                    
                    for (x1, y1, x2, y2), conf, tid, original_box in detections:
                        if tid not in self.id_map:
                            if 1 not in used_logical:
                                self.id_map[tid] = 1
                            else:
                                self.id_map[tid] = 2
                            used_logical.add(self.id_map[tid])
                            self.trails[self.id_map[tid]] = []
                            self.falcon_states[self.id_map[tid]] = self._new_state()
                            
                        logical_id = self.id_map[tid]
                        cx, cy = (x1 + x2) // 2, (y1 + y2) // 2
                        bw, bh = x2 - x1, y2 - y1
                        
                        activity = self._classify_and_track(logical_id, self.falcon_states[logical_id], cx, cy, bw, bh)
                        activity, flying_dur = self._gate_flying_event(logical_id, activity, float(conf))
                        moving = (activity in ['MOVING', 'FLYING'])
                                
                        current_centers.append((cx, cy))
                        falcon_data.append(((x1, y1, x2, y2), (cx, cy), moving, logical_id, activity, float(conf)))
                        falcon_boxes.append(original_box)

                if self.file_report_manager is not None:
                    _n = len(falcon_data)
                    if _n >= 2:
                        self._current_parent_presence = "Both"
                    elif _n == 1:
                        _lid = falcon_data[0][3]
                        self._current_parent_presence = "Male_Only" if _lid == 1 else "Female_Only"
                    else:
                        self._current_parent_presence = "None"

                egg_boxes = []
                if self.DETECT_EGGS:
                    if self.egg_model is not None:
                        with GPU_INFERENCE_LOCK:
                            egg_result = self.egg_model(frame, device=str(self.device), conf=0.5, classes=self.EGG_MODEL_CLASS_IDS, verbose=False)[0]
                        egg_boxes_result = egg_result.boxes
                        if egg_boxes_result is not None:
                            for box in egg_boxes_result:
                                x1, y1, x2, y2 = box.xyxy[0].cpu().numpy().astype(int)
                                egg_boxes.append((x1, y1, x2, y2))
                    else:
                        with GPU_INFERENCE_LOCK:
                            orange_result = self.falcon_model(frame, device=str(self.device), conf=0.5, classes=self.EGG_ORANGE_CLASS_IDS, verbose=False)[0]
                        orange_boxes_result = orange_result.boxes
                        if orange_boxes_result is not None:
                            for box in orange_boxes_result:
                                class_id = int(box.cls[0].item())
                                if class_id in self.EGG_ORANGE_CLASS_IDS:
                                    x1, y1, x2, y2 = box.xyxy[0].cpu().numpy().astype(int)
                                    egg_boxes.append((x1, y1, x2, y2))
                
                falcons_together = False
                if len(falcon_boxes) >= 2:
                    for i in range(len(falcon_boxes)):
                        for j in range(i+1, len(falcon_boxes)):
                            center_i = self.get_box_center(falcon_boxes[i].xyxy[0].cpu().numpy())
                            center_j = self.get_box_center(falcon_boxes[j].xyxy[0].cpu().numpy())
                            distance = self.euclidean_distance(center_i, center_j)
                            if distance < self.FALCONS_TOGETHER_DISTANCE:
                                falcons_together = True
                                break
                        if falcons_together:
                            break
                
                annotated_frame = frame.copy()
                
                if falcons_together and self.DETECT_FALCONS_TOGETHER:
                    merged_box = None
                    for i in range(len(falcon_boxes)):
                        for j in range(i+1, len(falcon_boxes)):
                            center_i = self.get_box_center(falcon_boxes[i].xyxy[0].cpu().numpy())
                            center_j = self.get_box_center(falcon_boxes[j].xyxy[0].cpu().numpy())
                            distance = self.euclidean_distance(center_i, center_j)
                            
                            if distance < self.FALCONS_TOGETHER_DISTANCE:
                                box_i = falcon_data[i][0]
                                box_j = falcon_data[j][0]
                                merged_box = self.merge_boxes((box_i, center_i), (box_j, center_j))
                                
                                x_min, y_min, x_max, y_max = merged_box
                                cv2.rectangle(annotated_frame, 
                                              (int(x_min), int(y_min)), 
                                              (int(x_max), int(y_max)), 
                                              self.FALCON_COLOR_TOGETHER, 2)
                                cv2.putText(annotated_frame, 
                                            "Falcons Together", 
                                            (int(x_min), int(y_min) - 10), 
                                            cv2.FONT_HERSHEY_SIMPLEX, 0.8, 
                                            self.FALCON_COLOR_TOGETHER, 2)
                                break
                        if merged_box is not None:
                            break
                            
                    _fd_conf = {entry[3]: entry[5] for entry in falcon_data if len(entry) == 6}
                    _male_conf   = round(_fd_conf.get(1, 0.0) * 100, 1)
                    _female_conf = round(_fd_conf.get(2, 0.0) * 100, 1)
                    detection_info = {
                        "Number of falcons": len(falcon_boxes),
                        "Distance between falcons": f"{distance:.2f} pixels",
                        "Frame": frame_count,
                        "Location": f"x_min={int(x_min)}, y_min={int(y_min)}, x_max={int(x_max)}, y_max={int(y_max)}",
                        "Confidence Male": _male_conf,
                        "Confidence Female": _female_conf,
                        "Confidence": round((_male_conf + _female_conf) / max(1, sum(1 for v in [_male_conf, _female_conf] if v > 0)), 1)
                    }
                    self.save_annotated_image(annotated_frame, "Falcons Together", frame_count, detection_info)
                else:
                    self._draw_tracked_falcons(annotated_frame, falcon_data)

                    for entry in falcon_data:
                        if len(entry) == 6:
                            box, center, moving, logical_id, activity, conf = entry
                        else:
                            box, center, moving, logical_id, activity = entry
                            conf = None
                        x1, y1, x2, y2 = box

                        if activity == 'FLYING' and self._confirmed_flying.get(logical_id, False):
                            capture_key = (logical_id, 'FLYING')
                            last_frame = self.last_capture.get(capture_key, -self.CAPTURE_COOLDOWN)
                            if frame_count - last_frame >= self.CAPTURE_COOLDOWN:
                                self.last_capture[capture_key] = frame_count
                                gender_name, _ = self._GENDER_MAP.get(logical_id, (f'Falcon #{logical_id}', None))
                                fly_dur = self._current_flying_duration.get(logical_id, 0.0) or 0.0
                                detection_info = {
                                    "Timestamp": datetime.now().strftime("%Y-%m-%d %H:%M:%S"),
                                    "Object Class": "Falcon",
                                    "Logical ID": logical_id,
                                    "Tracking ID": logical_id,
                                    "Gender": gender_name,
                                    "Activity": "FLYING",
                                    "Event Type": "flying",
                                    "Confidence": f"{conf:.2%}" if conf else "N/A",
                                    "Duration": f"{fly_dur:.1f}s",
                                    "Position": f"({center[0]:.0f}, {center[1]:.0f})",
                                    "Frame": frame_count,
                                    "Location": f"x1={x1}, y1={y1}, x2={x2}, y2={y2}"
                                }
                                self.save_annotated_image(annotated_frame, "Moving",
                                                          frame_count, detection_info,
                                                          cx=center[0], cy=center[1])
                        elif moving and self.DETECT_FALCON_MOVING:
                            capture_key = (logical_id, activity)
                            last_frame = self.last_capture.get(capture_key, -self.CAPTURE_COOLDOWN)
                            if frame_count - last_frame >= self.CAPTURE_COOLDOWN:
                                self.last_capture[capture_key] = frame_count
                                gender_name, _ = self._GENDER_MAP.get(logical_id, (f'Falcon #{logical_id}', None))
                                detection_info = {
                                    "Logical ID": logical_id,
                                    "Gender": gender_name,
                                    "Activity": activity,
                                    "Confidence": f"{conf:.2%}" if conf else "N/A",
                                    "Position": f"({center[0]:.0f}, {center[1]:.0f})",
                                    "Frame": frame_count,
                                    "Location": f"x1={x1}, y1={y1}, x2={x2}, y2={y2}"
                                }
                                self.save_annotated_image(annotated_frame, "Falcon Moving",
                                                          frame_count, detection_info,
                                                          cx=center[0], cy=center[1])
                        elif self.DETECT_FALCON_STANDALONE and not moving:
                            capture_key = (logical_id, "STANDALONE")
                            last_frame = self.last_capture.get(capture_key, -self.CAPTURE_COOLDOWN)
                            if frame_count - last_frame >= self.CAPTURE_COOLDOWN:
                                self.last_capture[capture_key] = frame_count
                                gender_name, _ = self._GENDER_MAP.get(logical_id, (f'Falcon #{logical_id}', None))
                                detection_info = {
                                    "Logical ID": logical_id,
                                    "Gender": gender_name,
                                    "Confidence": f"{conf:.2%}" if conf else "N/A",
                                    "Position": f"({center[0]:.0f}, {center[1]:.0f})",
                                    "Frame": frame_count,
                                    "Location": f"x1={x1}, y1={y1}, x2={x2}, y2={y2}"
                                }
                                self.save_annotated_image(annotated_frame, "Falcon",
                                                          frame_count, detection_info,
                                                          cx=center[0], cy=center[1])
                
                if self.DETECT_EGGS and len(egg_boxes) > 0:
                    for (x1, y1, x2, y2) in egg_boxes:
                        cv2.rectangle(annotated_frame, (x1, y1), (x2, y2), self.EGGS_COLOR, 2)
                        cv2.putText(annotated_frame, "Eggs", (x1, y1 - 10), 
                                    cv2.FONT_HERSHEY_SIMPLEX, 0.8, self.EGGS_COLOR, 2)
                    
                    detection_info = {
                        "Number of eggs": len(egg_boxes),
                        "Frame": frame_count,
                        "Egg locations": [f"({x1},{y1},{x2},{y2})" for (x1,y1,x2,y2) in egg_boxes]
                    }
                    self.save_annotated_image(annotated_frame, "Eggs", frame_count, detection_info)
                
                # Smart cascaded gating: pass num_falcons=len(falcon_boxes)
                annotated_frame, mating_detected, eating_detected = process_mating_eating(
                    self, annotated_frame, frame_count, num_falcons=len(falcon_boxes)
                )
                
                current_event = ""
                if mating_detected:
                    current_event = "Mating"
                elif eating_detected:
                    current_event = "Eating"
                elif self.DETECT_EGGS and len(egg_boxes) > 0:
                    current_event = "Eggs"
                elif falcons_together and self.DETECT_FALCONS_TOGETHER:
                    current_event = "Falcons Together"
                else:
                    for entry in falcon_data:
                        if len(entry) == 6:
                            box, center, moving, logical_id, activity, _conf = entry
                        else:
                            box, center, moving, logical_id, activity = entry
                        if activity == 'FLYING' and self._confirmed_flying.get(logical_id, False):
                            current_event = "Falcon FLYING"
                            break
                        elif moving and self.DETECT_FALCON_MOVING:
                            current_event = f"Falcon {activity}"
                            break
                        elif self.DETECT_FALCON_STANDALONE and not moving:
                            if not current_event:
                                current_event = "Falcon"
                                
                self.overlay_ui(annotated_frame, current_event)

                if hasattr(self, "video_recorder") and self.video_recorder is not None:
                    self.video_recorder.update_frame(annotated_frame)

                try:
                    from config import settings
                    if getattr(settings, "LIVE_VIDEO_ENABLED", False):
                        win_title = f"Falcon AI - {self.room_name} ({self.device_id})"
                        cv2.imshow(win_title, annotated_frame)
                        if cv2.waitKey(1) & 0xFF == ord('q'):
                            break
                except Exception:
                    pass

                if self.file_report_manager is not None:
                    _now_t = time.time()
                    if _now_t - self._tracker_last_push >= self.TRACKER_PUSH_INTERVAL:
                        self._tracker_last_push = _now_t
                        _room_num = ""
                        if self.room_name:
                            for _part in self.room_name.replace('_', ' ').split():
                                if _part.isdigit():
                                    _room_num = _part
                                    break
                        if _room_num and _room_num != "000":
                            try:
                                print(f"[DEBUG] Periodic tracker push for room {_room_num}")
                                self.file_report_manager.push_update(
                                    room_id=_room_num,
                                    tracker_data=self._build_tracker_data(),
                                    detection_event=None,
                                )
                            except Exception as _te:
                                logger.error(f"[ERROR] Periodic tracker push failed: {_te}")

                if out is not None:
                    if VIDEO_COMPRESSION_ENABLED:
                        resized_frame = cv2.resize(annotated_frame, (VIDEO_COMPRESSION_WIDTH, VIDEO_COMPRESSION_HEIGHT))
                        out.write(resized_frame)
                    else:
                        out.write(annotated_frame)

                self.prev_falcon_centers = current_centers.copy()
                frame_count += 1
            
            logger.info(f"Processing complete! {frame_count} frames processed.")
            if output_video_path:
                logger.info(f"Output saved to: {output_video_path}")
            return output_video_path
            
        except Exception as e:
            logger.error(f"Error processing video: {e}")
            import traceback
            logger.error(traceback.format_exc())
            return None
            
        finally:
            unregister_video_capture(cap)
            cap.release()
            if hasattr(self, "video_recorder") and self.video_recorder is not None:
                try:
                    self.video_recorder.close()
                except Exception:
                    pass
            try:
                cv2.destroyAllWindows()
            except Exception:
                pass
            if out is not None:
                out.release()
                time.sleep(1)
                
    def process_stream(self, rtsp_url, username=None, password=None, output_video_path=None):
        """
        Process an RTSP stream to detect falcons and eggs using shared GPU models
        """
        self.rtsp_url = rtsp_url
        
        # Only use the legacy KSA/201-210 IP mapping when the caller (e.g. run_site.py
        # for the UAE site) has NOT already assigned the camera identity.
        _map_id, _map_room = get_room_info_from_rtsp(rtsp_url)
        if _map_id:
            self.device_id, self.room_name = _map_id, _map_room
        else:
            self.device_id = getattr(self, "device_id", None) or "unknown"
            self.room_name = getattr(self, "room_name", None) or "Unknown Location"
        logger.info(f"Camera identified as {self.device_id} in {self.room_name}")
        
        camera_id = self.device_id
        if self.room_name and "Room" in self.room_name:
            for part in self.room_name.split():
                if part.isdigit():
                    camera_id = part
                    break
        self.camera_logger = CameraLogger(camera_id, base_dir=self.output_dir)
        
        if self.falcon_model is None:
            logger.error("Falcon detection model not loaded, cannot process stream")
            return None
            
        if self.egg_model is None:
            logger.warning("Egg detection model not loaded, will use falcon model for egg detection")
        
        if username and password:
            parts = rtsp_url.split('://')
            if len(parts) == 2:
                rtsp_url = f"{parts[0]}://{username}:{password}@{parts[1]}"
            logger.info(f"Using authenticated RTSP URL")
        
        logger.info(f"Connecting to RTSP stream...")
        cap = cv2.VideoCapture(rtsp_url)
        register_video_capture(cap)
        if not cap.isOpened():
            unregister_video_capture(cap)
            logger.error(f"Failed to connect to RTSP stream")
            self.camera_logger.log_error(f"Failed to connect to RTSP stream")
            return None
            
        width = int(cap.get(cv2.CAP_PROP_FRAME_WIDTH))
        height = int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT))
        fps = cap.get(cv2.CAP_PROP_FPS)
        
        logger.info(f"Stream properties: {width}x{height}, {fps} fps")
        
        out = None
        if output_video_path:
            os.makedirs(os.path.dirname(output_video_path), exist_ok=True)
            if VIDEO_COMPRESSION_ENABLED:
                out = cv2.VideoWriter(
                    str(output_video_path),
                    cv2.VideoWriter_fourcc(*'mp4v'),
                    fps if fps > 0 else 30,
                    (VIDEO_COMPRESSION_WIDTH, VIDEO_COMPRESSION_HEIGHT)
                )
            else:
                out = cv2.VideoWriter(
                    str(output_video_path),
                    cv2.VideoWriter_fourcc(*'mp4v'),
                    fps if fps > 0 else 30,
                    (width, height)
                )
            if not out.isOpened():
                logger.error(f"Failed to create video writer with mp4v codec")
                return None
                
            active_video_writers.append((out, str(output_video_path)))
            logger.info(f"Recording detection results to: {output_video_path}")
        
        self.prev_falcon_centers = []
        self.frame_count = 0
        self._botsort_tracker = None
        
        try:
            logger.info("Starting falcon and egg detection on RTSP stream...")
            frame_count = 0
            window_frames = 0
            start_time = time.time()
            
            while not EMERGENCY_STOP_EVENT.is_set():
                ret, frame = cap.read()

                if not ret or frame is None:
                    if EMERGENCY_STOP_EVENT.is_set():
                        break
                    logger.warning("Failed to read frame from stream, attempting to reconnect...")
                    self.camera_logger.log_disconnected()
                    unregister_video_capture(cap)
                    cap.release()
                    time.sleep(2)
                    if EMERGENCY_STOP_EVENT.is_set():
                        break
                    cap = cv2.VideoCapture(rtsp_url)
                    register_video_capture(cap)
                    if not cap.isOpened():
                        logger.error("Failed to reconnect to stream, aborting")
                        self.camera_logger.log_error("Failed to reconnect to stream, aborting")
                        break
                    self.camera_logger.log_reconnected()
                    continue
                
                # Normalize stream frame to standard HD (1280x720)
                if frame.shape[1] != 1280 or frame.shape[0] != 720:
                    interp = cv2.INTER_AREA if (frame.shape[1] > 1280 or frame.shape[0] > 720) else cv2.INTER_LINEAR
                    frame = cv2.resize(frame, (1280, 720), interpolation=interp)
                
                # Log progress every 30 seconds
                current_time = time.time()
                if current_time - start_time >= 30:
                    logger.info(f"Stream processing: {window_frames} frames processed in the last 30 seconds")
                    start_time = current_time
                    window_frames = 0
                
                # Process frame with shared GPU falcon model & isolated per-camera BoT-SORT tracker
                falcon_result = self._track_falcons(frame)
                
                falcon_boxes_result = falcon_result.boxes
                current_centers = []
                falcon_data = []  # (box, center, moving, logical_id, activity, conf)
                falcon_boxes = []  # For the Falcons Together logic
                
                if falcon_boxes_result is not None and len(falcon_boxes_result):
                    boxes = falcon_boxes_result.xyxy.cpu().numpy().astype(int)
                    confs = falcon_boxes_result.conf.cpu().numpy()
                    ids   = (falcon_boxes_result.id.cpu().numpy().astype(int)
                             if falcon_boxes_result.id is not None
                             else [-1] * len(boxes))
                    
                    detections = sorted(zip(boxes, confs, ids, falcon_boxes_result), key=lambda x: x[1], reverse=True)[:2]
                    used_logical = {self.id_map[t] for _, _, t, _ in detections if t in self.id_map}
                    
                    for (x1, y1, x2, y2), conf, tid, original_box in detections:
                        if tid not in self.id_map:
                            if 1 not in used_logical:
                                self.id_map[tid] = 1
                            else:
                                self.id_map[tid] = 2
                            used_logical.add(self.id_map[tid])
                            self.trails[self.id_map[tid]] = []
                            self.falcon_states[self.id_map[tid]] = self._new_state()
                            
                        logical_id = self.id_map[tid]
                        cx, cy = (x1 + x2) // 2, (y1 + y2) // 2
                        bw, bh = x2 - x1, y2 - y1
                        
                        activity = self._classify_and_track(logical_id, self.falcon_states[logical_id], cx, cy, bw, bh)
                        activity, flying_dur = self._gate_flying_event(logical_id, activity, float(conf))
                        moving = (activity in ['MOVING', 'FLYING'])
                                
                        current_centers.append((cx, cy))
                        falcon_data.append(((x1, y1, x2, y2), (cx, cy), moving, logical_id, activity, float(conf)))
                        falcon_boxes.append(original_box)

                if self.file_report_manager is not None:
                    _n = len(falcon_data)
                    if _n >= 2:
                        self._current_parent_presence = "Both"
                    elif _n == 1:
                        _lid = falcon_data[0][3]
                        self._current_parent_presence = "Male_Only" if _lid == 1 else "Female_Only"
                    else:
                        self._current_parent_presence = "None"

                egg_boxes = []
                if self.DETECT_EGGS:
                    if self.egg_model is not None:
                        with GPU_INFERENCE_LOCK:
                            egg_result = self.egg_model(frame, device=str(self.device), conf=0.5, classes=self.EGG_MODEL_CLASS_IDS, verbose=False)[0]
                        egg_boxes_result = egg_result.boxes
                        if egg_boxes_result is not None:
                            for box in egg_boxes_result:
                                x1, y1, x2, y2 = box.xyxy[0].cpu().numpy().astype(int)
                                egg_boxes.append((x1, y1, x2, y2))
                    else:
                        with GPU_INFERENCE_LOCK:
                            orange_result = self.falcon_model(frame, device=str(self.device), conf=0.5, classes=self.EGG_ORANGE_CLASS_IDS, verbose=False)[0]
                        orange_boxes_result = orange_result.boxes
                        if orange_boxes_result is not None:
                            for box in orange_boxes_result:
                                class_id = int(box.cls[0].item())
                                if class_id in self.EGG_ORANGE_CLASS_IDS:
                                    x1, y1, x2, y2 = box.xyxy[0].cpu().numpy().astype(int)
                                    egg_boxes.append((x1, y1, x2, y2))
                
                falcons_together = False
                if len(falcon_boxes) >= 2:
                    for i in range(len(falcon_boxes)):
                        for j in range(i+1, len(falcon_boxes)):
                            center_i = self.get_box_center(falcon_boxes[i].xyxy[0].cpu().numpy())
                            center_j = self.get_box_center(falcon_boxes[j].xyxy[0].cpu().numpy())
                            distance = self.euclidean_distance(center_i, center_j)
                            if distance < self.FALCONS_TOGETHER_DISTANCE:
                                falcons_together = True
                                break
                        if falcons_together:
                            break
                
                annotated_frame = frame.copy()
                
                if falcons_together and self.DETECT_FALCONS_TOGETHER:
                    merged_box = None
                    for i in range(len(falcon_boxes)):
                        for j in range(i+1, len(falcon_boxes)):
                            center_i = self.get_box_center(falcon_boxes[i].xyxy[0].cpu().numpy())
                            center_j = self.get_box_center(falcon_boxes[j].xyxy[0].cpu().numpy())
                            distance = self.euclidean_distance(center_i, center_j)
                            
                            if distance < self.FALCONS_TOGETHER_DISTANCE:
                                box_i = falcon_data[i][0]
                                box_j = falcon_data[j][0]
                                merged_box = self.merge_boxes((box_i, center_i), (box_j, center_j))
                                
                                x_min, y_min, x_max, y_max = merged_box
                                cv2.rectangle(annotated_frame, 
                                              (int(x_min), int(y_min)), 
                                              (int(x_max), int(y_max)), 
                                              self.FALCON_COLOR_TOGETHER, 2)
                                cv2.putText(annotated_frame, 
                                            "Falcons Together", 
                                            (int(x_min), int(y_min) - 10), 
                                            cv2.FONT_HERSHEY_SIMPLEX, 0.8, 
                                            self.FALCON_COLOR_TOGETHER, 2)
                                break
                        if merged_box is not None:
                            break
                            
                    _fd_conf = {entry[3]: entry[5] for entry in falcon_data if len(entry) == 6}
                    _male_conf   = round(_fd_conf.get(1, 0.0) * 100, 1)
                    _female_conf = round(_fd_conf.get(2, 0.0) * 100, 1)
                    detection_info = {
                        "Number of falcons": len(falcon_boxes),
                        "Distance between falcons": f"{distance:.2f} pixels",
                        "Frame": frame_count,
                        "Location": f"x_min={int(x_min)}, y_min={int(y_min)}, x_max={int(x_max)}, y_max={int(y_max)}",
                        "Confidence Male": _male_conf,
                        "Confidence Female": _female_conf,
                        "Confidence": round((_male_conf + _female_conf) / max(1, sum(1 for v in [_male_conf, _female_conf] if v > 0)), 1)
                    }
                    self.save_annotated_image(annotated_frame, "Falcons Together", frame_count, detection_info)
                else:
                    self._draw_tracked_falcons(annotated_frame, falcon_data)

                    for entry in falcon_data:
                        if len(entry) == 6:
                            box, center, moving, logical_id, activity, conf = entry
                        else:
                            box, center, moving, logical_id, activity = entry
                            conf = None
                        x1, y1, x2, y2 = box

                        if activity == 'FLYING' and self._confirmed_flying.get(logical_id, False):
                            capture_key = (logical_id, 'FLYING')
                            last_frame = self.last_capture.get(capture_key, -self.CAPTURE_COOLDOWN)
                            if frame_count - last_frame >= self.CAPTURE_COOLDOWN:
                                self.last_capture[capture_key] = frame_count
                                gender_name, _ = self._GENDER_MAP.get(logical_id, (f'Falcon #{logical_id}', None))
                                fly_dur = self._current_flying_duration.get(logical_id, 0.0) or 0.0
                                detection_info = {
                                    "Timestamp": datetime.now().strftime("%Y-%m-%d %H:%M:%S"),
                                    "Object Class": "Falcon",
                                    "Logical ID": logical_id,
                                    "Tracking ID": logical_id,
                                    "Gender": gender_name,
                                    "Activity": "FLYING",
                                    "Event Type": "flying",
                                    "Confidence": f"{conf:.2%}" if conf else "N/A",
                                    "Duration": f"{fly_dur:.1f}s",
                                    "Position": f"({center[0]:.0f}, {center[1]:.0f})",
                                    "Frame": frame_count,
                                    "Location": f"x1={x1}, y1={y1}, x2={x2}, y2={y2}"
                                }
                                self.save_annotated_image(annotated_frame, "Moving",
                                                          frame_count, detection_info,
                                                          cx=center[0], cy=center[1])
                        elif moving and self.DETECT_FALCON_MOVING:
                            capture_key = (logical_id, activity)
                            last_frame = self.last_capture.get(capture_key, -self.CAPTURE_COOLDOWN)
                            if frame_count - last_frame >= self.CAPTURE_COOLDOWN:
                                self.last_capture[capture_key] = frame_count
                                gender_name, _ = self._GENDER_MAP.get(logical_id, (f'Falcon #{logical_id}', None))
                                detection_info = {
                                    "Logical ID": logical_id,
                                    "Gender": gender_name,
                                    "Activity": activity,
                                    "Confidence": f"{conf:.2%}" if conf else "N/A",
                                    "Position": f"({center[0]:.0f}, {center[1]:.0f})",
                                    "Frame": frame_count,
                                    "Location": f"x1={x1}, y1={y1}, x2={x2}, y2={y2}"
                                }
                                self.save_annotated_image(annotated_frame, "Falcon Moving",
                                                          frame_count, detection_info,
                                                          cx=center[0], cy=center[1])
                        elif self.DETECT_FALCON_STANDALONE and not moving:
                            capture_key = (logical_id, "STANDALONE")
                            last_frame = self.last_capture.get(capture_key, -self.CAPTURE_COOLDOWN)
                            if frame_count - last_frame >= self.CAPTURE_COOLDOWN:
                                self.last_capture[capture_key] = frame_count
                                gender_name, _ = self._GENDER_MAP.get(logical_id, (f'Falcon #{logical_id}', None))
                                detection_info = {
                                    "Logical ID": logical_id,
                                    "Gender": gender_name,
                                    "Confidence": f"{conf:.2%}" if conf else "N/A",
                                    "Position": f"({center[0]:.0f}, {center[1]:.0f})",
                                    "Frame": frame_count,
                                    "Location": f"x1={x1}, y1={y1}, x2={x2}, y2={y2}"
                                }
                                self.save_annotated_image(annotated_frame, "Falcon",
                                                          frame_count, detection_info,
                                                          cx=center[0], cy=center[1])
                
                if self.DETECT_EGGS and len(egg_boxes) > 0:
                    for (x1, y1, x2, y2) in egg_boxes:
                        cv2.rectangle(annotated_frame, (x1, y1), (x2, y2), self.EGGS_COLOR, 2)
                        cv2.putText(annotated_frame, "Eggs", (x1, y1 - 10), 
                                    cv2.FONT_HERSHEY_SIMPLEX, 0.8, self.EGGS_COLOR, 2)
                    
                    detection_info = {
                        "Number of eggs": len(egg_boxes),
                        "Frame": frame_count,
                        "Egg locations": [f"({x1},{y1},{x2},{y2})" for (x1,y1,x2,y2) in egg_boxes]
                    }
                    self.save_annotated_image(annotated_frame, "Eggs", frame_count, detection_info)
                
                # Smart cascaded gating: pass num_falcons=len(falcon_boxes)
                annotated_frame, mating_detected, eating_detected = process_mating_eating(
                    self, annotated_frame, frame_count, num_falcons=len(falcon_boxes)
                )
                
                current_event = ""
                if mating_detected:
                    current_event = "Mating"
                elif eating_detected:
                    current_event = "Eating"
                elif self.DETECT_EGGS and len(egg_boxes) > 0:
                    current_event = "Eggs"
                elif falcons_together and self.DETECT_FALCONS_TOGETHER:
                    current_event = "Falcons Together"
                else:
                    for entry in falcon_data:
                        if len(entry) == 6:
                            box, center, moving, logical_id, activity, _conf = entry
                        else:
                            box, center, moving, logical_id, activity = entry
                        if activity == 'FLYING' and self._confirmed_flying.get(logical_id, False):
                            current_event = "Falcon FLYING"
                            break
                        elif moving and self.DETECT_FALCON_MOVING:
                            current_event = f"Falcon {activity}"
                            break
                        elif self.DETECT_FALCON_STANDALONE and not moving:
                            if not current_event:
                                current_event = "Falcon"
                                
                self.overlay_ui(annotated_frame, current_event)

                if hasattr(self, "video_recorder") and self.video_recorder is not None:
                    self.video_recorder.update_frame(annotated_frame)

                try:
                    from config import settings
                    if getattr(settings, "LIVE_VIDEO_ENABLED", False):
                        win_title = f"Falcon AI - {self.room_name} ({self.device_id})"
                        cv2.imshow(win_title, annotated_frame)
                        if cv2.waitKey(1) & 0xFF == ord('q'):
                            break
                except Exception:
                    pass

                if self.file_report_manager is not None:
                    _now_t = time.time()
                    if _now_t - self._tracker_last_push >= self.TRACKER_PUSH_INTERVAL:
                        self._tracker_last_push = _now_t
                        _room_num = ""
                        if self.room_name:
                            for _part in self.room_name.replace('_', ' ').split():
                                if _part.isdigit():
                                    _room_num = _part
                                    break
                        if _room_num and _room_num != "000":
                            try:
                                print(f"[DEBUG] Periodic tracker push for room {_room_num}")
                                self.file_report_manager.push_update(
                                    room_id=_room_num,
                                    tracker_data=self._build_tracker_data(),
                                    detection_event=None,
                                )
                            except Exception as _te:
                                logger.error(f"[ERROR] Periodic tracker push failed: {_te}")

                if out is not None:
                    if VIDEO_COMPRESSION_ENABLED:
                        resized_frame = cv2.resize(annotated_frame, (VIDEO_COMPRESSION_WIDTH, VIDEO_COMPRESSION_HEIGHT))
                        out.write(resized_frame)
                    else:
                        out.write(annotated_frame)

                self.prev_falcon_centers = current_centers.copy()
                frame_count += 1
                self.frame_count = frame_count
                window_frames += 1
            
            logger.info("Stream processing ended")
            if output_video_path:
                logger.info(f"Output saved to: {output_video_path}")
            return output_video_path
            
        except Exception as e:
            logger.error(f"Error processing RTSP stream: {e}")
            self.camera_logger.log_error(f"Error processing RTSP stream: {e}")
            import traceback
            logger.error(traceback.format_exc())
            return False
            
        finally:
            unregister_video_capture(cap)
            cap.release()
            if hasattr(self, "video_recorder") and self.video_recorder is not None:
                try:
                    self.video_recorder.close()
                except Exception:
                    pass
            try:
                cv2.destroyAllWindows()
            except Exception:
                pass
            if out is not None:
                out.release()
                time.sleep(1)

    def overlay_ui(self, img, detection_event=""):
        """Draw logo and detection event matching bird_tracker.py style"""
        margin = 30
        target_h = 55

        ui_overlay.overlay_logo(img, _LOGO_PATH, margin=margin, max_height=target_h)

        if detection_event:
            dev_id = getattr(self, 'device_id', 'Camera')
            text = f"{dev_id} : {detection_event}"
            font = cv2.FONT_HERSHEY_SIMPLEX
            scale = 0.8
            thick = 2

            (tw, th), _ = cv2.getTextSize(text, font, scale, thick)
            h, w = img.shape[:2]

            x_pos = w - tw - margin
            y_pos = margin + (target_h // 2) + 8

            cv2.putText(img, text, (x_pos + 1, y_pos + 1), font, scale, (0, 0, 0), thick + 1, cv2.LINE_AA)
            cv2.putText(img, text, (x_pos, y_pos), font, scale, (255, 255, 255), thick, cv2.LINE_AA)
