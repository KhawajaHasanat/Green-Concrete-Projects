import sys
import os
import subprocess

# Set UTF-8 encoding for standard output
if sys.platform == "win32":
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
        sys.stderr.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass

import torch

print("=" * 60)
print("GPU / CUDA DIAGNOSTIC REPORT")
print("=" * 60)

print(f"\nPyTorch Version: {torch.__version__}")
print(f"PyTorch CUDA Built-in Version: {torch.version.cuda}")
print(f"CUDA Available: {torch.cuda.is_available()}")
print(f"GPU Count: {torch.cuda.device_count()}")

if torch.cuda.is_available():
    device_id = 0
    gpu_name = torch.cuda.get_device_name(device_id)
    props = torch.cuda.get_device_properties(device_id)
    total_mem = props.total_memory / (1024**3)
    capability = torch.cuda.get_device_capability(device_id)
    print(f"\n--- GPU Hardware Details ---")
    print(f"  Device Name: {gpu_name}")
    print(f"  Total VRAM: {total_mem:.2f} GB")
    print(f"  Compute Capability: {capability[0]}.{capability[1]}")
    
    # Run a quick test tensor calculation on GPU
    try:
        t = torch.randn(100, 100, device="cuda")
        out = (t @ t).sum()
        print(f"  CUDA Tensor Compute Test: PASSED (result={out.item():.2f})")
    except Exception as e:
        print(f"  CUDA Tensor Compute Test: FAILED ({e})")

print("\n--- NVIDIA Driver Status ---")
try:
    res = subprocess.run(["nvidia-smi", "--query-gpu=name,driver_version,memory.total,memory.free", "--format=csv,noheader"], capture_output=True, text=True)
    if res.returncode == 0:
        print(f"  NVIDIA-SMI detected GPU: {res.stdout.strip()}")
    else:
        print(f"  nvidia-smi returned code {res.returncode}")
except Exception as e:
    print(f"  nvidia-smi execution error: {e}")

print("\n--- Python Environment ---")
print(f"  Python executable: {sys.executable}")
print(f"  Virtual env: {os.environ.get('VIRTUAL_ENV', 'None')}")

print("\n" + "=" * 60)
print("CONCLUSION")
print("=" * 60)
if torch.cuda.is_available():
    print(f"[OK] GPU is ACTIVE and AVAILABLE: {torch.cuda.get_device_name(0)}")
    print("All YOLO models will automatically run on the GPU.")
else:
    print("[FAIL] GPU is NOT available to PyTorch. System will fall back to CPU.")
print("=" * 60)
