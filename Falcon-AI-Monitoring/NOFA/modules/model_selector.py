"""
Automatic Hardware-Aware YOLO26 Model Selector
==============================================
Selects the most suitable YOLO model (Large vs Nano)
based on measured system hardware, VRAM, and user settings.
"""

import os
import logging
from pathlib import Path
from typing import Tuple, Dict, Any

from modules.system_inspector import get_system_hardware_info
from modules.gpu_utils import prefer_onnx_model_path

logger = logging.getLogger("ModelSelector")

def select_optimal_yolo_model(
    mode: str = "AUTO",
    large_model_path: str = None,
    nano_model_path: str = None,
    allow_fallback: bool = True
) -> Tuple[str, str, str]:
    """
    Evaluates hardware and selects the best YOLO model.

    Returns:
        (resolved_model_path, model_label, selection_reason)
    """
    hw_info = get_system_hardware_info()
    mode = mode.upper().strip()

    # Default file paths
    project_root = Path(__file__).resolve().parent.parent
    if not large_model_path:
        # Check local models/ and root models/
        candidates = [project_root / "models" / "yolo26l.pt", project_root.parent / "models" / "yolo26l.pt"]
        large_model_path = next((str(c) for c in candidates if c.is_file()), "models/yolo26l.pt")

    if not nano_model_path:
        candidates = [project_root / "models" / "yolo26n.pt", project_root.parent / "models" / "yolo26n.pt"]
        nano_model_path = next((str(c) for c in candidates if c.is_file()), "models/yolo26n.pt")

    large_model_path = prefer_onnx_model_path(large_model_path)
    nano_model_path = prefer_onnx_model_path(nano_model_path)

    large_exists = Path(large_model_path).is_file()
    nano_exists = Path(nano_model_path).is_file()

    selected_path = None
    selected_label = None
    reason = None

    if mode == "AUTO":
        # Decision: require GPU with at least 4.0 GB VRAM for Large
        if hw_info["gpu_available"] and hw_info["vram_total_gb"] >= 4.0 and large_exists:
            selected_path = large_model_path
            selected_label = "YOLO26 Large"
            reason = f"High-performance GPU detected ({hw_info['gpu_name']} with {hw_info['vram_total_gb']}GB VRAM). Large model selected for maximum accuracy."
        elif nano_exists:
            selected_path = nano_model_path
            selected_label = "YOLO26 Nano"
            if not hw_info["gpu_available"]:
                reason = "No supported CUDA GPU detected. Lightweight Nano model selected for responsive CPU inference."
            elif not large_exists:
                reason = "Large model file not found. Falling back to verified Nano model."
            else:
                reason = f"Available VRAM ({hw_info['vram_total_gb']}GB) is below 4GB threshold. Nano model selected to prevent out-of-memory."
        else:
            selected_path = large_model_path
            selected_label = "YOLO26 Large"
            reason = "Defaulting to Large model as fallback."

    elif mode == "LARGE":
        if large_exists:
            selected_path = large_model_path
            selected_label = "YOLO26 Large"
            reason = "User manual override set to LARGE."
        elif allow_fallback and nano_exists:
            selected_path = nano_model_path
            selected_label = "YOLO26 Nano"
            reason = "User requested LARGE, but file not found. Gracefully fell back to Nano."
        else:
            selected_path = large_model_path
            selected_label = "YOLO26 Large"
            reason = "User requested LARGE."

    elif mode == "NANO":
        if nano_exists:
            selected_path = nano_model_path
            selected_label = "YOLO26 Nano"
            reason = "User manual override set to NANO."
        elif allow_fallback and large_exists:
            selected_path = large_model_path
            selected_label = "YOLO26 Large"
            reason = "User requested NANO, but file not found. Fell back to Large."
        else:
            selected_path = nano_model_path
            selected_label = "YOLO26 Nano"
            reason = "User requested NANO."

    else:
        selected_path = large_model_path if large_exists else nano_model_path
        selected_label = "YOLO26 Large" if large_exists else "YOLO26 Nano"
        reason = f"Unrecognized mode '{mode}'. Defaulted to available model."

    # Pre-flight load verification
    if allow_fallback and selected_label == "YOLO26 Large":
        try:
            from ultralytics import YOLO
            _test_m = YOLO(selected_path)
        except Exception as e:
            logger.warning(f"Failed to pre-flight load Large model: {e}. Falling back to Nano.")
            if nano_exists:
                selected_path = nano_model_path
                selected_label = "YOLO26 Nano"
                reason = f"Large model load failed ({e}). Automatically recovered with Nano fallback."

    return selected_path, selected_label, reason
