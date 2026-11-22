"""
create_uae_deployment_zip.py — Production Deployment Packager for UAE Site
═══════════════════════════════════════════════════════════════════════════

Creates a clean, portable, ready-to-run ZIP archive of Falcon_AI_Monitoring
for deployment to the UAE site production server.

Features:
  - Includes all source code, modules, batch scripts, and launchers
  - Includes all 4 YOLO models (yolo26n, best100, couple100best, Eatingbest100)
  - Includes biological Excel registry (Falcon Profile.xlsx - sheet UAE)
  - Includes all 264 falcon profile reference photos in data/reference_photos/
  - Includes all 136 pre-rendered UAE Dashboard layout images in UAE Dashboard/
  - Excludes temporary files, runtime logs, test_output detections, and __pycache__
  - Direct streaming to ZIP (no temporary disk copy needed)
"""

import os
import sys
import zipfile
import time
from pathlib import Path
from datetime import datetime

PROJECT_ROOT = Path(__file__).resolve().parent.parent

EXCLUDE_DIRS = {
    "__pycache__",
    ".git",
    ".venv",
    "venv",
    "env",
    "service_venv",
    "node_modules",
    ".pytest_cache",
    ".vscode",
    ".idea",
    "test_output",
    "logs",
    "backups",
    "archive",
}

EXCLUDE_EXTENSIONS = {
    ".pyc",
    ".pyo",
    ".log",
    ".tmp",
    ".mp4",
    ".avi",
    ".zip",
}

EXCLUDE_FILES = {
    "counter.json",
    "path_diagnostics.log",
}

def should_exclude(rel_path: str) -> bool:
    parts = Path(rel_path).parts
    for p in parts:
        if p in EXCLUDE_DIRS:
            return True
            
    name = os.path.basename(rel_path)
    if name in EXCLUDE_FILES:
        return True
        
    _, ext = os.path.splitext(name)
    if ext.lower() in EXCLUDE_EXTENSIONS:
        return True
        
    # Exclude loose test images in project root
    if len(parts) == 1 and ext.lower() in {".jpg", ".jpeg", ".png"}:
        return True
        
    return False


def main():
    timestamp = datetime.now().strftime("%Y%m%d_%H%M%S")
    zip_filename = f"Falcon_AI_Monitoring_Deployment_UAE_{timestamp}.zip"
    
    # Preferred output: UAE parent folder, fallback to project root parent
    target_dir = Path(r"d:\Falcon Project\Dashboard Images\UAE")
    if not target_dir.is_dir():
        target_dir = PROJECT_ROOT.parent

    target_zip = target_dir / zip_filename
    shortcut_zip = target_dir / "Falcon_AI_Monitoring_Deployment_UAE.zip"

    print("=" * 80)
    print("      FALCON AI MONITORING — UAE PRODUCTION DEPLOYMENT PACKAGER")
    print("=" * 80)
    print(f"Source Directory : {PROJECT_ROOT}")
    print(f"Target Zip File  : {target_zip}")
    print(f"Start Timestamp  : {timestamp}")
    print("-" * 80)

    start_time = time.time()
    files_added = 0
    total_bytes = 0

    with zipfile.ZipFile(target_zip, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
        # Pre-create empty runtime directories inside zip
        empty_dirs = [
            "Falcon_AI_Monitoring_Clean_Backup/logs/system/",
            "Falcon_AI_Monitoring_Clean_Backup/logs/camera_logs/",
            "Falcon_AI_Monitoring_Clean_Backup/test_output/All Room Detection/",
        ]
        for ed in empty_dirs:
            zinfo = zipfile.ZipInfo(ed)
            zinfo.external_attr = 0o755 << 16 | 0x10  # directory attribute
            zf.writestr(zinfo, "")

        for root, dirs, files in os.walk(PROJECT_ROOT):
            # prune excluded directories
            dirs[:] = [d for d in dirs if d not in EXCLUDE_DIRS]

            for f in files:
                full_path = Path(root) / f
                rel_path = full_path.relative_to(PROJECT_ROOT)
                
                if should_exclude(str(rel_path)):
                    continue

                # Store inside root folder name for clean extraction
                arcname = Path("Falcon_AI_Monitoring_Clean_Backup") / rel_path
                zf.write(full_path, str(arcname))
                files_added += 1
                total_bytes += full_path.stat().st_size

    elapsed = time.time() - start_time
    zip_size_mb = round(target_zip.stat().st_size / (1024 * 1024), 2)
    uncomp_size_mb = round(total_bytes / (1024 * 1024), 2)

    # Copy to static name Falcon_AI_Monitoring_Deployment_UAE.zip for easy access
    try:
        import shutil
        shutil.copy2(target_zip, shortcut_zip)
    except Exception:
        pass

    print("=" * 80)
    print("DEPLOYMENT PACKAGE CREATED SUCCESSFULLY!")
    print(f"  Primary ZIP     : {target_zip}")
    print(f"  Standard Link   : {shortcut_zip}")
    print(f"  Compressed Size : {zip_size_mb} MB")
    print(f"  Uncompressed    : {uncomp_size_mb} MB")
    print(f"  Files Packaged  : {files_added}")
    print(f"  Elapsed Time    : {elapsed:.1f} s")
    print("=" * 80)

if __name__ == "__main__":
    main()
