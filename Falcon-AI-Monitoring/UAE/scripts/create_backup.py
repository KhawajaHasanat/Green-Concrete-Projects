"""
Comprehensive Portable Backup Script for Falcon AI Monitoring System

Creates a clean, ready-to-run portable backup of the project with:
- All source code (.py, .bat, .vbs, .txt, .md)
- Configuration files (config/) and Web UI (ui/)
- AI Models (models/)
- Required Dashboard Branding & Falcon Profile Reference Assets (data/)
- Pre-created empty runtime directories (logs/camera_logs, test_output, detections/images)
- Excludes: generated detection images/videos (test_output/, detections/), runtime logs (logs/), __pycache__, .mp4/.avi videos
"""

import os
import sys
import shutil
import zipfile
import logging
import json
from pathlib import Path
from datetime import datetime

try:
    sys.stdout.reconfigure(encoding="utf-8")
except Exception:
    pass

logging.basicConfig(
    level=logging.INFO,
    format="%(asctime)s - %(levelname)s - %(message)s",
)
logger = logging.getLogger("backup")

# Directories at project root (or nested) to exclude from backup
EXCLUDE_DIRS = {
    "__pycache__",
    ".git",
    ".venv",
    "venv",
    "env",
    "service_venv",
    "node_modules",
    ".pytest_cache",
    "test_output",
    "detections",
    "logs",
    "videos",
    "resized",
    "output",
    "images",
    "test_frames",
    "test_dir",
    "service_logs",
    "all_cameras",
    "ffmpeg",
    "nssm",
    "backups",
}

# File extensions to exclude everywhere (including generated videos & logs)
EXCLUDE_EXTENSIONS = {
    ".log",
    ".pyc",
    ".pyo",
    ".pyd",
    ".so",
    ".dll",
    ".exe",
    ".tmp",
    ".cache",
    ".mp4",
    ".avi",
    ".mov",
    ".wmv",
    ".flv",
    ".mkv",
    ".zip",
}

EXCLUDE_FILES = {
    "counter.json",
    "path_diagnostics.log",
    "debug.log",
    "backup.log",
}


def should_exclude(path: str, is_dir: bool = False, rel_path: str = "") -> bool:
    """Check if path should be excluded from backup."""
    name = os.path.basename(path)

    if is_dir:
        return name in EXCLUDE_DIRS

    _, ext = os.path.splitext(name)
    ext_lower = ext.lower()
    if ext_lower in EXCLUDE_EXTENSIONS:
        return True
    if name in EXCLUDE_FILES:
        return True

    # Exclude any loose .jpg/.png files outside of data/ and ui/
    rel_norm = rel_path.replace("\\", "/").lstrip("./")
    if ext_lower in {".jpg", ".jpeg", ".png", ".gif", ".bmp"}:
        if not (rel_norm.startswith("data/") or rel_norm.startswith("ui/")):
            return True

    return False


def create_backup(source_dir: Path, backup_dest_dir: Path, create_zip: bool = True):
    """Create a clean, portable backup directory and optional ZIP archive."""
    logger.info("=" * 75)
    logger.info("STARTING CLEAN PORTABLE BACKUP (WITHOUT GENERATED IMAGES & VIDEOS)")
    logger.info("=" * 75)

    source_path = source_dir.resolve()
    backup_path = backup_dest_dir.resolve()

    if backup_path.exists():
        logger.info(f"Cleaning previous backup folder at: {backup_path}")
        shutil.rmtree(backup_path)

    backup_path.mkdir(parents=True, exist_ok=True)

    files_copied = 0
    dirs_created = 0
    total_bytes = 0

    for dirpath, dirnames, filenames in os.walk(source_path):
        rel_dir = os.path.relpath(dirpath, source_path)
        if rel_dir == ".":
            rel_dir = ""

        # Filter out excluded directories
        dirnames[:] = [
            d for d in dirnames
            if not should_exclude(
                os.path.join(dirpath, d),
                is_dir=True,
                rel_path=os.path.join(rel_dir, d) if rel_dir else d,
            )
        ]

        if rel_dir:
            backup_subdir = backup_path / rel_dir
            backup_subdir.mkdir(parents=True, exist_ok=True)
            dirs_created += 1

        for filename in filenames:
            rel_file = os.path.join(rel_dir, filename) if rel_dir else filename
            full_src = os.path.join(dirpath, filename)
            if not should_exclude(full_src, is_dir=False, rel_path=rel_file):
                dst_file = backup_path / rel_file
                dst_file.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(full_src, dst_file)
                files_copied += 1
                total_bytes += os.path.getsize(dst_file)

    # Pre-create empty runtime directories so the backup starts immediately anywhere
    for empty_runtime_dir in (
        "logs/camera_logs",
        "test_output/All Room Detection",
        "detections/images",
    ):
        (backup_path / empty_runtime_dir).mkdir(parents=True, exist_ok=True)

    total_mb = round(total_bytes / (1024 * 1024), 2)
    metadata = {
        "backup_timestamp": datetime.now().strftime("%Y-%m-%d %H:%M:%S"),
        "source_directory": str(source_path),
        "backup_directory": str(backup_path),
        "files_copied": files_copied,
        "directories_created": dirs_created,
        "total_size_mb": total_mb,
        "portable_ready": True,
        "notes": (
            "Clean portable backup without generated detection images, videos, or logs. "
            "Includes all source code, batch launchers, AI models, Falcon Profile.xlsx, "
            "dashboard branding logos, and reference falcon profile photos."
        ),
    }

    metadata_file = backup_path / "BACKUP_METADATA.json"
    with open(metadata_file, "w", encoding="utf-8") as f:
        json.dump(metadata, f, indent=2)

    zip_path = None
    if create_zip:
        zip_path = backup_path.parent / f"{backup_path.name}.zip"
        if zip_path.exists():
            zip_path.unlink()
        logger.info(f"Creating portable ZIP archive: {zip_path} ...")
        with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as zf:
            for root, _, files in os.walk(backup_path):
                for file in files:
                    full_p = Path(root) / file
                    arcname = Path(backup_path.name) / full_p.relative_to(backup_path)
                    zf.write(full_p, arcname)
        zip_mb = round(zip_path.stat().st_size / (1024 * 1024), 2)
        metadata["zip_archive"] = str(zip_path)
        metadata["zip_size_mb"] = zip_mb

    logger.info("=" * 75)
    logger.info("BACKUP COMPLETE!")
    logger.info(f"  Folder Location : {backup_path}")
    if zip_path:
        logger.info(f"  ZIP Archive     : {zip_path} ({metadata.get('zip_size_mb')} MB)")
    logger.info(f"  Files Copied    : {files_copied}")
    logger.info(f"  Uncompressed    : {total_mb} MB")
    logger.info("=" * 75)
    return str(backup_path), metadata


def main():
    script_dir = Path(__file__).resolve().parent
    project_root = script_dir.parent if script_dir.name == "scripts" else script_dir

    # Default destination: <drive>/Falcon_AI_Monitoring_Clean_Backup
    # Falls back to <project_root>/backups/Falcon_AI_Monitoring_Clean_Backup if parent is not writable
    preferred_dest = project_root.parent / "Falcon_AI_Monitoring_Clean_Backup"
    local_dest = project_root / "backups" / "Falcon_AI_Monitoring_Clean_Backup"

    dest = preferred_dest
    try:
        dest.mkdir(parents=True, exist_ok=True)
    except Exception:
        dest = local_dest

    backup_path, metadata = create_backup(project_root, dest, create_zip=True)
    return 0 if backup_path else 1


if __name__ == "__main__":
    sys.exit(main())
