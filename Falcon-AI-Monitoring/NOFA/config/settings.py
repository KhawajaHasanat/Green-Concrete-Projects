"""
Centralized Configuration for Falcon AI Monitoring System (VCL-1.2 KSA)
=======================================================================
All user-facing switches, hardware parameters, model selections,
recording controls, and image generation settings are located here.
Modify this file to customize system behavior without altering code.
"""

import os
from pathlib import Path

# ── Project Directory Roots ───────────────────────────────────────────────────
CONFIG_DIR = Path(__file__).resolve().parent
PROJECT_ROOT = CONFIG_DIR.parent

# ── Subdirectories ────────────────────────────────────────────────────────────
MODELS_DIR = PROJECT_ROOT / "models"
if not MODELS_DIR.exists():
    MODELS_DIR = PROJECT_ROOT.parent / "models"

DATA_DIR = PROJECT_ROOT / "data"
BRANDING_DIR = DATA_DIR / "branding"
LOGS_DIR = PROJECT_ROOT / "logs"
OUTPUT_DIR = PROJECT_ROOT / "test_output"

# ==============================================================================
# 1. LIVE VIDEO VIEWING & DISPLAY CONTROLS
# ==============================================================================
# Set to True to display interactive OpenCV window with labels and boxes.
# Set to False to run completely headless in the background (uses less CPU/GPU).
LIVE_VIDEO_ENABLED: bool = False

# ==============================================================================
# 2. VIDEO RECORDING CONTROLS
# ==============================================================================
# Master switch for all video file creation.
VIDEO_RECORDING_ENABLED: bool = False

# Recording Modes
CONTINUOUS_RECORDING: bool = False   # True = continuous 24/7 video segmenting
EVENT_BASED_RECORDING: bool = False   # True = record clips when AI events occur

# Granular Event Recording Toggles (Enable/Disable per behavior)
RECORD_EATING: bool = False           # Record feeding behavior
RECORD_MOVING: bool = False           # Record flight and movement
RECORD_TOGETHER: bool = False         # Record pair proximity ("Falcons Together")
RECORD_MATING: bool = False           # Record courtship & copulation
RECORD_EGGS: bool = False             # Record egg incubation events

# Event-Based Buffer Timers
PRE_EVENT_SECONDS: int = 5           # Buffer duration captured BEFORE the event starts
POST_EVENT_SECONDS: int = 10         # Buffer duration captured AFTER the event ends
EVENT_DEBOUNCE_SECONDS: int = 15     # Merge continuous event frames into one clip

# Video Output Customization
SAVE_DETECTION_ANNOTATIONS: bool = True # Burn bounding boxes and telemetry into video
SAVE_RAW_VIDEO: bool = False            # Save unmodified camera feed
ALL_ROOM_VIDEOS_FOLDER = OUTPUT_DIR / "All Room Detection Videos"
RECORDINGS_OUTPUT_FOLDER: str = str(ALL_ROOM_VIDEOS_FOLDER)

# ==============================================================================
# 3. DETECTION IMAGES (INDEPENDENT OF DASHBOARD)
# ==============================================================================
# Master switch for saving static JPEG detection evidence.
DETECTION_IMAGES_ENABLED: bool = True
SAVE_DETECTION_IMAGES: bool = True
EXTERNAL_IMAGE_ACCESS: bool = True

# Output location for pure detection images
IMAGE_OUTPUT_FOLDER: str = "detections/images"

# ==============================================================================
# 4. HARDWARE-AWARE YOLO26 MODEL CONFIGURATION
# ==============================================================================
# Selection mode: "AUTO", "LARGE", or "NANO"
YOLO_MODEL_MODE: str = "AUTO"
AUTO_MODEL_SELECTION: bool = True

# Fallback Configuration
ALLOW_MODEL_FALLBACK: bool = True
FALLBACK_MODEL: str = "NANO"

# Hardware Preference
PREFER_GPU: bool = True
ALLOW_CPU_FALLBACK: bool = True

# Model Path Resolver
def resolve_model(filename: str, fallback_filename: str = None) -> str:
    """Finds model path checking local models/ first, then parent models/.
    If running on DirectML GPU (no CUDA), automatically prefers the .onnx equivalent when present.
    """
    candidates = [
        MODELS_DIR / filename,
        PROJECT_ROOT / "models" / filename,
        PROJECT_ROOT.parent / "models" / filename,
        PROJECT_ROOT / filename
    ]
    resolved = None
    for candidate in candidates:
        if candidate.is_file():
            resolved = candidate
            break
    if resolved is None and fallback_filename:
        fallback_candidates = [
            MODELS_DIR / fallback_filename,
            PROJECT_ROOT / "models" / fallback_filename,
            PROJECT_ROOT.parent / "models" / fallback_filename,
            PROJECT_ROOT / fallback_filename
        ]
        for candidate in fallback_candidates:
            if candidate.is_file():
                resolved = candidate
                break
    if resolved is None:
        resolved = MODELS_DIR / filename

    try:
        from modules.gpu_utils import prefer_onnx_model_path
        return prefer_onnx_model_path(str(resolved))
    except Exception:
        return str(resolved)

# Model file paths
YOLO_LARGE_MODEL = resolve_model("yolo26l.pt", "yolo11l.pt")
YOLO_NANO_MODEL  = resolve_model("yolo26n.pt")
EGG_MODEL_PATH   = resolve_model("best100.pt")
MATING_MODEL_PATH= resolve_model("couple100best.pt")
EATING_MODEL_PATH= resolve_model("Eatingbest100.pt")

# Active falcon model dynamically resolved by model_selector (or default large)
FALCON_MODEL_PATH = YOLO_LARGE_MODEL

# ==============================================================================
# 5. DATA & BIOLOGICAL RECORDS
# ==============================================================================
def resolve_data_file(filename: str) -> str:
    candidates = [
        DATA_DIR / filename,
        PROJECT_ROOT / "data" / filename,
        PROJECT_ROOT.parent / "data" / filename,
        PROJECT_ROOT / filename
    ]
    for candidate in candidates:
        if candidate.is_file():
            return str(candidate)
    return str(DATA_DIR / filename)

FALCON_PROFILE_XLSX = resolve_data_file("Falcon Profile.xlsx")

def resolve_logo(filename: str = "Binjarra-Falcon-Logo.png") -> str:
    candidates = [
        BRANDING_DIR / filename,
        DATA_DIR / "branding" / filename,
        PROJECT_ROOT / "data" / "branding" / filename,
        PROJECT_ROOT / filename
    ]
    for candidate in candidates:
        if candidate.is_file():
            return str(candidate)
    return str(BRANDING_DIR / filename)

LOGO_PATH = resolve_logo()

# ==============================================================================
# 6. DETECTION THRESHOLDS & BEHAVIOR
# ==============================================================================
FALCON_CONF_THRESHOLD: float = 0.35
FLYING_CONF_THRESHOLD: float = 0.70
FLYING_DURATION_MIN_SECS: float = 2.0
FALCONS_TOGETHER_DISTANCE_PX: float = 200.0

# ==============================================================================
# 7. STORAGE CIRCULAR BUFFER LIMITS
# ==============================================================================
LIMIT_PER_CATEGORY: int = 50
LIMIT_PER_CAMERA_ALL: int = 100
LIMIT_FACILITY_CENTRALIZED: int = 400

# ==============================================================================
# 8. ACTIVE MONITORED ROOMS & RTSP SETTINGS
# ==============================================================================
RTSP_USERNAME: str = "admin"
RTSP_PASSWORD: str = "admin1234"
RTSP_PORT: int = 554
RTSP_CHANNEL_PATH: str = "Streaming/Channels/1"

def build_rtsp_url(ip: str, username: str = None, password: str = None) -> str:
    user = username or RTSP_USERNAME
    pwd = password or RTSP_PASSWORD
    return f"rtsp://{user}:{pwd}@{ip}/{RTSP_CHANNEL_PATH}"

# Active monitored rooms (Rooms 01 to 40 for Block A)
ACTIVE_ROOMS = [f"{i:02d}" for i in range(1, 41)]

