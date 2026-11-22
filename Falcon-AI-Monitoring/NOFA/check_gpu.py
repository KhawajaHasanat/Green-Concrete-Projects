import torch
import ctypes
import subprocess
import sys
import os

if sys.platform == "win32":
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
        sys.stderr.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass

from modules.gpu_utils import detect_directml_gpu, GPUManager

print("=" * 60)
print("GPU / CUDA / DIRECTML DIAGNOSTIC REPORT")
print("=" * 60)

print(f"\nPyTorch version: {torch.__version__}")
print(f"CUDA built-in version: {torch.version.cuda}")
print(f"CUDA available: {torch.cuda.is_available()}")
print(f"CUDA GPU count: {torch.cuda.device_count()}")

dml_ok, dml_name, dml_vram, ort_ver = detect_directml_gpu()
print(f"\n--- DirectML / ONNX Runtime GPU Check ---")
print(f"  ONNX Runtime version: {ort_ver}")
print(f"  DirectML (DmlExecutionProvider) available: {dml_ok}")
if dml_ok:
    print(f"  DirectML GPU Device: {dml_name}")
    print(f"  DirectML GPU VRAM: {dml_vram} GB")

# Check if running in a virtual environment
print("\n--- Python Environment ---")
print(f"  Python executable: {sys.executable}")
print(f"  Virtual env: {os.environ.get('VIRTUAL_ENV', 'None')}")
print(f"  Conda env: {os.environ.get('CONDA_DEFAULT_ENV', 'None')}")

print("\n" + "=" * 60)
print("CONCLUSION")
print("=" * 60)
if torch.cuda.is_available():
    print(f"[OK] NVIDIA CUDA GPU is AVAILABLE: {torch.cuda.get_device_name(0)}")
elif dml_ok:
    gm = GPUManager()
    print(f"[OK] AMD/DirectML GPU is AVAILABLE & ACTIVE: {gm.get_device_name()} ({dml_vram} GB VRAM)")
    print("     All YOLO models (.onnx) are configured to run on DmlExecutionProvider (GPU).")
else:
    print("[X] GPU NOT available to PyTorch or ONNX Runtime")

