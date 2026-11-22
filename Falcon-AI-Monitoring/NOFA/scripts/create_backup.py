"""
Comprehensive Backup Script for Falcon Detection System

Creates a complete backup of the project with:
- All source code
- Configuration files
- Models
- Documentation
- Logs (optional)
- Excludes: test_output, videos, large temporary files
"""

import os
import shutil
import logging
from pathlib import Path
from datetime import datetime
import json

# Configure logging
logging.basicConfig(
    level=logging.INFO,
    format='%(asctime)s - %(levelname)s - %(message)s',
    handlers=[
        logging.FileHandler("backup.log"),
        logging.StreamHandler()
    ]
)
logger = logging.getLogger("backup")

# Directories to exclude from backup
EXCLUDE_DIRS = {
    '__pycache__',
    '.git',
    '.venv',
    'venv',
    'env',
    'node_modules',
    '.pytest_cache',
    'test_output',
    'videos',
    'resized',
    'detections',
    'output',
    'images',
    'test_frames',
    'test_dir',
    'service_logs',
    'all_cameras',
    'ffmpeg',
    'nssm'
}

# File extensions to exclude
EXCLUDE_EXTENSIONS = {
    '.log',
    '.pyc',
    '.pyo',
    '.pyd',
    '.so',
    '.dll',
    '.exe',
    '.tmp',
    '.cache'
}

# Files to exclude
EXCLUDE_FILES = {
    'counter.json',
    'path_diagnostics.log'
}

def should_exclude(path, is_dir=False):
    """Check if path should be excluded from backup"""
    name = os.path.basename(path)
    
    # Exclude directories
    if is_dir and name in EXCLUDE_DIRS:
        return True
    
    # Exclude file extensions
    if not is_dir:
        _, ext = os.path.splitext(name)
        if ext in EXCLUDE_EXTENSIONS:
            return True
        if name in EXCLUDE_FILES:
            return True
    
    return False

def get_directory_size(path):
    """Calculate total size of directory in MB"""
    total = 0
    try:
        for dirpath, dirnames, filenames in os.walk(path):
            # Remove excluded directories from dirnames to prevent traversal
            dirnames[:] = [d for d in dirnames if not should_exclude(os.path.join(dirpath, d), is_dir=True)]
            
            for filename in filenames:
                filepath = os.path.join(dirpath, filename)
                if not should_exclude(filepath, is_dir=False):
                    try:
                        total += os.path.getsize(filepath)
                    except (OSError, IOError):
                        pass
    except Exception as e:
        logger.error(f"Error calculating directory size: {e}")
    
    return total / (1024 * 1024)  # Convert to MB

def create_backup(source_dir, backup_dir):
    """Create backup of source directory"""
    try:
        logger.info("=" * 80)
        logger.info("STARTING COMPREHENSIVE BACKUP")
        logger.info("=" * 80)
        
        source_path = Path(source_dir)
        backup_timestamp = datetime.now().strftime("%Y-%m-%d_%H-%M-%S")
        backup_name = f"Falcon_Detection_Backup_{backup_timestamp}"
        backup_path = Path(backup_dir) / backup_name
        
        logger.info(f"Source directory: {source_path.absolute()}")
        logger.info(f"Backup destination: {backup_path.absolute()}")
        
        # Calculate source size
        logger.info("Calculating source directory size...")
        source_size = get_directory_size(source_path)
        logger.info(f"Source size (excluding excluded items): {source_size:.2f} MB")
        
        # Create backup directory
        backup_path.mkdir(parents=True, exist_ok=True)
        logger.info(f"Created backup directory: {backup_path}")
        
        # Copy files
        files_copied = 0
        dirs_created = 0
        total_size = 0
        
        for dirpath, dirnames, filenames in os.walk(source_path):
            # Filter out excluded directories
            dirnames[:] = [d for d in dirnames if not should_exclude(os.path.join(dirpath, d), is_dir=True)]
            
            # Create corresponding directory structure in backup
            rel_dir = os.path.relpath(dirpath, source_path)
            if rel_dir != '.':
                backup_subdir = backup_path / rel_dir
                backup_subdir.mkdir(parents=True, exist_ok=True)
                dirs_created += 1
            
            # Copy files
            for filename in filenames:
                if not should_exclude(os.path.join(dirpath, filename), is_dir=False):
                    src_file = os.path.join(dirpath, filename)
                    rel_path = os.path.relpath(src_file, source_path)
                    dst_file = backup_path / rel_path
                    
                    try:
                        shutil.copy2(src_file, dst_file)
                        files_copied += 1
                        file_size = os.path.getsize(dst_file) / (1024 * 1024)
                        total_size += file_size
                        logger.debug(f"Copied: {rel_path} ({file_size:.2f} MB)")
                    except Exception as e:
                        logger.error(f"Error copying {src_file}: {e}")
        
        # Create backup metadata
        metadata = {
            "backup_timestamp": backup_timestamp,
            "backup_name": backup_name,
            "source_directory": str(source_path.absolute()),
            "backup_directory": str(backup_path.absolute()),
            "files_copied": files_copied,
            "directories_created": dirs_created,
            "total_size_mb": round(total_size, 2),
            "excluded_dirs": list(EXCLUDE_DIRS),
            "excluded_extensions": list(EXCLUDE_EXTENSIONS),
            "excluded_files": list(EXCLUDE_FILES)
        }
        
        # Save metadata
        metadata_file = backup_path / "BACKUP_METADATA.json"
        with open(metadata_file, 'w') as f:
            json.dump(metadata, f, indent=2)
        
        logger.info("=" * 80)
        logger.info("BACKUP COMPLETE")
        logger.info("=" * 80)
        logger.info(f"Backup name: {backup_name}")
        logger.info(f"Files copied: {files_copied}")
        logger.info(f"Directories created: {dirs_created}")
        logger.info(f"Total backup size: {total_size:.2f} MB")
        logger.info(f"Backup location: {backup_path.absolute()}")
        logger.info(f"Metadata saved to: {metadata_file}")
        logger.info("=" * 80)
        
        return str(backup_path), metadata
        
    except Exception as e:
        logger.error(f"Error creating backup: {e}", exc_info=True)
        return None, None

def main():
    """Main backup function"""
    try:
        # Get current directory
        current_dir = os.path.dirname(os.path.abspath(__file__))
        
        # Create backup in parent directory
        backup_parent = os.path.dirname(current_dir)
        
        # Create backup
        backup_path, metadata = create_backup(current_dir, backup_parent)
        
        if backup_path and metadata:
            logger.info("\nBackup Summary:")
            logger.info(f"  Location: {backup_path}")
            logger.info(f"  Files: {metadata['files_copied']}")
            logger.info(f"  Size: {metadata['total_size_mb']} MB")
            return 0
        else:
            logger.error("Backup failed!")
            return 1
            
    except Exception as e:
        logger.error(f"Fatal error: {e}", exc_info=True)
        return 1

if __name__ == "__main__":
    import sys
    sys.exit(main())
