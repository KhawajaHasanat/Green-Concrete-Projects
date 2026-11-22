"""
Settings Manager for Falcon AI Control Center
=============================================
Safely reads and updates switches, timers, and recording toggles
directly in config/settings.py while preserving comments and structure.
"""

import re
from pathlib import Path
from typing import Dict, Any

SETTINGS_FILE = Path(__file__).resolve().parent.parent / "config" / "settings.py"

MANAGED_BOOLEAN_KEYS = [
    "LIVE_VIDEO_ENABLED",
    "VIDEO_RECORDING_ENABLED",
    "CONTINUOUS_RECORDING",
    "EVENT_BASED_RECORDING",
    "RECORD_EATING",
    "RECORD_MOVING",
    "RECORD_TOGETHER",
    "RECORD_MATING",
    "RECORD_EGGS",
    "SAVE_DETECTION_ANNOTATIONS",
    "SAVE_RAW_VIDEO",
    "DETECTION_IMAGES_ENABLED",
    "SAVE_DETECTION_IMAGES",
    "EXTERNAL_IMAGE_ACCESS",
]

MANAGED_INT_KEYS = [
    "PRE_EVENT_SECONDS",
    "POST_EVENT_SECONDS",
    "EVENT_DEBOUNCE_SECONDS",
]

def get_current_settings() -> Dict[str, Any]:
    """Reads current settings values directly from settings.py."""
    if not SETTINGS_FILE.is_file():
        return {}

    content = SETTINGS_FILE.read_text(encoding="utf-8")
    settings_dict = {}

    for key in MANAGED_BOOLEAN_KEYS:
        match = re.search(rf'^{key}\s*:\s*bool\s*=\s*(True|False)', content, re.MULTILINE)
        if not match:
            match = re.search(rf'^{key}\s*=\s*(True|False)', content, re.MULTILINE)
        if match:
            settings_dict[key] = (match.group(1) == "True")

    for key in MANAGED_INT_KEYS:
        match = re.search(rf'^{key}\s*:\s*int\s*=\s*(\d+)', content, re.MULTILINE)
        if not match:
            match = re.search(rf'^{key}\s*=\s*(\d+)', content, re.MULTILINE)
        if match:
            settings_dict[key] = int(match.group(1))

    return settings_dict

def update_settings(updates: Dict[str, Any]) -> bool:
    """Updates specified keys in config/settings.py in-place preserving formatting."""
    if not SETTINGS_FILE.is_file():
        return False

    content = SETTINGS_FILE.read_text(encoding="utf-8")

    for key, val in updates.items():
        if key in MANAGED_BOOLEAN_KEYS:
            bool_str = "True" if val else "False"
            pattern = rf'^({key}\s*(?::\s*bool\s*)?=\s*)(True|False)'
            if re.search(pattern, content, re.MULTILINE):
                content = re.sub(pattern, rf'\g<1>{bool_str}', content, flags=re.MULTILINE)
        elif key in MANAGED_INT_KEYS:
            try:
                int_val = int(val)
                pattern = rf'^({key}\s*(?::\s*int\s*)?=\s*)(\d+)'
                if re.search(pattern, content, re.MULTILINE):
                    content = re.sub(pattern, rf'\g<1>{int_val}', content, flags=re.MULTILINE)
            except (ValueError, TypeError):
                pass

    SETTINGS_FILE.write_text(content, encoding="utf-8")
    return True

# Baseline default configuration: Images Only without video recording
DEFAULT_SETTINGS: Dict[str, Any] = {
    # 1. Live Video Viewing
    "LIVE_VIDEO_ENABLED": False,
    # 2. Video Recording Controls (Default OFF)
    "VIDEO_RECORDING_ENABLED": False,
    "CONTINUOUS_RECORDING": False,
    "EVENT_BASED_RECORDING": False,
    "RECORD_EATING": False,
    "RECORD_MOVING": False,
    "RECORD_TOGETHER": False,
    "RECORD_MATING": False,
    "RECORD_EGGS": False,
    "SAVE_DETECTION_ANNOTATIONS": True,
    "SAVE_RAW_VIDEO": False,
    # 3. Detection Images (Default ON - Pure Images Evidence Mode)
    "DETECTION_IMAGES_ENABLED": True,
    "SAVE_DETECTION_IMAGES": True,
    "EXTERNAL_IMAGE_ACCESS": True,
    # Event Buffers
    "PRE_EVENT_SECONDS": 5,
    "POST_EVENT_SECONDS": 10,
    "EVENT_DEBOUNCE_SECONDS": 15,
}

def restore_default_settings() -> bool:
    """Restores all settings to the baseline images-only configuration (no video recording)."""
    return update_settings(DEFAULT_SETTINGS)
