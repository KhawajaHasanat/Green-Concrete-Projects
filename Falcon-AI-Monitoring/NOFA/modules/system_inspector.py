"""
Universal System Inspector & Diagnostic Module
===============================================
Inspects hardware, software, libraries, and model integrity
before launching the detection engine.
"""

import os
import sys
import platform
import shutil
from pathlib import Path
from typing import Dict, Any

try:
    import psutil
except ImportError:
    psutil = None

def get_system_hardware_info() -> Dict[str, Any]:
    """Inspects OS, CPU, RAM, Disk, and GPU capabilities."""
    info: Dict[str, Any] = {
        "os_name": f"{platform.system()} {platform.release()} ({platform.architecture()[0]})",
        "python_version": platform.python_version(),
        "cpu_name": platform.processor() or "Generic CPU",
        "cpu_cores": os.cpu_count() or 1,
        "ram_total_gb": 0.0,
        "ram_available_gb": 0.0,
        "disk_free_gb": 0.0,
        "gpu_available": False,
        "gpu_name": "None (CPU Inference)",
        "vram_total_gb": 0.0,
        "vram_free_gb": 0.0,
        "cuda_version": "N/A",
        "pytorch_version": "N/A",
    }

    # RAM Info
    if psutil:
        try:
            mem = psutil.virtual_memory()
            info["ram_total_gb"] = round(mem.total / (1024**3), 2)
            info["ram_available_gb"] = round(mem.available / (1024**3), 2)
        except Exception:
            pass

    # Disk Info
    try:
        usage = shutil.disk_usage(".")
        info["disk_free_gb"] = round(usage.free / (1024**3), 2)
    except Exception:
        pass

    # PyTorch & GPU Info (CUDA or DirectML)
    try:
        import torch
        info["pytorch_version"] = torch.__version__
        if torch.cuda.is_available():
            info["gpu_available"] = True
            info["gpu_name"] = torch.cuda.get_device_name(0)
            info["cuda_version"] = torch.version.cuda or "Built-in"
            total_vram = torch.cuda.get_device_properties(0).total_memory
            reserved_vram = torch.cuda.memory_reserved(0)
            allocated_vram = torch.cuda.memory_allocated(0)
            info["vram_total_gb"] = round(total_vram / (1024**3), 2)
            info["vram_free_gb"] = round((total_vram - reserved_vram) / (1024**3), 2)
        else:
            from modules.gpu_utils import detect_directml_gpu, enable_directml_for_ultralytics
            dml_ok, dml_name, dml_vram, ort_ver = detect_directml_gpu()
            if dml_ok:
                enable_directml_for_ultralytics()
                info["gpu_available"] = True
                info["gpu_name"] = f"{dml_name} (DirectML)"
                info["cuda_version"] = f"DirectML (ORT {ort_ver})"
                info["vram_total_gb"] = dml_vram
                info["vram_free_gb"] = dml_vram
    except ImportError:
        pass

    return info

def check_dependencies() -> Dict[str, bool]:
    """Verifies that essential runtime libraries are present."""
    required = ["torch", "ultralytics", "cv2", "numpy", "PIL"]
    results = {}
    for pkg in required:
        try:
            __import__(pkg)
            results[pkg] = True
        except ImportError:
            results[pkg] = False
    return results

def check_model_files(models_dir: Path) -> Dict[str, bool]:
    """Checks presence of required model weight files."""
    models_to_check = [
        "yolo26l.pt",
        "yolo26n.pt",
        "best100.pt",
        "couple100best.pt",
        "Eatingbest100.pt"
    ]
    status = {}
    for m in models_to_check:
        p = models_dir / m
        # Also check parent models dir
        alt = models_dir.parent / "models" / m
        status[m] = p.is_file() or alt.is_file()
    return status

def print_system_startup_report(
    hw: Dict[str, Any],
    deps: Dict[str, bool],
    model_mode: str,
    selected_model_name: str,
    selection_reason: str,
    feature_flags: Dict[str, bool] = None
) -> None:
    """Prints a user-friendly, professional System Readiness Report banner."""
    sep = "=" * 68
    print("\n" + sep)
    print("         SYSTEM STARTUP CHECK & HARDWARE INSPECTION REPORT")
    print(sep)
    print(f" Operating System  : {hw['os_name']}")
    print(f" Python Version    : {hw['python_version']} (PyTorch: {hw['pytorch_version']})")
    print(f" CPU Cores / Model : {hw['cpu_cores']} Cores ({hw['cpu_name'][:30]})")
    print(f" System RAM        : {hw['ram_available_gb']} GB available / {hw['ram_total_gb']} GB total")
    print(f" Storage Headroom  : {hw['disk_free_gb']} GB free")
    
    if hw["gpu_available"]:
        print(f" GPU Device        : {hw['gpu_name']}")
        print(f" GPU Memory (VRAM) : {hw['vram_free_gb']} GB free / {hw['vram_total_gb']} GB total (CUDA {hw['cuda_version']})")
    else:
        print(" GPU Acceleration : NOT DETECTED (CPU Fallback Mode Active)")

    print("-" * 68)
    dep_ok = all(deps.values())
    print(f" Dependencies Check: {'PASSED' if dep_ok else 'WARNING (Missing components)'}")
    if not dep_ok:
        missing = [k for k, v in deps.items() if not v]
        print(f"   Missing libraries: {', '.join(missing)}")

    print(f" YOLO Mode         : {model_mode}")
    print(f" Selected Model    : {selected_model_name}")
    print(f" Selection Reason  : {selection_reason}")

    if feature_flags:
        print("-" * 68)
        print(" Active Feature Switches:")
        print(f"   Live Video Display : {'ENABLED' if feature_flags.get('LIVE_VIDEO_ENABLED') else 'DISABLED (Silent)'}")
        print(f"   Video Recording    : {'ENABLED' if feature_flags.get('VIDEO_RECORDING_ENABLED') else 'DISABLED'}")
        print(f"   Event Recording    : {'ENABLED' if feature_flags.get('EVENT_BASED_RECORDING') else 'DISABLED'}")
        print(f"   Detection Images   : {'ENABLED' if feature_flags.get('SAVE_DETECTION_IMAGES') else 'DISABLED'}")

    print(sep)
    print(" DETECTION ENGINE STATUS : READY")
    print(sep + "\n")
