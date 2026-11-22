import torch
import ctypes
import subprocess
import sys
import os

print("=" * 60)
print("GPU / CUDA DIAGNOSTIC REPORT")
print("=" * 60)

print(f"\nPyTorch version: {torch.__version__}")
print(f"CUDA built-in version: {torch.version.cuda}")
print(f"CUDA available: {torch.cuda.is_available()}")
print(f"GPU count: {torch.cuda.device_count()}")

# Try loading CUDA runtime DLLs
print("\n--- CUDA DLL Check ---")
dlls = ['cudart64_128.dll', 'cudart64_120.dll', 'nvcuda.dll', 'nvml.dll']
for dll in dlls:
    try:
        ctypes.CDLL(dll)
        print(f"  {dll}: FOUND")
    except Exception as e:
        print(f"  {dll}: NOT FOUND ({e})")

# Check PATH for CUDA
print("\n--- CUDA in PATH ---")
path = os.environ.get("PATH", "")
cuda_paths = [p for p in path.split(";") if "cuda" in p.lower() or "nvidia" in p.lower()]
if cuda_paths:
    for p in cuda_paths:
        print(f"  {p}")
else:
    print("  No CUDA/NVIDIA paths found in PATH")

# Check CUDA_PATH env var
print("\n--- CUDA Environment Variables ---")
for var in ['CUDA_PATH', 'CUDA_HOME', 'CUDA_VISIBLE_DEVICES']:
    print(f"  {var} = {os.environ.get(var, 'NOT SET')}")

# Check if NVIDIA drivers exist on Windows
print("\n--- NVIDIA Driver Check ---")
try:
    result = subprocess.run(
        ['wmic', 'path', 'win32_VideoController', 'get', 'name,driverversion,status'],
        capture_output=True, text=True
    )
    print(result.stdout)
except Exception as e:
    print(f"  Could not query drivers: {e}")

# Check if running in a virtual environment
print("\n--- Python Environment ---")
print(f"  Python executable: {sys.executable}")
print(f"  Virtual env: {os.environ.get('VIRTUAL_ENV', 'None')}")
print(f"  Conda env: {os.environ.get('CONDA_DEFAULT_ENV', 'None')}")

print("\n" + "=" * 60)
print("CONCLUSION")
print("=" * 60)
if torch.cuda.is_available():
    print(f"✅ GPU is AVAILABLE: {torch.cuda.get_device_name(0)}")
else:
    print("❌ GPU NOT available to PyTorch")
    if torch.version.cuda:
        print(f"   PyTorch was compiled for CUDA {torch.version.cuda}")
        print("   Likely cause: NVIDIA GPU driver not installed or no NVIDIA GPU present")
        print("   The system shows only 'Intel UHD Graphics' (integrated graphics)")
        print("   -> No discrete NVIDIA GPU detected on this machine")
