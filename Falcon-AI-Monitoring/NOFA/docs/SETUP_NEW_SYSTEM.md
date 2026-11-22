# 🦅 Falcon Detection System — New System Setup Prompt

> **Copy and paste this entire prompt to your AI assistant (or run the batch/PowerShell scripts manually) on your new machine.**

---

## ONE-PROMPT SETUP (for AI Assistant)

```
I need to set up a Python environment for the Falcon Detection System on a new Windows machine.
Please do the following steps in order:

STEP 1 — Install Python 3.11 (if not already installed):
- Download from https://www.python.org/downloads/release/python-3119/
- Install with "Add Python to PATH" checked.

STEP 2 — Install ALL the following Python packages with these EXACT versions using pip:
Run this command exactly:

pip install blinker==1.9.0 certifi==2026.6.17 charset-normalizer==3.4.9 click==8.4.2 colorama==0.4.6 contourpy==1.3.3 cycler==0.12.1 ffmpeg-python==0.2.0 filelock==3.29.6 Flask==3.1.3 flask-cors==6.0.5 fonttools==4.63.0 fsspec==2026.6.0 future==1.0.0 idna==3.18 itsdangerous==2.2.0 Jinja2==3.1.6 kiwisolver==1.5.0 lap==0.5.13 loguru==0.7.3 MarkupSafe==3.0.3 matplotlib==3.11.0 mpmath==1.3.0 networkx==3.6.1 numpy==2.4.6 nvidia-ml-py==13.610.43 opencv-python==5.0.0.93 packaging==26.2 pathlib==1.0.1 pillow==12.3.0 polars==1.42.1 psutil==7.2.2 pyparsing==3.3.2 pytesseract==0.3.13 python-dateutil==2.9.0.post0 pywin32==312 PyYAML==6.0.3 requests==2.34.2 six==1.17.0 sympy==1.14.0 torch==2.12.1 torchvision==0.27.1 tqdm==4.68.4 typing_extensions==4.16.0 ultralytics==8.4.90 ultralytics-thop==2.0.20 urllib3==2.7.0 waitress==3.0.2 Werkzeug==3.1.8 win32_setctime==1.2.0

STEP 3 — If you have an NVIDIA GPU and want CUDA acceleration, install PyTorch with CUDA support instead:
  For CUDA 11.8:
    pip install torch==2.12.1 torchvision==0.27.1 --index-url https://download.pytorch.org/whl/cu118
  For CUDA 12.1:
    pip install torch==2.12.1 torchvision==0.27.1 --index-url https://download.pytorch.org/whl/cu121

STEP 4 — Install Tesseract OCR (for pytesseract):
- Download installer from: https://github.com/UB-Mannheim/tesseract/wiki
- Install and note the install path (e.g. C:\Program Files\Tesseract-OCR\tesseract.exe)
- Add Tesseract to your system PATH

STEP 5 — Install ffmpeg:
- Download from https://ffmpeg.org/download.html
- Extract and place ffmpeg.exe in your project folder OR add to system PATH

STEP 6 — Verify installation by running:
    python -c "import cv2, torch, ultralytics, flask, waitress, loguru, pytesseract; print('All packages OK')"

Done! The Falcon Detection System environment is ready.
```

---

## QUICK COPY-PASTE SCRIPTS

### Option A — Single pip install command (CMD / PowerShell)

```cmd
pip install blinker==1.9.0 certifi==2026.6.17 charset-normalizer==3.4.9 click==8.4.2 colorama==0.4.6 contourpy==1.3.3 cycler==0.12.1 ffmpeg-python==0.2.0 filelock==3.29.6 Flask==3.1.3 flask-cors==6.0.5 fonttools==4.63.0 fsspec==2026.6.0 future==1.0.0 idna==3.18 itsdangerous==2.2.0 Jinja2==3.1.6 kiwisolver==1.5.0 lap==0.5.13 loguru==0.7.3 MarkupSafe==3.0.3 matplotlib==3.11.0 mpmath==1.3.0 networkx==3.6.1 numpy==2.4.6 nvidia-ml-py==13.610.43 opencv-python==5.0.0.93 packaging==26.2 pathlib==1.0.1 pillow==12.3.0 polars==1.42.1 psutil==7.2.2 pyparsing==3.3.2 pytesseract==0.3.13 python-dateutil==2.9.0.post0 pywin32==312 PyYAML==6.0.3 requests==2.34.2 six==1.17.0 sympy==1.14.0 torch==2.12.1 torchvision==0.27.1 tqdm==4.68.4 typing_extensions==4.16.0 ultralytics==8.4.90 ultralytics-thop==2.0.20 urllib3==2.7.0 waitress==3.0.2 Werkzeug==3.1.8 win32_setctime==1.2.0
```

---

### Option B — requirements_exact.txt (save as file and run)

Create a file named `requirements_exact.txt` with this content, then run `pip install -r requirements_exact.txt`:

```
blinker==1.9.0
certifi==2026.6.17
charset-normalizer==3.4.9
click==8.4.2
colorama==0.4.6
contourpy==1.3.3
cycler==0.12.1
ffmpeg-python==0.2.0
filelock==3.29.6
Flask==3.1.3
flask-cors==6.0.5
fonttools==4.63.0
fsspec==2026.6.0
future==1.0.0
idna==3.18
itsdangerous==2.2.0
Jinja2==3.1.6
kiwisolver==1.5.0
lap==0.5.13
loguru==0.7.3
MarkupSafe==3.0.3
matplotlib==3.11.0
mpmath==1.3.0
networkx==3.6.1
numpy==2.4.6
nvidia-ml-py==13.610.43
opencv-python==5.0.0.93
packaging==26.2
pathlib==1.0.1
pillow==12.3.0
polars==1.42.1
psutil==7.2.2
pyparsing==3.3.2
pytesseract==0.3.13
python-dateutil==2.9.0.post0
pywin32==312
PyYAML==6.0.3
requests==2.34.2
six==1.17.0
sympy==1.14.0
torch==2.12.1
torchvision==0.27.1
tqdm==4.68.4
typing_extensions==4.16.0
ultralytics==8.4.90
ultralytics-thop==2.0.20
urllib3==2.7.0
waitress==3.0.2
Werkzeug==3.1.8
win32_setctime==1.2.0
```

---

## PACKAGE SUMMARY TABLE

| Package | Version | Purpose |
|---|---|---|
| Flask | 3.1.3 | Web API server |
| flask-cors | 6.0.5 | Cross-origin support |
| waitress | 3.0.2 | Production WSGI server |
| opencv-python | 5.0.0.93 | Camera & video processing |
| torch | 2.12.1 | Deep learning (YOLO) |
| torchvision | 0.27.1 | Vision utilities |
| ultralytics | 8.4.90 | YOLOv8/v11 models |
| numpy | 2.4.6 | Numerical computing |
| pillow | 12.3.0 | Image processing |
| pytesseract | 0.3.13 | OCR text recognition |
| ffmpeg-python | 0.2.0 | Video manipulation |
| loguru | 0.7.3 | Enhanced logging |
| psutil | 7.2.2 | System monitoring |
| tqdm | 4.68.4 | Progress bars |
| requests | 2.34.2 | HTTP requests |
| matplotlib | 3.11.0 | Visualization |
| pywin32 | 312 | Windows service support |
| python-dateutil | 2.9.0.post0 | Date/time handling |
| polars | 1.42.1 | Fast data processing |
| lap | 0.5.13 | Object tracking (SORT) |
| nvidia-ml-py | 13.610.43 | GPU monitoring |
| colorama | 0.4.6 | Colored terminal output |
| PyYAML | 6.0.3 | YAML config files |
| sympy | 1.14.0 | Symbolic math |
| networkx | 3.6.1 | Graph computations |

---

> WARNING: `pywin32` and `win32_setctime` are Windows-only. On Linux/Mac, remove them from the install command.
> NOTE: For GPU/CUDA support, reinstall `torch` and `torchvision` with the CUDA-specific index URL AFTER the base install.
