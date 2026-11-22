"""
NOFA Server Deployment Backup Generator
Creates a clean, complete, production-ready backup ZIP for deployment on the NOFA server.
"""

import os
import sys
import time
import zipfile
from pathlib import Path
from datetime import datetime

PROJECT_ROOT = Path(__file__).resolve().parent.parent
OUTPUT_DIR = PROJECT_ROOT.parent  # C:\Project\Falcon_Backend_Backup\NOFA

EXCLUDE_DIRS = {
    '__pycache__',
    '.git',
    '.venv',
    'venv',
    'service_venv',
    'env',
    'node_modules',
    '.pytest_cache',
    '.vscode',
    '.idea',
    'test_output',
    'detections',
    'logs',
    'archive'
}

EXCLUDE_EXTENSIONS = {
    '.pyc',
    '.pyo',
    '.pyd',
    '.tmp',
    '.log'
}

EXCLUDE_FILES = {
    'counter.json',
    'path_diagnostics.log'
}

def create_backup():
    timestamp = datetime.now().strftime("%Y%m%d_%H%M%S")
    zip_name = f"Falcon_AI_Monitoring_Deployment_NOFA_Backup_{timestamp}.zip"
    zip_path = OUTPUT_DIR / zip_name

    print("=" * 78)
    print("      FALCON AI MONITORING - NOFA SERVER DEPLOYMENT BACKUP GENERATOR")
    print("=" * 78)
    print(f"Source Directory : {PROJECT_ROOT}")
    print(f"Target Zip File  : {zip_path}")
    print(f"Start Timestamp  : {timestamp}")
    print("-" * 78)

    info_content = f"""================================================================================
FALCON AI AVIARY MONITORING SYSTEM - NOFA PRODUCTION BACKUP
================================================================================
Generated Timestamp: {datetime.now().strftime("%Y-%m-%d %H:%M:%S")}
Source Project Path: {PROJECT_ROOT}
Target Environment : NOFA Production Server
Facility Scope     : Block A (Rooms 01 to 40 + Catching Room + Hanger PTZ)
Camera Deployment  : 82 RTSP IP Cameras (Credentials: admin / admin1234)

CORE COMPONENTS INCLUDED:
1. AI Models:
   - models/yolo11l.pt / .onnx (Falcon detection)
   - models/best100.pt / .onnx (Egg detection)
   - models/couple100best.pt / .onnx (Mating behavior)
   - models/Eatingbest100.pt / .onnx (Eating behavior)
   - models/yolo26l.pt, yolo26n.pt

2. NOFA Dashboards & Falcon Profiles:
   - All 40 Room Dashboards in 'NOFA Dashboard/All Dashboard images'
   - Falcon Avatar Profiles in 'NOFA Dashboard/Room 1' through 'Room 40'
   - Data Profile: 'data/Falcon Profile.xlsx'
   - Branding: 'data/branding/Binjarra-Falcon-Logo.png'

3. Multi-Room Automated Launchers:
   - autoRoom01-40.bat (Full 40-room launcher with interactive log viewer)
   - autoRoom01-40_simple.bat (High-speed console launcher)
   - autoRoom201-210.bat / autoRoom201-210_simple.bat (Backward compatibility forwarders)
   - run.bat (Production monitoring launcher)
   - Falcon_Control_Center.bat / .vbs (Web Control Center UI)

4. Configuration & Mappings:
   - config/cameras.json (Full 82-camera RTSP configuration for Block A)
   - config/settings.py (Thresholds, circular buffer limits, active rooms 01-40)

5. Web UI:
   - ui/index.html (Single-page real-time control room dashboard)

================================================================================
DEPLOYMENT INSTRUCTIONS FOR NOFA SERVER:
================================================================================
1. Transfer this ZIP to the NOFA server and extract to:
   C:\\Falcon_AI_Monitoring_Deployment_NOFA (or any preferred folder).

2. If Python / CUDA environment is needed on a fresh machine:
   Run: scripts\\setup_clean_environment.bat
   or:  scripts\\install_cuda_dependencies.bat

3. To launch complete 40-room monitoring:
   Double-click: autoRoom01-40.bat (or run.bat)

4. To launch the Web Control Center:
   Double-click: Falcon_Control_Center.bat
   Open browser at: http://localhost:5000

5. To test a single room:
   python main.py --room 01
================================================================================
"""

    total_files = 0
    total_uncompressed_bytes = 0

    print("Gathering files and compiling backup archive...")
    start_time = time.time()

    with zipfile.ZipFile(zip_path, 'w', zipfile.ZIP_DEFLATED, compresslevel=6) as z:
        # 1. Add BACKUP_INFO.txt
        z.writestr("BACKUP_INFO.txt", info_content)
        total_files += 1

        # 2. Add placeholder directories for logs and test_output
        z.writestr("logs/camera_logs/.keep", "")
        z.writestr("logs/system/.keep", "")
        z.writestr("test_output/.keep", "")
        total_files += 3

        # 3. Walk through project files
        for root, dirs, files in os.walk(PROJECT_ROOT):
            # Prune excluded dirs
            dirs[:] = [d for d in dirs if d not in EXCLUDE_DIRS and not d.startswith('.')]

            for f in files:
                _, ext = os.path.splitext(f)
                if ext.lower() in EXCLUDE_EXTENSIONS or f in EXCLUDE_FILES:
                    continue

                fp = Path(root) / f
                rel_path = fp.relative_to(PROJECT_ROOT)

                try:
                    fsize = fp.stat().st_size
                    z.write(fp, rel_path)
                    total_files += 1
                    total_uncompressed_bytes += fsize
                except Exception as e:
                    print(f"Warning: Could not add {rel_path}: {e}")

    elapsed = time.time() - start_time
    zip_size_bytes = zip_path.stat().st_size
    zip_size_mb = zip_size_bytes / (1024 * 1024)
    uncomp_size_mb = total_uncompressed_bytes / (1024 * 1024)

    # Also save BACKUP_INFO.txt in the same directory as the zip
    info_file = OUTPUT_DIR / f"Falcon_AI_Monitoring_Deployment_NOFA_Backup_{timestamp}_INFO.txt"
    with open(info_file, 'w', encoding='utf-8') as f:
        f.write(info_content)

    print("-" * 78)
    print(f"Archive Created Successfully in {elapsed:.1f} seconds!")
    print(f"Zip File Location    : {zip_path.resolve()}")
    print(f"Archive File Size    : {zip_size_mb:.2f} MB")
    print(f"Uncompressed Content : {uncomp_size_mb:.2f} MB")
    print(f"Total Files Packed   : {total_files}")
    print(f"Info Manifest Saved  : {info_file.resolve()}")
    print("=" * 78)

    # Integrity verification
    print("Verifying ZIP integrity...")
    with zipfile.ZipFile(zip_path, 'r') as z_test:
        bad_file = z_test.testzip()
        if bad_file:
            print(f"ERROR: Corrupt file detected in ZIP: {bad_file}")
            return False
        else:
            print("Integrity verification PASSED! 100% valid archive.")
            return True

if __name__ == "__main__":
    success = create_backup()
    sys.exit(0 if success else 1)
